using System;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;

namespace Helodrace.Foundation
{
    /// <summary>Draws the effects of <see cref="AcmScreen"/>. Motion follows real time, so it goes on while paused.</summary>
    internal static class AcmScreenOverlay
    {
        private const float Margin = 26f;
        private static readonly Color Ink = new Color(0.94f, 0.97f, 0.95f, 0.9f);
        private static readonly Color Unlit = new Color(0.94f, 0.97f, 0.95f, 0.22f);
        private static readonly Color Red = new Color(0.95f, 0.16f, 0.13f, 1f);

        // Texts are made again only when the recording clock moves on.
        private static int timerSecond = -1;
        private static string timerText, clockText, recText, noSignalText;

        private static bool Repainting => Event.current.type == EventType.repaint;

        // ---- Feed -----------------------------------------------------------------------------------------------

        internal static void DrawFeed()
        {
            if (!Repainting || !AcmScreen.FeedActive) return;
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            UnityEngine.Color before = GUI.color;
            float since = AcmScreen.SincePowerOn;
            if (RaidSettings.AcmCrtEffect) DrawCrt(now);
            DrawViewfinder(AcmScreen.Signal, now, Ease((since - 0.6f) / (AcmScreen.PowerOnSeconds - 0.6f)));
            if (since < AcmScreen.PowerOnSeconds) DrawPowerOn(since);
            GUI.color = before;
        }

        /// <summary>From 0 to 1, slowing down towards the end.</summary>
        private static float Ease(float value)
        {
            float rest = 1f - Math.Clamp(value, 0f, 1f);
            return 1f - rest * rest * rest;
        }

        /// <summary>
        /// The picture cuts to black, a bright line runs across the middle and opens up into the picture. Without the CRT
        /// effect it only fades in from black.
        /// </summary>
        private static void DrawPowerOn(float since)
        {
            const float cut = 0.12f, lineEnd = 0.34f, openEnd = 0.72f;
            float width = UI.screenWidth, height = UI.screenHeight, middle = height * 0.5f;
            var screen = new Rect(0f, 0f, width, height);
            if (since < cut)
            {
                AcmScreenArt.Fill(screen, new Color(0f, 0f, 0f, since / cut));
                return;
            }
            if (!RaidSettings.AcmCrtEffect)
            {
                if (since < openEnd) AcmScreenArt.Fill(screen, new Color(0f, 0f, 0f, 1f - Ease((since - lineEnd) / (openEnd - lineEnd))));
                return;
            }
            float opened = Ease((since - lineEnd) / (openEnd - lineEnd));
            float half = middle * opened;
            if (opened < 1f)
            {
                AcmScreenArt.Fill(new Rect(0f, 0f, width, middle - half), Color.black);
                AcmScreenArt.Fill(new Rect(0f, middle + half, width, middle - half), Color.black);
                float line = width * Ease((since - cut) / (lineEnd - cut));
                var glow = new Color(0.86f, 1f, 0.92f, 0.85f * (1f - opened));
                AcmScreenArt.Fill(new Rect((width - line) * 0.5f, middle - half - 1.5f, line, 3f), glow);
                AcmScreenArt.Fill(new Rect((width - line) * 0.5f, middle + half - 1.5f, line, 3f), glow);
            }
            // The tube glows and settles; kept low so that it does not flash.
            float haze = 0.28f * (1f - Ease((since - lineEnd) / (AcmScreen.PowerOnSeconds - lineEnd)));
            if (half > 0f) AcmScreenArt.Fill(new Rect(0f, middle - half, width, half * 2f), new Color(0.8f, 1f, 0.88f, haze));
        }

        private static void DrawCrt(double now)
        {
            var screen = new Rect(0f, 0f, UI.screenWidth, UI.screenHeight);
            AcmScreenArt.Fill(screen, new Color(0.02f, 0.07f, 0.04f, 0.075f));
            // A faint band rolls down the picture like a camera filming a tube.
            float band = UI.screenHeight * 0.16f;
            float bandTop = (float)(now / 7.0 % 1.0) * (UI.screenHeight + band) - band;
            AcmScreenArt.Fill(new Rect(0f, bandTop, UI.screenWidth, band), new Color(0.8f, 1f, 0.88f, 0.025f));
            // One scanline texel per physical pixel keeps the lines even at any UI scale.
            float scanTile = AcmScreenArt.ScanTile / Prefs.UIScale;
            for (float y = 0f; y < UI.screenHeight; y += scanTile)
                AcmScreenArt.Draw(new Rect(0f, y, UI.screenWidth, scanTile), AcmScreenArt.Scanlines, Color.white);
            AcmScreenArt.Draw(screen, AcmScreenArt.Vignette, Color.white);
        }

        /// <summary>What a camcorder lays over its picture: lens ring, corner frame, recording time, signal and clock.
        /// While switching on, shown rises to 1: the ring focuses, the corners move out and the signal is found.</summary>
        private static void DrawViewfinder(int signal, double now, float shown)
        {
            if (shown <= 0f) return;
            float width = UI.screenWidth, height = UI.screenHeight;
            float ring = height * (0.74f + 0.2f * (1f - shown)), inset = 12f + 70f * (1f - shown);
            AcmScreenArt.Draw(new Rect((width - ring) * 0.5f, (height - ring) * 0.5f, ring, ring), AcmScreenArt.Ring,
                new Color(Ink.r, Ink.g, Ink.b, 0.55f * shown));
            Corner(inset, inset, 1f, 1f);
            Corner(width - inset, inset, -1f, 1f);
            Corner(inset, height - inset, 1f, -1f);
            Corner(width - inset, height - inset, -1f, -1f);
            var faint = new Color(Ink.r, Ink.g, Ink.b, 0.5f);
            AcmScreenArt.Fill(new Rect(width * 0.5f - 11f, height * 0.5f - 1f, 22f, 2f), faint);
            AcmScreenArt.Fill(new Rect(width * 0.5f - 1f, height * 0.5f - 11f, 2f, 22f), faint);

            // The texts wait until the corners are out of their way.
            if (shown < 0.85f) return;
            int second = Math.Max(0, GenTicks.TicksGame - AcmScreen.FeedStartTick) / GenTicks.TicksPerRealSecond;
            if (second != timerSecond)
            {
                timerSecond = second;
                timerText = $"{second / 3600:00}:{second / 60 % 60:00}:{second % 60:00}";
                RefreshTexts();
            }
            float right = width - Margin;
            if (now % 1.2 < 0.75) AcmScreenArt.Draw(new Rect(right - 200f, Margin + 8f, 14f, 14f), AcmScreenArt.Dot, Red);
            Label(new Rect(right - 178f, Margin, 66f, 30f), recText, GameFont.Medium, TextAnchor.MiddleLeft, Ink);
            Label(new Rect(right - 110f, Margin, 110f, 30f), timerText, GameFont.Medium, TextAnchor.MiddleRight, Ink);
            Label(new Rect(right - 110f, Margin + 34f, 110f, 30f), clockText, GameFont.Medium, TextAnchor.MiddleRight, Ink);

            // Aerial, then bars of rising height.
            float left = right - 198f, bottom = Margin + 61f;
            Color aerial = signal == 0 ? Red : Ink;
            AcmScreenArt.Fill(new Rect(left + 5f, bottom - 22f, 2f, 22f), aerial);
            AcmScreenArt.Fill(new Rect(left, bottom - 22f, 12f, 2f), aerial);
            AcmScreenArt.Fill(new Rect(left + 2f, bottom - 16f, 8f, 2f), aerial);
            if (signal == 0)
            {
                Label(new Rect(left + 18f, Margin + 34f, 90f, 30f), noSignalText, GameFont.Small, TextAnchor.MiddleLeft, Red);
                return;
            }
            for (int i = 0; i < AcmScreen.MaxSignal; i++)
            {
                float bar = 7f + i * 5f;
                bool lit = i < signal && shown > 0.86f + i * 0.045f;
                AcmScreenArt.Fill(new Rect(left + 18f + i * 9f, bottom - bar, 6f, bar), lit ? Ink : Unlit);
            }
        }

        private static void RefreshTexts()
        {
            int minutes = (int)(GenLocalDate.DayPercent(Find.CurrentMap) * 1440f);
            clockText = $"{minutes / 60:00}:{minutes % 60:00}";
            recText = "HD_AcmScreen_Rec".Translate();
            noSignalText = "HD_AcmScreen_NoSignal".Translate();
        }

        /// <summary>An L at a screen corner; the signs point into the screen.</summary>
        private static void Corner(float x, float y, float inX, float inY)
        {
            const float length = 46f, thick = 3f;
            AcmScreenArt.Fill(new Rect(inX > 0f ? x : x - length, inY > 0f ? y : y - thick, length, thick), Ink);
            AcmScreenArt.Fill(new Rect(inX > 0f ? x : x - thick, inY > 0f ? y : y - length, thick, length), Ink);
        }

        private static void Label(Rect rect, string text, GameFont size, TextAnchor align, Color color)
        {
            GameFont font = Text.Font;
            TextAnchor anchor = Text.Anchor;
            bool wrap = Text.WordWrap;
            Text.Font = size;
            Text.Anchor = align;
            Text.WordWrap = false;
            GUI.color = color.ToGame();
            Widgets.Label(rect.ToGame(), text);
            Text.Font = font;
            Text.Anchor = anchor;
            Text.WordWrap = wrap;
        }

        // ---- Jams -----------------------------------------------------------------------------------------------

        /// <summary>Map circles, over the map and its labels but below the game's controls.</summary>
        internal static void DrawMapCircles()
        {
            if (!Repainting || !AcmScreen.Refresh()) return;
            UnityEngine.Color before = GUI.color;
            DrawCircles(true);
            GUI.color = before;
        }

        /// <summary>Screen circles, over everything.</summary>
        internal static void DrawScreenCircles()
        {
            if (!Repainting || !AcmScreen.Refresh() || !WorldRendererUtility.DrawingMap || LongEventHandler.ShouldWaitForEvent) return;
            // The windows were drawn after the game's own GUI code, so the UI scale has to be set again.
            Matrix4x4 matrix = GUI.matrix;
            UnityEngine.Color before = GUI.color;
            GUI.matrix = Matrix4x4.identity;
            UI.ApplyUIScale();
            DrawCircles(false);
            GUI.matrix = matrix;
            GUI.color = before;
        }

        private static void DrawCircles(bool onMap)
        {
            for (int i = 0; i < AcmScreen.Jams.Count; i++)
            {
                AcmScreen.Jam jam = AcmScreen.Jams[i];
                if (jam.OnWindow || jam.OnMap != onMap) continue;
                Rect bounds = jam.Bounds;
                // Torn lines and loose blocks reach past the circle.
                float reach = bounds.width * 0.25f;
                if (bounds.xMax + reach < 0f || bounds.yMax + reach < 0f || bounds.x - reach > UI.screenWidth || bounds.y - reach > UI.screenHeight) continue;
                DrawJam(jam, bounds, true);
            }
        }

        internal static void DrawWindowJam(Window window)
        {
            if (!Repainting) return;
            for (int i = 0; i < AcmScreen.Jams.Count; i++)
            {
                AcmScreen.Jam jam = AcmScreen.Jams[i];
                if (!jam.Covers(window)) continue;
                UnityEngine.Color before = GUI.color;
                DrawJam(jam, new Rect(0f, 0f, window.windowRect.width, window.windowRect.height), false);
                GUI.color = before;
                return;
            }
        }

        /// <summary>
        /// Fills the area line by line with whole pixel blocks of static. Lines are cut to the circle and only ever torn outwards,
        /// so at full strength nothing inside shows through. The picture changes in steps, as a damaged digital signal does.
        /// </summary>
        private static void DrawJam(AcmScreen.Jam jam, Rect area, bool circle)
        {
            if (jam.Strength <= 0f || area.width <= 0f || area.height <= 0f) return;
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            int fast = (int)(now * 18.0 % 100000.0), slow = (int)(now * 6.0 % 100000.0);
            float block = circle ? area.width / 26f : MathF.Max(12f, MathF.Max(area.height / 40f, area.width / 60f));
            int columns = (int)MathF.Ceiling(area.width / block - 0.01f), rows = (int)MathF.Ceiling(area.height / block - 0.01f);
            float radius = area.width * 0.5f;
            for (int row = 0; row < rows; row++)
            {
                float y = area.y + row * block;
                int first = 0, last = columns;
                if (circle)
                {
                    // The widest the circle gets within this line.
                    float away = MathF.Max(MathF.Abs((row + 0.5f) * block - radius) - block * 0.5f, 0f);
                    float half = MathF.Sqrt(MathF.Max(radius * radius - away * away, 0f));
                    first = (int)MathF.Floor((radius - half) / block);
                    last = (int)MathF.Ceiling((radius + half) / block);
                    uint tear = AcmScreenArt.Hash(slow, row / 2, jam.Id + 61);
                    if ((tear & 3) == 0) first -= 1 + (int)(tear >> 4 & 3);
                    if ((tear >> 2 & 3) == 0) last += 1 + (int)(tear >> 6 & 3);
                }
                float height = circle ? block : MathF.Min(block, area.yMax - y);
                if (jam.Strength >= 1f)
                {
                    DrawStatic(jam, area, circle, first, last, row, block, y, height, fast);
                    continue;
                }
                int start = first;
                for (int column = first; column <= last; column++)
                {
                    // Blocks drop out in pairs of lines and hold for a while.
                    bool shown = column < last
                        && (AcmScreenArt.Hash(column / 2, row / 2, slow / 3 + jam.Id * 131) & 1023) < jam.Strength * 1024f;
                    if (shown) continue;
                    if (column > start) DrawStatic(jam, area, circle, start, column, row, block, y, height, fast);
                    start = column + 1;
                }
            }

            // Solid blocks on top keep the look of a censored picture; around a circle some lie loose outside it.
            for (int i = 0; i < 22; i++)
            {
                uint hash = AcmScreenArt.Hash(slow / (1 + i % 3), i, jam.Id + 67);
                float width = block * (1 + (hash & 3)), height = block * (1 + (hash >> 2 & 1));
                float x, y;
                if (circle)
                {
                    float angle = (hash >> 4 & 255) / 256f * MathF.PI * 2f;
                    float distance = radius * (i < 10 ? 0.96f + (hash >> 12 & 7) * 0.025f : (hash >> 12 & 15) / 18f);
                    x = area.x + MathF.Floor((radius + MathF.Cos(angle) * distance) / block) * block;
                    y = area.y + MathF.Floor((radius + MathF.Sin(angle) * distance) / block) * block;
                }
                else
                {
                    x = area.x + (hash >> 4 & 255) % (uint)columns * block;
                    y = area.y + (hash >> 12 & 255) % (uint)rows * block;
                    width = MathF.Min(width, area.xMax - x);
                    height = MathF.Min(height, area.yMax - y);
                }
                float tone = (hash >> 20 & 3) == 0 ? 0.09f : 0f;
                AcmScreenArt.Fill(new Rect(x, y, width, height), new Color(tone, tone, tone, 1f));
            }
        }

        /// <summary>One run of blocks in a line, showing a piece of the static that changes with every step.</summary>
        private static void DrawStatic(AcmScreen.Jam jam, Rect area, bool circle, int from, int to, int row, float block, float y, float height, int step)
        {
            float x = area.x + from * block;
            float width = (circle ? area.x + to * block : MathF.Min(area.x + to * block, area.xMax)) - x;
            if (width <= 0f) return;
            // Lines may round apart by a pixel; the backing reaches under the next one.
            AcmScreenArt.Fill(new Rect(x, y, width, circle ? height + 1f : height), Color.black);
            const float size = AcmScreenArt.DigitalSize;
            const int lines = AcmScreenArt.DigitalSize / AcmScreenArt.Pixel;
            // Lines change on their own beats, so the static crackles instead of blinking as a whole.
            uint hash = AcmScreenArt.Hash((step + row * 7) / (1 + row % 3), row * 64 + from, jam.Id + 71);
            float partWidth = MathF.Min(width / size, 1f), partHeight = MathF.Min(height / size, 1f);
            float left = (hash & 1023) / 1023f * (1f - partWidth);
            float top = MathF.Floor((hash >> 10 & 1023) / 1023f * (1f - partHeight) * lines) / lines;
            AcmScreenArt.Draw(new Rect(x, y, width, height), AcmScreenArt.Digital, new Rect(left, top, partWidth, partHeight), Color.white);
        }

        // ---- Input ----------------------------------------------------------------------------------------------

        private static bool Clicking(Event current) => current != null
            && (current.type == EventType.mouseDown || current.type == EventType.scrollWheel);

        /// <summary>Swallows clicks and scrolling on blocking circles before anything below them sees them.</summary>
        internal static void BlockCircles(bool onMap)
        {
            Event current = Event.current;
            if (!Clicking(current) || !AcmScreen.Refresh() || !WorldRendererUtility.DrawingMap) return;
            System.Numerics.Vector2 mouse = UI.MousePositionOnUIInverted.ToNative();
            for (int i = 0; i < AcmScreen.Jams.Count; i++)
            {
                AcmScreen.Jam jam = AcmScreen.Jams[i];
                if (!jam.BlocksInput || jam.OnWindow || jam.OnMap != onMap || !jam.Contains(mouse)) continue;
                current.Use();
                return;
            }
        }

        /// <summary>Swallows clicks and scrolling in a blocking window; keys pass, so it can still be closed.</summary>
        internal static void BlockWindow(Window window)
        {
            Event current = Event.current;
            if (!Clicking(current)) return;
            for (int i = 0; i < AcmScreen.Jams.Count; i++)
            {
                if (!AcmScreen.Jams[i].BlocksInput || !AcmScreen.Jams[i].Covers(window)) continue;
                current.Use();
                return;
            }
        }
    }

    /// <summary>Over the map and its controls, below windows.</summary>
    [HarmonyPatch(typeof(MapInterface), nameof(MapInterface.MapInterfaceOnGUI_AfterMainTabs))]
    internal static class Patch_MapInterface_AcmFeed
    {
        private static void Postfix()
        {
            if (AcmScreen.Any && WorldRendererUtility.DrawingMap && !Find.UIRoot.screenshotMode.FiltersCurrentEvent) AcmScreenOverlay.DrawFeed();
        }
    }

    /// <summary>After the map's own labels and overlays, before the colonist bar and the other controls.</summary>
    [HarmonyPatch(typeof(MapComponentUtility), nameof(MapComponentUtility.MapComponentOnGUI))]
    internal static class Patch_MapComponentUtility_AcmCircles
    {
        private static void Postfix()
        {
            if (AcmScreen.Any) AcmScreenOverlay.DrawMapCircles();
        }
    }

    /// <summary>Windows and controls have had the event by now; only the map is left.</summary>
    [HarmonyPatch(typeof(MapInterface), nameof(MapInterface.HandleMapClicks))]
    internal static class Patch_MapInterface_AcmCircleInput
    {
        private static void Prefix()
        {
            if (AcmScreen.Any) AcmScreenOverlay.BlockCircles(onMap: true);
        }
    }

    /// <summary>The engine draws windows only here, after all OnGUI code, so this is the first point above them.</summary>
    [HarmonyPatch(typeof(GUI), nameof(GUI.ProcessPendingWindows))]
    internal static class Patch_GUI_AcmCircles
    {
        private static void Postfix()
        {
            if (AcmScreen.Any) AcmScreenOverlay.DrawScreenCircles();
        }
    }

    /// <summary>The engine hands input to windows here, before the map and its controls.</summary>
    [HarmonyPatch(typeof(GUI), nameof(GUI.DispatchInputToWindows))]
    internal static class Patch_GUI_AcmCircleInput
    {
        private static void Prefix()
        {
            if (AcmScreen.Any) AcmScreenOverlay.BlockCircles(onMap: false);
        }
    }

    [HarmonyPatch(typeof(Window), "InnerWindowOnGUI")]
    internal static class Patch_Window_AcmJam
    {
        private static void Prefix(Window __instance)
        {
            if (AcmScreen.Any) AcmScreenOverlay.BlockWindow(__instance);
        }

        private static void Postfix(Window __instance)
        {
            if (AcmScreen.Any) AcmScreenOverlay.DrawWindowJam(__instance);
        }
    }
}
