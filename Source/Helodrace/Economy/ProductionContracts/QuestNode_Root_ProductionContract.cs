using System.Linq;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Economy.ProductionContracts;

public sealed class QuestNode_Root_ProductionContract : QuestNode
{
    public ProductionContractDef contract;

    static bool TryPlanAnyMap(ProductionContractDef contract, out Map map, out ProductionContractOffer offer)
    {
        foreach (Map candidate in Find.Maps.Where(m => m.IsPlayerHome && !m.Tile.LayerDef.isSpace).InRandomOrder())
        {
            if (ProductionContractPlanner.TryPlan(contract, candidate, out offer)) { map = candidate; return true; }
        }
        map = null; offer = null;
        return false;
    }

    protected override bool TestRunInt(Slate slate) => TryPlanAnyMap(contract, out _, out _);

    protected override void RunInt()
    {
        Quest quest = QuestGen.quest;
        Slate slate = QuestGen.slate;
        if (!TryPlanAnyMap(contract, out Map map, out ProductionContractOffer offer))
        {
            Log.Error("[Helodrace] Production contract passed its test run but could not be planned.");
            return;
        }
        slate.Set("map", map);
        slate.Set("settlement", offer.settlement);
        slate.Set("faction", offer.client);
        string accepted = slate.Get<string>("inSignal");
        int deposit = offer.deposit, reward = (int)offer.reward;

        quest.AddPart(new QuestPart_ProductionContractDeposit { deposit = deposit, mapParent = map.Parent });
        quest.AddPart(new QuestPart_InitiateTradeRequest
        {
            inSignal = accepted, settlement = offer.settlement, requestedThingDef = offer.product,
            requestedCount = offer.count, requestDuration = offer.deadlineTicks,
        });
        quest.AddPart(new QuestPart_ProductionContractSupply
        {
            inSignalEnable = accepted, materials = offer.materials, priceFactor = offer.priceFactor,
            arrivalDelayTicks = contract.supplyArrivalDelayTicks, traderKind = contract.supplierTraderKind,
            supplier = offer.supplier, mapParent = map.Parent,
        });
        string delivered = QuestGenUtility.HardcodedSignalWithQuestID("settlement.TradeRequestFulfilled");
        quest.AddPart(new QuestPart_ProductionContractPayout
        {
            inSignal = delivered, reward = reward, deposit = deposit, mapParent = map.Parent,
            rewardItems = offer.rewardItems,
        });

        string timeout = QuestGen.GenerateNewSignal("ProductionContractTimeout");
        quest.Delay(offer.deadlineTicks, null, outSignalComplete: timeout, isQuestTimeout: true);
        quest.End(QuestEndOutcome.Success, inSignal: delivered, sendStandardLetter: true);
        quest.End(QuestEndOutcome.Fail, contract.failureGoodwill, offer.client, timeout, sendStandardLetter: true);
        quest.End(QuestEndOutcome.Fail, inSignal: QuestGenUtility.HardcodedSignalWithQuestID("faction.BecameHostileToPlayer"),
            sendStandardLetter: true);

        slate.Set("contractName", ProductionContractText.Name(offer));
        slate.Set("contractDescription", ProductionContractText.Description(offer));
    }
}
