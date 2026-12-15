using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Helodrace.ModernWar;
using Helodrace.ModernWar.ModularGraph;
using Verse;

// Graph-modded AR-15 parts through the production stat converter: each part swapped into the
// factory M4A1 moves the stats the way the real part would.
internal static partial class Program
{
    private const string GraphPartClass = "Helodrace.ModernWar.ModularGraph.GraphWeaponPartDef";
    private static readonly Type GraphStats = typeof(GraphWeaponStats);

    private static GraphWeaponPartDef GraphPart(string name)
    {
        XElement xml = definitions[name];
        var part = Bare<GraphWeaponPartDef>();
        part.defName = name;
        part.slot = xml.Element("slot").Value;
        part.massKg = Number(xml.Element("massKg"));
        part.barrelLengthInches = Number(xml.Element("barrelLengthInches"));
        if (xml.Element("internalStats") != null)
            part.internalStats = (ModularWeaponInternalStats)Parse(typeof(ModularWeaponInternalStats), xml.Element("internalStats"));
        if (xml.Element("stock") != null)
            part.stock = (ModularWeaponStockProperties)Parse(typeof(ModularWeaponStockProperties), xml.Element("stock"));
        if (xml.Element("sight") != null) part.sight = (GraphSight)Parse(typeof(GraphSight), xml.Element("sight"));
        if (xml.Element("launcher") != null) part.launcher = Bare<ThingDef>();
        if (part.barrelLengthInches > 0f)
        {
            part.internalStats ??= new ModularWeaponInternalStats();
            part.internalStats.barrelLengthInches = part.barrelLengthInches;
        }
        return part;
    }

    private static GraphWeaponFrameDef GraphFrame(string name)
    {
        XElement xml = Resolve(definitions[name]);
        var frame = Bare<GraphWeaponFrameDef>();
        frame.defName = name;
        frame.internalStats = (ModularWeaponInternalStats)Parse(typeof(ModularWeaponInternalStats), xml.Element("internalStats"));
        frame.defaultParts = xml.Element("defaultParts").Elements().Select(e => GraphPart(e.Value)).ToList();
        return frame;
    }

    private static ModularWeaponConvertedStats GraphConvert(GraphWeaponFrameDef frame, List<GraphWeaponPartDef> parts)
        => (ModularWeaponConvertedStats)GraphStats.GetMethod("Convert", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { frame, parts, null, 1f });

    private static GraphWeaponStats GraphCompare(ModularWeaponConvertedStats current, ModularWeaponConvertedStats baseline)
        => (GraphWeaponStats)GraphStats.GetMethod("Compare", BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new object[] { current, baseline });

    /// <summary>The factory parts with <paramref name="part"/> in its slot (added when the slot is empty).</summary>
    private static List<GraphWeaponPartDef> Swap(List<GraphWeaponPartDef> parts, params GraphWeaponPartDef[] next)
    {
        var result = parts.ToList();
        foreach (GraphWeaponPartDef part in next)
        {
            result.RemoveAll(p => p.slot == part.slot);
            result.Add(part);
        }
        return result;
    }

    private static void GraphPartStatTests(bool print)
    {
        GraphWeaponFrameDef m4 = GraphFrame("HDG_Frame_AR15_M4A1");
        ModularWeaponConvertedStats factory = GraphConvert(m4, m4.defaultParts);
        GraphWeaponStats same = GraphCompare(factory, factory);
        Near(same.WarmupFactor * same.CooldownFactor * same.RangeFactor * same.AccuracyLongFactor, 1f, "Factory parts keep the weapon def's stats");

        GraphWeaponStats With(params string[] names)
            => GraphCompare(GraphConvert(m4, Swap(m4.defaultParts, names.Select(GraphPart).ToArray())), factory);

        if (print)
        {
            string F(float value) => value.ToString("0.000", CultureInfo.InvariantCulture);
            Console.WriteLine("part\tmassKg\twarmup\tcooldown\trange\ttouch\tshort\tmedium\tlong\trecoilControl\thandling");
            foreach (string name in definitions.Values.Where(e => e.Name.LocalName == GraphPartClass).Select(e => e.Element("defName").Value))
            {
                GraphWeaponStats stats = With(name);
                Console.WriteLine(string.Join("\t", name, F(stats.Converted.MassKg - factory.MassKg), F(stats.WarmupFactor), F(stats.CooldownFactor),
                    F(stats.RangeFactor), F(stats.AccuracyTouchFactor), F(stats.AccuracyShortFactor), F(stats.AccuracyMediumFactor),
                    F(stats.AccuracyLongFactor), F(stats.Converted.RecoilControl - factory.RecoilControl),
                    F(stats.Converted.Handling - factory.Handling)));
            }
        }
        GraphWeaponStats rifleBarrel = With("HDG_AR15_Barrel_20A2");
        Check(rifleBarrel.RangeFactor > 1.04f && rifleBarrel.AccuracyLongFactor > 1f && rifleBarrel.WarmupFactor > 1f
            && rifleBarrel.Converted.Handling < factory.Handling, "A 20-inch barrel reaches further and holds long shots, but swings slower");
        GraphWeaponStats shortBarrel = With("HDG_AR15_Barrel_103");
        Check(shortBarrel.RangeFactor < 0.92f && shortBarrel.AccuracyLongFactor < 1f && shortBarrel.WarmupFactor < 1f,
            "A 10.3-inch barrel loses range and long accuracy but comes up faster");
        GraphWeaponStats suppressor = With("HDG_AR15_Suppressor_RC2");
        Check(suppressor.Converted.RecoilControl > factory.RecoilControl && suppressor.CooldownFactor < 1f && suppressor.WarmupFactor > 1f,
            "A suppressor tames recoil but makes the rifle longer and muzzle-heavy");
        GraphWeaponStats scope = With("HDG_AR15_OpticMount_TA51", "HDG_AR15_Optic_TA11");
        Check(scope.AccuracyLongFactor > 1.05f && scope.AccuracyTouchFactor < 1f && scope.RangeFactor > 1f,
            "A 3.5x scope helps long shots and costs close ones");
        GraphWeaponStats holographic = With("HDG_AR15_Optic_EXPS3");
        Check(holographic.AccuracyShortFactor >= 1f && holographic.WarmupFactor < 1f, "A holographic sight comes onto the target faster");
        // A foregrip's handling comes from the hold it makes (GraphGripStyleDef, checked in game by the graph modding checks),
        // so the part itself only moves the mass forward.
        XElement foregripStats = definitions["HDG_AR15_Foregrip_TDVG"].Element("internalStats");
        Check(foregripStats != null && foregripStats.Elements().All(e => e.Name.LocalName == "massPositionMeters"),
            "A foregrip part adds no handling of its own");
        GraphWeaponStats launcher = With("HDG_AR15_Underbarrel_M203");
        Check(launcher.Converted.MassKg > factory.MassKg + 1f && launcher.WarmupFactor > 1.01f && launcher.AccuracyLongFactor <= 1.0001f,
            "A launcher only adds its weight under the barrel");
        GraphWeaponStats fixedStock = With("HDG_AR15_Stock_A2");
        Check(fixedStock.Converted.StockSupport > factory.StockSupport && fixedStock.Converted.Handling < factory.Handling,
            "A fixed rifle stock supports better but is longer");
    }
}
