using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Helodrace.ModernWar;
using Helodrace.ModernWar.ModularGraph;

namespace Helodrace
{
    [DefOf]
    public static class PersonalReloadDefOf
    {
        public static JobDef HD_ReloadPersonalWeapon;

        static PersonalReloadDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(PersonalReloadDefOf));
    }

    /// <summary>
    /// Experimental personal firearm reloading. Weapons hold their real magazine or belt; an empty one stops
    /// the burst and the shooter reloads (time only, no ammunition item). An integration that owns ammunition
    /// (Combat Extended) switches this and personal mixed magazines off by being active, or by adding to
    /// <see cref="ExternalAmmunitionOwners"/>; it can read <see cref="PersonalMagazineExtension"/> for magazine sizes.
    /// </summary>
    public static class PersonalReload
    {
        public const string CombatExtendedPackageId = "ceteam.combatextended";

        /// <summary>Integrations that manage personal weapon ammunition themselves. Return true to take over.</summary>
        public static readonly List<Func<bool>> ExternalAmmunitionOwners = new List<Func<bool>>();

        private static bool? combatExtendedActive;

        public static bool ExternalAmmunitionOwner
        {
            get
            {
                // The active mod list is fixed for the session.
                combatExtendedActive ??= ModsConfig.IsActive(CombatExtendedPackageId);
                if (combatExtendedActive.Value) return true;
                for (int i = 0; i < ExternalAmmunitionOwners.Count; i++)
                    if (ExternalAmmunitionOwners[i]()) return true;
                return false;
            }
        }

        public static bool Setting => HelodraceBase.Instance?.RaidOptions?.personalReload ?? false;
        public static bool Enabled => Setting && !ExternalAmmunitionOwner;

        public static CompPersonalMagazine MagazineOf(Verb verb)
        {
            if (verb == null || verb.IsMeleeAttack || verb is Verb_ShootModularUnderbarrel) return null;
            // Combat Extended verbs keep their own magazine.
            if (IsCombatExtendedVerb(verb.GetType())) return null;
            return verb.EquipmentSource?.GetComp<CompPersonalMagazine>();
        }

        private static readonly Dictionary<System.Reflection.Assembly, bool> combatExtendedAssemblies =
            new Dictionary<System.Reflection.Assembly, bool>();

        private static bool IsCombatExtendedVerb(Type type)
        {
            System.Reflection.Assembly assembly = type.Assembly;
            if (!combatExtendedAssemblies.TryGetValue(assembly, out bool ce))
                combatExtendedAssemblies[assembly] = ce = assembly.GetName().Name == "CombatExtended";
            return ce;
        }

        /// <summary>Starts the reload on the next map tick, outside the verb and job that asked for it.</summary>
        public static void RequestReload(Pawn pawn, Thing weapon)
        {
            if (pawn?.Map == null || weapon == null) return;
            pawn.Map.GetComponent<MapComponent_PersonalReload>()?.Request(pawn, weapon);
        }

        internal static bool CanStartReload(Pawn pawn, Thing weapon)
            => pawn.Spawned && !pawn.Dead && !pawn.Downed && pawn.jobs != null
               && pawn.equipment?.Primary == weapon
               && pawn.CurJobDef != PersonalReloadDefOf.HD_ReloadPersonalWeapon
               && weapon.TryGetComp<CompPersonalMagazine>() is CompPersonalMagazine magazine
               && magazine.UsesReload;

        /// <summary>Adds the magazine comp to every personal firearm that has a magazine to track.</summary>
        internal static void InjectComps()
        {
            int count = 0;
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!def.IsRangedWeapon || def.building != null) continue;
                bool tracked = def.HasModExtension<PersonalMagazineExtension>()
                    || def.GetCompProperties<CompProperties_GraphModularWeapon>() != null
                    || def.GetCompProperties<CompProperties_ModularWeaponNode>()?.isAssemblyRoot == true;
                if (!tracked || def.GetCompProperties<CompProperties_PersonalMagazine>() != null) continue;
                def.comps ??= new List<CompProperties>();
                def.comps.Add(new CompProperties_PersonalMagazine());
                count++;
            }
            if (Prefs.DevMode) Log.Message($"[Helodrace] Personal magazine tracking added to {count} weapons.");
        }
    }

    /// <summary>Queued reload starts, run from the map tick so no verb or job driver is interrupted mid-call.</summary>
    public sealed class MapComponent_PersonalReload : MapComponent
    {
        private readonly List<(Pawn pawn, Thing weapon)> pending = new List<(Pawn, Thing)>();

        public MapComponent_PersonalReload(Map map) : base(map) { }

        public void Request(Pawn pawn, Thing weapon)
        {
            for (int i = 0; i < pending.Count; i++)
                if (pending[i].pawn == pawn) return;
            pending.Add((pawn, weapon));
        }

        public override void MapComponentTick()
        {
            if (pending.Count == 0) return;
            for (int i = 0; i < pending.Count; i++)
            {
                (Pawn pawn, Thing weapon) = pending[i];
                if (pawn.Map != map || !PersonalReload.CanStartReload(pawn, weapon)) continue;
                Job job = JobMaker.MakeJob(PersonalReloadDefOf.HD_ReloadPersonalWeapon, weapon, pawn);
                pawn.jobs.StartJob(job, JobCondition.InterruptForced, cancelBusyStances: false);
            }
            pending.Clear();
        }
    }

    /// <summary>Stands still for the weapon's reload time, then fills its magazine.</summary>
    public sealed class JobDriver_ReloadPersonalWeapon : JobDriver
    {
        private Thing Weapon => job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => pawn.equipment?.Primary != Weapon || Weapon.TryGetComp<CompPersonalMagazine>() == null);
            CompPersonalMagazine magazine = Weapon?.TryGetComp<CompPersonalMagazine>();
            int ticks = Math.Max(1, (magazine?.ReloadSeconds ?? 3f).SecondsToTicks());
            Toil wait = Toils_General.Wait(ticks);
            wait.WithProgressBarToilDelay(TargetIndex.B);
            yield return wait;
            Toil finish = ToilMaker.MakeToil("FinishPersonalReload");
            finish.initAction = () => Weapon?.TryGetComp<CompPersonalMagazine>()?.Refill();
            finish.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return finish;
        }
    }

    // ---- Firing hooks ----

    /// <summary>Mixed magazines choose the bullet of the round in the chamber.</summary>
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "get_Projectile")]
    public static class Patch_Verb_Projectile_PersonalMixedMagazine
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Low)]
        public static void Postfix(Verb_LaunchProjectile __instance, ref ThingDef __result)
        {
            ThingDef mixed = PersonalReload.MagazineOf(__instance)?.MixedProjectile;
            if (mixed != null) __result = mixed;
        }
    }

    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    public static class Patch_Verb_TryCastShot_PersonalMagazine
    {
        [HarmonyPostfix]
        public static void Postfix(Verb_LaunchProjectile __instance, bool __result)
        {
            if (__result) PersonalReload.MagazineOf(__instance)?.NotifyShotFired();
        }
    }

    /// <summary>An empty magazine ends the burst.</summary>
    [HarmonyPatch(typeof(Verb), nameof(Verb.Available))]
    public static class Patch_Verb_Available_PersonalMagazine
    {
        [HarmonyPostfix]
        public static void Postfix(Verb __instance, ref bool __result)
        {
            if (!__result || !__instance.Bursting) return;
            if (PersonalReload.MagazineOf(__instance)?.Empty == true) __result = false;
        }
    }

    /// <summary>An empty weapon does not start a burst; its holder reloads instead.</summary>
    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo),
        typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
    public static class Patch_Verb_TryStartCastOn_PersonalMagazine
    {
        [HarmonyPrefix]
        public static bool Prefix(Verb __instance, ref bool __result)
        {
            CompPersonalMagazine magazine = PersonalReload.MagazineOf(__instance);
            if (magazine?.Empty != true) return true;
            if (__instance.CasterPawn is Pawn pawn) PersonalReload.RequestReload(pawn, magazine.parent);
            __result = false;
            return false;
        }
    }

    /// <summary>A burst that emptied the magazine is followed by a reload.</summary>
    [HarmonyPatch(typeof(Verb), "TryCastNextBurstShot")]
    public static class Patch_Verb_TryCastNextBurstShot_PersonalMagazine
    {
        [HarmonyPostfix]
        public static void Postfix(Verb __instance)
        {
            if (__instance.Bursting) return;
            CompPersonalMagazine magazine = PersonalReload.MagazineOf(__instance);
            if (magazine?.Empty == true && __instance.CasterPawn is Pawn pawn)
                PersonalReload.RequestReload(pawn, magazine.parent);
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetGizmos))]
    public static class Patch_Pawn_GetGizmos_PersonalMagazine
    {
        [HarmonyPostfix]
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> values, Pawn __instance)
        {
            if (values != null)
                foreach (Gizmo gizmo in values) yield return gizmo;
            CompPersonalMagazine magazine = __instance?.equipment?.Primary?.TryGetComp<CompPersonalMagazine>();
            if (magazine != null && __instance.Drafted)
                foreach (Gizmo gizmo in magazine.EquippedGizmos(__instance)) yield return gizmo;
        }
    }
}
