using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Helodrace
{
    public static class BTXDrugUtility
    {
        public const string AromaticBaseOilDefName = "HD_AromaticBaseOil";
        public const string PlainDogChewDefName = "HD_PlainDogChew";
        public const string AdministerJobDefName = "HD_AdministerRequiredDrug";

        private static readonly Dictionary<string, List<ThingDef>> DrugDefsByChemical = new Dictionary<string, List<ThingDef>>();

        public static List<ThingDef> GetDrugDefsForChemical(ChemicalDef chemical)
        {
            if (chemical == null || string.IsNullOrEmpty(chemical.defName))
            {
                return new List<ThingDef>();
            }

            if (DrugDefsByChemical.TryGetValue(chemical.defName, out List<ThingDef> cached))
            {
                return cached;
            }

            List<ThingDef> defs = new List<ThingDef>();
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (HasChemical(def, chemical))
                {
                    defs.Add(def);
                }
            }

            DrugDefsByChemical[chemical.defName] = defs;
            return defs;
        }

        public static bool HasChemical(ThingDef def, ChemicalDef chemical)
        {
            if (def?.comps == null || chemical == null)
            {
                return false;
            }

            for (int i = 0; i < def.comps.Count; i++)
            {
                if (def.comps[i] is CompProperties_Drug drugProps && drugProps.chemical == chemical)
                {
                    return true;
                }
            }

            return false;
        }

        public static int GetBTXDrugPriority(Pawn consumer, ThingDef def)
        {
            if (!BTXUtility.ContainsBTX(def))
            {
                return int.MaxValue;
            }

            string defName = def.defName;
            if (BTXUtility.HasRawBTXMadmanTrait(consumer))
            {
                if (defName == BTXUtility.NaphthaThingDefName) return 0;
                if (defName == AromaticBaseOilDefName) return 1;
                if (defName == PlainDogChewDefName) return 2;
                return 3;
            }

            if (defName == PlainDogChewDefName) return 0;
            if (defName == AromaticBaseOilDefName) return 1;
            if (defName == BTXUtility.NaphthaThingDefName) return 3;
            return 2;
        }

        public static int GetDrugPriority(Pawn consumer, ChemicalDef chemical, ThingDef def)
        {
            if (chemical == null || def == null)
            {
                return int.MaxValue;
            }

            if (chemical.defName == BTXUtility.ChemicalDefName)
            {
                return GetBTXDrugPriority(consumer, def);
            }

            return HasChemical(def, chemical) ? 0 : int.MaxValue;
        }

        public static Thing FindBestBTXDrugFor(Pawn pawn, bool allowMap = true)
        {
            ChemicalDef btxDef = DefDatabase<ChemicalDef>.GetNamedSilentFail(BTXUtility.ChemicalDefName);
            return btxDef == null ? null : FindBestChemicalDrugFor(pawn, pawn, btxDef, allowMap);
        }

        public static Thing FindBestChemicalDrugFor(Pawn getter, Pawn consumer, ChemicalDef chemical, bool allowMap = true)
        {
            if (getter == null || consumer == null || chemical == null)
            {
                return null;
            }

            Thing bestInventory = null;
            int bestInventoryPriority = int.MaxValue;
            ThingOwner<Thing> inventory = getter.inventory?.innerContainer;
            if (inventory != null)
            {
                for (int i = 0; i < inventory.Count; i++)
                {
                    Thing item = inventory[i];
                    if (item == null || item.Destroyed || item.stackCount <= 0)
                    {
                        continue;
                    }

                    int priority = GetDrugPriority(consumer, chemical, item.def);
                    if (priority < bestInventoryPriority)
                    {
                        bestInventory = item;
                        bestInventoryPriority = priority;
                    }
                }
            }

            if (bestInventory != null)
            {
                return bestInventory;
            }

            if (!allowMap || !getter.Spawned || getter.Map == null)
            {
                return null;
            }

            List<ThingDef> drugDefs = GetDrugDefsForChemical(chemical);
            Thing bestMap = null;
            int bestMapPriority = int.MaxValue;
            int bestDistSq = int.MaxValue;
            for (int d = 0; d < drugDefs.Count; d++)
            {
                ThingDef drugDef = drugDefs[d];
                int priority = GetDrugPriority(consumer, chemical, drugDef);
                if (priority > bestMapPriority)
                {
                    continue;
                }

                List<Thing> things = getter.Map.listerThings.ThingsOfDef(drugDef);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing candidate = things[i];
                    if (candidate == null || candidate.Destroyed || !candidate.Spawned || candidate.stackCount <= 0)
                    {
                        continue;
                    }

                    if (candidate.IsForbidden(getter))
                    {
                        continue;
                    }

                    if (!getter.CanReserveAndReach(candidate, PathEndMode.ClosestTouch, Danger.Deadly))
                    {
                        continue;
                    }

                    int distSq = (candidate.Position - getter.Position).LengthHorizontalSquared;
                    if (priority < bestMapPriority || (priority == bestMapPriority && distSq < bestDistSq))
                    {
                        bestMap = candidate;
                        bestMapPriority = priority;
                        bestDistSq = distSq;
                    }
                }
            }

            return bestMap;
        }

        public static bool TryFindBestChemicalDrugInCaravan(
            Caravan caravan,
            Pawn consumer,
            ChemicalDef chemical,
            out Thing bestDrug,
            out Pawn bestOwner)
        {
            bestDrug = null;
            bestOwner = null;
            if (caravan == null || consumer == null || chemical == null)
            {
                return false;
            }

            int bestPriority = int.MaxValue;
            List<Thing> items = CaravanInventoryUtility.AllInventoryItems(caravan);
            for (int i = 0; i < items.Count; i++)
            {
                Thing item = items[i];
                if (item == null || item.Destroyed || item.stackCount <= 0)
                {
                    continue;
                }

                int priority = GetDrugPriority(consumer, chemical, item.def);
                if (priority < bestPriority)
                {
                    bestDrug = item;
                    bestPriority = priority;
                }
            }

            if (bestDrug == null)
            {
                return false;
            }

            bestOwner = CaravanInventoryUtility.GetOwnerOf(caravan, bestDrug);
            return true;
        }

        public static void CountChemicalStockOnMap(
            Map map,
            ChemicalDef chemical,
            out int carriedCount,
            out int mapCount,
            Pawn onlyInventoryOfPawn = null)
        {
            carriedCount = 0;
            mapCount = 0;
            if (map == null || chemical == null)
            {
                return;
            }

            List<ThingDef> defs = GetDrugDefsForChemical(chemical);
            for (int d = 0; d < defs.Count; d++)
            {
                List<Thing> things = map.listerThings.ThingsOfDef(defs[d]);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing t = things[i];
                    if (t == null || t.Destroyed || !t.Spawned || t.stackCount <= 0 || t.IsForbidden(Faction.OfPlayer))
                    {
                        continue;
                    }

                    mapCount += t.stackCount;
                }
            }

            if (onlyInventoryOfPawn != null)
            {
                carriedCount = CountChemicalInInventory(onlyInventoryOfPawn, chemical);
                return;
            }

            List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                carriedCount += CountChemicalInInventory(colonists[i], chemical);
            }
        }

        public static void CountChemicalStockInCaravan(
            Caravan caravan,
            ChemicalDef chemical,
            out int carriedCount,
            out int totalCount,
            Pawn onlyInventoryOfPawn = null)
        {
            carriedCount = 0;
            totalCount = 0;
            if (caravan == null || chemical == null)
            {
                return;
            }

            List<Thing> items = CaravanInventoryUtility.AllInventoryItems(caravan);
            for (int i = 0; i < items.Count; i++)
            {
                Thing item = items[i];
                if (item == null || item.Destroyed || item.stackCount <= 0 || !HasChemical(item.def, chemical))
                {
                    continue;
                }

                totalCount += item.stackCount;
                if (onlyInventoryOfPawn == null || CaravanInventoryUtility.GetOwnerOf(caravan, item) == onlyInventoryOfPawn)
                {
                    carriedCount += item.stackCount;
                }
            }
        }

        public static int CountChemicalInInventory(Pawn pawn, ChemicalDef chemical)
        {
            ThingOwner<Thing> inventory = pawn?.inventory?.innerContainer;
            if (inventory == null || chemical == null)
            {
                return 0;
            }

            int count = 0;
            for (int i = 0; i < inventory.Count; i++)
            {
                Thing item = inventory[i];
                if (item != null && !item.Destroyed && item.stackCount > 0 && HasChemical(item.def, chemical))
                {
                    count += item.stackCount;
                }
            }

            return count;
        }

        public static string FormatStockLine(Pawn pawn, ChemicalDef chemical, string mapKey, string caravanKey)
        {
            if (pawn == null || chemical == null)
            {
                return string.Empty;
            }

            if (pawn.Spawned && pawn.Map != null)
            {
                CountChemicalStockOnMap(pawn.Map, chemical, out int carried, out int mapCount, pawn);
                return mapKey.Translate(carried, mapCount).ToString();
            }

            Caravan caravan = pawn.GetCaravan();
            if (caravan != null)
            {
                CountChemicalStockInCaravan(caravan, chemical, out int carried, out int total, pawn);
                return caravanKey.Translate(carried, total).ToString();
            }

            return string.Empty;
        }

        public static Need_Chemical GetBTXNeed(Pawn pawn)
        {
            NeedDef needDef = DefDatabase<NeedDef>.GetNamedSilentFail(BTXUtility.ChemicalNeedDefName);
            return needDef == null ? null : pawn?.needs?.TryGetNeed(needDef) as Need_Chemical;
        }

        public static ChemicalDef GetBTXChemical()
        {
            return DefDatabase<ChemicalDef>.GetNamedSilentFail(BTXUtility.ChemicalDefName);
        }

        public static ChemicalDef GetAmphetamineChemical()
        {
            return DefDatabase<ChemicalDef>.GetNamedSilentFail("BD_Amphetamines");
        }

        public static bool HasActiveChemicalDependency(Pawn pawn, ChemicalDef chemical, out Hediff_ChemicalDependency dependency)
        {
            dependency = null;
            if (pawn?.health?.hediffSet == null || chemical == null)
            {
                return false;
            }

            List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is Hediff_ChemicalDependency dep && dep.chemical == chemical)
                {
                    dependency = dep;
                    return true;
                }
            }

            return false;
        }

        public static string FormatDaysRemaining(float days)
        {
            float clampedDays = MathF.Max(0f, days);
            int ticks = (int)MathF.Round(clampedDays * GenDate.TicksPerDay);
            return ticks.ToStringTicksToPeriod(allowSeconds: false, shortForm: true, canUseDecimals: true, allowYears: false);
        }
    }

    [HarmonyPatch(typeof(JobGiver_SatisfyChemicalNeed), "FindDrugFor")]
    public static class Patch_JobGiver_SatisfyChemicalNeed_FindDrugFor
    {
        [HarmonyPrefix]
        public static bool Prefix(Pawn pawn, Need_Chemical need, ref Thing __result)
        {
            if (need?.def?.defName != BTXUtility.ChemicalNeedDefName)
            {
                return true;
            }

            __result = BTXDrugUtility.FindBestBTXDrugFor(pawn, allowMap: true);
            return false;
        }
    }

    [HarmonyPatch(typeof(Caravan_NeedsTracker), "TrySatisfyChemicalNeed")]
    public static class Patch_Caravan_NeedsTracker_TrySatisfyChemicalNeed
    {
        private static readonly MethodInfo IngestDrugMethod = AccessTools.Method(
            typeof(Caravan_NeedsTracker),
            "IngestDrug",
            new[] { typeof(Pawn), typeof(Thing), typeof(Pawn) });

        [HarmonyPostfix]
        public static void Postfix(Caravan_NeedsTracker __instance, Caravan ___caravan, Pawn pawn, Need_Chemical chemical)
        {
            if (___caravan == null || pawn == null || pawn.Dead || chemical == null)
            {
                return;
            }

            if (chemical.def?.defName != BTXUtility.ChemicalNeedDefName
                || chemical.CurLevel >= BTXUtility.AutomaticRefillThreshold
                || !BTXUtility.IsDependencyAgeActive(pawn))
            {
                return;
            }

            ChemicalDef btxDef = BTXDrugUtility.GetBTXChemical();
            if (!BTXDrugUtility.TryFindBestChemicalDrugInCaravan(___caravan, pawn, btxDef, out Thing drug, out Pawn owner))
            {
                return;
            }

            if (IngestDrugMethod != null)
            {
                IngestDrugMethod.Invoke(__instance, new object[] { pawn, drug, owner });
                return;
            }

            Thing taken = drug.stackCount > 1 ? drug.SplitOff(1) : drug;
            if (taken == drug && owner?.inventory?.innerContainer != null)
            {
                owner.inventory.innerContainer.Remove(drug);
            }
            taken.Ingested(pawn, 0f);
        }
    }

    [HarmonyPatch(typeof(Hediff_ChemicalDependency), nameof(Hediff_ChemicalDependency.TipStringExtra), MethodType.Getter)]
    public static class Patch_Hediff_ChemicalDependency_TipStringExtra
    {
        [HarmonyPostfix]
        public static void Postfix(Hediff_ChemicalDependency __instance, ref string __result)
        {
            if (__instance?.pawn == null || __instance.chemical == null)
            {
                return;
            }

            string stockLine = BTXDrugUtility.FormatStockLine(
                __instance.pawn,
                __instance.chemical,
                "HD_DrugDep_HediffTip_StockMap",
                "HD_DrugDep_HediffTip_StockCaravan");
            if (string.IsNullOrEmpty(stockLine))
            {
                return;
            }

            __result = string.IsNullOrEmpty(__result) ? stockLine : __result + "\n" + stockLine;
        }
    }
}
