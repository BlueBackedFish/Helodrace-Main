using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Helodrace.RaidAI
{
    /// <summary>Owns every live raid force and advances command state.</summary>
    [DoctrineRaidAI]
    public sealed class GameComponent_RaidForces : GameComponent
    {
        public const int CommandIntervalTicks = 15;

        private int nextId = 1;
        private List<RaidForce> forces = new List<RaidForce>();
        private readonly Dictionary<Pawn, RaidMember> byPawn = new Dictionary<Pawn, RaidMember>();
        // The same members in tree order, so brains run in a deterministic order.
        private readonly List<RaidMember> members = new List<RaidMember>();
        private bool indexDirty = true;

        public GameComponent_RaidForces(Game game) { }

        public static GameComponent_RaidForces Instance => Current.Game?.GetComponent<GameComponent_RaidForces>();
        public IReadOnlyList<RaidForce> Forces => forces;

        public int AllocateId() => nextId++;

        public void Register(RaidForce force)
        {
            force.LinkTree();
            force.UpdateCommand(GenTicks.TicksGame);
            forces.Add(force);
            indexDirty = true;
        }

        public RaidMember MemberOf(Pawn pawn)
        {
            if (pawn == null) return null;
            if (indexDirty) RebuildIndex();
            return byPawn.TryGetValue(pawn, out RaidMember member) ? member : null;
        }

        public override void GameComponentTick()
        {
            int tick = GenTicks.TicksGame;
            if (forces.Count == 0) return;
            if (tick % CommandIntervalTicks == 0)
            {
                foreach (RaidForce force in forces) force.UpdateCommand(tick);
                forces.RemoveAll(force => force.IsFinished(tick));
                // Finished forces and pruned dead members leave the index stale; it is
                // rebuilt lazily on the next lookup.
                indexDirty = true;
            }
            // Soldier brains decide on their own staggered cadence or right after an event.
            if (indexDirty) RebuildIndex();
            foreach (RaidMember member in members) SoldierBrainDriver.Tick(member, tick);
        }

        private void RebuildIndex()
        {
            byPawn.Clear();
            members.Clear();
            foreach (RaidForce force in forces)
                foreach (RaidMember member in force.AllMembers)
                    if (member.pawn != null && !byPawn.ContainsKey(member.pawn))
                    {
                        byPawn[member.pawn] = member;
                        members.Add(member);
                    }
            indexDirty = false;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref nextId, "nextId", 1);
            Scribe_Collections.Look(ref forces, "forces", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                forces ??= new List<RaidForce>();
                forces.RemoveAll(force => force == null || force.doctrine == null || force.roots.Count == 0);
                indexDirty = true;
            }
        }
    }
}
