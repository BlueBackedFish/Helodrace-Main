using UnityEngine;
using Verse;
using Waylith.Math;
using Rect = Waylith.Math.Rect;
using Color = Waylith.Math.Color;

namespace Helodrace
{
    // Shared drawing for windows that are themselves a printed company form:
    // cream sheet, double ruled border, ink colours, stamps and seals.
    internal static class ContractPaper
    {
        internal static readonly Color Paper = new Color(0.955f, 0.937f, 0.882f);
        internal static readonly Color Shade = new Color(0.895f, 0.866f, 0.792f);
        internal static readonly Color Ink = new Color(0.13f, 0.12f, 0.11f);
        internal static readonly Color Faded = new Color(0.42f, 0.39f, 0.34f);
        internal static readonly Color Rule = new Color(0.30f, 0.27f, 0.23f);
        internal static readonly Color SealRed = new Color(0.72f, 0.13f, 0.10f);
        internal static readonly Color StampBlue = new Color(0.16f, 0.27f, 0.55f);
        private static readonly Color Edge = new Color(0.62f, 0.58f, 0.50f);

        // Sheet with a thin paper edge and the printed double rule inside it.
        internal static void Sheet(Rect rect)
        {
            Widgets.DrawBoxSolid(rect.ToGame(), Paper.ToGame());
            Outline(rect, 1f, Edge);
            Outline(UiMath.Inset(rect, 12f), 2f, Rule);
            Outline(UiMath.Inset(rect, 17f), 1f, Rule);
        }

        // Small ink cross in the sheet's top-right margin; returns true when clicked.
        internal static bool CloseMark(Rect sheet)
        {
            Rect mark = new Rect(sheet.xMax - 45f, sheet.y + 19f, 24f, 24f);
            Widgets.DrawHighlightIfMouseover(mark.ToGame());
            Text.Font = GameFont.Medium;
            Label(mark, "×", Ink, TextAnchor.MiddleCenter);
            Text.Font = GameFont.Small;
            return Widgets.ButtonInvisible(mark.ToGame());
        }

        internal static void Stamp(Rect rect, string text, Color color)
        {
            Outline(rect, 2f, color);
            Outline(UiMath.Inset(rect, 4f), 1f, color);
            Text.Font = GameFont.Small;
            Label(rect, text, color, TextAnchor.MiddleCenter);
        }

        // Signed seal, or the faded empty box a seal goes into when text is null.
        internal static void Seal(Rect rect, string text, string blank = null)
        {
            Text.Font = GameFont.Tiny;
            if (text == null)
            {
                Outline(rect, 1f, Faded);
                if (blank != null) Label(rect, blank, Faded, TextAnchor.MiddleCenter);
            }
            else
            {
                Outline(rect, 2f, SealRed);
                Outline(UiMath.Inset(rect, 4f), 1f, SealRed);
                Label(UiMath.Inset(rect, 5f), text, SealRed, TextAnchor.MiddleCenter);
            }
            Text.Font = GameFont.Small;
        }

        internal static void Label(Rect rect, string text, Color color, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            GUI.color = color.ToGame();
            Text.Anchor = anchor;
            Widgets.Label(rect.ToGame(), text);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
        }

        internal static void Solid(float x, float y, float width, float height, Color color)
            => Widgets.DrawBoxSolid((new Rect(x, y, width, height)).ToGame(), color.ToGame());

        internal static void Dashed(float x, float y, float width, Color color)
        {
            for (float dash = x; dash < x + width; dash += 12f) Solid(dash, y, Mathf.Min(6f, x + width - dash), 1f, color);
        }

        internal static void Outline(Rect rect, float thickness, Color color)
        {
            Solid(rect.x, rect.y, rect.width, thickness, color);
            Solid(rect.x, rect.yMax - thickness, rect.width, thickness, color);
            Solid(rect.x, rect.y, thickness, rect.height, color);
            Solid(rect.xMax - thickness, rect.y, thickness, rect.height, color);
        }
    }
}
