using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Foundation.Letterbox
{
    /// <summary>Opens each scene with the colonists of the current map. The outcome goes to the log.</summary>
    public static class LetterboxDebugActions
    {
        private const string Category = "Helodrace scenes";

        [DebugAction(Category, "Letterbox: helicopter flight", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Helicopter()
            => LetterboxScenes.Open(Reporting(LetterboxSceneDefOf.HD_Letterbox_Helicopter).CastAnyone(Colonists()));

        [DebugAction(Category, "Letterbox: vehicles on the road", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Vehicle()
            => LetterboxScenes.Open(Reporting(LetterboxSceneDefOf.HD_Letterbox_Vehicle).CastAnyone(Colonists()));

        /// <summary>Also shows captions and choices handed over by code, with the game running on behind the scene.</summary>
        [DebugAction(Category, "Letterbox: barricade standoff with choices", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Standoff()
        {
            List<Pawn> opponents = Find.CurrentMap.mapPawns.AllPawnsSpawned
                .Where(pawn => pawn.RaceProps.Humanlike && !pawn.Downed && pawn.HostileTo(Faction.OfPlayer)).Take(3).ToList();
            Pawn standIn = opponents.Count == 0 ? PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate) : null;
            if (standIn != null) opponents.Add(standIn);

            LetterboxRequest request = Reporting(LetterboxSceneDefOf.HD_Letterbox_Standoff)
                .Cast("lead", Colonists().Take(1)).Cast("squad", Colonists().Skip(1)).Cast("subject", opponents)
                .Say("lead", "HD_Letterbox_Debug_Demand".Translate(),
                    new LetterboxChoice { id = "talk", label = "HD_Letterbox_Debug_Talk".Translate() },
                    new LetterboxChoice { id = "warn", label = "HD_Letterbox_Debug_Warn".Translate() },
                    new LetterboxChoice { id = "leave", label = "HD_Letterbox_Debug_Leave".Translate(), disabledReason = "HD_Letterbox_Debug_LeaveBlocked".Translate() })
                .Say("subject", "HD_Letterbox_Debug_Answer".Translate());
            request.PauseGame = false;
            if (standIn != null) request.OnFinished += _ => Find.WorldPawns.PassToWorld(standIn, PawnDiscardDecideMode.Discard);
            LetterboxScenes.Open(request);
        }

        private static List<Pawn> Colonists() => Find.CurrentMap.mapPawns.FreeColonistsSpawned.ToList();

        private static LetterboxRequest Reporting(LetterboxSceneDef scene) => new LetterboxRequest(scene)
        {
            OnFinished = result => Log.Message($"[Helodrace] {result.Scene.defName}: {result.End}, choices: {string.Join(", ", result.Choices)}"),
        };
    }
}
