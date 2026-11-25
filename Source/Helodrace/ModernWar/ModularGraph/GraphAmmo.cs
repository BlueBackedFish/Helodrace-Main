using System;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>One cartridge a frame can load: an existing tree-modding ammunition def and its image on the rifle.</summary>
    public sealed class GraphAmmoOption
    {
        /// <summary>Tree-modding ammunition (<c>HD_Ammunition_*</c>): its projectile, label and research are used as they are.</summary>
        public ThingDef ammo;
        /// <summary>Side view of the round, cut at canvas scale; drawn at the chamber and magazine points.</summary>
        public string roundTexPath;
    }

    /// <summary>Reads the combat and sound data of a graph rifle's loaded ammunition.</summary>
    public static class GraphAmmo
    {
        /// <summary>The bullet the ammunition fires, or null to keep the rifle's own.</summary>
        public static ThingDef ProjectileOf(ThingDef ammo)
            => ammo?.GetCompProperties<CompProperties_ModularWeaponNode>()?.projectileOverride;

        /// <summary>Research still missing before the ammunition can be loaded, or null.</summary>
        public static ResearchProjectDef MissingResearch(ThingDef ammo) => ModularWeaponWorkshopSession.MissingResearch(ammo);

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
