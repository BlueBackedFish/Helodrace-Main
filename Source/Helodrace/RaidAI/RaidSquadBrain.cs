using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// Squad-level tactics on top of vanilla autonomy (design "설계 수정", 3.3, 3.4, 7).
    /// Nothing here runs per pawn: casualty events are recorded as they happen, the
    /// leader's Duty change follows after the doctrine's reaction delay, and each squad
    /// is reviewed every <see cref="ReviewIntervalTicks"/>.
    /// </summary>
    public static class RaidSquadBrain
    {
        public const int ReviewIntervalTicks = 180;
        // Step 17: how long a leader's contact decision settles before he gives the next maneuver orders.
        public const int PostDecisionDelay1945 = 60, PostDecisionDelayModern = 90;
        public const float HoldRadius = 6f, SupportRadius = 5f, FunnelHoldRadius = 3f, MoveRadius = 3f, FlankDistance = 10f;
        // Step 19: fire from farther than this off the known threat is a new threat that needs a decision.
        public const float ThreatShiftDistance = 20f;
        // Step 19: a squad's own flank stays this close to where it starts from and to its fire base.
        public const float FlankMaxFromOrigin = 22f, FlankMaxFromBase = 20f;

        /// <summary>The unit whose leader reacts to this member's contact: the squad (1945) or the fireteam (modern).</summary>
        public static RaidUnit DrillUnit(RaidMember member)
        {
            RaidUnit unit = member.unit;
            if (unit.force.doctrine.contactDrill == ContactDrill.AwaitOrders)
                while (unit.def.echelon == Echelon.Team && unit.parent != null) unit = unit.parent;
            return unit;
        }

        /// <summary>The nearest squad or platoon headquarters this member belongs to.</summary>
        public static RaidUnit SquadOf(RaidMember member)
        {
            RaidUnit unit = member.unit;
            while (unit.def.echelon == Echelon.Team && unit.parent != null) unit = unit.parent;
            return unit;
        }

        private static bool Present(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed;

        /// <summary>A member was hit, downed, killed or caught by a trap.</summary>
        public static void OnCasualty(RaidMember member, DangerKind kind, Thing instigator, float damage, int tick)
        {
            Pawn pawn = member.pawn;
            Map map = pawn?.MapHeld;
            if (map == null) return;
            IntVec3 shooter = instigator != null && instigator.Spawned && instigator.Map == map ? instigator.Position : IntVec3.Invalid;
            FatalFunnel funnel = MapComponent_RaidDanger.For(map)?.Record(member.unit.force.faction, kind,
                kind == DangerKind.Trap && instigator != null ? instigator.Position : pawn.PositionHeld,
                pawn.thingIDNumber, damage, kind == DangerKind.Trap ? IntVec3.Invalid : shooter, tick);
            RaidUnit unit = DrillUnit(member);
            // Step 19: only a new contact, or fire from a new direction, calls for another decision.
            bool wasInContact = unit.InContact(tick);
            bool threatShifted = shooter.IsValid && (!unit.threatCell.IsValid || !unit.threatCell.InHorDistOf(shooter, ThreatShiftDistance));
            unit.ReportContact(tick);
            // A casualty gives an infiltration away (N12).
            RaidPlaybooks.BreakStealth(unit.force, tick);
            if (shooter.IsValid && kind != DangerKind.Trap)
            {
                unit.threatCell = shooter;
                // Incoming fire: the shooter where it fired from, projected and reported up and across.
                ContactTrack.Classify(instigator, out ContactKind contactKind, out int range);
                ContactTrack track = unit.Situation.Observe(instigator.thingIDNumber, shooter, contactKind, ContactSource.IncomingFire, range, tick);
                MapComponent_RaidSpatialField.For(map)?.QueueThreatCast(unit.force.faction, track.targetId, shooter, contactKind, track.estimatedRange, tick);
                unit.force.CommNet.Broadcast(unit.force, unit, track, map, tick);
                // Step 17: the hit pawn and the buddies beside him react at once, before the leader decides.
                ReactToUnderFire(member, shooter, map, tick);
            }
            // One decision per event burst: hits during the delay join the pending one. A trap has no
            // shooter to halt against: it is remembered as danger, and nobody stops for it (Step 17).
            // Step 19: in the 1945 drill a decision halts the whole squad, so more hits in the same fight do not
            // halt a maneuver the leader already ordered; a new contact, fire from a new direction, a member down
            // or killed, or a squad left on the Lord's duty still calls for one. A modern decision only refreshes
            // the hit team's fire base and sends idle teams to a flank (teams under orders are left alone), so it
            // still follows every burst of fire.
            bool halts = unit.force.doctrine.contactDrill == ContactDrill.AwaitOrders;
            bool fresh = !halts || !wasInContact || threatShifted || kind == DangerKind.Down || kind == DangerKind.Death || !UnderOrders(unit);
            if (kind != DangerKind.Trap && fresh && unit.decisionDueTick < 0 && tick - unit.lastDecisionTick >= ReviewIntervalTicks)
                unit.decisionDueTick = tick + unit.force.doctrine.contactReactionTicks;
            if (funnel != null)
                foreach (RaidForce force in GameComponent_RaidForces.Instance.Forces)
                    if (force.faction == funnel.faction) force.funnelReviewPending = true;
        }

        /// <summary>
        /// Step 19: some present member of the drill unit carries a leader's order (not the Lord's duty, a
        /// funnel hold or the march): a maneuver is under way that another hit must not cancel.
        /// </summary>
        private static bool UnderOrders(RaidUnit unit)
        {
            bool all = unit.force.doctrine.contactDrill == ContactDrill.AwaitOrders;
            for (int u = -1; u < (all ? unit.children.Count : 0); u++)
            {
                List<RaidMember> list = u < 0 ? unit.members : unit.children[u].members;
                for (int i = 0; i < list.Count; i++)
                {
                    RaidMember m = list[i];
                    if (Present(m) && m.order != RaidOrder.None && !m.funnelHold && !m.marchOrder && !RaidDrones.IsOperatorPost(m)) return true;
                }
            }
            return false;
        }

        // ---- Step 17: reflexes on incoming fire, before the leader's decision ----

        // A cell is in the open against the shooter below these; cover found nearby must reach either of the "good" ones.
        public const float ReflexOpenBlock = 0.30f, ReflexOpenCover = 0.35f, ReflexGoodCover = 0.40f;
        public const float ReflexCoverRadius = 6f, BuddyRadius = 12f, ReflexMeleeRange = 2f;
        public const int ReflexSprintTicks = 90, ReflexRepeatTicks = 60, BuddyReflexTicks = 60, MaxReflexBuddies = 3;

        private static bool InPassage(IntVec3 c, Map map, Faction faction)
        {
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            return danger != null && (danger.IsChoke(c) || danger.InFunnel(faction, c));
        }

        /// <summary>Step 18: the member is in the entry team of its squad's active stack-up.</summary>
        public static bool Stacking(RaidMember m)
        {
            RaidUnit squad = SquadOf(m);
            return squad != null && squad.HasActiveStackUp && squad.StackUp.entryTeam.Contains(m);
        }

        // The member may act on a reflex: no withdrawal, player control, mental state, external
        // suppression reaction, stack-up entry or drone post is cut short by one.
        private static bool CanReflex(RaidMember m, RaidUnit squad)
        {
            Pawn p = m.pawn;
            if (!Present(m) || m.order == RaidOrder.Withdraw || p.Drafted || p.InMentalState || SuppressionService.IsReacting(p)) return false;
            if (squad.HasActiveStackUp && squad.StackUp.entryTeam.Contains(m)) return false;
            return !RaidDrones.IsOperatorPost(m);
        }

        /// <summary>
        /// Step 17: the moment a member is shot at. The hit member in the open sprints to cover
        /// within <see cref="ReflexCoverRadius"/> cells that is not nearer the shooter; already in
        /// cover (or with none near) a walk or wait gives way so it turns to fire back. Up to
        /// <see cref="MaxReflexBuddies"/> nearest squadmates within <see cref="BuddyRadius"/> stop
        /// walking or bashing walls, and a buddy hit in the open gets an emergency smoke screen.
        /// Event-driven: one squad scan and one small radial search per hit, throttled per member and squad.
        /// </summary>
        public static void ReactToUnderFire(RaidMember member, IntVec3 shooter, Map map, int tick)
        {
            Pawn pawn = member.pawn;
            if (pawn == null || map == null || !shooter.IsValid) return;
            RaidUnit squad = SquadOf(member);
            if (squad.force.Plan.withdrawing) return;
            Faction faction = squad.force.faction;
            IntVec3 victim = pawn.PositionHeld;
            if (!victim.InBounds(map)) return;
            bool exposed = CoverUtility.TotalSurroundingCoverScore(victim, map) < ReflexOpenCover;
            if (CanReflex(member, squad) && pawn.Map == map && tick - member.lastReflexTick >= ReflexRepeatTicks
                && !shooter.InHorDistOf(victim, ReflexMeleeRange))
            {
                member.lastReflexTick = tick;
                bool open = exposed && CoverUtility.CalculateOverallBlockChance(victim, shooter, map) < ReflexOpenBlock;
                IntVec3 cover = open ? FindImmediateCover(pawn, shooter, map, MapComponent_RaidDanger.For(map), faction, tick) : IntVec3.Invalid;
                if (cover.IsValid && cover != victim)
                {
                    Job sprint = JobMaker.MakeJob(JobDefOf.Goto, cover);
                    sprint.locomotionUrgency = LocomotionUrgency.Sprint;
                    sprint.expiryInterval = ReflexSprintTicks;
                    sprint.checkOverrideOnExpire = true;
                    MapComponent_RaidSpatialField.For(map)?.RecordPosition(faction, pawn.thingIDNumber, cover, IntVec3.Invalid, tick);
                    pawn.jobs.StartJob(sprint, JobCondition.InterruptForced, resumeCurJobAfterwards: false, cancelBusyStances: true);
                    squad.RecordDecision("Reflex: take cover", tick);
                }
                // Nobody stops in a doorway, corridor or funnel to fire back: he keeps moving through.
                else if (pawn.CurJob != null && RaidDuties.IsMoveOrWait(pawn, pawn.CurJob) && !InPassage(victim, map, faction))
                    RaidDuties.Interrupt(pawn, urgent: false);
            }
            if (tick - squad.lastBuddyReflexTick < BuddyReflexTicks) return;
            squad.lastBuddyReflexTick = tick;
            // The nearest squadmates stop walking or bashing and turn to the fire.
            RaidMember b0 = null, b1 = null, b2 = null;
            int d0 = int.MaxValue, d1 = int.MaxValue, d2 = int.MaxValue, limit = (int)(BuddyRadius * BuddyRadius);
            for (int u = -1; u < squad.children.Count; u++)
            {
                List<RaidMember> list = u < 0 ? squad.members : squad.children[u].members;
                for (int i = 0; i < list.Count; i++)
                {
                    RaidMember m = list[i];
                    if (m == member || !Present(m) || m.pawn.Map != map) continue;
                    int d = m.pawn.Position.DistanceToSquared(victim);
                    if (d > limit || d >= d2 || !CanReflex(m, squad)) continue;
                    if (d < d0) { b2 = b1; d2 = d1; b1 = b0; d1 = d0; b0 = m; d0 = d; }
                    else if (d < d1) { b2 = b1; d2 = d1; b1 = m; d1 = d; }
                    else { b2 = m; d2 = d; }
                }
            }
            int stopped = 0;
            foreach (RaidMember b in new[] { b0, b1, b2 })
            {
                if (b == null || b.pawn.CurJob == null || !RaidDuties.IsMoveOrWait(b.pawn, b.pawn.CurJob) || InPassage(b.pawn.Position, map, faction)) continue;
                RaidDuties.Interrupt(b.pawn, urgent: false);
                stopped++;
            }
            if (stopped > 0) squad.RecordDecision("Reflex: buddies return fire", tick);
            // A buddy hit in the open: the nearest smoke carrier screens him from the shooter now.
            if (exposed && tick - squad.lastSmokeOrderTick >= RaidOrdnance.SmokeCooldownTicks)
                RaidOrdnance.TryAssignEmergencySmoke(squad, victim, shooter, map, tick);
        }

        /// <summary>
        /// The best standable, reachable, unoccupied cell within <see cref="ReflexCoverRadius"/> that
        /// covers against the shooter (block chance or surrounding cover), outside fatal funnels and
        /// passages, and not nearer the shooter. Invalid when none.
        /// </summary>
        public static IntVec3 FindImmediateCover(Pawn pawn, IntVec3 shooter, Map map, MapComponent_RaidDanger danger, Faction faction, int tick)
        {
            IntVec3 from = pawn.Position;
            int fromThreat = from.DistanceToSquared(shooter);
            MapComponent_RaidSpatialField field = MapComponent_RaidSpatialField.For(map);
            int cells = GenRadial.NumCellsInRadius(ReflexCoverRadius);
            IntVec3 best = IntVec3.Invalid;
            float bestScore = float.MinValue;
            for (int i = 1; i < cells; i++)
            {
                IntVec3 c = from + GenRadial.RadialPattern[i];
                if (!c.InBounds(map) || c.DistanceToSquared(shooter) < fromThreat - 4 || !c.Standable(map) || c.GetFirstPawn(map) != null) continue;
                if (danger != null && (danger.InFunnel(faction, c) || danger.IsChoke(c))) continue;
                float block = CoverUtility.CalculateOverallBlockChance(c, shooter, map);
                float around = CoverUtility.TotalSurroundingCoverScore(c, map);
                if (block < ReflexOpenBlock && around < ReflexGoodCover) continue;
                float score = block * 2.5f + around - (danger?.DangerAt(c) ?? 0) / 255f
                    - (field?.ThreatPenalty(faction, c, tick) ?? 0f) - (field?.ClumpPenalty(faction, pawn.thingIDNumber, c, tick) ?? 0f)
                    - GenRadial.RadialPatternRadii[i] * 0.15f;
                if (score <= bestScore || !pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly)) continue;
                best = c;
                bestScore = score;
            }
            return best;
        }

        public static void Tick(RaidForce force, int tick)
        {
            bool funnelReview = force.funnelReviewPending;
            force.funnelReviewPending = false;
            RaidCommNet net = force.CommNet;
            if (net.inFlight.Count > 0)
            {
                Map netMap = FirstMap(force);
                if (netMap != null) net.Tick(force, netMap, tick);
            }
            List<RaidUnit> units = force.Units;
            bool marine = RaidPlatoonBrain.IsMarine(force);
            Map map = null;
            for (int i = 0; i < units.Count; i++)
            {
                RaidUnit unit = units[i];
                if (unit.decisionDueTick >= 0 && tick >= unit.decisionDueTick) Decide(unit, tick);
                if (!IsSquadLevel(unit)) continue;
                // N9: the squad's drone, once per RaidDrones.DroneTickInterval.
                if (marine && unit.def.echelon == Echelon.Squad
                    && (tick + force.id * 37 + unit.number * 43) % RaidDrones.DroneTickInterval == 0)
                {
                    map ??= FirstMap(force);
                    RaidDrones.TickSquad(unit, map, tick);
                }
                int phase = tick + force.id * 37 + i * 61;
                bool entryOver = false;
                // Pre-breach stack-up: only squads that are stacking pay anything.
                if (unit.HasActiveStackUp && phase % RaidStackUp.StackTickInterval == 0)
                {
                    map ??= FirstMap(force);
                    bool entering = unit.StackUp.stage == StackUpStage.Execute;
                    RaidStackUp.TickUnit(unit, map, tick);
                    // Step 25: the entry is over: what comes next is decided now, not up to a review interval later.
                    entryOver = entering && !unit.HasActiveStackUp;
                }
                if (funnelReview || entryOver || phase % ReviewIntervalTicks == 0) Review(unit, tick);
                else
                {
                    if (phase % (tick < unit.funnelCloseWatchUntilTick ? FunnelCloseWatchTicks : FunnelWatchTicks) == 0) FunnelWatch(unit, tick);
                    // Step 15: a breacher running ahead is checked between reviews too (a member scan when there is none).
                    if (phase % BreacherLeashTicks == 0) HoldSoloBreachers(unit, tick);
                }
            }
        }

        private static Map FirstMap(RaidForce force)
        {
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                List<RaidMember> members = units[u].members;
                for (int i = 0; i < members.Count; i++)
                    if (members[i].pawn != null && members[i].pawn.Spawned) return members[i].pawn.Map;
            }
            return null;
        }

        public const int MaxSightObservers = 3, MaxSightChecks = 12;
        public const float SightRange = 45f;

        /// <summary>
        /// The squad's honest look around (design 2.2, 14): up to <see cref="MaxSightObservers"/>
        /// members check line of sight to hostile targets within <see cref="SightRange"/>, at most
        /// <see cref="MaxSightChecks"/> checks in all. What is seen goes into the observer's drill
        /// unit's situation, the faction's threat grid and the comm net. Returns the checks made.
        /// </summary>
        public static int ScanSight(List<RaidMember> members, Map map, int tick)
        {
            int count = members.Count, observers = System.Math.Min(MaxSightObservers, count), checks = 0;
            float rangeSquared = SightRange * SightRange;
            MapComponent_RaidSpatialField field = null;
            for (int o = 0; o < observers && checks < MaxSightChecks; o++)
            {
                RaidMember observer = members[o * count / observers];
                Pawn eye = observer.pawn;
                if (eye == null || !eye.Spawned || eye.Map != map) continue;
                RaidUnit seenBy = DrillUnit(observer);
                UnitSituation situation = seenBy.Situation;
                List<IAttackTarget> targets = map.attackTargetsCache.GetPotentialTargetsFor(eye);
                for (int i = 0; i < targets.Count && checks < MaxSightChecks; i++)
                {
                    Thing thing = targets[i].Thing;
                    if (thing == null || !thing.Spawned || thing.Map != map) continue;
                    if (thing is Pawn p && (p.Dead || p.Downed)) continue;
                    if (thing.Position.DistanceToSquared(eye.Position) > rangeSquared) continue;
                    // Already seen by this unit in this look.
                    ContactTrack known = situation.Find(thing.thingIDNumber, thing.Position);
                    if (known != null && known.lastObservedTick == tick && known.source == ContactSource.DirectSight) continue;
                    checks++;
                    if (!GenSight.LineOfSight(eye.Position, thing.Position, map, true)) continue;
                    // The infiltration has found its enemy: the attack begins (N12).
                    RaidPlaybooks.BreakStealth(seenBy.force, tick);
                    ContactTrack.Classify(thing, out ContactKind kind, out int range);
                    ContactTrack track = situation.Observe(thing.thingIDNumber, thing.Position, kind, ContactSource.DirectSight, range, tick);
                    field ??= MapComponent_RaidSpatialField.For(map);
                    field?.QueueThreatCast(seenBy.force.faction, track.targetId, track.estimatedCell, kind, track.estimatedRange, tick);
                    seenBy.force.CommNet.Broadcast(seenBy.force, seenBy, track, map, tick);
                }
            }
            return checks;
        }

        private static void PruneSituations(RaidUnit unit, int tick)
        {
            unit.Situation.Prune(tick);
            for (int i = 0; i < unit.children.Count; i++) PruneSituations(unit.children[i], tick);
        }

        private static bool IsSquadLevel(RaidUnit unit) => unit.def.echelon != Echelon.Team || unit.parent == null;

        // A squad reviews its own members and its teams'; a platoon only its headquarters.
        private static IEnumerable<RaidMember> Scope(RaidUnit unit) =>
            unit.def.echelon == Echelon.Platoon ? unit.members : unit.AllMembers;

        private static void FunnelWatch(RaidUnit unit, int tick)
        {
            RaidMember first = Scope(unit).FirstOrDefault(Present);
            HashSet<IntVec3> cells = first == null ? null : MapComponent_RaidDanger.For(first.pawn.Map)?.FunnelCells(unit.force.faction);
            if (cells == null || cells.Count == 0) return;
            HoldCrossers(Scope(unit).Where(m => Present(m) && !cells.Contains(m.pawn.Position)).ToList(), cells, tick);
        }

        /// <summary>The leader's Duty change after contact (design 7, contact drill).</summary>
        public static void Decide(RaidUnit unit, int tick)
        {
            unit.decisionDueTick = -1;
            // The platoon decided to withdraw: no contact drill replaces that order.
            if (!unit.InContact(tick) || unit.force.Plan.withdrawing) return;
            if (unit.state == CommandState.Confused)
            {
                // Nobody leads yet: the order waits for the successor.
                unit.decisionDueTick = System.Math.Max(tick + 1, unit.confusedUntilTick);
                return;
            }
            // Without anyone able to lead, members keep fighting on their own.
            if (unit.state == CommandState.Leaderless) return;
            unit.lastDecisionTick = tick;
            Map map = unit.AllMembers.Select(m => m.pawn).FirstOrDefault(p => p != null && p.Spawned)?.Map;
            if (map == null) return;
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            Faction faction = unit.force.faction;
            bool InFunnel(RaidMember m) => danger != null && danger.InFunnel(faction, m.pawn.Position);
            bool modern = unit.force.doctrine.contactDrill != ContactDrill.AwaitOrders;
            // Step 18: the entry team of a stack-up keeps its slot orders; only a withdrawal (handled above) overrides them.
            List<RaidMember> scope = (modern ? unit.members : Scope(unit)).Where(m => Present(m) && !Stacking(m)).ToList();
            // Step 15: a halt or fire base only where somebody can return the fire. Shot at from beyond
            // weapon range or from behind a wall, the unit closes in instead of standing frozen there.
            bool closeIn = unit.threatCell.IsValid && !RaidPlaybooks.HoldsGround(unit.force)
                && !CanEngage(scope, unit.threatCell, map) && !BehindFunnel(danger, faction, unit.threatCell);

            if (!modern)
            {
                // 1945: the squad leader halts the whole squad where it stands; nobody is pulled
                // forward. Members already inside a funnel fight their way on or out (vanilla).
                foreach (RaidMember m in scope)
                {
                    if (InFunnel(m)) RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, tick);
                    else if (closeIn) RaidDuties.Order(m, RaidOrder.Advance, unit.threatCell, AssaultRadius, tick);
                    else RaidDuties.Order(m, RaidOrder.Hold, m.order == RaidOrder.Hold ? m.orderFocus : HoldPoint(m.pawn, map, danger, faction, unit.threatCell, tick), HoldRadius, tick);
                }
                unit.RecordDecision(closeIn ? "Decide1945: close in (no LOS/range)" : "Decide: halt", tick);
                return;
            }
            // Modern: the hit team becomes a fire base where it is (or closes in when it cannot
            // reach the shooter from there); other teams of the squad not in contact move to a flank.
            var team = scope;
            IntVec3 teamCenter = Center(team.Where(m => !InFunnel(m)).Select(m => m.pawn.Position).ToList(), map, danger, faction, unit.threatCell, tick);
            foreach (RaidMember m in team)
            {
                // The drone operator stays at his launch spot while the drone flies.
                if (RaidDrones.IsOperatorPost(m)) continue;
                if (InFunnel(m)) RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, tick);
                else if (closeIn) RaidDuties.Order(m, RaidOrder.Advance, unit.threatCell, AssaultRadius, tick);
                else if (teamCenter.IsValid) RaidDuties.Order(m, RaidOrder.Support, teamCenter, SupportRadius, tick);
            }
            RaidUnit squad = unit.def.echelon == Echelon.Team && unit.parent != null ? unit.parent : unit;
            unit.RecordDecision(closeIn ? "DecideModern: close in + flank" : "Decide: support", tick);
            // An outpost fights from where it stands; no team leaves it for a flank (N12).
            if (!unit.threatCell.IsValid || RaidPlaybooks.HoldsGround(unit.force)) return;
            MapComponent_RaidTerrain terrain = MapComponent_RaidTerrain.For(map);
            // Teams go to alternate sides of the threat, the platoon's flank side first.
            int side = unit.force.Plan.flankSide;
            foreach (RaidUnit sibling in squad.children)
            {
                if (sibling == unit || sibling.InContact(tick)) continue;
                var others = sibling.members.Where(m => Present(m) && !Stacking(m)).ToList();
                // Step 19: a team still on the squad's march is free for the flank.
                if (others.Count == 0 || others.Any(m => m.order != RaidOrder.None && !m.funnelHold && !m.marchOrder)) continue;
                // A covered, concealed flank sector first; the plain offset point when the terrain has none.
                // Step 19: within reach of the fire base, not across the map.
                IntVec3 flank = terrain?.FindFlankPosition(others[0].pawn.Position, unit.threatCell, teamCenter, faction, side,
                    FlankMaxFromOrigin, FlankMaxFromBase) ?? IntVec3.Invalid;
                if (!flank.IsValid) flank = terrain?.FindFlankPosition(others[0].pawn.Position, unit.threatCell, teamCenter, faction, -side,
                    FlankMaxFromOrigin, FlankMaxFromBase) ?? IntVec3.Invalid;
                if (!flank.IsValid) flank = FlankPoint(others, unit.threatCell, map, danger, faction);
                side = -side;
                if (!flank.IsValid)
                {
                    // Step 19: no flank within reach: the team joins the fire base instead of the Lord's own target.
                    if (!teamCenter.IsValid) continue;
                    foreach (RaidMember m in others)
                        if (!RaidDrones.IsOperatorPost(m) && !InFunnel(m)) RaidDuties.Order(m, RaidOrder.Support, teamCenter, SupportRadius, tick);
                    continue;
                }
                foreach (RaidMember m in others) RaidDuties.Order(m, RaidOrder.Move, flank, MoveRadius, tick);
                string tag = closeIn ? "DecideModern: close in + flank" : "Decide: support+flank";
                unit.RecordDecision(tag, tick);
                squad.RecordDecision(tag, tick);
            }
        }

        public const float EngageRange = 28f;

        /// <summary>
        /// Whether any of the members outside a funnel stands within <see cref="EngageRange"/> of the
        /// threat with a clear line of sight to it. One sight check per member in range, only on a decision.
        /// </summary>
        public static bool CanEngage(List<RaidMember> members, IntVec3 threat, Map map)
        {
            if (!threat.IsValid || map == null) return false;
            for (int i = 0; i < members.Count; i++)
            {
                IntVec3 at = members[i].pawn.Position;
                if (at.InHorDistOf(threat, EngageRange) && GenSight.LineOfSight(at, threat, map, true)) return true;
            }
            return false;
        }

        public const int BlindHoldTicks = 360, BlindNoFireTicks = 150;

        /// <summary>
        /// Step 15: members standing at the focus of a Hold or Support order for
        /// <see cref="BlindHoldTicks"/> without firing for <see cref="BlindNoFireTicks"/>, out of
        /// range of the threat or without sight of it (the enemy moved behind a wall), close in on
        /// it instead of staring at the wall. Members still walking to their position, funnel,
        /// stack-up and breacher holds, the drone operator, pinned members, a lifted fire line,
        /// an outpost and an enemy behind a fatal funnel are left alone.
        /// </summary>
        public static int CloseInIfBlind(RaidUnit unit, List<RaidMember> members, Map map, MapComponent_RaidDanger danger, IntVec3 threat, int tick)
        {
            if (!threat.IsValid || RaidPlaybooks.HoldsGround(unit.force) || unit.force.Plan.rflActive || unit.HasActiveStackUp) return 0;
            bool searched = false;
            int changed = 0;
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (m.order != RaidOrder.Hold && m.order != RaidOrder.Support || m.funnelHold || m.breacherHold || !m.orderFocus.IsValid) continue;
                if (tick - m.orderTick < BlindHoldTicks || tick - m.pawn.mindState.lastAttackTargetTick <= BlindNoFireTicks) continue;
                if (!m.pawn.Position.InHorDistOf(m.orderFocus, m.orderRadius + ArrivalSlack)) continue;
                if (RaidDrones.IsOperatorPost(m) || Pinned(m)) continue;
                IntVec3 at = m.pawn.Position;
                if (at.InHorDistOf(threat, EngageRange) && GenSight.LineOfSight(at, threat, map, true)) continue;
                if (!searched)
                {
                    searched = true;
                    if (BehindFunnel(danger, unit.force.faction, threat)) return 0;
                }
                if (RaidDuties.Order(m, RaidOrder.Advance, threat, AssaultRadius, tick)) changed++;
            }
            if (changed > 0) unit.RecordDecision("CloseIn: blind hold -> advance", tick);
            return changed;
        }

        // ---- Step 15: a breacher does not run ahead of its squad ----

        public const float BreacherLeash = 10f, BreacherRejoin = 8f, BreacherHoldRadius = 3f;
        public const int BreacherLeashTicks = 60, BreacherCombatTicks = 90, BreacherMaxHoldTicks = 600;
        private static DutyDef breachingDuty;

        /// <summary>A member carrying a breaching tool, or one the Lord gave the vanilla breaching duty.</summary>
        public static bool IsBreacher(Pawn pawn)
        {
            if (pawn == null) return false;
            if (CompSledgehammerBreach.WornBy(pawn) != null) return true;
            DutyDef duty = pawn.mindState?.duty?.def;
            if (duty == null) return false;
            breachingDuty ??= DutyDefOf.Breaching;
            return duty == breachingDuty;
        }

        /// <summary>
        /// A breacher left to the Lord's duty that is more than <see cref="BreacherLeash"/> cells
        /// from the centre of the rest of its squad and nearer than that centre to where the squad is
        /// going (the threat, the platoon objective, else its Lord duty focus), and not fighting, holds
        /// where it is until the squad catches up to within <see cref="BreacherRejoin"/> cells (the
        /// centre, or two squadmates), passes it, or <see cref="BreacherMaxHoldTicks"/> go by; it is not
        /// held again for as long. A straggler behind is never held. Only squads with a breacher pay
        /// more than a member scan.
        /// </summary>
        public static int HoldSoloBreachers(RaidUnit unit, int tick)
        {
            if (unit.def.echelon == Echelon.Platoon || unit.force.Plan.withdrawing) return 0;
            if (unit.HasActiveStackUp && unit.StackUp.stage == StackUpStage.Execute) return 0;
            RaidMember breacher = null;
            int sx = 0, sz = 0, others = 0, changed = 0;
            List<RaidMember> breachers = null;
            for (int u = -1; u < unit.children.Count; u++)
            {
                List<RaidMember> list = u < 0 ? unit.members : unit.children[u].members;
                for (int i = 0; i < list.Count; i++)
                {
                    RaidMember m = list[i];
                    if (!Present(m)) continue;
                    if (m.breacherHold || IsBreacher(m.pawn))
                    {
                        if (breacher == null) breacher = m;
                        else (breachers ??= new List<RaidMember> { breacher }).Add(m);
                        continue;
                    }
                    sx += m.pawn.Position.x; sz += m.pawn.Position.z; others++;
                }
            }
            if (breacher == null) return 0;
            List<RaidMember> all = breachers ?? new List<RaidMember>(1) { breacher };
            // Where the squad is going: the threat in contact, the platoon's objective, else the breacher's own Lord duty focus.
            IntVec3 goal = ThreatOf(unit, tick);
            if (!goal.IsValid) goal = unit.force.Plan.objectiveCell;
            for (int b = 0; b < all.Count; b++)
            {
                RaidMember m = all[b];
                bool stacking = unit.HasActiveStackUp && unit.StackUp.entryTeam.Contains(m);
                IntVec3 to = goal.IsValid ? goal : m.breacherHold ? m.breacherGoal : m.pawn.mindState.duty?.focus.Cell ?? IntVec3.Invalid;
                var center = others > 0 ? new IntVec3(sx / others, 0, sz / others) : IntVec3.Invalid;
                IntVec3 at = m.pawn.Position;
                // Ahead: nearer the goal than the rest of the squad. A straggler behind is never held back.
                bool ahead = to.IsValid && center.IsValid && at.DistanceToSquared(to) < center.DistanceToSquared(to);
                if (m.breacherHold)
                {
                    bool caughtUp = at.InHorDistOf(center, BreacherRejoin) || SquadmatesNear(unit, m, BreacherRejoin) >= 2;
                    if (others < 2 || stacking || caughtUp || !ahead || tick - m.orderTick >= BreacherMaxHoldTicks)
                    {
                        RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, tick);
                        m.breacherReleaseTick = tick;
                        unit.RecordDecision(caughtUp ? "Breacher: squad caught up" : "Breacher: released", tick);
                        changed++;
                    }
                    continue;
                }
                if (others < 2 || stacking || !ahead || m.order != RaidOrder.None || at.InHorDistOf(center, BreacherLeash)) continue;
                if (tick - m.breacherReleaseTick < BreacherMaxHoldTicks) continue;
                if (tick - m.pawn.mindState.lastAttackTargetTick <= BreacherCombatTicks) continue;
                if (RaidDuties.Order(m, RaidOrder.Hold, at, BreacherHoldRadius, tick, breacherHold: true))
                {
                    m.breacherGoal = to;
                    unit.RecordDecision("Breacher: wait for squad", tick);
                    changed++;
                }
            }
            return changed;
        }

        private static int SquadmatesNear(RaidUnit unit, RaidMember breacher, float radius)
        {
            int near = 0;
            IntVec3 at = breacher.pawn.Position;
            for (int u = -1; u < unit.children.Count; u++)
            {
                List<RaidMember> list = u < 0 ? unit.members : unit.children[u].members;
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != breacher && Present(list[i]) && list[i].pawn.Position.InHorDistOf(at, radius)) near++;
            }
            return near;
        }

        /// <summary>
        /// Every review: contact orders end when the squad's contact is over; members who have
        /// not entered a fatal funnel but are about to walk through it are kept outside, and
        /// let go again once a detour exists.
        /// </summary>
        public static void Review(RaidUnit unit, int tick)
        {
            var members = Scope(unit).Where(Present).ToList();
            if (members.Count == 0) return;
            Map map = members[0].pawn.Map;
            PruneSituations(unit, tick);
            ScanSight(members, map, tick);
            // Doctrine raids path around remembered danger.
            LordToil toil = members[0].pawn.GetLord()?.CurLordToil;
            if (toil != null) toil.useAvoidGrid = true;
            // The sector picture is built (time-sliced) while the raid is on the map, ready for contact.
            MapComponent_RaidTerrain terrain = MapComponent_RaidTerrain.For(map);
            terrain?.EnsureInitialized();
            // Smoke and frag orders to one carrier each (design 3.3); the withdrawal is screened too.
            RaidOrdnance.Review(unit, members, map, tick);
            // Step 16: a fire line left without an objective is cleared.
            RaidFireControl.ValidateFireLine(unit.force.Plan, map);
            // Withdrawing: the squad keeps watching, but nothing replaces the withdrawal order.
            if (unit.force.Plan.withdrawing) return;
            TrackArrivals(members, tick);
            HoldSoloBreachers(unit, tick);
            EndWonContact(unit, members, map, tick);
            bool contact = unit.SelfAndDescendants.Any(u => u.InContact(tick));
            // Step 16: at the colony's walls with nobody shooting, the squad stacks up on a room instead
            // of taking the standing orders below.
            bool assault = !contact && AssaultBuilding(unit, members, map, tick);
            if (!contact && !assault)
            {
                // A patrol that reached its waypoint goes on now, not at the platoon's next cycle.
                if (unit.force.Plan.mission == RaidMissionKind.Patrol && RaidPlaybooks.CheckPatrolArrival(unit.force, tick))
                    unit.RecordDecision("NoContact: patrol", tick);
                // Out of contact the mission's standing order applies (N12); without one, the Lord's duty.
                bool mission = RaidPlaybooks.TryIdleOrder(unit.force, out RaidOrder idleOrder, out IntVec3 idleFocus, out float idleRadius);
                // Step 19: an assault squad marches as one body to one way in instead of scattering after the Lord's targets.
                if (mission || !AdvanceCohesively(unit, members, map, tick))
                {
                    bool changed = false;
                    // The drone operator's post is the drone brain's to give and take back.
                    foreach (RaidMember m in members)
                    {
                        if (m.funnelHold || m.breacherHold || RaidDrones.IsOperatorPost(m)) continue;
                        if (mission) changed |= RaidDuties.Order(m, idleOrder, idleFocus, idleRadius, tick);
                        else if (m.order != RaidOrder.None) changed |= RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, tick);
                    }
                    if (changed && !mission) unit.funnelCloseWatchUntilTick = tick + FunnelCloseWatchDuration;
                    // Step 20: the march's own release reason (recorded this tick) is kept in the log.
                    if (changed && (mission || unit.lastDecisionReasonTick != tick))
                        unit.RecordDecision(mission ? NoContactTag(unit.force.Plan.mission) : "NoContact: return to Lord", tick);
                }
            }
            else if (contact)
            {
                // Step 19: the march ends with the contact; the drill and the maneuver give the orders now.
                EndMarch(members, tick);
                if (terrain != null && !RaidPlaybooks.HoldsGround(unit.force)) Maneuver(unit, members, map, terrain, tick);
                RecoverStaleMoves(unit, members, map, tick);
            }

            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            Faction faction = unit.force.faction;
            HashSet<IntVec3> cells = danger?.FunnelCells(faction);
            if (cells == null || cells.Count == 0)
            {
                foreach (RaidMember m in members)
                    if (m.funnelHold) RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, tick);
                return;
            }
            var outside = new List<RaidMember>();
            foreach (RaidMember m in members)
            {
                // Already inside: no order holds them there; they fight on or come out (vanilla).
                if (!cells.Contains(m.pawn.Position)) outside.Add(m);
                else if (m.order != RaidOrder.None) RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, tick);
            }
            if (outside.Count == 0) return;
            HoldCrossers(outside, cells, tick);
            // Held members go again once a path to where they were heading avoids every
            // funnel (the funnel is painted high, so a detour is taken when one exists).
            ReleaseHeld(unit, outside, map, cells, tick);
        }

        public const int WonQuietTicks = 90, WonObservers = 4;
        private static readonly HashSet<int> knownEnemies = new HashSet<int>();

        /// <summary>
        /// Step 26: every enemy the squad knew of is dead or down, it looks at the place the threat was and sees nobody
        /// left, and nobody has shot at it for <see cref="WonQuietTicks"/>: the contact is over now, not when its memory
        /// runs out, so the squad goes on instead of maneuvering against a body. At most <see cref="WonObservers"/>
        /// members look, and only in a contact that has gone quiet.
        /// </summary>
        public static bool EndWonContact(RaidUnit unit, List<RaidMember> members, Map map, int tick)
        {
            if (unit.def.echelon == Echelon.Platoon) return false;
            IntVec3 threat = ThreatOf(unit, tick);
            if (!threat.IsValid || !threat.InBounds(map)) return false;
            knownEnemies.Clear();
            for (int u = -1; u < unit.children.Count; u++)
            {
                RaidUnit part = u < 0 ? unit : unit.children[u];
                if (part.InContact(tick) && tick - part.lastContactTick < WonQuietTicks) return false;
                List<ContactTrack> contacts = part.Situation.contacts;
                for (int i = 0; i < contacts.Count; i++) knownEnemies.Add(contacts[i].targetId);
            }
            List<IAttackTarget> targets = map.attackTargetsCache.GetPotentialTargetsFor(members[0].pawn);
            bool Live(Thing thing) => thing != null && thing.Spawned && thing.Map == map && !(thing is Pawn p && (p.Dead || p.Downed));
            for (int i = 0; i < targets.Count; i++)
                if (Live(targets[i].Thing) && knownEnemies.Contains(targets[i].Thing.thingIDNumber)) return false;
            int observers = 0;
            for (int m = 0; m < members.Count && observers < WonObservers; m++)
            {
                IntVec3 at = members[m].pawn.Position;
                if (!at.InHorDistOf(threat, EngageRange) || !GenSight.LineOfSight(at, threat, map, true)) continue;
                observers++;
                for (int i = 0; i < targets.Count; i++)
                    if (Live(targets[i].Thing) && targets[i].Thing.Position.InHorDistOf(at, EngageRange) && GenSight.LineOfSight(at, targets[i].Thing.Position, map, true)) return false;
            }
            if (observers == 0) return false;
            unit.EndContact();
            unit.RecordDecision("Contact: won", tick);
            return true;
        }

        public const int FunnelPathChecksPerReview = 4;
        public const float FunnelSamePlaceRadius = 4f;

        /// <summary>
        /// Step 26: each held member goes on his own way only: one already through the passage has a clear path to
        /// the goal, those still before it do not. Members standing together with one goal share a path search; at
        /// most <see cref="FunnelPathChecksPerReview"/> are made per review, for those who waited longest.
        /// </summary>
        private static void ReleaseHeld(RaidUnit unit, List<RaidMember> outside, Map map, HashSet<IntVec3> cells, int tick)
        {
            List<RaidMember> held = outside.Where(m => m.funnelHold && m.funnelGoal.IsValid).OrderBy(m => m.funnelCheckTick).ToList();
            if (held.Count == 0) return;
            int checks = 0;
            bool released = false;
            var done = new bool[held.Count];
            for (int k = 0; k < held.Count && checks < FunnelPathChecksPerReview; k++)
            {
                if (done[k]) continue;
                checks++;
                IntVec3 from = held[k].pawn.Position, goal = held[k].funnelGoal;
                bool clear = PathAvoids(held[k].pawn, goal, cells);
                for (int j = 0; j < held.Count; j++)
                {
                    IntVec3 at = held[j].pawn.Position;
                    if (j != k && (done[j] || held[j].funnelGoal != goal || !at.InHorDistOf(from, FunnelSamePlaceRadius) || !GenSight.LineOfSight(from, at, map, true))) continue;
                    done[j] = true;
                    held[j].funnelCheckTick = tick;
                    if (clear) released |= RaidDuties.Order(held[j], RaidOrder.None, IntVec3.Invalid, 0f, tick);
                }
            }
            if (!released) return;
            unit.funnelCloseWatchUntilTick = tick + FunnelCloseWatchDuration;
            unit.RecordDecision("FunnelRelease: detour found", tick);
        }

        private static string NoContactTag(RaidMissionKind mission)
        {
            switch (mission)
            {
                case RaidMissionKind.Patrol: return "NoContact: patrol";
                case RaidMissionKind.Outpost: return "NoContact: outpost";
                case RaidMissionKind.Sabotage: return "NoContact: sabotage";
                case RaidMissionKind.Ambush: return "NoContact: ambush";
                default: return "NoContact: mission";
            }
        }

        // ---- Step 19: one squad, one way in ----

        public const float MarchLeg = 18f, MarchFinalLeg = 22f, MarchLegReached = 10f, MarchRadius = 6f, MarchAheadMargin = 10f,
            MarchVanguardLeash = 12f, MarchWaitRadius = 4f, ApproachArrived = 12f, ApproachBreachNear = 12f,
            ApproachStaging = 3f, ApproachObjectiveWeight = 0.5f;
        public const int ApproachMinMembers = 4, ApproachIdleTicks = 1200, ApproachBarrierCandidates = 10;

        /// <summary>The members still on the squad's march go back to the Lord's duty (contact began).</summary>
        private static void EndMarch(List<RaidMember> members, int tick)
        {
            for (int i = 0; i < members.Count; i++)
                if (members[i].marchOrder) RaidDuties.Order(members[i], RaidOrder.None, IntVec3.Invalid, 0f, tick);
        }

        /// <summary>
        /// Step 19: out of contact, an assault squad under the Lord's colony assault (a deliberate or
        /// hasty attack) marches as one body to one way in instead of each member taking the Lord's
        /// own target. The approach is picked once and kept: the colony objective when the squad's
        /// leader reaches it without breaking anything, else the one breachable wall or door nearest
        /// the squad (and toward the objective) with a through side, staged a few cells outside it.
        /// Step 20: an objective reached only by a long detour or through a fatal funnel counts as walled off.
        /// The squad moves in legs of <see cref="MarchLeg"/> cells from its median position on Advance
        /// (it still fires on what it sees); a member more than <see cref="MarchVanguardLeash"/> cells
        /// ahead waits in cover for one review. At the wall, the whole squad stacks up on it
        /// (<see cref="BreachPerimeter"/>), or on another wall or door within <see cref="AlternateBarrierRadius"/>;
        /// at an open objective, on the nearest wall or door within <see cref="ArrivalBreachRadius"/> in the way.
        /// When no stack-up begins the squad advances together on its objective; only at an objective with
        /// nothing to break does the Lord's assault take over for <see cref="ApproachIdleTicks"/>. Returns whether the squad's
        /// orders are the march's. Runs on the 180-tick review only; a colony with no buildings, a
        /// squad of fewer than <see cref="ApproachMinMembers"/> or another Lord keeps the Lord's duty.
        /// </summary>
        /// <summary>
        /// Step 22: the Lord's colony assault in any of its forms: the plain assault, the sappers'
        /// dig-in and the breachers' assault. The squad's approach and stack-up run under each.
        /// </summary>
        public static bool IsColonyAssaultToil(LordToil toil) =>
            toil is LordToil_AssaultColony || toil is LordToil_AssaultColonySappers || toil is LordToil_AssaultColonyBreaching;

        public static bool AdvanceCohesively(RaidUnit unit, List<RaidMember> members, Map map, int tick)
        {
            OperationPlan plan = unit.force.Plan;
            if (unit.def.echelon != Echelon.Squad || plan.withdrawing || RaidPlaybooks.HoldsGround(unit.force)) return false;
            if (plan.mission != RaidMissionKind.DeliberateAttack && plan.mission != RaidMissionKind.HastyAttack) return false;
            if (tick < unit.approachIdleUntilTick || members.Count == 0) return false;
            if (!IsColonyAssaultToil(members[0].pawn.GetLord()?.CurLordToil))
            {
                if (unit.approachTarget.IsValid) { unit.ClearApproach(); unit.RecordDecision("Approach: not a colony assault", tick); }
                return false;
            }
            var marchers = new List<RaidMember>(members.Count);
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (m.funnelHold || m.breacherHold || m.order == RaidOrder.Withdraw || RaidDrones.IsOperatorPost(m) || m.pawn.Map != map) continue;
                marchers.Add(m);
            }
            if (marchers.Count < ApproachMinMembers)
            {
                if (unit.approachTarget.IsValid) { unit.ClearApproach(); unit.RecordDecision("Approach: too few (" + marchers.Count + ")", tick); }
                return false;
            }
            IntVec3 center = MedianCell(marchers);
            Pawn walker = Leads(unit) && unit.leader.Map == map ? unit.leader : marchers[0].pawn;
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            // The wall the squad was going to break is gone (or open): a new approach from here.
            if (unit.approachBarrier.IsValid && !RaidStackUp.BarrierStands(RaidStackUp.Barrier(unit.approachBarrier, map)))
            {
                // Step 23: the hole it left is kept in mind, so the squad goes through it rather than breaking the next wall.
                if (unit.approachBarrier.Walkable(map))
                {
                    unit.lastBreachedCell = unit.approachBarrier;
                    unit.lastBreachedTick = tick;
                }
                unit.ClearApproach();
            }
            // Step 23: the stack-up broke a wall beside the approach's own (a shifted or alternate segment): that wall
            // is not broken too; the approach is picked again, through the hole.
            else if (unit.approachBarrier.IsValid && unit.approachBarrier.InHorDistOf(unit.lastBreachedCell, BreachHoleRadius) && OpenHole(unit, walker, map, tick))
                unit.ClearApproach();
            if (!unit.approachTarget.IsValid && !PickApproach(unit, center, walker, map, danger, IntVec3.Invalid, tick))
            {
                // Step 20: no way in found from the colony objective: the nearest wall or door into an uncleared room
                // within reach is stacked on before the squad is handed to the Lord.
                Building wall = NearestBreachable(unit, center, ArrivalBreachRadius, IntVec3.Invalid, null, walker, map, danger, tick);
                if (wall != null && BreachPerimeter(unit, members, map, danger, wall, tick, out _) && unit.HasActiveStackUp)
                {
                    unit.approachBarrier = unit.StackUp.barrier?.Position ?? wall.Position;
                    unit.approachTarget = unit.approachBarrier;
                    unit.RecordDecision("Approach: arrival stack up", tick);
                    return true;
                }
                // Nothing to break here: the next uncleared indoor room, else the nearest wall or door into one
                // further out, marched to together.
                IntVec3 next = NextObjective(unit, center, map, MapComponent_RaidRoomClear.For(map), tick);
                bool onward = next.IsValid && PickApproach(unit, center, walker, map, danger, next, tick);
                if (!onward)
                {
                    Building far = NearestBreachable(unit, center, ArrivalBreachRadius * 2f, IntVec3.Invalid, null, walker, map, danger, tick);
                    if (far != null && BreachSide(far.Position, walker, map, out IntVec3 dir, out _))
                    {
                        unit.approachBarrier = far.Position;
                        unit.approachTarget = StagingCell(far.Position, dir, walker, map);
                        unit.marchPoint = IntVec3.Invalid;
                        onward = true;
                    }
                }
                if (!onward)
                {
                    unit.RecordDecision("Approach: no way in", tick);
                    return ReleaseApproach(unit, tick);
                }
                unit.RecordDecision("Approach: next room", tick);
            }
            if (unit.approachBarrier.IsValid)
            {
                // At the wall: the whole squad stacks up on this one barrier.
                int near = 0;
                bool breacherNear = false;
                for (int i = 0; i < marchers.Count; i++)
                {
                    if (!marchers[i].pawn.Position.InHorDistOf(unit.approachBarrier, ApproachBreachNear)) continue;
                    near++;
                    breacherNear |= IsBreacher(marchers[i].pawn);
                }
                if (near >= 2 || breacherNear)
                {
                    Building barrier = RaidStackUp.Barrier(unit.approachBarrier, map);
                    if (BreachPerimeter(unit, members, map, danger, barrier, tick, out string why) && unit.HasActiveStackUp)
                    {
                        unit.RecordDecision("Approach: stack up on " + (barrier is Building_Door ? "door" : "wall"), tick);
                        return true;
                    }
                    // Step 20: nobody in the leader's voice yet: the squad closes up on the staging cell and stacks up
                    // at the next review. Otherwise one other wall or door near this one, and failing that the squad
                    // keeps together on its objective; it is never handed to the Lord's assault at the wall.
                    if (why != "no team")
                    {
                        Building other = NearestBreachable(unit, unit.approachBarrier, AlternateBarrierRadius, unit.approachObjective, barrier, walker, map, danger, tick);
                        if (other != null && BreachPerimeter(unit, members, map, danger, other, tick, out _) && unit.HasActiveStackUp)
                        {
                            unit.approachBarrier = unit.StackUp.barrier?.Position ?? other.Position;
                            unit.RecordDecision("Approach: stack up on " + (other is Building_Door ? "door" : "wall"), tick);
                            return true;
                        }
                        unit.RecordDecision("Approach: no stack-up (" + why + ")", tick);
                        return AdvanceOnObjective(unit, marchers, walker, tick, "Approach: advance on objective");
                    }
                }
            }
            else if (center.InHorDistOf(unit.approachTarget, ApproachArrived))
            {
                // Step 20: at the colony, the one wall or door in the way is stacked on before anything else.
                Building wall = NearestBreachable(unit, center, ArrivalBreachRadius, unit.approachObjective, null, walker, map, danger, tick);
                if (wall != null && BreachPerimeter(unit, members, map, danger, wall, tick, out _) && unit.HasActiveStackUp)
                {
                    unit.approachBarrier = unit.StackUp.barrier?.Position ?? wall.Position;
                    // Step 25: a stack-up that falls through closes up on this wall again, not on the last target behind the squad.
                    if (BreachSide(unit.approachBarrier, walker, map, out IntVec3 side, out _)) unit.approachTarget = StagingCell(unit.approachBarrier, side, walker, map);
                    unit.RecordDecision("Approach: arrival stack up", tick);
                    return true;
                }
                if (unit.approachObjective.IsValid && !center.InHorDistOf(unit.approachObjective, ApproachObjectiveRadius))
                    return AdvanceOnObjective(unit, marchers, walker, tick, "Approach: advance on objective");
                // At the objective with nothing to break: the room it stands in is checked, and the squad goes on
                // together to the nearest uncleared indoor room; with none left the Lord's assault takes over.
                MapComponent_RaidRoomClear rooms = MapComponent_RaidRoomClear.For(map);
                Room here = center.GetRoom(map);
                if (rooms != null && here != null && !here.PsychologicallyOutdoors && !here.IsDoorway) rooms.CheckAndMarkCleared(unit, here, map, tick);
                IntVec3 next = NextObjective(unit, center, map, rooms, tick);
                unit.ClearApproach();
                if (!next.IsValid || !PickApproach(unit, center, walker, map, danger, next, tick))
                {
                    unit.RecordDecision("Approach: arrived", tick);
                    return ReleaseApproach(unit, tick);
                }
                unit.RecordDecision("Approach: next room", tick);
            }
            // The next leg once the body of the squad has reached the current one.
            if (!unit.marchPoint.IsValid || center.InHorDistOf(unit.marchPoint, MarchLegReached))
                unit.marchPoint = MarchLegPoint(center, unit.approachTarget, walker, map);
            // Step 24: a modern squad moves by fireteams, each with its own part, the headquarters with the overwatch.
            if (unit.force.doctrine.contactDrill != ContactDrill.AwaitOrders && unit.children.Count >= 2
                && FireteamMarch(unit, marchers, center, map, danger, tick)) return true;
            IntVec3 goal = unit.approachTarget;
            float centerToGoal = center.DistanceTo(goal);
            Faction faction = unit.force.faction;
            bool changed = false;
            for (int i = 0; i < marchers.Count; i++)
            {
                RaidMember m = marchers[i];
                IntVec3 at = m.pawn.Position;
                bool ahead = at.DistanceTo(goal) < centerToGoal - MarchAheadMargin && !at.InHorDistOf(center, MarchVanguardLeash);
                if (ahead)
                {
                    // The vanguard waits in cover for the main body to catch up.
                    if (m.order == RaidOrder.Hold && m.marchOrder) continue;
                    IntVec3 wait = SafeCoverPoint(at, map, danger, faction, IntVec3.Invalid, tick, MarchWaitRadius);
                    changed |= RaidDuties.Order(m, RaidOrder.Hold, wait.IsValid ? wait : at, MarchWaitRadius, tick);
                }
                else changed |= RaidDuties.Order(m, RaidOrder.Advance, unit.marchPoint, MarchRadius, tick);
                m.marchOrder = true;
            }
            if (changed) unit.RecordDecision("Approach: cohesive march", tick);
            return true;
        }

        // The march hands the squad back to the Lord's assault for a while.
        private static bool ReleaseApproach(RaidUnit unit, int tick)
        {
            unit.ClearApproach();
            unit.approachIdleUntilTick = tick + ApproachIdleTicks;
            return false;
        }

        // ---- Step 24: the modern squad marches by fireteams ----

        public const float FireteamRadius = 5f, FireteamOverwatchBack = 7f, FireteamFlankBack = 4f, FireteamFlankSide = 8f,
            FireteamFlankMaxFromLead = 16f, FireteamPointSearch = 5f, FireteamSupportRange = 14f, FireteamKeepFocus = 3f;

        /// <summary>
        /// Step 24: a modern squad's march leg by fireteams. The fireteam nearest the approach target
        /// leads onto the march point (its vanguard waits in cover beyond <see cref="MarchVanguardLeash"/>);
        /// the next one takes overwatch <see cref="FireteamOverwatchBack"/> cells behind it, in cover, on
        /// Support once within <see cref="FireteamSupportRange"/> of the target; a third secures the
        /// called flank side, <see cref="FireteamFlankBack"/> back and <see cref="FireteamFlankSide"/> out.
        /// The headquarters (and the drone operator between flights) moves with the overwatch, never ahead.
        /// False with fewer than two fireteams on the march: the squad then marches as one body.
        /// Two cover searches per review; a focus within <see cref="FireteamKeepFocus"/> of the new one is kept.
        /// </summary>
        public static bool FireteamMarch(RaidUnit unit, List<RaidMember> marchers, IntVec3 center, Map map, MapComponent_RaidDanger danger, int tick)
        {
            var teams = new List<List<RaidMember>>(unit.children.Count);
            var assigned = new bool[marchers.Count];
            for (int c = 0; c < unit.children.Count; c++)
            {
                List<RaidMember> list = null;
                for (int i = 0; i < marchers.Count; i++)
                {
                    if (marchers[i].unit != unit.children[c]) continue;
                    (list ??= new List<RaidMember>(unit.children[c].members.Count)).Add(marchers[i]);
                    assigned[i] = true;
                }
                if (list != null) teams.Add(list);
            }
            if (teams.Count < 2) return false;
            IntVec3 goal = unit.approachTarget, lead = unit.marchPoint;
            // The lead is the fireteam nearest the target; overwatch and flank by the same order.
            teams = teams.OrderBy(t => TeamCentroid(t).DistanceToSquared(goal)).ToList();

            float dx = goal.x - center.x, dz = goal.z - center.z;
            float len = System.MathF.Sqrt(dx * dx + dz * dz);
            if (len < 1f) { dx = lead.x - center.x; dz = lead.z - center.z; len = System.MathF.Sqrt(dx * dx + dz * dz); }
            if (len < 1f) { dx = 0f; dz = 1f; len = 1f; }
            dx /= len; dz /= len;
            Faction faction = unit.force.faction;
            int side = unit.force.Plan.flankSide < 0 ? -1 : 1;
            var overwatchRaw = new IntVec3(lead.x - (int)System.MathF.Round(dx * FireteamOverwatchBack), 0, lead.z - (int)System.MathF.Round(dz * FireteamOverwatchBack));
            IntVec3 overwatch = FireteamPoint(overwatchRaw, map, danger, faction, teams[1][0].pawn.Position, tick);
            if (!overwatch.IsValid) overwatch = lead;
            IntVec3 flank = overwatch;
            if (teams.Count >= 3)
            {
                // Back along the march and out to the called side (+1 right of the march direction: (dz, -dx)).
                var flankRaw = new IntVec3(lead.x - (int)System.MathF.Round(dx * FireteamFlankBack - dz * FireteamFlankSide * side), 0,
                    lead.z - (int)System.MathF.Round(dz * FireteamFlankBack + dx * FireteamFlankSide * side));
                IntVec3 c = FireteamPoint(flankRaw, map, danger, faction, teams[2][0].pawn.Position, tick);
                if (c.IsValid && c.InHorDistOf(lead, FireteamFlankMaxFromLead)) flank = c;
            }
            RaidOrder overwatchOrder = overwatch.InHorDistOf(goal, FireteamSupportRange) ? RaidOrder.Support : RaidOrder.Advance;

            bool changed = false;
            void Assign(RaidMember m, RaidOrder order, IntVec3 focus)
            {
                if (!(m.marchOrder && m.order == order && m.orderFocus.IsValid && m.orderFocus.InHorDistOf(focus, FireteamKeepFocus)))
                    changed |= RaidDuties.Order(m, order, focus, FireteamRadius, tick);
                m.marchOrder = true;
            }
            // The lead fireteam: the march point; one run too far ahead of the squad waits in cover.
            float centerToGoal = center.DistanceTo(goal);
            foreach (RaidMember m in teams[0])
            {
                IntVec3 at = m.pawn.Position;
                if (at.DistanceTo(goal) < centerToGoal - MarchAheadMargin && !at.InHorDistOf(center, MarchVanguardLeash))
                {
                    if (m.order == RaidOrder.Hold && m.marchOrder) continue;
                    IntVec3 wait = SafeCoverPoint(at, map, danger, faction, IntVec3.Invalid, tick, MarchWaitRadius);
                    changed |= RaidDuties.Order(m, RaidOrder.Hold, wait.IsValid ? wait : at, MarchWaitRadius, tick);
                    m.marchOrder = true;
                }
                else
                {
                    changed |= RaidDuties.Order(m, RaidOrder.Advance, lead, FireteamRadius, tick);
                    m.marchOrder = true;
                }
            }
            foreach (RaidMember m in teams[1]) Assign(m, overwatchOrder, overwatch);
            for (int t = 2; t < teams.Count; t++)
                foreach (RaidMember m in teams[t]) Assign(m, t == 2 && flank != overwatch ? RaidOrder.Advance : overwatchOrder, t == 2 ? flank : overwatch);
            // The headquarters (and anyone outside the fireteams) with the overwatch.
            for (int i = 0; i < marchers.Count; i++)
                if (!assigned[i]) Assign(marchers[i], overwatchOrder, overwatch);
            if (changed) unit.RecordDecision("Approach: fireteam march", tick);
            return true;
        }

        private static IntVec3 TeamCentroid(List<RaidMember> team)
        {
            int x = 0, z = 0;
            for (int i = 0; i < team.Count; i++) { x += team[i].pawn.Position.x; z += team[i].pawn.Position.z; }
            return new IntVec3(x / team.Count, 0, z / team.Count);
        }

        // Step 24: a fireteam's place near the raw point, in the best cover within FireteamPointSearch cells, reachable from the team.
        private static IntVec3 FireteamPoint(IntVec3 raw, Map map, MapComponent_RaidDanger danger, Faction faction, IntVec3 from, int tick)
        {
            var c = new IntVec3(System.Math.Clamp(raw.x, 0, map.Size.x - 1), 0, System.Math.Clamp(raw.z, 0, map.Size.z - 1));
            IntVec3 p = SafeCoverPoint(c, map, danger, faction, IntVec3.Invalid, tick, FireteamPointSearch, from);
            return p.IsValid && map.reachability.CanReach(from, p, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly) ? p : IntVec3.Invalid;
        }

        private static IntVec3 MedianCell(List<RaidMember> list)
        {
            int n = list.Count;
            var xs = new int[n];
            var zs = new int[n];
            for (int i = 0; i < n; i++) { xs[i] = list[i].pawn.Position.x; zs[i] = list[i].pawn.Position.z; }
            System.Array.Sort(xs);
            System.Array.Sort(zs);
            return new IntVec3(xs[n / 2], 0, zs[n / 2]);
        }

        /// <summary>
        /// The squad's one approach: the platoon's objective, else the colony building nearest the
        /// squad (walls and doors only when nothing else stands). Reached without breaking anything:
        /// that is the target. Walled off: the breachable colony wall or door nearest the squad and
        /// toward the objective that has a through side, its staging cell outside. False when the
        /// colony has no buildings or no wall can be broken.
        /// One pass over the colony's buildings and at most <see cref="ApproachBarrierCandidates"/>
        /// reach checks, once per pick.
        /// </summary>
        private static bool PickApproach(RaidUnit unit, IntVec3 center, Pawn walker, Map map, MapComponent_RaidDanger danger, IntVec3 objective, int tick)
        {
            List<Building> colony = map.listerBuildings.allBuildingsColonist;
            if (colony.Count == 0) return false;
            Faction faction = unit.force.faction;
            if (!objective.IsValid) objective = ColonyObjective(unit, center, map);
            if (!objective.IsValid) return false;
            // Step 20: reached only by a long walk around the walls (or through a fatal funnel), the squad
            // breaks in on its own side instead; with no wall to break it still takes the long way.
            bool reach = walker.CanReach(objective, PathEndMode.Touch, Danger.Deadly);
            if (reach && DirectPath(walker, objective, map, danger, faction))
                return OpenApproach(unit, objective);
            // Step 23: through the hole the squad just broke, never by breaking the wall beside it: on to the
            // objective when the hole leads there.
            bool hole = OpenHole(unit, walker, map, tick);
            if (hole && reach) return OpenApproach(unit, objective);
            // Step 25: still walled off behind the hole, the next barrier is picked as seen from the hole, and only one that
            // leads beyond what the hole opened. Before a breach, a wall the squad could walk round still counts (Step 20).
            IntVec3 from = hole ? unit.lastBreachedCell : center;
            Dictionary<Room, bool> reached = hole ? new Dictionary<Room, bool>() : null;
            // Walled off: the best few barriers by distance from the squad and toward the objective.
            var cells = new IntVec3[ApproachBarrierCandidates];
            var scores = new float[ApproachBarrierCandidates];
            int count = 0;
            for (int i = 0; i < colony.Count; i++)
            {
                Building b = colony[i];
                if (!b.Spawned || b.Map != map || RaidStackUp.Barrier(b.Position, map) != b) continue;
                if (danger != null && danger.InFunnel(faction, b.Position)) continue;
                if (reached != null && !LeadsBeyondReach(b.Position, walker, map, reached)) continue;
                float score = System.MathF.Sqrt(b.Position.DistanceToSquared(from)) + ApproachObjectiveWeight * System.MathF.Sqrt(b.Position.DistanceToSquared(objective));
                int pos = count;
                while (pos > 0 && scores[pos - 1] > score) pos--;
                if (pos >= ApproachBarrierCandidates) continue;
                for (int k = System.Math.Min(count, ApproachBarrierCandidates - 1); k > pos; k--) { cells[k] = cells[k - 1]; scores[k] = scores[k - 1]; }
                cells[pos] = b.Position;
                scores[pos] = score;
                if (count < ApproachBarrierCandidates) count++;
            }
            for (int i = 0; i < count; i++)
            {
                IntVec3 at = cells[i];
                if (!BreachSide(at, walker, map, out IntVec3 dir, out IntVec3 interior)) continue;
                // Only a way in: through it the squad is nearer the objective than on its own side.
                if (interior.DistanceToSquared(objective) >= (at - dir).DistanceToSquared(objective)) continue;
                // Step 20: into an indoor room, or onto a far side the squad cannot walk to around it, or only by a
                // long detour or through a fatal funnel (a free-standing wall is no barrier).
                Room room = interior.GetRoom(map);
                bool indoor = room != null && !room.PsychologicallyOutdoors && !room.IsDoorway;
                if (!indoor && walker.CanReach(interior, PathEndMode.OnCell, Danger.Deadly) && DirectPath(walker, interior, map, danger, faction)) continue;
                if (hole && walker.CanReach(interior, PathEndMode.OnCell, Danger.Deadly)) continue;
                unit.approachTarget = StagingCell(at, dir, walker, map);
                unit.approachBarrier = at;
                unit.approachObjective = objective;
                unit.marchPoint = IntVec3.Invalid;
                return true;
            }
            if (hole)
            {
                // Nothing beyond the hole to break: the squad closes up on the hole itself.
                OpenApproach(unit, objective);
                unit.approachTarget = unit.lastBreachedCell;
                return true;
            }
            // A long way round but nothing to break: the squad still walks it together.
            return reach && OpenApproach(unit, objective);
        }

        /// <summary>The cell the squad gathers on before a barrier: <see cref="ApproachStaging"/> cells outside it, else right at it.</summary>
        private static IntVec3 StagingCell(IntVec3 at, IntVec3 dir, Pawn walker, Map map)
        {
            var staging = new IntVec3(at.x - dir.x * (int)ApproachStaging, 0, at.z - dir.z * (int)ApproachStaging);
            return staging.InBounds(map) && staging.Standable(map) && walker.CanReach(staging, PathEndMode.OnCell, Danger.Deadly) ? staging : at - dir;
        }

        /// <summary>
        /// Step 25: whether a wall or door has a walkable side the walker cannot reach. The sides with nothing new
        /// behind them (a perimeter already broken through) would otherwise fill the few candidate places.
        /// One reach check per room, kept in <paramref name="reached"/> for the pick.
        /// </summary>
        private static bool LeadsBeyondReach(IntVec3 at, Pawn walker, Map map, Dictionary<Room, bool> reached)
        {
            for (int d = 0; d < 4; d++)
            {
                IntVec3 n = at + GenAdj.CardinalDirections[d];
                if (!n.InBounds(map) || !n.Walkable(map)) continue;
                Room room = n.GetRoom(map);
                if (room == null || room.IsDoorway) continue;
                if (!reached.TryGetValue(room, out bool inReach)) reached[room] = inReach = walker.CanReach(n, PathEndMode.OnCell, Danger.Deadly);
                if (!inReach) return true;
            }
            return false;
        }

        // Step 23: for this long after a breach, and within this radius of its hole, no other wall is broken.
        public const int BreachHoleMemoryTicks = 600;
        public const float BreachHoleRadius = 10f;

        /// <summary>Step 23: the hole the squad last broke is recent, still open and the walker reaches it.</summary>
        public static bool OpenHole(RaidUnit unit, Pawn walker, Map map, int tick)
        {
            IntVec3 cell = unit.lastBreachedCell;
            return cell.IsValid && tick - unit.lastBreachedTick < BreachHoleMemoryTicks && cell.InBounds(map) && cell.Standable(map)
                && walker != null && walker.CanReach(cell, PathEndMode.OnCell, Danger.Deadly);
        }

        public const float ApproachDetourFactor = 1.35f, ApproachDetourSlack = 12f;

        // Step 20: an objective already near (after a breach) is kept too: on arrival the squad stacks up on the
        // next wall into an uncleared room instead of going back to the Lord.
        private static bool OpenApproach(RaidUnit unit, IntVec3 objective)
        {
            unit.approachTarget = objective;
            unit.approachBarrier = IntVec3.Invalid;
            unit.approachObjective = objective;
            unit.marchPoint = IntVec3.Invalid;
            return true;
        }

        /// <summary>
        /// Step 20: after the squad reached its objective, the colony building nearest it (more than
        /// <see cref="ApproachObjectiveRadius"/> cells away, no wall or door) standing in an indoor room
        /// the faction has not cleared. Invalid when none is left. One pass over the colony's buildings.
        /// </summary>
        private static IntVec3 NextObjective(RaidUnit unit, IntVec3 center, Map map, MapComponent_RaidRoomClear rooms, int tick)
        {
            List<Building> colony = map.listerBuildings.allBuildingsColonist;
            Faction faction = unit.force.faction;
            IntVec3 best = IntVec3.Invalid;
            int bestD = int.MaxValue;
            float near = ApproachObjectiveRadius * ApproachObjectiveRadius;
            for (int i = 0; i < colony.Count; i++)
            {
                Building b = colony[i];
                if (!b.Spawned || b.Map != map) continue;
                int d = b.Position.DistanceToSquared(center);
                if (d >= bestD || d <= near || RaidStackUp.Barrier(b.Position, map) == b) continue;
                Room room = b.Position.GetRoom(map);
                if (room == null || room.PsychologicallyOutdoors || room.IsDoorway || rooms != null && rooms.IsCleared(faction, room, tick)) continue;
                bestD = d;
                best = b.Position;
            }
            return best;
        }

        /// <summary>
        /// Step 20: the squad's colony objective: the platoon's objective cell, else the colony building
        /// nearest the squad standing in an indoor room, else the nearest that is no wall or door, else any.
        /// </summary>
        private static IntVec3 ColonyObjective(RaidUnit unit, IntVec3 center, Map map)
        {
            IntVec3 objective = unit.force.Plan.objectiveCell;
            if (objective.IsValid && objective.InBounds(map)) return objective;
            List<Building> colony = map.listerBuildings.allBuildingsColonist;
            IntVec3 any = IntVec3.Invalid, inner = IntVec3.Invalid, indoor = IntVec3.Invalid;
            int anyD = int.MaxValue, innerD = int.MaxValue, indoorD = int.MaxValue;
            for (int i = 0; i < colony.Count; i++)
            {
                Building b = colony[i];
                if (!b.Spawned || b.Map != map) continue;
                int d = b.Position.DistanceToSquared(center);
                if (d < anyD) { anyD = d; any = b.Position; }
                if (RaidStackUp.Barrier(b.Position, map) == b) continue;
                if (d < innerD) { innerD = d; inner = b.Position; }
                if (d >= indoorD) continue;
                Room room = b.Position.GetRoom(map);
                if (room != null && !room.PsychologicallyOutdoors && !room.IsDoorway) { indoorD = d; indoor = b.Position; }
            }
            return indoor.IsValid ? indoor : inner.IsValid ? inner : any;
        }

        /// <summary>
        /// Step 20: whether the walker's path to the objective is the direct way in: in the objective's
        /// indoor room already, or a path no longer than <see cref="ApproachDetourFactor"/> times the
        /// straight distance plus <see cref="ApproachDetourSlack"/> cells that crosses no fatal funnel.
        /// One path search, once per approach pick.
        /// </summary>
        private static bool DirectPath(Pawn walker, IntVec3 objective, Map map, MapComponent_RaidDanger danger, Faction faction)
        {
            Room room = objective.GetRoom(map);
            if (room != null && !room.PsychologicallyOutdoors && walker.Position.GetRoom(map) == room) return true;
            PawnPath path = map.pathFinder.FindPathNow(walker.Position, objective, walker, null, PathEndMode.Touch);
            try
            {
                if (path == null || !path.Found) return false;
                if (path.NodesReversed.Count > walker.Position.DistanceTo(objective) * ApproachDetourFactor + ApproachDetourSlack) return false;
                HashSet<IntVec3> funnel = danger?.FunnelCells(faction);
                return funnel == null || funnel.Count == 0 || !path.NodesReversed.Any(funnel.Contains);
            }
            finally
            {
                path?.Dispose();
            }
        }

        public const float ArrivalBreachRadius = 14f, AlternateBarrierRadius = 6f, ApproachObjectiveRadius = 8f;

        /// <summary>
        /// Step 20: the nearest breachable hostile wall or door within <paramref name="radius"/> of
        /// <paramref name="from"/> (not <paramref name="except"/>, not in a fatal funnel) with a through side
        /// into an uncleared indoor room, or toward the objective onto a side the squad cannot walk to.
        /// Only barriers with a room other than the walker's on one side (a room lookup per side) count
        /// toward the <see cref="ApproachBarrierCandidates"/> barriers tested.
        /// </summary>
        private static Building NearestBreachable(RaidUnit unit, IntVec3 from, float radius, IntVec3 objective, Building except, Pawn walker, Map map,
            MapComponent_RaidDanger danger, int tick)
        {
            Faction faction = unit.force.faction;
            if (faction == null) return null;
            MapComponent_RaidRoomClear rooms = MapComponent_RaidRoomClear.For(map);
            Room own = walker.Position.GetRoom(map);
            // Step 23: a wall beside the hole the squad just broke, onto a side the hole already leads to, is not broken.
            bool hole = OpenHole(unit, walker, map, tick);
            int cells = GenRadial.NumCellsInRadius(radius), tried = 0;
            for (int i = 0; i < cells && tried < ApproachBarrierCandidates; i++)
            {
                IntVec3 c = from + GenRadial.RadialPattern[i];
                if (!c.InBounds(map)) continue;
                Building b = RaidStackUp.Barrier(c, map);
                if (b == null || b == except || b.Faction == null || !b.Faction.HostileTo(faction)) continue;
                if (danger != null && danger.InFunnel(faction, c)) continue;
                // A wall with the walker's own room (or the same outdoors) on every side leads nowhere new.
                bool other = false;
                for (int d = 0; d < 4 && !other; d++)
                {
                    IntVec3 n = c + GenAdj.CardinalDirections[d];
                    Room r = n.InBounds(map) ? n.GetRoom(map) : null;
                    other = r != null && r != own && !r.IsDoorway
                        && (objective.IsValid || !r.PsychologicallyOutdoors && (rooms == null || !rooms.IsCleared(faction, r, tick)));
                }
                if (!other) continue;
                tried++;
                if (!BreachSide(c, walker, map, out IntVec3 dir, out IntVec3 interior)) continue;
                if (hole && c.InHorDistOf(unit.lastBreachedCell, BreachHoleRadius) && walker.CanReach(interior, PathEndMode.OnCell, Danger.Deadly)) continue;
                Room room = interior.GetRoom(map);
                if (room != null && !room.PsychologicallyOutdoors && !room.IsDoorway && (rooms == null || !rooms.IsCleared(faction, room, tick))) return b;
                if (objective.IsValid && interior.DistanceToSquared(objective) < (c - dir).DistanceToSquared(objective)
                    && !walker.CanReach(interior, PathEndMode.OnCell, Danger.Deadly)) return b;
            }
            return null;
        }

        /// <summary>
        /// Step 20: no wall could be stacked on: the squad stays together and advances on its objective
        /// (or, when that is out of reach, on its staging cell) instead of going back to the Lord.
        /// </summary>
        private static bool AdvanceOnObjective(RaidUnit unit, List<RaidMember> marchers, Pawn walker, int tick, string tag)
        {
            IntVec3 goal = unit.approachObjective.IsValid && walker.CanReach(unit.approachObjective, PathEndMode.Touch, Danger.Deadly)
                ? unit.approachObjective : unit.approachTarget;
            if (!goal.IsValid) return ReleaseApproach(unit, tick);
            bool changed = false;
            for (int i = 0; i < marchers.Count; i++)
            {
                RaidMember m = marchers[i];
                changed |= RaidDuties.Order(m, RaidOrder.Advance, goal, ApproachObjectiveRadius, tick);
                m.marchOrder = true;
            }
            if (changed) unit.RecordDecision(tag, tick);
            return true;
        }

        // A march leg: MarchLeg cells from the squad toward the goal (the goal itself on the last
        // leg), on a standable cell the leader reaches; the goal when the leg point is blocked.
        private static IntVec3 MarchLegPoint(IntVec3 center, IntVec3 goal, Pawn walker, Map map)
        {
            float dx = goal.x - center.x, dz = goal.z - center.z;
            float length = System.MathF.Sqrt(dx * dx + dz * dz);
            IntVec3 p = length <= MarchFinalLeg ? goal
                : new IntVec3(center.x + (int)System.MathF.Round(dx / length * MarchLeg), 0, center.z + (int)System.MathF.Round(dz / length * MarchLeg));
            IntVec3 leg = p.InBounds(map) && p.Standable(map) ? p : CellFinder.StandableCellNear(p, map, 5f);
            if (leg.IsValid && walker.CanReach(leg, PathEndMode.OnCell, Danger.Deadly)) return leg;
            IntVec3 end = goal.Standable(map) ? goal : CellFinder.StandableCellNear(goal, map, 5f);
            return end.IsValid ? end : goal;
        }

        // Within this much of its order radius a member has reached a Move or Advance focus.
        public const float ArrivalSlack = 2f;
        // Step 18: 2 s, so a flank or bound team does not stand idle in the open at its Move point.
        public const int StaleMoveTicks = 120;

        /// <summary>Notes on each review when a member on Move or Advance first stands at its focus.</summary>
        private static void TrackArrivals(List<RaidMember> members, int tick)
        {
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (m.order != RaidOrder.Move && m.order != RaidOrder.Advance || m.funnelHold || !m.orderFocus.IsValid) { m.arrivedTick = -1; continue; }
                if (!m.pawn.Position.InHorDistOf(m.orderFocus, m.orderRadius + ArrivalSlack)) m.arrivedTick = -1;
                else if (m.arrivedTick < 0) m.arrivedTick = tick;
            }
        }

        /// <summary>
        /// In contact, a member that has stood at the focus of a finished Move order for
        /// <see cref="StaleMoveTicks"/> without a new order (a blocked flank, a stale focus) assaults
        /// the current threat; holds where it stands when that enemy is behind a fatal funnel; and,
        /// with no threat at all, goes back to the Lord's duty.
        /// </summary>
        private static void RecoverStaleMoves(RaidUnit unit, List<RaidMember> members, Map map, int tick)
        {
            IntVec3 threat = IntVec3.Invalid;
            bool searched = false, behindFunnel = false;
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (m.order != RaidOrder.Move || m.funnelHold || m.arrivedTick < 0 || tick - m.arrivedTick < StaleMoveTicks) continue;
                if (RaidDrones.IsOperatorPost(m)) continue;
                if (!searched)
                {
                    searched = true;
                    threat = ThreatOf(unit, tick);
                    behindFunnel = threat.IsValid && BehindFunnel(MapComponent_RaidDanger.For(map), unit.force.faction, threat);
                }
                // An enemy behind a fatal funnel is not assaulted, and the Lord's duty would walk into
                // the funnel: the member holds where it stands instead.
                if (behindFunnel)
                {
                    RaidDuties.Order(m, RaidOrder.Hold, m.pawn.Position, HoldRadius, tick);
                    unit.RecordDecision("StaleMove: hold", tick);
                }
                else if (threat.IsValid)
                {
                    RaidDuties.Order(m, RaidOrder.Advance, threat, AssaultRadius, tick);
                    unit.RecordDecision("StaleMove: advance", tick);
                }
                else
                {
                    RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, tick);
                    unit.RecordDecision("StaleMove: release", tick);
                }
            }
        }

        /// <summary>
        /// Members whose current path runs through a fatal funnel stop where they are.
        /// Only reads paths vanilla already made; cheap enough to run every
        /// <see cref="FunnelWatchTicks"/> while the faction has a funnel.
        /// </summary>
        public static void HoldCrossers(List<RaidMember> outside, HashSet<IntVec3> cells, int tick)
        {
            foreach (RaidMember m in outside)
            {
                if (m.funnelHold || m.order == RaidOrder.Withdraw) continue;
                Pawn_PathFollower pather = m.pawn.pather;
                PawnPath path = pather?.curPath;
                if (path == null || !pather.Moving || !RemainingCrosses(path, cells)) continue;
                // The Lord's objective when its duty has one; otherwise where the member was going.
                LocalTargetInfo objective = m.pawn.mindState.duty?.focus ?? LocalTargetInfo.Invalid;
                IntVec3 goal = objective.IsValid ? objective.Cell : pather.Destination.Cell;
                RaidDuties.Order(m, RaidOrder.Hold, m.pawn.Position, FunnelHoldRadius, tick, funnelHold: true);
                m.funnelGoal = goal;
                m.funnelCheckTick = tick;
                SquadOf(m).RecordDecision("HoldCrossers: funnel hold", tick);
            }
        }

        public const int FunnelWatchTicks = 30;
        // Step 26: from the mouth of a passage a man sprints in within a dozen ticks of being let go, before the next
        // regular look at his new path; for a short while after a release the squad looks this often.
        public const int FunnelCloseWatchTicks = 5, FunnelCloseWatchDuration = 90;

        private static bool RemainingCrosses(PawnPath path, HashSet<IntVec3> cells)
        {
            List<IntVec3> nodes = path.NodesReversed;
            int left = System.Math.Min(path.NodesLeftCount, nodes.Count);
            for (int i = 0; i < left; i++)
                if (cells.Contains(nodes[i])) return true;
            return false;
        }

        private static bool PathAvoids(Pawn pawn, IntVec3 goal, HashSet<IntVec3> cells)
        {
            PawnPath path = pawn.Map.pathFinder.FindPathNow(pawn.Position, goal, pawn, null, PathEndMode.Touch);
            try
            {
                return path != null && path.Found && !path.NodesReversed.Any(cells.Contains);
            }
            finally
            {
                path?.Dispose();
            }
        }

        /// <summary>
        /// Step 17: the fire base where the team stands, moved into the best cover within 8 cells of
        /// its centroid (see <see cref="SafeCoverPoint"/>); never in a funnel or passage.
        /// </summary>
        private static IntVec3 Center(List<IntVec3> cells, Map map, MapComponent_RaidDanger danger, Faction faction, IntVec3 threat, int tick)
        {
            if (cells.Count == 0) return IntVec3.Invalid;
            var centroid = new IntVec3((int)cells.Average(c => c.x), 0, (int)cells.Average(c => c.z));
            IntVec3 safe = SafeCoverPoint(centroid, map, danger, faction, threat, tick, reachFrom: cells[0]);
            return safe.IsValid ? safe : cells[0];
        }

        /// <summary>Step 17: the member's own cell when it is covered and safe, else the best cover within 8 cells.</summary>
        private static IntVec3 HoldPoint(Pawn pawn, Map map, MapComponent_RaidDanger danger, Faction faction, IntVec3 threat, int tick)
        {
            IntVec3 safe = SafeCoverPoint(pawn.Position, map, danger, faction, threat, tick);
            return safe.IsValid ? safe : pawn.Position;
        }

        public const float SafeCoverRadius = 8f, SafeDangerLimit = 0.30f, SafeThreatLimit = 0.50f;

        /// <summary>
        /// Step 17: where a Hold or a fire base goes. The cell itself when it is standable, outside
        /// fatal funnels and passages, covered against the threat (block chance 0.30 or surrounding
        /// cover 0.40) and neither remembered as dangerous nor in a known enemy's fire; otherwise the
        /// reachable cell within <paramref name="radius"/> scoring best on cover against the threat,
        /// surrounding cover, painted danger, threat and distance, with cells nearer the threat
        /// penalized. Falls back to the nearest open cell. Only runs on a decision.
        /// </summary>
        public static IntVec3 SafeCoverPoint(IntVec3 from, Map map, MapComponent_RaidDanger danger, Faction faction, IntVec3 threat, int tick,
            float radius = SafeCoverRadius, IntVec3? reachFrom = null)
        {
            if (!from.InBounds(map)) return IntVec3.Invalid;
            MapComponent_RaidSpatialField field = MapComponent_RaidSpatialField.For(map);
            bool Clear(IntVec3 c) => c.Standable(map) && danger?.InFunnel(faction, c) != true && danger?.IsChoke(c) != true;
            float Block(IntVec3 c) => threat.IsValid ? CoverUtility.CalculateOverallBlockChance(c, threat, map) : 0f;
            float Danger01(IntVec3 c) => (danger?.DangerAt(c) ?? 0) / 255f;
            float Threat01(IntVec3 c) => field?.ThreatPenalty(faction, c, tick) ?? 0f;
            if (Clear(from) && (Block(from) >= ReflexOpenBlock || CoverUtility.TotalSurroundingCoverScore(from, map) >= ReflexGoodCover)
                && Danger01(from) < SafeDangerLimit && Threat01(from) < SafeThreatLimit) return from;
            IntVec3 origin = reachFrom ?? from;
            int away = threat.IsValid ? from.DistanceToSquared(threat) : 0;
            int cells = GenRadial.NumCellsInRadius(radius);
            IntVec3 best = IntVec3.Invalid;
            float bestScore = float.MinValue;
            for (int i = 0; i < cells; i++)
            {
                IntVec3 c = from + GenRadial.RadialPattern[i];
                if (!c.InBounds(map) || !Clear(c)) continue;
                float score = Block(c) * 2.5f + CoverUtility.TotalSurroundingCoverScore(c, map) * 1.2f - Danger01(c) * 2f - Threat01(c) * 1.5f
                    - GenRadial.RadialPatternRadii[i] * 0.12f;
                if (threat.IsValid && c.DistanceToSquared(threat) < away) score -= 1f;
                if (score <= bestScore) continue;
                if (!map.reachability.CanReach(origin, c, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly)) continue;
                best = c;
                bestScore = score;
            }
            return best.IsValid ? best : OpenCellNear(from, map, danger, faction, threat);
        }

        // Backs out of a passage: never toward where the fire comes from.
        private static IntVec3 OpenCellNear(IntVec3 from, Map map, MapComponent_RaidDanger danger, Faction faction, IntVec3 threat)
        {
            int radial = GenRadial.NumCellsInRadius(14f);
            float away = threat.IsValid ? from.DistanceToSquared(threat) : 0f;
            for (int i = 0; i < radial; i++)
            {
                IntVec3 c = from + GenRadial.RadialPattern[i];
                if (c.InBounds(map) && c.Standable(map) && danger?.InFunnel(faction, c) != true && danger?.IsChoke(c) != true
                    && (!threat.IsValid || c.DistanceToSquared(threat) >= away)
                    && map.reachability.CanReach(from, c, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly)) return c;
            }
            return IntVec3.Invalid;
        }

        private static IntVec3 FlankPoint(List<RaidMember> team, IntVec3 threat, Map map, MapComponent_RaidDanger danger, Faction faction)
        {
            // The team's centroid moved out of any passage: only the reference point for the offset.
            if (team.Count == 0) return IntVec3.Invalid;
            var centroid = new IntVec3((int)team.Average(m => m.pawn.Position.x), 0, (int)team.Average(m => m.pawn.Position.z));
            IntVec3 center = OpenCellNear(centroid, map, danger, faction, threat);
            if (!center.IsValid) center = team[0].pawn.Position;
            float dx = threat.x - center.x, dz = threat.z - center.z;
            float length = System.MathF.Sqrt(dx * dx + dz * dz);
            if (length < 1f) return IntVec3.Invalid;
            foreach (int side in new[] { 1, -1 })
            {
                var c = new IntVec3(center.x + (int)System.MathF.Round(-dz / length * FlankDistance * side), 0,
                    center.z + (int)System.MathF.Round(dx / length * FlankDistance * side));
                if (!c.InBounds(map)) continue;
                c = CellFinder.StandableCellNear(c, map, 3);
                // Step 19: never a flank inside a passage either (the capped terrain flank falls back here more often).
                if (c.IsValid && danger?.InFunnel(faction, c) != true && danger?.IsChoke(c) != true && team[0].pawn.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                    return c;
            }
            return IntVec3.Invalid;
        }

        // ---- N6: squad maneuver in contact (design 5.2, 6, 7) ----

        public const int CommandCapacity1945 = 4;
        public const float VoiceRangeCombat = 8f, VoiceRangeNormal = 12f;
        public const float ManeuverSuppressionLimit = 0.55f, BoundSuppressionLimit = 0.45f;
        public const float FlankArrivalRadius = 5f, AssaultRadius = 6f, SupportBoundRange = 28f;

        /// <summary>The mean suppression of the members, 0 when there are none.</summary>
        public static float AverageSuppression(List<RaidMember> list)
        {
            if (list.Count == 0) return 0f;
            float sum = 0f;
            for (int i = 0; i < list.Count; i++) sum += SuppressionService.Level(list[i].pawn);
            return sum / list.Count;
        }

        /// <summary>1945: whether the member hears the squad leader's voice (12 cells, 8 in combat).</summary>
        public static bool InVoiceRange(RaidUnit unit, RaidMember m, bool inCombat)
        {
            if (unit.state == CommandState.Confused || unit.state == CommandState.Leaderless) return false;
            Pawn leader = unit.leader;
            if (leader == null || !leader.Spawned || m.pawn == null || !m.pawn.Spawned || m.pawn.Map != leader.Map) return false;
            return m.pawn == leader || m.pawn.Position.InHorDistOf(leader.Position, inCombat ? VoiceRangeCombat : VoiceRangeNormal);
        }

        // The leader has made the contact drill's decision for the current contact; none is pending.
        private static bool Decided(RaidUnit unit) => unit.decisionDueTick < 0 && unit.contactTick >= 0 && unit.lastDecisionTick >= unit.contactTick;

        private static bool Leads(RaidUnit unit) =>
            (unit.state == CommandState.Normal || unit.state == CommandState.Acting) && unit.leader != null && unit.leader.Spawned;

        // The most recent threat among the unit and its teams in contact.
        private static IntVec3 ThreatOf(RaidUnit unit, int tick)
        {
            IntVec3 threat = IntVec3.Invalid;
            int latest = int.MinValue;
            if (unit.InContact(tick) && unit.threatCell.IsValid) { threat = unit.threatCell; latest = unit.lastContactTick; }
            for (int i = 0; i < unit.children.Count; i++)
            {
                RaidUnit child = unit.children[i];
                if (child.InContact(tick) && child.threatCell.IsValid && child.lastContactTick > latest)
                {
                    threat = child.threatCell;
                    latest = child.lastContactTick;
                }
            }
            return threat;
        }

        // The enemy stands behind a remembered fatal funnel: nobody is sent to assault it.
        private static bool BehindFunnel(MapComponent_RaidDanger danger, Faction faction, IntVec3 threat)
        {
            if (danger == null) return false;
            IReadOnlyList<FatalFunnel> funnels = danger.Funnels;
            for (int i = 0; i < funnels.Count; i++)
                if (funnels[i].faction == faction && funnels[i].threatCell.IsValid && funnels[i].threatCell.InHorDistOf(threat, 8f)) return true;
            return false;
        }

        private static IntVec3 OrderFocus(List<RaidMember> members, RaidOrder order)
        {
            for (int i = 0; i < members.Count; i++)
                if (members[i].order == order && !members[i].funnelHold && members[i].orderFocus.IsValid) return members[i].orderFocus;
            return IntVec3.Invalid;
        }

        // 1945 B team (design 5.1): the automatic rifle team with the assistant squad leader (first in succession).
        private static bool SupportRole(RaidMember m)
        {
            CombatFunction f = m.Role.combatFunction;
            return f == CombatFunction.AutomaticRifle || f == CombatFunction.AutomaticRifleSupport || f == CombatFunction.MachineGun
                || !m.Billet.commander && m.Billet.succession >= 0;
        }

        private static bool ManeuverRole(RaidMember m)
        {
            CombatFunction f = m.Role.combatFunction;
            return !m.Billet.commander && m.Billet.succession < 0 && (f == CombatFunction.Rifle || f == CombatFunction.Carbine || f == CombatFunction.SubmachineGun
                || f == CombatFunction.Grenadier);
        }

        /// <summary>
        /// Squad maneuver on each review in contact. 1945: the squad leader puts the BAR group
        /// on a support position and sends riflemen to a flank, at most
        /// <see cref="CommandCapacity1945"/> individual orders per review and only to members in
        /// voice range. Modern: a flanking team that has arrived assaults, and an idle or distant
        /// team bounds forward while a sibling covers it.
        /// </summary>
        private static void Maneuver(RaidUnit unit, List<RaidMember> members, Map map, MapComponent_RaidTerrain terrain, int tick)
        {
            if (unit.def.echelon == Echelon.Platoon) return;
            IntVec3 threat = ThreatOf(unit, tick);
            if (!threat.IsValid) return;
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            // A squad holding members at a funnel is dealing with it first (design 3.4).
            for (int i = 0; i < members.Count; i++)
                if (members[i].funnelHold) return;
            // Fire control first (N8): the assault signal and the restrictive fire line.
            RaidFireControl.Review(unit, map, threat, tick);
            // An enemy inside a building: entry and room clearing (N11) take the place of the open-ground maneuver.
            if (EnterRoom(unit, members, map, danger, threat, tick))
            {
                // A stack-up keeps its own stage as the decision.
                if (!unit.HasActiveStackUp) unit.RecordDecision("EnterRoom: clear", tick);
                return;
            }
            // Step 15: nobody stands blind on a hold or fire base; the maneuver below then sees them assaulting.
            CloseInIfBlind(unit, members, map, danger, threat, tick);
            if (unit.force.doctrine.contactDrill == ContactDrill.AwaitOrders) Maneuver1945(unit, members, terrain, danger, threat, tick);
            else ManeuverModern(unit, terrain, danger, threat, tick);
        }

        private static void Maneuver1945(RaidUnit squad, List<RaidMember> members, MapComponent_RaidTerrain terrain, MapComponent_RaidDanger danger,
            IntVec3 threat, int tick)
        {
            FlankArrivals1945(squad, members, danger, threat, tick);
            // Only a leader gives orders, only after his contact decision, and not while that halt is settling.
            if (!Leads(squad) || !Decided(squad) || tick - squad.lastDecisionTick < PostDecisionDelay1945) return;
            if (AverageSuppression(members) >= ManeuverSuppressionLimit) return;
            Faction faction = squad.force.faction;
            Pawn leader = squad.leader;
            OperationPlan plan = squad.force.Plan;
            // The platoon's fire base: the whole squad supports from the platoon's SBF position.
            bool fireBase = squad.task == SquadTask.Support;
            // Positions once chosen are kept, so later reviews only reach the members not yet told.
            IntVec3 support = OrderFocus(members, RaidOrder.Support);
            if (!support.IsValid && fireBase && plan.sbfCell.IsValid) support = plan.sbfCell;
            if (!support.IsValid) support = terrain.FindSupportPosition(leader.Position, threat, faction);
            IntVec3 flank = fireBase ? IntVec3.Invalid : OrderFocus(members, RaidOrder.Move);
            if (!flank.IsValid && !fireBase)
            {
                // The platoon's assault position for its flanking squad; otherwise the platoon's flank side.
                if (squad.task == SquadTask.Flank && plan.assaultPos.IsValid) flank = plan.assaultPos;
                int side = plan.flankSide;
                // Step 19: the squad's own flank stays within reach of its support position.
                if (!flank.IsValid) flank = terrain.FindFlankPosition(leader.Position, threat, support, faction, side, FlankMaxFromOrigin, FlankMaxFromBase);
                if (!flank.IsValid) flank = terrain.FindFlankPosition(leader.Position, threat, support, faction, -side, FlankMaxFromOrigin, FlankMaxFromBase);
            }
            // Step 26: a position behind a shut door or wall is no order: the member would stand where he is.
            if (support.IsValid && !leader.CanReach(support, PathEndMode.OnCell, Danger.Deadly)) support = IntVec3.Invalid;
            if (flank.IsValid && !leader.CanReach(flank, PathEndMode.OnCell, Danger.Deadly)) flank = IntVec3.Invalid;
            if (!support.IsValid && !flank.IsValid) return;
            bool anySupportRole = false;
            for (int i = 0; i < members.Count; i++) anySupportRole |= SupportRole(members[i]);
            int issued = 0;
            // Step 17: the leader tells the most urgent first: members in the open or without an
            // order, then those holding, then the rest. The B/C split keeps the members' own order.
            var urgency = new int[members.Count];
            var byUrgency = new List<int>(members.Count);
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                urgency[i] = m.order == RaidOrder.None || CoverUtility.TotalSurroundingCoverScore(m.pawn.Position, m.pawn.Map) < ReflexOpenCover ? 0
                    : m.order == RaidOrder.Hold ? 1 : 2;
                byUrgency.Add(i);
            }
            byUrgency.Sort((a, b) => urgency[a] != urgency[b] ? urgency[a].CompareTo(urgency[b]) : a.CompareTo(b));
            for (int k = 0; k < byUrgency.Count && issued < CommandCapacity1945; k++)
            {
                int i = byUrgency[k];
                RaidMember m = members[i];
                if (m.pawn == leader || m.order == RaidOrder.Withdraw || danger != null && danger.InFunnel(faction, m.pawn.Position)) continue;
                // Assaulting on the signal, or inside a room: not called back to the flank.
                if (m.order == RaidOrder.Advance && !m.marchOrder) continue;
                // Out of earshot: the member keeps the last order it heard.
                if (!InVoiceRange(squad, m, inCombat: true)) continue;
                bool supports = fireBase || (anySupportRole ? SupportRole(m) : i < members.Count / 2);
                RaidOrder order;
                IntVec3 focus;
                float radius;
                // The fire line is lifted: the support element keeps holding instead of firing into the objective.
                if (supports && plan.rflActive && m.order == RaidOrder.Hold) continue;
                if (supports && support.IsValid) { order = RaidOrder.Support; focus = support; radius = SupportRadius; }
                else if (!supports && ManeuverRole(m) && flank.IsValid) { order = RaidOrder.Move; focus = flank; radius = MoveRadius; }
                else continue;
                if (RaidDuties.Order(m, order, focus, radius, tick)) issued++;
            }
            if (issued > 0) squad.RecordDecision("Maneuver1945: support+flank", tick);
        }

        /// <summary>
        /// 1945 riflemen who reached their flank (<see cref="FlankArrivalRadius"/>) assault the threat:
        /// at once when the squad leader's voice reaches them, otherwise on their own after a review
        /// at the flank, so nobody stands there until the contact fades. Pinned members and an enemy
        /// behind a fatal funnel keep them where they are.
        /// </summary>
        private static void FlankArrivals1945(RaidUnit squad, List<RaidMember> members, MapComponent_RaidDanger danger, IntVec3 threat, int tick)
        {
            bool checkedFunnel = false, leads = Leads(squad);
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (m.order != RaidOrder.Move || m.funnelHold || !m.orderFocus.IsValid) continue;
                if (!m.pawn.Position.InHorDistOf(m.orderFocus, FlankArrivalRadius) || Pinned(m)) continue;
                bool heard = leads && InVoiceRange(squad, m, inCombat: true);
                if (!heard && (m.arrivedTick < 0 || tick - m.arrivedTick < ReviewIntervalTicks)) continue;
                if (!checkedFunnel)
                {
                    checkedFunnel = true;
                    if (BehindFunnel(danger, squad.force.faction, threat)) return;
                }
                RaidDuties.Order(m, RaidOrder.Advance, threat, AssaultRadius, tick);
                squad.RecordDecision("Maneuver1945: flank->advance", tick);
            }
        }

        private static void ManeuverModern(RaidUnit squad, MapComponent_RaidTerrain terrain, MapComponent_RaidDanger danger, IntVec3 threat, int tick)
        {
            List<RaidUnit> teams = squad.children;
            if (teams.Count == 0) return;
            Faction faction = squad.force.faction;
            bool behindFunnel = BehindFunnel(danger, faction, threat);
            RaidUnit rearmost = null;
            List<RaidMember> rearMembers = null;
            int rearDistance = -1;
            for (int t = 0; t < teams.Count; t++)
            {
                RaidUnit team = teams[t];
                var present = new List<RaidMember>(team.members.Count);
                for (int i = 0; i < team.members.Count; i++)
                    if (Present(team.members[i])) present.Add(team.members[i]);
                if (present.Count == 0) continue;
                int moving = 0, arrived = 0, idle = 0, farSupport = 0;
                bool held = false;
                for (int i = 0; i < present.Count; i++)
                {
                    RaidMember m = present[i];
                    if (m.funnelHold) { held = true; continue; }
                    switch (m.order)
                    {
                        case RaidOrder.None: idle++; break;
                        case RaidOrder.Move:
                            moving++;
                            if (m.pawn.Position.InHorDistOf(m.orderFocus, FlankArrivalRadius)) arrived++;
                            break;
                        case RaidOrder.Support:
                            if (!m.orderFocus.InHorDistOf(threat, SupportBoundRange)) farSupport++;
                            break;
                    }
                }
                if (held) continue;
                // The team leader's own decision stands for a review.
                bool free = Leads(team) && team.decisionDueTick < 0 && (!team.InContact(tick) || Decided(team))
                    && tick - team.lastDecisionTick >= PostDecisionDelayModern;
                float suppression = AverageSuppression(present);
                // The flank team is in place: it presses the attack.
                if (free && moving > 0 && arrived * 2 >= moving && suppression < ManeuverSuppressionLimit && !behindFunnel)
                {
                    for (int i = 0; i < present.Count; i++)
                        if (present[i].order == RaidOrder.Move) RaidDuties.Order(present[i], RaidOrder.Advance, threat, AssaultRadius, tick);
                    squad.RecordDecision("ManeuverModern: flank->advance", tick);
                    continue;
                }
                bool canBound = free && suppression < BoundSuppressionLimit
                    && (idle == present.Count || farSupport > 0 && farSupport == present.Count);
                if (!canBound) continue;
                IntVec3 at = team.leader.Position;
                int distance = at.DistanceToSquared(threat);
                if (distance > rearDistance)
                {
                    rearmost = team;
                    rearMembers = present;
                    rearDistance = distance;
                }
            }
            // One team bounds per review, the rearmost, while another covers it.
            if (rearmost == null || !AnyOtherCovers(teams, rearmost)) return;
            IntVec3 bound = terrain.FindBoundPosition(rearmost.leader.Position, threat, threat, faction);
            if (!bound.IsValid) return;
            for (int i = 0; i < rearMembers.Count; i++) RaidDuties.Order(rearMembers[i], RaidOrder.Move, bound, MoveRadius, tick);
            squad.RecordDecision("ManeuverModern: bound", tick);
        }

        // ---- N11: building entry and room clearing (design 7) ----

        public const float RoomEntryRadius = 4f, RoomSupportSearch = 6f;

        /// <summary>
        /// The enemy is inside a building (a room that is not outdoors). With someone of the squad
        /// already inside, the room is checked and, when empty, marked cleared for the faction.
        /// Otherwise, unless the faction already cleared it or the squad is too suppressed, an
        /// entry element goes through a door that is not a fatal funnel to a cell inside while
        /// the rest supports from outside. Without such a door nobody is forced in. Returns
        /// whether the room is being dealt with (the open-ground maneuver then waits).
        /// </summary>
        // ---- Step 16: assaulting a walled colony nobody is shooting from ----

        public const float AssaultBashRange = 6f;
        public const int AssaultMinBashers = 2;
        private static JobDef sledgehammerBreach;

        /// <summary>
        /// Out of contact, a squad at a colony building goes in by the room-entry drill instead of
        /// bashing walls under the Lord's assault: first on a fresh contact of the squad placed indoors
        /// (sight, drone), else when at least <see cref="AssaultMinBashers"/> present members are
        /// attacking hostile walls or doors (melee or sledgehammer) within <see cref="AssaultBashRange"/>
        /// of them, on the uncleared indoor room beside that building. The entry team stacks up and
        /// breaks in (RaidStackUp); without a stack the Lord's assault goes on. Returns whether the
        /// squad's orders are this assault's (the review then gives no standing orders). Only the
        /// squad's member list is read: no map search, nothing when there are no indoor rooms.
        /// </summary>
        public static bool AssaultBuilding(RaidUnit unit, List<RaidMember> members, Map map, int tick)
        {
            if (unit.def.echelon == Echelon.Platoon || unit.force.Plan.withdrawing || RaidPlaybooks.HoldsGround(unit.force)) return false;
            // A building assault under way keeps its own orders until its stack-up ends.
            if (unit.HasActiveStackUp) return unit.StackUp.assault;
            for (int i = 0; i < members.Count; i++)
                if (members[i].funnelHold) return false;
            MapComponent_RaidRoomClear rooms = MapComponent_RaidRoomClear.For(map);
            if (rooms == null) return false;
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            Faction faction = unit.force.faction;
            IntVec3 inside = IndoorContact(unit, map, rooms, tick);
            if (inside.IsValid && EnterRoom(unit, members, map, danger, inside, tick, assault: true) && unit.HasActiveStackUp)
            {
                unit.RecordDecision("Assault: indoor contact", tick);
                return true;
            }
            Building barrier = BashedBarrier(members, faction);
            if (barrier == null) return false;
            bool indoor = false;
            for (int d = 0; d < 4; d++)
            {
                IntVec3 c = barrier.Position + GenAdj.CardinalDirections[d];
                if (!c.InBounds(map)) continue;
                Room room = c.GetRoom(map);
                if (room == null || room.PsychologicallyOutdoors || room.IsDoorway) continue;
                indoor = true;
                if (rooms.IsCleared(faction, room, tick)) continue;
                if (EnterRoom(unit, members, map, danger, c, tick, assault: true, breach: barrier.Position) && unit.HasActiveStackUp)
                {
                    unit.RecordDecision("Assault: breach " + (barrier is Building_Door ? "door" : "wall"), tick);
                    return true;
                }
            }
            // Step 17: a perimeter wall with no room behind it (a walled courtyard), or a room the entry drill
            // could not stack on (no door, no slots, nobody in voice): stack up on the wall itself and break through.
            if (BreachPerimeter(unit, members, map, danger, barrier, tick, out string why) && unit.HasActiveStackUp)
            {
                unit.RecordDecision("Assault: breach " + (indoor ? "wall into room " : "perimeter ") + (barrier is Building_Door ? "door" : "wall"), tick);
                return true;
            }
            // Seen in the decision log: the squad is at a wall but no stack-up could begin.
            unit.RecordDecision("Assault: no stack-up (" + why + ")", tick);
            return false;
        }

        public const float PerimeterSupportBack = 4f;
        // Step 23: the support cell 4 cells back and 3 to one side of the breach, looked for within 2 cells.
        public const int PerimeterSupportBackCells = 4, PerimeterSupportSide = 3, PerimeterSupportMinSide = 2;
        public const float PerimeterSupportSideRadius = 2f;

        /// <summary>
        /// Step 17: the stack-up on a perimeter wall or door (RaidStackUp.TryBeginWallBreach). The
        /// side the squad stands on is the cardinal side whose standable cell the nearest member reaches
        /// first; the cell beyond the wall only has to be walkable. The entry team is
        /// the nearest fireteam (modern) or up to <see cref="CommandCapacity1945"/> riflemen in the
        /// squad leader's voice (1945), with the squad's breacher in slot 1; the rest in voice
        /// supports from cover a few cells back. Returns whether the stack-up began.
        /// </summary>
        private static bool BreachPerimeter(RaidUnit unit, List<RaidMember> members, Map map, MapComponent_RaidDanger danger, Building barrier, int tick,
            out string why)
        {
            why = "not a barrier";
            if (members.Count == 0 || RaidStackUp.Barrier(barrier.Position, map) != barrier) return false;
            Faction faction = unit.force.faction;
            why = "funnel";
            if (danger != null && danger.InFunnel(faction, barrier.Position)) return false;
            bool old = unit.force.doctrine.contactDrill == ContactDrill.AwaitOrders;
            why = "no leader";
            if (old && !Leads(unit)) return false;
            IntVec3 at = barrier.Position;
            Pawn nearest = null;
            int nearestD = int.MaxValue;
            for (int i = 0; i < members.Count; i++)
            {
                int d = members[i].pawn.Position.DistanceToSquared(at);
                if (d < nearestD) { nearestD = d; nearest = members[i].pawn; }
            }
            if (!BreachSide(at, nearest, map, out IntVec3 dir, out IntVec3 interior))
            {
                // Step 18: a corner or a wall backed by another wall has no through side. The nearest
                // breachable segment of the same wall within PerimeterShiftRadius cells takes its place.
                int cells = GenRadial.NumCellsInRadius(PerimeterShiftRadius);
                for (int i = 1; i < cells && dir == IntVec3.Zero; i++)
                {
                    IntVec3 c = at + GenRadial.RadialPattern[i];
                    Building other = RaidStackUp.Barrier(c, map);
                    if (other == null || other.Faction != barrier.Faction && (other.Faction == null || !other.Faction.HostileTo(faction))) continue;
                    if (danger != null && danger.InFunnel(faction, c)) continue;
                    if (!BreachSide(c, nearest, map, out dir, out interior)) continue;
                    barrier = other;
                    at = c;
                }
            }
            why = "no side";
            if (dir == IntVec3.Zero) return false;
            var team = new List<RaidMember>(CommandCapacity1945);
            bool Ready(RaidMember m) => m.order != RaidOrder.Withdraw && !m.funnelHold && !Pinned(m) && !RaidDrones.IsOperatorPost(m)
                && (danger == null || !danger.InFunnel(faction, m.pawn.Position));
            if (old)
            {
                foreach (RaidMember m in members.Where(m => m.pawn != unit.leader && ManeuverRole(m) && Ready(m) && InVoiceRange(unit, m, inCombat: false))
                    .OrderBy(m => m.pawn.Position.DistanceToSquared(at)).Take(CommandCapacity1945)) team.Add(m);
            }
            else
            {
                RaidUnit entry = null;
                int entryD = int.MaxValue;
                foreach (RaidUnit t in unit.children)
                {
                    if (!Leads(t)) continue;
                    int d = t.leader.Position.DistanceToSquared(at);
                    if (d < entryD && t.members.Any(m => Present(m) && Ready(m))) { entryD = d; entry = t; }
                }
                // Step 24: the drone operator is never in the entry team.
                if (entry != null) team.AddRange(entry.members.Where(m => Present(m) && Ready(m) && m.Role.combatFunction != CombatFunction.DroneOperator));
            }
            why = "no team";
            if (team.Count == 0) return false;
            team = RaidStackUp.WithBreacher(unit, team, danger);
            why = unit.StackUp.directEntryUntilTick > tick ? "after timeout" : "no slots";
            if (!RaidStackUp.TryBeginWallBreach(unit, team, barrier, dir, interior, map, danger, tick)) return false;
            why = "";
            var perp = new IntVec3(-dir.z, 0, dir.x);
            // Step 24: a modern squad covers the breach by fireteams from both sides of it.
            if (!old && unit.children.Count >= 2 && SecureBreachByFireteams(unit, members, team, map, danger, faction, at, dir, perp, tick, Ready)) return true;
            // The rest covers the breach from a few cells back on the squad's side. Step 23: off to one side of the
            // breach, so the opening the entry team goes through stays clear; straight back only when neither side will do.
            IntVec3 support = IntVec3.Invalid;
            for (int side = 1; side >= -1 && !support.IsValid; side -= 2)
            {
                var back = new IntVec3(at.x - dir.x * PerimeterSupportBackCells + perp.x * PerimeterSupportSide * side, 0,
                    at.z - dir.z * PerimeterSupportBackCells + perp.z * PerimeterSupportSide * side);
                if (!back.InBounds(map)) continue;
                IntVec3 c = SafeCoverPoint(back, map, danger, faction, IntVec3.Invalid, tick, PerimeterSupportSideRadius, team[0].pawn.Position);
                if (c.IsValid && System.Math.Abs((c.x - at.x) * perp.x + (c.z - at.z) * perp.z) >= PerimeterSupportMinSide) support = c;
            }
            if (!support.IsValid)
            {
                var back = new IntVec3(at.x - dir.x * (PerimeterSupportBackCells + 1), 0, at.z - dir.z * (PerimeterSupportBackCells + 1));
                support = back.InBounds(map) ? SafeCoverPoint(back, map, danger, faction, IntVec3.Invalid, tick, PerimeterSupportBack, team[0].pawn.Position) : IntVec3.Invalid;
            }
            if (!support.IsValid) return true;
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                // Step 20: a squadmate who marched here with the squad covers the breach even a little beyond the leader's voice.
                if (team.Contains(m) || !Ready(m) || m.breacherHold || old && !m.marchOrder && !InVoiceRange(unit, m, inCombat: false)) continue;
                RaidDuties.Order(m, RaidOrder.Support, support, SupportRadius, tick);
            }
            return true;
        }

        // Step 24: the fireteams covering a breach stand this far back and out to each side of it.
        public const int FireteamBreachBack = 5, FireteamBreachSide = 4;

        /// <summary>
        /// Step 24: a modern squad's cover over its breach. The fireteam nearest the breach after the entry
        /// team takes overwatch on one side (<see cref="FireteamBreachBack"/> back, <see cref="FireteamBreachSide"/>
        /// out) with the headquarters; the next secures the other side, so both sides of the opening are covered.
        /// A drone operator at his launch post keeps it. False when neither side has a cell in cover there
        /// (the caller then uses the single support cell).
        /// </summary>
        private static bool SecureBreachByFireteams(RaidUnit unit, List<RaidMember> members, List<RaidMember> team, Map map, MapComponent_RaidDanger danger,
            Faction faction, IntVec3 at, IntVec3 dir, IntVec3 perp, int tick, System.Func<RaidMember, bool> ready)
        {
            IntVec3 from = team[0].pawn.Position;
            IntVec3 Side(int s)
            {
                var raw = new IntVec3(at.x - dir.x * FireteamBreachBack + perp.x * FireteamBreachSide * s, 0, at.z - dir.z * FireteamBreachBack + perp.z * FireteamBreachSide * s);
                if (!raw.InBounds(map)) return IntVec3.Invalid;
                IntVec3 c = SafeCoverPoint(raw, map, danger, faction, IntVec3.Invalid, tick, PerimeterSupportSideRadius, from);
                // Off the opening, on its own side of it.
                return c.IsValid && ((c.x - at.x) * perp.x + (c.z - at.z) * perp.z) * s >= PerimeterSupportMinSide ? c : IntVec3.Invalid;
            }
            IntVec3 overwatch = Side(1), security = Side(-1);
            if (!overwatch.IsValid) { overwatch = security; security = IntVec3.Invalid; }
            if (!overwatch.IsValid) return false;
            RaidUnit entry = team[0].unit;
            List<RaidUnit> others = unit.children
                .Where(t => t != entry && t.members.Any(m => Present(m) && !team.Contains(m)))
                .OrderBy(t => TeamCentroid(t.members.Where(Present).ToList()).DistanceToSquared(at)).ToList();
            RaidUnit securityTeam = others.Count >= 2 && security.IsValid ? others[1] : null;
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (team.Contains(m) || !ready(m) || m.breacherHold) continue;
                RaidDuties.Order(m, RaidOrder.Support, securityTeam != null && m.unit == securityTeam ? security : overwatch, SupportRadius, tick);
            }
            return true;
        }

        // ---- Step 26: security while the wall is broken ----

        // Out only when the wall holds long enough to get there and back; called back in time to follow the entry team.
        public const int SecurityMinTicks = 450, SecurityReturnTicks = 225;
        public const int SecurityLateral = 9, SecurityLateralMin = 5, SecurityBack = 2, SecurityRear = 11;
        public const float SecurityRadius = 2f, SecuritySearch = 3f;

        /// <summary>
        /// Step 26: while the sledgehammer works on a wall, the whole support does not stand on one spot. The leader
        /// (a modern squad's headquarters) and the automatic weapons keep covering the breach; the others go out in
        /// pairs along the wall to both sides and to the rear, and come back shortly before the wall falls. Out of
        /// contact only: under fire the contact drill has the squad. One cover search per post, once per stack-up.
        /// </summary>
        public static void BreachSecurity(RaidUnit unit, StackUpState state, Map map, int ticksLeft, bool contact, int tick)
        {
            if (contact) { if (state.securityStage == 1) { state.securityStage = 2; state.security.Clear(); } return; }
            if (state.securityStage == 1 && ticksLeft <= SecurityReturnTicks) { RecallSecurity(unit, state, tick); return; }
            if (state.securityStage != 0 || ticksLeft < SecurityMinTicks || state.entryDir == IntVec3.Zero) return;
            state.securityStage = 1;
            bool old = unit.force.doctrine.contactDrill == ContactDrill.AwaitOrders;
            IntVec3 at = state.breachCell, dir = state.entryDir, perp = new IntVec3(-dir.z, 0, dir.x), outside = at - dir;
            int Along(RaidMember m) => (m.pawn.Position.x - at.x) * perp.x + (m.pawn.Position.z - at.z) * perp.z;
            List<RaidMember> free = unit.AllMembers.Where(m => Present(m) && m.order == RaidOrder.Support && !state.entryTeam.Contains(m) && m.pawn != unit.leader
                    && !m.breacherHold && !RaidDrones.IsOperatorPost(m) && (old || m.unit != unit)
                    && m.Role.combatFunction != CombatFunction.AutomaticRifle && m.Role.combatFunction != CombatFunction.MachineGun)
                .OrderByDescending(Along).ToList();
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            // In the open ground before the wall, in sight of the breach, and for 1945 in the leader's voice.
            IntVec3 Post(IntVec3 raw)
            {
                if (!raw.InBounds(map)) return IntVec3.Invalid;
                IntVec3 c = SafeCoverPoint(raw, map, danger, unit.force.faction, IntVec3.Invalid, tick, SecuritySearch, outside);
                return c.IsValid && c.InHorDistOf(raw, SecuritySearch) && GenSight.LineOfSight(outside, c, map, true)
                    && (!old || unit.leader != null && c.InHorDistOf(unit.leader.Position, VoiceRangeNormal)) ? c : IntVec3.Invalid;
            }
            IntVec3 Side(int s)
            {
                for (int lat = SecurityLateral; lat >= SecurityLateralMin; lat -= 2)
                {
                    IntVec3 c = Post(new IntVec3(at.x - dir.x * SecurityBack + perp.x * lat * s, 0, at.z - dir.z * SecurityBack + perp.z * lat * s));
                    if (c.IsValid) return c;
                }
                return IntVec3.Invalid;
            }
            IntVec3 right = free.Count > 0 ? Side(1) : IntVec3.Invalid, left = free.Count > 2 ? Side(-1) : IntVec3.Invalid;
            IntVec3 rear = free.Count > 4 ? Post(new IntVec3(at.x - dir.x * SecurityRear, 0, at.z - dir.z * SecurityRear)) : IntVec3.Invalid;
            for (int i = 0; i < free.Count; i++)
            {
                IntVec3 post = i < 2 ? right : i >= free.Count - 2 ? left : rear;
                if (!post.IsValid) continue;
                state.security.Add(free[i]);
                state.securityPosts.Add(post);
                state.securityReturn.Add(free[i].orderFocus);
                RaidDuties.Order(free[i], RaidOrder.Support, post, SecurityRadius, tick);
            }
            if (state.security.Count > 0) unit.RecordDecision("StackUp:Security out", tick);
        }

        /// <summary>Step 26: those still on their security posts go back to the support cell they came from.</summary>
        public static void RecallSecurity(RaidUnit unit, StackUpState state, int tick)
        {
            if (state.securityStage != 1) return;
            state.securityStage = 2;
            bool changed = false;
            for (int i = 0; i < state.security.Count; i++)
            {
                RaidMember m = state.security[i];
                if (Present(m) && m.order == RaidOrder.Support && m.orderFocus == state.securityPosts[i])
                    changed |= RaidDuties.Order(m, RaidOrder.Support, state.securityReturn[i], SupportRadius, tick);
            }
            state.security.Clear();
            if (changed) unit.RecordDecision("StackUp:Security back", tick);
        }

        public const float PerimeterShiftRadius = 3f;

        /// <summary>
        /// The cardinal side of the barrier at <paramref name="at"/> the squad breaks through from: the
        /// standable cell <paramref name="nearest"/> reaches nearest, with a walkable cell beyond the wall.
        /// <paramref name="interior"/> is where the team goes once through.
        /// </summary>
        private static bool BreachSide(IntVec3 at, Pawn nearest, Map map, out IntVec3 dir, out IntVec3 interior)
        {
            dir = IntVec3.Zero;
            interior = IntVec3.Invalid;
            int best = int.MaxValue;
            for (int d = 0; d < 4; d++)
            {
                IntVec3 step = GenAdj.CardinalDirections[d], outside = at - step, inside = at + step;
                // The squad's side: a cell it stands on and reaches; the far side only has to be walkable.
                if (!outside.InBounds(map) || !inside.InBounds(map) || !outside.Standable(map) || !inside.Walkable(map)) continue;
                int dist = outside.DistanceToSquared(nearest.Position);
                if (dist >= best) continue;
                if (!nearest.CanReach(outside, PathEndMode.OnCell, Danger.Deadly)) continue;
                // Where the team goes once through: two cells beyond the wall, else right behind it.
                var deeper = new IntVec3(inside.x + step.x * 2, 0, inside.z + step.z * 2);
                IntVec3 goal = deeper.InBounds(map) && deeper.Standable(map) && deeper.GetRoom(map) == inside.GetRoom(map) ? deeper
                    : inside.Standable(map) ? inside : IntVec3.Invalid;
                if (!goal.IsValid) continue;
                best = dist;
                dir = step;
                interior = goal;
            }
            return dir != IntVec3.Zero;
        }

        // The squad's (or its teams') freshest contact standing in an uncleared indoor room.
        private static IntVec3 IndoorContact(RaidUnit unit, Map map, MapComponent_RaidRoomClear rooms, int tick)
        {
            IntVec3 best = IntVec3.Invalid;
            int latest = int.MinValue;
            for (int u = -1; u < unit.children.Count; u++)
            {
                List<ContactTrack> contacts = (u < 0 ? unit : unit.children[u]).Situation.contacts;
                for (int i = 0; i < contacts.Count; i++)
                {
                    ContactTrack t = contacts[i];
                    if (t.lastObservedTick <= latest || tick - t.lastObservedTick >= UnitSituation.ContactFadeTicks) continue;
                    IntVec3 c = t.estimatedCell;
                    if (!c.IsValid || !c.InBounds(map)) continue;
                    Room room = c.GetRoom(map);
                    if (room == null || room.PsychologicallyOutdoors || room.IsDoorway || rooms.IsCleared(unit.force.faction, room, tick)) continue;
                    best = c; latest = t.lastObservedTick;
                }
            }
            return best;
        }

        /// <summary>
        /// The hostile wall or door the squad is breaking at: the target of the first present member
        /// attacking a building of a hostile faction (melee or sledgehammer) within
        /// <see cref="AssaultBashRange"/>, when at least <see cref="AssaultMinBashers"/> members do so
        /// within that range of it. Null otherwise.
        /// </summary>
        public static Building BashedBarrier(List<RaidMember> members, Faction faction)
        {
            sledgehammerBreach ??= DefDatabase<JobDef>.GetNamedSilentFail(CompSledgehammerBreach.JobDefName);
            Building first = null;
            Pawn basher = null;
            int count = 0;
            for (int i = 0; i < members.Count; i++)
            {
                Pawn pawn = members[i].pawn;
                Job job = pawn.CurJob;
                if (job == null) continue;
                // Step 17: digging through a wall (sappers) counts as bashing it.
                if (job.def != JobDefOf.AttackMelee && job.def != JobDefOf.Mine && (job.def != sledgehammerBreach || sledgehammerBreach == null)) continue;
                if (!(job.targetA.Thing is Building b) || !b.Spawned || b.Faction == null || faction == null || !b.Faction.HostileTo(faction)) continue;
                if (!pawn.Position.InHorDistOf(b.Position, AssaultBashRange)) continue;
                if (first == null) { first = b; basher = pawn; }
                else if (!b.Position.InHorDistOf(first.Position, AssaultBashRange)) continue;
                count++;
            }
            if (first == null) return null;
            if (count >= AssaultMinBashers) return first;
            // Step 17: one member at the wall with the squad right behind him is enough: they stack up
            // together instead of leaving him to bash alone.
            int near = 0;
            for (int i = 0; i < members.Count; i++)
            {
                Pawn pawn = members[i].pawn;
                if (pawn != basher && pawn.Spawned && !pawn.Dead && !pawn.Downed && pawn.Position.InHorDistOf(first.Position, AssaultSquadNear)) near++;
            }
            return near >= AssaultMinNearSquadmates ? first : null;
        }

        public const float AssaultSquadNear = 12f;
        public const int AssaultMinNearSquadmates = 2;

        private static bool EnterRoom(RaidUnit unit, List<RaidMember> members, Map map, MapComponent_RaidDanger danger, IntVec3 threat, int tick,
            bool assault = false, IntVec3? breach = null)
        {
            Room room = threat.GetRoom(map);
            if (room == null || room.PsychologicallyOutdoors || room.IsDoorway) return false;
            MapComponent_RaidRoomClear rooms = MapComponent_RaidRoomClear.For(map);
            if (rooms == null) return false;
            Faction faction = unit.force.faction;
            if (rooms.IsCleared(faction, room, tick)) return false;
            // A stack-up on this room is under way: its own steps give the entry orders (RaidStackUp).
            if (unit.HasActiveStackUp)
            {
                if (unit.StackUp.targetRoomId == room.ID) return true;
                RaidStackUp.Disband(unit, tick);
                unit.RecordDecision("StackUp:Abort(new room)", tick);
            }
            for (int i = 0; i < members.Count; i++)
                if (members[i].pawn.Position.GetRoom(map) == room)
                {
                    rooms.CheckAndMarkCleared(unit, room, map, tick);
                    return true;
                }
            if (AverageSuppression(members) >= ManeuverSuppressionLimit) return false;
            bool old = unit.force.doctrine.contactDrill == ContactDrill.AwaitOrders;
            // 1945: only the squad leader orders the entry, after his contact decision has settled
            // (a building assault has no contact decision to wait for).
            if (old && (!Leads(unit) || !assault && (!Decided(unit) || tick - unit.lastDecisionTick < PostDecisionDelay1945))) return false;
            IntVec3 from = Leads(unit) ? unit.leader.Position : members[0].pawn.Position;
            IntVec3 door = rooms.FindEntryDoor(from, room, map, danger, faction);
            // Step 16: no usable door, so the wall the squad is breaking is the way in.
            if (!door.IsValid && breach.HasValue && breach.Value.IsValid && danger?.InFunnel(faction, breach.Value) != true) door = breach.Value;
            if (!door.IsValid) return false;
            IntVec3 interior = rooms.FindInteriorCell(room, door, map, danger, faction);
            if (!interior.IsValid) return false;
            IntVec3 outside = CellOutside(door, room, map, danger, faction);
            return old ? Enter1945(unit, members, map, danger, faction, room, door, interior, outside, tick, assault)
                : EnterModern(unit, map, danger, room, door, interior, outside, tick, assault);
        }

        /// <summary>
        /// The chosen entry element stacks up on the wall beside the door first (RaidStackUp); when
        /// it is already going in, or no stack is possible there, it goes straight to the interior cell.
        /// </summary>
        private static bool SendEntryTeam(RaidUnit squad, List<RaidMember> team, bool alreadyEntering, Map map, MapComponent_RaidDanger danger,
            Room room, IntVec3 door, IntVec3 interior, int tick, bool assault = false)
        {
            if (team.Count == 0) return false;
            // Step 15: the squad's breacher stacks with the entry team, right behind the pointman.
            if (!alreadyEntering && RaidStackUp.TryBegin(squad, RaidStackUp.WithBreacher(squad, team, danger), door, room, interior, map, danger, tick, assault))
                return true;
            // Step 16: a building assault only goes in by a stack-up; without one the Lord's assault goes on.
            if (assault) return false;
            for (int i = 0; i < team.Count; i++) RaidDuties.Order(team[i], RaidOrder.Advance, interior, RoomEntryRadius, tick);
            return true;
        }

        // Where the support element waits: an open cell outside the room near the door, never in a passage or funnel,
        // nor in the cone a shooter inside covers through the door.
        private static IntVec3 CellOutside(IntVec3 door, Room room, Map map, MapComponent_RaidDanger danger, Faction faction)
        {
            int radial = GenRadial.NumCellsInRadius(RoomSupportSearch);
            IntVec3 entryDir = RaidStackUp.ResolveEntryDir(door, room, map);
            for (int i = 1; i < radial; i++)
            {
                IntVec3 c = door + GenRadial.RadialPattern[i];
                if (!c.InBounds(map) || !c.Standable(map)) continue;
                if (entryDir != IntVec3.Zero && RaidStackUp.IsInExposureCone(c, door, entryDir)) continue;
                Room at = c.GetRoom(map);
                if (at == null || at == room || at.IsDoorway || danger?.InFunnel(faction, c) == true || danger?.IsChoke(c) == true) continue;
                if (map.reachability.CanReach(door, c, PathEndMode.OnCell, TraverseMode.PassDoors, Danger.Deadly)) return c;
            }
            return IntVec3.Invalid;
        }

        private static bool Pinned(RaidMember m) => SuppressionService.State(m.pawn) == SuppressionState.Pinned;

        // Marine: one unpinned fireteam goes in, preferably the one already assaulting; a sibling supports outside.
        private static bool EnterModern(RaidUnit squad, Map map, MapComponent_RaidDanger danger, Room room, IntVec3 door, IntVec3 interior,
            IntVec3 outside, int tick, bool assault = false)
        {
            List<RaidUnit> teams = squad.children;
            RaidUnit entry = null;
            int entryRank = int.MaxValue;
            for (int t = 0; t < teams.Count; t++)
            {
                RaidUnit team = teams[t];
                if (!Leads(team) || team.decisionDueTick >= 0) continue;
                int present = 0, advancing = 0;
                bool pinned = false, entering = false;
                for (int i = 0; i < team.members.Count; i++)
                {
                    RaidMember m = team.members[i];
                    if (!Present(m)) continue;
                    present++;
                    pinned |= Pinned(m);
                    if (m.order == RaidOrder.Advance) advancing++;
                    entering |= m.order == RaidOrder.Advance && m.orderFocus == interior;
                }
                if (present == 0 || pinned) continue;
                // Already going in, then assaulting, then the nearest to the door.
                int rank = entering ? -2 : advancing * 2 >= present ? -1 : team.leader.Position.DistanceToSquared(door);
                if (rank < entryRank) { entry = team; entryRank = rank; }
            }
            if (entry == null) return false;
            var entryTeam = new List<RaidMember>(entry.members.Count);
            bool alreadyEntering = false;
            for (int i = 0; i < entry.members.Count; i++)
            {
                RaidMember m = entry.members[i];
                if (!Present(m)) continue;
                entryTeam.Add(m);
                alreadyEntering |= m.order == RaidOrder.Advance && m.orderFocus == interior;
            }
            if (!SendEntryTeam(squad, entryTeam, alreadyEntering, map, danger, room, door, interior, tick, assault)) return false;
            if (!outside.IsValid) return true;
            for (int t = 0; t < teams.Count; t++)
            {
                RaidUnit team = teams[t];
                if (team == entry || !Leads(team)) continue;
                bool any = false;
                for (int i = 0; i < team.members.Count; i++)
                    if (Present(team.members[i]) && !Pinned(team.members[i]))
                    {
                        RaidDuties.Order(team.members[i], RaidOrder.Support, outside, SupportRadius, tick);
                        any = true;
                    }
                if (any) break;
            }
            return true;
        }

        // 1945: the squad leader sends up to four riflemen he can make hear him; the B team supports outside.
        private static bool Enter1945(RaidUnit squad, List<RaidMember> members, Map map, MapComponent_RaidDanger danger, Faction faction,
            Room room, IntVec3 door, IntVec3 interior, IntVec3 outside, int tick, bool assault = false)
        {
            Pawn leader = squad.leader;
            int issued = 0, entering = 0;
            for (int i = 0; i < members.Count; i++)
            {
                RaidMember m = members[i];
                if (m.order == RaidOrder.Advance && m.orderFocus == interior) entering++;
            }
            bool alreadyEntering = entering > 0;
            var team = new List<RaidMember>(CommandCapacity1945);
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < members.Count && issued < CommandCapacity1945; i++)
                {
                    RaidMember m = members[i];
                    if (m.pawn == leader || m.order == RaidOrder.Withdraw || danger != null && danger.InFunnel(faction, m.pawn.Position)) continue;
                    // Step 17: a building assault without contact is called at the normal voice range.
                if (!InVoiceRange(squad, m, inCombat: !assault) || Pinned(m)) continue;
                    if (pass == 0)
                    {
                        if (!ManeuverRole(m) || entering >= CommandCapacity1945 || m.order == RaidOrder.Advance && m.orderFocus == interior) continue;
                        entering++;
                        team.Add(m);
                        issued++;
                    }
                    else if (SupportRole(m) && outside.IsValid && RaidDuties.Order(m, RaidOrder.Support, outside, SupportRadius, tick)) issued++;
                }
                // The riflemen the squad leader called up stack on the wall, or go straight in.
                if (pass == 0 && !SendEntryTeam(squad, team, alreadyEntering, map, danger, room, door, interior, tick, assault) && assault) return false;
            }
            return entering > 0;
        }

        // A sibling of the bounding team holds or supports.
        private static bool AnyOtherCovers(List<RaidUnit> teams, RaidUnit except)
        {
            for (int t = 0; t < teams.Count; t++)
            {
                if (teams[t] == except) continue;
                List<RaidMember> ms = teams[t].members;
                for (int i = 0; i < ms.Count; i++)
                    if (Present(ms[i]) && (ms[i].order == RaidOrder.Hold || ms[i].order == RaidOrder.Support)) return true;
            }
            return false;
        }

        /// <summary>Orders a whole unit at once (used by withdrawal; withdraw applies immediately).</summary>
        public static void OrderUnit(RaidUnit unit, RaidOrder order, IntVec3 focus, float radius, int tick)
        {
            foreach (RaidMember m in unit.AllMembers.Where(Present)) RaidDuties.Order(m, order, focus, radius, tick);
        }
    }

    // ---- Event inputs (observation only; no Job is changed here) ----

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Pawn_MindState), nameof(Pawn_MindState.Notify_DamageTaken))]
    public static class Patch_RaidAI_Hit
    {
        public static void Postfix(Pawn_MindState __instance, DamageInfo dinfo)
        {
            Pawn pawn = __instance.pawn;
            if (pawn == null || !pawn.Spawned || pawn.Dead) return;
            // Built-in suppression: every humanlike pawn hit by fire or blast, player included (design 10.4).
            if (dinfo.Def != null && (dinfo.Def.isRanged || dinfo.Def.isExplosive))
                GameComponent_RaidSuppression.Instance?.AddSuppression(pawn, GameComponent_RaidSuppression.HitAmount(dinfo.Amount));
            Thing instigator = dinfo.Instigator;
            // Step 18: a sprung trap is reported once by Patch_RaidAI_Trap (DangerKind.Trap); its damage
            // is no shooter to face, halt for or take cover from.
            if (instigator == null || instigator is Building_Trap || !instigator.HostileTo(pawn)) return;
            RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(pawn);
            if (member == null) return;
            int tick = GenTicks.TicksGame;
            if (dinfo.Def != null && dinfo.Def.isRanged) RaidFireControl.RecordMemberShot(member, false, tick);
            RaidSquadBrain.OnCasualty(member, DangerKind.Hit, instigator, dinfo.Amount, tick);
        }
    }

    // Near misses suppress every humanlike pawn (design 10.4) and are counted per squad.
    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Notify_BulletImpactNearby))]
    public static class Patch_RaidAI_NearMiss
    {
        public static void Postfix(Pawn __instance)
        {
            GameComponent_RaidSuppression.Instance?.AddSuppression(__instance, GameComponent_RaidSuppression.NearMissAmount);
            RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(__instance);
            if (member == null) return;
            RaidSquadBrain.DrillUnit(member).nearMisses++;
            RaidFireControl.RecordMemberShot(member, false, GenTicks.TicksGame);
        }
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Lord), nameof(Lord.Notify_PawnDowned))]
    public static class Patch_RaidAI_Downed
    {
        public static void Postfix(Lord __instance, Pawn pawn)
        {
            RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(pawn);
            if (member != null) RaidSquadBrain.OnCasualty(member, DangerKind.Down, null, 0f, GenTicks.TicksGame);
            RaidDuties.Reapply(__instance);
        }
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Lord), nameof(Lord.Notify_PawnLost))]
    public static class Patch_RaidAI_Lost
    {
        public static void Postfix(Pawn pawn, PawnLostCondition cond, DamageInfo? dinfo)
        {
            if (cond != PawnLostCondition.Killed) return;
            RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(pawn);
            if (member != null) RaidSquadBrain.OnCasualty(member, DangerKind.Death, dinfo?.Instigator, 0f, GenTicks.TicksGame);
        }
    }

    [DoctrineRaidAI]
    [HarmonyPatch(typeof(Building_Trap), nameof(Building_Trap.Spring))]
    public static class Patch_RaidAI_Trap
    {
        public static void Postfix(Building_Trap __instance, Pawn p)
        {
            RaidMember member = GameComponent_RaidForces.Instance?.MemberOf(p);
            if (member != null) RaidSquadBrain.OnCasualty(member, DangerKind.Trap, __instance, 0f, GenTicks.TicksGame);
        }
    }
}
