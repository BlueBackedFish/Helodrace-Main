using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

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

    // A unit's state in the contact drill (design 7). What the leader then does
    // is the squad brain's (N6); the drill only records who decides.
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

        // A point the member's leader assigned; Invalid when none.
        public IntVec3 assignedCell = IntVec3.Invalid;
        // Not saved: rebuilt after a load from what the soldier sees.
        [Unsaved] private SoldierBrain brain;

        public RaidBillet Billet => unit.def.billets[billetIndex];
        public RaidRoleDef Role => Billet.role;
        public SoldierBrain Brain => brain ??= new SoldierBrain(this);
        public bool HasBrain => brain != null;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref billetIndex, "billet");
            Scribe_Values.Look(ref assignedCell, "assignedCell", IntVec3.Invalid);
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
        public Pawn leader;
        public int confusedUntilTick = -1;
        public UnitContactState contactState;
        public int contactTick = -1, lastContactTick = -1;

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
            Scribe_References.Look(ref leader, "leader");
            Scribe_Values.Look(ref confusedUntilTick, "confusedUntil", -1);
            Scribe_Values.Look(ref contactState, "contactState");
            Scribe_Values.Look(ref contactTick, "contactTick", -1);
            Scribe_Values.Look(ref lastContactTick, "lastContactTick", -1);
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
            contactState != UnitContactState.None && tick - lastContactTick <= SoldierBrain.ContactMemoryTicks;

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
        public float points, spent, support;
        public List<RaidUnit> roots = new List<RaidUnit>();

        public IEnumerable<RaidUnit> AllUnits => roots.SelectMany(r => r.SelfAndDescendants);
        public IEnumerable<RaidMember> AllMembers => AllUnits.SelectMany(u => u.members);
        public string GetUniqueLoadID() => "HD_RaidForce_" + id;

        // Set once a member stands on a map. Before that the force is still
        // generating or in transit (drop pods, transport), and nobody is "missing".
        public bool arrived;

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
        public bool IsFinished(int tick) =>
            AllMembers.All(m => m.pawn == null)
            || (arrived ? !AllMembers.Any(m => m.pawn != null && m.pawn.Spawned && m.pawn.Faction == faction)
                        : tick > createdTick + ArrivalTimeoutTicks);

        public void UpdateCommand(int tick)
        {
            // A dead or discarded pawn leaves its billet vacant. Holding the reference
            // would also keep a pawn the world pawn collector may delete.
            foreach (RaidMember member in AllMembers)
                if (member.pawn != null && (member.pawn.Dead || member.pawn.Discarded || member.pawn.Destroyed))
                    member.pawn = null;
            foreach (RaidUnit unit in AllUnits)
                if (unit.leader != null && (unit.leader.Dead || unit.leader.Discarded || unit.leader.Destroyed))
                    unit.leader = null;
            if (!arrived) arrived = AllMembers.Any(m => m.pawn != null && m.pawn.Spawned);
            foreach (RaidUnit root in roots) root.UpdateCommand(tick);
        }

        public void LinkTree()
        {
            foreach (RaidUnit root in roots) Link(root, null);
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
            Scribe_Values.Look(ref support, "support");
            Scribe_Values.Look(ref arrived, "arrived");
            Scribe_Values.Look(ref createdTick, "createdTick");
            Scribe_Collections.Look(ref roots, "roots", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                roots ??= new List<RaidUnit>();
                LinkTree();
            }
        }
    }
}
