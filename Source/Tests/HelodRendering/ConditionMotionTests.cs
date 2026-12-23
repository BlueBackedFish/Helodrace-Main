using System;
using System.Collections.Generic;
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
        TailAlone();
        HiddenBehindStrongerMoods();
        TremorAndSpasms();
        TwitchesKeepTheirTiming();
        TacticalJobs();
        FaceEvents();
        BlinkHolding();
        DiseaseStages();
        DrugPhases();
        Console.WriteLine("PASS: condition motion (criteria, neutral, stacking, limits, mood weight, tremor, spasms, tactical jobs, face events, blinks, disease stages, drug phases).");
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

    // Handling explosives: the tail stops while the ears keep twitching.
    private static void TailAlone()
    {
        var idle = AppendageMotion.ProfileFor(AppendageMood.HappyOrSocial, 0, 1);
        var still = ConditionMotion.Apply(idle, new AppendageModifier { tailAmplitude = 0.05f, twitches = true }, null, 1f);
        Require(Near(still.TailAmp, idle.TailAmp * 0.05f) && still.EarAmp == idle.EarAmp && !idle.Twitch && still.Twitch, "Only the tail stops.");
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

    private static void BlinkHolding()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            int held = 0;
            for (int window = 0; window < 300; window++) if (HelodConditionFace.HoldsBlink(window * 600 + 5, seed)) held++;
            Require(held == 200, "Two blinks in three are held back, got " + held);
        }
    }

    private static List<XElement> LoadConditions(string file)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !Directory.Exists(Path.Combine(directory.FullName, "Defs"))) directory = directory.Parent;
        return XDocument.Load(Path.Combine(directory.FullName, file)).Root.Elements("Helodrace.HelodConditionDef").ToList();
    }

    private static HelodConditionCriteria CriteriaOf(XElement def)
    {
        var c = new HelodConditionCriteria();
        foreach (XElement e in def.Element("criteria")?.Elements() ?? Enumerable.Empty<XElement>())
            switch (e.Name.LocalName)
            {
                case "minStage": c.minStage = (int)e; break;
                case "maxStage": c.maxStage = (int)e; break;
                case "minSeverity": c.minSeverity = (float)e; break;
                case "maxSeverity": c.maxSeverity = (float)e; break;
                case "minHours": c.minHours = (float)e; break;
                case "maxHours": c.maxHours = (float)e; break;
                default: throw new Exception("Unhandled criteria field " + e.Name);
            }
        return c;
    }

    // Walks each drug through the severities and ages it really passes.
    private static void DrugPhases()
    {
        var defs = LoadConditions("Defs/Helod/Health/Conditions_BTX.xml");
        defs.AddRange(LoadConditions("Compat/BlancasDrugs/Defs/Conditions_BlancasDrugs.xml"));

        Expect("HD_BTXHigh", 0, 1f, 0f, "BTXRelief");
        Expect("HD_BTXHigh", 0, 0.98f, 0.49f, "BTXRelief");
        Expect("HD_BTXHigh", 0, 0.97f, 0.5f, null);
        Expect("HD_BTXDeficiency", 0, 0.1f, 20f, "BTXDeficiencyMinor");
        Expect("HD_BTXDeficiency", 1, 0.3f, 80f, "BTXDeficiencySevere");
        Expect("HD_BTXDeficiency", 2, 0.7f, 200f, "BTXDeficiencyCritical");
        Expect("HD_BTXAddiction", 0, 1f, 1000f, "BTXCraving");
        XElement craving = defs.Single(d => d.Element("defName").Value == "HD_Condition_BTXCraving");
        Require(craving.Element("need")?.Value == "Chemical_BTX" && (float)craving.Element("maxNeedLevel") is > 0.3f and < 1f,
            "The permanent addiction shows only when the need runs low, before the deficiency at 0.3.");

        Stimulant("Desoxyn", "DesoxynPeak", "StimulantComedown", 0.4f, "StimulantCrashHard");
        Stimulant("Benzedrine", "StimulantPeak", "StimulantComedown", 0.4f, "StimulantCrashHard");
        Stimulant("Dexedrine", "StimulantPeak", "StimulantComedown", 0.4f, "StimulantCrashLight");
        Stimulant("CocaineCola", "StimulantPeak", "CocaineColaComedown", 0.6f, "StimulantCrashLight");
        Stimulant("Modafinil", "ModafinilPeak", "StimulantComedown", 0.4f, "StimulantCrashLight");
        foreach (float severity in new[] { 1f, 0.5f, 0.05f })
        {
            Expect("BD_MorphineHigh", 0, severity, 0.1f, "Opiate");
            Expect("BD_LaudanumHigh", 0, severity, 3f, "Opiate");
            Expect("BD_FentanylHigh", 0, severity, 1f, "Fentanyl");
            Expect("BD_KetamineHigh", 0, severity, 1f, "Ketamine");
        }

        void Stimulant(string drug, string peak, string comedown, float crash, string crashed)
        {
            string high = "BD_" + drug + "High";
            Expect(high, 0, 0.9f, 0f, "StimulantOnset");
            Expect(high, 0, 0.88f, 0.5f, peak);
            Expect(high, 0, crash + 0.15f, 10f, peak);
            Expect(high, 0, crash + 0.05f, 15f, comedown);
            Expect(high, 0, crash, 20f, comedown);
            // Stage 1 is the Helod variant of the crash.
            Expect("BD_" + drug + "Crash", 1, crash - 0.01f, 20f, crashed);
            Expect("BD_" + drug + "Crash", 1, 0.01f, 40f, crashed);
        }

        void Expect(string hediff, int stage, float severity, float hours, string expected)
        {
            var matches = defs.Where(d => d.Element("hediffs").Elements("li").Any(l => l.Value == hediff)
                    && CriteriaOf(d).Matches(stage, severity, (int)MathF.Round(hours * 2500f)))
                .OrderByDescending(d => (int)d.Element("priority")).ToList();
            string at = hediff + " at " + severity + " after " + hours + " h";
            Require(matches.Count < 2 || (int)matches[0].Element("priority") > (int)matches[1].Element("priority"), at + " is ambiguous.");
            Require(matches.All(d => d.Element("slot").Value == "Drug"), at + " must use the drug slot.");
            string found = matches.FirstOrDefault()?.Element("defName").Value;
            Require(found == (expected == null ? null : "HD_Condition_" + expected), at + " shows " + (found ?? "nothing") + ", expected " + (expected ?? "nothing"));
        }
    }

    // Reads the shipped defs, so a gap or overlap between stages fails here.
    private static void DiseaseStages()
    {
        var defs = LoadConditions("Defs/Helod/Health/Conditions_Disease.xml");

        Expect("FoodPoisoning", null, "StomachAche", "StomachAche", "StomachAche");
        Expect("Hypothermia", null, null, "HypothermiaMild", "HypothermiaMild", "HypothermiaSevere", "HypothermiaSevere");
        Expect("Heatstroke", null, null, "HeatstrokeMild", "HeatstrokeMild", "HeatstrokeSevere", "HeatstrokeSevere");
        Expect("BloodLoss", null, null, null, "Weakness", "WeaknessSevere", "WeaknessSevere");
        Expect("Malnutrition", null, null, null, "Weakness", "WeaknessSevere", "WeaknessSevere");
        Expect("LungRotExposure", null, null, "LungIrritation", "LungIrritation", "LungIrritation");
        Expect("Flu", null, "FeverMild", "FeverSevere", "FeverExtreme");
        Expect("Malaria", null, "FeverMild", "FeverSevere", "FeverExtreme");
        Expect("Plague", null, "FeverMild", "FeverSevere", "FeverExtreme", "FeverExtreme");
        Expect("WoundInfection", null, null, "FeverSevere", "FeverExtreme", "FeverExtreme");
        Expect("InfantIllness", null, "FeverMild", "FeverSevere", "FeverExtreme", "FeverExtreme");
        Expect("SleepingSickness", null, "SleepingSicknessMild", "SleepingSicknessMild", "SleepingSicknessSevere",
            "SleepingSicknessExtreme", "SleepingSicknessExtreme");
        Expect("Asthma", null, "CoughMild", "CoughSevere", "CoughSevere");
        Expect("LungRot", null, "CoughMild", "CoughSevere", "CoughSevere");
        Expect("Scaria", null, "Scaria");
        Expect("Scaria", "Berserk", "ScariaRage");
        Expect("Scaria", "BerserkPermanent", "ScariaRage");
        Expect("Scaria", "Wander_Sad", "Scaria");

        defs = LoadConditions("Defs/Helod/Health/Conditions_Gas.xml");
        Expect("HD_CSGasExposure", null, "TearGasMild", "TearGasSevere", "TearGasSevere");
        Expect("HD_CNGasExposure", null, "TearGasMild", "TearGasSevere", "TearGasSevere");
        Expect("HD_AmberOilPoisoning", null, null, "AmberOilEarly", "AmberOilTwitching", "AmberOilTwitching", "AmberOilTwitching");

        defs = LoadConditions("Defs/Helod/Health/Conditions_Drugs.xml");
        Expect("AlcoholHigh", null, null, "Tipsy", "Drunk", "Drunk", "Drunk");
        Expect("Hangover", null, null, "Hangover", "Hangover");
        Expect("AlcoholAddiction", null, null, "Withdrawal");

        void Expect(string hediff, string mental, params string[] byStage)
        {
            for (int stage = 0; stage < byStage.Length; stage++)
            {
                var matches = defs.Where(d => d.Element("hediffs").Elements("li").Any(l => l.Value == hediff)
                    && (d.Element("mentalStates") == null || d.Element("mentalStates").Elements("li").Any(l => l.Value == mental))
                    && CriteriaOf(d).Matches(stage, 0.5f, 0)).OrderByDescending(d => (int)d.Element("priority")).ToList();
                Require(matches.Count < 2 || (int)matches[0].Element("priority") > (int)matches[1].Element("priority"),
                    hediff + " stage " + stage + " is ambiguous.");
                string found = matches.FirstOrDefault()?.Element("defName").Value;
                string expected = byStage[stage] == null ? null : "HD_Condition_" + byStage[stage];
                Require(found == expected, hediff + " stage " + stage + " shows " + (found ?? "nothing") + ", expected " + (expected ?? "nothing"));
            }
        }
    }

    private static bool Near(float a, float b) => MathF.Abs(a - b) <= 1e-3f;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
