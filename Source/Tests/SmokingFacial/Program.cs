using System;
using System.Collections.Generic;
using Helodrace;
using Habit = Helodrace.CigaretteSmokingUtility.SmokingHabit;

// Phase transitions of TryGetSmokingFacialState for all five smoking habits.
internal static class Program
{
    private static void Main()
    {
        foreach (Habit habit in Enum.GetValues<Habit>())
        {
            for (float p = 0f; p < CigaretteSmokingUtility.LightingFraction; p += 0.001f)
                Require(CigaretteSmokingUtility.FacialPhaseFor(habit, p, (int)(p * 1000)) == SmokingFacialPhase.Lighting,
                    habit + " must light the cigarette first.");
            if (habit == Habit.ContinuousDrag) ContinuousDrag();
            else StagedDrags(habit);
        }
        Console.WriteLine("PASS: smoking facial phases (lighting, staged drag cycles for four habits, puffs on the exhale, 42-tick continuous drag).");
    }

    private static void StagedDrags(Habit habit)
    {
        var allowed = new HashSet<(SmokingFacialPhase, SmokingFacialPhase)>
        {
            (SmokingFacialPhase.Lighting, SmokingFacialPhase.Resting),
            (SmokingFacialPhase.Resting, SmokingFacialPhase.Inhaling),
            (SmokingFacialPhase.Inhaling, SmokingFacialPhase.Exhaling),
            (SmokingFacialPhase.Exhaling, SmokingFacialPhase.Resting),
        };
        float inhaleEnd = CigaretteSmokingUtility.InhaleEndPhaseFor(habit);
        SmokingFacialPhase previous = SmokingFacialPhase.Lighting;
        int inhales = 0, exhales = 0;
        const int samples = 200000;
        for (int i = 0; i <= samples; i++)
        {
            float progress = CigaretteSmokingUtility.LightingFraction
                + (1f - CigaretteSmokingUtility.LightingFraction) * i / samples;
            SmokingFacialPhase phase = CigaretteSmokingUtility.FacialPhaseFor(habit, progress, i);
            CigaretteSmokingUtility.BurnTimelineFor(habit, progress, out int _, out float stagePhase);
            SmokingFacialPhase expected = stagePhase >= 0.08f && stagePhase < inhaleEnd ? SmokingFacialPhase.Inhaling
                : stagePhase >= inhaleEnd && stagePhase < MathF.Min(0.95f, inhaleEnd + 0.22f) ? SmokingFacialPhase.Exhaling
                : SmokingFacialPhase.Resting;
            Require(phase == expected, habit + " phase at stagePhase " + stagePhase);
            // The first tick a puff is due in a stage must show the exhaling face.
            if (CigaretteSmokingUtility.PuffDue(habit, stagePhase) && phase == SmokingFacialPhase.Inhaling)
                throw new Exception(habit + " puffs smoke while still inhaling at " + stagePhase);
            if (phase == SmokingFacialPhase.Exhaling)
                Require(CigaretteSmokingUtility.PuffDue(habit, stagePhase), habit + " exhales before the puff is due.");
            if (phase != previous)
            {
                Require(allowed.Contains((previous, phase)), habit + " jumped " + previous + " -> " + phase);
                if (phase == SmokingFacialPhase.Inhaling) inhales++;
                if (phase == SmokingFacialPhase.Exhaling) exhales++;
                previous = phase;
            }
        }
        int drags = CigaretteSmokingUtility.FinalBurnStageFor(habit) - 2;
        Require(inhales >= drags && inhales <= drags + 1 && exhales >= inhales - 1 && exhales <= inhales,
            habit + " drags " + inhales + "/" + exhales + " for " + drags + " burn stages.");
        float exhaleEnd = habit == Habit.DeepDrags ? 0.90f : 0.77f;
        Require(MathF.Abs(MathF.Min(0.95f, inhaleEnd + 0.22f) - exhaleEnd) < 1e-5f, habit + " exhale window.");
    }

    private static void ContinuousDrag()
    {
        const float progress = 0.5f;
        for (int elapsed = 0; elapsed < 42 * 3; elapsed++)
        {
            int cycle = elapsed % 42;
            SmokingFacialPhase expected = cycle >= 22 && cycle < 34 ? SmokingFacialPhase.Exhaling : SmokingFacialPhase.Inhaling;
            Require(CigaretteSmokingUtility.FacialPhaseFor(Habit.ContinuousDrag, progress, elapsed) == expected,
                "Continuous drag at tick " + elapsed);
            Require(CigaretteSmokingUtility.FacialPhaseFor(Habit.ContinuousDrag, progress, elapsed) != SmokingFacialPhase.Resting,
                "A continuous drag never rests.");
        }
        Require(CigaretteSmokingUtility.FacialPhaseFor(Habit.ContinuousDrag, progress,
                CigaretteSmokingUtility.ContinuousDragPuffTick) == SmokingFacialPhase.Exhaling,
            "The smoke puff tick must fall inside the exhale.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
