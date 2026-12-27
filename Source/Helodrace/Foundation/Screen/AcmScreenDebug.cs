using System.Collections.Generic;
using LudeonTK;
using RimWorld;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation
{
    internal static class AcmScreenDebug
    {
        private const string Category = "Helodrace/Foundation ACM";
        private static float strength = 0.25f;
        private static int screenJam, blockingJam, inspectJam;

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
            AcmScreen.SetJamStrength(screenJam, strength);
            AcmScreen.SetJamStrength(blockingJam, strength);
            AcmScreen.SetJamStrength(inspectJam, strength);
            Messages.Message("HD_AcmScreen_DebugStrength".Translate(strength.ToStringPercent()), MessageTypeDefOf.SilentInput, false);
        }

        [DebugAction(Category, "Jam map circle (radius 8, 20 s)", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void JamMapCircle() => AcmScreen.JamMapCircle(Find.CurrentMap, UI.MouseCell(), 8f, durationTicks: 20 * GenTicks.TicksPerRealSecond);

        [DebugAction(Category, "Toggle screen circle jam", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ToggleScreenCircle() => Toggle(ref screenJam,
            () => AcmScreen.JamScreenCircle(Find.CurrentMap, new Vector2(0.68f, 0.45f), 0.22f));

        [DebugAction(Category, "Toggle screen circle jam (blocks clicks)", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void ToggleBlockingCircle() => Toggle(ref blockingJam,
            () => AcmScreen.JamScreenCircle(Find.CurrentMap, new Vector2(0.32f, 0.45f), 0.22f, blockInput: true));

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
