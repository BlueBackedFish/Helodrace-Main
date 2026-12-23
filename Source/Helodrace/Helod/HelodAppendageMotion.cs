using System;

namespace Helodrace
{
    // Pure ear/tail motion model. It holds no game types, so tests compile it
    // directly; HelodAppendageAnimation gathers pawn signals and calls it.

    /// <summary>Highest-priority visual mood wins; values are ordered by priority.</summary>
    internal enum AppendageMood
    {
        Idle,
        Moving,
        FocusedWork,
        HappyOrSocial,
        Gloomy,
        Smoking,
        CombatAlert,
        Sleeping,
        Mediating,
        Confronting,
        PainOrFear
    }

    internal enum AppendagePart { Tail, LeftEar, RightEar }

    /// <summary>Same numbering as Rot4.AsInt.</summary>
    internal enum AppendageFacing { North = 0, East = 1, South = 2, West = 3 }

    internal struct AppendageSignals
    {
        public bool PainOrFear;
        public bool Confronting;
        public bool Mediating;
        public bool Sleeping;
        public bool Combat;
        public bool Smoking;
        /// <summary>CigaretteSmokingUtility.SmokingHabit as int.</summary>
        public int SmokingHabit;
        /// <summary>Mood level in 0..1.</summary>
        public float Mood;
        public bool Social;
        public bool Focused;
        public bool Moving;
    }

    /// <summary>
    /// Ear values: + perks up, - droops/folds back. Tail bias: + raised, - drooping
    /// (shown in side views). Oscillation is a sine of the given amplitude and frequency.
    /// </summary>
    internal struct AppendageProfile
    {
        public float TailBias, TailAmp, TailHz;
        public float EarBias, EarAmp, EarHz;
        public bool Twitch;
        // Added by health conditions (ConditionMotion); a plain mood has none.
        public float TwitchScale;
        public float Tremor;
        public float SpasmSeconds, SpasmDegrees;

        public AppendageProfile(float tailBias, float tailAmp, float tailHz,
            float earBias, float earAmp, float earHz, bool twitch)
        {
            TailBias = tailBias; TailAmp = tailAmp; TailHz = tailHz;
            EarBias = earBias; EarAmp = earAmp; EarHz = earHz; Twitch = twitch;
            TwitchScale = 1f; Tremor = 0f; SpasmSeconds = 0f; SpasmDegrees = 0f;
        }
    }

    internal static class AppendageMotion
    {
        public const float TicksPerSecond = 60f;
        public const float BlendTicks = 12f;
        public const float SideEarScale = 0.7f;
        public const float SideTailSwingScale = 0.6f;
        public const float GloomyMood = 0.30f;
        public const float HappyMood = 0.75f;
        public const float RightEarPhaseLag = 0.9f;

        // Matches CigaretteSmokingUtility.SmokingHabit.
        public const int HabitNeat = 0, HabitDeepDrags = 1, HabitLongAsh = 2,
            HabitQuickPuffs = 3, HabitContinuousDrag = 4;

        public static AppendageMood Classify(in AppendageSignals s)
        {
            if (s.PainOrFear) return AppendageMood.PainOrFear;
            if (s.Confronting) return AppendageMood.Confronting;
            if (s.Mediating) return AppendageMood.Mediating;
            if (s.Sleeping) return AppendageMood.Sleeping;
            if (s.Combat) return AppendageMood.CombatAlert;
            if (s.Smoking) return AppendageMood.Smoking;
            if (s.Mood <= GloomyMood) return AppendageMood.Gloomy;
            if (s.Social || s.Mood >= HappyMood) return AppendageMood.HappyOrSocial;
            if (s.Focused) return AppendageMood.FocusedWork;
            if (s.Moving) return AppendageMood.Moving;
            return AppendageMood.Idle;
        }

        public static AppendageProfile ProfileFor(AppendageMood mood, int smokingHabit, int seed)
        {
            switch (mood)
            {
                case AppendageMood.PainOrFear:
                    return new AppendageProfile(-16f, 1.5f, 6f, -16f, 0.8f, 6f, false);
                case AppendageMood.Confronting:
                    return new AppendageProfile(14f, 3f, 4f, -18f, 1f, 7f, false);
                case AppendageMood.Mediating:
                    return new AppendageProfile(-4f, 9f, 1.4f, -8f, 1.5f, 0.6f, false);
                case AppendageMood.Sleeping:
                    return new AppendageProfile(0f, 2.5f, 0.22f, -6f, 1.5f, 0.22f, false);
                case AppendageMood.CombatAlert:
                    return new AppendageProfile(0f, 2.5f, 1.8f, 8f, 0f, 0f, false);
                case AppendageMood.Smoking:
                    switch (smokingHabit)
                    {
                        case HabitDeepDrags:
                        case HabitLongAsh:
                            return new AppendageProfile(0f, 5f, 0.5f, -3f, 0.5f, 0.25f, false);
                        case HabitQuickPuffs:
                            return new AppendageProfile(0f, 7f, 1.8f, 0f, 0.5f, 0.6f, false);
                        case HabitContinuousDrag:
                            return new AppendageProfile(0f, 3f, 0.4f, 0f, 0.4f, 0.2f, false);
                        default:
                            return new AppendageProfile(0f, 6f, 0.7f, 0f, 0.5f, 0.35f, false);
                    }
                case AppendageMood.Gloomy:
                    return new AppendageProfile(-10f, 3f, 0.35f, -10f, 0.5f, 0.2f, false);
                case AppendageMood.HappyOrSocial:
                    // Each pawn wags at its own pace inside the designed range.
                    return new AppendageProfile(8f, 16f + 4f * Unit(seed, 11), 2.6f + 0.6f * Unit(seed, 23),
                        4f, 1f, 1.3f, false);
                case AppendageMood.FocusedWork:
                    return new AppendageProfile(0f, 4f, 0.5f, 5f, 0.5f, 0.3f, false);
                case AppendageMood.Moving:
                    return new AppendageProfile(0f, 11f, 1.3f, 0f, 2f, 2.6f, true);
                default:
                    return new AppendageProfile(0f, 8f, 0.75f, 0f, 0f, 0f, true);
            }
        }

        /// <summary>
        /// Final Y-axis angle for one drawn appendage. Disabled, portrait and dead
        /// pawns are always drawn in the static pose.
        /// </summary>
        public static float AngleFor(bool enabled, bool portrait, bool dead,
            AppendageAnimState state, AppendagePart part, AppendageFacing facing)
        {
            if (!enabled || portrait || dead || state == null) return 0f;
            if (part == AppendagePart.Tail)
                return TailAngle(state.TailValue(), state.TailBias, facing);
            float ear = state.EarValue(part == AppendagePart.RightEar);
            return EarAngle(ear, part, facing);
        }

        public static float TailAngle(float swing, float bias, AppendageFacing facing)
        {
            switch (facing)
            {
                case AppendageFacing.East: return bias + swing * SideTailSwingScale;
                case AppendageFacing.West: return -(bias + swing * SideTailSwingScale);
                default: return swing;
            }
        }

        /// <param name="ear">+ perked, - drooped/folded back.</param>
        public static float EarAngle(float ear, AppendagePart part, AppendageFacing facing)
        {
            bool left = part == AppendagePart.LeftEar;
            switch (facing)
            {
                case AppendageFacing.South: return left ? -ear : ear;
                case AppendageFacing.North: return left ? ear : -ear;
                // A positive angle turns clockwise on screen. Side views: folded ears lie back, perked ones tip forward.
                case AppendageFacing.East: return ear * SideEarScale;
                default: return -ear * SideEarScale;
            }
        }

        /// <summary>Slide, takedown and subdue, plus every job of the tactical AI.</summary>
        public static bool IsTacticalJob(string defName)
            => defName.StartsWith("HD_Tactical", StringComparison.Ordinal)
                || defName.StartsWith("HD_NewTactical", StringComparison.Ordinal);

        /// <summary>Deterministic 0..1 value for a seed and salt.</summary>
        public static float Unit(int seed, int salt)
        {
            uint x = unchecked((uint)seed * 2654435761u ^ (uint)salt * 40503u);
            x ^= x >> 15; x = unchecked(x * 2246822519u); x ^= x >> 13;
            return (x & 0xFFFFFF) / 16777216f;
        }
    }

    /// <summary>
    /// Per-pawn blended motion state. Not saved: it is rebuilt from the pawn id
    /// and current signals after loading.
    /// </summary>
    internal sealed class AppendageAnimState
    {
        private const float TwoPi = MathF.PI * 2f;
        private const float TremorHz = 9f;
        private const float TailSpasmScale = 0.6f;

        public int LastTick = int.MinValue;
        public int NextSignalTick = int.MinValue;
        public AppendageMood Mood;
        public AppendageProfile Target;

        public float TailBias, TailAmp, TailHz;
        public float EarBias, EarAmp, EarHz;
        public float TailPhase, EarPhase;
        public float Tremor, TremorPhase;
        /// <summary>Added to the ears for this tick by a passing moment such as a cough.</summary>
        public float LeftEarBeat, RightEarBeat;

        private readonly int seed;
        private uint rng;
        private readonly EarTwitch[] twitches = new EarTwitch[2];
        private int tick;

        // Spasms draw from their own sequence so they never shift the ear twitches.
        private uint spasmRng;
        private bool spasmScheduled;
        private int spasmStart, spasmEnd, spasmNext;
        private float spasmDegrees, spasmStrength;

        private struct EarTwitch
        {
            public int Start, End, Next;
            public float Amp;
        }

        public AppendageAnimState(int seed)
        {
            this.seed = seed;
            rng = unchecked((uint)seed * 747796405u + 2891336453u) | 1u;
            spasmRng = unchecked((uint)seed * 2891336453u + 747796405u) | 1u;
            TailPhase = AppendageMotion.Unit(seed, 1) * TwoPi;
            EarPhase = AppendageMotion.Unit(seed, 2) * TwoPi;
        }

        public int Seed => seed;

        /// <summary>Advances to the given game tick. A paused game passes the same tick and freezes the pose.</summary>
        public void Advance(int now, in AppendageProfile target)
        {
            Target = target;
            if (LastTick == int.MinValue)
            {
                Snap(target);
                LastTick = now;
                tick = now;
                ScheduleTwitch(0, now, true);
                ScheduleTwitch(1, now, true);
                AdvanceSpasm(now, target);
                return;
            }
            int elapsed = now - LastTick;
            if (elapsed <= 0) return;
            // A long gap (off-screen, reload) restarts from the target pose.
            if (elapsed > 120)
            {
                Snap(target);
                elapsed = 1;
            }
            LastTick = now;
            tick = now;

            float k = 1f - MathF.Exp(-elapsed / AppendageMotion.BlendTicks);
            TailBias += (target.TailBias - TailBias) * k;
            TailAmp += (target.TailAmp - TailAmp) * k;
            TailHz += (target.TailHz - TailHz) * k;
            EarBias += (target.EarBias - EarBias) * k;
            EarAmp += (target.EarAmp - EarAmp) * k;
            EarHz += (target.EarHz - EarHz) * k;
            Tremor += (target.Tremor - Tremor) * k;

            // Integrating the phase keeps the wave continuous while its frequency blends.
            float seconds = elapsed / AppendageMotion.TicksPerSecond;
            TailPhase = Wrap(TailPhase + TwoPi * TailHz * seconds);
            EarPhase = Wrap(EarPhase + TwoPi * EarHz * seconds);
            TremorPhase = Wrap(TremorPhase + TwoPi * TremorHz * seconds);
            AdvanceSpasm(now, target);

            for (int ear = 0; ear < 2; ear++)
            {
                if (!target.Twitch)
                {
                    // Postpone so a twitch never fires the instant the pawn becomes idle.
                    if (twitches[ear].End <= now) ScheduleTwitch(ear, now, false);
                    continue;
                }
                if (now >= twitches[ear].Next && twitches[ear].End <= now) StartTwitch(ear, now);
            }
        }

        public float TailValue() => TailAmp * MathF.Sin(TailPhase)
            + Tremor * MathF.Sin(TremorPhase) + SpasmValue() * TailSpasmScale;

        public float EarValue(bool right)
        {
            float phase = right ? EarPhase + AppendageMotion.RightEarPhaseLag : EarPhase;
            return EarBias + (right ? RightEarBeat : LeftEarBeat) + EarAmp * MathF.Sin(phase) + TwitchValue(right ? 1 : 0)
                // The ears shake against each other; a spasm jerks both.
                + Tremor * MathF.Sin(TremorPhase + (right ? 2.4f : 0.7f)) + SpasmValue();
        }

        public float TwitchValue(int ear)
        {
            EarTwitch t = twitches[ear];
            if (tick < t.Start || tick >= t.End) return 0f;
            float u = (tick - t.Start) / (float)(t.End - t.Start);
            return t.Amp * MathF.Sin(MathF.PI * u);
        }

        /// <summary>A short jerk in either direction; 0 between spasms.</summary>
        public float SpasmValue() => spasmDegrees * SpasmPulse();

        /// <summary>The same jerk as -1..1, for the body to follow.</summary>
        public float SpasmStrength() => spasmStrength * SpasmPulse();

        private float SpasmPulse()
        {
            if (tick < spasmStart || tick >= spasmEnd) return 0f;
            return MathF.Sin(MathF.PI * (tick - spasmStart) / (spasmEnd - spasmStart));
        }

        public bool Twitching(int ear) => tick >= twitches[ear].Start && tick < twitches[ear].End;

        public int NextTwitchTick(int ear) => twitches[ear].Next;

        private void Snap(in AppendageProfile target)
        {
            TailBias = target.TailBias; TailAmp = target.TailAmp; TailHz = target.TailHz;
            EarBias = target.EarBias; EarAmp = target.EarAmp; EarHz = target.EarHz;
            Tremor = target.Tremor;
        }

        private void StartTwitch(int ear, int now)
        {
            // 0.25-0.35 s pulse of 10-14 degrees.
            twitches[ear].Start = now;
            twitches[ear].End = now + 15 + (int)(Next01() * 6.99f);
            twitches[ear].Amp = (10f + 4f * Next01()) * Target.TwitchScale;
            ScheduleTwitch(ear, now, false);
        }

        private void ScheduleTwitch(int ear, int now, bool initial)
        {
            // Every 4-12 s; the first wait is spread so left and right ears stay out of step.
            int wait = 240 + (int)(Next01() * 480f);
            if (initial && ear == 1) wait += 90;
            twitches[ear].Next = now + wait;
        }

        private void AdvanceSpasm(int now, in AppendageProfile target)
        {
            if (target.SpasmSeconds <= 0f)
            {
                // A jerk already under way finishes.
                spasmScheduled = false;
                return;
            }
            if (spasmScheduled && now >= spasmNext)
            {
                spasmStart = now;
                spasmEnd = now + 9 + (int)(Next01(ref spasmRng) * 6.99f);
                spasmStrength = 0.6f + 0.4f * Next01(ref spasmRng);
                if (Next01(ref spasmRng) < 0.5f) spasmStrength = -spasmStrength;
                spasmDegrees = target.SpasmDegrees * spasmStrength;
                spasmScheduled = false;
            }
            if (spasmScheduled) return;
            float wait = target.SpasmSeconds * (0.5f + Next01(ref spasmRng)) * AppendageMotion.TicksPerSecond;
            spasmNext = Math.Max(now + (int)wait, spasmEnd + 1);
            spasmScheduled = true;
        }

        private float Next01() => Next01(ref rng);

        private static float Next01(ref uint state)
        {
            state ^= state << 13; state ^= state >> 17; state ^= state << 5;
            return (state & 0xFFFFFF) / 16777216f;
        }

        private static float Wrap(float phase)
        {
            phase %= TwoPi;
            return phase < 0f ? phase + TwoPi : phase;
        }
    }
}
