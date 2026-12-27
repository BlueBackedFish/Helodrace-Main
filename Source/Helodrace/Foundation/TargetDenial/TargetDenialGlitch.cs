using System;
using System.Collections;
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
    /// What a refused attempt to single out a wearer looks like: the picture on screen loses its analogue sync for a
    /// moment. The frame of the attempt is frozen, and its lines are bent and torn sideways around the wearer with loose
    /// colour, snow and a tracking bar that rolls down. It runs on real time, so it also plays while paused.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class TargetDenialGlitch
    {
        internal const float Seconds = 0.8f;
        /// <summary>One order given to several pawns, or a fast double click, is one attempt.</summary>
        private const float RestartSeconds = 0.25f;
        /// <summary>Changes of the picture per second.</summary>
        private const float Rate = 20f;
        private const int SnowSize = 256;
        private static readonly Color Bracket = new Color(0.95f, 0.16f, 0.13f, 1f);

        private static RenderTexture frozen;
        private static Texture2D snow;
        private static Pawn target;
        private static Map map;
        private static double started;
        private static bool running, captured;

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

        /// <summary>One drawing of the effect, in UI units.</summary>
        private readonly struct Picture
        {
            private readonly float width, height, cell, time, strength, reach, barTop, barHeight, line;
            private readonly Vector2 center;
            private readonly int step;

            internal Picture(Pawn pawn, float time)
            {
                width = UI.screenWidth;
                height = UI.screenHeight;
                cell = UI.CurUICellSize();
                center = pawn.DrawPos.MapToUIPosition().ToNative();
                this.time = time;
                step = (int)(time * Seconds * Rate);
                // Full at first, then settling, never evenly.
                float left = 1f - time;
                strength = left * left * (3f - 2f * left) * (0.75f + (AcmScreenArt.Hash(step, 0, 89) & 255) / 1020f);
                reach = MathF.Max(cell * 2.4f, height * 0.075f);
                barHeight = height * 0.045f;
                barTop = center.Y + (time * 1.15f - 0.1f) * height * 0.55f;
                // Three physical pixels, so lines stay whole at any UI scale.
                line = 3f / Prefs.UIScale;
            }

            /// <summary>How badly a height is hit: most around the wearer and in the tracking bar, a trace everywhere at first.</summary>
            private float Weight(float y)
            {
                float away = (y - center.Y) / reach;
                float bar = (y - barTop) / barHeight;
                float weight = MathF.Exp(-away * away);
                if (bar > 0f && bar < 1f) weight = MathF.Max(weight, 0.55f * MathF.Sin(bar * MathF.PI));
                return MathF.Max(weight, 0.05f * (1f - time * 4f)) * strength;
            }

            /// <summary>Sideways shift of the line at a height.</summary>
            private float Shift(float y, float weight)
            {
                int row = (int)(y / line);
                uint jitter = AcmScreenArt.Hash(row, step, 97), block = AcmScreenArt.Hash(row / 7, step, 101);
                float wave = MathF.Sin(y / height * 23f + step * 1.9f) * 0.03f;
                float shake = ((jitter & 255) / 255f - 0.5f) * 0.012f;
                float tear = (block & 3) == 0 ? ((block >> 2 & 255) / 255f - 0.5f) * 0.24f : 0f;
                return (wave + shake + tear) * weight * width;
            }

            internal void DrawLines()
            {
                int rows = (int)MathF.Ceiling(height / line);
                for (int row = 0; row < rows; row++)
                {
                    float y = row * line, weight = Weight(y);
                    if (weight < 0.02f) continue;
                    float shift = Shift(y, weight);
                    DrawLine(y, shift, Color.white);
                    // What runs out on one side comes in on the other.
                    DrawLine(y, shift > 0f ? shift - width : shift + width, Color.white);
                    float loose = weight * width * 0.007f;
                    if (loose < 0.5f) continue;
                    // Colour fades out with the damage, so the hit part has no visible edge.
                    float tint = MathF.Min(weight * weight * 2f, 1f);
                    DrawLine(y, shift + loose, new Color(1f, 0.12f, 0.2f, 0.42f * tint));
                    DrawLine(y, shift - loose, new Color(0.1f, 0.75f, 1f, 0.36f * tint));
                    // Every other line is weaker, as when only one field of the picture arrives.
                    if ((row + step & 1) == 0) AcmScreenArt.Fill(new Rect(0f, y, width, line), new Color(0f, 0f, 0f, 0.3f * tint));
                }
            }

            private void DrawLine(float y, float shift, Color color)
            {
                GUI.color = color.ToGame();
                GUI.DrawTextureWithTexCoords(new Rect(shift, y, width, line).ToGame(), frozen,
                    new Rect(0f, 1f - (y + line) / height, 1f, line / height).ToGame());
            }

            internal void DrawSnow()
            {
                float wide = MathF.Max(cell * 15f, width * 0.32f), row = line;
                for (float y = center.Y - reach * 1.6f; y < center.Y + reach * 1.6f; y += row)
                {
                    float weight = Weight(y);
                    if (weight > 0.05f) SnowLine(new Rect(center.X - wide * 0.5f + Shift(y, weight), y, wide, row), MathF.Min(weight * 0.9f, 0.8f));
                }
                for (float y = barTop; y < barTop + barHeight; y += row)
                    SnowLine(new Rect(-width * 0.15f, y, width * 1.3f, row), Weight(y) * 1.1f);

                // Dropouts: short bright dashes where the tape gives nothing.
                for (int i = 0; i < 16; i++)
                {
                    uint hash = AcmScreenArt.Hash(i, step, 103);
                    float y = center.Y + ((hash & 255) / 127.5f - 1f) * reach * 1.3f, weight = Weight(y);
                    if (weight < 0.12f) continue;
                    float long_ = cell * (0.3f + (hash >> 8 & 255) / 255f * 1.8f);
                    float x = center.X + ((hash >> 16 & 255) / 127.5f - 1f) * wide * 0.4f;
                    AcmScreenArt.Fill(new Rect(x, MathF.Floor(y / line) * line, long_, line), new Color(0.92f, 0.95f, 0.93f, 0.75f * weight));
                }
            }

            private void SnowLine(Rect rect, float alpha)
            {
                uint hash = AcmScreenArt.Hash((int)(rect.y / line), step, 107);
                AcmScreenArt.Draw(rect, Snow, new Rect(0f, (hash & 255) / 256f, 1f, 1f / SnowSize), new Color(1f, 1f, 1f, alpha));
            }

            /// <summary>The lock that does not hold: corners around the wearer, torn along with the picture.</summary>
            internal void DrawBracket()
            {
                if (time > 0.7f || (AcmScreenArt.Hash(step, 1, 109) & 3) == 0 && step > 1) return;
                float half = MathF.Max(cell * (0.8f + time * 0.5f), 16f), arm = half * 0.5f, thick = 2f;
                var color = new Color(Bracket.r, Bracket.g, Bracket.b, 1f - time);
                for (int side = -1; side <= 1; side += 2)
                    for (int end = -1; end <= 1; end += 2)
                    {
                        float y = center.Y + end * half;
                        float x = center.X + side * half + Shift(y, Weight(y)) * 0.5f;
                        AcmScreenArt.Fill(new Rect(side < 0 ? x : x - arm, y - thick * 0.5f, arm, thick), color);
                        AcmScreenArt.Fill(new Rect(x - thick * 0.5f, end < 0 ? y : y - arm, thick, arm), color);
                    }
            }
        }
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
