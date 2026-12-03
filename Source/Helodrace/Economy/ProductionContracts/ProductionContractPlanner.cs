using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Economy.ProductionContracts;

public sealed class ProductionContractOffer
{
    public ProductionContractDef contract;
    public RecipeDef recipe;
    public ThingDef product;
    public ThingDef stuff;
    public int count, batches;
    public float workTicks;
    public List<ThingDefCountClass> materials = new();
    public float neededMaterialCost, supplyListCost;
    public float reward, priceFactor;
    // Goods paid with the fee.
    public List<ThingDefCountClass> rewardItems = new();
    // Deposit in Sthaler notes, worth the def's share of the needed materials.
    public int deposit;
    public int deadlineTicks, travelTicks;
    public Settlement settlement;
    public Faction client, supplier;
}

public static class ProductionContractPlanner
{
    public static bool Craftable(RecipeDef recipe)
    {
        if (recipe == null || !recipe.AvailableNow) return false;
        foreach (Map map in Find.Maps)
        {
            if (!map.IsPlayerHome) continue;
            foreach (ThingDef user in recipe.AllRecipeUsers)
            {
                if (!user.IsBuildingArtificial) continue;
                foreach (Building building in map.listerBuildings.AllBuildingsColonistOfDef(user))
                    if (LinkedFacilityRecipes.IsAvailable(recipe, building)) return true;
            }
        }
        return false;
    }

    public static Faction ActiveFaction(FactionDef def) =>
        Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f =>
            f.def == def && !f.defeated && !f.HostileTo(Faction.OfPlayer));

    static bool HasOpenRequest(Settlement settlement)
    {
        if (settlement.GetComponent<TradeRequestComp>() is not { } comp || comp.ActiveRequest) return true;
        foreach (Quest quest in Find.QuestManager.QuestsListForReading)
        {
            if (quest.Historical) continue;
            foreach (QuestPart part in quest.PartsListForReading)
                if (part is QuestPart_InitiateTradeRequest request && request.settlement == settlement) return true;
        }
        return false;
    }

    public static Settlement NearestClientSettlement(ProductionContractDef contract, Map map)
    {
        PlanetTile origin = map.Tile;
        return Find.WorldObjects.Settlements
            .Where(s => s.Faction?.def == contract.clientFaction && !s.Faction.HostileTo(Faction.OfPlayer)
                && s.Tile.Valid && s.Tile.Layer == origin.Layer && !HasOpenRequest(s)
                && Find.WorldReachability.CanReach(origin, s.Tile)
                && Find.WorldGrid.ApproxDistanceInTiles(origin, s.Tile) < contract.maxSettlementTileDistance)
            .OrderBy(s => Find.WorldGrid.ApproxDistanceInTiles(origin, s.Tile))
            .FirstOrDefault();
    }

    // Exact inputs of one bill. Filter ingredients use their cheapest allowed material.
    public static List<ThingDefCountClass> MaterialsPerBatch(RecipeDef recipe)
    {
        var result = new List<ThingDefCountClass>();
        foreach (IngredientCount ingredient in recipe.ingredients)
        {
            ThingDef def = ingredient.IsFixedIngredient ? ingredient.FixedIngredient
                : ingredient.filter.AllowedThingDefs
                    .Where(d => recipe.fixedIngredientFilter == null || recipe.fixedIngredientFilter.Allows(d))
                    .OrderBy(d => d.BaseMarketValue).FirstOrDefault();
            if (def == null) return null;
            int count = ingredient.CountRequiredOfFor(def, recipe);
            if (count <= 0) continue;
            ThingDefCountClass existing = result.FirstOrDefault(m => m.thingDef == def);
            if (existing != null) existing.count += count;
            else result.Add(new ThingDefCountClass(def, count));
        }
        return result;
    }

    static int ProductPerBatch(RecipeDef recipe, ThingDef product) =>
        recipe.products.FirstOrDefault(p => p.thingDef == product)?.count ?? 0;

    public static bool TryPlan(ProductionContractDef contract, Map map, out ProductionContractOffer offer)
    {
        offer = null;
        if (map == null || contract == null) return false;
        return contract.items.Where(i => Craftable(i.recipe)).TryRandomElementByWeight(i => i.weight, out ProductionContractItem item)
            && PlanItem(contract, map, item, out offer);
    }

    // Splits the item budget evenly over distinct pool entries; an entry too expensive for its share is dropped.
    public static List<ThingDefCountClass> RollRewardItems(ProductionContractDef contract, float fee)
    {
        var result = new List<ThingDefCountClass>();
        float budget = fee * contract.rewardItemFractionOfFee;
        if (budget <= 0f || contract.rewardItems.NullOrEmpty()) return result;
        var pool = contract.rewardItems.ToList();
        int kinds = Math.Min(contract.rewardItemKinds.RandomInRange, pool.Count);
        for (int i = 0; i < kinds; i++)
        {
            if (!pool.TryRandomElementByWeight(r => r.weight, out ProductionContractRewardItem pick)) break;
            pool.Remove(pick);
            float share = budget / (kinds - i);
            int count = Math.Min(pick.maxCount, (int)Math.Round(share / pick.thingDef.BaseMarketValue));
            if (count < 1) continue;
            budget -= count * pick.thingDef.BaseMarketValue;
            result.Add(new ThingDefCountClass(pick.thingDef, count));
        }
        return result;
    }

    // Plans one order for a given item. Craftability is the caller's check.
    public static bool PlanItem(ProductionContractDef contract, Map map, ProductionContractItem item, out ProductionContractOffer offer)
    {
        offer = null;
        Faction client = ActiveFaction(contract.clientFaction);
        Faction supplier = ActiveFaction(contract.supplierFaction);
        if (client == null || supplier == null) return false;
        Settlement settlement = NearestClientSettlement(contract, map);
        if (settlement == null) return false;

        RecipeDef recipe = item.recipe;
        ThingDef product = recipe.ProducedThingDef;
        int perBatch = ProductPerBatch(recipe, product);
        List<ThingDefCountClass> batchMaterials = MaterialsPerBatch(recipe);
        if (perBatch <= 0 || batchMaterials.NullOrEmpty()
            || batchMaterials.Any(m => !m.thingDef.tradeability.TraderCanSell())) return false;
        ThingDef stuff = product.MadeFromStuff
            ? batchMaterials.Select(m => m.thingDef).FirstOrDefault(d => d.IsStuff && product.stuffCategories.Any(c => d.stuffProps.categories.Contains(c)))
            : null;
        if (product.MadeFromStuff && stuff == null) return false;

        float batchWork = recipe.WorkAmountForStuff(stuff);
        float batchCost = batchMaterials.Sum(m => m.count * m.thingDef.BaseMarketValue);
        if (batchWork <= 0f || batchCost <= 0f) return false;
        float workBudget = contract.workDaysRange.RandomInRange * GenDate.TicksPerDay * item.suitability;
        float moneyBudget = contract.materialBudgetByWealth.Evaluate(WealthUtility.PlayerWealth);
        int batches = Math.Max(1, Math.Min((int)Math.Round(workBudget / batchWork), (int)(moneyBudget / batchCost)));

        offer = new ProductionContractOffer
        {
            contract = contract, recipe = recipe, product = product, stuff = stuff,
            batches = batches, count = batches * perBatch, workTicks = batches * batchWork,
            settlement = settlement, client = client, supplier = supplier,
            priceFactor = contract.supplyPriceFactorRange.RandomInRange,
        };
        foreach (ThingDefCountClass m in batchMaterials)
        {
            int needed = m.count * batches;
            offer.neededMaterialCost += needed * m.thingDef.BaseMarketValue;
            int supplied = (int)Math.Ceiling(needed * (1f + contract.materialMargin));
            offer.materials.Add(new ThingDefCountClass(m.thingDef, supplied));
            offer.supplyListCost += supplied * m.thingDef.BaseMarketValue;
        }
        float fee = offer.workTicks * contract.rewardPerWorkTick + offer.neededMaterialCost * contract.rewardFractionOfMaterials;
        offer.reward = (float)Math.Round(fee * contract.rewardRandomFactor.RandomInRange);
        offer.rewardItems = RollRewardItems(contract, offer.reward);
        float sthalerValue = HelodMoneyTrading.MoneyDef?.BaseMarketValue ?? 0f;
        if (sthalerValue <= 0f) return false;
        offer.deposit = Math.Max(1, (int)Math.Ceiling(offer.neededMaterialCost * contract.depositFractionOfMaterials / sthalerValue));

        offer.travelTicks = CaravanArrivalTimeEstimator.EstimatedTicksToArrive(map.Tile, settlement.Tile, null);
        float days = contract.deadlineBaseDays + (contract.supplyArrivalDelayTicks + offer.travelTicks) / (float)GenDate.TicksPerDay
            + offer.workTicks / GenDate.TicksPerDay * contract.deadlineDaysPerWorkDay;
        offer.deadlineTicks = Math.Clamp((int)Math.Ceiling(days), contract.deadlineDaysClamp.min, contract.deadlineDaysClamp.max) * GenDate.TicksPerDay;
        return true;
    }
}
