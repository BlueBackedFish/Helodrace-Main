using System;
using System.Collections.Generic;
using System.Linq;
using Verse;

namespace Helodrace.Foundation.Roe
{
    /// <summary>A named kind of weapon that rules can ban, recognised by projectile, projectile class, extension, damage or gas.</summary>
    public sealed class RoeWeaponCategoryDef : Def
    {
        public List<ThingDef> projectiles = new List<ThingDef>();
        public List<Type> projectileClasses = new List<Type>();
        public List<Type> projectileExtensions = new List<Type>();
        public List<DamageDef> damageDefs = new List<DamageDef>();
        public List<GasType> gasTypes = new List<GasType>();
        /// <summary>Meant to subdue: using it on someone who is no threat is not a violation, and it never counts as excessive force.</summary>
        public bool lessLethal;
        /// <summary>Force level every weapon of this category counts as; unset leaves it to the blast radius.</summary>
        public RoeForceLevel? forceLevel;

        public bool Matches(ThingDef projectile)
        {
            if (projectile == null) return false;
            if (projectiles.Contains(projectile)) return true;
            if (projectile.thingClass != null && projectileClasses.Any(type => type.IsAssignableFrom(projectile.thingClass))) return true;
            if (projectile.modExtensions != null && projectile.modExtensions.Any(ext => projectileExtensions.Contains(ext.GetType()))) return true;
            return Matches(projectile.projectile?.damageDef, projectile.projectile?.postExplosionGasType);
        }

        public bool Matches(DamageDef damage, GasType? gas)
            => (damage != null && damageDefs.Contains(damage)) || (gas.HasValue && gasTypes.Contains(gas.Value));
    }

    /// <summary>Keeping the line of fire clear.</summary>
    public sealed class RoeFireLineRule
    {
        /// <summary>A round clears people this close to the shooter, cells. Matches the game's own rule for friendly fire.</summary>
        public float clearDistance = 5f;
        public float halfWidth = 0.6f;
        /// <summary>Judge a shot past a person even when it misses them.</summary>
        public bool judgeNearMisses = true;
    }

    /// <summary>How much force may be used, and on whom.</summary>
    public sealed class RoeForceRule
    {
        public RoeForceLevel maxLevel = RoeForceLevel.HeavyExplosive;
        /// <summary>Blast radius up to which an explosive is light, cells.</summary>
        public float lightExplosiveRadius = 3f;
        /// <summary>Explosives the whole force may use within the window; 0 for no limit.</summary>
        public int maxExplosives;
        public int explosiveWindowTicks = 2500;
        public bool forbidNonThreatFire = true;
        /// <summary>Hits this soon after someone goes down still count as part of the fight.</summary>
        public int downedGraceTicks = 120;
    }

    /// <summary>What may not be used at all.</summary>
    public sealed class RoeWeaponRule
    {
        public List<RoeWeaponCategoryDef> categories = new List<RoeWeaponCategoryDef>();
        public List<ThingDef> weapons = new List<ThingDef>();
        public List<ThingDef> projectiles = new List<ThingDef>();
        public List<DamageDef> damageDefs = new List<DamageDef>();
    }

    /// <summary>Rules of engagement of one kind of operation. A rule left out does not apply.</summary>
    public sealed class RulesOfEngagementDef : Def
    {
        public RoeFireLineRule fireLine;
        public RoeForceRule force;
        public RoeWeaponRule weapons;
        public RoeTariff tariff = new RoeTariff();
        /// <summary>Tell the player about each violation as it happens.</summary>
        public bool announceViolations = true;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (fireLine == null && force == null && weapons == null) yield return "Rules of engagement without any rule.";
            if (fireLine != null && fireLine.halfWidth <= 0f) yield return "fireLine.halfWidth must be positive.";
            if (force != null && force.maxExplosives > 0 && force.explosiveWindowTicks <= 0) yield return "force.explosiveWindowTicks must be positive.";
            if (tariff == null) yield return "Rules of engagement need a tariff.";
            else if (!(tariff.minorAt < tariff.seriousAt && tariff.seriousAt < tariff.graveAt && tariff.graveAt < tariff.criticalAt))
                yield return "Tariff grade thresholds must rise.";
        }
    }

    /// <summary>What a projectile is to the rules, worked out once per def.</summary>
    internal sealed class RoeWeaponProfile
    {
        private static readonly Dictionary<ThingDef, RoeWeaponProfile> cache = new Dictionary<ThingDef, RoeWeaponProfile>();
        private static HashSet<ThingDef> secondaryDefs;

        /// <summary>Thrown out by another round (bomblet, fragment, ricochet): the round that carried it was already judged.</summary>
        public bool secondary;
        /// <summary>Meant to injure or destroy; smoke, flash and less-lethal rounds are not.</summary>
        public bool harmful;
        public float explosionRadius;
        public bool overhead;
        /// <summary>Thrown or lobbed over people's heads: no line of fire.</summary>
        public bool lobbed;
        public List<RoeWeaponCategoryDef> categories;

        public static RoeWeaponProfile For(ThingDef projectile)
        {
            if (cache.TryGetValue(projectile, out RoeWeaponProfile profile)) return profile;
            ProjectileProperties properties = projectile.projectile;
            DamageDef damage = properties?.damageDef;
            List<RoeWeaponCategoryDef> categories = DefDatabase<RoeWeaponCategoryDef>.AllDefsListForReading.Where(c => c.Matches(projectile)).ToList();
            float radius = properties?.explosionRadius ?? 0f;
            profile = new RoeWeaponProfile
            {
                secondary = SecondaryDefs.Contains(projectile) || typeof(Ballistics.Projectile_Ricochet).IsAssignableFrom(projectile.thingClass),
                harmful = Harmful(damage, categories),
                explosionRadius = radius,
                overhead = properties?.flyOverhead ?? false,
                lobbed = properties != null && (properties.flyOverhead || (properties.arcHeightFactor > 0f && radius > 0f)),
                categories = categories
            };
            cache[projectile] = profile;
            return profile;
        }

        public static bool Harmful(DamageDef damage, List<RoeWeaponCategoryDef> categories)
            => !categories.Any(c => c.lessLethal) && (damage?.harmsHealth == true || categories.Count > 0);

        public static RoeForceLevel LevelOf(List<RoeWeaponCategoryDef> categories, float radius, bool overhead, bool support, RoeForceRule rule)
        {
            RoeForceLevel level = RoeForce.Classify(radius, overhead, support, rule.lightExplosiveRadius);
            foreach (RoeWeaponCategoryDef category in categories)
                if (category.forceLevel.HasValue && category.forceLevel.Value > level) level = category.forceLevel.Value;
            return level;
        }

        private static HashSet<ThingDef> SecondaryDefs
        {
            get
            {
                if (secondaryDefs != null) return secondaryDefs;
                var found = new HashSet<ThingDef>();
                foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
                {
                    found.Add(def.GetModExtension<ClusterWarheadExtension>()?.submunitionDef);
                    WhitePhosphorusBurstExtension phosphorus = def.GetModExtension<WhitePhosphorusBurstExtension>();
                    found.Add(phosphorus?.fragmentDef);
                    found.Add(phosphorus?.streamerDef);
                    found.Add(def.GetModExtension<ModernWar.FragmentationGrenadeExtension>()?.fragmentProjectile);
                }
                found.Remove(null);
                return secondaryDefs = found;
            }
        }
    }
}
