using System.Text;
using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Rect = Waylith.Math.Rect;
using Color = Waylith.Math.Color;
using Verse;

namespace Helodrace
{
    public class MapComponent_GasDensityMouseover : MapComponent
    {
        private const float MinShownDensity = 0.02f;
        private const float LabelPadding = 6f;
        private const float CornerMargin = 12f;
        private const float BottomOffset = 150f;

        private static readonly Color BackgroundColor = new Color(0.05f, 0.05f, 0.05f, 0.78f);
        private static readonly Color OutlineColor = new Color(0.68f, 0.72f, 0.62f, 0.9f);

        private readonly StringBuilder labelBuilder = new StringBuilder(96);
        private IntVec3 cachedCell = IntVec3.Invalid;
        private int cachedPhotoPercent = -1;
        private int cachedSweetPercent = -1;
        private int cachedCSPercent = -1;
        private int cachedCNPercent = -1;
        private int cachedHCPercent = -1;
        private int cachedWhitePhosphorusPercent = -1;
        private int cachedAmberPercent = -1;
        private string cachedLabel;

        public MapComponent_GasDensityMouseover(Map map) : base(map)
        {
        }

        public override void MapComponentOnGUI()
        {
            base.MapComponentOnGUI();

            if (Find.CurrentMap != map || Mouse.IsInputBlockedNow)
            {
                return;
            }

            IntVec3 cell = UI.MouseCell();
            if (!cell.InBounds(map))
            {
                return;
            }

            int photoPercent = DensityPercent(
                HelodGasStore.DensityPercentAt(cell, map, HelodGasDefOf.HD_PhotochlorogenGasGrid));
            int sweetPercent = DensityPercent(
                HelodGasStore.DensityPercentAt(cell, map, HelodGasDefOf.HD_SweetGasGrid));
            int csPercent = DensityPercent(
                HelodGasStore.DensityPercentAt(cell, map, HelodGasDefOf.HD_CSGasGrid));
            int cnPercent = DensityPercent(
                HelodGasStore.DensityPercentAt(cell, map, HelodGasDefOf.HD_CNGasGrid));
            int whitePhosphorusPercent = DensityPercent(
                HelodGasStore.DensityPercentAt(cell, map, HelodGasDefOf.HD_WhitePhosphorusSmokeGrid));
            int hcPercent = DensityPercent(
                HelodGasStore.DensityPercentAt(cell, map, HelodGasDefOf.HD_HCSmokeGrid));
            int amberPercent = DensityPercent(
                HelodGasStore.DensityPercentAt(cell, map, HelodAmberOilDefOf.HD_AmberOilGrid));
            if (photoPercent <= 0 && sweetPercent <= 0 && csPercent <= 0 && cnPercent <= 0 && hcPercent <= 0 && whitePhosphorusPercent <= 0
                && amberPercent <= 0)
            {
                return;
            }

            string label = GetCachedLabel(cell, photoPercent, sweetPercent, csPercent, cnPercent, hcPercent, whitePhosphorusPercent,
                amberPercent);
            DrawCornerLabel(label);
        }

        private static int DensityPercent(float density)
        {
            if (density <= MinShownDensity)
            {
                return 0;
            }

            return Mathf.Clamp(Mathf.RoundToInt(density * 100f), 1, 100);
        }

        private string GetCachedLabel(
            IntVec3 cell,
            int photoPercent,
            int sweetPercent,
            int csPercent,
            int cnPercent,
            int hcPercent,
            int whitePhosphorusPercent,
            int amberPercent)
        {
            if (cell == cachedCell && photoPercent == cachedPhotoPercent && sweetPercent == cachedSweetPercent &&
                csPercent == cachedCSPercent && cnPercent == cachedCNPercent && hcPercent == cachedHCPercent &&
                whitePhosphorusPercent == cachedWhitePhosphorusPercent && amberPercent == cachedAmberPercent &&
                cachedLabel != null)
            {
                return cachedLabel;
            }

            cachedCell = cell;
            cachedPhotoPercent = photoPercent;
            cachedSweetPercent = sweetPercent;
            cachedCSPercent = csPercent;
            cachedCNPercent = cnPercent;
            cachedHCPercent = hcPercent;
            cachedWhitePhosphorusPercent = whitePhosphorusPercent;
            cachedAmberPercent = amberPercent;
            labelBuilder.Length = 0;
            labelBuilder.Append("Gas density");
            AppendGasLine(HelodGasDefOf.HD_PhotochlorogenGasGrid, photoPercent);
            AppendGasLine(HelodGasDefOf.HD_SweetGasGrid, sweetPercent);
            AppendGasLine(HelodGasDefOf.HD_CSGasGrid, csPercent);
            AppendGasLine(HelodGasDefOf.HD_CNGasGrid, cnPercent);
            AppendGasLine(HelodGasDefOf.HD_HCSmokeGrid, hcPercent);
            AppendGasLine(HelodGasDefOf.HD_WhitePhosphorusSmokeGrid, whitePhosphorusPercent);
            AppendGasLine(HelodAmberOilDefOf.HD_AmberOilGrid, amberPercent);
            cachedLabel = labelBuilder.ToString();
            return cachedLabel;
        }

        private void AppendGasLine(HelodGasDef gasDef, int percent)
        {
            AppendGasLine(gasDef?.LabelCap ?? "Gas", percent);
        }

        private void AppendGasLine(string label, int percent)
        {
            if (percent <= 0)
            {
                return;
            }

            labelBuilder.AppendLine();
            labelBuilder.Append(label);
            labelBuilder.Append(": ");
            labelBuilder.Append(percent);
            labelBuilder.Append('%');
        }

        private static void DrawCornerLabel(string label)
        {
            GameFont oldFont = Text.Font;
            TextAnchor oldAnchor = Text.Anchor;
            Color oldColor = GUI.color.ToNative();
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();

            Vector2 size = Text.CalcSize(label).ToNative();
            Rect rect = new Rect(CornerMargin, UI.screenHeight - BottomOffset - size.Y - LabelPadding * 2f, size.X + LabelPadding * 2f, size.Y + LabelPadding * 2f);
            rect.y = Mathf.Max(CornerMargin, rect.y);

            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), BackgroundColor.ToGame(), OutlineColor.ToGame(), 1);
            Widgets.Label((UiMath.Inset(rect, LabelPadding)).ToGame(), label);

            GUI.color = oldColor.ToGame();
            Text.Anchor = oldAnchor;
            Text.Font = oldFont;
        }

    }
}
