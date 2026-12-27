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
            if (RaidSettings.AcmCrtEffect) DrawCrt(now);
            DrawViewfinder(AcmScreen.SignalFor(AcmScreen.FeedStrength), now);
            GUI.color = before;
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

        /// <summary>What a camcorder lays over its picture: lens ring, corner frame, recording time, signal and clock.</summary>
        private static void DrawViewfinder(int signal, double now)
        {
            float width = UI.screenWidth, height = UI.screenHeight;
            float ring = height * 0.74f;
            AcmScreenArt.Draw(new Rect((width - ring) * 0.5f, (height - ring) * 0.5f, ring, ring), AcmScreenArt.Ring,
                new Color(Ink.r, Ink.g, Ink.b, 0.55f));
            Corner(12f, 12f, 1f, 1f);
            Corner(width - 12f, 12f, -1f, 1f);
            Corner(12f, height - 12f, 1f, -1f);
            Corner(width - 12f, height - 12f, -1f, -1f);
            var faint = new Color(Ink.r, Ink.g, Ink.b, 0.5f);
            AcmScreenArt.Fill(new Rect(width * 0.5f - 11f, height * 0.5f - 1f, 22f, 2f), faint);
            AcmScreenArt.Fill(new Rect(width * 0.5f - 1f, height * 0.5f - 11f, 2f, 22f), faint);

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
                AcmScreenArt.Fill(new Rect(left + 18f + i * 9f, bottom - bar, 6f, bar), i < signal ? Ink : Unlit);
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
                // The outermost rectangles reach a little past the circle.
                float reach = bounds.width * 0.15f;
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
        /// Lays rectangles of uneven size over a grid of points, out of order so that they overlap every way. Each one is large
        /// enough to cover its own grid cell wherever it is shifted, so at full strength nothing shows through.
        /// </summary>
        private static void DrawJam(AcmScreen.Jam jam, Rect area, bool circle)
        {
            if (jam.Strength <= 0f || area.width <= 0f || area.height <= 0f) return;
            int columns = 13, rows = 13;
            if (!circle)
            {
                float side = MathF.Max(24f, MathF.Sqrt(area.width * area.height / 130f));
                columns = Math.Clamp((int)MathF.Ceiling(area.width / side), 1, 40);
                rows = Math.Clamp((int)MathF.Ceiling(area.height / side), 1, 40);
            }
            float cellWidth = area.width / columns, cellHeight = area.height / rows;
            float centerX = area.x + area.width * 0.5f, centerY = area.y + area.height * 0.5f, radius = area.width * 0.5f;
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            int count = columns * rows;
            for (int i = 0; i < count; i++)
            {
                // 7919 is a prime above any count, so this visits every cell once.
                int index = (int)((long)i * 7919 % count);
                float x = area.x + (index % columns + 0.5f) * cellWidth;
                float y = area.y + (index / columns + 0.5f) * cellHeight;
                if (circle)
                {
                    float dx = MathF.Max(MathF.Abs(x - centerX) - cellWidth * 0.5f, 0f);
                    float dy = MathF.Max(MathF.Abs(y - centerY) - cellHeight * 0.5f, 0f);
                    if (dx * dx + dy * dy >= radius * radius) continue;
                }
                uint fixedHash = AcmScreenArt.Hash(index, jam.Id, 41);
                if ((fixedHash & 1023) >= jam.Strength * 1024f) continue;
                // Every rectangle keeps its shape for some seconds, each on its own beat, so the cover shifts without shimmering.
                double period = 3.0 + (fixedHash >> 10 & 7);
                uint hash = AcmScreenArt.Hash(index, (int)((now / period + (fixedHash >> 13 & 15) / 16.0) % 100000.0), jam.Id + 43);
                float halfWidth = cellWidth * (0.8f + (hash & 15) * 0.05f);
                float halfHeight = cellHeight * (0.8f + (hash >> 4 & 15) * 0.03f);
                x += ((hash >> 8 & 15) / 15f - 0.5f) * 0.5f * cellWidth;
                y += ((hash >> 12 & 15) / 15f - 0.5f) * 0.5f * cellHeight;
                float tone = (hash >> 16 & 7) * 0.009f;
                AcmScreenArt.Fill(new Rect(x - halfWidth, y - halfHeight, halfWidth * 2f, halfHeight * 2f), new Color(0.15f, 0.15f, 0.16f, 1f));
                AcmScreenArt.Fill(new Rect(x - halfWidth + 1f, y - halfHeight + 1f, halfWidth * 2f - 2f, halfHeight * 2f - 2f),
                    new Color(tone, tone, tone, 1f));
            }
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
