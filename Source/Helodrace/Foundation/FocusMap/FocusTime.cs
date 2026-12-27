using System;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Rect = Waylith.Math.Rect;
using TextAnchor = UnityEngine.TextAnchor;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Time during an engagement: one second at normal speed is one second of the calendar, so there are no hours to
    /// speak of. Everything counted in ticks (shots, bleeding, gas, burns) keeps its pace; the calendar and the needs are
    /// slowed to match. Docs/FocusMap.md.
    /// </summary>
    public static class FocusTime
    {
        /// <summary>Ticks that pass while the calendar moves by one: an hour is 3,600 seconds here instead of 2,500 ticks.</summary>
        public const float TicksPerCalendarTick = 3600f * GenTicks.TicksPerRealSecond / GenDate.TicksPerHour;

        private const int LongestShownTicks = GenDate.TicksPerYear;

        /// <summary>Ticks as minutes and seconds at normal speed.</summary>
        public static string ToText(int ticks)
        {
            int seconds = (int)MathF.Round(Math.Max(0, ticks) / (float)GenTicks.TicksPerRealSecond);
            return seconds < 60 ? "HD_FocusMap_Seconds".Translate(seconds)
                : seconds % 60 == 0 ? "HD_FocusMap_Minutes".Translate(seconds / 60)
                : "HD_FocusMap_MinutesSeconds".Translate(seconds / 60, seconds % 60);
        }

        /// <summary>Ticks as a clock: 3:07.</summary>
        public static string ToClock(int ticks)
        {
            int seconds = Math.Max(0, ticks) / GenTicks.TicksPerRealSecond;
            return seconds / 60 + ":" + (seconds % 60).ToString("00");
        }

        internal static bool Shows(int ticks) => GameComponent_FocusMap.ActiveMap != null && ticks is >= 0 and < LongestShownTicks;

        // The date is the game clock plus an offset. The offset takes back what the clock gains over the calendar, so the
        // clock itself, which every cooldown and job counts on, never changes pace.
        [HarmonyPatch(typeof(TickManager), nameof(TickManager.DoSingleTick))]
        private static class Patch_Calendar
        {
            private static void Prefix(TickManager __instance)
            {
                if (GameComponent_FocusMap.ActiveMap == null)
                {
                    return;
                }

                int now = __instance.TicksGame + 1;
                int offset = GameComponent_FocusMap.CalendarStart + (int)((now - GameComponent_FocusMap.StoodSince) / TicksPerCalendarTick) - now;
                // The engine takes zero for "not set yet".
                __instance.gameStartAbsTick = offset == 0 ? -1 : offset;
            }
        }

        // Only pawns of the engagement tick at all. Mood keeps its pace: what happens in the fight should be felt in it.
        [HarmonyPatch(typeof(Pawn_NeedsTracker), nameof(Pawn_NeedsTracker.NeedsTrackerTickInterval))]
        private static class Patch_Needs
        {
            private const int NeedInterval = 150;

            private static bool Prefix(Pawn_NeedsTracker __instance, Pawn ___pawn, int delta)
            {
                if (GameComponent_FocusMap.ActiveMap == null || !___pawn.IsHashIntervalTick(NeedInterval, delta)
                    || ___pawn.HashOffsetTicks() / NeedInterval % GameComponent_FocusMap.NeedsSlowdown == 0)
                {
                    return true;
                }

                __instance.mood?.NeedInterval();
                return false;
            }
        }

        [HarmonyPatch(typeof(GenDate), nameof(GenDate.ToStringTicksToPeriod))]
        private static class Patch_Period
        {
            private static bool Prefix(int numTicks, bool shortForm, ref string __result)
            {
                if (!Shows(numTicks))
                {
                    return true;
                }

                __result = shortForm ? ToClock(numTicks) : ToText(numTicks);
                return false;
            }
        }

        [HarmonyPatch(typeof(HediffComp_SeverityPerDay), nameof(HediffComp_SeverityPerDay.CompLabelInBracketsExtra), MethodType.Getter)]
        private static class Patch_HoursToRecover
        {
            private static void Postfix(HediffComp_SeverityPerDay __instance, ref string __result)
            {
                if (__result != null && GameComponent_FocusMap.ActiveMap != null)
                {
                    __result = ToClock((int)(__instance.parent.Severity / -__instance.SeverityChangePerDay() * GenDate.TicksPerDay));
                }
            }
        }

        [HarmonyPatch(typeof(DateReadout), nameof(DateReadout.Height), MethodType.Getter)]
        private static class Patch_DateHeight
        {
            private static void Postfix(ref float __result)
            {
                if (GameComponent_FocusMap.ActiveMap != null)
                {
                    __result = 26f;
                }
            }
        }

        [HarmonyPatch(typeof(DateReadout), nameof(DateReadout.DateOnGUI))]
        private static class Patch_Date
        {
            private static bool Prefix(UnityEngine.Rect dateRect)
            {
                if (GameComponent_FocusMap.ActiveMap == null || WorldRendererUtility.WorldSelected)
                {
                    return true;
                }

                Rect rect = dateRect.ToNative();
                string text = "HD_FocusMap_Clock".Translate(ToClock(Find.TickManager.TicksGame - GameComponent_FocusMap.StoodSince));
                Text.Font = GameFont.Small;
                float width = Text.CalcSize(text).x + 7f;
                rect = new Rect(rect.xMax - width, rect.y, width, 26f);
                Text.Anchor = TextAnchor.UpperRight;
                Widgets.Label(new Rect(rect.x, rect.y, width - 7f, rect.height).ToGame(), text);
                Text.Anchor = TextAnchor.UpperLeft;
                TooltipHandler.TipRegion(rect.ToGame(), "HD_FocusMap_ClockTip".Translate());
                return false;
            }
        }
    }
}
