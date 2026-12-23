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

        /// <summary>
        /// Starts reloading the weapon in hand. The shooter keeps moving and doing whatever it was doing; only
        /// the weapon is unavailable until the reload ends. <paramref name="interruptible"/>: a weapon loaded one
        /// round at a time may fire the rounds already in. <paramref name="restart"/>: reload even when full.
        /// </summary>
        public static void RequestReload(Pawn pawn, Thing weapon, bool interruptible = false, bool restart = false)
        {
            if (pawn == null || weapon == null || !CanStartReload(pawn, weapon)) return;
            weapon.TryGetComp<CompPersonalMagazine>().StartReload(interruptible, restart);
        }

        internal static bool CanStartReload(Pawn pawn, Thing weapon)
            => pawn.Spawned && !pawn.Dead && !pawn.Downed
               && pawn.equipment?.Primary == weapon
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

    /// <summary>Draws a progress bar over each pawn that is reloading.</summary>
    public sealed class MapComponent_PersonalReload : MapComponent
    {
        public MapComponent_PersonalReload(Map map) : base(map) { }

        public override void MapComponentUpdate()
        {
            if (!PersonalReload.Enabled) return;
            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                CompPersonalMagazine magazine = pawns[i].equipment?.Primary?.TryGetComp<CompPersonalMagazine>();
                if (magazine?.Reloading != true) continue;
                GenDraw.FillableBarRequest bar = new GenDraw.FillableBarRequest
                {
                    center = pawns[i].DrawPos + new UnityEngine.Vector3(0f, 0.1f, 0.6f),
                    size = new UnityEngine.Vector2(0.8f, 0.14f),
                    fillPercent = magazine.LoadsOneAtATime ? magazine.StepReloadProgress : magazine.ReloadProgress,
                    filledMat = ReloadBar.Filled,
                    unfilledMat = ReloadBar.Unfilled,
                    margin = 0.1f,
                };
                GenDraw.DrawFillableBar(bar);
            }
        }
    }

    [StaticConstructorOnStartup]
    internal static class ReloadBar
    {
        public static readonly UnityEngine.Material Filled = SolidColorMaterials.SimpleSolidColorMaterial(new UnityEngine.Color(0.85f, 0.75f, 0.25f));
        public static readonly UnityEngine.Material Unfilled = SolidColorMaterials.SimpleSolidColorMaterial(new UnityEngine.Color(0.15f, 0.15f, 0.15f));
    }

    // ---- Firing hooks ----

    /// <summary>The round in the chamber chooses the bullet: a shotgun's secondary shell, or the next of a mixed magazine.</summary>
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "get_Projectile")]
    public static class Patch_Verb_Projectile_PersonalMixedMagazine
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Low)]
        public static void Postfix(Verb_LaunchProjectile __instance, ref ThingDef __result)
        {
            ThingDef chambered = PersonalReload.MagazineOf(__instance)?.NextProjectile;
            if (chambered != null) __result = chambered;
        }
    }

    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    public static class Patch_Verb_TryCastShot_PersonalMagazine
    {
        // Before the shot's effects, which ask what kind of round was fired.
        [HarmonyPostfix]
        [HarmonyPriority(Priority.First)]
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

    /// <summary>An empty weapon does not start a burst, nor does one that is being reloaded; its holder reloads instead.</summary>
    [HarmonyPatch(typeof(Verb), nameof(Verb.TryStartCastOn), new[] { typeof(LocalTargetInfo), typeof(LocalTargetInfo),
        typeof(bool), typeof(bool), typeof(bool), typeof(bool) })]
    public static class Patch_Verb_TryStartCastOn_PersonalMagazine
    {
        [HarmonyPrefix]
        public static bool Prefix(Verb __instance, ref bool __result)
        {
            CompPersonalMagazine magazine = PersonalReload.MagazineOf(__instance);
            if (magazine == null) return true;
            if (magazine.Empty)
            {
                if (__instance.CasterPawn is Pawn pawn) PersonalReload.RequestReload(pawn, magazine.parent);
                if (magazine.Empty) { __result = false; return false; }
            }
            if (!magazine.BlocksFiring) return true;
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

    /// <summary>Equipped weapons are not ticked by the game, so the reload clock runs from the holder's equipment tracker.</summary>
    [HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.EquipmentTrackerTick))]
    public static class Patch_EquipmentTracker_PersonalReloadTick
    {
        [HarmonyPostfix]
        public static void Postfix(Pawn_EquipmentTracker __instance)
            => __instance.Primary?.TryGetComp<CompPersonalMagazine>()?.TickReload();
    }
}
