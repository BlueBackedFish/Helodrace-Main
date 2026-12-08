using System;
using System.Collections.Generic;
using System.Globalization;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// The sonic crack of a supersonic bullet. A bullet faster than sound drags a conical
    /// shock that reaches a listener near the trajectory as an N-wave: an almost instant
    /// pressure jump, a linear fall through zero, and an instant return. Its length and
    /// strength follow Whitham's far-field result from bullet diameter, length, Mach number
    /// and miss distance; the ground reflection follows a few milliseconds behind, which
    /// gives the familiar doubled snap. The wave is built at four times the output rate so
    /// the shock fronts stay sharp, smeared only by distance-dependent rise time and air
    /// absorption.
    /// </summary>
    public static class GraphBulletCrack
    {
        public const float SpeedOfSound = 343f;
        private const float AmbientPa = 101325f;
        private const int Oversample = 4;
        public const float Seconds = 0.13f;
        public const int Variants = 3;
        /// <summary>Miss distances (m) the timbre is bucketed into; level falls off with the game's distance model.</summary>
        public static readonly float[] Buckets = { 1.5f, 3f, 6f, 12f, 24f };

        private static readonly Dictionary<string, AudioClip[]> cache = new Dictionary<string, AudioClip[]>();
        private static readonly System.Random random = new System.Random();
        private static SoundDef soundDef;
        public static int Played { get; private set; }

        /// <summary>N-wave duration in seconds (Whitham).</summary>
        public static float Duration(float diameterMm, float lengthMm, float velocity, float missM)
        {
            float mach = velocity / SpeedOfSound;
            if (mach <= 1.0f) return 0f;
            float beta = MathF.Sqrt(mach * mach - 1f);
            float d = diameterMm / 1000f, l = lengthMm / 1000f, r = MathF.Max(0.5f, missM);
            return 1.82f * mach * MathF.Pow(r, 0.25f) * d / (SpeedOfSound * MathF.Pow(beta, 0.75f) * MathF.Pow(l, 0.25f));
        }

        /// <summary>Peak overpressure in pascals (Whitham).</summary>
        public static float Overpressure(float diameterMm, float lengthMm, float velocity, float missM)
        {
            float mach = velocity / SpeedOfSound;
            if (mach <= 1.0f) return 0f;
            float beta = MathF.Sqrt(mach * mach - 1f);
            float d = diameterMm / 1000f, l = lengthMm / 1000f, r = MathF.Max(0.5f, missM);
            return 0.53f * AmbientPa * MathF.Pow(beta, 0.25f) * d / (MathF.Pow(r, 0.75f) * MathF.Pow(l, 0.25f));
        }

        /// <summary>Mono crack at <see cref="GraphGunshotSynth.SampleRate"/>, or null for a subsonic bullet.</summary>
        public static float[] Render(float diameterMm, float lengthMm, float velocity, float missM, int variant)
        {
            float duration = Duration(diameterMm, lengthMm, velocity, missM);
            if (velocity < SpeedOfSound * 1.03f || duration <= 0f) return null;
            int rate = GraphGunshotSynth.SampleRate * Oversample, n = (int)(Seconds * rate);
            var wave = new float[n];
            var noise = new GraphGunshotSynth.Noise(variant * 6007 + 3);
            // Level against a 5.56mm M855 passing at 6 m.
            float level = Overpressure(diameterMm, lengthMm, velocity, missM) / Overpressure(5.7f, 23f, 948f, 6f);
            float r = MathF.Max(0.5f, missM);
            float start = 0.0015f;
            AddNWave(wave, rate, start, duration, 0.98f * level);
            // Brief pressure punch under the shock front so the sonic boom has air weight, not just a thin click.
            int pStart = (int)(start * rate), pLen = (int)(0.016f * rate);
            float punchFreq = 240f * MathF.Pow(5.7f / MathF.Max(4f, diameterMm), 0.35f);
            for (int i = 0; i < pLen && pStart + i < n; i++)
            {
                float t = i / (float)rate;
                float env = MathF.Exp(-t / 0.0045f) * Mathf.Clamp01(t / 0.0003f);
                wave[pStart + i] += 0.22f * level * env * MathF.Sin(2f * MathF.PI * punchFreq * t);
            }
            // Ground reflection: bullet about 1.2 m up, listener about 1.7 m.
            float height = 1.2f * (0.85f + 0.35f * (float)noise.Unit());
            float delay = MathF.Max(0.0004f, 2f * height * 1.7f / r / SpeedOfSound);
            var reflection = new float[n];
            AddNWave(reflection, rate, start + delay, duration * 1.04f, 0.98f * level * 0.58f);
            // The ground absorbs some of the highs.
            OnePole(reflection, rate, 7500f);
            for (int i = 0; i < n; i++) wave[i] += reflection[i];
            // Shock fronts thicken with distance; air absorbs the highest frequencies.
            float rise = 1e-6f + 2e-6f * r;
            OnePole(wave, rate, 1f / (2f * MathF.PI * rise));
            OnePole(wave, rate, 22000f / (1f + r / 60f));
            // Mach-cone supersonic air-rip wake: downward-sweeping turbulent whip trailing the N-wave.
            var wake = new float[n];
            int from = (int)((start + duration) * rate);
            float wakeDecay = 0.011f + 0.0009f * MathF.Min(r, 24f);
            float lpState = 0f, hpState = 0f;
            float hpK = 1f - MathF.Exp(-2f * MathF.PI * 650f / rate);
            for (int i = from; i < n; i++)
            {
                float t = (i - from) / (float)rate;
                float env = MathF.Exp(-t / wakeDecay) * Mathf.Clamp01(t / 0.0004f);
                float sample = noise.Gaussian() * 0.28f * level * env;
                // Sweep cutoff downward from 7.5 kHz to 1.5 kHz as the Mach cone expands past the listener.
                float cutoff = 1500f + 6000f * MathF.Exp(-t / 0.014f);
                float lpK = 1f - MathF.Exp(-2f * MathF.PI * cutoff / rate);
                lpState += lpK * (sample - lpState);
                hpState += hpK * (lpState - hpState);
                wake[i] = lpState - hpState;
            }
            for (int i = 0; i < n; i++) wave[i] += wake[i];

            // Back to the output rate: anti-alias, then average each 4-sample group with clean peak protection.
            OnePole(wave, rate, 21000f);
            var output = new float[n / Oversample];
            for (int i = 0; i < output.Length; i++)
            {
                float sum = 0f;
                for (int k = 0; k < Oversample; k++) sum += wave[i * Oversample + k];
                output[i] = SoftCeiling(sum / Oversample, 0.92f);
            }
            int fade = Math.Min(output.Length, (int)(0.012f * GraphGunshotSynth.SampleRate));
            for (int i = 0; i < fade; i++) output[output.Length - 1 - i] *= i / (float)fade;
            return output;
        }

        private static float SoftCeiling(float x, float ceiling)
        {
            float ax = MathF.Abs(x);
            float knee = ceiling * 0.85f;
            if (ax <= knee) return x;
            float excess = (ax - knee) / (ceiling - knee);
            float shaped = knee + (ceiling - knee) * MathF.Tanh(excess);
            return x >= 0f ? shaped : -shaped;
        }

        private static void AddNWave(float[] buffer, int rate, float start, float duration, float amplitude)
        {
            int a = (int)(start * rate), n = Math.Max(2, (int)(duration * rate));
            for (int i = 0; i <= n && a + i < buffer.Length; i++)
                buffer[a + i] += amplitude * (1f - 2f * i / n);
        }

        private static void OnePole(float[] buffer, int rate, float cutoff)
        {
            float k = 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(cutoff, rate * 0.45f) / rate), y = 0f;
            for (int i = 0; i < buffer.Length; i++) buffer[i] = y += k * (buffer[i] - y);
        }

        public static float Bucket(float missM)
        {
            float best = Buckets[0];
            foreach (float b in Buckets)
                if (MathF.Abs(MathF.Log(b / missM)) < MathF.Abs(MathF.Log(best / missM))) best = b;
            return best;
        }

        /// <summary>Cached crack clip for a bullet and miss distance bucket, or null when subsonic.</summary>
        public static AudioClip Clip(GraphGunshotSettings s, float missM, int variant)
        {
            if (!s.Supersonic) return null;
            float bucket = Bucket(missM);
            string key = string.Format(CultureInfo.InvariantCulture, "{0:0.0}|{1:0}|{2:0}|{3}",
                s.cartridge.CrackDiameter, s.cartridge.bulletLengthMm, s.MuzzleVelocity / 10f, bucket);
            AudioClip[] clips;
            if (!cache.TryGetValue(key, out clips))
            {
                clips = new AudioClip[Variants];
                cache[key] = clips;
            }
            if (clips[variant] == null)
            {
                float[] pcm = Render(s.cartridge.CrackDiameter, s.cartridge.bulletLengthMm, s.MuzzleVelocity, bucket, variant);
                if (pcm == null) return null;
                // The game's one-shot sample takes an AudioClip; this is the only crossing.
                AudioClip clip = AudioClip.Create("HDG_Crack_" + key + "_" + variant, pcm.Length, 1, GraphGunshotSynth.SampleRate, false);
                clip.SetData(pcm, 0);
                clips[variant] = clip;
            }
            return clips[variant];
        }

        /// <summary>
        /// Plays the crack where the trajectory passes closest to the listener (the camera's
        /// ground point), at least two cells past the muzzle, with the timbre of that distance.
        /// </summary>
        public static void PlayAlong(GraphGunshotSettings settings, Vector3 muzzle, Vector3 target, Map map)
        {
            if (!settings.Supersonic || map != Find.CurrentMap) return;
            Vector3 listener = Find.CameraDriver.MapPosition.ToVector3Shifted().ToNative();
            Vector3 path = new Vector3(target.X - muzzle.X, 0f, target.Z - muzzle.Z);
            float length = path.Length();
            if (length < 2.5f) return;
            Vector3 direction = path / length;
            float along = Vector3.Dot(new Vector3(listener.X - muzzle.X, 0f, listener.Z - muzzle.Z), direction);
            along = Mathf.Clamp(along, 2f, length);
            Vector3 point = muzzle + direction * along;
            float miss = MathF.Max(1.5f, new Vector3(listener.X - point.X, 0f, listener.Z - point.Z).Length());
            AudioClip clip = Clip(settings, miss, random.Next(Variants));
            if (clip == null) return;
            IntVec3 cell = new IntVec3((int)MathF.Floor(point.X), 0, (int)MathF.Floor(point.Z));
            if (!cell.InBounds(map)) return;
            soundDef ??= DefDatabase<SoundDef>.GetNamed("HDG_GraphBulletCrack");
            if (GraphGunshotAudio.Play(soundDef, clip, SoundInfo.InMap(new TargetInfo(cell, map)))) Played++;
        }
    }
}
