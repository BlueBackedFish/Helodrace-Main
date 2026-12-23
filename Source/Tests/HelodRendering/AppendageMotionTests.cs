using System;
using Helodrace;

internal static class AppendageMotionTests
{
    private static readonly AppendagePart[] Parts =
        { AppendagePart.Tail, AppendagePart.LeftEar, AppendagePart.RightEar };

    public static void Run()
    {
        StaticPoseWhenDisabled();
        DirectionalSigns();
        Priority();
        Profiles();
        PauseFreezesPose();
        IdleTwitches();
        TransitionsAreSmooth();
        Console.WriteLine("PASS: appendage motion (static pose, direction signs, priority, profiles, pause, twitch, blending).");
    }

    private static AppendageAnimState Running(AppendageMood mood, int ticks = 37)
    {
        var state = new AppendageAnimState(1234);
        var profile = AppendageMotion.ProfileFor(mood, 0, state.Seed);
        for (int t = 0; t <= ticks; t++) state.Advance(t, profile);
        return state;
    }

    private static void StaticPoseWhenDisabled()
    {
        var state = Running(AppendageMood.Confronting);
        for (int f = 0; f < 4; f++)
            foreach (var part in Parts)
            {
                var facing = (AppendageFacing)f;
                Require(AppendageMotion.AngleFor(true, false, false, state, part, facing) != 0f,
                    "A confronting pawn must move " + part + " facing " + facing + ".");
                Require(AppendageMotion.AngleFor(false, false, false, state, part, facing) == 0f, "Setting off must give 0.");
                Require(AppendageMotion.AngleFor(true, true, false, state, part, facing) == 0f, "Portrait must give 0.");
                Require(AppendageMotion.AngleFor(true, false, true, state, part, facing) == 0f, "Dead must give 0.");
            }
    }

    private static void DirectionalSigns()
    {
        foreach (float ear in new[] { -16f, -3f, 5f, 12f })
        {
            float sl = AppendageMotion.EarAngle(ear, AppendagePart.LeftEar, AppendageFacing.South);
            float sr = AppendageMotion.EarAngle(ear, AppendagePart.RightEar, AppendageFacing.South);
            float nl = AppendageMotion.EarAngle(ear, AppendagePart.LeftEar, AppendageFacing.North);
            float nr = AppendageMotion.EarAngle(ear, AppendagePart.RightEar, AppendageFacing.North);
            Require(sl == -sr, "South ears must mirror each other.");
            Require(nl == -sl && nr == -sr, "North must reverse the south ear signs.");
            // South: left ear + droops / - perks.
            Require(Math.Sign(sl) == -Math.Sign(ear), "South left ear sign.");
            float e = AppendageMotion.EarAngle(ear, AppendagePart.LeftEar, AppendageFacing.East);
            float w = AppendageMotion.EarAngle(ear, AppendagePart.LeftEar, AppendageFacing.West);
            Require(Near(e, ear * 0.7f), "East ears use 0.7x; folded ears turn counterclockwise, to the back.");
            Require(w == -e, "West must reverse East for ears.");
        }
        float east = AppendageMotion.TailAngle(5f, -10f, AppendageFacing.East);
        Require(Near(east, -10f + 5f * AppendageMotion.SideTailSwingScale), "East tail: + raised.");
        Require(AppendageMotion.TailAngle(5f, -10f, AppendageFacing.West) == -east, "West tail reverses East.");
        Require(AppendageMotion.TailAngle(5f, -10f, AppendageFacing.South) == 5f
            && AppendageMotion.TailAngle(-5f, -10f, AppendageFacing.North) == -5f, "Front/back tail swings ±amp.");
    }

    private static void Priority()
    {
        var s = new AppendageSignals
        {
            PainOrFear = true, Confronting = true, Mediating = true, Sleeping = true, Combat = true,
            Smoking = true, Mood = 0.1f, Social = true, Focused = true, Moving = true
        };
        AppendageMood[] expected =
        {
            AppendageMood.PainOrFear, AppendageMood.Confronting, AppendageMood.Mediating,
            AppendageMood.Sleeping, AppendageMood.CombatAlert, AppendageMood.Smoking, AppendageMood.Gloomy
        };
        for (int i = 0; i < expected.Length; i++)
        {
            Require(AppendageMotion.Classify(s) == expected[i], "Priority step " + i + " expected " + expected[i]);
            switch (i)
            {
                case 0: s.PainOrFear = false; break;
                case 1: s.Confronting = false; break;
                case 2: s.Mediating = false; break;
                case 3: s.Sleeping = false; break;
                case 4: s.Combat = false; break;
                case 5: s.Smoking = false; break;
            }
        }
        s.Mood = 0.5f;
        Require(AppendageMotion.Classify(s) == AppendageMood.HappyOrSocial, "Social job is happy.");
        s.Social = false;
        Require(AppendageMotion.Classify(s) == AppendageMood.FocusedWork, "Focused work.");
        s.Focused = false;
        Require(AppendageMotion.Classify(s) == AppendageMood.Moving, "Moving.");
        s.Moving = false;
        Require(AppendageMotion.Classify(s) == AppendageMood.Idle, "Idle.");
        s.Mood = 0.8f;
        Require(AppendageMotion.Classify(s) == AppendageMood.HappyOrSocial, "High mood is happy.");
        Require(AppendageMotion.Classify(new AppendageSignals { Smoking = true, Mood = 0.9f, Social = true })
            == AppendageMood.Smoking, "Smoking overrides happiness.");
        Require(AppendageMotion.Classify(new AppendageSignals { Confronting = true, Smoking = true, Mood = 0.5f })
            == AppendageMood.Confronting, "Confrontation overrides smoking.");
    }

    private static void Profiles()
    {
        var pain = AppendageMotion.ProfileFor(AppendageMood.PainOrFear, 0, 1);
        Require(pain.TailBias == -16f && pain.EarBias == -16f && pain.TailAmp == 1.5f, "Pain droop and tremor.");
        var confront = AppendageMotion.ProfileFor(AppendageMood.Confronting, 0, 1);
        Require(confront.EarBias == -18f && confront.TailBias == 14f && confront.TailAmp == 3f
            && confront.TailHz == 4f, "Confrontation pins the ears and stiffens the tail.");
        var mediate = AppendageMotion.ProfileFor(AppendageMood.Mediating, 0, 1);
        Require(mediate.EarBias == -8f && mediate.TailBias == -4f && mediate.TailAmp == 9f
            && mediate.TailHz == 1.4f, "Mediation lowers ears and tail.");
        float[] hz = new float[5];
        for (int h = 0; h < 5; h++) hz[h] = AppendageMotion.ProfileFor(AppendageMood.Smoking, h, 1).TailHz;
        Require(hz[AppendageMotion.HabitNeat] == 0.7f && hz[AppendageMotion.HabitDeepDrags] == 0.5f
            && hz[AppendageMotion.HabitLongAsh] == 0.5f && hz[AppendageMotion.HabitQuickPuffs] == 1.8f
            && hz[AppendageMotion.HabitContinuousDrag] == 0.4f, "Smoking habit tail rhythms.");
        Require(AppendageMotion.ProfileFor(AppendageMood.Smoking, AppendageMotion.HabitDeepDrags, 1).EarBias == -3f,
            "Deep drags relax the ears.");
        for (int seed = 0; seed < 200; seed++)
        {
            var happy = AppendageMotion.ProfileFor(AppendageMood.HappyOrSocial, 0, seed);
            Require(happy.TailHz >= 2.6f && happy.TailHz <= 3.2f && happy.TailAmp >= 16f && happy.TailAmp <= 20f,
                "Happy wag range.");
        }
        Require(AppendageMotion.ProfileFor(AppendageMood.Idle, 0, 1).Twitch
            && AppendageMotion.ProfileFor(AppendageMood.Moving, 0, 1).Twitch
            && !AppendageMotion.ProfileFor(AppendageMood.CombatAlert, 0, 1).Twitch, "Only idle and moving twitch.");
    }

    private static void PauseFreezesPose()
    {
        var state = Running(AppendageMood.HappyOrSocial);
        float before = AppendageMotion.AngleFor(true, false, false, state, AppendagePart.Tail, AppendageFacing.South);
        for (int i = 0; i < 10; i++) state.Advance(37, state.Target);
        float after = AppendageMotion.AngleFor(true, false, false, state, AppendagePart.Tail, AppendageFacing.South);
        Require(before == after, "Repeated draws on a paused tick must not move the tail.");
    }

    private static void IdleTwitches()
    {
        var state = new AppendageAnimState(77);
        var idle = AppendageMotion.ProfileFor(AppendageMood.Idle, 0, state.Seed);
        int[] count = new int[2];
        int[] lastStart = { -1, -1 };
        bool[] previous = new bool[2];
        bool simultaneous = false;
        float peak = 0f;
        for (int t = 0; t < 60 * 120; t++)
        {
            state.Advance(t, idle);
            bool[] starts = new bool[2];
            for (int ear = 0; ear < 2; ear++)
            {
                peak = MathF.Max(peak, state.TwitchValue(ear));
                bool twitching = state.Twitching(ear);
                bool started = twitching && !previous[ear];
                previous[ear] = twitching;
                if (started)
                {
                    if (lastStart[ear] >= 0)
                    {
                        int gap = t - lastStart[ear];
                        Require(gap >= 240 && gap <= 740, "Twitch interval must be 4-12 s, got " + gap + " ticks.");
                    }
                    lastStart[ear] = t;
                    count[ear]++;
                    starts[ear] = true;
                }
            }
            if (starts[0] && starts[1]) simultaneous = true;
        }
        Require(count[0] >= 10 && count[1] >= 10, "Both ears must twitch over two minutes.");
        Require(peak >= 9.5f && peak <= 14f, "Twitch pulse 10-14 degrees, peak " + peak);
        Require(!simultaneous, "Left and right twitches must start at different ticks.");

        var combat = new AppendageAnimState(77);
        var alert = AppendageMotion.ProfileFor(AppendageMood.CombatAlert, 0, combat.Seed);
        for (int t = 0; t < 60 * 30; t++)
        {
            combat.Advance(t, alert);
            Require(!combat.Twitching(0) && !combat.Twitching(1), "No twitches while alert.");
        }
    }

    private static void TransitionsAreSmooth()
    {
        var state = new AppendageAnimState(5);
        var idle = AppendageMotion.ProfileFor(AppendageMood.Gloomy, 0, 5);
        var confront = AppendageMotion.ProfileFor(AppendageMood.Confronting, 0, 5);
        float previous = 0f;
        for (int t = 0; t < 400; t++)
        {
            state.Advance(t, t < 200 ? idle : confront);
            float angle = AppendageMotion.AngleFor(true, false, false, state, AppendagePart.LeftEar, AppendageFacing.South);
            if (t > 0) Require(MathF.Abs(angle - previous) < 2.5f, "Ear jumped " + (angle - previous) + " at tick " + t);
            previous = angle;
        }
        Require(Near(state.EarBias, -18f, 0.01f), "Blend must settle on the target.");
    }

    private static bool Near(float a, float b, float eps = 1e-4f) => MathF.Abs(a - b) <= eps;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
