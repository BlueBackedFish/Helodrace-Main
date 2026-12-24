using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.RaidAI
{
    public enum CommandState
    {
        // The original commander leads.
        Normal,
        // The leading commander was lost; nobody leads until the confusion ends.
        Confused,
        // A successor leads.
        Acting,
        // Nobody in the unit can lead.
        Leaderless
    }

    // A unit's state in the contact drill (design 7): who changes its Duty next.
    public enum UnitContactState
    {
        None,
        // 1945: hold and wait for the unit leader's orders.
        AwaitingOrders,
        // Modern: the team leader starts fire and movement on his own.
        LeaderDecides
    }

    /// <summary>One person filling one billet of one unit.</summary>
    public sealed class RaidMember : IExposable
    {
        public Pawn pawn;
        public RaidUnit unit;
        // Billet index in unit.def.billets (saved instead of the billet object).
        public int billetIndex;

        // The Duty the member's leader ordered. None: the raid Lord's own duty runs.
        public RaidOrder order;
        public IntVec3 orderFocus = IntVec3.Invalid;
        public float orderRadius;
        public int orderTick = -1;
        // The order only keeps the member out of a fatal funnel (design 3.4).
        public bool funnelHold;
        // Where a funnel-held member was heading, for the detour check.
        public IntVec3 funnelGoal = IntVec3.Invalid;
        // Step 26: when his way to that goal was last searched; the longest wait is searched first.
        [Unsaved] public int funnelCheckTick = -99999;
        // The Lord's own duty while an order replaces it; restored when the order ends.
        public PawnDuty lordDuty;
        // A grenade the squad leader told this member to throw (RaidOrdnance); short-lived, not saved.
        [Unsaved] public OrdnanceKind pendingOrdnance;
        [Unsaved] public IntVec3 pendingOrdnanceTarget = IntVec3.Invalid;
        [Unsaved] public int pendingOrdnanceExpireTick = -1;
        // Step 23: the breach shoulder a stacked thrower steps onto to throw round the door frame; Invalid when he throws from where he stands.
        [Unsaved] public IntVec3 pendingOrdnanceFrom = IntVec3.Invalid;
        // First squad review that found the member at its Move/Advance focus; -1 until then and after each new order.
        [Unsaved] public int arrivedTick = -1;
        // The Hold only keeps a breacher who ran ahead from leaving the squad behind (RaidSquadBrain.HoldSoloBreachers).
        [Unsaved] public bool breacherHold;
        [Unsaved] public int breacherReleaseTick = -99999;
        [Unsaved] public IntVec3 breacherGoal = IntVec3.Invalid;
        // Step 17: the last time this member reacted on its own to being shot at (RaidSquadBrain.ReactToUnderFire).
        [Unsaved] public int lastReflexTick = -99999;
        // Step 19: the order is the squad's cohesive march (RaidSquadBrain.AdvanceCohesively); any new order clears it.
        [Unsaved] public bool marchOrder;

        public RaidBillet Billet => unit.def.billets[billetIndex];
        public RaidRoleDef Role => Billet.role;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref billetIndex, "billet");
            Scribe_Values.Look(ref order, "order");
            Scribe_Values.Look(ref orderFocus, "orderFocus", IntVec3.Invalid);
            Scribe_Values.Look(ref orderRadius, "orderRadius");
            Scribe_Values.Look(ref orderTick, "orderTick", -1);
            Scribe_Values.Look(ref funnelHold, "funnelHold");
            Scribe_Values.Look(ref funnelGoal, "funnelGoal", IntVec3.Invalid);
            Scribe_Deep.Look(ref lordDuty, "lordDuty");
        }
    }

    /// <summary>A node of the force tree: a platoon, squad or team.</summary>
    public sealed class RaidUnit : IExposable
    {
        public string id;
        public RaidUnitDef def;
        // 1st, 2nd ... among siblings of the same def.
        public int number;
        public List<RaidMember> members = new List<RaidMember>();
        public List<RaidUnit> children = new List<RaidUnit>();
        public CommandState state;
        // What the platoon gave this squad to do (N7).
        public SquadTask task;
        public Pawn leader;
        public int confusedUntilTick = -1;
        public UnitContactState contactState;
        public int contactTick = -1, lastContactTick = -1;
        // Where the latest fire on this unit came from; Invalid when unknown.
        public IntVec3 threatCell = IntVec3.Invalid;
        // The leader's decision after an event is due at this tick; -1 when none is pending.
        public int decisionDueTick = -1;
        // Near misses since the last decision; counted, never handled one by one.
        [Unsaved] public int nearMisses;
        [Unsaved] public int lastDecisionTick = -99999;
        // Shots the unit fired and took in the current 300-tick window (fire superiority, design 8.1).
        [Unsaved] public int shotsFiredWindow, shotsReceivedWindow, fireWindowStartTick;
        // When the unit last ordered a smoke screen and a frag (RaidOrdnance cooldowns).
        [Unsaved] public int lastSmokeOrderTick = -99999, lastFragOrderTick = -99999;
        // Step 17: the last time squadmates were stopped to return fire for a hit buddy.
        [Unsaved] public int lastBuddyReflexTick = -99999;
        // Step 19: the squad's one approach out of contact (RaidSquadBrain.AdvanceCohesively): where it marches,
        // the wall it breaks there (Invalid when the way is open), the current march leg, and a pause after release.
        [Unsaved] public IntVec3 approachTarget = IntVec3.Invalid, approachBarrier = IntVec3.Invalid, marchPoint = IntVec3.Invalid;
        // Step 20: the colony objective the approach was picked for (the squad advances on it when no wall is broken).
        [Unsaved] public IntVec3 approachObjective = IntVec3.Invalid;
        [Unsaved] public int approachIdleUntilTick = -1;
        // Step 26: members were just let go; those by a funnel are watched more often until this tick.
        [Unsaved] public int funnelCloseWatchUntilTick = -1;
        // Step 23: the wall or door the squad last broke through and when; for a while no other wall beside it is broken.
        [Unsaved] public IntVec3 lastBreachedCell = IntVec3.Invalid;
        [Unsaved] public int lastBreachedTick = -99999;

        public void ClearApproach()
        {
            approachTarget = IntVec3.Invalid;
            approachBarrier = IntVec3.Invalid;
            marchPoint = IntVec3.Invalid;
            approachObjective = IntVec3.Invalid;
        }
        // What the unit knows of the enemy (design 2.2); rebuilt after a load.
        [Unsaved] private UnitSituation situation;
        public UnitSituation Situation => situation ??= new UnitSituation();
        // Drone operations of a Marine squad (N9); null until its operator first acts.
        public SquadDroneState drones;
        public SquadDroneState Drones => drones ??= new SquadDroneState();
        // Pre-breach stack-up (RaidStackUp); volatile, a squad loaded mid-stack starts its entry again.
        [Unsaved] private StackUpState stackUp;
        public StackUpState StackUp => stackUp ??= new StackUpState();
        public bool HasActiveStackUp => stackUp != null && stackUp.stage != StackUpStage.None;
        // The leader's latest decision as a short tag for the debug overlay and order log; not saved.
        [Unsaved] public string lastDecision = "";
        [Unsaved] public int lastDecisionReasonTick = -1;

        public void RecordDecision(string reason, int tick)
        {
            lastDecision = reason;
            lastDecisionReasonTick = tick;
        }

        public RaidUnit parent;
        public RaidForce force;

        public RaidMember Commander => members.FirstOrDefault(m => m.Billet.commander);
        public Pawn OriginalCommander => Commander?.pawn;
        public IEnumerable<RaidUnit> SelfAndDescendants => Enumerable.Repeat(this, 1).Concat(children.SelectMany(c => c.SelfAndDescendants));
        public IEnumerable<RaidMember> AllMembers => SelfAndDescendants.SelectMany(u => u.members);

        public void ExposeData()
        {
            Scribe_Values.Look(ref id, "id");
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref number, "number");
            Scribe_Collections.Look(ref members, "members", LookMode.Deep);
            Scribe_Collections.Look(ref children, "children", LookMode.Deep);
            Scribe_Values.Look(ref state, "state");
            Scribe_Values.Look(ref task, "task");
            Scribe_References.Look(ref leader, "leader");
            Scribe_Values.Look(ref confusedUntilTick, "confusedUntil", -1);
            Scribe_Values.Look(ref contactState, "contactState");
            Scribe_Values.Look(ref contactTick, "contactTick", -1);
            Scribe_Values.Look(ref lastContactTick, "lastContactTick", -1);
            Scribe_Values.Look(ref threatCell, "threatCell", IntVec3.Invalid);
            Scribe_Values.Look(ref decisionDueTick, "decisionDue", -1);
            Scribe_Deep.Look(ref drones, "drones");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                members ??= new List<RaidMember>();
                children ??= new List<RaidUnit>();
            }
        }

        /// <summary>
        /// The line of succession: original commander, the explicit line inside the
        /// unit, child unit commanders in child order, then everyone else in the
        /// unit's subtree by role authority. Pawn ID breaks ties so the order is stable.
        /// </summary>
        public IEnumerable<Pawn> SuccessionLine()
        {
            var seen = new HashSet<Pawn>();
            if (OriginalCommander != null && seen.Add(OriginalCommander)) yield return OriginalCommander;
            foreach (RaidMember member in members.Where(m => m.Billet.succession >= 0 && m.pawn != null)
                .OrderBy(m => m.Billet.succession).ThenBy(m => m.pawn.thingIDNumber))
                if (seen.Add(member.pawn)) yield return member.pawn;
            if (def.childCommandersSucceed)
                foreach (RaidUnit child in children)
                    if (child.OriginalCommander != null && seen.Add(child.OriginalCommander)) yield return child.OriginalCommander;
            foreach (RaidMember member in AllMembers.Where(m => m.pawn != null)
                .OrderByDescending(m => m.Role.authority).ThenBy(m => m.pawn.thingIDNumber))
                if (seen.Add(member.pawn)) yield return member.pawn;
        }

        /// <summary>A member of this unit is in contact: start the drill or keep it going.</summary>
        public void ReportContact(int tick)
        {
            if (contactState == UnitContactState.None)
            {
                contactState = force.doctrine.contactDrill == ContactDrill.AwaitOrders
                    ? UnitContactState.AwaitingOrders : UnitContactState.LeaderDecides;
                contactTick = tick;
            }
            lastContactTick = tick;
        }

        public bool InContact(int tick) =>
            contactState != UnitContactState.None && tick - lastContactTick <= ContactMemoryTicks;

        /// <summary>Step 26: the enemy the contact was with is dealt with: the unit and its teams go on.</summary>
        public void EndContact()
        {
            contactState = UnitContactState.None;
            contactTick = decisionDueTick = -1;
            for (int i = 0; i < children.Count; i++) children[i].EndContact();
        }

        // A contact the unit has not been reminded of for this long is over.
        public const int ContactMemoryTicks = 900;

        /// <summary>Advance the command state. Children update first so a platoon sees its squads' state.</summary>
        public void UpdateCommand(int tick)
        {
            foreach (RaidUnit child in children) child.UpdateCommand(tick);
            if (contactState != UnitContactState.None && !InContact(tick))
            {
                contactState = UnitContactState.None;
                contactTick = -1;
            }
            Pawn original = OriginalCommander;
            if (force.CanLead(original))
            {
                // The original commander leads whenever able, also after recovering.
                leader = original; state = CommandState.Normal; confusedUntilTick = -1;
                return;
            }
            if (state == CommandState.Confused)
            {
                if (tick < confusedUntilTick) return;
                Pawn successor = SuccessionLine().FirstOrDefault(force.CanLead);
                leader = successor;
                state = successor == null ? CommandState.Leaderless : CommandState.Acting;
                confusedUntilTick = -1;
                return;
            }
            if (state == CommandState.Leaderless)
            {
                // Someone recovered; a new commander still needs time to take over.
                if (SuccessionLine().Any(force.CanLead)) Confuse(tick);
                return;
            }
            // Normal or Acting with a leader who can no longer lead.
            if (!force.CanLead(leader)) Confuse(tick);
        }

        private void Confuse(int tick)
        {
            leader = null;
            state = CommandState.Confused;
            confusedUntilTick = tick + force.doctrine.commandLossTicks;
        }
    }

    /// <summary>One raid's organization: the unit tree and the points it was built from.</summary>
    public sealed class RaidForce : IExposable, ILoadReferenceable
    {
        public int id;
        public Faction faction;
        public RaidDoctrineDef doctrine;
        // Raid points: the budget, what the units cost, and the rest kept for support fire (design 11).
        public float points, spent, supportPoints;
        public List<RaidUnit> roots = new List<RaidUnit>();
        // The last support fire request (RaidSupportFire cooldown).
        public int lastSupportTick = -99999;
        // A support fire request on its way; lost on load like messages in flight.
        [Unsaved] public PendingSupportFire pendingSupport;
        // The platoon's latest decision as a short tag for the debug overlay and order log; not saved.
        [Unsaved] public string lastPlatoonDecision = "";
        [Unsaved] public int lastPlatoonDecisionTick = -1;

        public void RecordDecision(string reason, int tick)
        {
            lastPlatoonDecision = reason;
            lastPlatoonDecisionTick = tick;
        }

        public IEnumerable<RaidUnit> AllUnits => roots.SelectMany(r => r.SelfAndDescendants);
        // The same units as a list, built when the tree is linked; ticked without allocation.
        [Unsaved] private List<RaidUnit> units = new List<RaidUnit>();
        public List<RaidUnit> Units => units;
        // A fatal funnel appeared: review every squad on the next tick.
        [Unsaved] public bool funnelReviewPending;
        // Contact reports between unit leaders (design 8.2); reports in flight are lost on load.
        [Unsaved] private RaidCommNet commNet;
        public RaidCommNet CommNet => commNet ??= new RaidCommNet();
        public IEnumerable<RaidMember> AllMembers => AllUnits.SelectMany(u => u.members);
        public string GetUniqueLoadID() => "HD_RaidForce_" + id;

        // Set once a member stands on a map. Before that the force is still
        // generating or in transit (drop pods, transport), and nobody is "missing".
        public bool arrived;

        // The platoon's operation plan (N7, design 9.2) and the strength the force was raised with.
        public OperationPlan plan = new OperationPlan();
        public OperationPlan Plan => plan ??= new OperationPlan();
        public int initialMemberCount;

        /// <summary>Members holding a pawn; at registration, the strength the force was raised with.</summary>
        public int CountFilledBillets()
        {
            int count = 0;
            foreach (RaidUnit unit in AllUnits)
                foreach (RaidMember member in unit.members)
                    if (member.pawn != null) count++;
            return count;
        }

        /// <summary>Whether a pawn can exercise command now. After arrival, a pawn off the map cannot.</summary>
        public bool CanLead(Pawn pawn) => pawn != null && !pawn.Destroyed && !pawn.Dead && !pawn.Downed
            && !pawn.InMentalState && pawn.Faction == faction && !pawn.IsPrisoner && (pawn.Spawned || !arrived);

        public int createdTick;
        // A force whose pawns never reach a map (a cancelled incident, a quest that
        // never spawns them) is dropped after this long.
        public const int ArrivalTimeoutTicks = 60000;

        /// <summary>
        /// The force is over when every billet is vacant, when it arrived and nobody
        /// of it is left on a map, or when it never arrived in time.
        /// </summary>
        public bool IsFinished(int tick)
        {
            bool anyPawn = false;
            for (int u = 0; u < units.Count; u++)
            {
                List<RaidMember> members = units[u].members;
                for (int i = 0; i < members.Count; i++)
                {
                    Pawn pawn = members[i].pawn;
                    if (pawn == null) continue;
                    // Someone of the force still stands on a map: not finished.
                    if (arrived && pawn.Spawned && pawn.Faction == faction) return false;
                    anyPawn = true;
                }
            }
            if (!anyPawn) return true;
            return arrived || tick > createdTick + ArrivalTimeoutTicks;
        }

        /// <summary>Advances command state. Returns whether a member's billet was vacated.</summary>
        public bool UpdateCommand(int tick)
        {
            bool pruned = false;
            // A dead or discarded pawn leaves its billet vacant. Holding the reference
            // would also keep a pawn the world pawn collector may delete.
            for (int u = 0; u < units.Count; u++)
            {
                RaidUnit unit = units[u];
                List<RaidMember> members = unit.members;
                for (int i = 0; i < members.Count; i++)
                {
                    RaidMember member = members[i];
                    Pawn pawn = member.pawn;
                    if (pawn == null) continue;
                    if (pawn.Dead || pawn.Discarded || pawn.Destroyed)
                    {
                        member.pawn = null;
                        pruned = true;
                    }
                    else if (!arrived && pawn.Spawned) arrived = true;
                }
                if (unit.leader != null && (unit.leader.Dead || unit.leader.Discarded || unit.leader.Destroyed))
                    unit.leader = null;
            }
            for (int i = 0; i < roots.Count; i++) roots[i].UpdateCommand(tick);
            return pruned;
        }

        public void LinkTree()
        {
            foreach (RaidUnit root in roots) Link(root, null);
            units = AllUnits.ToList();
        }

        private void Link(RaidUnit unit, RaidUnit parent)
        {
            unit.force = this;
            unit.parent = parent;
            foreach (RaidMember member in unit.members) member.unit = unit;
            foreach (RaidUnit child in unit.children) Link(child, unit);
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref id, "id");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Defs.Look(ref doctrine, "doctrine");
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref spent, "spent");
            Scribe_Values.Look(ref supportPoints, "supportPoints");
            Scribe_Values.Look(ref lastSupportTick, "lastSupportTick", -99999);
            Scribe_Values.Look(ref arrived, "arrived");
            Scribe_Values.Look(ref createdTick, "createdTick");
            Scribe_Values.Look(ref initialMemberCount, "initialMembers");
            Scribe_Deep.Look(ref plan, "plan");
            Scribe_Collections.Look(ref roots, "roots", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                roots ??= new List<RaidUnit>();
                plan ??= new OperationPlan();
                LinkTree();
                // Every billet was filled when the force was raised.
                if (initialMemberCount <= 0) initialMemberCount = AllMembers.Count();
            }
        }
    }
}
