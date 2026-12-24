using System;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>One cartridge a frame can load: its ammunition def and its image on the rifle.</summary>
    public sealed class GraphAmmoOption
    {
        /// <summary>Ammunition with <see cref="CompProperties_ModularAmmunition"/>: its projectile, label and research.</summary>
        public ThingDef ammo;
        /// <summary>Side view of the round, cut at canvas scale; drawn at the chamber and magazine points.</summary>
        public string roundTexPath;
        /// <summary>Optional spent casing texture ejected when this specific cartridge is fired.</summary>
        public string casingTexPath;
        /// <summary>Bore diameter in mm (5.56 for standard AR-15, 9.02 for 9x19mm, 11.63 for .458 SOCOM).</summary>
        public float boreMm = 5.56f;
        /// <summary>Clockwise degrees to rotate the round texture so it lies horizontally (90 for vertical bullet art).</summary>
        public float roundRotation;
        /// <summary>Optional draw size on the source canvas (overrides texture pixel dimensions when set).</summary>
        public GraphPoint roundSize;
        /// <summary>Optional pixel sub-rectangle inside <see cref="roundTexPath"/> to tightly crop padded cartridge art.</summary>
        public GraphRect roundSourceRect;

        public bool IsBigBore => boreMm >= 10.5f;
    }

    /// <summary>Reads the combat and sound data of a graph rifle's loaded ammunition.</summary>
    public static class GraphAmmo
    {
        /// <summary>Active bore diameter in mm from the installed barrel (or frame default).</summary>
        public static float ActiveBoreMm(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly)
        {
            if (assembly != null)
                foreach (GraphPartNode node in assembly.Supported)
                    if (node.def.Fills("barrel") && node.def.cartridge != null)
                        return node.def.cartridge.boreMm;
            return frame?.cartridge != null ? frame.cartridge.boreMm : 5.56f;
        }

        /// <summary>Dedicated caliber bore diameter of the installed magazine, or 0 for multi-caliber STANAG/PMAG magazines.</summary>
        public static float MagazineBoreMm(GraphWeaponAssembly assembly)
        {
            if (assembly != null)
                foreach (GraphPartNode node in assembly.Supported)
                    if (node.def.slot == "magazine" && node.def.cartridge != null)
                        return node.def.cartridge.boreMm;
            return 0f;
        }

        /// <summary>True when the installed barrel (or frame default) chambers a big-bore conversion such as .458 SOCOM.</summary>
        public static bool IsBigBore(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly)
            => ActiveBoreMm(frame, assembly) >= 10.5f;

        public static bool MatchesCaliber(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly, GraphAmmoOption option)
        {
            if (option == null) return false;
            float magBore = MagazineBoreMm(assembly);
            if (magBore > 0f && Math.Abs(option.boreMm - magBore) >= 0.5f) return false;
            return Math.Abs(option.boreMm - ActiveBoreMm(frame, assembly)) < 0.5f;
        }

        /// <summary>First listed cartridge that fits the current barrel/magazine caliber, or null.</summary>
        public static ThingDef DefaultForCaliber(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly)
        {
            if (frame == null) return null;
            if (frame.defaultAmmo != null)
            {
                GraphAmmoOption defOpt = frame.AmmoOption(frame.defaultAmmo);
                if (defOpt != null && MatchesCaliber(frame, assembly, defOpt)) return frame.defaultAmmo;
            }
            foreach (GraphAmmoOption option in frame.ammunition)
                if (MatchesCaliber(frame, assembly, option)) return option.ammo;
            return frame.defaultAmmo;
        }
        /// <summary>The bullet the ammunition fires, or null to keep the rifle's own.</summary>
        public static ThingDef ProjectileOf(ThingDef ammo)
            => ammo?.GetCompProperties<CompProperties_ModularAmmunition>()?.projectileOverride;

        /// <summary>Research still missing before the ammunition can be loaded, or null.</summary>
        public static ResearchProjectDef MissingResearch(ThingDef ammo)
            => ammo?.GetCompProperties<CompProperties_ModularAmmunition>()?.requiredResearch
                ?.Find(project => project != null && !project.IsFinished);

        /// <summary>
        /// The frame's cartridge adjusted to the loaded bullet: velocity from the bullet's
        /// reference velocity, energy and bullet length scaled from the frame's default bullet by
        /// mass and velocity. A heavy, slow Mk262 reports and cracks differently from M193.
        /// </summary>
        public static GraphCartridge Adjust(GraphCartridge cartridge, ThingDef defaultAmmo, ThingDef ammo)
        {
            if (cartridge == null || ammo == null || ammo == defaultAmmo) return cartridge;
            BulletBallisticsExtension loaded = ProjectileOf(ammo)?.GetModExtension<BulletBallisticsExtension>();
            BulletBallisticsExtension reference = ProjectileOf(defaultAmmo)?.GetModExtension<BulletBallisticsExtension>();
            if (loaded == null || reference == null) return cartridge;
            float loadedVelocity = Velocity20(loaded), referenceVelocity = Velocity20(reference);
            float velocity = cartridge.velocityMs * loadedVelocity / referenceVelocity;
            float massRatio = loaded.projectileMassGrams / reference.projectileMassGrams;
            float energyRatio = massRatio * (loadedVelocity / referenceVelocity) * (loadedVelocity / referenceVelocity);
            return new GraphCartridge
            {
                boreMm = cartridge.boreMm,
                energy = cartridge.energy * energyRatio,
                velocityMs = velocity,
                // Same calibre: a heavier bullet is a longer one.
                bulletLengthMm = cartridge.bulletLengthMm * massRatio,
                crackDiameterMm = cartridge.crackDiameterMm,
                blackPowder = cartridge.blackPowder,
            };
        }

        /// <summary>Reference velocity carried to a 20-inch barrel with the cartridge's own barrel rule.</summary>
        private static float Velocity20(BulletBallisticsExtension bullet)
            => bullet.referenceVelocityMetersPerSecond / GraphCartridge.BarrelFactor(bullet.referenceBarrelInches);

        /// <summary>Combat Extended picks ammunition through its own ammo sets; the graph choice stays out of its way.</summary>
        public static bool CombatExtendedActive => ModsConfig.IsActive("ceteam.combatextended");
    }
}
