using System.Collections.Generic;

namespace Helodrace.ModernWar
{
    /// <summary>Part authoring points, not hit probabilities. Physical values use metres/kg.</summary>
    public sealed class ModularWeaponInternalStats
    {
        public float massKg = -1f;
        public float recoilImpulse;
        public float aimSpeed;
        public float muzzleRise;
        public float operatingReliability;
        public float gasFlow;
        // Root-relative physical mass position, NOT a sprite/pivot offset.
        public float massPositionMeters;
        public float momentOfInertia;
        public float aimStability;
        public float mechanicalPrecision;
        // Cartridge consistency: 0 = unset, 1 = service-ammo reference.
        // Only the selected primary ammunition contributes; never stack selectors.
        public float ammunitionPrecisionFactor;
        public float identificationDistanceMeters;
        public float barrelLengthInches;
        public float rangeAdjustmentPercent;
        public float receiverLengthMeters;
        public float lengthExtensionMeters;
        // Root-only natural hold: a pistol's two-hand baseline is not a stockless rifle.
        public float naturalSupport;
    }

    public sealed class ModularWeaponAccuracyBand
    {
        public float MechanicalCeiling { get; internal set; }
        public float SightEfficiency { get; internal set; }
        public float HoldEfficiency { get; internal set; }
        public float Accuracy => MechanicalCeiling * SightEfficiency * HoldEfficiency;
    }

    /// <summary>Stats converted from the authoring points of one assembled weapon.</summary>
    public sealed class ModularWeaponConvertedStats
    {
        public float MassKg { get; internal set; }
        public float RecoilControl { get; internal set; }
        public float AimSpeed { get; internal set; }
        public float MuzzleControl { get; internal set; }
        public float OperatingReliability { get; internal set; }
        public float GasEfficiency { get; internal set; }
        public float CenterOfMassMeters { get; internal set; }
        public float Handling { get; internal set; }
        public float AimStability { get; internal set; }
        public float MechanicalPrecision { get; internal set; }
        public float AmmunitionPrecisionFactor { get; internal set; } = 1f;
        public float StockSupport { get; internal set; }
        public float StockExtension { get; internal set; }
        public bool HasStock { get; internal set; }
        public float HandlingLengthMeters { get; internal set; }
        public float IdentificationDistanceCells { get; internal set; }
        public float RangeFactor { get; internal set; } = 1f;
        public ModularWeaponAccuracyBand Touch { get; internal set; }
        public ModularWeaponAccuracyBand Short { get; internal set; }
        public ModularWeaponAccuracyBand Medium { get; internal set; }
        public ModularWeaponAccuracyBand Long { get; internal set; }

        public float VanillaWarmupFactor { get; internal set; } = 1f;
        public float VanillaCooldownFactor { get; internal set; } = 1f;
    }

    /// <summary>One part of a weapon as the stat converter sees it.</summary>
    public sealed class ModularStatPart
    {
        public ModularWeaponInternalStats stats;
        public float massKg;
        /// <summary>Part of a secondary weapon (an underbarrel launcher): adds weight only.</summary>
        public bool secondary;
        public bool ammunition;
        /// <summary>A separate optic: its benefits come through the sight line, only its costs count here.</summary>
        public bool optic;
        public ModularWeaponStockProperties stock;
        public float stockOffset;
    }

    internal static class ModularWeaponStatConverter
    {
        private sealed class Aggregate
        {
            public float mass, weightedPosition, recoil, aimSpeed, muzzleRise;
            public float reliability, gasFlow, localInertia, aimStability, mechanicalPrecision;
            public float identificationMeters, barrelLength;
            public float rangeAdjustment, lengthExtension, stockLength, stockSupport, stockExtension;
            public bool hasStock;
            public float ammunitionPrecision = 1f;
        }

        private static float PhysicalPosition(ModularStatPart part)
        {
            float position = part.stats?.massPositionMeters ?? 0f;
            if (part.stock != null) position -= part.stock.Length(part.stockOffset) * 0.5f;
            return position;
        }

        /// <summary>
        /// Converts the authoring points of the parts of one weapon into its stats. Secondary launchers
        /// add weight but cannot improve the primary gun's precision, barrel, gas system or ammunition.
        /// </summary>
        public static ModularWeaponConvertedStats Resolve(
            ModularWeaponInternalStats rootStats, List<ModularStatPart> parts,
            float gasFlow, ModularWeaponSightPerformance sight)
        {
            Aggregate a = new Aggregate();
            if (parts == null || parts.Count == 0) return new ModularWeaponConvertedStats();
            rootStats ??= new ModularWeaponInternalStats();
            sight ??= new ModularWeaponSightPerformance();
            foreach (ModularStatPart part in parts)
            {
                var raw = part.stats;
                float mass = part.massKg;
                a.mass += mass;
                a.weightedPosition += mass * PhysicalPosition(part);
                a.localInertia += Mathf.Max(0f, raw?.momentOfInertia ?? 0f);
                bool secondary = part.secondary;
                bool ammunition = part.ammunition;
                if (!secondary && ammunition && raw?.ammunitionPrecisionFactor > 0f)
                    a.ammunitionPrecision = Mathf.Clamp(raw.ammunitionPrecisionFactor, 0.5f, 1.35f);
                if (raw == null || secondary) continue;

                bool optic = part.optic;
                // Positive optic accuracy/acquisition fields cannot create a second
                // benefit channel beside the sight line; only the costs count.
                if (!ammunition)
                    a.aimSpeed += optic ? Mathf.Min(0f, raw.aimSpeed) : raw.aimSpeed;
                if (optic) continue;
                if (!ammunition)
                {
                    a.aimStability += raw.aimStability;
                    a.mechanicalPrecision += raw.mechanicalPrecision;
                }
                a.reliability += raw.operatingReliability;
                a.gasFlow += raw.gasFlow;
                a.rangeAdjustment += raw.rangeAdjustmentPercent;
                a.identificationMeters += raw.identificationDistanceMeters;
                a.barrelLength = Mathf.Max(a.barrelLength, raw.barrelLengthInches);
                a.lengthExtension += Mathf.Max(0f, raw.lengthExtensionMeters);
                if (part.stock == null)
                {
                    a.recoil += raw.recoilImpulse;
                    a.muzzleRise += raw.muzzleRise;
                }
                else
                {
                    float support = part.stock.Support(part.stockOffset);
                    if (!a.hasStock || support > a.stockSupport)
                    {
                        a.stockSupport = support;
                        a.stockExtension = part.stock.Extension(part.stockOffset);
                    }
                    a.hasStock = true;
                    a.stockLength = Mathf.Max(a.stockLength, part.stock.Length(part.stockOffset));
                }
            }

            float center = a.mass > 0.0001f ? a.weightedPosition / a.mass : 0f;
            float inertia = a.localInertia;
            foreach (ModularStatPart part in parts)
            {
                float arm = PhysicalPosition(part) - center;
                inertia += part.massKg * arm * arm;
            }
            float balance = Mathf.Clamp01(Mathf.Abs(center + 0.03f) / 0.32f);
            float length = Mathf.Max(0.1f, rootStats.receiverLengthMeters + a.barrelLength * 0.0254f
                + a.stockLength + a.lengthExtension);
            float support01 = Mathf.Max(Mathf.Clamp01(rootStats.naturalSupport), a.stockSupport);
            float speed01 = Mathf.Clamp01(a.aimSpeed / 100f);
            float precision01 = Mathf.Clamp01(a.mechanicalPrecision / 100f);
            float stability01 = Mathf.Clamp01(a.aimStability / 100f + (support01 - 0.65f) * 0.40f);
            float reliability01 = Mathf.Clamp(a.reliability, 0.35f, 0.9995f);
            gasFlow = Mathf.Clamp(gasFlow, 0.7f, 1.3f);
            float gasRecoil = Mathf.Clamp(1f + (gasFlow - 1f) * 0.4f, 0.85f, 1.15f);
            float gasEfficiency = Mathf.Clamp(a.gasFlow * gasFlow, 0.45f, 1.35f);
            // Support changes control, never the cartridge/gas impulse itself.
            float recoil = a.recoil * gasRecoil * (1f - support01 * 0.18f);
            float rise = a.muzzleRise * Mathf.Clamp(1f + (gasFlow - 1f) * 0.28f, 0.88f, 1.12f)
                * (1f - support01 * 0.25f);
            float massDamping = Mathf.Pow(Mathf.Max(0.5f, a.mass), 0.18f);
            float recoilControl = Mathf.Clamp01(1f - recoil / (11f * massDamping));
            float muzzleControl = Mathf.Clamp01(1f - rise / (9f * massDamping));
            float physicalCost = Mathf.Max(0f, a.mass - 0.5f) * 0.045f
                + inertia / 0.35f + balance * 0.10f + length * 1.40f;
            float handling = 1f / (1f + physicalCost);
            var result = new ModularWeaponConvertedStats
            {
                MassKg = a.mass, AimSpeed = speed01, AimStability = stability01,
                MechanicalPrecision = precision01, RecoilControl = recoilControl, MuzzleControl = muzzleControl,
                AmmunitionPrecisionFactor = a.ammunitionPrecision,
                OperatingReliability = reliability01, GasEfficiency = gasEfficiency,
                CenterOfMassMeters = center, Handling = handling, HandlingLengthMeters = length,
                HasStock = a.hasStock, StockSupport = a.stockSupport, StockExtension = a.stockExtension,
                IdentificationDistanceCells = Mathf.Clamp(a.identificationMeters / 10f, 8f, 80f)
            };
            float mechanicalRange = Mathf.Clamp(1f + a.rangeAdjustment / 100f, 0.65f, 1.35f);
            result.RangeFactor = Mathf.Clamp(mechanicalRange * sight.Range, 0.5f, 1.5f);
            result.VanillaWarmupFactor = Mathf.Clamp(
                (1.32f - speed01 * 0.48f + physicalCost * 0.30f) * sight.Warmup, 0.65f, 2.2f);
            // No aimSpeed, sight magnification or mechanical cycle multiplier here.
            result.VanillaCooldownFactor = Mathf.Clamp(
                (1.18f - recoilControl * 0.20f - muzzleControl * 0.18f
                + (1f - support01) * 0.12f + inertia * 0.08f + balance * 0.025f), 0.72f, 1.55f);
            result.Touch = Band(0.68f, a.mechanicalPrecision, 0.0004f, sight.Touch, stability01, 0.06f, a.ammunitionPrecision, 0.15f);
            result.Short = Band(0.78f, a.mechanicalPrecision, 0.0009f, sight.Short, stability01, 0.12f, a.ammunitionPrecision, 0.40f);
            result.Medium = Band(0.80f, a.mechanicalPrecision, 0.0018f, sight.Medium, stability01, 0.22f, a.ammunitionPrecision, 0.75f);
            result.Long = Band(0.76f, a.mechanicalPrecision, 0.0030f, sight.Long, stability01, 0.38f, a.ammunitionPrecision, 1f);
            return result;
        }

        private static ModularWeaponAccuracyBand Band(float ceiling, float precision,
            float sensitivity, float sight, float stability, float holdSensitivity, float ammunitionPrecision, float ammunitionInfluence)
            => new ModularWeaponAccuracyBand
            {
                MechanicalCeiling = Mathf.Clamp(ceiling
                    * (1f + (precision - 60f) * sensitivity)
                    * Mathf.Lerp(1f, ammunitionPrecision, ammunitionInfluence), 0.01f, 0.97f),
                SightEfficiency = Mathf.Clamp01(sight),
                HoldEfficiency = Mathf.Clamp01(1f - (1f - stability) * holdSensitivity)
            };
    }
}
