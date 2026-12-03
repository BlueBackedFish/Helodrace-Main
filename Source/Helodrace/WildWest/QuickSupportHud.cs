using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Verse;

namespace Helodrace
{
    // Quick support presets as icon buttons in the bottom-right controls of
    // the map screen. They call through a colonist with an SCR-300 on the
    // current map (a selected one first), or else a working radio station on
    // it, and run the request at once as the window's quick support panel does.
    // The last button opens the full support window on the same radio.
    public static class QuickSupportHud
    {
        private const float ButtonSize = 40f;
        private const float Gap = 4f;
        private const float LabelHeight = 20f;
        private const int RebuildFrames = 30;

        private sealed class Entry
        {
            public SupportRequest Preset;
            public SupportOption Option;
        }

        private static readonly List<Entry> entries = new List<Entry>();
        private static int builtFrame = -1000;
        private static Map builtMap;
        private static SupportRadioSource source;
        private static System.Action<SupportRequest> remember;
        private static Texture2D radioIcon;

        public static void Invalidate() => builtFrame = -1000;

        public static void Draw(float leftX, float width, ref float curBaseY, Map map)
        {
            GameComponent_SupportPresets presets = GameComponent_SupportPresets.Current;
            if (presets == null || !presets.ShowOnMap || presets.Presets.Count == 0)
            {
                source = null;
                return;
            }
            if (RealTime.frameCount - builtFrame > RebuildFrames || builtMap != map
                || entries.Count != presets.Presets.Count) Rebuild(map, presets);
            if (source == null) return;

            int count = entries.Count + 1;
            int perRow = System.Math.Max(1, (int)((width + Gap) / (ButtonSize + Gap)));
            int rows = (count + perRow - 1) / perRow;
            float height = LabelHeight + rows * (ButtonSize + Gap);
            curBaseY -= height;
            float top = curBaseY;

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.LowerRight;
            GUI.color = new Color(1f, 1f, 1f, 0.8f).ToGame();
            Widgets.Label(new Rect(leftX, top, width - 4f, LabelHeight).ToGame(), "HD_SupportWindow_Presets".Translate());
            GUI.color = Color.white.ToGame();
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            Entry run = null;
            bool openWindow = false;
            for (int i = 0; i < count; i++)
            {
                int row = i / perRow;
                int column = i % perRow;
                int inRow = System.Math.Min(perRow, count - row * perRow);
                float x = leftX + width - (inRow - column) * (ButtonSize + Gap);
                float y = top + LabelHeight + Gap / 2f + row * (ButtonSize + Gap);
                Rect button = new Rect(x, y, ButtonSize, ButtonSize);
                if (i == entries.Count)
                {
                    if (DrawOpenWindowButton(button)) openWindow = true;
                }
                else if (DrawPresetButton(button, entries[i]))
                {
                    run = entries[i];
                }
            }

            if (openWindow)
            {
                SupportRadioMenu.OpenWindow(source, remember);
            }
            else if (run != null)
            {
                SupportOption option = run.Option;
                if (option == null || option.Disabled != null || option.Execute == null)
                {
                    Messages.Message(option?.Disabled ?? "HD_SupportWindow_PresetUnavailable".Translate().ToString(),
                        MessageTypeDefOf.RejectInput, false);
                }
                else
                {
                    Find.WindowStack.TryRemove(typeof(Dialog_SupportRequest));
                    SupportRadioMenu.Run(option, remember);
                }
                Invalidate();
            }
        }

        private static bool DrawPresetButton(Rect rect, Entry entry)
        {
            SupportOption option = entry.Option;
            bool enabled = option != null && option.Disabled == null && option.Execute != null;
            Widgets.DrawWindowBackground(rect.ToGame());
            Widgets.DrawHighlightIfMouseover(rect.ToGame());
            Rect icon = UiMath.Inset(rect, 3f);
            if (option != null) Dialog_SupportRequest.DrawOptionIcon(icon, option, enabled);
            else SupportIcons.Draw(icon, SupportIcons.Service(entry.Preset.service), false);

            string label = option?.FullLabel(false, false, false, true) ?? entry.Preset.label;
            string tip = label;
            if (option != null)
            {
                if (!option.Status.NullOrEmpty()) tip += "\n" + option.Status;
                if (option.Disabled != null) tip += "\n\n" + option.Disabled;
            }
            else
            {
                tip += "\n\n" + "HD_SupportWindow_PresetUnavailable".Translate();
            }
            TooltipHandler.TipRegion(rect.ToGame(), tip);
            return Widgets.ButtonInvisible(rect.ToGame());
        }

        private static bool DrawOpenWindowButton(Rect rect)
        {
            Widgets.DrawWindowBackground(rect.ToGame());
            Widgets.DrawHighlightIfMouseover(rect.ToGame());
            radioIcon ??= SupportIcons.Radio;
            SupportIcons.Draw(UiMath.Inset(rect, 3f), radioIcon, true);
            TooltipHandler.TipRegion(rect.ToGame(), "HD_SupportRadio_Call_Label".Translate() + "\n\n"
                + "HD_QuickSupportHud_OpenTip".Translate());
            return Widgets.ButtonInvisible(rect.ToGame());
        }

        private static void Rebuild(Map map, GameComponent_SupportPresets presets)
        {
            builtFrame = RealTime.frameCount;
            builtMap = map;
            entries.Clear();
            source = FindSource(map, out remember);
            if (source == null) return;
            // A radio off the air still builds the entries so each button shows why it cannot send.
            foreach (SupportRequest preset in presets.Presets)
            {
                entries.Add(new Entry
                {
                    Preset = preset,
                    Option = SupportRadioMenu.FindPresetOption(source, preset)
                });
            }
        }

        // A worn SCR-300 first (it can call CAS), then a fixed radio station that is on the air.
        private static SupportRadioSource FindSource(Map map, out System.Action<SupportRequest> rememberRequest)
        {
            rememberRequest = null;
            if (map == null) return null;
            if (SCR300RadioUtility.TryFindOperator(map, out Pawn radioOperator, out CompSCR300 radio))
            {
                rememberRequest = radio.Remember;
                return new SupportRadioSource(radioOperator);
            }
            CompTelegraphTable fallback = null;
            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                CompTelegraphTable station = building.TryGetComp<CompTelegraphTable>();
                if (station == null) continue;
                if (station.ConnectionFailure == null)
                {
                    fallback = station;
                    break;
                }
                fallback ??= station;
            }
            if (fallback == null) return null;
            rememberRequest = fallback.RememberSupportRequest;
            return new SupportRadioSource(fallback);
        }
    }
}
