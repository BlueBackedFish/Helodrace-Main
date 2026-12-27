using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace.Foundation
{
    public static class FocusMapDebug
    {
        [DebugAction("Helodrace/Focus map", "Focus current map", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void Start() => Begin(true);

        [DebugAction("Helodrace/Focus map", "Focus current map (no pause)", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void StartNoPause() => Begin(false);

        [DebugAction("Helodrace/Focus map", "Emergency release", allowedGameStates = AllowedGameStates.Playing)]
        private static void Release()
        {
            if (!FocusMap.End(FocusMapEndReason.Emergency))
            {
                Log.Message("[Helodrace] No focus map is active.");
            }
        }

        private static void Begin(bool allowPause)
        {
            if (!FocusMap.TryBegin(Find.CurrentMap, new FocusMapOptions { allowPause = allowPause }))
            {
                Log.Warning("[Helodrace] Focus map not started.");
            }
        }
    }
}
