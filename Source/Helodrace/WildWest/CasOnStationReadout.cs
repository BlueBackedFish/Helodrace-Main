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
    // left on station, with the aircraft's icon. Clicking a line opens the support window on its CAS tab
    // for a colonist with an SCR-300. The quick support buttons sit above it.
    [HarmonyPatch(typeof(GlobalControlsUtility), nameof(GlobalControlsUtility.DoDate))]
    public static class CasOnStationReadout
    {
        private const float RowHeight = 26f;
        private const float IconSize = 22f;

        private static readonly List<HelodCasPlaytimeState> flights = new List<HelodCasPlaytimeState>();

        [HarmonyPostfix]
        public static void Postfix(float leftX, float width, ref float curBaseY)
        {
            if (WorldRendererUtility.WorldSelected) return;
            Map map = Find.CurrentMap;
            if (map == null) return;
            MapComponent_HelodCasSupport support = map.GetComponent<MapComponent_HelodCasSupport>();
            if (support != null)
            {
                flights.Clear();
                flights.AddRange(support.ActivePlaytimes);
                int now = Find.TickManager.TicksGame;
                for (int i = flights.Count - 1; i >= 0; i--)
                {
                    curBaseY -= RowHeight;
                    DrawRow(new Rect(leftX - 20f, curBaseY, width + 20f, RowHeight), flights[i], map, now);
                }
                flights.Clear();
            }
            QuickSupportHud.Draw(leftX, width, ref curBaseY, map);
        }

        private static void DrawRow(Rect rect, HelodCasPlaytimeState flight, Map map, int now)
        {
            string aircraft = HelodCasSupportUtility.AircraftLabel(flight.AircraftKind);
            string time = flight.RemainingTicks(now).ToStringTicksToPeriod(true, true, false);
            string label = "HD_CasReadout_OnStation".Translate(aircraft, time);
            int relief = map.GetComponent<MapComponent_HelodCasSupport>()
                .ReliefTicksRemaining(flight.ForwardBase, flight.AircraftKind, now);
            if (relief >= 0)
                label += ", " + "HD_SupportRadio_CasRelief".Translate(relief.ToStringTicksToPeriod(true, true, false));
            Widgets.DrawHighlightIfMouseover(rect.ToGame());
            Rect icon = new Rect(rect.xMax - 15f - IconSize, rect.y + (rect.height - IconSize) / 2f, IconSize, IconSize);
            SupportIcons.Draw(icon, SupportIcons.Aircraft(flight.AircraftKind), true);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            Rect labelRect = new Rect(rect.x, rect.y, rect.width - 19f - IconSize, rect.height);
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
