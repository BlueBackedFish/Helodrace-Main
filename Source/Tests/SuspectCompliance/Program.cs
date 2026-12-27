using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Helodrace.Foundation.Suspects;

internal static class Program
{
    private const int Interval = 30;
    private static int checks;

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private delegate void Change(ref SuspectReadings r);

    // An ordinary armed suspect facing a plainly dressed, armed and moderately persuasive commander.
    private static SuspectReadings Plain() => new SuspectReadings
    {
        Resistance = 0.5f, Armed = true, CanFlee = true, CanFight = true,
        CommanderArmed = true, WeaponAimed = true, Proximity = 0.6f, Voice = 0.5f, Visibility = 1f, Audibility = 1f
    };

    private static SuspectReadings Dressed()
    {
        SuspectReadings r = Plain();
        r.Uniform = 0.9f; r.BodyArmor = 1f; r.Helmet = 1f; r.FaceCover = 1f;
        return r;
    }

    private static T Fill<T>(XElement node) where T : new()
    {
        object value = new T();
        FieldInfo[] fields = typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance);
        foreach (XElement element in node.Elements())
        {
            FieldInfo field = fields.SingleOrDefault(f => f.Name == element.Name.LocalName);
            Check(field != null, "Unknown field in XML: " + element.Name);
            field.SetValue(value, field.FieldType == typeof(int) ? int.Parse(element.Value, CultureInfo.InvariantCulture)
                : (object)float.Parse(element.Value, CultureInfo.InvariantCulture));
        }
        foreach (FieldInfo field in fields) Check(node.Element(field.Name) != null, "Weight missing from XML: " + field.Name);
        return (T)value;
    }

    private static void Factors(SuspectWeights w)
    {
        void Moves(string name, int direction, SuspectFactor factor, Change change)
        {
            SuspectReadings before = Plain(), after = Plain();
            change(ref after);
            SuspectAssessment a = SuspectCompliance.Assess(before, w), b = SuspectCompliance.Assess(after, w);
            Check(Math.Sign(b.Score - a.Score) == direction, name + " moves the score the wrong way.");
            Check(Math.Abs(b.Score - a.Score - (b[factor] - a[factor])) < 1e-5f, name + " must act only through its own factor.");
        }
        Moves("Resistance", -1, SuspectFactor.Resistance, (ref SuspectReadings r) => r.Resistance = 1f);
        Moves("Fortitude", -1, SuspectFactor.Fortitude, (ref SuspectReadings r) => r.Fortitude = 0.8f);
        Moves("Weak nerves", 1, SuspectFactor.Fortitude, (ref SuspectReadings r) => r.Fortitude = -0.8f);
        Moves("Traits", 1, SuspectFactor.Traits, (ref SuspectReadings r) => r.TraitWill = 0.8f);
        Moves("Psychic sensitivity", 1, SuspectFactor.PsychicSensitivity, (ref SuspectReadings r) => r.PsychicSensitivity = 0.8f);
        Moves("Psychic deafness", -1, SuspectFactor.PsychicSensitivity, (ref SuspectReadings r) => r.PsychicSensitivity = -1f);
        Moves("Suppression", 1, SuspectFactor.Suppression, (ref SuspectReadings r) => r.Suppression = 0.8f);
        Moves("Pain", 1, SuspectFactor.Pain, (ref SuspectReadings r) => r.Pain = 0.5f);
        Moves("Injury", 1, SuspectFactor.Injury, (ref SuspectReadings r) => r.Injury = 0.5f);
        Moves("Unarmed", 1, SuspectFactor.Unarmed, (ref SuspectReadings r) => r.Armed = false);
        Moves("Outnumbered", 1, SuspectFactor.Outnumbered, (ref SuspectReadings r) => r.Outnumbered = 0.6f);
        Moves("Outnumbering", -1, SuspectFactor.Outnumbered, (ref SuspectReadings r) => r.Outnumbered = -0.6f);
        Moves("Stimulants", -1, SuspectFactor.Stimulants, (ref SuspectReadings r) => r.Stimulants = 1f);
        Moves("Sedatives", 1, SuspectFactor.Sedatives, (ref SuspectReadings r) => r.Sedatives = 1f);
        Moves("Intoxication", -1, SuspectFactor.Intoxication, (ref SuspectReadings r) => r.Intoxication = 1f);
        Moves("Withdrawal", 1, SuspectFactor.Withdrawal, (ref SuspectReadings r) => r.Withdrawal = 1f);
        Moves("Uniform", 1, SuspectFactor.Uniform, (ref SuspectReadings r) => r.Uniform = 0.9f);
        Moves("Undressed", -1, SuspectFactor.Uniform, (ref SuspectReadings r) => r.Uniform = -0.5f);
        Moves("Body armor", 1, SuspectFactor.BodyArmor, (ref SuspectReadings r) => r.BodyArmor = 1f);
        Moves("Helmet", 1, SuspectFactor.Helmet, (ref SuspectReadings r) => r.Helmet = 1f);
        Moves("Face cover", 1, SuspectFactor.FaceCover, (ref SuspectReadings r) => r.FaceCover = 1f);
        Moves("Lowered weapon", -1, SuspectFactor.WeaponDrawn, (ref SuspectReadings r) => r.WeaponAimed = false);
        Moves("No weapon", -1, SuspectFactor.WeaponDrawn, (ref SuspectReadings r) => r.CommanderArmed = false);
        Moves("Proximity", 1, SuspectFactor.Proximity, (ref SuspectReadings r) => r.Proximity = 1f);
        Moves("Voice", 1, SuspectFactor.Voice, (ref SuspectReadings r) => r.Voice = 1f);
        Moves("Deafness", -1, SuspectFactor.Voice, (ref SuspectReadings r) => r.Audibility = 0f);
        Moves("Commitment", 1, SuspectFactor.Committed, (ref SuspectReadings r) => r.Committed = true);

        // Clothing means nothing to someone who cannot see it.
        SuspectReadings hidden = Dressed();
        hidden.Visibility = 0f;
        SuspectAssessment blind = SuspectCompliance.Assess(hidden, w);
        foreach (SuspectFactor factor in new[] { SuspectFactor.Uniform, SuspectFactor.BodyArmor, SuspectFactor.Helmet, SuspectFactor.FaceCover, SuspectFactor.WeaponDrawn })
            Check(blind[factor] == 0f, factor + " must need sight.");
        SuspectReadings dressed = Dressed();
        SuspectAssessment sum = SuspectCompliance.Assess(dressed, w);
        Check(Math.Abs(sum.Base + sum.Contributions.Sum() - sum.Score) < 1e-5f, "The breakdown must add up to the score.");
        float plainPressure = SuspectCompliance.Assess(Plain(), w).TargetPressure;
        Check(sum.TargetPressure > plainPressure + 0.25f, "Attire must matter: " + plainPressure + " -> " + sum.TargetPressure);
        Check(plainPressure < w.complyAt && sum.TargetPressure > w.complyAt,
            "An average suspect should yield to a fully equipped commander but not to one in plain clothes.");

        // Aggression and flight.
        SuspectReadings stimulated = Plain(), cornered = Plain(), sedated = Plain(), pacifist = Plain();
        stimulated.Stimulants = 1f; cornered.CanFlee = false; sedated.Sedatives = 1f; pacifist.CanFight = false;
        float aggression = SuspectCompliance.Assess(Plain(), w).Aggression;
        Check(SuspectCompliance.Assess(stimulated, w).Aggression > aggression, "Stimulants must raise aggression.");
        Check(SuspectCompliance.Assess(cornered, w).Aggression > aggression && SuspectCompliance.Assess(cornered, w).Flight == 0f, "Cornered suspects fight.");
        Check(SuspectCompliance.Assess(sedated, w).Aggression < aggression, "Sedatives must lower aggression.");
        Check(SuspectCompliance.Assess(pacifist, w).Aggression == 0f, "Nonviolent suspects never attack.");
        Check(SuspectCompliance.Outnumbered(1, 1) == 0f && SuspectCompliance.Outnumbered(5, 1) > 0.6f && SuspectCompliance.Outnumbered(0, 3) == -1f, "Numbers.");
        Check(SuspectCompliance.ProximityOf(2, 4, 14) == 1f && SuspectCompliance.ProximityOf(14, 4, 14) == 0f, "Proximity.");
        Check(SuspectCompliance.FortitudeOf(0.35f, 0.35f) == 0f && SuspectCompliance.FortitudeOf(0.17f, 0.35f) > 0.9f
            && SuspectCompliance.FortitudeOf(0.5f, 0.35f) < -0.8f, "Fortitude from the break threshold.");
    }

    private static void Attire(AttireRules rules)
    {
        var uniform = new AttirePiece { Torso = true, Legs = true, Uniform = 1f, Condition = 1f };
        var vest = new AttirePiece { Torso = true, SharpArmor = 0.85f, Condition = 1f };
        var shield = new AttirePiece { Torso = true, Protective = true, Condition = 1f };
        var helmet = new AttirePiece { Head = true, SharpArmor = 0.85f, Condition = 1f };
        var hat = new AttirePiece { Head = true, SharpArmor = 0.1f, Condition = 1f };
        var mask = new AttirePiece { Eyes = true, Mouth = true, Condition = 1f };
        var rags = uniform; rags.Condition = 0.1f;
        AttireReading full = SuspectAttire.Read(new[] { uniform, vest, helmet, mask }, rules);
        Check(full.Uniform == 1f && full.BodyArmor == 1f && full.Helmet == 1f && full.FaceCover == 1f, "Full kit.");
        Check(SuspectAttire.Read(Array.Empty<AttirePiece>(), rules).Uniform < 0f, "Undressed commander loses authority.");
        Check(SuspectAttire.Read(new[] { vest }, rules).Uniform == 0f, "Armour alone is no uniform.");
        Check(SuspectAttire.Read(new[] { shield }, rules).BodyArmor > 0.5f, "A shield is protective whatever its stat.");
        Check(SuspectAttire.Read(new[] { hat }, rules).Helmet == 0f, "A hat is no helmet.");
        Check(SuspectAttire.Read(new[] { rags }, rules).Uniform < 0.6f, "A ragged uniform commands less.");
    }

    private struct Tally { public int Complied, Feigned, Attacked, Fled, Resisted; public float Seconds; }

    /// <summary>Runs an order for a minute with random rolls and records the first decisive outcome.</summary>
    private static Tally Simulate(SuspectReadings r, SuspectWeights w, int runs = 4000)
    {
        var random = new Random(7);
        var tally = new Tally();
        for (int run = 0; run < runs; run++)
        {
            var status = new SuspectStatus { State = SuspectState.Unconfronted };
            SuspectAssessment a = SuspectCompliance.Assess(r, w);
            status = SuspectCompliance.Confront(status, a, w);
            bool decided = false;
            for (int tick = 0; tick < 3600 && !decided; tick += Interval)
            {
                status = SuspectCompliance.Step(status, a, Situation(r, true, random), w);
                decided = true;
                if (status.State == SuspectState.Complying) { tally.Complied++; tally.Seconds += tick / 60f; if (status.Feigned) tally.Feigned++; }
                else if (status.State == SuspectState.Attacking) tally.Attacked++;
                else if (status.State == SuspectState.Fleeing) tally.Fled++;
                else decided = false;
            }
            if (!decided) tally.Resisted++;
        }
        tally.Seconds /= Math.Max(1, tally.Complied);
        return tally;
    }

    private static SuspectSituation Situation(SuspectReadings r, bool commanded, Random random) => new SuspectSituation
    {
        Commanded = commanded, Watched = commanded, Armed = r.Armed, CanFlee = r.CanFlee, CanFight = r.CanFight,
        WeaponAimed = r.WeaponAimed, Resistance = r.Resistance, Ticks = Interval,
        Roll = random == null ? 0.9999f : (float)random.NextDouble(), SecondRoll = random == null ? 0.9999f : (float)random.NextDouble()
    };

    private static void Behaviour(SuspectWeights w)
    {
        // No dice: pressure alone moves the state, both ways.
        SuspectReadings r = Dressed();
        SuspectAssessment a = SuspectCompliance.Assess(r, w);
        var status = SuspectCompliance.Confront(new SuspectStatus { State = SuspectState.Unconfronted }, a, w);
        Check(status.State == SuspectState.Hesitating && status.Pressure > 0f && status.Pressure < w.complyAt, "The first order startles but does not decide.");
        var seen = new List<SuspectState>();
        for (int i = 0; i < 60 && status.State != SuspectState.Surrendered; i++)
        {
            status = SuspectCompliance.Step(status, a, Situation(r, true, null), w);
            if (seen.Count == 0 || seen[^1] != status.State) seen.Add(status.State);
        }
        Check(seen.SequenceEqual(new[] { SuspectState.Hesitating, SuspectState.Complying, SuspectState.Surrendered }), "Order: " + string.Join(",", seen));
        Check(!status.Feigned, "A high roll is an honest surrender.");

        SuspectReadings nobody = r;
        nobody.Uniform = nobody.BodyArmor = nobody.Helmet = nobody.FaceCover = 0f; nobody.CommanderArmed = false; nobody.Voice = nobody.Proximity = 0f;
        nobody.Committed = true;
        SuspectAssessment alone = SuspectCompliance.Assess(nobody, w);
        int ticks = 0;
        while (status.State == SuspectState.Surrendered && ticks < 60000) { status = SuspectCompliance.Step(status, alone, Situation(nobody, false, null), w); ticks += Interval; }
        Check(status.State == SuspectState.Fleeing && ticks >= w.relapseMinTicks && ticks < 15000, "An unguarded suspect must eventually run: " + ticks);
        for (int i = 0; i < 80 && status.State == SuspectState.Fleeing; i++) status = SuspectCompliance.Step(status, a, Situation(r, true, null), w);
        Check(status.State == SuspectState.Complying, "A fleeing suspect can still be stopped by pressure.");

        // False surrender.
        var feigned = new SuspectStatus { State = SuspectState.Surrendered, Feigned = true, Pressure = 0.7f };
        SuspectSituation near = Situation(r, true, null); near.OpponentAdjacent = true; near.Roll = 0f;
        Check(SuspectCompliance.Step(feigned, a, near, w).State == SuspectState.Attacking, "A false surrender strikes at arm's reach.");
        near.Roll = 0.10f; near.OpponentAdjacent = false;
        Check(SuspectCompliance.Step(feigned, a, near, w).State == SuspectState.Surrendered, "Covered from a distance it holds.");
        var honest = feigned; honest.Feigned = false; near.Roll = 0f; near.OpponentAdjacent = true;
        Check(SuspectCompliance.Step(honest, a, near, w).State == SuspectState.Surrendered, "An honest surrender never strikes.");
        SuspectSituation helpless = near; helpless.CanFight = false;
        Check(!SuspectCompliance.Step(feigned, a, helpless, w).Feigned, "A suspect unable to fight cannot trick anyone.");
        Check(SuspectCompliance.FeignChance(1f, 1f, 0.6f, w) > SuspectCompliance.FeignChance(0f, 0f, 0.6f, w), "Defiant suspects lie more.");

        // Untouched states stay untouched whatever is rolled.
        foreach (SuspectState idle in new[] { SuspectState.None, SuspectState.Unconfronted, SuspectState.Restrained })
            Check(SuspectCompliance.Step(new SuspectStatus { State = idle }, a, near, w).State == idle, idle + " must not move on its own.");

        // Many rolls: every outcome exists and shifts the right way.
        SuspectReadings defiant = Plain(); defiant.Resistance = 0.85f; defiant.Stimulants = 0.8f;
        SuspectReadings beaten = Dressed(); beaten.Suppression = 0.8f; beaten.Resistance = 0.2f;
        SuspectReadings calm = Plain(); calm.WeaponAimed = false;
        var rows = new (string name, Tally t)[] { ("plain", Simulate(Plain(), w)), ("plain, weapon lowered", Simulate(calm, w)),
            ("full kit", Simulate(Dressed(), w)), ("defiant on stimulants", Simulate(defiant, w)), ("suppressed, full kit", Simulate(beaten, w)) };
        foreach ((string name, Tally t) in rows)
            Console.WriteLine($"  {name,-24} comply {t.Complied / 40f,5:0.0}% (false {t.Feigned / 40f,4:0.0}%, {t.Seconds:0.0}s)  attack {t.Attacked / 40f,5:0.0}%  flee {t.Fled / 40f,5:0.0}%  hold out {t.Resisted / 40f,5:0.0}%");
        Tally plain = rows[0].t, lowered = rows[1].t, kit = rows[2].t, high = rows[3].t, sure = rows[4].t;
        Check(kit.Complied > plain.Complied && sure.Complied >= kit.Complied && high.Complied < 40, "Compliance ordering.");
        Check(high.Attacked > plain.Attacked && lowered.Attacked < plain.Attacked, "Stimulants provoke, a lowered weapon calms.");
        Check(kit.Feigned > 0 && plain.Fled > 0 && plain.Attacked > 0 && plain.Resisted > 0, "Every outcome must be reachable.");
    }

    private static void Texts(string root)
    {
        var languages = new[] { "English", "Korean (한국어)" }.Select(language => XDocument.Load(
            Path.Combine(root, "Languages", language, "Keyed/SuspectCompliance.xml")).Root.Elements().ToDictionary(e => e.Name.LocalName, e => e.Value)).ToArray();
        Check(languages[0].Keys.ToHashSet().SetEquals(languages[1].Keys), "Both languages must have the same keys.");
        foreach (string key in languages[0].Keys)
            for (int i = 0; i < 4; i++)
                Check(languages[0][key].Contains("{" + i + "}") == languages[1][key].Contains("{" + i + "}"), "Arguments differ: " + key);
        foreach (SuspectFactor factor in Enum.GetValues<SuspectFactor>()) Check(languages[0].ContainsKey("HD_Suspect_Factor_" + factor), "No text for " + factor);
        foreach (SuspectState state in Enum.GetValues<SuspectState>().Where(s => s != SuspectState.None))
            Check(languages[0].ContainsKey("HD_Suspect_State_" + state), "No text for " + state);
        var jobs = XDocument.Load(Path.Combine(root, "Defs/Foundation/SuspectCompliance.xml")).Root.Elements("JobDef").Select(j => (string)j.Element("defName"));
        var translated = XDocument.Load(Path.Combine(root, "Languages/Korean (한국어)/DefInjected/JobDef/SuspectCompliance.xml")).Root.Elements().Select(e => e.Name.LocalName);
        Check(jobs.Select(j => j + ".reportString").ToHashSet().SetEquals(translated), "Every job report must be translated.");
    }

    private static void Main()
    {
        DirectoryInfo root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Defs"))) root = root.Parent;
        Check(root != null, "Repository root not found.");
        XElement def = XDocument.Load(Path.Combine(root.FullName, "Defs/Foundation/SuspectCompliance.xml")).Root
            .Element("Helodrace.Foundation.Suspects.SuspectComplianceDef");
        SuspectWeights weights = Fill<SuspectWeights>(def.Element("weights"));
        Factors(weights);
        Attire(Fill<AttireRules>(def.Element("attire")));
        Behaviour(weights);
        Texts(root.FullName);
        Console.WriteLine("PASS: " + checks + " suspect compliance checks.");
    }
}
