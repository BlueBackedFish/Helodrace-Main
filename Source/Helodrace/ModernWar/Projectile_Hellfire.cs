using Helodrace.Ballistics;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>How an AGM-114 finds its target.</summary>
    public sealed class HellfireExtension : DefModExtension
    {
        /// <summary>
        /// True (AGM-114K): semi-active laser homing. Fired at a laser spot it rides that spot and loses guidance when
        /// the spot goes out; fired at anything else it rides the firing aircraft's own laser and loses guidance when
        /// the aircraft is gone. False (AGM-114L): its own millimetre-wave radar, fire and forget.
        /// </summary>
        public bool semiActiveLaser;
    }

    /// <summary>AGM-114 Hellfire: the guided missile airframe with laser or radar homing (HellfireExtension).</summary>
    public class Projectile_Hellfire : Projectile_GuidedMissile
    {
        /// <summary>The ground designator whose spot an AGM-114K rides; null when the firing aircraft lases.</summary>
        private Pawn laserDesignator;

        private bool SemiActiveLaser => def.GetModExtension<HellfireExtension>()?.semiActiveLaser == true;

        public override void Launch(Thing launcher, UnityEngine.Vector3 origin, LocalTargetInfo usedTarget, LocalTargetInfo intendedTarget,
            ProjectileHitFlags hitFlags, bool preventFriendlyFire, Thing equipment = null, ThingDef targetCoverDef = null)
        {
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
            if (SemiActiveLaser && LaserDesignation.TryGetSpotOn(Map, intendedTarget, launcher?.Faction, out LaserSpot spot))
            {
                laserDesignator = spot.Designator;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref laserDesignator, "laserDesignator");
        }

        protected override void BeforeGuidance()
        {
            base.BeforeGuidance();
            if (!GuidanceActive || !SemiActiveLaser)
            {
                return;
            }

            if (laserDesignator != null)
            {
                // The seeker sees only the spot it was fired at: moved to another target, it is gone for the missile.
                if (!LaserDesignation.TryGetSpotOf(laserDesignator, out LaserSpot spot) || spot.Map != Map
                    || (intendedTarget.HasThing ? spot.Target.Thing != intendedTarget.Thing : spot.Cell != intendedTarget.Cell))
                {
                    LoseGuidance();
                }
                return;
            }

            Thing aircraft = Launcher;
            if (aircraft == null || aircraft.Destroyed || !aircraft.Spawned || aircraft.Map != Map)
            {
                LoseGuidance();
            }
        }
    }
}
