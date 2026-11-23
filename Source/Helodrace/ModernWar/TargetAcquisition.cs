using System;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Target acquisition: a point whose exact position the firing side knows, from a hovering target-acquisition FPV
    /// drone or a laser spot. Indirect fire aimed within an acquisition radius ignores the crew's own aiming (the
    /// gunner's mortar miss radius factor) and scatters less, least at the point itself and more toward the edge.
    /// </summary>
    public static class TargetAcquisition
    {
        /// <summary>Scatter multiplier for a shot aimed at the acquired point itself.</summary>
        public const float CenterScatterFactor = 0.35f;
        /// <summary>Scatter multiplier for a shot aimed at the edge of the acquisition radius.</summary>
        public const float EdgeScatterFactor = 0.7f;
        /// <summary>Radius around a laser spot that counts as acquired.</summary>
        public const float LaserSpotRadius = 6f;

        /// <summary>
        /// Scatter multiplier for fire aimed at <paramref name="cell"/>: 1 when no acquisition covers it. Only sources
        /// of <paramref name="faction"/> count (null: any).
        /// </summary>
        public static float ScatterFactor(Map map, IntVec3 cell, Faction faction)
        {
            if (map == null || !cell.IsValid)
            {
                return 1f;
            }

            float best = 1f;
            ThingDef droneDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvDrone.FlyingDefName);
            if (droneDef != null)
            {
                foreach (Thing thing in map.listerThings.ThingsOfDef(droneDef))
                {
                    if (thing is FpvDrone drone && drone.IsSpotting && (faction == null || drone.OwnerFaction == faction))
                    {
                        best = Math.Min(best, Factor(drone.Position, FpvModules.SpotterRadius, cell));
                    }
                }
            }

            foreach (LaserSpot spot in LaserDesignation.Spots(map))
            {
                if (faction == null || spot.Faction == faction)
                {
                    best = Math.Min(best, Factor(spot.Cell, LaserSpotRadius, cell));
                }
            }
            return best;
        }

        public static bool IsAcquired(Map map, IntVec3 cell, Faction faction) => ScatterFactor(map, cell, faction) < 1f;

        private static float Factor(IntVec3 center, float radius, IntVec3 cell)
        {
            float distance = center.DistanceTo(cell);
            if (distance > radius)
            {
                return 1f;
            }
            return CenterScatterFactor + (EdgeScatterFactor - CenterScatterFactor) * Math.Clamp(distance / radius, 0f, 1f);
        }
    }

    /// <summary>Remembers the shot being cast so the forced-miss hooks below know where it is aimed.</summary>
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    public static class Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition
    {
        [ThreadStatic] internal static Map shotMap;
        [ThreadStatic] internal static IntVec3 shotCell;
        [ThreadStatic] internal static Faction shotFaction;

        public static void Prefix(Verb_LaunchProjectile __instance)
        {
            shotMap = __instance?.Caster?.Map;
            shotCell = __instance?.CurrentTarget.Cell ?? IntVec3.Invalid;
            shotFaction = __instance?.Caster?.Faction;
        }

        public static void Finalizer()
        {
            shotMap = null;
            shotCell = IntVec3.Invalid;
            shotFaction = null;
        }

        internal static bool Acquired => shotMap != null && TargetAcquisition.IsAcquired(shotMap, shotCell, shotFaction);
    }

    /// <summary>On an acquired point the gunner's own aim (MortarMissRadiusFactor) no longer widens or narrows the scatter.</summary>
    [HarmonyPatch(typeof(VerbProperties), nameof(VerbProperties.GetForceMissFactorFor))]
    public static class Patch_VerbProperties_GetForceMissFactorFor_TargetAcquisition
    {
        public static void Postfix(ref float __result)
        {
            if (Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.Acquired)
            {
                __result = 1f;
            }
        }
    }

    [HarmonyPatch(typeof(VerbUtility), nameof(VerbUtility.CalculateAdjustedForcedMiss))]
    public static class Patch_VerbUtility_CalculateAdjustedForcedMiss_TargetAcquisition
    {
        public static void Postfix(ref float __result)
        {
            Map map = Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.shotMap;
            if (__result > 0f && map != null)
            {
                __result *= TargetAcquisition.ScatterFactor(map, Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.shotCell,
                    Patch_VerbLaunchProjectile_TryCastShot_TargetAcquisition.shotFaction);
            }
        }
    }

    [HarmonyPatch(typeof(LongRangeFireUtility), nameof(LongRangeFireUtility.ScatterCell))]
    public static class Patch_LongRangeFire_ScatterCell_TargetAcquisition
    {
        public static void Prefix(IntVec3 center, Map map, ref float radius)
        {
            radius *= TargetAcquisition.ScatterFactor(map, center, null);
        }
    }
}
