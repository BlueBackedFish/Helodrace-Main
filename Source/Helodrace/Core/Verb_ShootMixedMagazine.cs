using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Fires the rounds of a mixed belt in order. The firing building's <see cref="CompMixedBelt"/> holds
    /// the player's order and belt position; without it the gun's factory order restarts with each burst.
    /// </summary>
    public class Verb_ShootMixedMagazine : Verb_Shoot
    {
        private int projectileIndex;

        private CompMixedBelt Belt => (Caster as ThingWithComps)?.GetComp<CompMixedBelt>();

        public override ThingDef Projectile
        {
            get
            {
                ThingDef gun = EquipmentSource?.def;
                CompMixedBelt belt = Belt;
                ThingDef next = belt != null
                    ? belt.CurrentProjectile(gun)
                    : MixedAmmoUtility.At(gun?.GetModExtension<MixedBeltExtension>()?.defaultSequence, projectileIndex);
                return next ?? base.Projectile;
            }
        }

        public override void WarmupComplete()
        {
            projectileIndex = 0;
            base.WarmupComplete();
        }

        protected override bool TryCastShot()
        {
            bool fired = base.TryCastShot();
            if (fired)
            {
                CompMixedBelt belt = Belt;
                if (belt != null) belt.NotifyShotFired();
                else projectileIndex++;
                if (Caster is Building_TurretGun turret)
                {
                    turret.TryGetComp<CompM167VadsGraphic>()?.NotifyShotFired();
                }
            }

            return fired;
        }
    }
}
