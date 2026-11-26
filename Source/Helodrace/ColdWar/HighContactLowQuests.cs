using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.Economy.ProductionContracts;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// A LOW route step done over the radio (steps 1, 1C, 2, 5 and 3C): accepting the quest is making the call. It
    /// needs a powered radio on a home map and, when <see cref="payment"/> is set, that many Sthaler on the same map;
    /// the money is taken at acceptance and the quest ends at once in success.
    /// </summary>
    public sealed class QuestNode_Root_HighContactLowRadio : QuestNode
    {
        public int payment;

        protected override bool TestRunInt(Slate slate) => slate.Get<bool>(HighContactRoute_Low.AllowedFlag);

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            slate.Set("payment", payment.ToString("N0"));
            quest.AddPart(new QuestPart_HighContactLowRadio { payment = payment });
            quest.End(QuestEndOutcome.Success, inSignal: slate.Get<string>("inSignal"));
        }
    }

    public sealed class QuestPart_HighContactLowRadio : QuestPart_RequirementsToAccept
    {
        public int payment;
        public bool paid;

        public static bool HasPoweredRadio(Map map)
        {
            ThingDef radio = DefDatabase<ThingDef>.GetNamedSilentFail(GameComponent_HighContact.RadioDefName);
            return radio != null && map.listerBuildings.AllBuildingsColonistOfDef(radio)
                .Any(b => b.GetComp<CompPowerTrader>() is not { } power || power.PowerOn);
        }

        /// <summary>A home map with a working radio and the payment in Sthaler, or null.</summary>
        public static Map PayingMap(int amount) => Find.Maps.FirstOrDefault(m => m.IsPlayerHome && HasPoweredRadio(m)
            && (amount <= 0 || ContractMoney.Available(m, ContractMoney.Sthaler) >= amount));

        public override AcceptanceReport CanAccept()
        {
            if (paid || PayingMap(payment) != null)
            {
                return true;
            }

            if (!Find.Maps.Any(m => m.IsPlayerHome && HasPoweredRadio(m)))
            {
                return new AcceptanceReport("HD_HighContactLow_NeedRadio".Translate());
            }

            return new AcceptanceReport("HD_HighContactLow_NeedMoney".Translate(payment.ToString("N0")));
        }

        public override void PreQuestAccept()
        {
            base.PreQuestAccept();
            if (paid || payment <= 0)
            {
                return;
            }

            Map map = PayingMap(payment);
            if (map == null || !ContractMoney.TryTake(map, ContractMoney.Sthaler, payment))
            {
                Log.Error("[Helodrace] HIGH contact LOW radio payment could not be taken after the acceptance check.");
                return;
            }

            paid = true;
            Messages.Message("HD_HighContactLow_Paid".Translate(payment.ToString("N0"), quest.name), MessageTypeDefOf.NeutralEvent, false);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref payment, "payment");
            Scribe_Values.Look(ref paid, "paid");
        }
    }

    /// <summary>An order line given by value: as many of <see cref="thingDef"/> as <see cref="value"/> silver buys, rounded up.</summary>
    public sealed class HighContactValueOrder
    {
        public ThingDef thingDef;
        public float value;

        public int Count => thingDef == null || thingDef.BaseMarketValue <= 0f
            ? 0 : Math.Max(1, (int)Math.Ceiling(value / thingDef.BaseMarketValue - 0.0001f));
    }

    /// <summary>
    /// Step 3, Fuel Market: a refined fuel order built like the production contracts (Docs/Production_Contracts.md)
    /// but for several items at once and without a supply caravan. A Sthaler deposit is taken at acceptance, a caravan
    /// carries every item to the nearest Association settlement, and delivery pays silver and returns the deposit.
    /// </summary>
    public sealed class QuestNode_Root_HighContactLowFuel : QuestNode
    {
        public List<HighContactValueOrder> items = new List<HighContactValueOrder>();
        /// <summary>Silver paid on delivery as a share of the order's market value.</summary>
        public float rewardFactor = 1.5f;
        public float depositFraction = 0.25f;
        public float deadlineBaseDays = 4f;
        public float gatherDays = 6f;
        public IntRange deadlineDaysClamp = new IntRange(10, 40);
        public int failureGoodwill = -15;

        private sealed class Plan
        {
            public Map map;
            public Settlement settlement;
            public List<ThingDefCountClass> cargo;
            public int reward, deposit, deadlineTicks, travelTicks;
        }

        private static bool OpenForOrder(Settlement settlement) =>
            !Find.QuestManager.QuestsListForReading.Any(q => !q.Historical
                && q.PartsListForReading.OfType<QuestPart_HighContactLowDelivery>().Any(p => p.settlement == settlement));

        private bool TryPlan(out Plan plan)
        {
            plan = null;
            Faction low = GameComponent_HighContact.LowFaction;
            float sthaler = ContractMoney.Sthaler?.BaseMarketValue ?? 0f;
            if (items.Count == 0 || items.Any(i => i.Count <= 0) || low == null || low.HostileTo(Faction.OfPlayer) || sthaler <= 0f)
            {
                return false;
            }

            foreach (Map map in Find.Maps.Where(m => m.IsPlayerHome && !m.Tile.LayerDef.isSpace))
            {
                // The nearest Association settlement the caravan can reach, however far: the route needs this step.
                PlanetTile origin = map.Tile;
                Settlement settlement = Find.WorldObjects.Settlements
                    .Where(s => s.Faction == low && s.Tile.Valid && s.Tile.Layer == origin.Layer && OpenForOrder(s)
                        && Find.WorldReachability.CanReach(origin, s.Tile))
                    .OrderBy(s => Find.WorldGrid.ApproxDistanceInTiles(origin, s.Tile))
                    .FirstOrDefault();
                if (settlement == null)
                {
                    continue;
                }

                List<ThingDefCountClass> cargo = items.Select(i => new ThingDefCountClass(i.thingDef, i.Count)).ToList();
                float value = cargo.Sum(c => c.count * c.thingDef.BaseMarketValue);
                int travel = CaravanArrivalTimeEstimator.EstimatedTicksToArrive(origin, settlement.Tile, null);
                float days = deadlineBaseDays + gatherDays + travel / (float)GenDate.TicksPerDay;
                plan = new Plan
                {
                    map = map, settlement = settlement, cargo = cargo, travelTicks = travel,
                    reward = (int)Math.Round(value * rewardFactor),
                    deposit = Math.Max(1, (int)Math.Ceiling(value * depositFraction / sthaler)),
                    // A far settlement may need more than the usual maximum; the deadline never drops below the trip.
                    deadlineTicks = Math.Clamp((int)Math.Ceiling(days), deadlineDaysClamp.min, Math.Max(deadlineDaysClamp.max, (int)Math.Ceiling(days)))
                        * GenDate.TicksPerDay,
                };
                return true;
            }

            return false;
        }

        protected override bool TestRunInt(Slate slate) => slate.Get<bool>(HighContactRoute_Low.AllowedFlag) && TryPlan(out _);

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            if (!TryPlan(out Plan plan))
            {
                Log.Error("[Helodrace] HIGH contact LOW fuel order passed its test run but could not be planned.");
                return;
            }

            slate.Set("map", plan.map);
            slate.Set("settlement", plan.settlement);
            slate.Set("faction", plan.settlement.Faction);
            slate.Set("settlementLabel", plan.settlement.Label);
            slate.Set("fuelList", string.Join("\n", plan.cargo.Select(c => "  - " + QuestPart_HighContactLowDelivery.Line(c.thingDef, c.count))));
            slate.Set("deadlineDays", (plan.deadlineTicks / (float)GenDate.TicksPerDay).ToString("0"));
            slate.Set("reward", plan.reward.ToString("N0"));
            slate.Set("deposit", plan.deposit.ToString("N0"));
            slate.Set("goodwillLoss", (-failureGoodwill).ToString());
            slate.Set("travelTime", plan.travelTicks.ToStringTicksToDays());

            string accepted = slate.Get<string>("inSignal");
            string delivered = QuestGen.GenerateNewSignal("HighContactLowFuelDelivered");
            quest.AddPart(new QuestPart_ProductionContractDeposit { deposit = plan.deposit, mapParent = plan.map.Parent });
            quest.AddPart(new QuestPart_HighContactLowDelivery
            {
                inSignalEnable = accepted, settlement = plan.settlement, cargo = plan.cargo, outSignalDone = delivered,
            });
            quest.AddPart(new QuestPart_ProductionContractPayout
            {
                inSignal = delivered, reward = plan.reward, deposit = plan.deposit, mapParent = plan.map.Parent,
            });

            string timeout = QuestGen.GenerateNewSignal("HighContactLowFuelTimeout");
            quest.Delay(plan.deadlineTicks, null, inSignalEnable: accepted, outSignalComplete: timeout, isQuestTimeout: true);
            quest.End(QuestEndOutcome.Success, inSignal: delivered, sendStandardLetter: true);
            quest.End(QuestEndOutcome.Fail, failureGoodwill, plan.settlement.Faction, timeout, sendStandardLetter: true);
            quest.End(QuestEndOutcome.Fail, inSignal: QuestGenUtility.HardcodedSignalWithQuestID("faction.BecameHostileToPlayer"),
                sendStandardLetter: true);
        }
    }

    /// <summary>
    /// Watches the order's settlement for a player caravan carrying every item of <see cref="cargo"/>: the goods are
    /// taken on arrival and <see cref="outSignalDone"/> is sent. A caravan that is short is told what is missing, once.
    /// </summary>
    public sealed class QuestPart_HighContactLowDelivery : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public Settlement settlement;
        public List<ThingDefCountClass> cargo = new List<ThingDefCountClass>();
        public string outSignalDone;
        private int lastWarnedCaravan = -1;

        public static string Line(ThingDef def, int count) =>
            "HD_HighContactLow_FuelLine".Translate(def.LabelCap, count.ToString("N0")).Resolve();

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State != QuestPartState.Enabled || Find.TickManager.TicksGame % CheckInterval != 0 || settlement is not { Spawned: true })
            {
                return;
            }

            foreach (Caravan caravan in Find.WorldObjects.Caravans)
            {
                if (!caravan.IsPlayerControlled || caravan.Tile != settlement.Tile || settlement.Faction.HostileTo(Faction.OfPlayer))
                {
                    continue;
                }

                List<Thing> things = CaravanInventoryUtility.AllInventoryItems(caravan);
                List<string> missing = new List<string>();
                foreach (ThingDefCountClass entry in cargo)
                {
                    int have = things.Where(t => t.def == entry.thingDef).Sum(t => t.stackCount);
                    if (have < entry.count)
                    {
                        missing.Add(Line(entry.thingDef, entry.count - have));
                    }
                }

                if (missing.Count > 0)
                {
                    if (lastWarnedCaravan != caravan.ID)
                    {
                        lastWarnedCaravan = caravan.ID;
                        Messages.Message("HD_HighContactLow_FuelShort".Translate(settlement.Label, string.Join(", ", missing)), caravan,
                            MessageTypeDefOf.RejectInput, false);
                    }

                    continue;
                }

                foreach (ThingDefCountClass entry in cargo)
                {
                    int left = entry.count;
                    foreach (Thing thing in things.Where(t => t.def == entry.thingDef).ToList())
                    {
                        if (left <= 0)
                        {
                            break;
                        }

                        int take = Math.Min(left, thing.stackCount);
                        thing.SplitOff(take).Destroy();
                        left -= take;
                    }
                }

                Complete();
                Find.SignalManager.SendSignal(new Signal(outSignalDone));
                return;
            }
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (GlobalTargetInfo target in base.QuestLookTargets)
                {
                    yield return target;
                }

                if (settlement is { Spawned: true })
                {
                    yield return settlement;
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref settlement, "settlement");
            Scribe_Collections.Look(ref cargo, "cargo", LookMode.Deep);
            Scribe_Values.Look(ref outSignalDone, "outSignalDone");
            Scribe_Values.Look(ref lastWarnedCaravan, "lastWarnedCaravan", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                cargo ??= new List<ThingDefCountClass>();
            }
        }
    }
}
