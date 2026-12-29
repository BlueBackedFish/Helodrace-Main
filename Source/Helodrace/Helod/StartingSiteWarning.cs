using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helodrace.Economy;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Warns, when the starting tile of a Helod scenario is confirmed, that the Mercantile Association's settlements are far
    /// away or cannot be reached on foot at all.
    /// </summary>
    public static class StartingSiteWarning
    {
        private const string HelodColony = "HD_HelodPlayerColony";
        public const int FarTiles = 30;

        /// <summary>The warning for a tile, or null when a settlement of the Association is near enough.</summary>
        public static string For(PlanetTile tile)
        {
            List<Settlement> settlements = Find.WorldObjects.Settlements
                .Where(s => s.Faction?.def.defName == GameComponent_CommercialUnionProtection.LowFactionDefName
                    && s.Tile.Layer == tile.Layer && Find.WorldReachability.CanReach(tile, s.Tile))
                .OrderBy(s => Find.WorldGrid.ApproxDistanceInTiles(tile, s.Tile)).ToList();
            if (settlements.Count == 0)
            {
                return "HD_StartingSite_AssociationUnreachable".Translate().Resolve();
            }

            // Tiles differ in size, so the straight line, counted in average tiles, can come out a little longer than the way on foot.
            bool near = settlements.TakeWhile(s => Find.WorldGrid.ApproxDistanceInTiles(tile, s.Tile) <= FarTiles * 1.5f)
                .Any(s => Find.WorldGrid.TraversalDistanceBetween(tile, s.Tile, false, FarTiles + 1) <= FarTiles);
            return near ? null : "HD_StartingSite_AssociationFar".Translate(settlements[0].Label,
                Find.WorldGrid.ApproxDistanceInTiles(tile, settlements[0].Tile).ToString("N0")).Resolve();
        }

        internal static bool Applies => Current.ProgramState == ProgramState.Entry && Faction.OfPlayerSilentFail?.def.defName == HelodColony;
    }

    // The game gathers these texts into one confirmation when the player goes on from the site page.
    [HarmonyPatch(typeof(SettlementProximityGoodwillUtility), "GetConfirmationDescriptions")]
    internal static class Patch_StartingSiteWarning
    {
        private static void Postfix(PlanetTile tile, ref IEnumerable<TaggedString> __result)
        {
            if (StartingSiteWarning.Applies && StartingSiteWarning.For(tile) is string warning)
            {
                __result = __result.Append(warning);
            }
        }
    }
}
