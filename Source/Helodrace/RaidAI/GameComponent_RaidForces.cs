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
        private bool indexDirty = true;

        public GameComponent_RaidForces(Game game) => Tactics.BasicRaidAI.Clear();

        public static GameComponent_RaidForces Instance => Current.Game?.GetComponent<GameComponent_RaidForces>();
        public IReadOnlyList<RaidForce> Forces => forces;

        public int AllocateId() => nextId++;

        public void Register(RaidForce force)
        {
            force.LinkTree();
            if (force.initialMemberCount <= 0) force.initialMemberCount = force.CountFilledBillets();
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
                bool pruned = false;
                for (int i = 0; i < forces.Count; i++) pruned |= forces[i].UpdateCommand(tick);
                // Finished forces and pruned dead members leave the index stale; it is
                // rebuilt lazily on the next lookup.
                if (forces.RemoveAll(force => force.IsFinished(tick)) > 0 || pruned) indexDirty = true;
            }
            // Squad tactics: pending leader decisions and the staggered 180-tick review; the platoon's
            // staggered 600-tick operational judgement. Per pawn only a tile lookup every 60 ticks (Step 21).
            for (int i = 0; i < forces.Count; i++)
            {
                RaidSquadBrain.Tick(forces[i], tick);
                RaidPlatoonBrain.Tick(forces[i], tick);
                // Step 21: members piled on one tile in a combat wait, one force per tick.
                if ((tick + i) % RaidDuties.UnstackCheckTicks == 0) RaidDuties.NudgeStacked(forces[i]);
            }
        }

        private void RebuildIndex()
        {
            byPawn.Clear();
            foreach (RaidForce force in forces)
                foreach (RaidMember member in force.AllMembers)
                    if (member.pawn != null) byPawn[member.pawn] = member;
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
