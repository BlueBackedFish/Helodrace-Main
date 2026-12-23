using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Helodrace;

internal static class ConditionMotionTests
{
    public static void Run()
    {
        Criteria();
        NothingToApplyChangesNothing();
        Stacking();
        HiddenBehindStrongerMoods();
        TremorAndSpasms();
        TwitchesKeepTheirTiming();
        TacticalJobs();
        FaceEvents();
        DiseaseStages();
        Console.WriteLine("PASS: condition motion (criteria, neutral, stacking, limits, mood weight, tremor, spasms, tactical jobs, face events, disease stages).");
    }

    private static void Criteria()
    {
        var any = new HelodConditionCriteria();
        Require(any.Error() == null && any.Matches(0, 0f, 0) && any.Matches(9, 99f, int.MaxValue), "Defaults match everything.");
        var c = new HelodConditionCriteria { minStage = 1, maxStage = 2, minSeverity = 0.4f, maxSeverity = 0.6f, minHours = 1f, maxHours = 3f };
        Require(c.Matches(1, 0.4f, 2500) && c.Matches(2, 0.59f, 7499), "Inside every bound.");
        Require(!c.Matches(0, 0.5f, 5000) && !c.Matches(3, 0.5f, 5000), "Stage bounds.");
        Require(!c.Matches(1, 0.39f, 5000) && !c.Matches(1, 0.6f, 5000), "Adjacent severity phases must not overlap.");
        Require(!c.Matches(1, 0.5f, 2499) && !c.Matches(1, 0.5f, 7500), "Hour bounds.");
        Require(new HelodConditionCriteria { minSeverity = 1f, maxSeverity = 1f }.Error() != null, "Empty range is an error.");
        Require(new AppendageModifier { spasmSeconds = 3f }.Error() != null && new AppendageModifier().Error() == null, "Modifier errors.");
    }

    private static void NothingToApplyChangesNothing()
    {
        foreach (AppendageMood mood in Enum.GetValues<AppendageMood>())
        {
            var plain = AppendageMotion.ProfileFor(mood, 0, 9);
            Require(ConditionMotion.Apply(plain, null, null, 1f).Equals(plain), "No condition: " + mood);
            Require(ConditionMotion.Apply(plain, new AppendageModifier(), new AppendageModifier(), 1f).Equals(plain),
                "Default modifiers: " + mood);
        }
    }

    private static void Stacking()
    {
        var idle = AppendageMotion.ProfileFor(AppendageMood.Idle, 0, 1);
        var ill = new AppendageModifier { earBias = -8f, tailBias = -6f, amplitude = 0.5f, speed = 0.5f, tremor = 1f, spasmSeconds = 6f, spasmDegrees = 5f };
        var drug = new AppendageModifier { earBias = 3f, amplitude = 1.5f, speed = 1.5f, tremor = 0.5f, spasmSeconds = 3f, spasmDegrees = 4f };
        var a = ConditionMotion.Apply(idle, ill, drug, 1f);
        Require(Near(a.EarBias, -5f) && Near(a.TailBias, -6f) && Near(a.TailAmp, 6f) && Near(a.TailHz, 0.5625f)
            && Near(a.Tremor, 1.5f) && a.SpasmSeconds == 3f && a.SpasmDegrees == 5f, "Disease and drug both show.");
        var b = ConditionMotion.Apply(idle, drug, ill, 1f);
        Require(Near(a.EarBias, b.EarBias) && Near(a.TailAmp, b.TailAmp) && Near(a.TailHz, b.TailHz), "Order must not matter.");

        var extreme = new AppendageModifier { earBias = -40f, tailBias = 40f, amplitude = 9f, speed = 9f, tremor = 9f, spasmSeconds = 1f, spasmDegrees = 90f };
        var e = ConditionMotion.Apply(idle, extreme, extreme, 1f);
        Require(e.EarBias == -ConditionMotion.MaxBias && e.TailBias == ConditionMotion.MaxBias
            && Near(e.TailAmp, idle.TailAmp * ConditionMotion.MaxScale) && Near(e.TailHz, idle.TailHz * ConditionMotion.MaxScale)
            && e.Tremor == ConditionMotion.MaxTremor && e.SpasmDegrees == ConditionMotion.MaxSpasm, "Limits.");
    }

    private static void HiddenBehindStrongerMoods()
    {
        var ill = new AppendageModifier { earBias = -8f, amplitude = 0.5f, tremor = 2f, spasmSeconds = 2f, spasmDegrees = 10f };
        foreach (var mood in new[] { AppendageMood.PainOrFear, AppendageMood.Sleeping })
        {
            var plain = AppendageMotion.ProfileFor(mood, 0, 1);
            Require(ConditionMotion.Apply(plain, ill, null, ConditionMotion.WeightFor(mood)).Equals(plain), mood + " hides conditions.");
        }
        var confront = AppendageMotion.ProfileFor(AppendageMood.Confronting, 0, 1);
        var half = ConditionMotion.Apply(confront, ill, null, ConditionMotion.WeightFor(AppendageMood.Confronting));
        Require(Near(half.EarBias, -22f) && Near(half.TailAmp, 2.25f) && Near(half.Tremor, 1f) && Near(half.SpasmDegrees, 5f),
            "Confrontation shows conditions at half strength.");
        Require(ConditionMotion.WeightFor(AppendageMood.CombatAlert) == 1f, "A drugged pawn in combat shows both.");
    }

    private static void TremorAndSpasms()
    {
        var calm = AppendageMotion.ProfileFor(AppendageMood.CombatAlert, 0, 4);
        var shaky = ConditionMotion.Apply(calm, new AppendageModifier { tremor = 2f }, null, 1f);
        var state = new AppendageAnimState(4);
        float low = float.MaxValue, high = float.MinValue;
        for (int t = 0; t < 600; t++)
        {
            state.Advance(t, shaky);
            low = MathF.Min(low, state.EarValue(false)); high = MathF.Max(high, state.EarValue(false));
        }
        Require(high - low > 3.5f && high - low <= 4.01f, "Tremor range " + (high - low));
        for (int t = 600; t < 800; t++) state.Advance(t, calm);
        Require(state.Tremor < 0.001f, "Tremor fades out after recovery.");

        var jerky = ConditionMotion.Apply(calm, new AppendageModifier { spasmSeconds = 4f, spasmDegrees = 12f }, null, 1f);
        state = new AppendageAnimState(4);
        int count = 0, last = -1; bool was = false, up = false, down = false; float peak = 0f;
        for (int t = 0; t < 60 * 240; t++)
        {
            state.Advance(t, jerky);
            float v = state.SpasmValue();
            peak = MathF.Max(peak, MathF.Abs(v)); up |= v > 0f; down |= v < 0f;
            bool active = v != 0f;
            if (active && !was)
            {
                if (last >= 0) Require(t - last >= 110 && t - last <= 380, "Spasm gap " + (t - last));
                last = t; count++;
            }
            was = active;
        }
        Require(count >= 45 && count <= 75, "About one spasm per 4 s, got " + count);
        Require(peak > 9f && peak <= 12f && up && down, "Spasm size and both directions, peak " + peak);
        for (int t = 60 * 240; t < 60 * 260; t++)
        {
            state.Advance(t, calm);
            if (t > 60 * 240 + 20) Require(state.SpasmValue() == 0f, "Spasms stop with the condition.");
        }
    }

    private static void TwitchesKeepTheirTiming()
    {
        var idle = AppendageMotion.ProfileFor(AppendageMood.Idle, 0, 77);
        var ill = ConditionMotion.Apply(idle, new AppendageModifier { spasmSeconds = 2f, spasmDegrees = 8f, tremor = 1f, amplitude = 0.5f }, null, 1f);
        var a = new AppendageAnimState(77); var b = new AppendageAnimState(77);
        for (int t = 0; t < 60 * 60; t++)
        {
            a.Advance(t, idle); b.Advance(t, ill);
            for (int ear = 0; ear < 2; ear++)
                Require(Near(a.TwitchValue(ear) * 0.5f, b.TwitchValue(ear)), "Conditions only scale the ear twitches.");
        }
    }

    private static void TacticalJobs()
    {
        foreach (string job in new[] { "HD_TacticalSlide", "HD_TacticalTakedown", "HD_NewTacticalBreach", "HD_NewTacticalObserve" })
            Require(AppendageMotion.IsTacticalJob(job), job + " is combat.");
        foreach (string job in new[] { "HD_DevelopOilField", "AttackStatic", "Tactical" })
            Require(!AppendageMotion.IsTacticalJob(job), job + " is not a tactical job.");
    }

    private static void FaceEvents()
    {
        var yawn = new HelodConditionFaceEvent { seconds = 10f, ticks = 90, face = new HelodConditionFace() };
        Require(yawn.Error() == null && new HelodConditionFaceEvent { seconds = 1f, ticks = 60, face = yawn.face }.Error() != null,
            "An event must fit inside its period.");
        const int periods = 300;
        int active = 0, starts = 0, together = 0; bool was = false;
        for (int t = 0; t < periods * 600; t++)
        {
            bool on = yawn.ActiveAt(t, 501, 0);
            if (on) active++;
            if (on && !was) starts++;
            if (on && yawn.ActiveAt(t, 502, 0)) together++;
            was = on;
        }
        Require(Math.Abs(starts - periods) <= 2, "One event per period, got " + starts);
        Require(Math.Abs(active - periods * 90) <= 180, "Events keep their length, got " + active);
        Require(together < active / 3, "Neighbouring pawns must not yawn together.");
    }

    // Reads the shipped defs, so a gap or overlap between stages fails here.
    private static void DiseaseStages()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Defs"))) directory = directory.Parent;
        var defs = XDocument.Load(Path.Combine(directory.FullName, "Defs/Helod/Health/Conditions_Disease.xml"))
            .Root.Elements("Helodrace.HelodConditionDef").ToList();

        Expect("Flu", null, "FeverMild", "FeverSevere", "FeverExtreme");
        Expect("Malaria", null, "FeverMild", "FeverSevere", "FeverExtreme");
        Expect("Plague", null, "FeverMild", "FeverSevere", "FeverExtreme", "FeverExtreme");
        Expect("WoundInfection", null, null, "FeverSevere", "FeverExtreme", "FeverExtreme");
        Expect("InfantIllness", null, "FeverMild", "FeverSevere", "FeverExtreme", "FeverExtreme");
        Expect("SleepingSickness", null, "SleepingSicknessMild", "SleepingSicknessMild", "SleepingSicknessSevere",
            "SleepingSicknessExtreme", "SleepingSicknessExtreme");
        Expect("Scaria", null, "Scaria");
        Expect("Scaria", "Berserk", "ScariaRage");
        Expect("Scaria", "BerserkPermanent", "ScariaRage");
        Expect("Scaria", "Wander_Sad", "Scaria");

        void Expect(string hediff, string mental, params string[] byStage)
        {
            for (int stage = 0; stage < byStage.Length; stage++)
            {
                var matches = defs.Where(d => d.Element("hediffs").Elements("li").Any(l => l.Value == hediff)
                    && (d.Element("mentalStates") == null || d.Element("mentalStates").Elements("li").Any(l => l.Value == mental))
                    && Criteria(d).Matches(stage, 0.5f, 0)).OrderByDescending(d => (int)d.Element("priority")).ToList();
                Require(matches.Count < 2 || (int)matches[0].Element("priority") > (int)matches[1].Element("priority"),
                    hediff + " stage " + stage + " is ambiguous.");
                string found = matches.FirstOrDefault()?.Element("defName").Value;
                string expected = byStage[stage] == null ? null : "HD_Condition_" + byStage[stage];
                Require(found == expected, hediff + " stage " + stage + " shows " + (found ?? "nothing") + ", expected " + (expected ?? "nothing"));
            }
        }

        static HelodConditionCriteria Criteria(XElement def)
        {
            var c = new HelodConditionCriteria();
            foreach (XElement e in def.Element("criteria")?.Elements() ?? Enumerable.Empty<XElement>())
                switch (e.Name.LocalName)
                {
                    case "minStage": c.minStage = (int)e; break;
                    case "maxStage": c.maxStage = (int)e; break;
                    default: throw new Exception("Unhandled criteria field " + e.Name);
                }
            return c;
        }
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) <= 1e-3f;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
