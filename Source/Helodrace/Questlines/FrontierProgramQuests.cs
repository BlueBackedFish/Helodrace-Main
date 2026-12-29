using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helodrace.Economy;
using Helodrace.Economy.ProductionContracts;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Questlines
{
    /// <summary>The note handed out before departure: BTX for everybody, the fee for the telegraph line, and an operations desk.</summary>
    public sealed class QuestNode_Root_FrontierEducation : QuestNode_Root_FrontierProgram
    {
        public int btxPerHead = 5;
        public ThingDef desk;

        protected override bool TestRunInt(Slate slate) => base.TestRunInt(slate) && desk != null;

        protected override void RunInt() =>
            QuestGen.quest.AddPart(new QuestPart_FrontierEducation { stage = stage, btxPerHead = btxPerHead, desk = desk });
    }

    /// <summary>Checks the home maps for each item. An item once met stays met, so taking a dose or spending the money does not undo it.</summary>
    public sealed class QuestPart_FrontierEducation : QuestPart_FrontierProgramStatus
    {
        public int btxPerHead;
        public ThingDef desk;
        public bool btxDone, moneyDone, deskDone;

        private static IEnumerable<Map> Homes => Find.Maps.Where(m => m.IsPlayerHome && m.mapPawns.FreeColonistsSpawnedCount > 0);

        private static int Stored(Map map, ThingDef def) => map.listerThings.ThingsOfDef(def)
            .Where(t => !t.IsForbidden(Faction.OfPlayer) && t.IsInAnyStorage()).Sum(t => t.stackCount);

        private static int StoredBTX(Map map) => BTXDrugUtility.GetDrugDefsForChemical(BTXDrugUtility.GetBTXChemical()).Sum(d => Stored(map, d));

        private int NeededBTX(Map map) => btxPerHead * map.mapPawns.FreeColonistsSpawned.Count(BTXUtility.HasBTXDependency);

        private static int StoredMoney(Map map) => Stored(map, DefDatabase<ThingDef>.GetNamed("HD_Money"));

        public override bool CheckDone()
        {
            foreach (Map map in Homes)
            {
                btxDone |= StoredBTX(map) >= NeededBTX(map);
                moneyDone |= StoredMoney(map) >= TelegraphNetworkRules.InstallationCost;
                deskDone |= map.listerBuildings.ColonistsHaveBuilding(desk);
            }

            return btxDone && moneyDone && deskDone;
        }

        protected override string Goals
        {
            get
            {
                Map map = Homes.FirstOrDefault();
                if (map == null)
                {
                    return Mark(false);
                }

                string State(bool done, int now, int goal) => done ? Mark(true) : now.ToString("N0") + "/" + goal.ToString("N0");
                return "HD_FrontierProgram_Goal_Education".Translate(
                    State(btxDone, StoredBTX(map), NeededBTX(map)),
                    State(moneyDone, StoredMoney(map), TelegraphNetworkRules.InstallationCost),
                    desk.label, Mark(deskDone)).Resolve();
            }
        }

        protected override string Notes => "HD_FrontierProgram_Note_Education".Translate(
            GameComponent_StarterSupplyCaravan.EarliestArrivalDays, desk.label).Resolve()
            + (FrontierProgramStep.VariantText("HD_FrontierProgram_Note_Education") is string extra ? "\n" + extra : string.Empty);

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref btxPerHead, "btxPerHead");
            Scribe_Defs.Look(ref desk, "desk");
            Scribe_Values.Look(ref btxDone, "btxDone");
            Scribe_Values.Look(ref moneyDone, "moneyDone");
            Scribe_Values.Look(ref deskDone, "deskDone");
        }
    }

    /// <summary>The inspection step: somebody comes for home-made samples, and they are brought back a day after.</summary>
    public sealed class QuestNode_Root_FrontierOilInspection : QuestNode_Root_FrontierProgram
    {
        public ThingDef sample;
        public int count = 4;
        public int inspectionTicks = GenDate.TicksPerDay;

        protected override bool TestRunInt(Slate slate) => base.TestRunInt(slate) && sample != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            slate.Set("sampleCount", count);
            string taken = QuestGen.GenerateNewSignal("OilSamplesTaken");
            string inspected = QuestGen.GenerateNewSignal("OilInspectionDone");
            quest.AddPart(new QuestPart_FrontierOilInspection
            {
                stage = stage, sample = sample, count = count, mapParent = slate.Get<Map>("map")?.Parent,
                signalTaken = taken, signalFailed = QuestGen.GenerateNewSignal("OilSamplesFailed"), inSignalReturn = inspected,
            });
            quest.AddPart(new QuestPart_Delay
            {
                inSignalEnable = taken, delayTicks = inspectionTicks, outSignalsCompleted = new List<string> { inspected },
                expiryInfoPart = "HD_FrontierProgram_InspectionLeft".Translate(), expiryInfoPartTip = "HD_FrontierProgram_InspectionLeftTip".Translate(),
            });
            quest.End(QuestEndOutcome.Success, inSignal: inspected);
        }
    }

    /// <summary>Has the samples collected when the player asks for it, and brought back when the inspection is over.</summary>
    public sealed class QuestPart_FrontierOilInspection : QuestPart_FrontierProgramStatus
    {
        public ThingDef sample;
        public int count;
        public string signalTaken, signalFailed, inSignalReturn;
        public MapParent mapParent;
        public bool taken;
        private bool collecting, announced;

        private Map Source => ContractMoney.MapWith(sample, count, mapParent?.Map);

        private int Ready => Math.Min(count, Find.Maps.Where(m => m.IsPlayerHome).Select(m => ContractMoney.Available(m, sample)).DefaultIfEmpty().Max());

        /// <summary>The button that calls for the collector; null unless the samples lie ready and nobody has been sent for them.</summary>
        public string CollectLabel => quest.State == QuestState.Ongoing && !taken && !collecting && Source != null
            ? "HD_FrontierProgram_Collect".Translate(sample.label, count).Resolve() : null;

        public override void ForceComplete()
        {
            // Samples already under inspection come back; otherwise none were handed over.
            if (taken)
            {
                Notify_QuestSignalReceived(new Signal(inSignalReturn));
            }

            base.ForceComplete();
        }

        /// <summary>Has somebody sent for the samples, or says why nobody can come.</summary>
        public void Collect()
        {
            Map map = CollectLabel == null ? null : Source;
            if (map == null)
            {
                return;
            }

            AcceptanceReport report = QuestCourier.TryCollect(map, sample, count, signalTaken, signalFailed);
            if (report.Accepted)
            {
                collecting = true;
                mapParent = map.Parent;
            }
            else
            {
                Messages.Message(report.Reason, MessageTypeDefOf.RejectInput, false);
            }
        }

        public override bool CheckDone()
        {
            if (!announced && CollectLabel != null)
            {
                announced = true;
                Find.LetterStack.ReceiveLetter("HD_FrontierProgram_SamplesReadyLabel".Translate(quest.name),
                    "HD_FrontierProgram_SamplesReadyText".Translate(sample.label, count),
                    DefDatabase<LetterDef>.GetNamed("HD_FrontierSamplesReady"), null, GameComponent_HighContact.LowFaction, quest);
            }

            return false;
        }

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag == signalTaken)
            {
                collecting = false;
                taken = true;
                Messages.Message("HD_FrontierProgram_SamplesTaken".Translate(sample.label, count), MessageTypeDefOf.PositiveEvent, false);
            }
            else if (signal.tag == signalFailed)
            {
                collecting = false;
                Messages.Message("HD_FrontierProgram_SamplesFailed".Translate(sample.label), MessageTypeDefOf.NegativeEvent, false);
            }
            else if (signal.tag == inSignalReturn && taken)
            {
                taken = false;
                Messages.Message("HD_FrontierProgram_SamplesReturned".Translate(sample.label, count), MessageTypeDefOf.PositiveEvent, false);
                QuestGoods.Send(mapParent?.Map ?? Find.AnyPlayerHomeMap, ContractMoney.Make(sample, count));
            }
        }

        protected override string Goals => (taken ? "HD_FrontierProgram_Goal_OilInspectionRunning".Translate(sample.label)
            : collecting ? "HD_FrontierProgram_Goal_OilInspectionCollecting".Translate(sample.label)
            : "HD_FrontierProgram_Goal_OilInspection".Translate(sample.label, Ready, count)).Resolve();

        protected override string Notes
        {
            get
            {
                string notes = "HD_FrontierProgram_Note_OilInspection".Translate().Resolve();
                RecipeDef recipe = taken || collecting ? null : DefDatabase<RecipeDef>.AllDefsListForReading.Find(x => x.ProducedThingDef == sample);
                return recipe == null ? notes : notes + "\n" + "HD_FrontierProgram_SampleRecipe".Translate(sample.label,
                    string.Join(", ", recipe.AllRecipeUsers.Select(u => u.label).Distinct()), recipe.researchPrerequisite?.label ?? "-").Resolve();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref sample, "sample");
            Scribe_Values.Look(ref count, "count");
            Scribe_Values.Look(ref signalTaken, "signalTaken");
            Scribe_Values.Look(ref signalFailed, "signalFailed");
            Scribe_Values.Look(ref inSignalReturn, "inSignalReturn");
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref taken, "taken");
            Scribe_Values.Look(ref collecting, "collecting");
            Scribe_Values.Look(ref announced, "announced");
        }
    }

    /// <summary>
    /// The scouting step: puts a small hostile camp near the colony to observe and shell. The step counts a fire
    /// mission on any map away from home, so losing the camp does not block it.
    /// </summary>
    public sealed class QuestNode_Root_FrontierFireMission : QuestNode_Root_FrontierProgram
    {
        public SitePartDef sitePart;
        public IntRange tileDistance = new IntRange(3, 8);
        public float threatPoints = 150f;
        public int siteDays = 30;

        private bool TryFindTile(Slate slate, out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            Map map = slate.Get<Map>("map");
            return map != null && HighContactSiteLayout.TryFindOpenSiteTile(map.Tile, tileDistance, out tile);
        }

        private static Faction Enemy() => Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: false);

        protected override bool TestRunInt(Slate slate) =>
            base.TestRunInt(slate) && sitePart != null && Enemy() != null && TryFindTile(slate, out _);

        protected override void RunInt()
        {
            base.RunInt();
            Slate slate = QuestGen.slate;
            if (!TryFindTile(slate, out PlanetTile tile))
            {
                Log.Error("[Helodrace] The frontier fire mission passed its test run but found no site tile.");
                return;
            }

            Faction enemy = Enemy();
            Site site = SiteMaker.MakeSite(sitePart, tile, enemy, true, threatPoints);
            site.GetComponent<TimeoutComp>()?.StartTimeout(siteDays * GenDate.TicksPerDay);
            slate.Set("site", site);
            slate.Set("siteFactionName", enemy.Name);
            QuestGen.quest.AddPart(new QuestPart_SpawnWorldObject { worldObject = site, inSignal = slate.Get<string>("inSignal") });
        }
    }

    /// <summary>The refinery step: call the buyer's caravan and sell it the ordered goods.</summary>
    public sealed class QuestNode_Root_FrontierRefinedOrder : QuestNode_Root_FrontierProgram
    {
        public TelegraphCompany buyer = TelegraphCompany.ContinentalPetroleum;
        public List<ThingDef> goods = new List<ThingDef>();
        public int value = 600;
        public int bonus = 72;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            slate.Set("orderValue", value.ToString("N0"));
            slate.Set("orderValueSthaler", Math.Max(1, value / 5).ToString("N0"));
            slate.Set("orderBonus", bonus.ToString("N0"));
            QuestGen.quest.AddPart(new QuestPart_FrontierRefinedOrder { stage = stage, buyer = buyer, goods = goods.ToList(), value = value, bonus = bonus });
        }
    }

    /// <summary>Counts the goods sold to the buyer's caravans, at market value, once one has been called.</summary>
    public sealed class QuestPart_FrontierRefinedOrder : QuestPart_FrontierProgramStatus
    {
        public TelegraphCompany buyer;
        public List<ThingDef> goods = new List<ThingDef>();
        public int value;
        public int bonus;
        public bool called;
        public float sold;

        /// <summary>The order of the running step, or null.</summary>
        public static QuestPart_FrontierRefinedOrder Active
        {
            get
            {
                GameComponent_FrontierProgram program = GameComponent_FrontierProgram.Current;
                return program?.Stage == FrontierProgramStage.RefinedOrder && program.StepQuest?.State == QuestState.Ongoing
                    ? program.StepQuest.PartsListForReading.OfType<QuestPart_FrontierRefinedOrder>().FirstOrDefault()
                    : null;
            }
        }

        protected override string Goals => "HD_FrontierProgram_Goal_RefinedOrder".Translate(
            Mark(called), Math.Floor(sold).ToString("N0"), value.ToString("N0")).Resolve();

        protected override string Notes => "HD_FrontierProgram_Note_RefinedOrder".Translate().Resolve();

        protected override string ExtraReward => "HD_QuestBrief_Silver".Translate(bonus.ToString("N0")).Resolve();

        public override void ForceComplete()
        {
            if (Active == this)
            {
                NotifyTraded(value - sold, Find.AnyPlayerHomeMap);
            }
        }

        /// <summary>Goods bought back from the caravan are taken off, so the same stock cannot be counted twice.</summary>
        public void NotifyTraded(float soldValue, Map map)
        {
            sold = Math.Max(0f, sold + soldValue);
            if (sold < value)
            {
                return;
            }

            QuestGoods.Send(map, ContractMoney.Make((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver), bonus));
            Messages.Message("HD_FrontierProgram_OrderPaid".Translate(bonus.ToString("N0")), MessageTypeDefOf.PositiveEvent, false);
            GameComponent_FrontierProgram.Current.CompleteStep(FrontierProgramStage.RefinedOrder);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref buyer, "buyer");
            Scribe_Collections.Look(ref goods, "goods", LookMode.Def);
            Scribe_Values.Look(ref value, "value");
            Scribe_Values.Look(ref bonus, "bonus");
            Scribe_Values.Look(ref called, "called");
            Scribe_Values.Look(ref sold, "sold");
        }
    }

    /// <summary>A finished trade with a caravan of the refinery order's buyer.</summary>
    [HarmonyPatch(typeof(TradeDeal), nameof(TradeDeal.TryExecute))]
    public static class Patch_FrontierProgram_OrderTrade
    {
        public readonly record struct Pending(QuestPart_FrontierRefinedOrder Order, float Value, Map Map);

        public static void Prefix(TradeDeal __instance, out Pending __state)
        {
            __state = default;
            QuestPart_FrontierRefinedOrder order = QuestPart_FrontierRefinedOrder.Active;
            if (order?.called != true || TradeSession.trader is not Pawn merchant
                || !TelegraphCompanies.TryCompanyForTraderKind(merchant.TraderKind?.defName, out TelegraphCompany company) || company != order.buyer)
            {
                return;
            }

            float value = 0f;
            foreach (Tradeable item in __instance.AllTradeables)
            {
                if (item.ThingDef != null && order.goods.Contains(item.ThingDef) && item.ActionToDo != TradeAction.None)
                {
                    float line = Math.Abs(item.CountToTransfer) * item.ThingDef.BaseMarketValue;
                    value += item.ActionToDo == TradeAction.PlayerSells ? line : -line;
                }
            }

            __state = new Pending(order, value, merchant.Map);
        }

        public static void Postfix(bool __result, bool actuallyTraded, Pending __state)
        {
            if (__result && (actuallyTraded || TradeSession.giftMode) && __state.Order != null && __state.Value != 0f)
            {
                __state.Order.NotifyTraded(__state.Value, __state.Map);
            }
        }
    }

    /// <summary>Drops goods at the trade spot of a home map when <see cref="inSignal"/> arrives.</summary>
    public sealed class QuestPart_IssueThings : QuestPart
    {
        public string inSignal;
        public List<ThingDefCountClass> things = new List<ThingDefCountClass>();
        public MapParent mapParent;

        public override void Notify_QuestSignalReceived(Signal signal)
        {
            base.Notify_QuestSignalReceived(signal);
            if (signal.tag == inSignal)
            {
                QuestGoods.Send(mapParent?.Map ?? Find.AnyPlayerHomeMap, QuestGoods.Make(things));
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref inSignal, "inSignal");
            Scribe_Collections.Look(ref things, "things", LookMode.Deep);
            Scribe_References.Look(ref mapParent, "mapParent");
        }
    }

    internal static class QuestGoods
    {
        /// <summary>The listed goods in full stacks; buildings come packed.</summary>
        internal static List<Thing> Make(IEnumerable<ThingDefCountClass> list)
        {
            List<Thing> result = new List<Thing>();
            foreach (ThingDefCountClass entry in list)
            {
                for (int left = entry.count; left > 0;)
                {
                    ThingDef def = entry.thingDef;
                    Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
                    thing.stackCount = Math.Min(left, def.stackLimit);
                    left -= thing.stackCount;
                    result.Add(def.Minifiable ? thing.MakeMinified() : thing);
                }
            }

            return result;
        }

        internal static void Send(Map map, List<Thing> things) => QuestCourier.Send(map, things);
    }
}
