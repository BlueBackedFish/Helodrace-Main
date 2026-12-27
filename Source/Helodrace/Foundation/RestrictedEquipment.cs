using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace.Foundation
{
    /// <summary>Marks an item that never turns up in random item sets such as quest rewards, ruins and drops.</summary>
    public sealed class RestrictedEquipmentExtension : DefModExtension { }

    [HarmonyPatch(typeof(ThingSetMakerUtility), nameof(ThingSetMakerUtility.CanGenerate))]
    public static class Patch_ThingSetMakerUtility_RestrictedEquipment
    {
        public static void Postfix(ThingDef thingDef, ref bool __result)
        {
            if (__result && thingDef.HasModExtension<RestrictedEquipmentExtension>()) __result = false;
        }
    }
}
