using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace.ModernWar
{
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "get_Projectile")]
    public static class Patch_Verb_Projectile_ModularWeapon
    {
        // Every mod assembly is loaded before patches run. Null without Combat Extended.
        private static readonly Assembly combatExtended = System.Array.Find(
            System.AppDomain.CurrentDomain.GetAssemblies(), assembly => assembly.GetName().Name == "CombatExtended");

        [HarmonyPostfix]
        public static void Postfix(Verb_LaunchProjectile __instance, ref ThingDef __result)
        {
            if (__instance is Verb_ShootModularUnderbarrel) return;
            // CE resolves the projectile from CompAmmoUser.CurrentAmmo. Replacing that
            // result with a vanilla projectile would silently defeat CE ammo selection.
            // Keep the main assembly CE-agnostic by identifying the verb assembly.
            if (combatExtended != null && __instance.GetType().Assembly == combatExtended)
                return;

            ThingWithComps weapon = __instance.EquipmentSource;
            if (weapon == null) return;
            ThingDef replacement = weapon.GetComp<ModularGraph.CompGraphModularWeapon>()?.ProjectileOverride;
            if (replacement != null) __result = replacement;
        }
    }
}
