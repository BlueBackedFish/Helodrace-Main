using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Economy.ProductionContracts;

// Money stored on player home maps: silver for payments, Sthaler notes for the deposit.
internal static class ContractMoney
{
    internal static ThingDef Sthaler => HelodMoneyTrading.MoneyDef;

    /// <summary>What can be taken: not forbidden, and in storage or the home area.</summary>
    internal static IEnumerable<Thing> Payable(Map map, ThingDef currency) =>
        map.listerThings.ThingsOfDef(currency).Where(t => t.Spawned && !t.IsForbidden(Faction.OfPlayer)
            && !t.Position.Fogged(map) && (t.IsInAnyStorage() || map.areaManager.Home[t.Position]));

    internal static int Available(Map map, ThingDef currency) =>
        map == null || currency == null ? 0 : Payable(map, currency).Sum(t => t.stackCount);

    internal static Map MapWith(ThingDef currency, int amount, Map preferred) =>
        preferred != null && preferred.IsPlayerHome && Available(preferred, currency) >= amount ? preferred
            : Find.Maps.FirstOrDefault(m => m.IsPlayerHome && Available(m, currency) >= amount);

    internal static bool TryTake(Map map, ThingDef currency, int amount)
    {
        if (Available(map, currency) < amount) return false;
        foreach (Thing money in Payable(map, currency).ToList())
        {
            if (amount <= 0) break;
            int take = Math.Min(amount, money.stackCount);
            money.SplitOff(take).Destroy();
            amount -= take;
        }
        return true;
    }

    internal static List<Thing> Make(ThingDef currency, int amount)
    {
        var stacks = new List<Thing>();
        while (currency != null && amount > 0)
        {
            Thing money = ThingMaker.MakeThing(currency);
            money.stackCount = Math.Min(amount, currency.stackLimit);
            amount -= money.stackCount;
            stacks.Add(money);
        }
        return stacks;
    }
}

// Accepting requires the deposit in Sthaler on a home map; it is taken at acceptance.
public sealed class QuestPart_ProductionContractDeposit : QuestPart_RequirementsToAccept
{
    public int deposit;
    public MapParent mapParent;
    public bool paid;

    public override AcceptanceReport CanAccept()
    {
        if (paid || ContractMoney.MapWith(ContractMoney.Sthaler, deposit, mapParent?.Map) != null) return true;
        return new AcceptanceReport("HD_ProductionContract_DepositLacking".Translate(ProductionContractText.Money(deposit)));
    }

    public override void PreQuestAccept()
    {
        base.PreQuestAccept();
        if (paid) return;
        Map map = ContractMoney.MapWith(ContractMoney.Sthaler, deposit, mapParent?.Map);
        if (map == null || !ContractMoney.TryTake(map, ContractMoney.Sthaler, deposit))
        {
            Log.Error("[Helodrace] Production contract deposit could not be taken after acceptance check.");
            return;
        }
        paid = true;
        Messages.Message("HD_ProductionContract_DepositPaid".Translate(ProductionContractText.Money(deposit), quest.name), MessageTypeDefOf.NeutralEvent);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref deposit, "deposit");
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_Values.Look(ref paid, "paid");
    }
}

// Sends the dedicated supplier caravan after acceptance and records what the player spent there.
public sealed class QuestPart_ProductionContractSupply : QuestPartActivable
{
    const int RetryTicks = 2500;
    public List<ThingDefCountClass> materials = new();
    public float priceFactor = 1f;
    public int arrivalDelayTicks;
    public TraderKindDef traderKind;
    public Faction supplier;
    public MapParent mapParent;
    public Pawn merchant;
    public float spent;
    int arrivalTick = -1, nextTryTick = -1;
    bool arrived, delayNotified;

    public bool Arrived => arrived;

    protected override void Enable(SignalArgs receivedArgs)
    {
        base.Enable(receivedArgs);
        arrivalTick = nextTryTick = Find.TickManager.TicksGame + arrivalDelayTicks;
    }

    public override void QuestPartTick()
    {
        base.QuestPartTick();
        int now = Find.TickManager.TicksGame;
        if (arrived || now < nextTryTick) return;
        nextTryTick = now + RetryTicks;
        if (TrySend()) return;
        if (!delayNotified && now >= arrivalTick + 2 * GenDate.TicksPerDay)
        {
            delayNotified = true;
            Messages.Message("HD_ProductionContract_SupplyDelayed".Translate(quest.name), MessageTypeDefOf.NeutralEvent);
        }
    }

    bool TrySend()
    {
        Map map = mapParent?.Map;
        if (map == null || !map.IsPlayerHome) map = Find.Maps.FirstOrDefault(m => m.IsPlayerHome);
        if (map == null || supplier == null || supplier.defeated || supplier.HostileTo(Faction.OfPlayer)) return false;
        if (!supplier.def.allowedArrivalTemperatureRange.ExpandedBy(-4f).Includes(map.mapTemperature.OutdoorTemp)) return false;
        var parms = StorytellerUtility.DefaultParmsNow(IncidentDefOf.TraderCaravanArrival.category, map);
        parms.faction = supplier;
        parms.traderKind = traderKind;
        parms.points = Math.Max(120f, parms.points);
        parms.forced = true;
        var before = new HashSet<Pawn>(map.mapPawns.SpawnedPawnsInFaction(supplier));
        StockGenerator_ProductionContractMaterials.Pending = this;
        bool sent;
        try { sent = IncidentDefOf.TraderCaravanArrival.Worker.TryExecute(parms); }
        finally { StockGenerator_ProductionContractMaterials.Pending = null; }
        if (!sent) return false;
        List<Pawn> caravan = map.mapPawns.SpawnedPawnsInFaction(supplier).Where(p => !before.Contains(p)).ToList();
        merchant = caravan.FirstOrDefault(p => p.trader?.traderKind == traderKind) ?? ReplaceMissingMerchant(map, caravan);
        if (merchant == null) { Log.Error("[Helodrace] Production contract supply caravan arrived without a merchant."); return false; }
        RemoveExtraGoods();
        RestockMissingMaterials(caravan);
        arrived = true;
        ProductionContractTrade.ClearCache();
        Messages.Message("HD_ProductionContract_SupplyArrived".Translate(quest.name, priceFactor.ToStringPercent()),
            merchant, MessageTypeDefOf.PositiveEvent);
        return true;
    }

    // The caravan came without its caravan master: one joins it so the order can be bought.
    Pawn ReplaceMissingMerchant(Map map, List<Pawn> caravan)
    {
        Log.Warning("[Helodrace] Production contract supply caravan arrived without its merchant: "
            + string.Join(", ", caravan.Select(p => p.kindDef.defName + (p.trader != null ? " (trader " + p.trader.traderKind?.defName + ")" : ""))));
        Lord lord = caravan.Select(p => p.GetLord()).FirstOrDefault(l => l != null);
        PawnKindDef kind = supplier.def.pawnGroupMakers?.OfType<TraderSpecificPawnGroupMaker>()
            .FirstOrDefault(m => m.traderKindDefName == traderKind.defName)?.traders.FirstOrDefault()?.kind;
        if (lord == null || kind == null || !kind.trader) return null;
        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, supplier, PawnGenerationContext.NonPlayer, map.Tile));
        pawn.mindState.wantsToTradeWithColony = true;
        PawnComponentsUtility.AddAndRemoveDynamicComponents(pawn, true);
        pawn.trader.traderKind = traderKind;
        GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(caravan[0].Position, map, 3), map);
        lord.AddPawn(pawn);
        return pawn;
    }

    // Stock the caravan was generated without, loaded on a pack animal or the merchant.
    void RestockMissingMaterials(List<Pawn> caravan)
    {
        Pawn holder = caravan.FirstOrDefault(p => p.Spawned && p.GetTraderCaravanRole() == TraderCaravanRole.Carrier) ?? merchant;
        foreach (ThingDefCountClass material in materials)
        {
            int missing = material.count - merchant.trader.Goods.Where(t => t.def == material.thingDef).Sum(t => t.stackCount);
            if (missing <= 0) continue;
            foreach (Thing thing in StockGeneratorUtility.TryMakeForStock(material.thingDef, missing, supplier))
                holder.inventory.innerContainer.TryAdd(thing);
        }
    }

    // Trader kinds get extra stock elsewhere (banknotes). This caravan carries only the order.
    void RemoveExtraGoods()
    {
        foreach (Thing good in merchant.trader.Goods.ToList())
            if (!materials.Any(m => m.thingDef == good.def)) good.Destroy();
    }

    public override string DescriptionPart => arrived
        ? "HD_ProductionContract_SupplySpent".Translate(ProductionContractText.Money(spent)).Resolve()
        : null;

    public override IEnumerable<GlobalTargetInfo> QuestLookTargets
    {
        get
        {
            foreach (GlobalTargetInfo target in base.QuestLookTargets) yield return target;
            if (merchant is { Spawned: true }) yield return merchant;
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Collections.Look(ref materials, "materials", LookMode.Deep);
        Scribe_Values.Look(ref priceFactor, "priceFactor", 1f);
        Scribe_Values.Look(ref arrivalDelayTicks, "arrivalDelayTicks");
        Scribe_Defs.Look(ref traderKind, "traderKind");
        Scribe_References.Look(ref supplier, "supplier");
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_References.Look(ref merchant, "merchant");
        Scribe_Values.Look(ref spent, "spent");
        Scribe_Values.Look(ref arrivalTick, "arrivalTick", -1);
        Scribe_Values.Look(ref nextTryTick, "nextTryTick", -1);
        Scribe_Values.Look(ref arrived, "arrived");
        Scribe_Values.Look(ref delayNotified, "delayNotified");
        if (Scribe.mode == LoadSaveMode.PostLoadInit) ProductionContractTrade.ClearCache();
    }
}

// On delivery: what was spent at the supply caravan and the fee in silver, and the
// Sthaler deposit back, all given to the delivering caravan.
public sealed class QuestPart_ProductionContractPayout : QuestPart
{
    public string inSignal;
    public int reward, deposit;
    public List<ThingDefCountClass> rewardItems = new();
    public MapParent mapParent;
    public bool paidOut;

    public override void Notify_QuestSignalReceived(Signal signal)
    {
        base.Notify_QuestSignalReceived(signal);
        if (paidOut || signal.tag != inSignal) return;
        paidOut = true;
        var supply = quest.PartsListForReading.OfType<QuestPart_ProductionContractSupply>().FirstOrDefault();
        int refund = (int)Math.Round(supply?.spent ?? 0f);
        bool depositPaid = quest.PartsListForReading.OfType<QuestPart_ProductionContractDeposit>().Any(d => d.paid);
        int total = refund + reward, returned = depositPaid ? deposit : 0;
        List<Thing> payment = ContractMoney.Make(ThingDefOf.Silver, total);
        payment.AddRange(ContractMoney.Make(ContractMoney.Sthaler, returned));
        foreach (ThingDefCountClass good in rewardItems)
        {
            for (int left = good.count; left > 0;)
            {
                Thing thing = ThingMaker.MakeThing(good.thingDef, good.thingDef.MadeFromStuff ? GenStuff.DefaultStuffFor(good.thingDef) : null);
                thing.stackCount = Math.Min(left, good.thingDef.stackLimit);
                left -= thing.stackCount;
                payment.Add(thing);
            }
        }
        if (signal.args.TryGetArg("CARAVAN", out Caravan caravan) && caravan != null)
        {
            foreach (Thing silver in payment) CaravanInventoryUtility.GiveThing(caravan, silver);
        }
        else
        {
            Map map = mapParent?.Map ?? Find.AnyPlayerHomeMap;
            if (map != null) DropPodUtility.DropThingsNear(DropCellFinder.TradeDropSpot(map), map, payment, canRoofPunch: false, forbid: false);
        }
        Messages.Message("HD_ProductionContract_Paid".Translate(ProductionContractText.Money(total), ProductionContractText.Money(refund), ProductionContractText.Money(reward),
            ProductionContractText.Money(returned), rewardItems.Count > 0 ? ProductionContractText.Goods(rewardItems) : "HD_ProductionContract_NoGoods".Translate().Resolve()),
            MessageTypeDefOf.PositiveEvent);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref inSignal, "inSignal");
        Scribe_Values.Look(ref reward, "reward");
        Scribe_Values.Look(ref deposit, "deposit");
        Scribe_Collections.Look(ref rewardItems, "rewardItems", LookMode.Deep);
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_Values.Look(ref paidOut, "paidOut");
    }
}
