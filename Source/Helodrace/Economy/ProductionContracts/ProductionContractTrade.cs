using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Economy.ProductionContracts;

// Stock of the contract supplier: exactly the materials of the order being sent.
public sealed class StockGenerator_ProductionContractMaterials : StockGenerator
{
    internal static QuestPart_ProductionContractSupply Pending;

    public override IEnumerable<Thing> GenerateThings(PlanetTile forTile, Faction faction = null)
    {
        if (Pending == null) yield break;
        foreach (ThingDefCountClass material in Pending.materials)
            foreach (Thing thing in StockGeneratorUtility.TryMakeForStock(material.thingDef, material.count, faction))
                yield return thing;
    }

    // The supplier only sells; it buys nothing from the colony.
    public override bool HandlesThingDef(ThingDef thingDef) => false;
}

internal static class ProductionContractTrade
{
    static Pawn cachedTrader;
    static QuestPart_ProductionContractSupply cachedPart;

    internal static void ClearCache() { cachedTrader = null; cachedPart = null; }

    internal static QuestPart_ProductionContractSupply SupplyFor(Pawn merchant)
    {
        if (merchant == null) return null;
        if (merchant == cachedTrader) return cachedPart;
        cachedTrader = merchant;
        cachedPart = null;
        foreach (Quest quest in Find.QuestManager.QuestsListForReading)
        {
            if (quest.Historical) continue;
            foreach (QuestPart part in quest.PartsListForReading)
                if (part is QuestPart_ProductionContractSupply supply && supply.merchant == merchant) cachedPart = supply;
        }
        return cachedPart;
    }

    internal static QuestPart_ProductionContractSupply CurrentSupply =>
        TradeSession.Active && !TradeSession.giftMode && TradeSession.trader is Pawn merchant ? SupplyFor(merchant) : null;
}

[HarmonyPatch(typeof(Tradeable), nameof(Tradeable.GetPriceFor))]
internal static class Patch_ProductionContractSupplyPrice
{
    // List price times the contract factor, independent of negotiator and difficulty.
    static void Postfix(Tradeable __instance, TradeAction action, ref float __result)
    {
        if (action != TradeAction.PlayerBuys || __instance.IsCurrency || !__instance.HasAnyThing) return;
        var supply = ProductionContractTrade.CurrentSupply;
        if (supply != null) __result = __instance.AnyThing.MarketValue * supply.priceFactor;
    }
}

[HarmonyPatch(typeof(TradeDeal), nameof(TradeDeal.TryExecute))]
internal static class Patch_ProductionContractSupplySpending
{
    static void Prefix(TradeDeal __instance, out (QuestPart_ProductionContractSupply supply, float value) __state)
    {
        __state = default;
        var supply = ProductionContractTrade.CurrentSupply;
        if (supply == null) return;
        float value = 0f;
        foreach (Tradeable item in __instance.AllTradeables)
            if (!item.IsCurrency && item.ActionToDo == TradeAction.PlayerBuys)
                value += Math.Abs(item.CountToTransfer) * item.GetPriceFor(TradeAction.PlayerBuys);
        __state = (supply, value);
    }

    static void Postfix(bool __result, bool actuallyTraded, (QuestPart_ProductionContractSupply supply, float value) __state)
    {
        if (__result && actuallyTraded && __state.supply != null) __state.supply.spent += __state.value;
    }
}
