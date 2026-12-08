using System.Linq;
using System.Text;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Helodrace.RaidAI
{
    /// <summary>Developer-mode tools for the doctrine raid AI. Output is developer-only and not translated.</summary>
    public static class RaidForceDebug
    {
        public static string Describe(RaidForce force)
        {
            var text = new StringBuilder();
            text.Append($"Raid force #{force.id} {force.doctrine.defName} {force.faction?.Name}: points={force.points:0} spent={force.spent:0} support={force.supportPoints:0}").Append('\n');
            foreach (RaidUnit root in force.roots) Describe(root, 1, text);
            return text.ToString();
        }

        private static void Describe(RaidUnit unit, int depth, StringBuilder text)
        {
            string indent = new string(' ', depth * 2);
            text.Append($"{indent}{unit.def.LabelCap} {unit.number} [{unit.state}] leader={unit.leader?.LabelShort ?? "-"}").Append('\n');
            foreach (RaidMember member in unit.members)
            {
                string status = member.pawn == null ? "vacant" : member.pawn.Downed ? "downed" : "ready";
                text.Append($"{indent}  - {member.Role.LabelCap}: {member.pawn?.LabelShort ?? "-"} ({member.pawn?.equipment?.Primary?.def.defName ?? "no weapon"}, {status})").Append('\n');
            }
            foreach (RaidUnit child in unit.children) Describe(child, depth + 1, text);
        }

        /// <summary>Contact state, orders and Duties of every member (live state, so not part of <see cref="Describe(RaidForce)"/>).</summary>
        public static string DescribeOrders(RaidForce force)
        {
            int tick = GenTicks.TicksGame;
            var text = new StringBuilder();
            text.Append($"Orders of raid force #{force.id} at tick {tick}").Append(NewLine);
            OperationPlan plan = force.Plan;
            text.Append($"  plan coa={plan.currentCoa} alts={plan.alternativesTried} side={plan.flankSide} withdrawing={plan.withdrawing} obj={plan.objectiveCell} sbf={plan.sbfCell} aslt={plan.assaultPos} rally={plan.rallyPoint}"
                + $" P={plan.lastPressure:0.00} W={plan.lastWill:0.00} ratio={plan.lastRatio:0.0}/{plan.initialPowerRatio:0.0} cohesion={plan.lastCohesion:0.00}"
                + $" signal={plan.assaultSignaled}@{plan.assaultSignalTick} rfl={plan.rflActive}").Append(NewLine);
            text.Append($"  mission={plan.mission} complete={plan.missionComplete} stealth={plan.stealthActive} start={plan.missionStartTick}/{plan.missionTimeLimitTicks}"
                + $" patrol={plan.patrolIndex}/{plan.patrolWaypoints.Count} outpost={plan.outpostCell} sabotage={plan.sabotageTarget?.LabelShort ?? "-"}"
                + $" supportPoints={force.supportPoints:0} lastSupport={force.lastSupportTick} pending={force.pendingSupport?.kind.ToString() ?? "-"}"
                + $" flare={plan.flareUntilTick}@{plan.flareCell} jamming={plan.jammingUntilTick}").Append(NewLine);
            text.Append($"  platoonDecision={(force.lastPlatoonDecision.NullOrEmpty() ? "-" : force.lastPlatoonDecision)}@{force.lastPlatoonDecisionTick}").Append(NewLine);
            foreach (RaidUnit unit in force.AllUnits)
            {
                text.Append($"  {unit.def.LabelCap} {unit.number} task={unit.task} contact={unit.contactState} threat={unit.threatCell} due={unit.decisionDueTick} nearMisses={unit.nearMisses}"
                    + $" lastDecision={(unit.lastDecision.NullOrEmpty() ? "-" : unit.lastDecision)}@{unit.lastDecisionReasonTick}").Append(NewLine);
                foreach (RaidMember member in unit.members)
                {
                    if (member.pawn == null) continue;
                    string order = member.order == RaidOrder.None ? "lord" : $"{member.order}@{member.orderFocus} r={member.orderRadius}{(member.funnelHold ? " funnel" : "")}";
                    text.Append($"    - {member.Role.LabelCap}: {member.pawn.LabelShort} at {member.pawn.PositionHeld} order={order} duty={member.pawn.mindState?.duty?.def?.defName ?? "-"} job={member.pawn.CurJobDef?.defName ?? "-"}").Append(NewLine);
                }
            }
            return text.ToString();
        }

        private const char NewLine = (char)10;

        private static bool Ready()
        {
            if (GameComponent_RaidForces.Instance != null) return true;
            Messages.Message("Doctrine raid AI is not active (enable it in the mod settings and restart).", MessageTypeDefOf.RejectInput, false);
            return false;
        }

        public static RaidForce Spawn(FactionDef factionDef, RaidUnitDef unit, Map map, IntVec3 at)
        {
            Faction faction = Find.FactionManager.FirstFactionOfDef(factionDef);
            if (faction == null) return null;
            var parms = new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat, faction = faction, points = unit.PointCost,
                raidStrategy = RaidStrategyDefOf.ImmediateAttack, tile = map.Tile
            };
            var pawns = RaidForceGenerator.Generate(parms, out RaidForce force);
            foreach (Pawn pawn in pawns) GenSpawn.Spawn(pawn, CellFinder.StandableCellNear(at, map, 8), map);
            if (pawns.Count > 0) LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction), map, pawns);
            return force;
        }

        private static void SpawnAtMouse(string factionDef, string unitDef)
        {
            if (!Ready()) return;
            RaidForce force = Spawn(DefDatabase<FactionDef>.GetNamed(factionDef), DefDatabase<RaidUnitDef>.GetNamed(unitDef),
                Find.CurrentMap, UI.MouseCell());
            if (force != null) Log.Message(Describe(force));
        }

        [DebugAction("Helodrace/Raid AI", "Spawn 1945 rifle squad", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void Spawn1945Squad() => SpawnAtMouse("HD_HelodCivilLowFaction", "HD_RaidUnit_1945_RifleSquad");

        [DebugAction("Helodrace/Raid AI", "Spawn 1945 rifle platoon", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void Spawn1945Platoon() => SpawnAtMouse("HD_HelodCivilLowFaction", "HD_RaidUnit_1945_RiflePlatoon");

        [DebugAction("Helodrace/Raid AI", "Spawn modern rifle squad", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void SpawnModernSquad() => SpawnAtMouse("HD_HelodCivilHighFaction", "HD_RaidUnit_Marine_RifleSquad");

        [DebugAction("Helodrace/Raid AI", "Spawn modern rifle platoon", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void SpawnModernPlatoon() => SpawnAtMouse("HD_HelodCivilHighFaction", "HD_RaidUnit_Marine_RiflePlatoon");

        [DebugAction("Helodrace/Raid AI", "Log selected raider's force", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectSelected()
        {
            if (!Ready()) return;
            RaidMember member = GameComponent_RaidForces.Instance.MemberOf(Find.Selector.SingleSelectedThing as Pawn);
            if (member == null) { Messages.Message("Select one raid force member.", MessageTypeDefOf.RejectInput, false); return; }
            Log.Message(Describe(member.unit.force));
        }

        [DebugAction("Helodrace/Raid AI", "Log selected raider's squad orders", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void InspectOrders()
        {
            if (!Ready()) return;
            RaidMember member = GameComponent_RaidForces.Instance.MemberOf(Find.Selector.SingleSelectedThing as Pawn);
            if (member == null) { Messages.Message("Select one raid force member.", MessageTypeDefOf.RejectInput, false); return; }
            Log.Message(DescribeOrders(member.unit.force));
        }

        [DebugAction("Helodrace/Raid AI", "Log all raid forces", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void ListForces()
        {
            if (!Ready()) return;
            var forces = GameComponent_RaidForces.Instance.Forces;
            Log.Message(forces.Count == 0 ? "No raid forces." : string.Join("\n", forces.Select(Describe)));
        }
    }
}
