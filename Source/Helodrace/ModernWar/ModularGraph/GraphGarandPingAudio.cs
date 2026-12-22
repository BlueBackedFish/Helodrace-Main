using System;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Procedural metallic "ping" of an empty M1 Garand spring-steel en-bloc clip springing out of the receiver.
    /// Synthesized once into 4 slightly pitch-varied AudioClips and played through the game's one-shot sound pipeline.
    /// </summary>
    public static class GraphGarandPingAudio
    {
        private const int SampleRate = 44100;
        private const float Duration = 0.52f;
        private const int Variants = 4;
        private static AudioClip[] clips;
        private static readonly System.Random random = new System.Random();
        private static SoundDef soundDef;

        private static SoundDef Def => soundDef ??= DefDatabase<SoundDef>.GetNamedSilentFail("HDG_GraphGunshot");

        public static void Play(SoundInfo info)
        {
            SoundDef def = Def;
            if (def == null) return;
            EnsureClips();
            GraphGunshotAudio.Play(def, clips[random.Next(Variants)], info);
        }

        private static void EnsureClips()
        {
            if (clips != null) return;
            clips = new AudioClip[Variants];
            for (int v = 0; v < Variants; v++)
            {
                float[] pcm = Synthesize(v);
                AudioClip clip = AudioClip.Create("HDG_GarandPing_" + v, pcm.Length, 1, SampleRate, false);
                clip.SetData(pcm, 0);
                clips[v] = clip;
            }
        }

        private static float[] Synthesize(int variant)
        {
            int n = (int)(SampleRate * Duration);
            float[] pcm = new float[n];
            // Slight pitch spread per clip (spring steel tolerance, +/- 3.5%).
            float pitch = 0.965f + variant * 0.023f;
            // Characteristic inharmonic spring-steel modes of an empty M1 en-bloc clip.
            float[] freqs = { 3180f * pitch, 5740f * pitch, 7920f * pitch, 10850f * pitch };
            float[] amps = { 0.42f, 0.28f, 0.16f, 0.07f };
            float[] decays = { 6.2f, 9.5f, 14.0f, 22.0f };
            var rng = new System.Random(1936 + variant * 97);

            for (int i = 0; i < n; i++)
            {
                float t = (float)i / SampleRate;
                float envAttack = t < 0.0018f ? t / 0.0018f : 1f;
                // Crisp metallic strike transient as the clip clears the receiver bridge.
                float strike = t < 0.006f ? ((float)rng.NextDouble() * 2f - 1f) * 0.35f * MathF.Exp(-t * 480f) : 0f;
                float ring = 0f;
                for (int m = 0; m < freqs.Length; m++)
                {
                    // Subtle frequency shimmer from spinning/vibrating clip walls.
                    float shimmer = 1f + 0.08f * MathF.Sin(2f * MathF.PI * 19f * t + m);
                    ring += amps[m] * shimmer * MathF.Sin(2f * MathF.PI * freqs[m] * t) * MathF.Exp(-t * decays[m]);
                }
                float sample = (strike + ring) * envAttack * 0.55f;
                pcm[i] = Math.Clamp(sample, -0.95f, 0.95f);
            }
            return pcm;
        }
    }
}
