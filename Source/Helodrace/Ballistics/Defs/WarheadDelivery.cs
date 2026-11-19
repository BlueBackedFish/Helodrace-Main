using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// Explosive projectile that strikes what it hits before its warhead bursts (Docs/Explosive_Warhead_Delivery.md).
    /// The direct hit and the blast are separate damage with their own figures; the blast never lands on the corpse
    /// of a pawn the direct hit killed, and a direct target that survives takes only <see cref="directTargetBlastShare"/>
    /// of the blast, because the direct figure already carries the warhead's effect on it.
    /// </summary>
    public sealed class WarheadDeliveryExtension : DefModExtension
    {
        /// <summary>Damage of the strike itself; defaults to Bullet (a penetrating hit).</summary>
        public DamageDef directDamageDef;
        public int directDamageAmount;
        /// <summary>Negative: the projectile's own armour penetration.</summary>
        public float directArmorPenetration = -1f;
        /// <summary>Share of the blast a direct target that is still standing takes. [game]</summary>
        public float directTargetBlastShare = 0.25f;

        public DamageDef DirectDamageDef => directDamageDef ?? DamageDefOf.Bullet;

        public override IEnumerable<string> ConfigErrors()
        {
            if (directDamageAmount <= 0) yield return "Warhead delivery needs a positive directDamageAmount.";
            if (directTargetBlastShare < 0f || directTargetBlastShare > 1f) yield return "directTargetBlastShare must be within 0-1.";
        }
    }

    /// <summary>
    /// Live projectile that knows its own flight attitude (guided missiles). Armour and delivery code read these in
    /// place of the def's static flight profile, so a diving or overflying missile reports how it actually arrives.
    /// </summary>
    public interface IProjectileFlightState
    {
        /// <summary>Travel heading, degrees (0 = north, clockwise).</summary>
        float FlightHeadingDegrees { get; }
        /// <summary>Descent angle of travel, degrees, positive downward.</summary>
        float FlightDescentDegrees { get; }
    }

    public static class WarheadDelivery
    {
        /// <summary>
        /// Integrations that deliver a direct hit with their own model (armoured vehicles: the shaped-charge jet).
        /// Return true when handled; the blast share still applies to that target.
        /// </summary>
        public static readonly List<Func<Projectile, Thing, bool>> DirectHitHandlers = new List<Func<Projectile, Thing, bool>>();

        internal sealed class Detonation
        {
            public Thing Direct;
            public Corpse Corpse;
            public float Share;
        }

        [ThreadStatic] internal static Detonation Pending;
        [ThreadStatic] internal static Explosion Affecting;
        /// <summary>Share applied to the blast damage now being taken, or 1 outside a scaled blast.</summary>
        [ThreadStatic] private static float scalingShare;
        private static readonly Dictionary<Explosion, Detonation> live = new Dictionary<Explosion, Detonation>();

        /// <summary>True while a warhead's blast is being taken by the target its own direct hit struck.</summary>
        public static bool ScalingFollowingBlast => scalingShare > 0f && scalingShare < 1f;
        public static float FollowingBlastShare => scalingShare;

        /// <summary>
        /// Strikes <paramref name="hit"/> with the warhead's direct damage and arms the following explosion. Called
        /// from the projectile's impact before it explodes; outside that order nothing is armed.
        /// </summary>
        public static void Strike(Projectile projectile, Thing hit)
        {
            WarheadDeliveryExtension extension = projectile?.def.GetModExtension<WarheadDeliveryExtension>();
            if (extension == null || hit == null || hit.Destroyed || !hit.Spawned) return;
            var detonation = new Detonation { Direct = hit, Share = Math.Clamp(extension.directTargetBlastShare, 0f, 1f) };
            Pending = detonation;
            bool handled = false;
            foreach (Func<Projectile, Thing, bool> handler in DirectHitHandlers)
                if (handler(projectile, hit)) { handled = true; break; }
            if (!handled)
            {
                float penetration = extension.directArmorPenetration >= 0f ? extension.directArmorPenetration : projectile.ArmorPenetration;
                var dinfo = new DamageInfo(extension.DirectDamageDef, extension.directDamageAmount, penetration,
                    ProjectilePhysics.HeadingDegrees(projectile), projectile.Launcher, null, projectile.EquipmentDef,
                    DamageInfo.SourceCategory.ThingOrUnknown, projectile.intendedTarget.Thing);
                hit.TakeDamage(dinfo);
            }
            if (hit is Pawn pawn && pawn.Dead) detonation.Corpse = pawn.Corpse;
        }

        /// <summary>
        /// The same delivery for a warhead that is not a projectile (drones: Switchblade, FPV): strikes
        /// <paramref name="hit"/> with <paramref name="direct"/> and arms the explosion started right after, so the
        /// blast skips the corpse of a pawn the hit killed and a surviving target takes only
        /// <paramref name="directTargetBlastShare"/> of it. Call immediately before GenExplosion.DoExplosion.
        /// </summary>
        public static void Strike(Thing hit, DamageInfo direct, float directTargetBlastShare = 0.25f)
        {
            if (hit == null || hit.Destroyed || !hit.Spawned) return;
            var detonation = new Detonation { Direct = hit, Share = Math.Clamp(directTargetBlastShare, 0f, 1f) };
            Pending = detonation;
            hit.TakeDamage(direct);
            if (hit is Pawn pawn && pawn.Dead) detonation.Corpse = pawn.Corpse;
        }

        internal static void Bind(Explosion explosion, ref List<Thing> ignoredThings)
        {
            Detonation detonation = Pending;
            if (detonation == null) return;
            Pending = null;
            if (detonation.Corpse != null)
            {
                ignoredThings = ignoredThings == null ? new List<Thing>() : new List<Thing>(ignoredThings);
                ignoredThings.Add(detonation.Corpse);
            }
            // A killed or destroyed target is not in the blast; only a standing one needs its share.
            if (!detonation.Direct.Destroyed && !(detonation.Direct is Pawn p && p.Dead)) live[explosion] = detonation;
        }

        internal static void Release(Explosion explosion) => live.Remove(explosion);

        /// <summary>False to skip the damage entirely (share 0).</summary>
        internal static bool ScaleBlast(Thing victim, ref DamageInfo dinfo)
        {
            Explosion explosion = Affecting;
            if (explosion == null || !live.TryGetValue(explosion, out Detonation detonation) || detonation.Direct != victim
                || dinfo.Def != explosion.damType) return true;
            if (detonation.Share <= 0f) return false;
            dinfo.SetAmount(dinfo.Amount * detonation.Share);
            scalingShare = detonation.Share;
            return true;
        }

        internal static void RestoreScale(float share) => scalingShare = share;

        public static void Clear()
        {
            live.Clear();
            Pending = null;
            Affecting = null;
            scalingShare = 0f;
        }
    }

    /// <summary>Direct hit before a contact-fuzed warhead bursts; delayed (landed) fuzes strike nothing directly.</summary>
    [HarmonyPatch(typeof(Projectile_Explosive), "Impact")]
    internal static class WarheadDeliveryImpactPatch
    {
        // Runs after integrations that record the impact context (vehicle armour reads it during the strike).
        [HarmonyPriority(Priority.Low)]
        private static void Prefix(Projectile_Explosive __instance, Thing hitThing, bool blockedByShield, out WarheadDelivery.Detonation __state)
        {
            __state = WarheadDelivery.Pending;
            WarheadDelivery.Pending = null;
            if (blockedByShield || hitThing == null || __instance.def.projectile.explosionDelay != 0) return;
            WarheadDelivery.Strike(__instance, hitThing);
        }

        private static Exception Finalizer(Exception __exception, WarheadDelivery.Detonation __state)
        {
            WarheadDelivery.Pending = __state;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Explosion), nameof(Explosion.StartExplosion))]
    internal static class WarheadDeliveryStartPatch
    {
        private static void Prefix(Explosion __instance, ref List<Thing> ignoredThings) => WarheadDelivery.Bind(__instance, ref ignoredThings);
    }

    [HarmonyPatch(typeof(Explosion), nameof(Explosion.DeSpawn))]
    internal static class WarheadDeliveryEndPatch
    {
        private static void Postfix(Explosion __instance) => WarheadDelivery.Release(__instance);
    }

    [HarmonyPatch(typeof(Explosion), "AffectCell")]
    internal static class WarheadDeliveryCellPatch
    {
        private static void Prefix(Explosion __instance, out Explosion __state)
        {
            __state = WarheadDelivery.Affecting;
            WarheadDelivery.Affecting = __instance;
        }

        private static Exception Finalizer(Exception __exception, Explosion __state)
        {
            WarheadDelivery.Affecting = __state;
            return __exception;
        }
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    internal static class WarheadDeliveryBlastPatch
    {
        [HarmonyPriority(Priority.High)]
        private static bool Prefix(Thing __instance, ref DamageInfo dinfo, ref DamageWorker.DamageResult __result, out float __state)
        {
            __state = WarheadDelivery.FollowingBlastShare;
            if (WarheadDelivery.Affecting == null || WarheadDelivery.ScaleBlast(__instance, ref dinfo)) return true;
            __result = new DamageWorker.DamageResult();
            return false;
        }

        private static Exception Finalizer(Exception __exception, float __state)
        {
            WarheadDelivery.RestoreScale(__state);
            return __exception;
        }
    }
}
