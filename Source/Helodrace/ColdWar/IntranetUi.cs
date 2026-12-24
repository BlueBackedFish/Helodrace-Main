using System;
using UnityEngine;
using Verse;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace
{
    /// <summary>
    /// Web-page drawing kit of the Vesenica intranet: rounded surfaces, icons, pictures and flat buttons.
    /// Textures come from <c>ArtSource/IntranetUI/make_intranet_art.py</c>. The engine ignores the border radius of
    /// <c>GUI.DrawTexture</c>, so rounded corners are white nine-slice textures tinted by colour.
    /// </summary>
    [StaticConstructorOnStartup]
    internal static class IntranetUi
    {
        private static readonly Texture2D[] RoundTex = { Load("Shapes/HD_Round4"), Load("Shapes/HD_Round8"), Load("Shapes/HD_Round12"), Load("Shapes/HD_Round16") };
        private static readonly Texture2D[] RoundTopTex = { Load("Shapes/HD_RoundTop4"), Load("Shapes/HD_RoundTop8"), Load("Shapes/HD_RoundTop12"), Load("Shapes/HD_RoundTop16") };
        internal static readonly Texture2D CircleTex = Load("Shapes/HD_Circle");
        internal static readonly Texture2D VanguardLight = Load("Logos/HD_Logo_VanguardLight");
        internal static readonly Texture2D FlareLeft = Load("Shapes/HD_FlareLeft");
        internal static readonly Texture2D FlareRight = Load("Shapes/HD_FlareRight");
        private static readonly Texture2D ShadowTex = Load("Shapes/HD_Shadow");

        internal static readonly Texture2D Back = Icon("Back");
        internal static readonly Texture2D Forward = Icon("Forward");
        internal static readonly Texture2D Reload = Icon("Reload");
        internal static readonly Texture2D Home = Icon("Home");
        internal static readonly Texture2D Close = Icon("Close");
        internal static readonly Texture2D Plus = Icon("Plus");
        internal static readonly Texture2D Minus = Icon("Minus");
        internal static readonly Texture2D Lock = Icon("Lock");
        internal static readonly Texture2D Search = Icon("Search");
        internal static readonly Texture2D Star = Icon("Star");
        internal static readonly Texture2D Cart = Icon("Cart");
        internal static readonly Texture2D Trash = Icon("Trash");
        internal static readonly Texture2D Inbox = Icon("Inbox");
        internal static readonly Texture2D Unread = Icon("Unread");
        internal static readonly Texture2D Quest = Icon("Quest");
        internal static readonly Texture2D Check = Icon("Check");
        internal static readonly Texture2D Person = Icon("Person");
        internal static readonly Texture2D Pin = Icon("Pin");
        internal static readonly Texture2D Truck = Icon("Truck");
        internal static readonly Texture2D Chevron = Icon("Chevron");
        internal static readonly Texture2D Bolt = Icon("Bolt");
        internal static readonly Texture2D Offline = Icon("Offline");

        private static GUIStyle textFieldStyle;

        private static Texture2D Icon(string name) => Load("Icons/HD_Icon_" + name);

        internal static Texture2D Load(string path) => ContentFinder<Texture2D>.Get("UI/Intranet/" + path);

        internal static Color Rgb(int hex, float alpha = 1f)
            => new Color((hex >> 16 & 255) / 255f, (hex >> 8 & 255) / 255f, (hex & 255) / 255f, alpha);

        internal static bool Over(Rect rect) => Mouse.IsOver(rect.ToGame());

        // ---- Surfaces -------------------------------------------------------------------------------------------

        internal static void Fill(Rect rect, Color color) => Widgets.DrawBoxSolid(rect.ToGame(), color.ToGame());

        /// <summary>Radius is 4, 8, 12 or 16; shorter sides clamp it, so 16 draws a pill up to 32 high.</summary>
        internal static void Round(Rect rect, Color color, int radius = 8) => Atlas(rect, RoundTex[radius / 4 - 1], color);

        internal static void RoundTop(Rect rect, Color color, int radius = 8) => Atlas(rect, RoundTopTex[radius / 4 - 1], color);

        internal static void Card(Rect rect, Color fill, Color border, int radius = 8)
        {
            Round(rect, border, radius);
            Round(UiMath.Inset(rect, 1f), fill, radius);
        }

        internal static void Shadow(Rect rect, float alpha = 0.22f)
            => Atlas(new Rect(rect.x - 10f, rect.y - 8f, rect.width + 20f, rect.height + 20f), ShadowTex, new Color(0f, 0f, 0f, alpha));

        internal static void Circle(Rect rect, Color color) => Image(rect, CircleTex, color);

        private static void Atlas(Rect rect, Texture2D texture, Color color)
        {
            GUI.color = color.ToGame();
            Widgets.DrawAtlas(rect.ToGame(), texture);
            GUI.color = Color.white.ToGame();
        }

        // ---- Pictures -------------------------------------------------------------------------------------------

        internal static void Image(Rect rect, Texture2D texture) => Image(rect, texture, Color.white);

        internal static void Image(Rect rect, Texture2D texture, Color color)
        {
            GUI.color = color.ToGame();
            GUI.DrawTexture(rect.ToGame(), texture);
            GUI.color = Color.white.ToGame();
        }

        /// <summary>Fills the rect and crops what overflows, keeping the right edge where the banners have their subject.</summary>
        internal static void Banner(Rect rect, Texture2D texture)
        {
            float pictureAspect = texture.width / (float)texture.height;
            float rectAspect = rect.width / rect.height;
            Rect uv = rectAspect >= pictureAspect
                ? new Rect(0f, (1f - pictureAspect / rectAspect) * 0.5f, 1f, pictureAspect / rectAspect)
                : new Rect(1f - rectAspect / pictureAspect, 0f, rectAspect / pictureAspect, 1f);
            GUI.DrawTextureWithTexCoords(rect.ToGame(), texture, uv.ToGame());
        }

        /// <summary>Draws a wordmark at the given height and returns its width.</summary>
        internal static float Wordmark(float x, float y, float height, Texture2D texture)
        {
            float width = height * texture.width / texture.height;
            Image(new Rect(x, y, width, height), texture);
            return width;
        }

        // ---- Text -----------------------------------------------------------------------------------------------

        internal static void Label(Rect rect, string text, Color color, GameFont font = GameFont.Small,
            TextAnchor anchor = TextAnchor.UpperLeft, bool wrap = true)
        {
            Text.Font = font;
            Text.Anchor = anchor;
            Text.WordWrap = wrap;
            GUI.color = color.ToGame();
            Widgets.Label(rect.ToGame(), text);
            GUI.color = Color.white.ToGame();
            Text.WordWrap = true;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
        }

        /// <summary>One line cut with an ellipsis; the full text shows as a tooltip when it was cut.</summary>
        internal static void Line(Rect rect, string text, Color color, GameFont font = GameFont.Small,
            TextAnchor anchor = TextAnchor.MiddleLeft)
        {
            Text.Font = font;
            string shown = text.Truncate(rect.width);
            Label(rect, shown, color, font, anchor, wrap: false);
            if (shown != text) TooltipHandler.TipRegion(rect.ToGame(), text);
        }

        internal static float Height(string text, float width, GameFont font = GameFont.Small)
        {
            Text.Font = font;
            float height = Text.CalcHeight(text, width);
            Text.Font = GameFont.Small;
            return height;
        }

        internal static float Width(string text, GameFont font = GameFont.Small)
        {
            Text.Font = font;
            float width = Text.CalcSize(text).x;
            Text.Font = GameFont.Small;
            return width;
        }

        /// <summary>Borderless single-line input on the caller's own surface.</summary>
        internal static string TextField(Rect rect, string text, Color ink)
        {
            if (textFieldStyle == null)
            {
                textFieldStyle = new GUIStyle(Text.CurTextFieldStyle);
                foreach (GUIStyleState state in new[] { textFieldStyle.normal, textFieldStyle.hover, textFieldStyle.focused, textFieldStyle.active })
                {
                    state.background = null;
                }
            }
            textFieldStyle.normal.textColor = textFieldStyle.hover.textColor =
                textFieldStyle.focused.textColor = textFieldStyle.active.textColor = ink.ToGame();
            return GUI.TextField(rect.ToGame(), text ?? string.Empty, textFieldStyle);
        }

        // ---- Scrolling ------------------------------------------------------------------------------------------

        private static int barControl;
        private static float barGrab;

        /// <summary>
        /// Scroll view with a slim browser scrollbar in the 16 px the caller leaves free on the right of the view.
        /// Returns the scroll position; close it with <c>Widgets.EndScrollView</c>.
        /// </summary>
        internal static Vector2 BeginScroll(Rect outer, Vector2 scroll, Rect view)
        {
            float range = view.height - outer.height;
            int control = GUIUtility.GetControlID(FocusType.Passive);
            if (range > 0.5f)
            {
                scroll.Y = Mathf.Clamp(scroll.Y, 0f, range);
                float thumbHeight = Mathf.Max(32f, outer.height * outer.height / view.height);
                float travel = outer.height - thumbHeight;
                var gutter = new Rect(outer.xMax - 14f, outer.y, 14f, outer.height);
                var thumb = new Rect(outer.xMax - 11f, outer.y + travel * scroll.Y / range, 8f, thumbHeight);
                bool dragging = barControl != 0 && GUIUtility.hotControl == control;
                Event e = Event.current;
                if (e.type == EventType.MouseDown && e.button == 0 && Over(gutter))
                {
                    GUIUtility.hotControl = barControl = control;
                    // A press beside the thumb brings its middle to the pointer.
                    barGrab = e.mousePosition.y >= thumb.y && e.mousePosition.y <= thumb.yMax ? e.mousePosition.y - thumb.y : thumbHeight * 0.5f;
                    scroll.Y = Mathf.Clamp((e.mousePosition.y - barGrab - outer.y) / travel, 0f, 1f) * range;
                    e.Use();
                }
                else if (dragging && e.rawType == EventType.MouseUp)
                {
                    GUIUtility.hotControl = barControl = 0;
                    e.Use();
                }
                else if (dragging && e.type == EventType.MouseDrag)
                {
                    scroll.Y = Mathf.Clamp((e.mousePosition.y - barGrab - outer.y) / travel, 0f, 1f) * range;
                    e.Use();
                }
                Round(thumb, new Color(0.5f, 0.53f, 0.57f, dragging ? 0.95f : Over(gutter) ? 0.8f : 0.55f), 4);
            }
            UnityEngine.Vector2 position = scroll.ToGame();
            Widgets.BeginScrollView(outer.ToGame(), ref position, view.ToGame(), showScrollbars: false);
            return position.ToNative();
        }

        // ---- Controls -------------------------------------------------------------------------------------------

        /// <summary>
        /// Flat web button. A <paramref name="failure"/> greys it out and becomes its tooltip.
        /// </summary>
        internal static bool Button(Rect rect, string label, Color fill, Color ink, int radius = 4, string failure = null,
            Color? border = null, Texture2D icon = null, GameFont font = GameFont.Small)
        {
            bool enabled = failure == null;
            float alpha = enabled ? 1f : 0.4f;
            fill.a *= alpha;
            ink.a *= alpha;
            if (border.HasValue)
            {
                Color edge = border.Value;
                edge.a *= alpha;
                Card(rect, fill, edge, radius);
            }
            else
            {
                Round(rect, fill, radius);
            }
            if (enabled && Over(rect))
            {
                bool darkFill = fill.r * 0.3f + fill.g * 0.59f + fill.b * 0.11f < 0.55f;
                Round(rect, darkFill ? new Color(1f, 1f, 1f, 0.14f) : new Color(0f, 0f, 0f, 0.08f), radius);
            }

            Rect text = rect;
            if (icon != null)
            {
                float width = Mathf.Min(Width(label, font), rect.width - 30f);
                float start = rect.center.X - (width + 22f) * 0.5f;
                Image(new Rect(start, rect.center.Y - 8f, 16f, 16f), icon, ink);
                text = new Rect(start + 22f, rect.y, width + 2f, rect.height);
            }
            Text.Font = font;
            Label(text, label.Truncate(text.width), ink, font, TextAnchor.MiddleCenter, wrap: false);

            if (!enabled)
            {
                TooltipHandler.TipRegion(rect.ToGame(), failure);
                return false;
            }
            return Widgets.ButtonInvisible(rect.ToGame());
        }

        /// <summary>Round icon button that shows its disc only under the pointer.</summary>
        internal static bool IconButton(Rect rect, Texture2D icon, Color ink, string tooltip, bool enabled = true, float iconSize = 18f)
        {
            if (enabled && Over(rect)) Circle(rect, new Color(ink.r, ink.g, ink.b, 0.12f));
            Color tint = ink;
            if (!enabled) tint.a *= 0.35f;
            Image(new Rect(rect.center.X - iconSize * 0.5f, rect.center.Y - iconSize * 0.5f, iconSize, iconSize), icon, tint);
            if (tooltip != null) TooltipHandler.TipRegion(rect.ToGame(), tooltip);
            return Widgets.ButtonInvisible(rect.ToGame(), enabled) && enabled;
        }

        /// <summary>Underlined-on-hover text link; returns true when clicked.</summary>
        internal static bool Link(Rect rect, string label, Color ink, TextAnchor anchor = TextAnchor.MiddleLeft, GameFont font = GameFont.Small)
        {
            Line(rect, label, ink, font, anchor);
            if (Over(rect))
            {
                float width = Mathf.Min(Width(label, font), rect.width);
                float x = anchor == TextAnchor.MiddleCenter ? rect.center.X - width * 0.5f
                    : anchor == TextAnchor.MiddleRight ? rect.xMax - width : rect.x;
                Fill(new Rect(x, rect.center.Y + 9f, width, 1f), ink);
            }
            return Widgets.ButtonInvisible(rect.ToGame());
        }

        internal static void Chip(Rect rect, string label, Color fill, Color ink)
        {
            Round(rect, fill, 16);
            Line(new Rect(rect.x + 4f, rect.y, rect.width - 8f, rect.height), label, ink, GameFont.Tiny, TextAnchor.MiddleCenter);
        }

        /// <summary>Quantity stepper: minus, count, plus in one rounded box.</summary>
        internal static int Stepper(Rect rect, int count, int max, Color fill, Color ink, Color border, int radius = 4)
        {
            Card(rect, fill, border, radius);
            float side = rect.height;
            Rect minus = new Rect(rect.x, rect.y, side, side);
            Rect plus = new Rect(rect.xMax - side, rect.y, side, side);
            Label(rect, count.ToString(), ink, GameFont.Small, TextAnchor.MiddleCenter, wrap: false);
            if (IconButton(minus, Minus, ink, null, count > 0, 14f)) return count - 1;
            if (IconButton(plus, Plus, ink, null, count < max, 14f)) return count + 1;
            return count;
        }
    }
}
