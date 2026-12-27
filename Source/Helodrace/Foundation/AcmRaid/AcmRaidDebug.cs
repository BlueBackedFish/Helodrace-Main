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

        /// <summary>
        /// Games started before the faction existed get it here. It is made hostile: for a faction at peace with the player
        /// the game would silently pick another one to raid.
        /// </summary>
        private static Faction Foundation()
        {
            FactionDef def = FactionDef.Named("HD_FoundationFaction");
            if (Find.FactionManager.FirstFactionOfDef(def) == null) FactionGenerator.CreateFactionAndAddToManager(def);
            Faction foundation = Find.FactionManager.FirstFactionOfDef(def);
            if (!foundation.HostileTo(Faction.OfPlayer)) foundation.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, false);
            return foundation;
        }

        [DebugAction("Helodrace/Foundation ACM", "ACM stage raid (test)", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void StageRaid()
        {
            Map map = Find.CurrentMap;
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            parms.points = Math.Max(parms.points, 1000f);
            parms.forced = true;
            parms.raidStrategy = DefDatabase<RaidStrategyDef>.GetNamed("HD_AcmStageTest");
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            parms.faction = Foundation();
            if (!IncidentDefOf.RaidEnemy.Worker.TryExecute(parms))
            {
                Messages.Message("HD_AcmRaid_DebugFailed".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }
    }
}
