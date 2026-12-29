using System;
using System.Collections.Generic;
using System.Globalization;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>The round a rifle fires, as far as flash and report are concerned.</summary>
    public sealed class GraphCartridge
    {
        /// <summary>Bore diameter; wider bores give a deeper report.</summary>
        public float boreMm = 5.56f;
        /// <summary>Muzzle energy relative to 5.56mm from a 20-inch barrel.</summary>
        public float energy = 1f;
        /// <summary>Bullet velocity from a 20-inch barrel, m/s (M855 about 948).</summary>
        public float velocityMs = 948f;
        /// <summary>Bullet length; with diameter and Mach number it sets the crack's shape.</summary>
        public float bulletLengthMm = 23f;
        /// <summary>Diameter of what flies downrange when it differs from the bore (shot pellets); 0 = bore.</summary>
        public float crackDiameterMm;
        /// <summary>Black powder: a dense white cloud of smoke follows every shot.</summary>
        public bool blackPowder;

        /// <summary>Diameter that drags the shock wave of the crack.</summary>
        public float CrackDiameter => crackDiameterMm > 0f ? crackDiameterMm : boreMm;

        /// <summary>Velocity from a given barrel (about 0.18 power of length for rifle powders).</summary>
        public float VelocityAt(float barrelInches) => velocityMs * BarrelFactor(barrelInches);

        /// <summary>Velocity from a barrel relative to a 20-inch one.</summary>
        public static float BarrelFactor(float barrelInches) => MathF.Pow(Mathf.Clamp(barrelInches, 5f, 300f) / 20f, 0.18f);
    }

    /// <summary>Everything the synthesized report depends on, read from the installed parts.</summary>
    public sealed class GraphGunshotSettings
    {
        public float barrelInches = 20f;
        public GraphCartridge cartridge = new GraphCartridge();
        public GraphMuzzleDevice device = GraphMuzzleDevice.Bare;
        /// <summary>Gas balance (0 = no gas system, manual action).</summary>
        public float gasBalance = 1f;
        public float roundsPerMinute = 800f;

        /// <summary>Barrel length in bore diameters (L/D). A 20-inch 5.56mm rifle is ~91 calibers; a 120mm L/44 tank gun is 44.</summary>
        public float BarrelCalibers => barrelInches * 25.4f / MathF.Max(4f, cartridge.boreMm);

        /// <summary>
        /// Blast pressure relative to an unsuppressed 20-inch 5.56mm rifle: below 5.56mm energy
        /// scales linearly so pistols stay quieter; above 5.56mm overpressure follows Hopkinson-Cranz
        /// cube-root scaling so .50 BMG, autocannons and tank guns stay physically proportioned.
        /// Shorter barrels in calibers (more gas still burning at the muzzle) are louder; devices
        /// add or remove decibels.
        /// </summary>
        public float Blast
        {
            get
            {
                float energyScale = cartridge.energy <= 1f ? cartridge.energy : MathF.Pow(cartridge.energy, 1f / 3f);
                float barrelScale = MathF.Pow(91.37f / Mathf.Clamp(BarrelCalibers, 25f, 120f), 0.40f);
                return energyScale * barrelScale * MathF.Pow(10f, device.blastGainDb / 20f);
            }
        }

        public float MuzzleVelocity => cartridge.VelocityAt(barrelInches);

        /// <summary>A bullet faster than sound drags a shock wave: the crack. No suppressor removes it.</summary>
        public bool Supersonic => MuzzleVelocity > GraphBulletCrack.SpeedOfSound * 1.03f;

        /// <summary>Autocannons and tank/artillery guns whose report carries across the whole map.</summary>
        public bool IsHeavyCannon => cartridge.boreMm >= 25f || cartridge.energy >= 45f;

        /// <summary>Report depth: wide bores (up through 155mm artillery) and short barrels thump lower.</summary>
        public float LowFrequency => MathF.Max(26f,
            120f * MathF.Pow(5.56f / Mathf.Clamp(cartridge.boreMm, 4f, 200f), 0.55f)
            * MathF.Pow(Mathf.Clamp(BarrelCalibers, 25f, 120f) / 91.37f, 0.15f));

        public string Key => string.Format(CultureInfo.InvariantCulture,
            "{0:0.0}|{1:0.0}|{2:0.00}|{3:0}|{4:0.0}|{5}|{6}|{7:0.0}|{8:0}",
            barrelInches, cartridge.boreMm, cartridge.energy, MuzzleVelocity / 10f,
            device.blastGainDb, device.baffled, device.brake, gasBalance, roundsPerMinute / 25f);

        public static GraphGunshotSettings From(CompGraphModularWeapon comp)
        {
            // The loaded bullet adjusts the factory cartridge; conversion parts replace it outright.
            var settings = new GraphGunshotSettings
            {
                cartridge = GraphAmmo.Adjust(comp.Frame?.cartridge ?? new GraphCartridge(), comp.Frame?.defaultAmmo, comp.Ammo),
            };
            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                if (node.def.barrelLengthInches > 0f) settings.barrelInches = node.def.barrelLengthInches;
                // Conversion parts (barrels, uppers, kits) carry their own cartridge.
                if (node.def.cartridge != null) settings.cartridge = node.def.cartridge;
            }
            settings.device = comp.Assembly.MuzzleDevice ?? GraphMuzzleDevice.Bare;
            GraphWeaponPerformance stats = comp.Performance;
            settings.gasBalance = stats != null && stats.HasGas ? stats.GasBalance : 0f;
            if (stats != null && stats.RoundsPerMinute > 0f) settings.roundsPerMinute = stats.RoundsPerMinute;
            return settings;
        }
    }

    /// <summary>
    /// Synthesizes a rifle report from its settings instead of playing a recording. A shot is
    /// built from physical events: the bullet's shock leaving the muzzle (the full crack is
    /// played along the trajectory by <see cref="GraphBulletCrack"/>), the muzzle blast (a sharp
    /// Friedlander pulse, a bright noise burst and a short thump), gas hiss through a
    /// suppressor's baffles, the bolt carrier hitting the buffer and the bolt locking, and the
    /// outdoor echo and tail. Output is mono PCM.
    /// </summary>
    public static class GraphGunshotSynth
    {
        public const int SampleRate = 48000;
        public const float Seconds = 1.1f;

        /// <summary>
        /// Clip length scales up from 1.1 s for small arms to ~1.5 s for 12.7mm and up to 3.2 s
        /// for tank and artillery cannons so deep outdoor thunder decays naturally.
        /// </summary>
        public static float DurationSeconds(GraphGunshotSettings s)
        {
            float extraEnergy = MathF.Max(0f, s.cartridge.energy - 1.8f);
            float extraBore = MathF.Max(0f, s.cartridge.boreMm - 10f);
            float sec = Seconds + 0.24f * MathF.Log(1f + extraEnergy * 0.55f) + 0.008f * extraBore;
            if (s.device.baffled) sec = MathF.Min(sec, 1.35f);
            return Mathf.Clamp(sec, Seconds, 3.2f);
        }

        /// <summary>
        /// Loudness of the vanilla assault rifle shot over its first 50 ms (RMS dBFS, measured in
        /// the 1.7 game from Shot_AssaultRifle's four clips). The M4A1 is mastered to this level.
        /// </summary>
        public const float ReferenceLoudnessDb = -10.6f;
        /// <summary>Limiter ceiling (-1 dBFS).</summary>
        private const float Ceiling = 0.89f;
        private static float? masterGain;

        /// <summary>The finished report: raw synthesis, then mastering gain and a lookahead limiter.</summary>
        public static float[] Render(GraphGunshotSettings s, int variant)
        {
            float[] raw = RenderRaw(s, variant);
            Master(raw, MasterGain);
            return raw;
        }

        /// <summary>
        /// One gain for every rifle, found once: the M4A1 (14.5-inch barrel, A2 flash hider) is
        /// rendered and the gain searched until its first 50 ms reach the vanilla level. Other
        /// settings keep their loudness relative to it.
        /// </summary>
        public static float MasterGain
        {
            get
            {
                if (masterGain != null) return masterGain.Value;
                var reference = new GraphGunshotSettings
                {
                    barrelInches = 14.5f, gasBalance = 1.25f, roundsPerMinute = 800f,
                    device = new GraphMuzzleDevice { flashSuppression = 0.62f, coneSpread = 7f, blastGainDb = -0.5f },
                };
                float[] raw = RenderRaw(reference, 0);
                float low = 0.5f, high = 40f;
                for (int step = 0; step < 24; step++)
                {
                    float mid = MathF.Sqrt(low * high);
                    var trial = (float[])raw.Clone();
                    Master(trial, mid);
                    if (EarlyLoudnessDb(trial) < ReferenceLoudnessDb) low = mid; else high = mid;
                }
                masterGain = MathF.Sqrt(low * high);
                return masterGain.Value;
            }
        }

        /// <summary>RMS of the first 50 ms in dBFS.</summary>
        public static float EarlyLoudnessDb(float[] pcm)
        {
            int n = Math.Min(pcm.Length, (int)(0.05f * SampleRate));
            double sum = 0;
            for (int i = 0; i < n; i++) sum += pcm[i] * pcm[i];
            return 20f * MathF.Log10(MathF.Max(1e-6f, (float)Math.Sqrt(sum / n)));
        }

        /// <summary>
        /// Gain, then a centered lookahead peak limiter (1 ms lookahead, 55 ms release) to -1 dBFS:
        /// guarantees zero overshoot and zero digital crackling while keeping transients razor-sharp.
        /// </summary>
        internal static void Master(float[] pcm, float gain)
        {
            int n = pcm.Length;
            int lookahead = (int)(0.0010f * SampleRate);
            int smooth = Math.Max(1, lookahead / 2);
            float release = 1f - MathF.Exp(-1f / (0.055f * SampleRate));
            // Centered window [i - smooth, i + lookahead] guarantees the smoothed gain envelope
            // is already down before every transient peak (zero overshoot / zero clipping crackle).
            var peaks = new float[n];
            var deque = new int[n];
            int head = 0, tail = 0;
            int right = 0;
            for (int i = 0; i < n; i++)
            {
                int winEnd = Math.Min(n - 1, i + lookahead);
                while (right <= winEnd)
                {
                    float v = MathF.Abs(pcm[right]);
                    while (tail > head && MathF.Abs(pcm[deque[tail - 1]]) <= v) tail--;
                    deque[tail++] = right;
                    right++;
                }
                int winStart = Math.Max(0, i - smooth);
                while (head < tail && deque[head] < winStart) head++;
                peaks[i] = MathF.Abs(pcm[deque[head]]) * gain;
            }
            var env = new float[n];
            float g = 1f;
            for (int i = 0; i < n; i++)
            {
                float required = peaks[i] > Ceiling ? Ceiling / peaks[i] : 1f;
                g = required < g ? required : MathF.Min(required, g + (1f - g) * release);
                env[i] = g;
            }
            double acc = 0.0;
            for (int i = 0; i < Math.Min(smooth, n); i++) acc += env[i];
            for (int i = 0; i < n; i++)
            {
                if (i + smooth < n) acc += env[i + smooth];
                if (i >= smooth) acc -= env[i - smooth];
                int count = Math.Min(n - 1, i + smooth) - Math.Max(0, i - smooth) + 1;
                float smoothG = (float)(acc / count);
                pcm[i] = Math.Clamp(pcm[i] * gain * smoothG, -Ceiling, Ceiling);
            }
        }

        /// <summary>The report before mastering.</summary>
        public static float[] RenderRaw(GraphGunshotSettings s, int variant)
        {
            float duration = DurationSeconds(s);
            int length = (int)(SampleRate * duration);
            var output = new float[length];
            var noise = new Noise(variant * 92821 + 17);
            float blast = s.Blast;
            // Controlled drive curve (5.56mm ~1.0, 12.7mm ~1.45, 20mm ~1.72, 120mm ~2.25) so heavy
            // calibers hit harder without saturating the tail into a flat wall of noise.
            float drive = blast <= 1.2f ? blast : 1.2f + 0.42f * MathF.Log(1f + (blast - 1.2f) * 0.70f);
            bool suppressed = s.device.baffled;
            // 0 for 5.56mm, ~0.25 for 12.7mm (.50 BMG), ~0.39 for 20mm, ~0.93-1.0 for 105mm-120mm+ cannons.
            float heavyFactor = Mathf.Clamp01(MathF.Log10(MathF.Max(1f, s.cartridge.energy)) / 3.8f);
            float boreRatio = MathF.Max(0.28f, MathF.Pow(5.56f / Mathf.Clamp(s.cartridge.boreMm, 4f, 160f), 0.42f));

            // Calibrated directly against real field recordings (HD_M1917Fire, HD_M2Fire, HD_Snipe, HD_105MMFire)
            // and Tarkov gunshot acoustics:
            //   <100 Hz :  1-12% (clean sub-bass weight, never 50% inaudible mud)
            //   100-250 :  8-26% (audible chest-punch & heavy caliber weight)
            //   250-1.5k: 48-58% (dominant explosive gunshot bark & body)
            //   1.5-4k  : 16-28% (searing Tarkov crack)
            //   >4 kHz  :  6-12% (crisp air snap, zero sandy hiss)

            // 1. Friedlander overpressure shock front (sharp physical blast impulse).
            float positive = MathF.Min(0.0065f,
                0.00028f * MathF.Pow(s.cartridge.energy, 1f / 3f) * MathF.Pow(MathF.Max(4f, s.cartridge.boreMm) / 5.56f, 0.20f)
                * (suppressed ? 3.2f : 1f));
            var pulse = new float[length];
            AddFriedlander(pulse, 0.0004f, positive, drive * (suppressed ? 0.35f : 0.62f + 0.22f * heavyFactor));
            // High-pass the Friedlander tail gently so it adds punch without 50% DC/sub-50Hz bloat.
            HighPass(pulse, suppressed ? 90f : MathF.Max(48f, 95f * boreRatio));
            Mix(output, pulse, suppressed ? 0.30f : 1f);

            // 2. Band A — Dominant Explosive Gunshot Bark (250 - 1500 Hz, ~50% of total energy).
            // Tight decay on rifles (11 ms), heavy on 12.7mm (20 ms), massive sustained blast on 105-120mm (80 ms).
            float midDecay = 0.009f + 0.008f * MathF.Pow(s.cartridge.energy, 0.22f) + 0.058f * heavyFactor * heavyFactor;
            int midLen = Math.Min(length, (int)((midDecay * 7.5f + 0.025f) * SampleRate));
            var mid = new float[midLen];
            for (int i = 0; i < midLen; i++)
            {
                float t = i / (float)SampleRate - 0.0004f;
                if (t < 0f) continue;
                mid[i] = noise.Gaussian() * MathF.Exp(-t / midDecay) * Mathf.Clamp01(t / 0.00018f);
            }
            var midLow = (float[])mid.Clone();
            BandPass(mid, MathF.Max(680f, 1150f * MathF.Pow(boreRatio, 0.35f)), 0.72f);
            BandPass(midLow, MathF.Max(290f, 480f * MathF.Pow(boreRatio, 0.35f)), 0.75f);
            float midGain = drive * (suppressed ? 0.65f : 1.95f + 0.45f * heavyFactor);
            float midLowGain = drive * (suppressed ? 0.95f : 2.35f + 2.15f * heavyFactor);
            for (int i = 0; i < midLen; i++) output[i] += mid[i] * midGain + midLow[i] * midLowGain;

            // 3. Band B — Audible Heavy Chest Punch (100 - 260 Hz; cannons extend down to 55 Hz).
            // Compensated for constant-Q bandpass bandwidth (~sqrt(f)) so 100-250 Hz matches real
            // field recordings (~10% on 5.56mm, ~24% on 12.7mm M2HB, ~18-24% on 105-120mm cannons).
            float lowDecay = 0.011f + 0.011f * MathF.Pow(s.cartridge.energy, 0.24f) + 0.068f * heavyFactor * heavyFactor;
            int lowLen = Math.Min(length, (int)((lowDecay * 7f + 0.025f) * SampleRate));
            var low = new float[lowLen];
            for (int i = 0; i < lowLen; i++)
            {
                float t = i / (float)SampleRate - 0.0005f;
                if (t < 0f) continue;
                low[i] = noise.Gaussian() * MathF.Exp(-t / lowDecay) * Mathf.Clamp01(t / 0.0007f);
            }
            BandPass(low, MathF.Max(115f, 185f * MathF.Pow(boreRatio, 0.35f)), 0.80f);
            float lowGain = drive * (suppressed ? 1.10f : 2.10f + 5.20f * MathF.Pow(heavyFactor, 0.62f));
            for (int i = 0; i < lowLen; i++) output[i] += low[i] * lowGain;

            if (!suppressed && heavyFactor > 0.35f)
            {
                // Controlled sub-95 Hz cannon shockwave (adds ~8-14% sub-100 Hz weight for 105-155mm cannons).
                float cannonWeight = (heavyFactor - 0.35f) / 0.65f;
                float subDecay = 0.045f + 0.14f * cannonWeight;
                int subLen = Math.Min(length, (int)((subDecay * 6.5f + 0.03f) * SampleRate));
                var sub = new float[subLen];
                for (int i = 0; i < subLen; i++)
                {
                    float t = i / (float)SampleRate - 0.0006f;
                    if (t < 0f) continue;
                    sub[i] = noise.Gaussian() * MathF.Exp(-t / subDecay) * Mathf.Clamp01(t / 0.002f);
                }
                BandPass(sub, 68f, 0.85f);
                float subGain = drive * cannonWeight * 4.50f;
                for (int i = 0; i < subLen; i++) output[i] += sub[i] * subGain;
            }

            if (!suppressed)
            {
                // 4. Band C — Searing Tarkov Crack (1.5 - 4.2 kHz, ~15-26%) + Crisp Air Snap (>4 kHz, ~6-10%).
                float crackDecay = 0.0045f + 0.020f * heavyFactor * heavyFactor;
                int crackLen = Math.Min(length, (int)((crackDecay * 7.5f + 0.015f) * SampleRate));
                var crack = new float[crackLen];
                for (int i = 0; i < crackLen; i++)
                {
                    float t = i / (float)SampleRate - 0.0004f;
                    if (t < 0f) continue;
                    crack[i] = noise.Gaussian() * (MathF.Exp(-t / (0.0018f + 0.0050f * heavyFactor))
                                                 + 0.45f * MathF.Exp(-t / crackDecay)) * Mathf.Clamp01(t / 0.0001f);
                }
                var highAir = (float[])crack.Clone();
                BandPass(crack, MathF.Max(1800f, 2700f * MathF.Pow(boreRatio, 0.28f)), 0.72f);
                BandPass(highAir, MathF.Max(4600f, 6200f * MathF.Pow(boreRatio, 0.22f)), 0.70f);
                float crackGain = drive * (s.device.brake ? 1.75f : 1.45f) * (0.65f + 0.35f * boreRatio);
                float airGain = drive * (s.device.brake ? 0.95f : 0.75f) * (0.55f + 0.45f * boreRatio);
                for (int i = 0; i < crackLen; i++) output[i] += crack[i] * crackGain + highAir[i] * airGain;

                // 5. Mechanical receiver / heavy steel breech slam right at ignition.
                AddImpact(output, 0.0005f, drive * 0.16f, MathF.Max(900f, 2800f * boreRatio), 0.0026f + 0.003f * heavyFactor, noise);
                if (s.cartridge.boreMm >= 11.5f)
                    AddImpact(output, 0.0012f, drive * (0.24f + 0.28f * heavyFactor), MathF.Max(280f, 640f * boreRatio), 0.006f + 0.012f * heavyFactor, noise);
            }

            // 6. Supersonic shock wave leaving the muzzle (full crack plays along flight via GraphBulletCrack).
            if (s.Supersonic)
            {
                float crackMix = (suppressed ? 0.28f : 0.14f) * MathF.Pow(boreRatio, 0.40f);
                Mix(output, GraphBulletCrack.Render(s.cartridge.CrackDiameter, s.cartridge.bulletLengthMm, s.MuzzleVelocity, 6f, variant), crackMix);
            }

            if (suppressed)
            {
                var hiss = new float[length];
                for (int i = 0; i < length; i++)
                {
                    float t = i / (float)SampleRate;
                    hiss[i] = noise.Gaussian() * 0.023f * MathF.Exp(-t / 0.03f) * Mathf.Clamp01(t / 0.003f);
                }
                BandPass(hiss, 3200f, 0.8f);
                Mix(output, hiss, MathF.Min(2.5f, MathF.Sqrt(s.cartridge.energy)));
            }

            // 7. Action: carrier bottoms in the buffer, then the bolt locks back into battery.
            if (s.gasBalance > 0f)
            {
                float cycle = 60f / Mathf.Clamp(s.roundsPerMinute, 300f, 1400f);
                float driveGas = Mathf.Clamp(s.gasBalance, 0.5f, 2f);
                float hit = (0.016f + 0.04f * (Mathf.Clamp(driveGas, 0.6f, 1.6f) - 1f)) * Mathf.Clamp(MathF.Sqrt(s.cartridge.energy), 0.3f, 1.4f);
                float back = cycle * GraphWeaponAnimator.BufferBottom / MathF.Sqrt(driveGas);
                float lockTime = cycle * GraphWeaponAnimator.LockAt;
                AddImpact(output, back, hit * 0.9f * driveGas, 700f, 0.008f, noise);
                if (s.gasBalance >= GraphWeaponPerformance.NominalLow * 0.8f)
                    AddImpact(output, lockTime, hit * (s.gasBalance < GraphWeaponPerformance.NominalLow ? 0.4f : 1f), 3200f, 0.004f, noise);
            }

            // 8. Environment: smooth Schroeder/Moorer diffused outdoor reverb tail
            // (replaces discrete slap-back delay taps so the tail decays seamlessly without "bang-bang-bang" echoes).
            var direct = (float[])output.Clone();
            float rt60 = (0.38f + 0.20f * MathF.Min(drive, 1.8f) + 1.35f * heavyFactor * heavyFactor) * (suppressed ? 0.65f : 1f);
            float wetGain = (0.28f + 0.24f * heavyFactor) * (suppressed ? 0.30f : 1f);
            float dampHz = MathF.Max(750f, 3600f * MathF.Pow(boreRatio, 0.55f));
            float tailHpHz = MathF.Max(65f, 200f * boreRatio);
            AddOutdoorReverb(output, direct, rt60, dampHz, tailHpHz, wetGain);

            FadeOut(output, MathF.Min(0.28f, 0.09f + 0.18f * heavyFactor));
            return output;
        }

        /// <summary>Friedlander blast wave: sharp rise, decay through a negative phase.</summary>
        internal static void AddFriedlander(float[] buffer, float start, float positive, float amplitude)
        {
            int a = (int)(start * SampleRate), n = (int)(positive * 6f * SampleRate);
            for (int i = 0; i < n && a + i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate / positive;
                buffer[a + i] += amplitude * (1f - t) * MathF.Exp(-1.6f * t);
            }
        }

        /// <summary>Pitch-swept concussive pressure thump: hits like air displacement without ringing tonally.</summary>
        internal static void AddSweptThump(float[] buffer, float start, float startFreq, float endFreq, float decay, float amplitude)
        {
            int a = (int)(start * SampleRate);
            float phase = 0f;
            float sweepTau = MathF.Max(0.004f, decay * 0.55f);
            for (int i = 0; a + i < buffer.Length && i < SampleRate; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = MathF.Exp(-t / decay) * Mathf.Clamp01(t / 0.0012f);
                if (envelope < 0.0005f && t > 0.01f) break;
                float freq = endFreq + (startFreq - endFreq) * MathF.Exp(-t / sweepTau);
                phase += 2f * MathF.PI * freq / SampleRate;
                buffer[a + i] += amplitude * envelope * MathF.Sin(phase);
            }
        }

        /// <summary>
        /// Metal impact as a burst of noise in a wide band around <paramref name="centre"/>.
        /// Steel parts held in a receiver are heavily damped, so they clack rather than ring;
        /// pure decaying sines here would sound like a bell.
        /// </summary>
        internal static void AddImpact(float[] buffer, float start, float amplitude, float centre, float decay, Noise noise)
        {
            int a = (int)(start * SampleRate), n = (int)(decay * 6f * SampleRate);
            var burst = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                // Two overlapping strikes a fraction of a millisecond apart, as parts rebound.
                float envelope = MathF.Exp(-t / decay) + 0.45f * MathF.Exp(-MathF.Max(0f, t - 0.0007f) / (decay * 0.6f)) * (t > 0.0007f ? 1f : 0f);
                burst[i] = noise.Next() * envelope * Mathf.Clamp01(t / 0.0002f);
            }
            var low = (float[])burst.Clone();
            BandPass(burst, centre, 0.7f);
            BandPass(low, centre * 0.45f, 0.6f);
            for (int i = 0; i < n && a + i < buffer.Length; i++) buffer[a + i] += amplitude * 2.2f * (burst[i] + 0.5f * low[i]);
        }

        /// <summary>
        /// Smooth Schroeder/Moorer diffused outdoor reverb: 4 mutually-prime damped feedback combs
        /// cascaded into 3 series allpass diffusers. Produces a seamless, continuous outdoor tail
        /// with natural air high-frequency damping and zero discrete slap-back delay echoes.
        /// </summary>
        internal static void AddOutdoorReverb(float[] buffer, float[] source, float rt60Seconds, float dampCutoffHz, float highPassHz, float wetGain)
        {
            int n = buffer.Length;
            // Pre-diffuse the input through 2 short allpasses so even the earliest comb hits are smooth.
            var wet = new float[n];
            Array.Copy(source, wet, Math.Min(n, source.Length));
            AllPass(wet, (int)(0.0041f * SampleRate), 0.62f);
            AllPass(wet, (int)(0.0073f * SampleRate), 0.60f);

            // 4 parallel damped feedback comb filters with mutually-prime delay lengths.
            int[] combDelays =
            {
                (int)(0.0193f * SampleRate),
                (int)(0.0257f * SampleRate),
                (int)(0.0331f * SampleRate),
                (int)(0.0419f * SampleRate),
            };
            float dampK = 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(dampCutoffHz, SampleRate * 0.45f) / SampleRate);
            var sum = new float[n];
            for (int c = 0; c < combDelays.Length; c++)
            {
                int d = Math.Max(8, combDelays[c]);
                float fb = MathF.Pow(0.001f, (d / (float)SampleRate) / MathF.Max(0.12f, rt60Seconds));
                fb = MathF.Min(0.96f, fb);
                var line = new float[d];
                int idx = 0;
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float delayed = line[idx];
                    lp += dampK * (delayed - lp);
                    line[idx] = wet[i] + lp * fb;
                    if (++idx == d) idx = 0;
                    sum[i] += lp * 0.25f;
                }
            }

            // 3 series Schroeder allpass diffusers smear all comb pulses into a continuous reverb tail.
            AllPass(sum, (int)(0.0053f * SampleRate), 0.65f);
            AllPass(sum, (int)(0.0117f * SampleRate), 0.62f);
            AllPass(sum, (int)(0.0179f * SampleRate), 0.58f);

            // Clean high-pass + smooth 10 ms fade-in so the reverb blooms naturally right behind the transient.
            HighPass(sum, highPassHz);
            int fadeIn = Math.Min(n, (int)(0.012f * SampleRate));
            for (int i = 0; i < n; i++)
            {
                float env = i < fadeIn ? i / (float)fadeIn : 1f;
                buffer[i] += sum[i] * wetGain * env;
            }
        }

        private static void AllPass(float[] buffer, int delay, float g)
        {
            if (delay < 2) return;
            var line = new float[delay];
            int idx = 0;
            for (int i = 0; i < buffer.Length; i++)
            {
                float x = buffer[i];
                float d = line[idx];
                float y = -g * x + d;
                line[idx] = x + g * y;
                if (++idx == delay) idx = 0;
                buffer[i] = y;
            }
        }

        internal static void AddEcho(float[] buffer, float[] source, float delay, float gain, float cutoff)
        {
            var copy = (float[])source.Clone();
            LowPass(copy, cutoff);
            int offset = (int)(delay * SampleRate);
            for (int i = 0; i + offset < buffer.Length; i++) buffer[i + offset] += copy[i] * gain;
        }

        internal static void Mix(float[] target, float[] source, float gain)
        {
            for (int i = 0; i < Math.Min(target.Length, source.Length); i++) target[i] += source[i] * gain;
        }

        internal static void HighPass(float[] buffer, float cutoff)
        {
            var low = (float[])buffer.Clone();
            LowPass(low, cutoff);
            for (int i = 0; i < buffer.Length; i++) buffer[i] -= low[i];
        }

        internal static void LowPass(float[] buffer, float cutoff)
        {
            float k = 1f - MathF.Exp(-2f * MathF.PI * cutoff / SampleRate), y = 0f;
            for (int i = 0; i < buffer.Length; i++) buffer[i] = y += k * (buffer[i] - y);
        }

        /// <summary>RBJ band-pass biquad (constant skirt gain).</summary>
        internal static void BandPass(float[] buffer, float centre, float q)
        {
            float w = 2f * MathF.PI * centre / SampleRate, alpha = MathF.Sin(w) / (2f * q), cos = MathF.Cos(w);
            float a0 = 1f + alpha, b0 = alpha / a0, b2 = -alpha / a0, a1 = -2f * cos / a0, a2 = (1f - alpha) / a0;
            float x1 = 0f, x2 = 0f, y1 = 0f, y2 = 0f;
            for (int i = 0; i < buffer.Length; i++)
            {
                float x = buffer[i], y = b0 * x + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                buffer[i] = y;
            }
        }

        internal static void FadeOut(float[] buffer, float seconds)
        {
            int n = (int)(seconds * SampleRate);
            for (int i = 0; i < n; i++) buffer[buffer.Length - 1 - i] *= i / (float)n;
        }

        internal sealed class Noise
        {
            private uint state;
            public Noise(int seed) => state = (uint)seed * 2654435761u + 1u;

            public double Unit()
            {
                state ^= state << 13; state ^= state >> 17; state ^= state << 5;
                return state / 4294967296.0;
            }

            public float Next() => (float)(Unit() * 2.0 - 1.0);

            /// <summary>Irwin-Hall approximation to Gaussian noise (variance ~1), avoiding harsh uniform-noise grit.</summary>
            public float Gaussian() => (Next() + Next() + Next()) * 0.57735027f;
        }

        /// <summary>
        /// Paul Kellet 1/f pink noise filter: carries natural full-spectrum explosive weight across
        /// bass, low-mid and high-mid without thin white-noise hiss or narrow-band drum resonance.
        /// </summary>
        internal sealed class PinkNoise
        {
            private readonly Noise white;
            private float b0, b1, b2, b3, b4, b5, b6;

            public PinkNoise(int seed) => white = new Noise(seed);

            public float Next()
            {
                float w = white.Gaussian();
                b0 = 0.99886f * b0 + w * 0.0555179f;
                b1 = 0.99332f * b1 + w * 0.0750759f;
                b2 = 0.96900f * b2 + w * 0.1538520f;
                b3 = 0.86650f * b3 + w * 0.3104856f;
                b4 = 0.55000f * b4 + w * 0.5329522f;
                b5 = -0.7616f * b5 - w * 0.0168980f;
                float pink = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362f) * 0.22f;
                b6 = w * 0.115926f;
                return pink;
            }
        }
    }
}
