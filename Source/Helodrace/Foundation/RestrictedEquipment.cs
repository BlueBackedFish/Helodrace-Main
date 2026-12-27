using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Marks an item that never turns up in random item sets such as quest rewards, ruins and drops.
    /// The loading windows do not offer ammunition marked with it.
    /// </summary>
    public sealed class RestrictedEquipmentExtension : DefModExtension { }

    public static class RestrictedEquipment
    {
        /// <summary>True when the player may not pick this item. God mode shows it for testing.</summary>
        public static bool HiddenFromPlayer(ThingDef def)
            => !DebugSettings.godMode && def != null && def.HasModExtension<RestrictedEquipmentExtension>();
    }

    [HarmonyPatch(typeof(ThingSetMakerUtility), nameof(ThingSetMakerUtility.CanGenerate))]
    public static class Patch_ThingSetMakerUtility_RestrictedEquipment
    {
        public static void Postfix(ThingDef thingDef, ref bool __result)
        {
            if (__result && thingDef.HasModExtension<RestrictedEquipmentExtension>()) __result = false;
        }
    }
}
