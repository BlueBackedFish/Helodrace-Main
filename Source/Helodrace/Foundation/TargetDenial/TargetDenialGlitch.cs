using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;
using Color = Waylith.Math.Color;
using Color32 = Waylith.Math.Color32;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Analogue interference around wearers of a running device. A faint trace of it always lies over them. A refused
    /// attempt to single one out makes it snap once: the picture of that moment is frozen, and its lines right around the
    /// wearer are torn sideways with loose colour and snow. It runs on real time, so it also plays while paused.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class TargetDenialGlitch
    {
        internal const float Seconds = 0.26f;
        /// <summary>One order given to several pawns, or a fast double click, is one attempt.</summary>
        private const float RestartSeconds = 0.25f;
        /// <summary>Changes of the picture per second.</summary>
        private const float Rate = 24f;
        private const float FaintRate = 9f;
        private const float WearerRefreshSeconds = 0.25f;
        private const int SnowSize = 256;
        private static readonly Color Bracket = new Color(0.95f, 0.16f, 0.13f, 1f);

        private static RenderTexture frozen;
        private static Texture2D snow;
        private static Pawn target;
        private static Map map;
        private static double started;
        private static bool running, captured;

        private static readonly List<Pawn> wearers = new List<Pawn>();
        private static Map wearersMap;
        private static double wearersFound;

        internal static bool Running => running;

        /// <summary>Plays the effect around a wearer on the map in view. Further calls within a moment are ignored.</summary>
        public static void Play(Thing wearer)
        {
            if (!(wearer is Pawn pawn) || !pawn.Spawned || pawn.Map != Find.CurrentMap || !WorldRendererUtility.DrawingMap) return;
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            if (running && now - started < RestartSeconds) return;
            target = pawn;
            map = pawn.Map;
            started = now;
            running = true;
            // Nothing is drawn until the clean picture has been copied, which takes to the end of this frame.
            captured = false;
            if (RaidSettings.AcmCrtEffect)
            {
                Find.Root.StartCoroutine(Capture(now));
                SoundDef.Named("HD_ACM_SignalBreak").PlayOneShotOnCamera();
            }
            else captured = true;
        }

        private static IEnumerator Capture(double attempt)
        {
            yield return new WaitForEndOfFrame();
            if (!running || attempt != started) yield break;
            if (frozen == null || frozen.width != Screen.width || frozen.height != Screen.height)
            {
                if (frozen != null) frozen.Release();
                frozen = new RenderTexture(Screen.width, Screen.height, 0) { name = "HD_ACM_FrozenPicture" };
            }
            ScreenCapture.CaptureScreenshotIntoRenderTexture(frozen);
            started = Waylith.Time.RealtimeSinceStartupAsDouble;
            captured = true;
        }

        private static void Stop()
        {
            running = false;
            target = null;
            map = null;
        }

        internal static void Draw()
        {
            if (Event.current.type != EventType.repaint) return;
            float time = (float)((Waylith.Time.RealtimeSinceStartupAsDouble - started) / Seconds);
            if (time >= 1f || Current.ProgramState != ProgramState.Playing || map != Find.CurrentMap || !target.Spawned
                || !WorldRendererUtility.DrawingMap || LongEventHandler.ShouldWaitForEvent)
            {
                Stop();
                return;
            }
            if (!captured) return;
            // Windows were drawn after the game's own GUI code, so the UI scale has to be set again.
            Matrix4x4 matrix = GUI.matrix;
            UnityEngine.Color before = GUI.color;
            GUI.matrix = Matrix4x4.identity;
            UI.ApplyUIScale();
            var picture = new Picture(target, time);
            if (RaidSettings.AcmCrtEffect)
            {
                picture.DrawLines();
                picture.DrawSnow();
            }
            picture.DrawBracket();
            GUI.matrix = matrix;
            GUI.color = before;
        }

        /// <summary>Grey speckle drawn out along the lines, fading towards the left and right end.</summary>
        private static Texture2D Snow
        {
            get
            {
                if (snow != null) return snow;
                var pixels = new Color32[SnowSize * SnowSize];
                for (int y = 0; y < SnowSize; y++)
                    for (int x = 0; x < SnowSize;)
                    {
                        uint hash = AcmScreenArt.Hash(x, y, 83);
                        byte tone = (byte)(40 + (hash & 255) * 200 / 255);
                        float density = (hash >> 8 & 255) / 255f;
                        for (int end = Math.Min(SnowSize, x + 1 + (int)(hash >> 16 & 3)); x < end; x++)
                        {
                            float side = (x + 0.5f) / SnowSize * 2f - 1f;
                            float fade = 1f - side * side;
                            pixels[y * SnowSize + x] = new Color32(tone, tone, tone, (byte)(255f * density * density * fade * fade));
                        }
                    }
                snow = new Texture2D(SnowSize, SnowSize, TextureFormat.RGBA32, false);
                snow.CoreTexture.SetPixels32(pixels);
                snow.CoreTexture.Apply(false, true);
                return snow;
            }
        }

        /// <summary>The faint trace over every wearer in view, below the game's controls.</summary>
        internal static void DrawFaint()
        {
            if (Event.current.type != EventType.repaint || !RaidSettings.AcmCrtEffect || !WorldRendererUtility.DrawingMap) return;
            double now = Waylith.Time.RealtimeSinceStartupAsDouble;
            Map shown = Find.CurrentMap;
            if (shown != wearersMap || now - wearersFound > WearerRefreshSeconds) FindWearers(shown, now);
            if (wearers.Count == 0) return;
            UnityEngine.Color before = GUI.color;
            int step = (int)(now * FaintRate % 100000.0);
            for (int i = 0; i < wearers.Count; i++)
                if (Shown(wearers[i], shown)) DrawFaint(wearers[i], step);
            GUI.color = before;
        }

        private static void FindWearers(Map shown, double now)
        {
            wearers.Clear();
            wearersMap = shown;
            wearersFound = now;
            IReadOnlyList<Pawn> pawns = shown.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
                if (TargetDenial.IsProtected(pawns[i])) wearers.Add(pawns[i]);
        }

        /// <summary>Must not give away anyone the player cannot see.</summary>
        private static bool Shown(Pawn pawn, Map shown)
            => pawn.Spawned && pawn.Map == shown && !pawn.Position.Fogged(shown) && !pawn.IsHiddenFromPlayer();

        private static void DrawFaint(Pawn pawn, int step)
        {
            float cell = UI.CurUICellSize(), line = 2f / Prefs.UIScale, reach = cell * 0.95f;
            Vector2 center = pawn.DrawPos.MapToUIPosition().ToNative();
            if (center.X < -reach || center.Y < -reach || center.X > UI.screenWidth + reach || center.Y > UI.screenHeight + reach) return;
            int seed = pawn.thingIDNumber & 1023;
            // Breathes slowly, so it never settles into a pattern laid over the pawn.
            float level = 0.5f + 0.12f * MathF.Sin(step * 0.35f + seed);
            int rows = (int)(reach * 2f / line);
            for (int row = 0; row < rows; row++)
            {
                uint hash = AcmScreenArt.Hash(row, step, 113 + seed);
                if ((hash & 3) == 0) continue;
                float v = (row + 0.5f) / rows * 2f - 1f, fade = 1f - v * v;
                float half = reach * (0.75f + (hash >> 2 & 63) / 126f) * MathF.Sqrt(fade);
                AcmScreenArt.Draw(new Rect(center.X - half, center.Y + v * reach, half * 2f, line), Snow,
                    new Rect(0f, (hash >> 8 & 255) / 256f, 1f, 1f / SnowSize), new Color(0.86f, 0.95f, 1f, level * fade));
            }
            // A few short streaks on slower beats of their own.
            for (int i = 0; i < 5; i++)
            {
                uint hash = AcmScreenArt.Hash(i, (step + i * 2) / 3, 127 + seed);
                float v = (hash & 255) / 127.5f - 1f, fade = 1f - v * v;
                float length = cell * (0.25f + (hash >> 8 & 255) / 255f * 0.6f);
                float x = center.X + ((hash >> 16 & 255) / 127.5f - 1f) * reach * 0.6f - length * 0.5f;
                AcmScreenArt.Fill(new Rect(x, center.Y + v * reach, length, line), new Color(0.86f, 0.95f, 1f, level * 0.45f * fade));
            }
        }

        /// <summary>One drawing of the snap, in UI units.</summary>
        private readonly struct Picture
        {
            private readonly float width, height, cell, time, strength, reachX, reachY, line;
            private readonly Vector2 center;
            private readonly int step;

            internal Picture(Pawn pawn, float time)
            {
                width = UI.screenWidth;
                height = UI.screenHeight;
                cell = MathF.Max(UI.CurUICellSize(), 14f);
                center = pawn.DrawPos.MapToUIPosition().ToNative();
                this.time = time;
                step = (int)(time * Seconds * Rate);
                // There at once, and gone at once.
                strength = time < 0.5f ? 1f : (1f - time) * 2f;
                reachX = cell * 2.1f;
                reachY = cell * 1.15f;
                // Physical pixels, so lines stay whole at any UI scale.
                line = 2f / Prefs.UIScale;
            }

            internal void DrawLines()
            {
                int first = (int)MathF.Floor((center.Y - reachY) / line), last = (int)MathF.Ceiling((center.Y + reachY) / line);
                for (int row = first; row < last; row++)
                {
                    float v = ((row + 0.5f) * line - center.Y) / reachY, fade = 1f - v * v;
                    if (fade <= 0.05f) continue;
                    uint hash = AcmScreenArt.Hash(row, step, 97), block = AcmScreenArt.Hash(row / 5, step, 101);
                    float weight = fade * strength;
                    // Lines end unevenly, which leaves no outline around the hit part.
                    float half = reachX * MathF.Sqrt(fade) * (0.55f + (hash & 255) / 510f);
                    float shift = ((block & 255) / 127.5f - 1f) * weight * cell * 0.6f + ((hash >> 8 & 255) / 127.5f - 1f) * weight * cell * 0.08f;
                    float loose = weight * cell * 0.09f;
                    DrawLine(row * line, half, shift, Color.white);
                    DrawLine(row * line, half, shift + loose, new Color(1f, 0.12f, 0.2f, 0.3f * weight));
                    DrawLine(row * line, half, shift - loose, new Color(0.1f, 0.75f, 1f, 0.26f * weight));
                }
            }

            /// <summary>A piece of the frozen picture around the wearer, moved sideways.</summary>
            private void DrawLine(float y, float half, float shift, Color color)
            {
                GUI.color = color.ToGame();
                GUI.DrawTextureWithTexCoords(new Rect(center.X - half + shift, y, half * 2f, line).ToGame(), frozen,
                    new Rect((center.X - half) / width, 1f - (y + line) / height, half * 2f / width, line / height).ToGame());
            }

            internal void DrawSnow()
            {
                int rows = (int)(reachY * 2f / line);
                for (int row = 0; row < rows; row++)
                {
                    uint hash = AcmScreenArt.Hash(row, step, 107);
                    float v = (row + 0.5f) / rows * 2f - 1f, fade = 1f - v * v;
                    AcmScreenArt.Draw(new Rect(center.X - reachX, center.Y + v * reachY, reachX * 2f, line), Snow,
                        new Rect(0f, (hash & 255) / 256f, 1f, 1f / SnowSize), new Color(1f, 1f, 1f, 0.6f * fade * strength));
                }
            }

            /// <summary>The lock that does not hold: corners around the wearer that jump aside.</summary>
            internal void DrawBracket()
            {
                float half = cell * 0.75f, arm = half * 0.45f, thick = 2f;
                var color = new Color(Bracket.r, Bracket.g, Bracket.b, 0.85f * strength);
                for (int side = -1; side <= 1; side += 2)
                    for (int end = -1; end <= 1; end += 2)
                    {
                        float slip = step == 0 ? 0f : ((AcmScreenArt.Hash(step, end, 109) & 255) / 127.5f - 1f) * cell * 0.22f;
                        float x = center.X + side * half + slip, y = center.Y + end * half;
                        AcmScreenArt.Fill(new Rect(side < 0 ? x : x - arm, y - thick * 0.5f, arm, thick), color);
                        AcmScreenArt.Fill(new Rect(x - thick * 0.5f, end < 0 ? y : y - arm, thick, arm), color);
                    }
            }
        }
    }

    /// <summary>After the map's own labels and overlays, before the colonist bar and the other controls.</summary>
    [HarmonyPatch(typeof(MapComponentUtility), nameof(MapComponentUtility.MapComponentOnGUI))]
    internal static class Patch_MapComponentUtility_TargetDenialFaint
    {
        private static void Postfix() => TargetDenialGlitch.DrawFaint();
    }

    /// <summary>The first point above every window; see the ACM screen circles, which are drawn at the same place.</summary>
    [HarmonyPatch(typeof(GUI), nameof(GUI.ProcessPendingWindows))]
    internal static class Patch_GUI_TargetDenialGlitch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix()
        {
            if (TargetDenialGlitch.Running) TargetDenialGlitch.Draw();
        }
    }
}
