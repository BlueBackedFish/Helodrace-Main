using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Xml.Linq;
using Helodrace.Ballistics;

// Combat Extended armour audit (Docs/CombatExtended_Integration.md, section 21 item E / section 22).
// Meets CE ammunition (armorPenetrationSharp in mm RHA, damageAmountBase) with the shipped Helodrace layups, using the
// same conversion the CE bridge uses: a CE round without Helodrace physics becomes the 8 g / 7.82 mm reference round
// whose RHA-equivalent penetration equals CE's value (CERoundConverter.TryConvert). Layups are read from Defs.
// Set HD_CE_AUDIT_OUT to a file path to write the markdown tables.
internal static class CombatExtendedArmorAudit
{
    private const float RefMass = 0.008f, RefDiameter = 0.00782f;

    private static Action<bool, string> check;

    private sealed class Layup
    {
        public string Name;
        public KineticLayer[] Layers;
        public bool Plate;
        public string Group;
    }

    internal sealed class CeRound
    {
        public string Name;
        public float PenMm, Damage;
        public float Blunt, SpeedCells;
        public PenetratorClass Class;
        public int Pellets = 1;
    }

    // Round with Helodrace physics at its real muzzle speed (the physical reference, not CE).
    private sealed class RealRound
    {
        public string Name;
        public float MassG, DiameterMm, Speed;
        public PenetratorClass Class;
    }

    public static void Run(string root, Action<bool, string> checkFn)
    {
        check = checkFn;
        if (root == null) return;
        string defs = Path.Combine(root, "Defs/Ballistics");
        if (!File.Exists(Path.Combine(defs, "ArmorMaterials.xml"))) return;
        Dictionary<string, KineticMaterial> materials = LoadMaterials(Path.Combine(defs, "ArmorMaterials.xml"));
        List<Layup> layups = LoadLayups(Path.Combine(defs, "ArmorLayups.xml"), materials);
        KineticMaterial rha = materials["HD_Armor_RHA"];
        Layup Find(string name) => layups.First(l => l.Name == name);

        var configs = new List<Layup>();
        void Add(Layup l, string group) { l.Group = group; configs.Add(l); }
        Layup soft2 = Find("HD_Layup_SoftHG2");
        foreach (string plate in new[] { "SAPI", "ESAPI", "RAMPART4800", "ShieldRF3" })
        {
            Layup p = Find("HD_Layup_" + plate);
            Add(new Layup { Name = plate + " (plate only)", Layers = p.Layers, Plate = true }, "plate");
            Add(new Layup { Name = plate + " + SoftHG2", Layers = p.Layers.Concat(soft2.Layers).ToArray(), Plate = true }, "plate");
        }
        foreach (string n in new[] { "SoftHG1", "SoftHG2", "ShieldHG2" })
            Add(new Layup { Name = n, Layers = Find("HD_Layup_" + n).Layers }, "soft");
        foreach (string n in new[] { "HelmetM1", "HelmetHG2", "VisorHG2" })
            Add(new Layup { Name = n, Layers = Find("HD_Layup_" + n).Layers }, "helmet");

        // CE 1.x projectile values: armorPenetrationSharp mm, armorPenetrationBlunt, speed in cells/s, damageAmountBase.
        CeRound C(string name, float pen, float blunt, float speed, float dmg, PenetratorClass cls, int pellets = 1) =>
            new CeRound { Name = name, PenMm = pen, Blunt = blunt, SpeedCells = speed, Damage = dmg, Class = cls, Pellets = pellets };
        PenetratorClass fmj = PenetratorClass.Soft, ap = PenetratorClass.HardSteel, sabot = PenetratorClass.Tungsten;
        var ce = new List<CeRound>
        {
            C("9x19 FMJ", 4f, 9.66f, 83f, 11, fmj),
            C("9x19 AP", 8f, 9.66f, 83f, 7, ap),
            C(".45 ACP FMJ", 3.5f, 10.86f, 67f, 12, fmj),
            C(".44 Mag FMJ", 6f, 23.28f, 88f, 15, fmj),
            C("5.7x28 AP", 10f, 10.98f, 129f, 6, ap),
            C("4.6x30 AP", 10f, 9.72f, 122f, 5, ap),
            C("5.56 FMJ", 6f, 34.18f, 168f, 14, fmj),
            C("5.56 AP", 12f, 34.18f, 168f, 9, ap),
            C("7.62x39 FMJ", 5.5f, 41.08f, 139f, 17, fmj),
            C("7.62x39 AP", 11f, 41.08f, 139f, 10, ap),
            C("7.62x51 FMJ", 7f, 66.72f, 156f, 20, fmj),
            C("7.62x51 AP", 14f, 66.72f, 156f, 12, ap),
            C("7.62x51 Sabot", 25f, 86.28f, 212f, 10, sabot),
            C(".338 LM AP", 22f, 134.16f, 166f, 16, ap),
            C(".50 BMG FMJ", 14f, 360.34f, 163f, 42, fmj),
            C(".50 BMG AP", 28f, 360.34f, 163f, 26, ap),
            C(".50 BMG Sabot", 49f, 462.92f, 221f, 22, sabot),
            C("20x110 AP", 28f, 869.04f, 157f, 41, ap),
            C("12ga 00 buck (per pellet)", 4f, 4.52f, 83f, 8, fmj, 9),
            C("12ga slug", 6f, 85.2f, 114f, 28, fmj),
        };
        var real = new List<RealRound>
        {
            new RealRound { Name = "9x19 FMJ @400 (NIJ II)", MassG = 8f, DiameterMm = 9f, Speed = 400f, Class = PenetratorClass.Soft },
            new RealRound { Name = ".357 Mag JSP @436 (NIJ II)", MassG = 10.2f, DiameterMm = 9.1f, Speed = 436f, Class = PenetratorClass.Soft },
            new RealRound { Name = ".44 Mag JHP @ 440", MassG = 15.6f, DiameterMm = 10.9f, Speed = 440f, Class = PenetratorClass.Soft },
            new RealRound { Name = "5.56 M193 @980", MassG = 3.56f, DiameterMm = 5.7f, Speed = 980f, Class = PenetratorClass.Soft },
            new RealRound { Name = "5.56 M855 @930", MassG = 4f, DiameterMm = 5.7f, Speed = 930f, Class = PenetratorClass.MildSteel },
            new RealRound { Name = "5.56 M855A1 @900", MassG = 4f, DiameterMm = 5.7f, Speed = 900f, Class = PenetratorClass.HardSteel },
            new RealRound { Name = "7.62 M80 @830 (NIJ III)", MassG = 9.5f, DiameterMm = 7.8f, Speed = 830f, Class = PenetratorClass.Soft },
            new RealRound { Name = "7.62 M80A1 @850", MassG = 8.4f, DiameterMm = 7.8f, Speed = 850f, Class = PenetratorClass.HardSteel },
            new RealRound { Name = ".30-06 M2 AP @880 (NIJ IV)", MassG = 10.8f, DiameterMm = 7.8f, Speed = 880f, Class = PenetratorClass.HardSteel },
            new RealRound { Name = "7.62 M993 AP @930", MassG = 8.2f, DiameterMm = 7.8f, Speed = 930f, Class = PenetratorClass.Tungsten },
            new RealRound { Name = "12.7 M2 ball @887", MassG = 42.9f, DiameterMm = 12.9f, Speed = 887f, Class = PenetratorClass.MildSteel },
            new RealRound { Name = "12.7 M8 API @887", MassG = 40.4f, DiameterMm = 12.9f, Speed = 887f, Class = PenetratorClass.HardSteel },
        };

        var sb = new StringBuilder();

        // 1. Rating of each layup: RHA-equivalent thickness against the reference round of each core class.
        sb.AppendLine("### Layup rating (mm RHA, 8 g / 7.82 mm reference round)");
        sb.AppendLine("| Layup | Soft core | Hard steel | Tungsten | areal density kg/m2 |");
        sb.AppendLine("|---|---|---|---|---|");
        foreach (Layup l in configs)
        {
            float soft = 1000f * KineticBulletModel.LayupEquivalentThickness(l.Layers, rha, PenetratorClass.Soft, RefMass, RefDiameter);
            float hard = 1000f * KineticBulletModel.LayupEquivalentThickness(l.Layers, rha, PenetratorClass.HardSteel, RefMass, RefDiameter);
            float tung = 1000f * KineticBulletModel.LayupEquivalentThickness(l.Layers, rha, PenetratorClass.Tungsten, RefMass, RefDiameter);
            float areal = l.Layers.Sum(x => x.Material.DensityKgM3 * x.ThicknessM);
            sb.AppendLine($"| {l.Name} | {soft:0.0} | {hard:0.0} | {tung:0.0} | {areal:0.0} |");
        }
        sb.AppendLine();

        // 2. CE ammunition through the converter against every layup.
        sb.AppendLine("### CE rounds, bridge conversion (kinetic energy from CE blunt penetration, muzzle speed from CE speed), normal incidence, no scatter");
        sb.AppendLine("Cell: S = stopped, P = perforated; first number = V / V_limit (margin; >1 perforates), second = body damage "
            + "after the layup (stopped: CE damage x traumaTransfer of the stopping layer; perforated: damage x sqrt(E_out/E_in)); "
            + "for pellets the figure is per pellet.");
        sb.AppendLine();
        sb.Append("| CE round (pen mm, dmg) | m/s, g, mm |");
        foreach (Layup l in configs) sb.Append(" " + l.Name + " |");
        sb.AppendLine();
        sb.Append("|---|---|");
        foreach (Layup l in configs) sb.Append("---|");
        sb.AppendLine();
        var bridge = new Dictionary<(string, string), (bool perf, float margin, float dmg)>();
        foreach (CeRound r in ce)
        {
            (float mass, float diameter, float speed) = KineticRound(r);
            PenetratorClass cls = CoreClass(r.Class, mass);
            sb.Append($"| {r.Name} ({r.PenMm:0.#} mm, {r.Damage:0}) | {speed:0}, {mass * 1000f:0.0}, {diameter * 1000f:0.0} |");
            foreach (Layup l in configs)
            {
                var res = Meet(l, cls, mass, diameter, speed, r.Damage);
                bridge[(r.Name, l.Name)] = res;
                sb.Append(" " + Cell(res) + " |");
            }
            sb.AppendLine();
        }
        sb.AppendLine();

        // 3. Rounds with real physics at real speed, same layups.
        sb.AppendLine("### Physical rounds at real muzzle speed (Helodrace physics, no CE conversion)");
        sb.AppendLine();
        sb.Append("| Round | KE J |");
        foreach (Layup l in configs) sb.Append(" " + l.Name + " |");
        sb.AppendLine();
        sb.Append("|---|---|");
        foreach (Layup l in configs) sb.Append("---|");
        sb.AppendLine();
        var physical = new Dictionary<(string, string), (bool perf, float margin, float dmg)>();
        foreach (RealRound r in real)
        {
            float ke = 0.5f * r.MassG * 0.001f * r.Speed * r.Speed;
            sb.Append($"| {r.Name} | {ke:0} |");
            foreach (Layup l in configs)
            {
                var res = Meet(l, r.Class, r.MassG * 0.001f, r.DiameterMm * 0.001f, r.Speed, 1f);
                physical[(r.Name, l.Name)] = res;
                sb.Append($" {(res.perf ? "P" : "S")} {res.margin:0.00} |");
            }
            sb.AppendLine();
        }
        sb.AppendLine();

        // 4. What CE pen (mm RHA) a physical round is worth through the same reference conversion, against what the physical
        // round does, so a CE number can be compared with Helodrace's: the RHA equivalent of the real round, and the
        // reference-round speed the bridge would need.
        sb.AppendLine("### Physical round RHA equivalent (what CE armorPenetrationSharp it should carry)");
        sb.AppendLine("| Round | RHA-equivalent mm (own mass/calibre) | same, as 8 g / 7.82 mm reference round |");
        sb.AppendLine("|---|---|---|");
        foreach (RealRound r in real)
        {
            float own = 1000f * KineticBulletModel.EquivalentThickness(rha, r.Class, r.Speed, r.MassG * 0.001f, r.DiameterMm * 0.001f);
            float asRef = 1000f * KineticBulletModel.EquivalentThickness(rha, r.Class, r.Speed, RefMass, RefDiameter);
            sb.AppendLine($"| {r.Name} | {own:0.0} | {asRef:0.0} |");
        }

        string outPath = Environment.GetEnvironmentVariable("HD_CE_AUDIT_OUT");
        if (!string.IsNullOrEmpty(outPath)) File.WriteAllText(outPath, sb.ToString());

        Regression(bridge, physical, rha, configs);
    }

    /// <summary>Mirror of CERoundConverter.KineticGeometryOf (Helodrace-CombatExtended): mass, calibre and speed from CE data.</summary>
    internal static (float massKg, float diameterM, float speed) KineticRound(CeRound r)
    {
        float speed = r.SpeedCells * 5f;
        float energy = r.Blunt * 51.6f;
        float mass = 2f * energy / (speed * speed);
        float diameterMm = speed < 600f ? 9f * MathF.Pow(mass / 0.008f, 1f / 3f) : 5.7f * MathF.Pow(mass / 0.004f, 1f / 3f);
        return (mass, diameterMm * 0.001f, speed);
    }

    /// <summary>Mirror of CERoundConverter.CoreClassForMass: heavy ball has a mild-steel core.</summary>
    internal static PenetratorClass CoreClass(PenetratorClass ammoClass, float massKg) =>
        ammoClass == PenetratorClass.Soft && massKg >= 0.030f ? PenetratorClass.MildSteel : ammoClass;

    private static string Cell((bool perf, float margin, float dmg) r) =>
        $"{(r.perf ? "P" : "S")} {r.margin:0.00} / {r.dmg:0.0}";

    /// <summary>One round through one layup at normal incidence without scatter.</summary>
    private static (bool perf, float margin, float dmg) Meet(Layup layup, PenetratorClass cls, float mass, float diameter,
        float speed, float damage)
    {
        float limit = KineticBulletModel.LayupLimitVelocity(layup.Layers, cls, mass, diameter);
        var state = PenetratorState.Projectile(PenetrationMechanism.KineticBullet, mass, new Vector3(0, 0, -speed), 0f, diameter);
        // Scatter off: copy the layers with scatter-free materials is not needed, ResolveLayup rolls scatter; use the
        // deterministic limit for the verdict and a scatter-free residual walk for the energy.
        bool perf = speed > limit;
        float dmg;
        if (!perf)
        {
            int stop = StoppingLayer(layup.Layers, cls, mass, diameter, speed);
            dmg = damage * layup.Layers[Math.Clamp(stop, 0, layup.Layers.Length - 1)].Material.TraumaTransfer;
        }
        else
        {
            float eIn = state.KineticEnergyJ;
            float eOut = ResidualEnergy(layup.Layers, cls, mass, diameter, speed);
            dmg = damage * KineticBulletModel.WoundFactor(eIn, eOut);
        }
        return (perf, limit > 0f ? speed / limit : 99f, dmg);
    }

    private static int StoppingLayer(KineticLayer[] layers, PenetratorClass cls, float mass, float diameter, float speed)
    {
        float v = speed;
        for (int i = 0; i < layers.Length; i++)
        {
            KineticMaterial m = layers[i].Material;
            float lim = KineticBulletModel.LimitVelocity(m, cls, KineticBulletModel.LosArealDensity(m, layers[i].ThicknessM, 0f, 1f), mass, diameter);
            if (v <= lim) return i;
            v = MathF.Sqrt(v * v - lim * lim);
            if (m.Family == ArmorMaterialFamily.Ceramic) { mass *= 1f - m.Erosion(cls); diameter *= m.Mushroom(cls); }
        }
        return layers.Length - 1;
    }

    private static float ResidualEnergy(KineticLayer[] layers, PenetratorClass cls, float mass, float diameter, float speed)
    {
        float v = speed;
        for (int i = 0; i < layers.Length; i++)
        {
            KineticMaterial m = layers[i].Material;
            float lim = KineticBulletModel.LimitVelocity(m, cls, KineticBulletModel.LosArealDensity(m, layers[i].ThicknessM, 0f, 1f), mass, diameter);
            if (v <= lim) return 0f;
            v = MathF.Sqrt(v * v - lim * lim);
            if (m.Family == ArmorMaterialFamily.Ceramic) { mass *= 1f - m.Erosion(cls); diameter *= m.Mushroom(cls); }
        }
        return 0.5f * mass * v * v;
    }

    private static Dictionary<string, KineticMaterial> LoadMaterials(string path)
    {
        var result = new Dictionary<string, KineticMaterial>();
        foreach (XElement e in XDocument.Load(path).Root.Elements())
        {
            string name = (string)e.Element("defName");
            if (name == null || e.Element("ballisticLimitCoefficient") == null) continue;
            float[] Four(string tag, float fallback)
            {
                XElement x = e.Element(tag);
                if (x == null) return new[] { fallback, fallback, fallback, fallback };
                float V(string n) => x.Element(n) == null ? fallback : float.Parse((string)x.Element(n), System.Globalization.CultureInfo.InvariantCulture);
                return new[] { V("soft"), V("mildSteel"), V("hardSteel"), V("tungsten") };
            }
            float F(string tag, float fallback) => e.Element(tag) == null ? fallback
                : float.Parse((string)e.Element(tag), System.Globalization.CultureInfo.InvariantCulture);
            var family = (ArmorMaterialFamily)Enum.Parse(typeof(ArmorMaterialFamily), (string)e.Element("family"));
            result[name] = new KineticMaterial(name, family, F("densityKgM3", 1000f), Four("ballisticLimitCoefficient", 0f),
                Four("coreErosion", 0f), Four("coreMushroom", 1f), F("limitScatter", 0f), F("traumaTransfer", 0.2f), F("wearPerJoule", 0f));
        }
        return result;
    }

    private static List<Layup> LoadLayups(string path, Dictionary<string, KineticMaterial> materials)
    {
        var result = new List<Layup>();
        foreach (XElement e in XDocument.Load(path).Root.Elements())
        {
            string name = (string)e.Element("defName");
            if (name == null) continue;
            var layers = e.Element("layers").Elements("li").Select(li => new KineticLayer(
                materials[(string)li.Element("material")],
                float.Parse((string)li.Element("thicknessMillimeters"), System.Globalization.CultureInfo.InvariantCulture) * 0.001f)).ToArray();
            result.Add(new Layup { Name = name, Layers = layers });
        }
        return result;
    }

    private static void Regression(Dictionary<(string, string), (bool perf, float margin, float dmg)> bridge,
        Dictionary<(string, string), (bool perf, float margin, float dmg)> physical, KineticMaterial rha, List<Layup> configs)
    {
        // Verdicts of the section 25 decisions (A: kinetic-energy conversion, D: enhanced ceramic, E: AP display rating).
        void Stops(string round, params string[] layups)
        {
            foreach (string l in layups) check(!bridge[(round, l)].perf, l + " stops CE " + round + " (" + bridge[(round, l)].margin.ToString("0.00") + ")");
        }
        void Perforated(string round, params string[] layups)
        {
            foreach (string l in layups) check(bridge[(round, l)].perf, l + " is perforated by CE " + round + " (" + bridge[(round, l)].margin.ToString("0.00") + ")");
        }
        string[] plates = { "SAPI + SoftHG2", "ESAPI + SoftHG2", "RAMPART4800 + SoftHG2", "ShieldRF3 + SoftHG2" };

        // E1: HG-class soft panels and the HG2 helmet stop CE pistol and buckshot rounds, not rifle rounds or pistol AP.
        foreach (string r in new[] { "9x19 FMJ", ".45 ACP FMJ", "12ga 00 buck (per pellet)" }) Stops(r, "SoftHG2", "HelmetHG2");
        Stops("9x19 FMJ", "SoftHG1");
        foreach (string r in new[] { "9x19 AP", "5.7x28 AP", "5.56 FMJ", "7.62x51 FMJ", "12ga slug" }) Perforated(r, "SoftHG1", "SoftHG2", "HelmetHG2");
        // Pistol-class AP and rifle FMJ never get through a plate over its soft panel.
        foreach (string r in new[] { "9x19 AP", "5.7x28 AP", "4.6x30 AP", "5.56 FMJ", "7.62x39 FMJ", "7.62x51 FMJ", "12ga slug" })
            Stops(r, plates);
        // E3: ESAPI/RAMPART stop M2 AP-class rifle AP; SAPI does not; RF3 plates stop it with margin.
        foreach (string r in new[] { "5.56 AP", "7.62x39 AP", "7.62x51 AP" }) Stops(r, "ESAPI + SoftHG2", "RAMPART4800 + SoftHG2", "ShieldRF3 + SoftHG2");
        Perforated("7.62x51 AP", "SAPI + SoftHG2");
        check(bridge[("7.62x51 AP", "ESAPI + SoftHG2")].margin <= 0.92f, "ESAPI margin on 7.62x51 AP is at most 0.92");
        check(bridge[("7.62x51 AP", "RAMPART4800 + SoftHG2")].margin <= 0.92f, "RAMPART margin on 7.62x51 AP is at most 0.92");
        // Tungsten and heavy rounds still beat plates; only the RF3 shield stops nothing heavier than rifle AP.
        Perforated("7.62x51 Sabot", plates);
        Perforated(".50 BMG AP", plates);
        Perforated("20x110 AP", plates);
        // E2: the converted .50 ball behaves like Helodrace's M2 ball against every plate.
        Perforated(".50 BMG FMJ", "SAPI + SoftHG2", "ESAPI + SoftHG2", "RAMPART4800 + SoftHG2");
        Stops(".50 BMG FMJ", "ShieldRF3 + SoftHG2");

        // The converted rounds agree with their physical counterparts (own mass, calibre, speed) on every layup that is not
        // on the edge: conversion no longer changes the verdict.
        var pairs = new[]
        {
            ("9x19 FMJ", "9x19 FMJ @400 (NIJ II)"), ("5.56 FMJ", "5.56 M193 @980"), ("7.62x51 FMJ", "7.62 M80 @830 (NIJ III)"),
            ("7.62x51 AP", ".30-06 M2 AP @880 (NIJ IV)"), (".50 BMG FMJ", "12.7 M2 ball @887"), (".50 BMG AP", "12.7 M8 API @887")
        };
        foreach (var (ceName, realName) in pairs)
        {
            foreach (Layup l in configs)
            {
                var a = bridge[(ceName, l.Name)];
                var b = physical[(realName, l.Name)];
                if (Math.Abs(a.margin - 1f) < 0.12f || Math.Abs(b.margin - 1f) < 0.12f) continue;
                check(a.perf == b.perf, "CE " + ceName + " and physical " + realName + " agree on " + l.Name
                    + " (" + a.margin.ToString("0.00") + " vs " + b.margin.ToString("0.00") + ")");
            }
        }

        // E4: the display rating (hard-steel core reference) is honest for AP rounds: a plate whose rating reaches a CE AP
        // round's penetration stops it over its soft panel.
        float Display(string layupName)
        {
            Layup l = configs.First(c => c.Name == layupName);
            return 1000f * KineticBulletModel.LayupEquivalentThickness(l.Layers, rha, PenetratorClass.HardSteel, RefMass, RefDiameter);
        }
        var apRounds = new[] { ("5.56 AP", 12f), ("7.62x39 AP", 11f), ("7.62x51 AP", 14f), ("9x19 AP", 8f), ("5.7x28 AP", 10f) };
        foreach (string plate in new[] { "SAPI", "ESAPI", "RAMPART4800", "ShieldRF3" })
        {
            float rating = Display(plate + " (plate only)");
            foreach (var (round, pen) in apRounds)
                if (rating >= pen) Stops(round, plate + " + SoftHG2");
        }
        check(Display("ESAPI (plate only)") >= 14f && Display("RAMPART4800 (plate only)") >= 14f, "RF3-class plates are rated for 14 mm AP");
        check(Display("SAPI (plate only)") < 12f, "SAPI is not rated for 12 mm AP");
        check(Display("ShieldRF3 (plate only)") > Display("RAMPART4800 (plate only)")
            && Display("RAMPART4800 (plate only)") > Display("ESAPI (plate only)")
            && Display("ESAPI (plate only)") > Display("SAPI (plate only)")
            && Display("SAPI (plate only)") > Display("SoftHG2") && Display("SoftHG2") > Display("SoftHG1"),
            "Display ratings follow the protection levels");
    }
}
