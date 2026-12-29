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

        private static readonly GraphSoundBank bank = new GraphSoundBank("HDG_Crack", Variants);
        private static readonly System.Random random = new System.Random();
        private static SoundDef soundDef;
        private static SoundDef heavySoundDef;
        public static int Played { get; private set; }

        /// <summary>
        /// Clip length scales from 0.13 s for rifle bullets to ~0.22 s for 12.7mm and up to 0.46 s
        /// for tank shells so heavy Mach-cone wakes decay naturally.
        /// </summary>
        public static float DurationSeconds(float diameterMm, float velocity)
        {
            float caliberFactor = Mathf.Clamp01(MathF.Log(MathF.Max(1f, diameterMm / 6.5f)) / MathF.Log(120f / 6.5f));
            float machExtra = MathF.Max(0f, velocity / SpeedOfSound - 2.5f) * 0.025f;
            return Mathf.Clamp(Seconds + 0.30f * caliberFactor + machExtra, Seconds, 0.48f);
        }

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
            float clipSeconds = DurationSeconds(diameterMm, velocity);
            int rate = GraphGunshotSynth.SampleRate * Oversample, n = (int)(clipSeconds * rate);
            var wave = new float[n];
            var noise = new GraphGunshotSynth.Noise(variant * 6007 + 3);
            // 0 for 5.56mm, ~0.23 for 12.7mm (.50 BMG), ~0.39 for 20mm, ~0.95-1.0 for 105-120mm tank shells.
            float caliberFactor = Mathf.Clamp01(MathF.Log(MathF.Max(1f, diameterMm / 6.5f)) / MathF.Log(120f / 6.5f));
            // Level against a 5.56mm M855 passing at 6 m, smoothly compressed so heavy calibers
            // stay punchy without turning the N-wave into a flat square pulse.
            float rawLevel = Overpressure(diameterMm, lengthMm, velocity, missM) / Overpressure(5.7f, 23f, 948f, 6f);
            float level = rawLevel <= 1.2f ? rawLevel : 1.2f + 0.65f * MathF.Log(1f + (rawLevel - 1.2f));
            float nWaveAmp = (0.72f + 0.18f * caliberFactor) * MathF.Min(level, 1.30f + 0.25f * caliberFactor);
            float r = MathF.Max(0.5f, missM);
            float start = 0.0012f;
            AddNWave(wave, rate, start, duration, nWaveAmp);
            // Crisp supersonic whip-crack transient right on the shock front ("짝!") — balanced against N-wave so normalization stays loud & clean.
            float crackAmp = (1.65f + 0.40f * caliberFactor) * MathF.Min(level, 1.55f);
            AddWhipCrack(wave, rate, start, 0.0028f + 0.0032f * caliberFactor, crackAmp, diameterMm, noise);

            // Shock-front air slap: tight broadband impulse (no tonal/808 sine sweep).
            AddAirSlap(wave, rate, start, 0.0035f + 0.014f * caliberFactor, (0.28f + 0.36f * caliberFactor) * MathF.Min(level, 1.85f), diameterMm, noise);

            // Ground reflection: distinct doubled crack ("짝-짝!") 3-9 ms behind the primary shock.
            float height = 1.4f * (0.88f + 0.28f * (float)noise.Unit());
            float delay = Mathf.Clamp(2f * height * 1.7f / r / SpeedOfSound, 0.0032f, 0.0095f);
            var reflection = new float[n];
            AddNWave(reflection, rate, start + delay, duration * 1.04f, nWaveAmp * 0.80f);
            AddWhipCrack(reflection, rate, start + delay, 0.0022f + 0.0028f * caliberFactor, crackAmp * 0.85f, diameterMm, noise);
            AddAirSlap(reflection, rate, start + delay, 0.0035f + 0.014f * caliberFactor, (0.16f + 0.22f * caliberFactor) * MathF.Min(level, 1.85f), diameterMm, noise);
            // Ground absorbs only the very top air so the second crack stays razor-sharp ("짝짝").
            OnePole(reflection, rate, MathF.Max(4200f, 12500f * (1f - 0.40f * caliberFactor)));
            for (int i = 0; i < n; i++) wave[i] += reflection[i];

            // Shock fronts thicken with distance; air absorbs the highest frequencies.
            float rise = 0.6e-6f + 1.3e-6f * r;
            OnePole(wave, rate, 1f / (2f * MathF.PI * rise));
            OnePole(wave, rate, 22000f / (1f + r / 85f));

            // Tight Mach-cone air-rip wake (short & clean, no prolonged sandy hiss).
            var wake = new float[n];
            int from = (int)((start + duration) * rate);
            float wakeDecay = (0.0065f + 0.00045f * MathF.Min(r, 24f)) * (1f + 3.0f * caliberFactor);
            float wakeHpHz = MathF.Max(80f, 520f * MathF.Pow(5.7f / MathF.Max(5.7f, diameterMm), 0.68f));
            float wakeHighHz = MathF.Max(3000f, 6200f * MathF.Pow(5.7f / MathF.Max(5.7f, diameterMm), 0.28f));
            float wakeLowHz = MathF.Max(260f, 1200f * MathF.Pow(5.7f / MathF.Max(5.7f, diameterMm), 0.55f));
            float wakeSweep = 0.0075f + 0.028f * caliberFactor;
            float wakeGain = (0.22f + 0.16f * caliberFactor) * MathF.Min(level, 1.95f);
            float lpState = 0f, hpState = 0f;
            float hpK = 1f - MathF.Exp(-2f * MathF.PI * wakeHpHz / rate);
            for (int i = from; i < n; i++)
            {
                float t = (i - from) / (float)rate;
                float env = MathF.Exp(-t / wakeDecay) * Mathf.Clamp01(t / (0.0002f + 0.0007f * caliberFactor));
                float sample = noise.Gaussian() * wakeGain * env;
                float cutoff = wakeLowHz + wakeHighHz * MathF.Exp(-t / wakeSweep);
                float lpK = 1f - MathF.Exp(-2f * MathF.PI * cutoff / rate);
                lpState += lpK * (sample - lpState);
                hpState += hpK * (lpState - hpState);
                wake[i] = lpState - hpState;
            }
            for (int i = 0; i < n; i++) wave[i] += wake[i];

            // Back to the output rate: anti-alias, downsample, and normalize cleanly to -1.2 dBFS
            // (zero harsh per-sample clipping/fuzz while keeping both cracks loud and crisp).
            OnePole(wave, rate, 21000f);
            var output = new float[n / Oversample];
            float peak = 0f;
            for (int i = 0; i < output.Length; i++)
            {
                float sum = 0f;
                for (int k = 0; k < Oversample; k++) sum += wave[i * Oversample + k];
                float v = sum / Oversample;
                output[i] = v;
                float av = MathF.Abs(v);
                if (av > peak) peak = av;
            }
            float targetPeak = MathF.Min(0.89f, 0.72f + 0.16f * MathF.Min(level, 1.15f));
            float scaleOut = peak > 1e-5f ? MathF.Min(2.4f, targetPeak / peak) : 1f;
            for (int i = 0; i < output.Length; i++) output[i] *= scaleOut;
            int fade = Math.Min(output.Length, (int)((0.010f + 0.020f * caliberFactor) * GraphGunshotSynth.SampleRate));
            for (int i = 0; i < fade; i++) output[output.Length - 1 - i] *= i / (float)fade;
            return output;
        }

        /// <summary>Ultra-short, razor-sharp supersonic whip-crack burst locked to an N-wave shock front.</summary>
        private static void AddWhipCrack(float[] buffer, int rate, float start, float decay, float amplitude, float diameterMm, GraphGunshotSynth.Noise noise)
        {
            int a = (int)(start * rate), len = (int)(decay * 6.5f * rate);
            float lp = 0f, hp = 0f;
            float hpHz = MathF.Max(550f, 1800f * MathF.Pow(5.7f / MathF.Max(5.7f, diameterMm), 0.50f));
            float lpHz = MathF.Max(4800f, 14500f * MathF.Pow(5.7f / MathF.Max(5.7f, diameterMm), 0.28f));
            float hpK = 1f - MathF.Exp(-2f * MathF.PI * hpHz / rate);
            float lpK = 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(lpHz, rate * 0.45f) / rate);
            for (int i = 0; i < len && a + i < buffer.Length; i++)
            {
                float t = i / (float)rate;
                float env = MathF.Exp(-t / decay) * Mathf.Clamp01(t / 0.00005f);
                float x = noise.Gaussian() * env;
                lp += lpK * (x - lp);
                hp += hpK * (lp - hp);
                buffer[a + i] += (lp - hp) * amplitude;
            }
        }

        /// <summary>Non-tonal broadband low-mid air slap behind the shock front (no synth/808 pitch sweep).</summary>
        private static void AddAirSlap(float[] buffer, int rate, float start, float decay, float amplitude, float diameterMm, GraphGunshotSynth.Noise noise)
        {
            int a = (int)(start * rate), len = (int)(MathF.Min(0.12f, decay * 5.5f) * rate);
            float lp1 = 0f, lp2 = 0f, hp = 0f;
            float lpHz = MathF.Max(140f, 520f * MathF.Pow(5.7f / MathF.Max(5.7f, diameterMm), 0.45f));
            float lpK = 1f - MathF.Exp(-2f * MathF.PI * lpHz / rate);
            float hpK = 1f - MathF.Exp(-2f * MathF.PI * 35f / rate);
            for (int i = 0; i < len && a + i < buffer.Length; i++)
            {
                float t = i / (float)rate;
                float env = MathF.Exp(-t / decay) * Mathf.Clamp01(t / 0.00025f);
                float x = noise.Gaussian() * env;
                lp1 += lpK * (x - lp1);
                lp2 += lpK * (lp1 - lp2);
                hp += hpK * (lp2 - hp);
                buffer[a + i] += (lp2 - hp) * amplitude * 1.8f;
            }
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
            => s.Supersonic ? bank.Clip(Entry(s, missM), variant) : null;

        private static GraphSoundBank.Entry Entry(GraphGunshotSettings s, float missM)
        {
            float bucket = Bucket(missM), diameter = s.cartridge.CrackDiameter, length = s.cartridge.bulletLengthMm, velocity = s.MuzzleVelocity;
            string key = string.Format(CultureInfo.InvariantCulture, "{0:0.0}|{1:0}|{2:0}|{3}", diameter, length, velocity / 10f, bucket);
            return bank.For(key, variant => Render(diameter, length, velocity, bucket, variant));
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
            IntVec3 cell = new IntVec3((int)MathF.Floor(point.X), 0, (int)MathF.Floor(point.Z));
            if (!cell.InBounds(map)) return;
            soundDef ??= DefDatabase<SoundDef>.GetNamed("HDG_GraphBulletCrack");
            SoundDef def = settings.cartridge.CrackDiameter >= 25f
                ? (heavySoundDef ??= DefDatabase<SoundDef>.GetNamedSilentFail("HDG_GraphCannonCrack") ?? soundDef)
                : soundDef;
            if (GraphGunshotAudio.PlayWhenReady(bank, Entry(settings, miss), random.Next(Variants), def, SoundInfo.InMap(new TargetInfo(cell, map)))) Played++;
        }
    }
}
