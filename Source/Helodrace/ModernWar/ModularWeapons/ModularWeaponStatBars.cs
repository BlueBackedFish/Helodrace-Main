using System;
using System.Collections.Generic;
using System.Globalization;
using RimWorld;
using UnityEngine;
using Rect = Waylith.Math.Rect;
using Color = Waylith.Math.Color;
using Verse;

namespace Helodrace.ModernWar
{
    /// <summary>One stat row of a modding window: label, value and a bar against <see cref="Maximum"/>.</summary>
    public sealed class ModularWeaponStatBar
    {
        public string Key, Label, Format, Explanation;
        public StatDef Stat;
        public float Value, Maximum;
        public bool LowerIsBetter;
        /// <summary>The value a hovered choice would give, drawn as a marker and beside the value; null for none.</summary>
        public float? Preview;

        public string FormatValue(double value) => Stat != null
            ? Stat.Worker.ValueToString((float)value, false, ToStringNumberSense.Absolute)
            : value.ToString(Format, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Draws stat rows whose values ease to a new value when the weapon changes, coloured by
    /// whether the change is better or worse. Shared by the tree and graph modding windows.
    /// </summary>
    internal static class ModularWeaponStatBarDrawer
    {
        public const float RowHeight = 43f;

        private static readonly Color Rest = new Color(0.35f, 0.72f, 0.8f);
        private static readonly Color Better = new Color(0.43f, 0.85f, 0.53f);
        private static readonly Color Worse = new Color(1f, 0.53f, 0.38f);
        private static readonly Color PreviewTint = new Color(1f, 0.85f, 0.45f);

        /// <summary>True when the hovered choice changes the row's value by a visible amount.</summary>
        public static bool PreviewChanges(ModularWeaponStatBar bar)
            => bar.Preview != null && Math.Abs(bar.Preview.Value - bar.Value) > Math.Max(0.00001f, Math.Abs(bar.Maximum) * 0.0005f);

        public static void Draw(float top, float width, List<ModularWeaponStatBar> bars,
            Dictionary<string, ModularWeaponStatMotion> motions, double now)
        {
            Text.Font = GameFont.Small;
            for (int i = 0; i < bars.Count; i++)
            {
                ModularWeaponStatBar bar = bars[i];
                if (!motions.TryGetValue(bar.Key, out ModularWeaponStatMotion motion))
                {
                    motion = new ModularWeaponStatMotion();
                    motions.Add(bar.Key, motion);
                }
                motion.Retarget(bar.Value, now);
                double current = Math.Max(0, motion.ValueAt(now));
                double delta = motion.Target - motion.PreviousTarget;
                bool changed = now - motion.ChangedAt < 1.8 && Math.Abs(delta) > 0.00001;
                bool improved = bar.LowerIsBetter ? delta < 0 : delta > 0;
                Color color = changed ? improved ? Better : Worse : Rest;
                bool preview = PreviewChanges(bar);
                float y = top + i * RowHeight;
                Widgets.Label(new Rect(0f, y, width * 0.6f, 24f).ToGame(),
                    bar.Label + (changed ? delta > 0 ? " ↑" : " ↓" : string.Empty));
                Text.Anchor = TextAnchor.UpperRight;
                if (preview)
                {
                    bool previewBetter = bar.LowerIsBetter ? bar.Preview.Value < bar.Value : bar.Preview.Value > bar.Value;
                    GUI.color = (previewBetter ? Better : Worse).ToGame();
                    Widgets.Label(new Rect(width * 0.4f, y, width * 0.6f, 24f).ToGame(),
                        bar.FormatValue(current) + " → " + bar.FormatValue(bar.Preview.Value));
                }
                else
                {
                    if (changed) GUI.color = color.ToGame();
                    Widgets.Label(new Rect(width * 0.58f, y, width * 0.42f, 24f).ToGame(), bar.FormatValue(current));
                }
                GUI.color = Color.white.ToGame();
                Text.Anchor = TextAnchor.UpperLeft;
                Rect track = new Rect(0f, y + 24f, width, 9f);
                Widgets.DrawBoxSolid(track.ToGame(), new Color(0.055f, 0.07f, 0.08f).ToGame());
                Widgets.DrawBoxSolid(new Rect(track.x, track.y,
                    track.width * Mathf.Clamp01((float)current / bar.Maximum), track.height).ToGame(), color.ToGame());
                float target = Mathf.Clamp01(bar.Value / bar.Maximum);
                Widgets.DrawBoxSolid(new Rect(Mathf.Clamp(track.x + track.width * target - 1f,
                    track.x, track.xMax - 2f), track.y - 2f, 2f, track.height + 4f).ToGame(), Color.white.ToGame());
                if (preview)
                {
                    float ghost = Mathf.Clamp01(bar.Preview.Value / bar.Maximum);
                    Widgets.DrawBoxSolid(new Rect(Mathf.Clamp(track.x + track.width * ghost - 1f,
                        track.x, track.xMax - 2f), track.y - 3f, 3f, track.height + 6f).ToGame(), PreviewTint.ToGame());
                }
                string tip = bar.Label + ": " + bar.FormatValue(bar.Value);
                if (!bar.Explanation.NullOrEmpty()) tip += "\n" + bar.Explanation;
                if (changed)
                    tip += "\n" + "HD_ModularWeapon_StatChange".Translate(
                        bar.FormatValue(motion.PreviousTarget), bar.FormatValue(bar.Value));
                TooltipHandler.TipRegion(new Rect(0f, y, width, RowHeight).ToGame(), tip);
            }
        }
    }
}
