using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using Verse;
using Waylith.Math;

namespace Helodrace.Foundation
{
    internal static class AcmScreenDebug
    {
        private const string Category = "Helodrace/Foundation ACM";
        private static float strength = 0.25f;
        private static int regionJam, blockingJam, inspectJam;

        [DebugAction(Category, "Toggle ACM feed", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ToggleFeed()
        {
            if (AcmScreen.FeedActive) AcmScreen.StopFeed();
            else AcmScreen.StartFeed(Find.CurrentMap, strength);
        }

        [DebugAction(Category, "Next jamming strength", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void NextStrength()
        {
            strength = strength >= 1f ? 0f : strength + 0.25f;
            AcmScreen.SetFeedStrength(strength);
            AcmScreen.SetJamStrength(regionJam, strength);
            AcmScreen.SetJamStrength(blockingJam, strength);
            AcmScreen.SetJamStrength(inspectJam, strength);
            Messages.Message("HD_AcmScreen_DebugStrength".Translate(strength.ToStringPercent()), MessageTypeDefOf.SilentInput, false);
        }

        [DebugAction(Category, "Toggle screen jam", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ToggleRegion() => Toggle(ref regionJam,
            () => AcmScreen.JamScreenPart(Find.CurrentMap, new Rect(0.55f, 0.2f, 0.3f, 0.4f)));

        [DebugAction(Category, "Toggle screen jam (blocks clicks)", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ToggleBlockingRegion() => Toggle(ref blockingJam,
            () => AcmScreen.JamScreenPart(Find.CurrentMap, new Rect(0.15f, 0.2f, 0.3f, 0.4f), blockInput: true));

        [DebugAction(Category, "Toggle inspect pane jam", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ToggleInspectPane() => Toggle(ref inspectJam,
            () => AcmScreen.JamWindows(Find.CurrentMap, typeof(MainTabWindow_Inspect)));

        [DebugAction(Category, "Jam open window for 10 s...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void JamOpenWindow()
        {
            var options = new List<DebugMenuOption>();
            foreach (Window window in Find.WindowStack.Windows)
            {
                if (window is ImmediateWindow) continue;
                options.Add(new DebugMenuOption(window.GetType().Name, DebugMenuOptionMode.Action,
                    () => AcmScreen.JamWindow(Find.CurrentMap, window, durationTicks: 10 * GenTicks.TicksPerRealSecond)));
            }
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options, "HD_AcmScreen_DebugPickWindow".Translate()));
        }

        [DebugAction(Category, "Stop all ACM screen effects", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void StopAll() => AcmScreen.StopAll();

        private static void Toggle(ref int handle, System.Func<int> start)
        {
            if (AcmScreen.JamActive(handle))
            {
                AcmScreen.StopJam(handle);
                handle = 0;
            }
            else handle = start();
        }
    }
}
