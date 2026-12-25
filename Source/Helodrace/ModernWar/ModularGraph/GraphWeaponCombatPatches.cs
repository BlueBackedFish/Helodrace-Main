using HarmonyLib;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>A graph rifle fires its bursts at the rate its gas system cycles the carrier.</summary>
    [HarmonyPatch(typeof(Verb), "get_TicksBetweenBurstShots")]
    public static class Patch_Verb_TicksBetweenBurstShots_GraphWeapon
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Verb __instance, ref int __result)
        {
            if (__instance is Verb_ShootModularUnderbarrel) return;
            CompGraphModularWeapon comp = __instance?.EquipmentSource?.TryGetComp<CompGraphModularWeapon>();
            // A mode verb of the gun's own fires as its def says.
            if (comp?.Sharpshooter?.AltVerb == __instance) return;
            GraphWeaponStats stats = comp?.Stats;
            if (stats == null) return;
            __result = comp.ModeBurstInterval(stats.BurstIntervalTicks > 0 ? stats.BurstIntervalTicks : __result);
        }
    }

    /// <summary>The trigger group sets the burst: automatic, a burst limit, or single shots without a gas system.</summary>
    [HarmonyPatch(typeof(Verb), "get_BurstShotCount")]
    public static class Patch_Verb_BurstShotCount_GraphWeapon
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Verb __instance, ref int __result)
        {
            if (__instance is Verb_ShootModularUnderbarrel) return;
            CompGraphModularWeapon comp = __instance?.EquipmentSource?.TryGetComp<CompGraphModularWeapon>();
            // A mode verb of the gun's own fires as its def says.
            if (comp?.Sharpshooter?.AltVerb == __instance) return;
            GraphWeaponStats stats = comp?.Stats;
            if (stats != null) __result = comp.ModeBurstShots(stats.BurstShots);
        }
    }
}
