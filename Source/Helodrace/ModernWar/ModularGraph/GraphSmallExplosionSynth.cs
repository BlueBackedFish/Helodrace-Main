using System;
using System.Collections.Generic;
using System.Globalization;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Physical parameters of a small-caliber high-explosive bullet or autocannon shell detonation
    /// (e.g. 7.62mm HE, 12.7mm Mk 211 Raufoss HEIAP, 20mm M56 HEI).
    /// </summary>
    public sealed class GraphSmallExplosionSettings
    {
        /// <summary>High-explosive filler mass in grams of TNT equivalent (~1.2 g for 12.7mm Mk 211, ~11 g for 20mm M56).</summary>
        public float chargeGrams = 1.2f;
        /// <summary>Projectile caliber in mm; sets casing shatter pitch and blast body depth.</summary>
        public float caliberMm = 12.7f;
        /// <summary>Incendiary composition (zirconium / thermite): adds a brief post-detonation spark crackle.</summary>
        public bool incendiary = true;

        public string Key => string.Format(CultureInfo.InvariantCulture,
            "{0:0.00}|{1:0.0}|{2}", chargeGrams, caliberMm, incendiary);
    }

    /// <summary>
    /// Attaches a synthesized small-caliber HE/HEI detonation report to a bullet or autocannon shell.
    /// At startup any vanilla <c>soundExplode</c> on the projectile is cleared so the synthesized snap-bang
    /// replaces oversized bomb recordings.
    /// </summary>
    public sealed class ProceduralSmallExplosionExtension : DefModExtension
    {
        public float chargeGrams = 1.2f;
        public float caliberMm = 12.7f;
        public bool incendiary = true;

        private GraphSmallExplosionSettings settings;
        private string key;

        public GraphSmallExplosionSettings Settings => settings ??= new GraphSmallExplosionSettings
        {
            chargeGrams = chargeGrams,
            caliberMm = caliberMm,
            incendiary = incendiary,
        };

        public string Key => key ??= Settings.Key;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (chargeGrams <= 0f || caliberMm <= 0f)
                yield return "procedural small explosion needs positive chargeGrams and caliberMm";
        }
    }

    /// <summary>
    /// Synthesizes a small rifle- or autocannon-caliber high-explosive detonation. Unlike a large bomb
    /// or hand grenade, a gram-scale RDX/PETN filler produces an ultra-fast, dry, violent supersonic
    /// crack-pop: a steep Friedlander shock front, razor-sharp brisance air-shatter, a tight localized
    /// pressure pop, staggered micro-fragmentation ticks, optional incendiary spark crackle, and a
    /// brief outdoor reflection tail. Output is mono PCM at <see cref="GraphGunshotSynth.SampleRate"/>.
    /// </summary>
    public static class GraphSmallExplosionSynth
    {
        public const int SampleRate = GraphGunshotSynth.SampleRate;
        /// <summary>Reference early RMS loudness (dBFS) for a 1.2 g 12.7mm Mk 211 HEIAP detonation.</summary>
        public const float ReferenceLoudnessDb = -11.4f;
        private static float? masterGain;

        public static float DurationSeconds(GraphSmallExplosionSettings s)
        {
            float charge = MathF.Max(0.2f, s.chargeGrams);
            return Mathf.Clamp(0.42f + 0.16f * MathF.Log10(MathF.Max(1f, charge * 2f)), 0.42f, 0.95f);
        }

        public static float MasterGain
        {
            get
            {
                if (masterGain != null) return masterGain.Value;
                var reference = new GraphSmallExplosionSettings { chargeGrams = 1.2f, caliberMm = 12.7f, incendiary = true };
                float[] raw = RenderRaw(reference, 0);
                float low = 0.5f, high = 40f;
                for (int step = 0; step < 24; step++)
                {
                    float mid = MathF.Sqrt(low * high);
                    var trial = (float[])raw.Clone();
                    GraphGunshotSynth.Master(trial, mid);
                    if (EarlyLoudnessDb(trial) < ReferenceLoudnessDb) low = mid; else high = mid;
                }
                masterGain = MathF.Sqrt(low * high);
                return masterGain.Value;
            }
        }

        /// <summary>RMS of the first 35 ms in dBFS (the main detonation crack and pop).</summary>
        public static float EarlyLoudnessDb(float[] pcm)
        {
            int n = Math.Min(pcm.Length, (int)(0.035f * SampleRate));
            double sum = 0;
            for (int i = 0; i < n; i++) sum += pcm[i] * pcm[i];
            return 20f * MathF.Log10(MathF.Max(1e-6f, (float)Math.Sqrt(sum / n)));
        }

        public static float[] Render(GraphSmallExplosionSettings s, int variant)
        {
            float[] raw = RenderRaw(s, variant);
            GraphGunshotSynth.Master(raw, MasterGain);
            return raw;
        }

        public static float[] RenderRaw(GraphSmallExplosionSettings s, int variant)
        {
            float duration = DurationSeconds(s);
            int length = (int)(SampleRate * duration);
            var output = new float[length];
            var noise = new GraphGunshotSynth.Noise(variant * 73856093 + 53);

            float charge = MathF.Max(0.2f, s.chargeGrams);
            float caliber = MathF.Max(5f, s.caliberMm);
            // Hopkinson-Cranz cube-root scaling relative to 1.2 g (12.7mm Mk 211).
            float scale = MathF.Pow(charge / 1.2f, 1f / 3f);
            float drive = scale <= 1.8f ? scale : 1.8f + 1.15f * MathF.Log(1f + (scale - 1.8f) * 0.75f);
            float tone = MathF.Max(0.35f, MathF.Pow(12.7f / Mathf.Clamp(caliber, 5.5f, 40f), 0.55f));

            // 1. Ultra-steep high-brisance Friedlander detonation shock front (~8 km/s RDX detonation).
            float positive = MathF.Min(0.0022f, 0.00018f * scale);
            var pulse = new float[length];
            GraphGunshotSynth.AddFriedlander(pulse, 0.0003f, positive, drive * 1.45f);
            GraphGunshotSynth.Mix(output, pulse, 1f);

            // 2. Razor-sharp supersonic air-shatter crack (2-15 kHz): the unmistakable dry HE snap.
            int crackLen = Math.Min(length, (int)((0.012f + 0.014f * scale) * SampleRate));
            var crack = new float[crackLen];
            float fastTau = 0.0014f * MathF.Pow(scale, 0.75f);
            float midTau = 0.0052f * MathF.Pow(scale, 0.85f);
            for (int i = 0; i < crackLen; i++)
            {
                float t = i / (float)SampleRate - 0.0003f;
                if (t < 0f) continue;
                float env = (MathF.Exp(-t / fastTau) + 0.38f * MathF.Exp(-t / midTau)) * Mathf.Clamp01(t / 0.00008f);
                crack[i] = noise.Gaussian() * env;
            }
            GraphGunshotSynth.HighPass(crack, MathF.Max(950f, 2300f * tone));
            GraphGunshotSynth.LowPass(crack, 15000f);
            for (int i = 0; i < crackLen; i++) output[i] += crack[i] * drive * 1.85f * MathF.Pow(tone, 0.35f);

            // 3. Tight localized blast pop & concussive pressure punch (non-boomy, non-ringing).
            float bodyDecay = 0.010f * MathF.Pow(scale, 0.85f);
            float bodyHigh = MathF.Min(12000f, 5800f * tone);
            float bodyLow = MathF.Max(220f, 950f * tone);
            float hpBodyHz = MathF.Max(65f, 190f * tone);
            float hpBodyK = 1f - MathF.Exp(-2f * MathF.PI * hpBodyHz / SampleRate);
            float lp1 = 0f, lp2 = 0f, hpBody = 0f;
            int bodyLen = Math.Min(length, (int)((bodyDecay * 7f + 0.02f) * SampleRate));
            for (int i = 0; i < bodyLen; i++)
            {
                float t = i / (float)SampleRate - 0.0003f;
                if (t < 0f) continue;
                float raw = noise.Gaussian() * drive * 0.92f * MathF.Exp(-t / bodyDecay);
                float cutoff = bodyLow + (bodyHigh - bodyLow) * MathF.Exp(-t / (0.014f * scale));
                float k = 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(cutoff, SampleRate * 0.45f) / SampleRate);
                lp1 += k * (raw - lp1);
                lp2 += k * (lp1 - lp2);
                hpBody += hpBodyK * (lp2 - hpBody);
                output[i] += lp2 - hpBody;
            }
            // Clean broadband localized pressure pop (no pre-limiter waveshaper distortion).
            float popDecay = 0.012f * MathF.Pow(scale, 0.85f);
            int popLen = Math.Min(length, (int)((popDecay * 6f + 0.02f) * SampleRate));
            float pLp1 = 0f, pLp2 = 0f, pHp = 0f;
            float pLpK = 1f - MathF.Exp(-2f * MathF.PI * MathF.Max(140f, 380f * tone) / SampleRate);
            float pHpK = 1f - MathF.Exp(-2f * MathF.PI * 45f / SampleRate);
            for (int i = 0; i < popLen; i++)
            {
                float t = i / (float)SampleRate - 0.0003f;
                if (t < 0f) continue;
                float raw = noise.Gaussian() * drive * 0.65f * MathF.Exp(-t / popDecay) * Mathf.Clamp01(t / 0.0006f);
                pLp1 += pLpK * (raw - pLp1);
                pLp2 += pLpK * (pLp1 - pLp2);
                pHp += pHpK * (pLp2 - pHp);
                output[i] += pLp2 - pHp;
            }

            // 4. High-velocity micro-fragmentation & bullet-jacket shatter ticks / mini-whips.
            int fragCount = 5 + (int)MathF.Min(4f, scale * 1.5f);
            for (int f = 0; f < fragCount; f++)
            {
                float at = 0.0022f + (0.004f + 0.032f * (float)noise.Unit()) * MathF.Min(1.6f, scale);
                float centre = (3200f + 4600f * (float)noise.Unit()) * MathF.Pow(tone, 0.45f);
                float decay = 0.0012f + 0.0018f * (float)noise.Unit();
                float amp = drive * (0.08f + 0.11f * (float)noise.Unit());
                GraphGunshotSynth.AddImpact(output, at, amp, MathF.Min(11000f, centre), decay, noise);
            }

            // 5. Optional incendiary zirconium / thermite flash crackle (Mk 211 Raufoss, 20mm HEI).
            if (s.incendiary)
            {
                int sparkStart = (int)(0.010f * SampleRate);
                int sparkEnd = Math.Min(length, (int)((0.11f + 0.045f * MathF.Min(scale, 2.5f)) * SampleRate));
                var sparks = new float[length];
                for (int i = sparkStart; i < sparkEnd; i++)
                {
                    float t = (i - sparkStart) / (float)SampleRate;
                    float env = MathF.Exp(-t / (0.038f * MathF.Min(1.8f, scale)));
                    // Sparse micro-pops rather than continuous white noise.
                    if (noise.Unit() < 0.035)
                        sparks[i] = noise.Gaussian() * env * MathF.Min(1.35f, drive) * 0.42f;
                }
                GraphGunshotSynth.BandPass(sparks, MathF.Max(3600f, 6800f * tone), 0.9f);
                GraphGunshotSynth.Mix(output, sparks, 0.65f);
            }

            // 6. Smooth diffused outdoor reverb tail (no discrete slap-back delay taps).
            var direct = (float[])output.Clone();
            float rt60 = 0.28f + 0.14f * MathF.Min(drive, 2.5f);
            GraphGunshotSynth.AddOutdoorReverb(output, direct, rt60, MathF.Max(1100f, 3400f * tone), MathF.Max(120f, 260f * tone), 0.24f);

            GraphGunshotSynth.FadeOut(output, 0.055f);
            return output;
        }
    }

    /// <summary>
    /// Caches and plays synthesized small-caliber HE detonation clips through RimWorld's one-shot
    /// pipeline, sharing the same background synthesis bank as <see cref="GraphGunshotAudio"/>.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class GraphSmallExplosionAudio
    {
        public const int Variants = 4;

        private static readonly GraphSoundBank bank = new GraphSoundBank("HDG_SmallExplosion", Variants);
        private static readonly System.Random random = new System.Random();
        private static SoundDef soundDef;

        public static int CachedSettings => bank.Settings;
        public static int Generated => bank.Generated;
        public static int Played { get; private set; }

        private static SoundDef Def => soundDef ??= DefDatabase<SoundDef>.GetNamedSilentFail("HDG_GraphSmallExplosion")
            ?? DefDatabase<SoundDef>.GetNamed("HDG_GraphGunshot");

        static GraphSmallExplosionAudio()
        {
            _ = GraphSmallExplosionSynth.MasterGain;
            // Silence vanilla explosion recordings on projectiles handled by the procedural HE synth.
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (def.projectile == null || !def.HasModExtension<ProceduralSmallExplosionExtension>()) continue;
                def.projectile.soundExplode = null;
            }
        }

        private static GraphSoundBank.Entry Entry(GraphSmallExplosionSettings settings, string key)
            => bank.For(key, variant => GraphSmallExplosionSynth.Render(settings, variant));

        public static AudioClip Clip(GraphSmallExplosionSettings settings, string key, int variant)
            => bank.Clip(Entry(settings, key), variant);

        public static void Prepare(GraphSmallExplosionSettings settings, string key)
            => bank.Prepare(Entry(settings, key));

        public static void Play(GraphSmallExplosionSettings settings, string key, SoundInfo info)
        {
            if (GraphGunshotAudio.PlayWhenReady(bank, Entry(settings, key), random.Next(Variants), Def, info))
                Played++;
        }

        /// <summary>Convenience helper for projectiles carrying <see cref="ProceduralSmallExplosionExtension"/>.</summary>
        public static void TryPlayFor(ThingDef projectileDef, IntVec3 cell, Map map)
        {
            if (projectileDef == null || map == null || !cell.InBounds(map)) return;
            ProceduralSmallExplosionExtension ext = projectileDef.GetModExtension<ProceduralSmallExplosionExtension>();
            if (ext == null) return;
            Play(ext.Settings, ext.Key, SoundInfo.InMap(new TargetInfo(cell, map)));
        }
    }
}
