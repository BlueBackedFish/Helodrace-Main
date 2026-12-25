using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Combat stats of a graph rifle. Its parts go through the stat
    /// converter, then are compared with the frame's factory build: the factory build has
    /// the stats of the weapon def, and other parts change them by the difference.
    /// </summary>
    public sealed class GraphWeaponStats
    {
        public ModularWeaponConvertedStats Converted { get; private set; }
        public float MassKg => Converted.MassKg;
        public float WarmupFactor { get; private set; } = 1f;
        public float CooldownFactor { get; private set; } = 1f;
        public float RangeFactor { get; private set; } = 1f;
        public float AccuracyTouchFactor { get; private set; } = 1f;
        public float AccuracyShortFactor { get; private set; } = 1f;
        public float AccuracyMediumFactor { get; private set; } = 1f;
        public float AccuracyLongFactor { get; private set; } = 1f;
        /// <summary>Ticks between shots of a burst, from the cycling rate; 0 leaves the verb's own.</summary>
        public int BurstIntervalTicks { get; private set; }
        /// <summary>Shots per burst from the trigger group; 1 for a manual repeater.</summary>
        public int BurstShots { get; private set; } = 1;

        /// <summary>Rounds per minute the rifle fires in a burst, as limited by whole ticks.</summary>
        public float RoundsPerMinute => BurstIntervalTicks > 0 ? 3600f / BurstIntervalTicks : 0f;

        private static readonly Dictionary<GraphWeaponFrameDef, ModularWeaponConvertedStats> factory =
            new Dictionary<GraphWeaponFrameDef, ModularWeaponConvertedStats>();

        /// <summary>
        /// Stats of an assembled rifle. The support hand's hold counts like a part: <paramref name="grip"/>
        /// (worked out from the assembly when null) gives its everyday style, or its bipod style when
        /// <paramref name="stationary"/>.
        /// </summary>
        public static GraphWeaponStats Evaluate(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly, ThingDef ammo,
            GraphWeaponPerformance performance, GraphGripResult grip = null, bool stationary = false)
        {
            var nodes = new List<GraphPartNode>();
            foreach (GraphPartNode node in assembly.Supported) nodes.Add(node);
            grip ??= GraphWeaponSetup.EvaluateGrip(assembly);
            GraphGripStyleDef style = stationary && grip.stationaryStyle != null ? grip.stationaryStyle : grip.style;
            GraphWeaponStats result = Compare(ConvertNodes(frame, nodes, ammo, GasFlow(frame, performance), style,
                grip.thumbSwitch != null && style == grip.style), Factory(frame));
            if (performance != null && performance.SelfLoading && performance.RoundsPerMinute > 0f)
            {
                result.BurstIntervalTicks = System.Math.Max(1, Mathf.CeilToInt(3600f / performance.RoundsPerMinute));
                result.BurstShots = performance.Burst <= 0 ? frame.automaticBurstShots : performance.Burst;
            }
            return result;
        }

        /// <summary>Stat factors of a build compared with the factory build.</summary>
        internal static GraphWeaponStats Compare(ModularWeaponConvertedStats current, ModularWeaponConvertedStats baseline)
            => new GraphWeaponStats
            {
                Converted = current,
                WarmupFactor = Ratio(current.VanillaWarmupFactor, baseline.VanillaWarmupFactor, 0.5f, 2.5f),
                CooldownFactor = Ratio(current.VanillaCooldownFactor, baseline.VanillaCooldownFactor, 0.6f, 1.8f),
                RangeFactor = Ratio(current.RangeFactor, baseline.RangeFactor, 0.5f, 1.5f),
                AccuracyTouchFactor = Ratio(current.Touch.Accuracy, baseline.Touch.Accuracy, 0.2f, 2f),
                AccuracyShortFactor = Ratio(current.Short.Accuracy, baseline.Short.Accuracy, 0.2f, 2f),
                AccuracyMediumFactor = Ratio(current.Medium.Accuracy, baseline.Medium.Accuracy, 0.2f, 2f),
                AccuracyLongFactor = Ratio(current.Long.Accuracy, baseline.Long.Accuracy, 0.2f, 2f),
            };

        /// <summary>Stat offsets and factors the rifle's parts give the weapon def's stats.</summary>
        public void Apply(Dictionary<StatDef, float> offsets, Dictionary<StatDef, float> factors, ThingDef weapon)
        {
            offsets[StatDefOf.Mass] = MassKg - weapon.GetStatValueAbstract(StatDefOf.Mass);
            factors[StatDefOf.RangedWeapon_WarmupMultiplier] = WarmupFactor;
            factors[StatDefOf.RangedWeapon_Cooldown] = CooldownFactor;
            factors[StatDefOf.RangedWeapon_RangeMultiplier] = RangeFactor;
            factors[StatDefOf.AccuracyTouch] = AccuracyTouchFactor;
            factors[StatDefOf.AccuracyShort] = AccuracyShortFactor;
            factors[StatDefOf.AccuracyMedium] = AccuracyMediumFactor;
            factors[StatDefOf.AccuracyLong] = AccuracyLongFactor;
        }

        private static float Ratio(float value, float reference, float min, float max)
            => reference > 0.0001f ? Mathf.Clamp(value / reference, min, max) : 1f;

        /// <summary>Gas reaching the carrier compared with the factory build, which drives recoil.</summary>
        private static float GasFlow(GraphWeaponFrameDef frame, GraphWeaponPerformance performance)
        {
            if (performance == null || !performance.HasGas) return 1f;
            float reference = GraphWeaponPerformance.FactoryBalance(frame);
            return reference > 0f ? performance.GasBalance / reference : 1f;
        }

        private static ModularWeaponConvertedStats Factory(GraphWeaponFrameDef frame)
        {
            if (!factory.TryGetValue(frame, out ModularWeaponConvertedStats stats))
            {
                List<GraphWeaponPartDef> parts = GraphWeaponAssembly.Prune(new List<GraphWeaponPartDef>(frame.defaultParts), out _);
                GraphWeaponAssembly assembly = GraphWeaponAssembly.Solve(parts);
                var nodes = new List<GraphPartNode>();
                foreach (GraphPartNode node in assembly.Supported) nodes.Add(node);
                GraphGripResult grip = GraphWeaponSetup.EvaluateGrip(assembly);
                stats = ConvertNodes(frame, nodes, frame.defaultAmmo, 1f, grip.style, grip.thumbSwitch != null);
                factory[frame] = stats;
            }
            return stats;
        }

        /// <summary>The parts and loaded cartridge in the stat converter's terms.</summary>
        internal static ModularWeaponConvertedStats Convert(GraphWeaponFrameDef frame, List<GraphWeaponPartDef> parts,
            ThingDef ammo, float gasFlow)
        {
            var nodes = new List<GraphPartNode>(parts.Count);
            foreach (GraphWeaponPartDef part in parts)
                nodes.Add(new GraphPartNode { def = part, supported = true });
            return ConvertNodes(frame, nodes, ammo, gasFlow);
        }

        private static ModularWeaponConvertedStats ConvertNodes(GraphWeaponFrameDef frame, List<GraphPartNode> nodes,
            ThingDef ammo, float gasFlow, GraphGripStyleDef grip = null, bool thumbSwitch = false)
        {
            var input = new List<ModularStatPart>(nodes.Count + 4)
            {
                new ModularStatPart { stats = frame.internalStats }
            };
            // The hold weighs nothing; it changes how the hand steadies the rifle.
            if (grip?.stats != null) input.Add(new ModularStatPart { stats = grip.stats });
            if (thumbSwitch && grip?.thumbSwitchStats != null) input.Add(new ModularStatPart { stats = grip.thumbSwitchStats });
            bool magnifier = false, ironFront = false, ironRear = false;
            ModularSightKind? optic = null, window = null;
            foreach (GraphPartNode node in nodes)
            {
                GraphWeaponPartDef part = node.def;
                ModularSightKind? kind = part.sight?.kind;
                input.Add(new ModularStatPart
                {
                    stats = part.internalStats,
                    massKg = part.massKg,
                    secondary = part.launcher != null,
                    optic = kind != null && kind != ModularSightKind.IronFront && kind != ModularSightKind.IronRear,
                    stock = part.stock,
                    stockOffset = node.step,
                });
                if (kind == ModularSightKind.Magnifier) magnifier = true;
                else if (kind == ModularSightKind.IronFront)
                {
                    ironFront = true;
                    if (part.sight.ironPair) ironRear = true;
                }
                else if (kind == ModularSightKind.IronRear) ironRear = true;
                else if (kind == ModularSightKind.Holographic || kind == ModularSightKind.Reflex) window = kind;
                else if (kind != null) optic = kind;
            }
            // The eye looks through the magnifier into the sight: one clamped ahead of the sight shows nothing.
            if (magnifier && !GraphWeaponAssembly.MagnifierBehindSight(nodes)) magnifier = false;
            ModularWeaponInternalStats cartridge = ammo?.GetCompProperties<CompProperties_ModularAmmunition>()?.internalStats;
            if (cartridge != null)
                input.Add(new ModularStatPart
                {
                    stats = cartridge,
                    massKg = Mathf.Max(0f, cartridge.massKg),
                    ammunition = true,
                });
            return ModularWeaponStatConverter.Resolve(frame.internalStats, input, gasFlow,
                Sight(optic, window, magnifier, ironFront && ironRear));
        }

        /// <summary>
        /// The rifle's sight line: the scope if one is fitted, with a small reflex sight on it for close targets; else
        /// a reflex or holographic sight, with a magnifier behind it or iron sights seen through its window.
        /// </summary>
        private static ModularWeaponSightPerformance Sight(ModularSightKind? optic, ModularSightKind? window, bool magnifier, bool irons)
        {
            if (optic == null && window == null)
                return irons ? ModularWeaponSightPerformance.For(ModularSightKind.IronRear, false)
                    : new ModularWeaponSightPerformance();
            ModularWeaponSightPerformance result = ModularWeaponSightPerformance.For(optic ?? window.Value, optic == null && magnifier);
            if (optic != null && window != null)
                result.TakeBest(ModularWeaponSightPerformance.For(window.Value, false));
            if (optic == null && !magnifier && irons)
                result.TakeBest(ModularWeaponSightPerformance.For(ModularSightKind.IronRear, false));
            return result;
        }
    }
}
