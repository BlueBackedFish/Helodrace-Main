using System.Collections.Generic;
using Helodrace.ModernWar;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    public enum SoldierActionKind
    {
        // Nothing for the brain to do: the raid Lord's duty runs.
        FollowDuty,
        MoveToPoint,
        TakeCover,
        ReturnFire,
        Reload,
        WaitCombat
    }

    /// <summary>What the soldier brain chose: one action with the cell it is about.</summary>
    public readonly struct SoldierAction
    {
        public readonly SoldierActionKind kind;
        public readonly IntVec3 cell;
        public readonly float score;

        public SoldierAction(SoldierActionKind kind, IntVec3 cell, float score)
        {
            this.kind = kind; this.cell = cell; this.score = score;
        }

        public bool SameAs(SoldierAction other) => kind == other.kind && cell == other.cell;
        public override string ToString() => cell.IsValid ? kind + "@" + cell : kind.ToString();
    }

    /// <summary>
    /// An enemy this soldier knows about. Only what the soldier saw, or the place a
    /// shot came from, is recorded; the live enemy is never read when unseen.
    /// </summary>
    public sealed class SoldierContact
    {
        public Thing thing;
        public IntVec3 cell;
        public int tick;
        public bool seen;
    }

    /// <summary>
    /// Per-soldier utility action chooser and the contact drill (design 3.3, 7).
    /// Nothing here is saved: after a load the brain starts empty and rebuilds
    /// contacts from what the soldier sees and what hits him.
    /// </summary>
    public sealed class SoldierBrain
    {
        public const int ContactMemoryTicks = 600;
        public const int UnderFireTicks = 180;
        public const float SightRange = 50f;
        public const int SightChecks = 8;
        public const int MaxContacts = 4;
        public const int CoverRadius = 6;
        public const int CoverRefreshTicks = 120;
        // A cover cell must block at least this much more than the current cell.
        public const float CoverGain = 0.15f;
        public const int MaxCandidates = 8;

        private readonly RaidMember member;
        private readonly List<SoldierContact> contacts = new List<SoldierContact>();
        private readonly List<SoldierAction> candidates = new List<SoldierAction>(MaxCandidates);
        private int lastFiredOnTick = -99999;
        private int lastDecisionTick = -99999;
        private bool eventPending = true;
        private IntVec3 coverCell = IntVec3.Invalid, coverFrom = IntVec3.Invalid;
        private float coverBlock;
        private int coverTick = -99999;

        public SoldierAction Current { get; private set; } = new SoldierAction(SoldierActionKind.FollowDuty, IntVec3.Invalid, 0f);
        // Tick this soldier's own drill started (first contact of this engagement).
        public int ContactStartTick { get; private set; } = -1;
        public IReadOnlyList<SoldierContact> Contacts => contacts;
        public IReadOnlyList<SoldierAction> LastCandidates => candidates;
        public int LastDecisionTick => lastDecisionTick;

        public SoldierBrain(RaidMember member) { this.member = member; }

        private Pawn Pawn => member.pawn;
        private RaidDoctrineDef Doctrine => member.unit.force.doctrine;
        public int DecisionInterval => Doctrine.soldierDecisionTicks;

        public bool HasFreshContact(int tick)
        {
            foreach (SoldierContact contact in contacts)
                if (tick - contact.tick <= ContactMemoryTicks) return true;
            return false;
        }

        public bool UnderFire(int tick) => tick - lastFiredOnTick <= UnderFireTicks;

        /// <summary>The newest contact; one that shot at us wins a tie.</summary>
        public SoldierContact PrimaryContact(int tick)
        {
            SoldierContact best = null;
            foreach (SoldierContact contact in contacts)
                if (tick - contact.tick <= ContactMemoryTicks && (best == null || contact.tick > best.tick)) best = contact;
            return best;
        }

        // Staggered by pawn so a squad does not decide on one tick.
        public bool DueForDecision(int tick) => tick != lastDecisionTick
            && (eventPending || (tick + Pawn.thingIDNumber) % DecisionInterval == 0 || tick - lastDecisionTick > DecisionInterval);

        /// <summary>Something shot at this soldier: the shooter's position is the direction it came from.</summary>
        public void NotifyFiredOn(Thing shooter, int tick)
        {
            if (shooter == null || !shooter.Spawned) return;
            lastFiredOnTick = tick;
            Remember(shooter, shooter.Position, tick, seen: false);
            eventPending = true;
        }

        private void Remember(Thing thing, IntVec3 cell, int tick, bool seen)
        {
            SoldierContact contact = contacts.Find(c => c.thing == thing);
            if (contact == null)
            {
                if (contacts.Count >= MaxContacts)
                {
                    // Forget the stalest one.
                    int oldest = 0;
                    for (int i = 1; i < contacts.Count; i++) if (contacts[i].tick < contacts[oldest].tick) oldest = i;
                    contacts.RemoveAt(oldest);
                }
                contact = new SoldierContact { thing = thing };
                contacts.Add(contact);
                if (seen) eventPending = true;
            }
            contact.cell = cell; contact.tick = tick; contact.seen = seen;
        }

        /// <summary>Look for enemies the soldier can actually see, nearest first, within a fixed budget.</summary>
        private void Observe(int tick)
        {
            Pawn pawn = Pawn;
            Map map = pawn.Map;
            var seen = new List<(Thing thing, int distance)>();
            foreach (IAttackTarget target in map.attackTargetsCache.GetPotentialTargetsFor(pawn))
            {
                Thing thing = target.Thing;
                if (thing == null || !thing.Spawned || target.ThreatDisabled(pawn)) continue;
                int distance = thing.Position.DistanceToSquared(pawn.Position);
                if (distance <= SightRange * SightRange) seen.Add((thing, distance));
            }
            seen.Sort((a, b) => a.distance != b.distance ? a.distance.CompareTo(b.distance) : a.thing.thingIDNumber.CompareTo(b.thing.thingIDNumber));
            int checks = 0;
            foreach ((Thing thing, int _) in seen)
            {
                if (checks++ >= SightChecks) break;
                if (GenSight.LineOfSightToThing(pawn.Position, thing, map, true)) Remember(thing, thing.Position, tick, seen: true);
            }
            // Seen enemies that went down are no longer threats; unseen ones keep their last place.
            contacts.RemoveAll(c => tick - c.tick > ContactMemoryTicks
                || c.seen && c.tick == tick && c.thing is Pawn p && (p.Dead || p.Downed));
            if (contacts.Count == 0) ContactStartTick = -1;
            else if (ContactStartTick < 0) ContactStartTick = tick;
        }

        /// <summary>Choose the action with the highest utility. Returns whether it changed.</summary>
        public bool Decide(int tick)
        {
            eventPending = false;
            lastDecisionTick = tick;
            Pawn pawn = Pawn;
            Observe(tick);
            bool contact = HasFreshContact(tick);
            if (contact) member.unit.ReportContact(tick);
            bool unitContact = member.unit.InContact(tick);
            bool underFire = UnderFire(tick);
            SoldierContact primary = PrimaryContact(tick);
            float coverHere = primary == null ? 0f : CoverUtility.CalculateOverallBlockChance(pawn.Position, primary.cell, pawn.Map);
            bool canSee = primary != null && primary.seen && primary.tick == tick;
            bool ranged = pawn.CurrentEffectiveVerb != null && !pawn.CurrentEffectiveVerb.IsMeleeAttack;

            candidates.Clear();
            // Out of contact, the Lord's duty or an assigned point leads.
            candidates.Add(new SoldierAction(SoldierActionKind.FollowDuty, IntVec3.Invalid, contact || unitContact ? 0f : 0.2f));
            if (member.assignedCell.IsValid && !pawn.Position.InHorDistOf(member.assignedCell, 1.5f))
                candidates.Add(new SoldierAction(SoldierActionKind.MoveToPoint, member.assignedCell, contact || unitContact ? 0.05f : 0.5f));
            if (primary != null)
            {
                IntVec3 cover = FindCover(primary.cell, tick, out float block);
                if (cover.IsValid && cover != pawn.Position && block - coverHere >= CoverGain)
                    candidates.Add(new SoldierAction(SoldierActionKind.TakeCover, cover, 0.5f + (block - coverHere) + (underFire ? 0.3f : 0f)));
                if (canSee && ranged)
                    candidates.Add(new SoldierAction(SoldierActionKind.ReturnFire, pawn.Position, 0.7f + 0.3f * coverHere));
            }
            if (NeedsReload(pawn))
                // Reload behind cover (or out of sight) before firing on; not in the open.
                candidates.Add(new SoldierAction(SoldierActionKind.Reload, pawn.Position, !canSee || coverHere >= 0.3f ? 1.1f : 0.4f));
            // The drill holds the soldier in place while he or his unit is in contact
            // (1945: awaiting the squad leader; modern: the team leader decides).
            if (contact || unitContact)
                candidates.Add(new SoldierAction(SoldierActionKind.WaitCombat, pawn.Position, 0.3f));

            SoldierAction best = candidates[0];
            foreach (SoldierAction candidate in candidates)
            {
                float score = candidate.score + (candidate.kind == Current.kind ? 0.1f : 0f);
                float bestScore = best.score + (best.kind == Current.kind ? 0.1f : 0f);
                if (score > bestScore) best = candidate;
            }
            bool changed = !best.SameAs(Current);
            Current = best;
            return changed;
        }

        /// <summary>The current action can still be carried out (a finished reload or move cannot).</summary>
        public bool CurrentValid()
        {
            switch (Current.kind)
            {
                case SoldierActionKind.Reload: return NeedsReload(Pawn);
                case SoldierActionKind.TakeCover:
                case SoldierActionKind.MoveToPoint: return Current.cell != Pawn.Position;
                default: return true;
            }
        }

        private int givenTick = -1, givenCount;

        /// <summary>
        /// Counts Jobs given in one tick. A Job that ends as soon as it starts would
        /// otherwise be given again in the same tick; past a few, the brain yields.
        /// </summary>
        public bool AllowGiveThisTick(int tick)
        {
            if (givenTick != tick) { givenTick = tick; givenCount = 0; }
            return ++givenCount <= 3;
        }

        private static bool NeedsReload(Pawn pawn)
        {
            CompModularUnderbarrelLauncher launcher = ModularUnderbarrelLauncherUtility.Installed(pawn.equipment?.Primary);
            return launcher != null && !launcher.Loaded && launcher.HasAmmo(pawn);
        }

        /// <summary>
        /// The best nearby cell to fight from against a contact: cover against the
        /// contact's direction first, a line of sight for return fire second, short
        /// moves preferred. Deterministic scan order; cached briefly.
        /// </summary>
        private IntVec3 FindCover(IntVec3 from, int tick, out float block)
        {
            Pawn pawn = Pawn;
            Map map = pawn.Map;
            if (coverCell.IsValid && from == coverFrom && tick - coverTick < CoverRefreshTicks
                && (coverCell == pawn.Position || CoverCellUsable(pawn, coverCell)))
            {
                block = coverBlock;
                return coverCell;
            }
            var scored = new List<(IntVec3 cell, float score, float block)>();
            int radialCells = GenRadial.NumCellsInRadius(CoverRadius);
            for (int i = 0; i < radialCells; i++)
            {
                IntVec3 cell = pawn.Position + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map) || !cell.Standable(map)) continue;
                if (cell != pawn.Position && !CoverCellUsable(pawn, cell)) continue;
                float cellBlock = CoverUtility.CalculateOverallBlockChance(cell, from, map);
                bool sight = GenSight.LineOfSight(cell, from, map, true);
                float distance = cell.DistanceTo(pawn.Position);
                // Do not walk toward the enemy for cover.
                float closer = System.MathF.Max(0f, pawn.Position.DistanceTo(from) - cell.DistanceTo(from));
                scored.Add((cell, cellBlock + (sight ? 0.25f : 0f) - 0.04f * distance - 0.05f * closer, cellBlock));
            }
            scored.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score)
                : a.cell.x != b.cell.x ? a.cell.x.CompareTo(b.cell.x) : a.cell.z.CompareTo(b.cell.z));
            coverCell = IntVec3.Invalid; coverBlock = 0f;
            int reachChecks = 0;
            foreach ((IntVec3 cell, float _, float cellBlock) in scored)
            {
                if (cell != pawn.Position)
                {
                    if (reachChecks++ >= 4) break;
                    if (!pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly)) continue;
                }
                coverCell = cell; coverBlock = cellBlock;
                break;
            }
            coverFrom = from; coverTick = tick;
            block = coverBlock;
            return coverCell;
        }

        private static bool CoverCellUsable(Pawn pawn, IntVec3 cell)
        {
            Map map = pawn.Map;
            Pawn occupant = cell.GetFirstPawn(map);
            return (occupant == null || occupant == pawn) && map.pawnDestinationReservationManager.CanReserve(cell, pawn);
        }

        /// <summary>The Job for the current action, or null to let the Lord's duty run.</summary>
        public Job MakeJob()
        {
            Pawn pawn = Pawn;
            SoldierAction action = Current;
            int expiry = DecisionInterval;
            switch (action.kind)
            {
                case SoldierActionKind.MoveToPoint:
                case SoldierActionKind.TakeCover:
                    if (action.cell == pawn.Position) return Wait(expiry);
                    Job move = JobMaker.MakeJob(JobDefOf.Goto, action.cell);
                    move.locomotionUrgency = action.kind == SoldierActionKind.TakeCover ? LocomotionUrgency.Sprint : LocomotionUrgency.Jog;
                    move.expiryInterval = 120;
                    move.checkOverrideOnExpire = true;
                    move.collideWithPawns = false;
                    return move;
                case SoldierActionKind.ReturnFire:
                case SoldierActionKind.WaitCombat:
                    // Vanilla Wait_Combat fires at whatever the soldier sees from here.
                    return Wait(expiry);
                case SoldierActionKind.Reload:
                    JobDef reload = DefDatabase<JobDef>.GetNamedSilentFail("HD_ReloadModularUnderbarrel");
                    if (reload == null || pawn.equipment?.Primary == null) return Wait(expiry);
                    return JobMaker.MakeJob(reload, pawn.equipment.Primary);
                default:
                    return null;
            }
        }

        private static Job Wait(int expiry)
        {
            Job wait = JobMaker.MakeJob(JobDefOf.Wait_Combat, expiry, true);
            return wait;
        }

        /// <summary>The current Job already carries out the current action.</summary>
        public bool JobMatches(Job job)
        {
            if (job == null) return false;
            switch (Current.kind)
            {
                case SoldierActionKind.MoveToPoint:
                case SoldierActionKind.TakeCover:
                    return Current.cell == Pawn.Position ? job.def == JobDefOf.Wait_Combat
                        : job.def == JobDefOf.Goto && job.targetA.Cell == Current.cell;
                case SoldierActionKind.ReturnFire:
                case SoldierActionKind.WaitCombat:
                    return job.def == JobDefOf.Wait_Combat;
                case SoldierActionKind.Reload:
                    return job.def.defName == "HD_ReloadModularUnderbarrel";
                default:
                    return false;
            }
        }
    }
}
