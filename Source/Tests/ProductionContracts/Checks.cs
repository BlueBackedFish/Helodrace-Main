using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Helodrace.Economy.ProductionContracts;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Tests.ProductionContracts;

// Actual 1.7 check: both production contract quests from generation to payout or failure.
public sealed class Checks : GameComponent
{
    bool started; string output;
    public Checks(Game game) { }
    static T Def<T>(string n) where T : Verse.Def => DefDatabase<T>.GetNamed(n);
    void Write(string line) => File.AppendAllText(Path.Combine(output, "checks.txt"), line + "\n");
    void Check(bool ok, string message) { if (!ok) throw new Exception(message); Write("PASS: " + message); }

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdProductionContracts", out output)) return;
        started = true;
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual 1.7 production contract checks\n");
        try
        {
            Find.TickManager.Pause();
            Run(Find.CurrentMap);
            Write("COMPLETE");
            Waylith.EngineApplication.Instance.Quit(0);
        }
        catch (Exception e) { Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }
    }

    static Faction Prepare(FactionDef def)
    {
        Faction faction = Find.FactionManager.FirstFactionOfDef(def);
        faction.ChangeGoodwill_Debug(Faction.OfPlayer, 30 - faction.GoodwillWith(Faction.OfPlayer));
        return faction;
    }

    void EnsureSettlement(Faction faction, Map map)
    {
        bool near = Find.WorldObjects.Settlements.Any(s => s.Faction == faction && s.Tile.Layer == map.Tile.Layer
            && Find.WorldReachability.CanReach(map.Tile, s.Tile) && Find.WorldGrid.ApproxDistanceInTiles(map.Tile, s.Tile) < 20f);
        if (near) return;
        Check(TileFinder.TryFindPassableTileWithTraversalDistance(map.Tile, 3, 8, out PlanetTile tile,
            t => !Find.WorldObjects.AnyWorldObjectAt(t) && TileFinder.IsValidTileForNewSettlement(t)), "Found a tile for a nearby client settlement");
        var settlement = (Settlement)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
        settlement.SetFaction(faction);
        settlement.Tile = tile;
        settlement.Name = SettlementNameGenerator.GenerateSettlementName(settlement);
        Find.WorldObjects.Add(settlement);
        Write("Created client settlement for " + faction.Name);
    }

    static ThingDef Sthaler => DefDatabase<ThingDef>.GetNamed("HD_Money");

    static int ColonySilver(Map map) => ColonyMoney(map, ThingDefOf.Silver);

    static int ColonyMoney(Map map, ThingDef currency) => map.listerThings.ThingsOfDef(currency).Sum(t => t.stackCount);

    static void SpawnSilver(Map map, IntVec3 near, int amount) => SpawnMoney(map, near, ThingDefOf.Silver, amount);

    static void SpawnMoney(Map map, IntVec3 near, ThingDef currency, int amount)
    {
        foreach (Thing stack in SplitStacks(currency, amount))
        {
            GenPlace.TryPlaceThing(stack, near, map, ThingPlaceMode.Near, out Thing placed);
            map.areaManager.Home[placed.Position] = true;
        }
    }

    static IEnumerable<Thing> SplitStacks(ThingDef def, int amount)
    {
        while (amount > 0)
        {
            Thing t = ThingMaker.MakeThing(def, GenStuff.DefaultStuffFor(def));
            t.stackCount = Math.Min(amount, def.stackLimit);
            amount -= t.stackCount;
            t.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
            yield return t;
        }
    }

    static T Part<T>(Quest quest) where T : QuestPart => quest.PartsListForReading.OfType<T>().Single();

    void Run(Map map)
    {
        Find.ResearchManager.DebugSetAllProjectsFinished();
        var mass = Def<ProductionContractDef>("HD_Contract_MassProduction");
        var munitions = Def<ProductionContractDef>("HD_Contract_Munitions");
        Faction low = Prepare(mass.clientFaction), high = Prepare(munitions.clientFaction);
        EnsureSettlement(low, map);
        EnsureSettlement(high, map);
        Check(!ProductionContractPlanner.TryPlan(mass, map, out _), "No order without a built workshop that can make an item");

        IntVec3 center = map.Center;
        Thing bench = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_BasicWorkbench"), GenStuff.DefaultStuffFor(Def<ThingDef>("HD_BasicWorkbench"))),
            CellFinder.StandableCellNear(center + new IntVec3(-8, 0, -8), map, 10), map);
        bench.SetFaction(Faction.OfPlayer);
        Check(ProductionContractPlanner.Craftable(Def<RecipeDef>("HD_MakeBasicElectricalComponentsBulk10")), "Workbench recipe is craftable after research and building");
        Check(!ProductionContractPlanner.Craftable(Def<RecipeDef>("HD_Make_Gun_M1Garand_Weapon")), "M1 Hartwell still needs its linked lathe and mill facilities");

        // Quantity table with the same random state for each item.
        Write("Wealth " + WealthUtility.PlayerWealth.ToString("0"));
        var counts = new Dictionary<string, int>();
        foreach (ProductionContractDef contract in new[] { mass, munitions })
            foreach (ProductionContractItem item in contract.items)
            {
                Rand.PushState(1234);
                bool planned = ProductionContractPlanner.PlanItem(contract, map, item, out ProductionContractOffer o);
                Rand.PopState();
                Check(planned, "Planned " + item.recipe.defName);
                counts[item.recipe.defName] = o.count;
                Write($"  {contract.defName} {o.product.defName}: count {o.count} ({o.batches} bills), work {o.workTicks / 60000f:0.0} pawn-days, materials {o.neededMaterialCost:0} (supply {o.supplyListCost * o.priceFactor:0} at {o.priceFactor:0.00}), fee {o.reward:0}, deposit {o.deposit:0}, deadline {o.deadlineTicks / 60000} d, " +
                    string.Join(", ", o.materials.Select(m => m.thingDef.defName + " x" + m.count)));
                Check(o.priceFactor >= 0.9f && o.priceFactor <= 1f, "Supply price is list price or slightly below");
                float depositValue = o.deposit * Sthaler.BaseMarketValue;
                Check(o.deposit > 0 && Math.Abs(depositValue - o.neededMaterialCost * contract.depositFractionOfMaterials) < Sthaler.BaseMarketValue,
                    $"Deposit {o.deposit} Sthaler is worth {contract.depositFractionOfMaterials:P0} of material cost {o.neededMaterialCost:0}");
            }
        Check(counts["HD_Make_Gun_M1Garand_Weapon"] > counts["HD_Make_Gun_M1919A6LMG_Weapon"]
            && counts["HD_Make_Gun_M1Garand_Weapon"] > counts["HD_Make_Gun_M1918A2HAR_Weapon"], "M1 Hartwell orders are larger than machine-gun orders");

        Pawn negotiator = map.mapPawns.FreeColonistsSpawned.First();
        foreach (Thing money in map.listerThings.ThingsOfDef(ThingDefOf.Silver).Concat(map.listerThings.ThingsOfDef(Sthaler)).ToList()) money.Destroy();

        // Mass production: full success path.
        Quest quest = Generate("HD_Quest_MassProductionContract", map);
        var deposit = Part<QuestPart_ProductionContractDeposit>(quest);
        var supply = Part<QuestPart_ProductionContractSupply>(quest);
        var payout = Part<QuestPart_ProductionContractPayout>(quest);
        var request = Part<QuestPart_InitiateTradeRequest>(quest);
        float supplyCost = supply.materials.Sum(m => m.count * m.thingDef.BaseMarketValue * supply.priceFactor);
        int extra = (int)Math.Ceiling(supplyCost) + 50;
        SpawnSilver(map, negotiator.Position, deposit.deposit * 10 + extra);
        Check(!deposit.CanAccept().Accepted, "Silver does not stand in for the Sthaler deposit");
        SpawnMoney(map, negotiator.Position, Sthaler, deposit.deposit);
        Check(deposit.CanAccept().Accepted, "Can accept with the Sthaler deposit stored on the home map");
        int before = ColonySilver(map), beforeSthaler = ColonyMoney(map, Sthaler);
        quest.Accept(negotiator);
        Check(deposit.paid && ColonyMoney(map, Sthaler) == beforeSthaler - deposit.deposit && ColonySilver(map) == before,
            "Accepting takes exactly the deposit of " + deposit.deposit + " Sthaler and no silver");
        var comp = request.settlement.GetComponent<TradeRequestComp>();
        Check(comp.ActiveRequest && comp.requestThingDef == request.requestedThingDef && comp.requestCount == request.requestedCount,
            "Client settlement shows the delivery request " + request.requestedCount + "x " + request.requestedThingDef.defName);

        typeof(QuestPart_ProductionContractSupply).GetField("nextTryTick", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(supply, 0);
        supply.QuestPartTick();
        Check(supply.Arrived && supply.merchant is { Spawned: true }, "Supply caravan arrived with its merchant");
        var goods = supply.merchant.trader.Goods.GroupBy(t => t.def).ToDictionary(g => g.Key, g => g.Sum(t => t.stackCount));
        Check(goods.Count == supply.materials.Count && supply.materials.All(m => goods.TryGetValue(m.thingDef, out int c) && c == m.count),
            "Caravan carries exactly the order materials: " + string.Join(", ", goods.Select(g => g.Key.defName + " x" + g.Value)));

        TradeSession.SetupWith(supply.merchant, negotiator, false);
        float expected = 0f;
        foreach (Tradeable tradeable in TradeSession.deal.AllTradeables.Where(t => !t.IsCurrency && t.CountHeldBy(Transactor.Trader) > 0).ToList())
        {
            int count = tradeable.CountHeldBy(Transactor.Trader);
            tradeable.AdjustTo(count);
            if (tradeable.ActionToDo != TradeAction.PlayerBuys) tradeable.AdjustTo(-count);
            Check(tradeable.ActionToDo == TradeAction.PlayerBuys, "Set up purchase of " + tradeable.ThingDef.defName);
            float price = tradeable.GetPriceFor(TradeAction.PlayerBuys);
            Check(Math.Abs(price - tradeable.AnyThing.MarketValue * supply.priceFactor) < 0.001f,
                $"{tradeable.ThingDef.defName} sells at {price:0.###} = list {tradeable.AnyThing.MarketValue:0.###} x {supply.priceFactor:0.00}");
            expected += count * price;
        }
        Check(TradeSession.deal.TryExecute(out bool traded) && traded, "Bought the whole supply");
        TradeSession.Close();
        Check(Math.Abs(supply.spent - expected) < 0.5f, $"Supply spending recorded: {supply.spent:0.##} (expected {expected:0.##})");

        // Deliver with a caravan at the client settlement.
        negotiator.DeSpawn();
        Caravan caravan = CaravanMaker.MakeCaravan(new[] { negotiator }, Faction.OfPlayer, request.settlement.Tile, true);
        foreach (Thing item in SplitStacks(request.requestedThingDef, request.requestedCount)) CaravanInventoryUtility.GiveThing(caravan, item);
        int CaravanMoney(ThingDef currency) => CaravanInventoryUtility.AllInventoryItems(caravan).Where(t => t.def == currency).Sum(t => t.stackCount);
        int caravanSilver = CaravanMoney(ThingDefOf.Silver), caravanSthaler = CaravanMoney(Sthaler);
        typeof(TradeRequestComp).GetMethod("Fulfill", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(comp, new object[] { caravan });
        int paid = CaravanMoney(ThingDefOf.Silver) - caravanSilver, returned = CaravanMoney(Sthaler) - caravanSthaler;
        int due = (int)Math.Round(supply.spent) + payout.reward;
        Check(quest.State == QuestState.EndedSuccess, "Delivery completes the quest");
        Check(paid == due, $"Delivering caravan paid {paid} silver = spent {Math.Round(supply.spent)} + fee {payout.reward}");
        Check(returned == deposit.deposit, $"Delivering caravan got the deposit back: {returned} Sthaler (expected {deposit.deposit})");
        Check(!CaravanInventoryUtility.AllInventoryItems(caravan).Any(t => t.def == request.requestedThingDef), "Delivered items were handed over");

        // Munitions: failure path.
        Pawn second = map.mapPawns.FreeColonistsSpawned.First();
        Quest failed = Generate("HD_Quest_MunitionsContract", map);
        var failDeposit = Part<QuestPart_ProductionContractDeposit>(failed);
        SpawnMoney(map, second.Position, Sthaler, failDeposit.deposit);
        int goodwill = high.GoodwillWith(Faction.OfPlayer);
        // Vanilla adds a quarter when goodwill moves back toward the natural level.
        int expectedLoss = high.CalculateAdjustedGoodwillChange(Faction.OfPlayer, munitions.failureGoodwill);
        failed.Accept(second);
        int afterDeposit = ColonyMoney(map, Sthaler);
        Check(failDeposit.paid, "Munitions deposit paid " + failDeposit.deposit);
        failed.PartsListForReading.OfType<QuestPart_Delay>().Single(d => d.isBad).DebugForceComplete();
        Check(failed.State == QuestState.EndedFailed, "Missing the deadline fails the contract");
        Check(high.GoodwillWith(Faction.OfPlayer) == goodwill + expectedLoss,
            $"Goodwill penalty {munitions.failureGoodwill} applied as {expectedLoss} ({goodwill} -> {high.GoodwillWith(Faction.OfPlayer)})");
        Check(ColonyMoney(map, Sthaler) == afterDeposit, "Deposit is forfeited on failure");
        Check(!Part<QuestPart_InitiateTradeRequest>(failed).settlement.GetComponent<TradeRequestComp>().ActiveRequest, "Delivery request is withdrawn");
    }

    Quest Generate(string defName, Map map)
    {
        var script = Def<QuestScriptDef>(defName);
        var slate = new Slate();
        slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
        Check(script.CanRun(slate, map), defName + " can run through normal quest generation checks");
        Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
        Check(quest != null && quest.State == QuestState.NotYetAccepted, defName + " generated and offered");
        string description = quest.description.Resolve();
        Write("  " + quest.name + "\n" + description);
        Check(!quest.name.NullOrEmpty() && description.Length > 200 && !description.Contains('[') && !quest.name.Contains('['), defName + " has resolved name and description");
        return quest;
    }
}
