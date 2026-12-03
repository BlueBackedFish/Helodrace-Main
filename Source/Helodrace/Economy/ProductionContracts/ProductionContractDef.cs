using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.Economy.ProductionContracts;

// One order type. The quest root reads every number from here.
public sealed class ProductionContractDef : Def
{
    public FactionDef clientFaction;
    public FactionDef supplierFaction;
    public TraderKindDef supplierTraderKind;
    public List<ProductionContractItem> items = new();

    // Crafting budget in work ticks at work speed 1, before the item's suitability.
    public FloatRange workDaysRange = new(3f, 6f);
    // Material list price allowed by colony wealth, so the order stays payable.
    public SimpleCurve materialBudgetByWealth;
    public float deadlineBaseDays = 4f;
    public float deadlineDaysPerWorkDay = 1.6f;
    public IntRange deadlineDaysClamp = new(10, 60);
    public float maxSettlementTileDistance = 30f;

    // Fee = crafting work x wage + material list price x handling share. Intermediate goods
    // are priced below their inputs here, so product market value is not a usable basis.
    public float rewardPerWorkTick = 0.0036f;
    public float rewardFractionOfMaterials = 0.1f;
    // Goods paid on top of the fee: their market value totals this share of the fee, drawn
    // from the pool the client faction would actually trade.
    public float rewardItemFractionOfFee = 0.3f;
    public IntRange rewardItemKinds = new(1, 2);
    public List<ProductionContractRewardItem> rewardItems = new();
    public FloatRange rewardRandomFactor = new(0.9f, 1.1f);
    // Deposit value as a share of the needed materials' list price, paid in Sthaler.
    public float depositFractionOfMaterials = 0.25f;
    public FloatRange supplyPriceFactorRange = new(0.9f, 1f);
    public float materialMargin = 0.05f;
    public int supplyArrivalDelayTicks = 30000;
    public int failureGoodwill = -15;

    public override IEnumerable<string> ConfigErrors()
    {
        foreach (string error in base.ConfigErrors()) yield return error;
        if (clientFaction == null || supplierFaction == null || supplierTraderKind == null)
            yield return "clientFaction, supplierFaction and supplierTraderKind are required";
        if (items.NullOrEmpty()) yield return "no contract items";
        if (materialBudgetByWealth == null) yield return "materialBudgetByWealth is required";
        foreach (ProductionContractRewardItem reward in rewardItems)
        {
            if (reward.thingDef == null) yield return "reward item without thingDef";
            else if (reward.thingDef.BaseMarketValue <= 0f) yield return reward.thingDef.defName + " reward item has no market value";
        }
        foreach (ProductionContractItem item in items)
        {
            if (item.recipe == null) { yield return "item without recipe"; continue; }
            if (item.recipe.ProducedThingDef == null) yield return item.recipe.defName + " has no single product";
            if (item.suitability <= 0f) yield return item.recipe.defName + " suitability must be positive";
        }
    }
}

public sealed class ProductionContractItem
{
    public RecipeDef recipe;
    // How well the item suits standardized mass production. It scales the crafting budget.
    public float suitability = 1f;
    public float weight = 1f;
}

public sealed class ProductionContractRewardItem
{
    public ThingDef thingDef;
    public float weight = 1f;
    // Never pay more than this many, however large the fee is.
    public int maxCount = 100;
}
