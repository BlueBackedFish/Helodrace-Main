using System;

namespace Helodrace
{
    // Pure part of the health-condition model: no game types, so tests compile it directly.

    /// <summary>One disease and one drug phase can show at the same time.</summary>
    public enum HelodConditionSlot { Disease, Drug }

    /// <summary>When a hediff shows a condition. Every bound is inclusive at the start and exclusive at the end, except maxStage.</summary>
    public sealed class HelodConditionCriteria
    {
        public const float TicksPerHour = 2500f;

        public int minStage;
        public int maxStage = int.MaxValue;
        public float minSeverity;
        public float maxSeverity = float.MaxValue;
        /// <summary>Hours since the hediff appeared.</summary>
        public float minHours;
        public float maxHours = float.MaxValue;

        public bool Matches(int stage, float severity, int ageTicks)
        {
            if (stage < minStage || stage > maxStage) return false;
            if (severity < minSeverity || severity >= maxSeverity) return false;
            float hours = ageTicks / TicksPerHour;
            return hours >= minHours && hours < maxHours;
        }

        public string Error()
        {
            if (minStage > maxStage) return "minStage is above maxStage";
            if (minSeverity >= maxSeverity) return "minSeverity must be below maxSeverity";
            if (minHours >= maxHours) return "minHours must be below maxHours";
            return null;
        }
    }

    /// <summary>
    /// How a condition changes whatever the ears and tail are already doing.
    /// The defaults change nothing.
    /// </summary>
    public sealed class AppendageModifier
    {
        /// <summary>Degrees added to the rest pose: + raised/perked, - drooping.</summary>
        public float tailBias, earBias;
        /// <summary>Size of the wag, ear sway and ear twitches.</summary>
        public float amplitude = 1f;
        public float speed = 1f;
        /// <summary>Size of the wag alone, on top of amplitude.</summary>
        public float tailAmplitude = 1f;
        /// <summary>Lets the ears twitch now and then even while the mood keeps them still.</summary>
        public bool twitches;
        /// <summary>Fine continuous shaking, in degrees.</summary>
        public float tremor;
        /// <summary>Average seconds between sudden jerks; 0 for none.</summary>
        public float spasmSeconds;
        public float spasmDegrees;

        public string Error()
        {
            if (amplitude < 0f || speed < 0f || tailAmplitude < 0f) return "amplitude and speed cannot be negative";
            if (tremor < 0f || spasmSeconds < 0f) return "tremor and spasmSeconds cannot be negative";
            if (spasmSeconds > 0f != spasmDegrees > 0f) return "spasmSeconds and spasmDegrees must be set together";
            return null;
        }
    }

    /// <summary>
    /// Facial Animation shape names. Null leaves that part to the current expression.
    /// Only the optional facial module reads them.
    /// </summary>
    public sealed class HelodConditionFace
    {
        public string head, brow, lid, mouth, eyeball;
        /// <summary>No light in the eyes. Read from the condition's own face, not from passing ones.</summary>
        public bool dullEyes;
        /// <summary>Holds back most blinks. Read from the condition's own face, not from passing ones.</summary>
        public bool fewBlinks;

        private const int BlinkWindowTicks = 600;

        /// <summary>One ten-second window in three lets the pawn blink as usual.</summary>
        public static bool HoldsBlink(int tick, int seed)
        {
            int window = tick / BlinkWindowTicks + (int)(AppendageMotion.Unit(seed, 211) * 3f);
            return window % 3 != 0;
        }
    }

    /// <summary>
    /// A passing moment over the condition's steady look: a growl, a yawn, a cough. Its face, ears and body
    /// share one timing.
    /// </summary>
    public sealed class HelodConditionFaceEvent
    {
        /// <summary>One event falls at a varying moment inside every period of this length.</summary>
        public float seconds;
        public int ticks;
        public HelodConditionFace face;
        /// <summary>Degrees the body bends forward at the height of a beat.</summary>
        public float bend;
        /// <summary>Degrees the ears move at the height of a beat; - folds them back.</summary>
        public float ears;
        /// <summary>One beat sinks slowly and catches itself, like nodding off. More are even strikes, like coughing.</summary>
        public int beats = 1;
        /// <summary>Moves one ear at a time, turn about.</summary>
        public bool oneEar;

        /// <summary>Strength of the movement, 0..1, at a progress of 0..1 through the event.</summary>
        public float BeatAt(float progress)
        {
            if (progress <= 0f || progress >= 1f) return 0f;
            if (beats > 1) return MathF.Abs(MathF.Sin(MathF.PI * beats * progress));
            const float Sink = 0.8f;
            float u = progress < Sink ? progress / Sink : (1f - progress) / (1f - Sink);
            return u * u * (3f - 2f * u);
        }

        public bool ActiveAt(int tick, int seed, int salt) => ProgressAt(tick, seed, salt) >= 0f;

        /// <summary>
        /// 0..1 through the event, or -1 outside it. Depends only on the tick and the pawn, so nothing is stored
        /// and a pause freezes it.
        /// </summary>
        public float ProgressAt(int tick, int seed, int salt)
        {
            int period = PeriodTicks;
            if (period <= ticks || tick < 0) return -1f;
            // The seed shifts whole periods too, so pawns do not change period together.
            long shifted = (long)tick + (int)(AppendageMotion.Unit(seed, salt) * period);
            int slot = (int)(shifted / period);
            int start = (int)(AppendageMotion.Unit(unchecked(seed * 31 + slot), salt + 101) * (period - ticks));
            int within = (int)(shifted % period);
            return within >= start && within < start + ticks ? (within - start) / (float)ticks : -1f;
        }

        public string Error()
        {
            if (face == null && bend == 0f && ears == 0f) return "a face event shows nothing";
            if (oneEar && ears == 0f) return "oneEar without ears";
            if (beats < 1) return "beats must be at least 1";
            if (MathF.Abs(bend) > BodyMotion.MaxDegrees) return "bend is above the limit";
            if (ticks <= 0 || PeriodTicks <= ticks) return "a face event must be shorter than its period";
            return null;
        }

        private int PeriodTicks => (int)(seconds * AppendageMotion.TicksPerSecond);
    }

    internal static class ConditionMotion
    {
        // Limits for a disease and a drug stacked on an already strong pose.
        public const float MaxBias = 24f;
        public const float MaxScale = 2f;
        public const float MaxTremor = 4f;
        public const float MaxSpasm = 20f;

        /// <summary>How much of a condition shows through each mood.</summary>
        public static float WeightFor(AppendageMood mood)
        {
            switch (mood)
            {
                case AppendageMood.PainOrFear:
                case AppendageMood.Sleeping:
                    return 0f;
                case AppendageMood.Confronting:
                case AppendageMood.Mediating:
                    return 0.5f;
                default:
                    return 1f;
            }
        }

        /// <summary>Either modifier may be null. With nothing to apply the profile is returned unchanged.</summary>
        public static AppendageProfile Apply(AppendageProfile profile, AppendageModifier disease,
            AppendageModifier drug, float weight)
        {
            if (weight <= 0f || (disease == null && drug == null)) return profile;
            float amplitude = 1f, speed = 1f;
            Add(ref profile, disease, weight, ref amplitude, ref speed);
            Add(ref profile, drug, weight, ref amplitude, ref speed);
            amplitude = MathF.Min(amplitude, MaxScale);
            speed = MathF.Min(speed, MaxScale);
            profile.TailBias = Math.Clamp(profile.TailBias, -MaxBias, MaxBias);
            profile.EarBias = Math.Clamp(profile.EarBias, -MaxBias, MaxBias);
            profile.TailAmp *= amplitude;
            profile.EarAmp *= amplitude;
            profile.TwitchScale *= amplitude;
            profile.TailHz *= speed;
            profile.EarHz *= speed;
            profile.Tremor = MathF.Min(profile.Tremor, MaxTremor);
            profile.SpasmDegrees = MathF.Min(profile.SpasmDegrees, MaxSpasm);
            return profile;
        }

        private static void Add(ref AppendageProfile profile, AppendageModifier modifier, float weight,
            ref float amplitude, ref float speed)
        {
            if (modifier == null) return;
            profile.TailBias += modifier.tailBias * weight;
            profile.EarBias += modifier.earBias * weight;
            amplitude *= 1f + (modifier.amplitude - 1f) * weight;
            profile.TailAmp *= 1f + (modifier.tailAmplitude - 1f) * weight;
            profile.Twitch |= modifier.twitches;
            speed *= 1f + (modifier.speed - 1f) * weight;
            profile.Tremor += modifier.tremor * weight;
            if (modifier.spasmSeconds <= 0f) return;
            // Two sources of spasms: keep the more frequent rhythm and the stronger jerk.
            profile.SpasmSeconds = profile.SpasmSeconds > 0f
                ? MathF.Min(profile.SpasmSeconds, modifier.spasmSeconds) : modifier.spasmSeconds;
            profile.SpasmDegrees = MathF.Max(profile.SpasmDegrees, modifier.spasmDegrees * weight);
        }
    }
}
