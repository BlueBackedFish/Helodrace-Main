using System;
using HarmonyLib;
using Helodrace.ModernWar;
using RimWorld;
using Verse;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation.Roe
{
    /// <summary>Damage being applied to one thing, from before it is dealt until it is done.</summary>
    internal sealed class RoeDamageFrame
    {
        internal static RoeDamageFrame Current;

        internal readonly RoeOperation operation;
        internal readonly Thing victim;
        internal readonly RoeCulprit culprit;
        internal readonly RoePersonStatus? status;
        internal readonly bool intentional;
        private readonly DamageInfo dinfo;
        private readonly bool lingering;
        private readonly bool wasDowned;
        private readonly int hitPoints;
        private readonly float unitValue;
        private readonly RoePropertyOwner owner;
        private readonly bool isProperty;
        private readonly RoeDamageFrame previous;
        private bool closed;

        private RoeDamageFrame(RoeOperation operation, Thing victim, RoeCulprit culprit, DamageInfo dinfo)
        {
            this.operation = operation;
            this.victim = victim;
            this.culprit = culprit;
            this.dinfo = dinfo;
            RoeScope scope = RoeScope.Current;
            Thing target = dinfo.IntendedTarget ?? scope?.intended;
            // The game gives melee blows and executions no target: whoever is struck was meant.
            intentional = target != null ? target == victim : dinfo.Tool != null || dinfo.Def == DamageDefOf.ExecutionCut;
            lingering = target == null && scope?.blast != true && (dinfo.Def == DamageDefOf.Flame || dinfo.Def == DamageDefOf.Burn);
            if (victim is Pawn pawn)
            {
                status = operation.StatusOf(pawn);
                wasDowned = pawn.Downed;
            }
            else if (culprit.isPlayer && victim.Spawned && victim.def.useHitPoints && RoeProperty.Counts(victim))
            {
                isProperty = true;
                hitPoints = victim.HitPoints;
                owner = RoeProperty.OwnerOf(victim, operation.Map);
                unitValue = victim.GetStatValue(StatDefOf.MarketValueIgnoreHp) * victim.stackCount / Math.Max(1, victim.MaxHitPoints);
            }
            previous = Current;
            Current = this;
        }

        internal static RoeDamageFrame Open(Thing victim, DamageInfo dinfo)
        {
            if (!(victim is Pawn) && !(victim is Building) && victim.def.category != ThingCategory.Item) return null;
            RoeOperation operation = RoeTracker.On(victim.MapHeld);
            if (operation == null || victim.Destroyed || dinfo.Def == null || !dinfo.Def.harmsHealth || dinfo.Amount <= 0f) return null;
            if (dinfo.Def == DamageDefOf.SurgicalCut || !dinfo.Def.ExternalViolenceFor(victim)) return null;
            // Damage passed on to the same thing is already inside the outer frame.
            if (For(victim) != null) return null;
            return new RoeDamageFrame(operation, victim, RoeScope.Resolve(dinfo.Instigator), dinfo);
        }

        internal static RoeDamageFrame For(Thing victim)
        {
            for (RoeDamageFrame frame = Current; frame != null; frame = frame.previous)
                if (frame.victim == victim) return frame;
            return null;
        }

        internal RoeKiller Killer => culprit.isPlayer ? RoeKiller.Player : culprit.known ? RoeKiller.Other : RoeKiller.Unknown;

        internal void Complete(float damageDealt)
        {
            if (victim is Pawn pawn)
            {
                if (pawn.Downed && !wasDowned) operation.NotifyDowned(pawn);
                if (!status.HasValue || status.Value == RoePersonStatus.Combatant || pawn == culprit.thing) return;
                if (damageDealt <= 0f && !pawn.Dead) return;
                operation.NotifyHurt(pawn, status.Value, culprit, intentional, damageDealt);
                if (culprit.isPlayer && !RoeProperty.IsLessLethal(dinfo.Def))
                    operation.NotifyHit(pawn, status.Value, culprit, dinfo, intentional, lingering);
                return;
            }
            if (!isProperty) return;
            int left = victim.Destroyed ? 0 : Math.Max(0, victim.HitPoints);
            if (left < hitPoints) operation.NotifyProperty(victim, owner, (hitPoints - left) * unitValue, victim.Destroyed);
        }

        internal void Close()
        {
            if (closed) return;
            closed = true;
            Current = previous;
        }
    }

    internal static class RoeProperty
    {
        internal static bool Counts(Thing thing)
            => !(thing is Corpse) && (thing.def.category == ThingCategory.Item
                || (thing is Building && thing.def.building?.isNaturalRock != true));

        // Loose items belong to nobody in the game: at home they are the player's, elsewhere the place's.
        internal static RoePropertyOwner OwnerOf(Thing thing, Map map)
        {
            Faction faction = thing.Faction;
            if (faction == null) return thing.def.category == ThingCategory.Item && map.IsPlayerHome ? RoePropertyOwner.Own : RoePropertyOwner.Neutral;
            if (faction == Faction.OfPlayer) return RoePropertyOwner.Own;
            return faction.HostileTo(Faction.OfPlayer) ? RoePropertyOwner.Hostile : RoePropertyOwner.Neutral;
        }

        internal static bool IsLessLethal(DamageDef damage)
        {
            foreach (RoeWeaponCategoryDef category in DefDatabase<RoeWeaponCategoryDef>.AllDefsListForReading)
                if (category.lessLethal && category.damageDefs.Contains(damage)) return true;
            return false;
        }
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Launch), new[]
    {
        typeof(Thing), typeof(UnityEngine.Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
        typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef)
    })]
    internal static class Patch_Roe_Launch
    {
        // UnityEngine.Vector3 is the signature of Projectile.Launch in 1.7; it is converted here, once.
        private static void Postfix(Projectile __instance, Thing launcher, UnityEngine.Vector3 origin, LocalTargetInfo intendedTarget, Thing equipment)
        {
            if (!RoeTracker.AnyActive) return;
            RoeOperation operation = RoeTracker.On(__instance.Map);
            if (operation == null) return;
            RoeCulprit culprit = RoeScope.Resolve(launcher);
            if (culprit.isPlayer)
                operation.NotifyLaunch(__instance, culprit, launcher, new Vector2(origin.x, origin.z), intendedTarget, equipment);
        }
    }

    [HarmonyPatch(typeof(Explosion), nameof(Explosion.StartExplosion))]
    internal static class Patch_Roe_Explosion
    {
        // The blast goes on for some ticks after the scope that caused it has closed.
        internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Explosion, RoeScope> Causes =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Explosion, RoeScope>();

        private static void Postfix(Explosion __instance)
        {
            if (!RoeTracker.AnyActive) return;
            RoeOperation operation = RoeTracker.On(__instance.Map);
            if (operation == null) return;
            if (__instance.instigator == null && RoeScope.Current != null) Causes.AddOrUpdate(__instance, RoeScope.Current);
            // A projectile's blast was judged when it was launched.
            if (__instance.projectile != null) return;
            RoeCulprit culprit = RoeScope.Resolve(__instance.instigator);
            if (culprit.isPlayer) operation.NotifyBlast(__instance, culprit);
        }
    }

    [HarmonyPatch(typeof(Explosion), "AffectCell")]
    internal static class Patch_Roe_ExplosionCell
    {
        private static void Prefix(Explosion __instance, out RoeScope __state)
        {
            __state = null;
            if (!RoeTracker.AnyActive || RoeTracker.On(__instance.Map) == null) return;
            Patch_Roe_Explosion.Causes.TryGetValue(__instance, out RoeScope cause);
            __state = new RoeScope(cause?.culprit ?? default, cause?.intended, true);
        }

        private static void Finalizer(RoeScope __state) => __state?.Dispose();
    }

    [HarmonyPatch(typeof(Thing), nameof(Thing.TakeDamage))]
    internal static class Patch_Roe_TakeDamage
    {
        private static void Prefix(Thing __instance, DamageInfo dinfo, out RoeDamageFrame __state)
            => __state = RoeTracker.AnyActive ? RoeDamageFrame.Open(__instance, dinfo) : null;

        private static void Postfix(RoeDamageFrame __state, DamageWorker.DamageResult __result)
            => __state?.Complete(__result?.totalDamageDealt ?? 0f);

        private static void Finalizer(RoeDamageFrame __state) => __state?.Close();
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    internal static class Patch_Roe_Kill
    {
        internal sealed class Death
        {
            public RoeOperation operation;
            public RoePersonStatus? status;
            public RoeCulprit culprit;
            public RoeKiller killer;
            public bool intentional;
        }

        private static void Prefix(Pawn __instance, DamageInfo? dinfo, out Death __state)
        {
            __state = null;
            if (!RoeTracker.AnyActive || __instance.Dead) return;
            RoeOperation operation = RoeTracker.On(__instance.MapHeld);
            if (operation == null) return;
            RoeDamageFrame frame = RoeDamageFrame.For(__instance);
            if (frame != null)
            {
                __state = new Death { operation = operation, status = frame.status, culprit = frame.culprit, killer = frame.Killer, intentional = frame.intentional };
                return;
            }
            // Outside a hit the game may still name what the wound came from; surgery is not the operation's doing.
            RoeCulprit culprit = dinfo.HasValue && dinfo.Value.Def != DamageDefOf.SurgicalCut ? RoeScope.Resolve(dinfo.Value.Instigator) : default;
            __state = new Death
            {
                operation = operation, status = operation.StatusOf(__instance), culprit = culprit,
                killer = culprit.isPlayer ? RoeKiller.Player : culprit.known ? RoeKiller.Other : RoeKiller.Unknown,
                intentional = dinfo.HasValue && dinfo.Value.IntendedTarget == __instance
            };
        }

        private static void Postfix(Pawn __instance, Death __state)
        {
            if (__state != null && __instance.Dead)
                __state.operation.NotifyDeath(__instance, __state.status, __state.culprit, __state.killer, __state.intentional);
        }
    }

    // ---- Support whose damage carries no instigator ----

    [HarmonyPatch(typeof(FpvDrone), "Impact")]
    internal static class Patch_Roe_FpvImpact
    {
        private static void Prefix(FpvDrone __instance, out RoeScope __state)
            => __state = RoeTracker.AnyActive ? new RoeScope(RoeCulprit.Of(__instance)) : null;

        private static void Finalizer(RoeScope __state) => __state?.Dispose();
    }

    [HarmonyPatch(typeof(FpvDrone), "ReleaseRound")]
    internal static class Patch_Roe_FpvRelease
    {
        internal static Pawn Releasing;

        private static void Prefix(FpvDrone __instance) => Releasing = __instance.Operator;

        private static void Finalizer() => Releasing = null;
    }

    [HarmonyPatch(typeof(FpvDroppedRound), nameof(FpvDroppedRound.Release))]
    internal static class Patch_Roe_FpvRoundReleased
    {
        private static void Postfix(FpvDroppedRound __instance)
        {
            if (Patch_Roe_FpvRelease.Releasing != null) RoeCulprit.ReleasedBy.AddOrUpdate(__instance, Patch_Roe_FpvRelease.Releasing);
        }
    }

    [HarmonyPatch(typeof(FpvDroppedRound), "Tick")]
    internal static class Patch_Roe_FpvRoundBurst
    {
        private static void Prefix(FpvDroppedRound __instance, out RoeScope __state)
            => __state = RoeTracker.AnyActive ? new RoeScope(RoeCulprit.Of(__instance)) : null;

        private static void Finalizer(RoeScope __state) => __state?.Dispose();
    }

    // A bomb names its caller but not that it came from an aircraft.
    [HarmonyPatch(typeof(MapComponent_HelodCasSupport), "ImpactBomb")]
    internal static class Patch_Roe_CasBomb
    {
        private static void Prefix(HelodCasFallingBomb bomb, out RoeScope __state)
            => __state = RoeTracker.AnyActive && bomb != null ? new RoeScope(RoeCulprit.Of(bomb.Caller), support: true) : null;

        private static void Finalizer(RoeScope __state) => __state?.Dispose();
    }

    [HarmonyPatch(typeof(MapComponent_HelodSniperSupport), nameof(MapComponent_HelodSniperSupport.TryQueueStrike))]
    internal static class Patch_Roe_SniperCalled
    {
        private static void Postfix(MapComponent __instance, bool __result, Thing target, Pawn caller)
        {
            if (!__result || target == null || caller == null || !RoeTracker.AnyActive || RoeTracker.On(__instance.map) == null) return;
            __instance.map.GetComponent<MapComponent_RulesOfEngagement>().sniperCallers[target.thingIDNumber] = caller;
        }
    }

    [HarmonyPatch(typeof(HelodSniperSupportUtility), nameof(HelodSniperSupportUtility.TryApplyShot))]
    internal static class Patch_Roe_SniperShot
    {
        private static void Prefix(Thing target, Map map, out RoeScope __state)
        {
            __state = null;
            if (!RoeTracker.AnyActive || target == null || RoeTracker.On(map) == null) return;
            map.GetComponent<MapComponent_RulesOfEngagement>().sniperCallers.TryGetValue(target.thingIDNumber, out Pawn caller);
            __state = new RoeScope(caller != null ? RoeCulprit.Of(caller) : RoeCulprit.PlayerSupport("HD_Roe_SniperSupport".Translate()), target);
        }

        private static void Finalizer(RoeScope __state) => __state?.Dispose();
    }
}
