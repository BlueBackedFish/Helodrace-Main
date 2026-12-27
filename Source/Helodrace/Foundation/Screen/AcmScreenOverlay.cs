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
        private static readonly Color Ink = new Color(0.86f, 0.95f, 0.88f, 0.92f);
        private static readonly Color Unlit = new Color(0.86f, 0.95f, 0.88f, 0.22f);
        private static readonly Color Red = new Color(0.95f, 0.16f, 0.13f, 1f);

        // Texts are looked up again only when the clock moves on.
        private static int timerSecond = -1;
        private static string timerText, recText, signalText, noSignalText;

        private static bool Repainting => Event.current.type == EventType.repaint;

        // ---- Feed -----------------------------------------------------------------------------------------------

        internal static void DrawFeed()
        {
            if (!Repainting || !AcmScreen.FeedActive) return;
            float strength = AcmScreen.FeedStrength;
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            var screen = new Rect(0f, 0f, UI.screenWidth, UI.screenHeight);
            UnityEngine.Color before = GUI.color;

            float wave = MathF.Sin((float)(now * 7.3 % (Math.PI * 2.0))) * MathF.Sin((float)(now * 2.9 % (Math.PI * 2.0)));
            AcmScreenArt.Fill(screen, new Color(0.02f, 0.07f, 0.04f, 0.075f + 0.02f * wave));
            if (strength > 0f)
            {
                int step = (int)(now * 24.0 % 100000.0);
                uint hash = AcmScreenArt.Hash(step, 0, 21);
                AcmScreenArt.Tile(screen, AcmScreenArt.Noise, AcmScreenArt.NoiseTile, hash & 511, hash >> 9 & 511,
                    new Color(1f, 1f, 1f, 0.2f * strength));
            }
            // A faint band rolls down the picture like a camera filming a tube.
            float band = UI.screenHeight * 0.16f;
            float bandTop = (float)(now / 7.0 % 1.0) * (UI.screenHeight + band) - band;
            AcmScreenArt.Fill(new Rect(0f, bandTop, UI.screenWidth, band), new Color(0.8f, 1f, 0.88f, 0.022f + 0.03f * strength));
            // One scanline texel per physical pixel keeps the lines even at any UI scale.
            float scanTile = AcmScreenArt.ScanTile / Prefs.UIScale;
            for (float y = 0f; y < UI.screenHeight; y += scanTile)
                AcmScreenArt.Draw(new Rect(0f, y, UI.screenWidth, scanTile), AcmScreenArt.Scanlines, Color.white);
            AcmScreenArt.Draw(screen, AcmScreenArt.Vignette, Color.white);

            DrawMarks(strength, now);
            GUI.color = before;
        }

        private static void DrawMarks(float strength, double now)
        {
            GameFont font = Text.Font;
            TextAnchor anchor = Text.Anchor;
            bool wrap = Text.WordWrap;
            Text.Font = GameFont.Medium;
            Text.WordWrap = false;

            float right = UI.screenWidth - Margin;
            int second = Math.Max(0, GenTicks.TicksGame - AcmScreen.FeedStartTick) / GenTicks.TicksPerRealSecond;
            if (second != timerSecond)
            {
                timerSecond = second;
                timerText = $"{second / 3600:00}:{second / 60 % 60:00}:{second % 60:00}";
                recText = "HD_AcmScreen_Rec".Translate();
                signalText = "HD_AcmScreen_Signal".Translate();
                noSignalText = "HD_AcmScreen_NoSignal".Translate();
            }
            Text.Anchor = TextAnchor.MiddleRight;
            Label(new Rect(right - 110f, Margin, 110f, 30f), timerText);
            Text.Anchor = TextAnchor.MiddleLeft;
            Label(new Rect(right - 178f, Margin, 66f, 30f), recText);
            if (now % 1.2 < 0.75) AcmScreenArt.Draw(new Rect(right - 200f, Margin + 8f, 14f, 14f), AcmScreenArt.Dot, Red);

            int bars = AcmScreen.SignalFor(strength);
            // The last bar drops out now and then while jammed.
            if (bars > 0 && strength > 0f && AcmScreenArt.Hash((int)(now * 5.0 % 100000.0), 0, 31) % 100 < strength * 40f) bars--;
            float bottom = Margin + 66f;
            for (int i = 0; i < AcmScreen.MaxSignal; i++)
            {
                float height = 8f + i * 5f;
                AcmScreenArt.Fill(new Rect(right - 38f + i * 10f, bottom - height, 7f, height), i < bars ? Ink : Unlit);
            }
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleRight;
            bool lost = AcmScreen.SignalFor(strength) == 0;
            Rect label = new Rect(right - 208f, bottom - 26f, 160f, 28f);
            GUI.color = (lost ? Red : Ink).ToGame();
            Widgets.Label(label.ToGame(), lost ? noSignalText : signalText);

            Text.Font = font;
            Text.Anchor = anchor;
            Text.WordWrap = wrap;
        }

        private static void Label(Rect rect, string text)
        {
            GUI.color = Ink.ToGame();
            Widgets.Label(rect.ToGame(), text);
        }

        // ---- Jams -----------------------------------------------------------------------------------------------

        internal static void DrawRegions()
        {
            if (!Repainting || !AcmScreen.Refresh() || !WorldRendererUtility.DrawingMap || LongEventHandler.ShouldWaitForEvent) return;
            Matrix4x4 matrix = GUI.matrix;
            UnityEngine.Color before = GUI.color;
            bool ready = false;
            for (int i = 0; i < AcmScreen.Jams.Count; i++)
            {
                AcmScreen.Jam jam = AcmScreen.Jams[i];
                if (jam.OnWindow) continue;
                if (!ready)
                {
                    // The windows were drawn after the game's own GUI code, so the UI scale has to be set again.
                    GUI.matrix = Matrix4x4.identity;
                    UI.ApplyUIScale();
                    ready = true;
                }
                DrawJam(jam, jam.ScreenArea, true);
            }
            if (!ready) return;
            GUI.matrix = matrix;
            GUI.color = before;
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

        private static void DrawJam(AcmScreen.Jam jam, Rect area, bool ragged)
        {
            if (jam.Strength <= 0f || area.width <= 0f || area.height <= 0f) return;
            float cell = AcmScreenArt.Cell;
            int step = (int)(Waylith.Time.RealtimeSinceStartupAsDouble * 5.0 % 100000.0);
            // The pattern holds for a moment, then jumps by whole cells.
            uint hash = AcmScreenArt.Hash(step / 3, jam.Id, 41);
            // Tiles may round apart by a pixel; the backing keeps a full jam closed.
            if (jam.Strength >= 1f) AcmScreenArt.Fill(area, Color.black);
            AcmScreenArt.Tile(area, AcmScreenArt.Grid(jam.Strength), AcmScreenArt.GridTile, (hash & 15) * cell, (hash >> 4 & 15) * cell, Color.white);

            int columns = Math.Max(1, (int)(area.width / cell));
            int rows = Math.Max(1, (int)(area.height / cell));
            int blocks = Math.Clamp(columns * rows / 40, 1, 12);
            for (int i = 0; i < blocks; i++)
            {
                uint block = AcmScreenArt.Hash(step, jam.Id * 64 + i, 43);
                float x = area.x + block % (uint)columns * cell;
                float y = area.y + (block >> 10) % (uint)rows * cell;
                float width = MathF.Min(cell * (1 + (block >> 20 & 3)), area.xMax - x);
                float height = MathF.Min((block >> 22 & 1) == 0 ? cell : 4f, area.yMax - y);
                float tone = 0.05f + (block >> 24 & 7) * 0.018f;
                AcmScreenArt.Fill(new Rect(x, y, width, height), new Color(tone, tone, tone * 1.1f, 1f));
            }
            if (!ragged) return;
            // Blocks sticking out on every side break up the straight outline.
            for (int i = 0; i < 16; i++)
            {
                uint block = AcmScreenArt.Hash(step / 4, jam.Id * 64 + i, 47);
                bool side = (i & 1) == 0, far = (i & 2) == 0;
                float along = (block >> 4) % (uint)(side ? rows : columns) * cell;
                float x = side ? far ? area.xMax : area.x - cell : area.x + along;
                float y = side ? area.y + along : far ? area.yMax : area.y - cell;
                AcmScreenArt.Fill(new Rect(x, y, cell, cell), new Color(0.02f, 0.02f, 0.025f, 1f));
            }
        }

        // ---- Input ----------------------------------------------------------------------------------------------

        private static bool Clicking(Event current) => current != null
            && (current.type == EventType.mouseDown || current.type == EventType.scrollWheel);

        /// <summary>Swallows clicks and scrolling on blocking regions before any window or the map sees them.</summary>
        internal static void BlockRegions()
        {
            Event current = Event.current;
            if (!Clicking(current) || !AcmScreen.Refresh() || !WorldRendererUtility.DrawingMap) return;
            System.Numerics.Vector2 mouse = UI.MousePositionOnUIInverted.ToNative();
            for (int i = 0; i < AcmScreen.Jams.Count; i++)
            {
                AcmScreen.Jam jam = AcmScreen.Jams[i];
                if (!jam.BlocksInput || jam.OnWindow || !jam.ScreenArea.Contains(mouse)) continue;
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

    /// <summary>The engine draws windows only here, after all OnGUI code, so this is the first point above them.</summary>
    [HarmonyPatch(typeof(GUI), nameof(GUI.ProcessPendingWindows))]
    internal static class Patch_GUI_AcmRegions
    {
        private static void Postfix()
        {
            if (AcmScreen.Any) AcmScreenOverlay.DrawRegions();
        }
    }

    /// <summary>The engine hands input to windows here, before the map and its controls.</summary>
    [HarmonyPatch(typeof(GUI), nameof(GUI.DispatchInputToWindows))]
    internal static class Patch_GUI_AcmRegionInput
    {
        private static void Prefix()
        {
            if (AcmScreen.Any) AcmScreenOverlay.BlockRegions();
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
