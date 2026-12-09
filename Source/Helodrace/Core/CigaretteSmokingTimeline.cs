namespace Helodrace
{
    /// <summary>Facial phase of a smoking pawn, shared with Helodrace Facial as an int.</summary>
    public enum SmokingFacialPhase
    {
        None = 0,
        Lighting = 1,
        Inhaling = 2,
        Exhaling = 3,
        Resting = 4
    }

    // Game-free part of the cigarette timeline. The ember colour, smoke puffs and
    // facial phases all read these thresholds, so they stay in step.
    public static partial class CigaretteSmokingUtility
    {
        public enum SmokingHabit
        {
            Neat,
            DeepDrags,
            LongAsh,
            QuickPuffs,
            ContinuousDrag
        }

        internal const float LightingFraction = 0.045f;
        /// <summary>Stage phase at which the ember starts to brighten (a drag begins).</summary>
        internal const float InhaleStartPhase = 0.08f;
        /// <summary>Length of the exhale that follows a drag, in stage phase.</summary>
        internal const float ExhaleWindowPhase = 0.22f;
        internal const float ExhaleEndCapPhase = 0.95f;
        internal const int ContinuousDragCycleTicks = 42;
        internal const int ContinuousDragExhaleStartTick = 22;
        /// <summary>Tick in the continuous-drag cycle at which the smoke puff is thrown.</summary>
        internal const int ContinuousDragPuffTick = 24;
        internal const int ContinuousDragExhaleEndTick = 34;

        internal static float InhaleEndPhaseFor(SmokingHabit habit)
            => habit == SmokingHabit.DeepDrags ? 0.68f : 0.55f;

        internal static void BurnTimelineFor(SmokingHabit habit, float rawProgress,
            out int stage, out float stagePhase)
        {
            float burnProgress = Mathf.InverseLerp(LightingFraction, 1f, rawProgress);
            switch (habit)
            {
                case SmokingHabit.DeepDrags:
                    burnProgress = Mathf.Pow(burnProgress, 0.86f);
                    break;
                case SmokingHabit.LongAsh:
                    burnProgress = Mathf.Pow(burnProgress, 1.12f);
                    break;
                case SmokingHabit.QuickPuffs:
                    burnProgress = Mathf.Pow(burnProgress, 0.94f);
                    break;
                case SmokingHabit.ContinuousDrag:
                    burnProgress = Mathf.Pow(burnProgress, 0.82f);
                    break;
            }

            int finalStage = FinalBurnStageFor(habit);
            float timeline = burnProgress * (finalStage - 1.001f);
            int wholeStage = Mathf.FloorToInt(timeline);
            stage = Mathf.Clamp(2 + wholeStage, 2, finalStage);
            stagePhase = Mathf.Clamp01(timeline - wholeStage);
        }

        internal static int FinalBurnStageFor(SmokingHabit habit)
        {
            switch (habit)
            {
                case SmokingHabit.Neat: return 10;
                case SmokingHabit.LongAsh: return 12;
                case SmokingHabit.DeepDrags: return 13;
                default: return 14;
            }
        }

        /// <summary>
        /// Staged habits blow their smoke puff once per burn stage, as the exhale
        /// begins, so the smoke matches the facial exhale.
        /// </summary>
        internal static bool PuffDue(SmokingHabit habit, float stagePhase)
            => stagePhase >= InhaleEndPhaseFor(habit);

        /// <param name="rawProgress">Chewing toil progress, 0..1.</param>
        /// <param name="elapsedTicks">Ticks since the chewing toil started.</param>
        internal static SmokingFacialPhase FacialPhaseFor(SmokingHabit habit, float rawProgress, int elapsedTicks)
        {
            if (rawProgress < LightingFraction) return SmokingFacialPhase.Lighting;
            if (habit == SmokingHabit.ContinuousDrag)
            {
                int cycle = elapsedTicks % ContinuousDragCycleTicks;
                if (cycle < 0) cycle += ContinuousDragCycleTicks;
                return cycle >= ContinuousDragExhaleStartTick && cycle < ContinuousDragExhaleEndTick
                    ? SmokingFacialPhase.Exhaling : SmokingFacialPhase.Inhaling;
            }
            BurnTimelineFor(habit, rawProgress, out int _, out float stagePhase);
            float inhaleEnd = InhaleEndPhaseFor(habit);
            if (stagePhase >= InhaleStartPhase && stagePhase < inhaleEnd) return SmokingFacialPhase.Inhaling;
            if (stagePhase >= inhaleEnd && stagePhase < Mathf.Min(ExhaleEndCapPhase, inhaleEnd + ExhaleWindowPhase))
                return SmokingFacialPhase.Exhaling;
            return SmokingFacialPhase.Resting;
        }
    }
}
