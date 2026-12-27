using System;
using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace.Foundation
{
    internal static class AcmRaidDebug
    {
        [DebugAction("Helodrace/Foundation ACM", "Set up blackout emitter", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void SetUpJammer()
        {
            ThingDef jammer = ThingDef.Named("HD_ACM_BlackoutEmitter");
            if (CompAcmJammer.CanStandOn(jammer, UI.MouseCell(), Find.CurrentMap)) GenSpawn.Spawn(jammer, UI.MouseCell(), Find.CurrentMap);
        }

        [DebugAction("Helodrace/Foundation ACM", "ACM stage raid (test)", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void StageRaid()
        {
            Map map = Find.CurrentMap;
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            parms.points = Math.Max(parms.points, 500f);
            parms.forced = true;
            parms.raidStrategy = DefDatabase<RaidStrategyDef>.GetNamed("HD_AcmStageTest");
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            // The Foundation has no faction yet, so any hostile human faction that stages attacks stands in for it.
            if (!PawnGroupMakerUtility.TryGetRandomFactionForCombatPawnGroup(parms.points, out parms.faction,
                    faction => faction.def.canStageAttacks && !faction.deactivated && faction.HostileTo(Faction.OfPlayer), allowNonHumanlike: false)
                || !IncidentDefOf.RaidEnemy.Worker.TryExecute(parms))
            {
                Messages.Message("HD_AcmRaid_DebugFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }
    }
}
