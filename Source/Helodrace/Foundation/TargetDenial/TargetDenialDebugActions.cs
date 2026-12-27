using System.Linq;
using LudeonTK;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Foundation
{
    public static class TargetDenialDebugActions
    {
        private const string DeviceDefName = "HD_Apparel_ACM_TargetDenial";

        [DebugAction("Helodrace/Foundation", "Spawn enemy with target denial device",
            actionType = DebugActionType.ToolMap, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SpawnEnemy()
        {
            Map map = Find.CurrentMap;
            IntVec3 cell = UI.MouseCell();
            // The Foundation has no faction yet, so any hostile humanlike faction stands in for it.
            Faction faction = Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: false);
            PawnKindDef kind = faction?.def.pawnGroupMakers?
                .Where(maker => maker.kindDef == PawnGroupKindDefOf.Combat)
                .SelectMany(maker => maker.options).Select(option => option.kind)
                .Where(option => option.RaceProps.Humanlike).RandomElementWithFallback();
            if (kind == null || !cell.Standable(map))
            {
                Messages.Message("No hostile humanlike faction, or the cell is blocked.", MessageTypeDefOf.RejectInput, false);
                return;
            }
            Pawn pawn = PawnGenerator.GeneratePawn(kind, faction);
            GenSpawn.Spawn(pawn, cell, map);
            Wear(pawn);
            LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction), map, new[] { pawn });
        }

        [DebugAction("Helodrace/Foundation", "Give target denial device",
            actionType = DebugActionType.ToolMapForPawns, allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Wear(Pawn pawn)
        {
            if (pawn.apparel != null)
            {
                pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(ThingDef.Named(DeviceDefName)), dropReplacedApparel: false);
            }
        }
    }
}
