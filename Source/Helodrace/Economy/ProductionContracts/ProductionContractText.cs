using System.Linq;
using RimWorld;
using Verse;

namespace Helodrace.Economy.ProductionContracts;

internal static class ProductionContractText
{
    // Whole silver; the keyed texts name the currency.
    internal static string Money(float value) => ((int)System.Math.Round(value)).ToString("N0");

    internal static string Name(ProductionContractOffer offer) =>
        "HD_ProductionContract_Name".Translate(offer.contract.LabelCap, offer.count, offer.product.label).Resolve();

    internal static string Description(ProductionContractOffer offer)
    {
        string materials = string.Join("\n", offer.materials.Select(m =>
            "HD_ProductionContract_MaterialLine".Translate(m.thingDef.LabelCap, m.count,
                Money(m.count * m.thingDef.BaseMarketValue * offer.priceFactor)).Resolve()));
        string quality = offer.product.HasComp(typeof(CompQuality))
            ? "\n" + "HD_ProductionContract_QualityRule".Translate().Resolve()
            : "";
        return "HD_ProductionContract_Description".Translate(
            offer.client.Name, offer.settlement.Label, offer.count, offer.product.label,
            (offer.deadlineTicks / (float)GenDate.TicksPerDay).ToString("0"),
            offer.supplier.Name, offer.priceFactor.ToStringPercent(), materials,
            Money(offer.supplyListCost * offer.priceFactor), Money(offer.reward), Money(offer.deposit),
            -offer.contract.failureGoodwill, offer.travelTicks.ToStringTicksToDays(),
            offer.contract.supplyArrivalDelayTicks.ToStringTicksToPeriod()).Resolve() + quality;
    }
}
