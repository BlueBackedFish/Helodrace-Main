using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Economy.ProductionContracts;

internal static class ContractSilver
{
    static IEnumerable<Thing> Payable(Map map) =>
        map.listerThings.ThingsOfDef(ThingDefOf.Silver).Where(t => t.Spawned && !t.IsForbidden(Faction.OfPlayer)
            && !t.Position.Fogged(map) && (t.IsInAnyStorage() || map.areaManager.Home[t.Position]));

    internal static int Available(Map map) => map == null ? 0 : Payable(map).Sum(t => t.stackCount);

    internal static Map MapWith(int amount, Map preferred) =>
        preferred != null && preferred.IsPlayerHome && Available(preferred) >= amount ? preferred
            : Find.Maps.FirstOrDefault(m => m.IsPlayerHome && Available(m) >= amount);

    internal static bool TryTake(Map map, int amount)
    {
        if (Available(map) < amount) return false;
        foreach (Thing silver in Payable(map).ToList())
        {
            if (amount <= 0) break;
            int take = Math.Min(amount, silver.stackCount);
            silver.SplitOff(take).Destroy();
            amount -= take;
        }
        return true;
    }

    internal static List<Thing> Make(int amount)
    {
        var stacks = new List<Thing>();
        while (amount > 0)
        {
            Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
            silver.stackCount = Math.Min(amount, ThingDefOf.Silver.stackLimit);
            amount -= silver.stackCount;
            stacks.Add(silver);
        }
        return stacks;
    }
}

// Accepting requires the silver deposit on a home map; it is taken at acceptance.
public sealed class QuestPart_ProductionContractDeposit : QuestPart_RequirementsToAccept
{
    public int deposit;
    public MapParent mapParent;
    public bool paid;

    public override AcceptanceReport CanAccept()
    {
        if (paid || ContractSilver.MapWith(deposit, mapParent?.Map) != null) return true;
        return new AcceptanceReport("HD_ProductionContract_DepositLacking".Translate(ProductionContractText.Money(deposit)));
    }

    public override void PreQuestAccept()
    {
        base.PreQuestAccept();
        if (paid) return;
        Map map = ContractSilver.MapWith(deposit, mapParent?.Map);
        if (map == null || !ContractSilver.TryTake(map, deposit))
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
        merchant = map.mapPawns.SpawnedPawnsInFaction(supplier)
            .FirstOrDefault(p => !before.Contains(p) && p.trader?.traderKind == traderKind);
        if (merchant == null) { Log.Error("[Helodrace] Production contract supply caravan arrived without a merchant."); return false; }
        RemoveExtraGoods();
        arrived = true;
        ProductionContractTrade.ClearCache();
        Messages.Message("HD_ProductionContract_SupplyArrived".Translate(quest.name, priceFactor.ToStringPercent()),
            merchant, MessageTypeDefOf.PositiveEvent);
        return true;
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

// On delivery: what was spent at the supply caravan, the fee and the deposit, paid to the delivering caravan.
public sealed class QuestPart_ProductionContractPayout : QuestPart
{
    public string inSignal;
    public int reward, deposit;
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
        int total = refund + reward + (depositPaid ? deposit : 0);
        List<Thing> payment = ContractSilver.Make(total);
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
            ProductionContractText.Money(depositPaid ? deposit : 0)), MessageTypeDefOf.PositiveEvent);
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref inSignal, "inSignal");
        Scribe_Values.Look(ref reward, "reward");
        Scribe_Values.Look(ref deposit, "deposit");
        Scribe_References.Look(ref mapParent, "mapParent");
        Scribe_Values.Look(ref paidOut, "paidOut");
    }
}
