using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace;

// On a building with CompAffectedByFacilities: the listed facilities link to it
// from anywhere on the map, ignoring their distance, adjacency and line-of-sight
// rules. Other buildings still link those facilities under their normal rules.
public sealed class RemoteFacilityLinkExtension : DefModExtension
{
    public List<ThingDef> facilities = new List<ThingDef>();

    internal static bool Allows(ThingDef building, ThingDef facility)
        => building?.GetModExtension<RemoteFacilityLinkExtension>()?.facilities.Contains(facility) == true;
}

[HarmonyPatch(typeof(CompAffectedByFacilities), nameof(CompAffectedByFacilities.CanPotentiallyLinkTo_Static),
    new[] { typeof(ThingDef), typeof(IntVec3), typeof(Rot4), typeof(ThingDef), typeof(IntVec3), typeof(Rot4), typeof(Map) })]
internal static class Patch_RemoteFacilityLinkPlacement
{
    private static bool Prefix(ThingDef facilityDef, ThingDef myDef, ref bool __result)
    {
        if (!RemoteFacilityLinkExtension.Allows(myDef, facilityDef)) return true;
        __result = true;
        return false;
    }
}

[HarmonyPatch(typeof(CompAffectedByFacilities), "IsPotentiallyValidFacilityForMe_Static",
    new[] { typeof(ThingDef), typeof(IntVec3), typeof(Rot4), typeof(ThingDef), typeof(IntVec3), typeof(Rot4), typeof(Map) })]
internal static class Patch_RemoteFacilityLinkSight
{
    private static bool Prefix(ThingDef facilityDef, ThingDef myDef, ref bool __result)
    {
        if (!RemoteFacilityLinkExtension.Allows(myDef, facilityDef)) return true;
        __result = true;
        return false;
    }
}
