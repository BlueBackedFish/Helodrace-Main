using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Waylith.Math;
using Rect = Waylith.Math.Rect;
using Verse;

namespace Helodrace
{
    // Lists close air support flights on station over the current map in the
    // bottom-right readout, in the weather line's style: aircraft and the time
    // left on station. Clicking a line opens the support window on its CAS tab
    // for a colonist with an SCR-300.
    [HarmonyPatch(typeof(GlobalControlsUtility), nameof(GlobalControlsUtility.DoDate))]
    public static class CasOnStationReadout
    {
        private const float RowHeight = 26f;

        private static readonly List<HelodCasPlaytimeState> flights = new List<HelodCasPlaytimeState>();

        [HarmonyPostfix]
        public static void Postfix(float leftX, float width, ref float curBaseY)
        {
            if (WorldRendererUtility.WorldSelected) return;
            Map map = Find.CurrentMap;
            MapComponent_HelodCasSupport support = map?.GetComponent<MapComponent_HelodCasSupport>();
            if (support == null) return;
            flights.Clear();
            flights.AddRange(support.ActivePlaytimes);
            if (flights.Count == 0) return;
            int now = Find.TickManager.TicksGame;
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                curBaseY -= RowHeight;
                DrawRow(new Rect(leftX - 20f, curBaseY, width + 20f, RowHeight), flights[i], map, now);
            }
            flights.Clear();
        }

        private static void DrawRow(Rect rect, HelodCasPlaytimeState flight, Map map, int now)
        {
            string aircraft = HelodCasSupportUtility.AircraftLabel(flight.AircraftKind);
            string time = flight.RemainingTicks(now).ToStringTicksToPeriod(true, true, false);
            string label = "HD_CasReadout_OnStation".Translate(aircraft, time);
            Widgets.DrawHighlightIfMouseover(rect.ToGame());
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            Rect labelRect = new Rect(rect.x, rect.y, rect.width - 15f, rect.height);
            Widgets.Label(labelRect.ToGame(), label);
            Text.Anchor = TextAnchor.UpperLeft;
            TooltipHandler.TipRegion(rect.ToGame(), "HD_CasReadout_Tip".Translate(aircraft,
                flight.ForwardBase.LabelCap, flight.RemainingPlaytime,
                HelodCasSupportUtility.Playtime(flight.AircraftKind), time));
            if (!Widgets.ButtonInvisible(rect.ToGame())) return;
            if (!SCR300RadioUtility.TryFindOperator(map, out Pawn radioOperator, out CompSCR300 radio))
            {
                Messages.Message("HD_CasReadout_NoOperator".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            SupportRadioMenu.OpenWindow(new SupportRadioSource(radioOperator), radio.Remember, SupportCategory.CloseAir);
        }
    }
}
