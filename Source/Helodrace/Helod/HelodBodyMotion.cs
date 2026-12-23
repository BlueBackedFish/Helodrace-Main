using System;

namespace Helodrace
{
    // Pure body motion model. It holds no game types, so tests compile it directly;
    // HelodAppendageAnimation drives it together with the ears and tail.

    /// <summary>How a condition moves the whole standing body. The defaults change nothing.</summary>
    public sealed class BodyModifier
    {
        /// <summary>Degrees of a steady stoop.</summary>
        public float bend;
        /// <summary>Degrees of slow rocking, and the seconds of one rock.</summary>
        public float sway;
        public float swaySeconds = 4f;
        /// <summary>Degrees of rocking while walking.</summary>
        public float stagger;
        /// <summary>Cells of fast shivering to the side; it swells and fades in waves.</summary>
        public float shiver;
        /// <summary>Degrees at the height of each spasm of the ears.</summary>
        public float jerk;

        public string Error()
        {
            if (bend < 0f || sway < 0f || stagger < 0f || shiver < 0f || jerk < 0f) return "body values cannot be negative";
            if (swaySeconds <= 0f) return "swaySeconds must be positive";
            if (bend > BodyMotion.MaxDegrees || sway > BodyMotion.MaxDegrees || stagger > BodyMotion.MaxDegrees || jerk > BodyMotion.MaxDegrees)
                return "a body angle is above the limit";
            return shiver > BodyMotion.MaxShiver ? "shiver is above the limit" : null;
        }
    }

    internal struct BodyProfile
    {
        public float Bend, Sway, SwayHz, Shiver, Jerk;
    }

    /// <summary>What to do to the drawn body, about its feet.</summary>
    internal readonly struct BodyPose
    {
        public static readonly BodyPose Still = new BodyPose(0f, 1f, 0f);
        /// <summary>Clockwise degrees on screen.</summary>
        public readonly float Angle;
        /// <summary>Drawn height against the usual one: how a bend toward or away from the viewer looks.</summary>
        public readonly float Height;
        /// <summary>Cells to the east.</summary>
        public readonly float Shift;

        public BodyPose(float angle, float height, float shift)
        {
            Angle = angle; Height = height; Shift = shift;
        }

        public bool IsStill => Angle == 0f && Height == 1f && Shift == 0f;
    }

    internal static class BodyMotion
    {
        // The gun and its sling follow the body's position but not its angle, so the angle has to stay small.
        public const float MaxDegrees = 3f;
        public const float MaxShiver = 0.012f;
        public const float HeightPerDegree = 0.012f;
        public const float StaggerHz = 0.65f;
        /// <summary>Fastest a passing moment may move the body, in degrees a tick, so one cut short does not snap.</summary>
        public const float MaxBeatStep = 1.5f;

        /// <summary>Stoops add up; of any other motion the stronger one shows.</summary>
        public static BodyProfile Combine(BodyModifier disease, BodyModifier drug, bool moving, float weight,
            BodyModifier work = null)
        {
            var profile = new BodyProfile();
            if (weight <= 0f) return profile;
            Add(ref profile, disease, moving);
            Add(ref profile, drug, moving);
            Add(ref profile, work, moving);
            profile.Bend = MathF.Min(profile.Bend, MaxDegrees) * weight;
            profile.Sway *= weight;
            profile.Shiver *= weight;
            profile.Jerk *= weight;
            return profile;
        }

        private static void Add(ref BodyProfile profile, BodyModifier modifier, bool moving)
        {
            if (modifier == null) return;
            profile.Bend += modifier.bend;
            bool staggers = moving && modifier.stagger > modifier.sway;
            float sway = staggers ? modifier.stagger : modifier.sway;
            if (sway > profile.Sway)
            {
                profile.Sway = sway;
                profile.SwayHz = staggers ? StaggerHz : 1f / modifier.swaySeconds;
            }
            profile.Shiver = MathF.Max(profile.Shiver, modifier.shiver);
            profile.Jerk = MathF.Max(profile.Jerk, modifier.jerk);
        }
    }

    /// <summary>A blow the job itself times: the body leans back, swings into the hit and recovers.</summary>
    public sealed class HelodStrike
    {
        private const int Raise = 30, Swing = 8, Recover = 18, Wince = 12;

        /// <summary>Degrees leaned back before the swing, and forward at the hit; - kicks back.</summary>
        public float back = 1.5f, bend = 3f;
        /// <summary>Degrees the ears move at the hit; - folds them back.</summary>
        public float ears = -12f;
        /// <summary>Shown for a moment from the hit on.</summary>
        public HelodConditionFace face;

        /// <param name="ticks">Since the hit; negative before it.</param>
        public float BendAt(int ticks)
        {
            if (ticks < -Raise || ticks >= Recover) return 0f;
            if (ticks < -Swing) return -back * Smooth((ticks + Raise) / (float)(Raise - Swing));
            if (ticks >= 0) return bend * (1f - Smooth(ticks / (float)Recover));
            float u = (ticks + Swing) / (float)Swing;
            return -back + (bend + back) * u * u;
        }

        public float EarsAt(int ticks) => ticks < 0 || ticks >= Recover ? 0f : ears * (1f - Smooth(ticks / (float)Recover));

        public HelodConditionFace FaceAt(int ticks) => ticks >= 0 && ticks < Wince ? face : null;

        private static float Smooth(float u) => u * u * (3f - 2f * u);

        public string Error()
            => back < 0f || back > BodyMotion.MaxDegrees || MathF.Abs(bend) > BodyMotion.MaxDegrees ? "a strike angle is outside the limit" : null;
    }

    /// <summary>Per-pawn blended body state. Not saved.</summary>
    internal sealed class BodyAnimState
    {
        private const float TwoPi = MathF.PI * 2f;
        // Whole cycles of both sines of the sway fit in this, so wrapping never shows.
        private const float SwayWrap = TwoPi * 100f;
        private const float ShiverHz = 9f, WaveHz = 0.3f;

        public BodyProfile Target;
        /// <summary>How much of a passing moment shows; 0 while aiming.</summary>
        public float Weight;

        private BodyProfile now;
        private float weight, swayPhase, shiverPhase, wavePhase, jerk, beat;
        private int lastTick = int.MinValue;

        public BodyAnimState(int seed)
        {
            swayPhase = AppendageMotion.Unit(seed, 31) * SwayWrap;
            wavePhase = AppendageMotion.Unit(seed, 32) * TwoPi;
        }

        /// <param name="spasm">-1..1 of the ears' current jerk.</param>
        /// <param name="bend">Degrees of the passing moment.</param>
        public void Advance(int tick, float spasm, float bend)
        {
            int elapsed = lastTick == int.MinValue ? int.MaxValue : tick - lastTick;
            lastTick = tick;
            // After a long gap or a loaded game the pose starts at its target.
            bool snap = elapsed < 0 || elapsed > 120;
            float k = snap ? 1f : 1f - MathF.Exp(-elapsed / AppendageMotion.BlendTicks);
            now.Bend += (Target.Bend - now.Bend) * k;
            now.Sway += (Target.Sway - now.Sway) * k;
            now.Shiver += (Target.Shiver - now.Shiver) * k;
            now.Jerk += (Target.Jerk - now.Jerk) * k;
            // Without a sway the old rhythm carries it out.
            if (Target.SwayHz > 0f) now.SwayHz += (Target.SwayHz - now.SwayHz) * k;
            weight += (Weight - weight) * k;
            float seconds = (snap ? 1 : elapsed) / AppendageMotion.TicksPerSecond;
            swayPhase = (swayPhase + TwoPi * now.SwayHz * seconds) % SwayWrap;
            shiverPhase = (shiverPhase + TwoPi * ShiverHz * seconds) % TwoPi;
            wavePhase = (wavePhase + TwoPi * WaveHz * seconds) % TwoPi;
            jerk = spasm;
            beat = snap ? bend : beat + Math.Clamp(bend - beat, -BodyMotion.MaxBeatStep * elapsed, BodyMotion.MaxBeatStep * elapsed);
        }

        public BodyPose Pose(AppendageFacing facing)
        {
            // Two rhythms, so the rocking does not look like a pendulum.
            float angle = now.Sway * (0.7f * MathF.Sin(swayPhase) + 0.3f * MathF.Sin(swayPhase * 0.43f)) + now.Jerk * jerk;
            float bend = Math.Clamp(now.Bend + beat * weight, -BodyMotion.MaxDegrees, BodyMotion.MaxDegrees);
            float height = 1f;
            if (facing == AppendageFacing.East) angle += bend;
            else if (facing == AppendageFacing.West) angle -= bend;
            else height -= bend * BodyMotion.HeightPerDegree;
            angle = Math.Clamp(angle, -BodyMotion.MaxDegrees, BodyMotion.MaxDegrees);
            float wave = 0.5f + 0.5f * MathF.Sin(wavePhase);
            float shift = now.Shiver * (0.35f + 0.65f * wave) * MathF.Sin(shiverPhase);
            // Blending only approaches zero; below a hundredth of a pixel the body is still.
            if (MathF.Abs(angle) < 0.005f && MathF.Abs(height - 1f) < 0.0001f && MathF.Abs(shift) < 0.0001f) return BodyPose.Still;
            return new BodyPose(angle, height, shift);
        }
    }
}
