using System;
using System.Collections.Generic;
using System.Globalization;
using Helodrace.ModernWar.ModularGraph;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Helodrace.Future
{
    /// <summary>
    /// The physical quantities the LRA-7's sound and light are computed from. Lore values come
    /// from the 2nd-generation (single-measurement) LANCE design: one measurement of both
    /// warheads, then coupling down to a small separation R, and a coupled shot near 0.0005c
    /// whose destructive energy keeps growing with flight distance.
    /// </summary>
    public sealed class LanceLra7ShotModel
    {
        public const float SpeedOfLight = 299792458f;
        public const float SpeedOfSound = 343f;
        public const float AmbientPa = 101325f;

        /// <summary>Time from the single measurement to release (the coupling closes R).</summary>
        public float couplingSeconds = 0.036f;
        /// <summary>Separation at release as a fraction of the measured separation.</summary>
        public float finalSeparation = 0.18f;
        public float velocityC = 0.0005f;
        /// <summary>Energy the shot leaves in the air per metre at the muzzle (J/m).</summary>
        public float channelJoulesPerMeter = 40f;
        /// <summary>Energy growth with distance: the projectile's base damage and its gain per cell.</summary>
        public float damageBase = 11f;
        public float damagePerCell = 0.36f;

        public float VelocityMs => velocityC * SpeedOfLight;

        /// <summary>Relative energy of the coupled shot after <paramref name="cells"/> of flight.</summary>
        public float EnergyAt(float cells) => (damageBase + damagePerCell * MathF.Max(0f, cells)) / MathF.Max(0.01f, damageBase);

        /// <summary>
        /// Relaxation radius of the heated channel (Few's line-source model of thunder):
        /// R0 = sqrt(E_l / (pi p0)). It sets both the length and level of each crackle.
        /// </summary>
        public float RelaxationRadius(float cells) => MathF.Sqrt(channelJoulesPerMeter * EnergyAt(cells) / (MathF.PI * AmbientPa));

        public string Key => string.Format(CultureInfo.InvariantCulture, "{0:0.000}|{1:0.00}|{2:0.00000}|{3:0}|{4:0.0}|{5:0.000}",
            couplingSeconds, finalSeparation, velocityC, channelJoulesPerMeter, damageBase, damagePerCell);
    }

    /// <summary>
    /// Synthesizes the LRA-7 shot instead of playing a recording. In order:
    /// the single measurement (one short sensor tick), the coupling (a coil tone whose pitch
    /// follows 1/R and whose level follows the 1/R² thrust as the separation closes), the
    /// release (the stabilizer field collapsing, a low magnetic thump) and the shot's heated
    /// air channel, heard from the shooter as a tearing line of crackles that arrive in order
    /// of distance (each segment a cylindrical N-wave), ending in the impact and a low rumble.
    /// There is no propellant, so no muzzle blast, gas or action noise.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class LanceLra7Synth
    {
        public const int SampleRate = GraphGunshotSynth.SampleRate;
        public const float Seconds = 1.1f;
        /// <summary>Measurement tick, then the coupling starts.</summary>
        public const float MeasureAt = 0.002f, CouplingStart = 0.006f;
        public const int Variants = 3;
        /// <summary>Flight distances (cells) the channel sound is bucketed into.</summary>
        public static readonly float[] Buckets = { 6f, 12f, 24f, 48f };
        /// <summary>The shot is mastered so this distance reaches the vanilla rifle level.</summary>
        public const float ReferenceBucket = 24f;

        private static readonly Dictionary<string, AudioClip[]> cache = new Dictionary<string, AudioClip[]>();
        private static readonly Dictionary<string, float> gains = new Dictionary<string, float>();
        private static readonly System.Random random = new System.Random();
        private static SoundDef soundDef;

        public static int Played { get; private set; }
        public static int Generated { get; private set; }
        public static bool IsCached(string key) => cache.ContainsKey(key);

        public static float ReleaseAt(LanceLra7ShotModel m) => CouplingStart + m.couplingSeconds;

        public static float Bucket(float cells)
        {
            float best = Buckets[0];
            foreach (float b in Buckets)
                if (MathF.Abs(MathF.Log(b / MathF.Max(1f, cells))) < MathF.Abs(MathF.Log(best / MathF.Max(1f, cells)))) best = b;
            return best;
        }

        /// <summary>The finished shot: raw synthesis, then the model's mastering gain and the gunshot limiter.</summary>
        public static float[] Render(LanceLra7ShotModel m, float cells, int variant)
        {
            float[] raw = RenderRaw(m, cells, variant);
            GraphGunshotSynth.Master(raw, MasterGain(m));
            return raw;
        }

        /// <summary>
        /// One gain per model: the reference distance is rendered and the gain searched until
        /// its first 50 ms after release reach the vanilla assault rifle level that the
        /// gunshot synth is mastered to (<see cref="GraphGunshotSynth.ReferenceLoudnessDb"/>).
        /// </summary>
        public static float MasterGain(LanceLra7ShotModel m)
        {
            string key = m.Key;
            if (gains.TryGetValue(key, out float gain)) return gain;
            float[] raw = RenderRaw(m, ReferenceBucket, 0);
            float low = 0.1f, high = 60f;
            for (int step = 0; step < 24; step++)
            {
                float mid = MathF.Sqrt(low * high);
                var trial = (float[])raw.Clone();
                GraphGunshotSynth.Master(trial, mid);
                if (ReleaseLoudnessDb(m, trial) < GraphGunshotSynth.ReferenceLoudnessDb) low = mid; else high = mid;
            }
            gain = MathF.Sqrt(low * high);
            gains[key] = gain;
            return gain;
        }

        /// <summary>RMS of the first 50 ms after release in dBFS: the same window the rifles are measured in.</summary>
        public static float ReleaseLoudnessDb(LanceLra7ShotModel m, float[] pcm)
        {
            int a = (int)(ReleaseAt(m) * SampleRate), n = Math.Min(pcm.Length - a, (int)(0.05f * SampleRate));
            double sum = 0;
            for (int i = 0; i < n; i++) sum += pcm[a + i] * pcm[a + i];
            return 20f * MathF.Log10(MathF.Max(1e-6f, (float)Math.Sqrt(sum / Math.Max(1, n))));
        }

        public static float[] RenderRaw(LanceLra7ShotModel m, float cells, int variant)
        {
            int length = (int)(SampleRate * Seconds);
            var output = new float[length];
            var noise = new GraphGunshotSynth.Noise(variant * 70001 + 29);
            float release = ReleaseAt(m);

            // 1. The single measurement: one short sensor tick.
            int tick0 = (int)(MeasureAt * SampleRate), tickN = (int)(0.0014f * SampleRate);
            for (int i = 0; i < tickN; i++)
            {
                float t = i / (float)SampleRate, w = 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * i / tickN);
                output[tick0 + i] += w * (0.10f * MathF.Sin(2f * MathF.PI * 7200f * t) + 0.04f * MathF.Sin(2f * MathF.PI * 3600f * t));
            }

            // 2. Coupling: R closes from the measured separation to finalSeparation. Pitch follows
            // 1/R and level the 1/R² thrust, so it rises into the release.
            int c0 = (int)(CouplingStart * SampleRate), cN = (int)(m.couplingSeconds * SampleRate);
            float phase = 0f;
            var coil = new float[cN];
            for (int i = 0; i < cN; i++)
            {
                float x = i / (float)cN;
                float r = 1f - (1f - m.finalSeparation) * x;
                float frequency = 900f / r;
                phase += 2f * MathF.PI * frequency / SampleRate;
                float thrust = (m.finalSeparation / r) * (m.finalSeparation / r);
                float attack = Mathf.Clamp01(i / (0.002f * SampleRate));
                float tone = MathF.Sin(phase) + 0.35f * MathF.Sin(2f * phase) + 0.15f * MathF.Sin(3f * phase);
                coil[i] = 0.07f * attack * thrust * (tone + 0.12f * noise.Next());
            }
            for (int i = 0; i < cN && c0 + i < length; i++) output[c0 + i] += coil[i];

            // 3. Release: the stabilizer field collapses.
            AddDampedSine(output, release, 70f, 0.02f, 0.22f);

            // 4. The heated channel: segments along the path, each a cylindrical N-wave arriving
            // in order of distance. Heating along the channel is uneven, so the segment spacing
            // and strength are jittered; a regular spacing would ring as a tone.
            float r0 = m.RelaxationRadius(0f);
            float[][] bands = { new float[length], new float[length], new float[length], new float[length] };
            float[] bandEdges = { 4f, 12f, 30f };
            float[] bandCutoffs = { 16000f, 9000f, 5000f, 3000f };
            float rumbleEnergy = 0f;
            for (float s = 0.3f; s < cells; s += 0.12f + 0.26f * (float)noise.Unit())
            {
                float radius = m.RelaxationRadius(s);
                float distance = MathF.Sqrt(s * s + 0.25f);
                float duration = 2.6f * radius / LanceLra7ShotModel.SpeedOfSound * MathF.Pow(distance / radius, 0.25f);
                float level = (radius / r0) * MathF.Pow(1f / distance, 0.75f) * (0.55f + 0.9f * (float)noise.Unit());
                float arrive = release + distance / LanceLra7ShotModel.SpeedOfSound;
                int band = distance < bandEdges[0] ? 0 : distance < bandEdges[1] ? 1 : distance < bandEdges[2] ? 2 : 3;
                AddNWave(bands[band], arrive, duration, 0.5f * level);
                rumbleEnergy += level;
            }
            // The impact dumps what is left of the shot's energy at the end of the path.
            {
                float radius = m.RelaxationRadius(cells) * 1.8f;
                float distance = MathF.Sqrt(cells * cells + 0.25f);
                int band = distance < bandEdges[0] ? 0 : distance < bandEdges[1] ? 1 : distance < bandEdges[2] ? 2 : 3;
                AddNWave(bands[band], release + distance / LanceLra7ShotModel.SpeedOfSound,
                    2.6f * radius / LanceLra7ShotModel.SpeedOfSound * MathF.Pow(distance / radius, 0.25f), 1.6f * (radius / r0) * MathF.Pow(1f / distance, 0.75f));
            }
            for (int b = 0; b < bands.Length; b++)
            {
                GraphGunshotSynth.LowPass(bands[b], bandCutoffs[b]);
                for (int i = 0; i < length; i++) output[i] += bands[b][i];
            }

            // 5. Rumble: the far channel's low-passed roll, lasting as long as its sound takes to arrive.
            float span = cells / LanceLra7ShotModel.SpeedOfSound;
            var rumble = new float[length];
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate - release;
                if (t < 0f) continue;
                float envelope = Mathf.Clamp01(t / 0.01f) * (t < span ? 1f : MathF.Exp(-(t - span) / 0.22f));
                rumble[i] = noise.Next() * envelope;
            }
            GraphGunshotSynth.LowPass(rumble, 420f);
            GraphGunshotSynth.LowPass(rumble, 300f);
            float rumbleGain = 0.5f * MathF.Sqrt(rumbleEnergy / MathF.Max(1f, cells * 3.8f)) * MathF.Sqrt(m.EnergyAt(cells));
            for (int i = 0; i < length; i++) output[i] += rumble[i] * rumbleGain;

            // 6. Environment: the same low slapback echoes as the rifles.
            var direct = (float[])output.Clone();
            AddEcho(output, direct, release + 0.085f + 0.02f * (float)noise.Unit(), release, 0.14f, 3000f);
            AddEcho(output, direct, release + 0.19f + 0.04f * (float)noise.Unit(), release, 0.08f, 1800f);

            int fade = (int)(0.08f * SampleRate);
            for (int i = 0; i < fade; i++) output[length - 1 - i] *= i / (float)fade;
            return output;
        }

        private static void AddNWave(float[] buffer, float start, float duration, float amplitude)
        {
            // At 48 kHz the shortest crackles are a couple of samples: keep at least two.
            int a = (int)(start * SampleRate), n = Math.Max(2, (int)(duration * SampleRate));
            for (int i = 0; i <= n && a + i < buffer.Length; i++)
                buffer[a + i] += amplitude * (1f - 2f * i / n);
        }

        private static void AddDampedSine(float[] buffer, float start, float frequency, float decay, float amplitude)
        {
            int a = (int)(start * SampleRate);
            for (int i = 0; a + i < buffer.Length && i < SampleRate / 4; i++)
            {
                float t = i / (float)SampleRate;
                buffer[a + i] += amplitude * MathF.Exp(-t / decay) * Mathf.Clamp01(t / 0.0015f) * MathF.Sin(2f * MathF.PI * frequency * t);
            }
        }

        /// <summary>Echo of everything after <paramref name="from"/> (the measurement and coupling stay in the gun).</summary>
        private static void AddEcho(float[] buffer, float[] source, float at, float from, float gain, float cutoff)
        {
            var copy = new float[source.Length];
            int a = (int)(from * SampleRate);
            Array.Copy(source, a, copy, 0, source.Length - a);
            GraphGunshotSynth.LowPass(copy, cutoff);
            int offset = (int)(at * SampleRate);
            for (int i = 0; i + offset < buffer.Length; i++) buffer[i + offset] += copy[i] * gain;
        }

        // ---------------------------------------------------------------- playback

        /// <summary>The clip of one variant for a flight distance; synthesized on first use, then cached.</summary>
        public static AudioClip Clip(LanceLra7ShotModel m, float cells, int variant)
        {
            float bucket = Bucket(cells);
            string key = CacheKey(m, bucket);
            if (!cache.TryGetValue(key, out AudioClip[] clips))
            {
                clips = new AudioClip[Variants];
                cache[key] = clips;
            }
            if (clips[variant] == null)
            {
                float[] pcm = Render(m, bucket, variant);
                // The game's one-shot sample takes an AudioClip; this is the only crossing.
                AudioClip clip = AudioClip.Create("HD_LanceLra7_" + key + "_" + variant, pcm.Length, 1, SampleRate, false);
                clip.SetData(pcm, 0);
                clips[variant] = clip;
                Generated++;
            }
            return clips[variant];
        }

        public static string CacheKey(LanceLra7ShotModel m, float bucket) => m.Key + "|" + bucket.ToString("0", CultureInfo.InvariantCulture);

        /// <summary>Plays one shot at the shooter through the game's one-shot pipeline.</summary>
        public static void Play(LanceLra7ShotModel m, float cells, TargetInfo at)
        {
            soundDef ??= DefDatabase<SoundDef>.GetNamed("HD_LanceLra7Shot");
            if (GraphGunshotAudio.Play(soundDef, Clip(m, cells, random.Next(Variants)), SoundInfo.InMap(at))) Played++;
        }
    }
}
