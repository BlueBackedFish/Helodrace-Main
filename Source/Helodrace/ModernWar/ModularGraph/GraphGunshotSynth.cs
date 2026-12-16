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
        public static float BarrelFactor(float barrelInches) => MathF.Pow(Mathf.Clamp(barrelInches, 5f, 30f) / 20f, 0.18f);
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

        /// <summary>
        /// Blast pressure relative to an unsuppressed 20-inch 5.56mm rifle: more energy and a
        /// shorter barrel (more gas still burning at the muzzle) are louder; devices add or
        /// remove decibels.
        /// </summary>
        public float Blast => cartridge.energy * MathF.Pow(20f / Mathf.Clamp(barrelInches, 7f, 26f), 0.45f)
                              * MathF.Pow(10f, device.blastGainDb / 20f);

        public float MuzzleVelocity => cartridge.VelocityAt(barrelInches);

        /// <summary>A bullet faster than sound drags a shock wave: the crack. No suppressor removes it.</summary>
        public bool Supersonic => MuzzleVelocity > GraphBulletCrack.SpeedOfSound * 1.03f;

        /// <summary>Report depth: wide bores and short barrels thump lower.</summary>
        public float LowFrequency => 120f * MathF.Pow(5.56f / Mathf.Clamp(cartridge.boreMm, 4f, 13f), 0.6f)
                                     * MathF.Pow(Mathf.Clamp(barrelInches, 7f, 26f) / 20f, 0.25f);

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
        /// Gain, then a fast-attack lookahead peak limiter (0.25 ms smoothed attack, 55 ms release)
        /// to -1 dBFS: preserves the razor-sharp initial crack without 1-sample zipper grain.
        /// </summary>
        internal static void Master(float[] pcm, float gain)
        {
            int n = pcm.Length;
            int lookahead = (int)(0.0005f * SampleRate);
            float release = 1f - MathF.Exp(-1f / (0.055f * SampleRate));
            var peaks = new float[n];
            var deque = new int[n];
            int head = 0, tail = 0;
            for (int i = n - 1; i >= 0; i--)
            {
                float v = MathF.Abs(pcm[i]);
                while (tail > head && MathF.Abs(pcm[deque[tail - 1]]) <= v) tail--;
                deque[tail++] = i;
                while (deque[head] > i + lookahead) head++;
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
            int smooth = Math.Max(1, lookahead / 2);
            double acc = 0.0;
            for (int i = 0; i < Math.Min(smooth, n); i++) acc += env[i];
            float knee = Ceiling * 0.90f;
            for (int i = 0; i < n; i++)
            {
                if (i + smooth < n) acc += env[i + smooth];
                if (i >= smooth) acc -= env[i - smooth];
                int count = Math.Min(n - 1, i + smooth) - Math.Max(0, i - smooth) + 1;
                float smoothG = (float)(acc / count);
                float sample = pcm[i] * gain * smoothG;
                float ax = MathF.Abs(sample);
                if (ax > knee)
                {
                    float shaped = knee + (Ceiling - knee) * MathF.Tanh((ax - knee) / (Ceiling - knee));
                    sample = sample >= 0f ? shaped : -shaped;
                }
                pcm[i] = sample;
            }
        }

        /// <summary>The report before mastering.</summary>
        public static float[] RenderRaw(GraphGunshotSettings s, int variant)
        {
            int length = (int)(SampleRate * Seconds);
            var output = new float[length];
            var noise = new Noise(variant * 92821 + 17);
            float blast = s.Blast;
            bool suppressed = s.device.baffled;

            // Supersonic shock wave leaving the muzzle: sharp N-wave + aggressive Mach-cone whip crack.
            // Subsonic loads omit this completely, giving a clear contrast with supersonic rounds.
            if (s.Supersonic)
            {
                Mix(output, GraphBulletCrack.Render(s.cartridge.CrackDiameter, s.cartridge.bulletLengthMm, s.MuzzleVelocity, 6f, variant), 0.42f);
                if (!suppressed)
                {
                    float machExcess = Math.Clamp(s.MuzzleVelocity / GraphBulletCrack.SpeedOfSound - 1f, 0.05f, 2.5f);
                    int whipStart = (int)(0.0012f * SampleRate);
                    int whipLen = (int)(0.036f * SampleRate);
                    float lp = 0f, hp = 0f;
                    float hpK = 1f - MathF.Exp(-2f * MathF.PI * 1900f / SampleRate);
                    for (int i = 0; i < whipLen && whipStart + i < length; i++)
                    {
                        float t = i / (float)SampleRate;
                        float env = MathF.Exp(-t / 0.0085f) * Mathf.Clamp01(t / 0.00018f);
                        float sample = noise.Gaussian() * env;
                        float cutoff = 2800f + 7200f * MathF.Exp(-t / 0.009f);
                        float lpK = 1f - MathF.Exp(-2f * MathF.PI * cutoff / SampleRate);
                        lp += lpK * (sample - lp);
                        hp += hpK * (lp - hp);
                        output[whipStart + i] += (lp - hp) * blast * 0.72f * MathF.Min(1.35f, 0.5f + 0.55f * machExcess);
                    }
                }
            }

            // Muzzle blast: sharper Friedlander front + dry, biting high-mid bark (RoN / Tarkov style,
            // avoiding boomy low-mid drum resonance).
            float positive = 0.00028f * MathF.Pow(s.cartridge.energy, 1f / 3f) * (s.cartridge.boreMm / 5.56f) * (suppressed ? 3.8f : 1f);
            var pulse = new float[length];
            AddFriedlander(pulse, 0.0004f, positive, blast * (suppressed ? 0.9f : 1.15f));
            float bodyDecay = 0.011f + 0.007f * MathF.Pow(s.cartridge.energy, 0.5f);
            float boreTone = MathF.Pow(5.56f / Mathf.Clamp(s.cartridge.boreMm, 4f, 13f), 0.9f);
            float bodyHigh = (suppressed ? 1600f : s.device.brake ? 15000f : 13500f) * boreTone;
            float bodyLow = (suppressed ? 600f : 4200f) * boreTone;
            var body = new float[length];
            float lp1 = 0f, lp2 = 0f, hpBody = 0f;
            float hpBodyK = 1f - MathF.Exp(-2f * MathF.PI * (suppressed ? 120f : 280f * boreTone) / SampleRate);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate - 0.0004f;
                if (t < 0f) continue;
                float raw = noise.Gaussian() * blast * 0.85f * MathF.Exp(-t / bodyDecay);
                float cutoff = bodyLow + (bodyHigh - bodyLow) * MathF.Exp(-t / 0.022f);
                float k = 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(cutoff, SampleRate * 0.45f) / SampleRate);
                lp1 += k * (raw - lp1);
                lp2 += k * (lp1 - lp2);
                hpBody += hpBodyK * (lp2 - hpBody);
                body[i] = lp2 - hpBody;
            }
            Mix(output, pulse, suppressed ? 0.2f : 1f);
            Mix(output, body, 1f);
            if (!suppressed)
            {
                // Razor-sharp shock front & muzzle bark: crisp 2.4–13 kHz transient that gives an immediate crack.
                var snap = new float[(int)(0.010f * SampleRate)];
                for (int i = 0; i < snap.Length; i++)
                {
                    float t = i / (float)SampleRate - 0.0004f;
                    snap[i] = t < 0f ? 0f : noise.Gaussian() * (MathF.Exp(-t / 0.0014f) + 0.35f * MathF.Exp(-t / 0.0045f));
                }
                HighPass(snap, 2400f * boreTone);
                LowPass(snap, 13000f);
                for (int i = 0; i < snap.Length; i++) output[i] += snap[i] * blast * (s.device.brake ? 1.85f : 1.55f) * boreTone;

                // Subtle dry metallic chamber/receiver bite at ignition (2.8 kHz & 4.8 kHz).
                AddImpact(output, 0.0005f, blast * 0.14f, 3400f * boreTone, 0.0028f, noise);
            }
            // Tight chest punch: ultra-short so it hits like pressure, never rings like a drum.
            AddDampedSine(output, 0.0005f, s.LowFrequency, 0.0065f * MathF.Sqrt(s.cartridge.energy), blast * (suppressed ? 0.24f : 0.15f));

            if (suppressed)
            {
                // Gas bleeding out through the baffles: a quiet residue under the muffled pop that
                // leaves the bullet's crack audible. Its level is fixed against the master gain
                // (about 22.7 dB), not the blast.
                var hiss = new float[length];
                for (int i = 0; i < length; i++)
                {
                    float t = i / (float)SampleRate;
                    hiss[i] = noise.Gaussian() * 0.023f * MathF.Exp(-t / 0.03f) * Mathf.Clamp01(t / 0.003f);
                }
                BandPass(hiss, 3200f, 0.8f);
                Mix(output, hiss, MathF.Sqrt(s.cartridge.energy));
            }

            // Action: carrier bottoms in the buffer, then the bolt locks back into battery.
            if (s.gasBalance > 0f)
            {
                float cycle = 60f / Mathf.Clamp(s.roundsPerMinute, 300f, 1400f);
                float drive = Mathf.Clamp(s.gasBalance, 0.5f, 2f);
                // Parts strike harder with a stronger cartridge's recoil impulse.
                float hit = (0.016f + 0.04f * (Mathf.Clamp(drive, 0.6f, 1.6f) - 1f)) * Mathf.Clamp(MathF.Sqrt(s.cartridge.energy), 0.3f, 1.4f);
                float back = cycle * GraphWeaponAnimator.BufferBottom / MathF.Sqrt(drive);
                float lockTime = cycle * GraphWeaponAnimator.LockAt;
                // Carrier bottoming in the buffer: a dull, low clack (the buffer weight is damped).
                AddImpact(output, back, hit * 0.9f * drive, 700f, 0.008f, noise);
                // Bolt locking into the barrel extension: a short, dry metallic snap.
                if (s.gasBalance >= GraphWeaponPerformance.NominalLow * 0.8f)
                    AddImpact(output, lockTime, hit * (s.gasBalance < GraphWeaponPerformance.NominalLow ? 0.4f : 1f), 3200f, 0.004f, noise);
            }

            // Environment: crisp tactical early reflections (ground/nearby surfaces) and an airy outdoor tail.
            var direct = (float[])output.Clone();
            AddEcho(output, direct, 0.016f + 0.006f * (float)noise.Unit(), 0.22f, 5200f * boreTone);
            AddEcho(output, direct, 0.042f + 0.012f * (float)noise.Unit(), 0.16f, 3600f * boreTone);
            AddEcho(output, direct, 0.095f + 0.022f * (float)noise.Unit(), 0.11f, 2200f * boreTone);
            AddEcho(output, direct, 0.185f + 0.035f * (float)noise.Unit(), 0.065f, 1300f * boreTone);
            var tail = new float[length];
            float tailLp1 = 0f, tailLp2 = 0f, tailHp = 0f;
            float tailHpK = 1f - MathF.Exp(-2f * MathF.PI * 300f / SampleRate);
            float tailDecay = 0.16f + 0.06f * MathF.Min(blast, 2.2f);
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)SampleRate - 0.005f;
                if (t < 0f) continue;
                float raw = noise.Gaussian() * MathF.Exp(-t / tailDecay) * Mathf.Clamp01(t / 0.018f);
                float cutoff = (1050f + 2600f * MathF.Exp(-t / 0.12f)) * boreTone;
                float k = 1f - MathF.Exp(-2f * MathF.PI * MathF.Min(cutoff, SampleRate * 0.45f) / SampleRate);
                tailLp1 += k * (raw - tailLp1);
                tailLp2 += k * (tailLp1 - tailLp2);
                tailHp += tailHpK * (tailLp2 - tailHp);
                tail[i] = tailLp2 - tailHp;
            }
            Mix(output, tail, 0.28f * blast * (suppressed ? 0.20f : 1f));

            FadeOut(output, 0.08f);
            return output;
        }

        /// <summary>Friedlander blast wave: sharp rise, decay through a negative phase.</summary>
        private static void AddFriedlander(float[] buffer, float start, float positive, float amplitude)
        {
            int a = (int)(start * SampleRate), n = (int)(positive * 6f * SampleRate);
            for (int i = 0; i < n && a + i < buffer.Length; i++)
            {
                float t = i / (float)SampleRate / positive;
                buffer[a + i] += amplitude * (1f - t) * MathF.Exp(-1.6f * t);
            }
        }

        private static void AddDampedSine(float[] buffer, float start, float frequency, float decay, float amplitude)
        {
            int a = (int)(start * SampleRate);
            for (int i = 0; a + i < buffer.Length && i < SampleRate; i++)
            {
                float t = i / (float)SampleRate;
                float envelope = MathF.Exp(-t / decay) * Mathf.Clamp01(t / 0.0015f);
                if (envelope < 0.0005f && t > 0.01f) break;
                buffer[a + i] += amplitude * envelope * MathF.Sin(2f * MathF.PI * frequency * t * (1f - 0.08f * t));
            }
        }

        /// <summary>
        /// Metal impact as a burst of noise in a wide band around <paramref name="centre"/>.
        /// Steel parts held in a receiver are heavily damped, so they clack rather than ring;
        /// pure decaying sines here would sound like a bell.
        /// </summary>
        private static void AddImpact(float[] buffer, float start, float amplitude, float centre, float decay, Noise noise)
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

        private static void AddEcho(float[] buffer, float[] source, float delay, float gain, float cutoff)
        {
            var copy = (float[])source.Clone();
            LowPass(copy, cutoff);
            int offset = (int)(delay * SampleRate);
            for (int i = 0; i + offset < buffer.Length; i++) buffer[i + offset] += copy[i] * gain;
        }

        private static void Mix(float[] target, float[] source, float gain)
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

        private static void FadeOut(float[] buffer, float seconds)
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
    }
}
