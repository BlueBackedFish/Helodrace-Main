using System;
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

    /// <summary>
    /// Step 3, Crude Market: a crude oil order built like the production contracts (Docs/Production_Contracts.md) but
    /// without a supply caravan, since crude oil is pumped, not crafted. A Sthaler deposit is taken at acceptance, the
    /// nearest Association settlement asks for the oil by caravan, and delivery pays silver and returns the deposit.
    /// </summary>
    public sealed class QuestNode_Root_HighContactLowCrude : QuestNode
    {
        public ThingDef item;
        public SimpleCurve countByWealth;
        /// <summary>Silver paid on delivery as a share of the oil's market value.</summary>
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
            public int count, reward, deposit, deadlineTicks, travelTicks;
        }

        private static bool OpenForRequest(Settlement settlement)
        {
            if (settlement.GetComponent<TradeRequestComp>() is not { } comp || comp.ActiveRequest)
            {
                return false;
            }

            return !Find.QuestManager.QuestsListForReading.Any(q => !q.Historical
                && q.PartsListForReading.OfType<QuestPart_InitiateTradeRequest>().Any(p => p.settlement == settlement));
        }

        private bool TryPlan(out Plan plan)
        {
            plan = null;
            Faction low = GameComponent_HighContact.LowFaction;
            float sthaler = ContractMoney.Sthaler?.BaseMarketValue ?? 0f;
            if (item == null || countByWealth == null || low == null || low.HostileTo(Faction.OfPlayer) || sthaler <= 0f)
            {
                return false;
            }

            foreach (Map map in Find.Maps.Where(m => m.IsPlayerHome && !m.Tile.LayerDef.isSpace))
            {
                // The nearest open Association settlement, preferably within the usual order range. The route needs this
                // step, so when none is that close the nearest reachable one takes the order instead of stalling it.
                PlanetTile origin = map.Tile;
                Settlement settlement = Find.WorldObjects.Settlements
                    .Where(s => s.Faction == low && s.Tile.Valid && s.Tile.Layer == origin.Layer && OpenForRequest(s)
                        && Find.WorldReachability.CanReach(origin, s.Tile))
                    .OrderBy(s => Find.WorldGrid.ApproxDistanceInTiles(origin, s.Tile))
                    .FirstOrDefault();
                if (settlement == null)
                {
                    continue;
                }

                int count = Math.Max(1, (int)(Math.Round(countByWealth.Evaluate(WealthUtility.PlayerWealth) / 10f) * 10f));
                float value = count * item.BaseMarketValue;
                int travel = CaravanArrivalTimeEstimator.EstimatedTicksToArrive(origin, settlement.Tile, null);
                float days = deadlineBaseDays + gatherDays + travel / (float)GenDate.TicksPerDay;
                plan = new Plan
                {
                    map = map, settlement = settlement, count = count, travelTicks = travel,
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
                Log.Error("[Helodrace] HIGH contact LOW crude order passed its test run but could not be planned.");
                return;
            }

            slate.Set("map", plan.map);
            slate.Set("settlement", plan.settlement);
            slate.Set("faction", plan.settlement.Faction);
            slate.Set("settlementLabel", plan.settlement.Label);
            slate.Set("crudeCount", plan.count.ToString("N0"));
            slate.Set("crudeLabel", item.label);
            slate.Set("deadlineDays", (plan.deadlineTicks / (float)GenDate.TicksPerDay).ToString("0"));
            slate.Set("reward", plan.reward.ToString("N0"));
            slate.Set("deposit", plan.deposit.ToString("N0"));
            slate.Set("goodwillLoss", (-failureGoodwill).ToString());
            slate.Set("travelTime", plan.travelTicks.ToStringTicksToDays());

            string accepted = slate.Get<string>("inSignal");
            quest.AddPart(new QuestPart_ProductionContractDeposit { deposit = plan.deposit, mapParent = plan.map.Parent });
            quest.AddPart(new QuestPart_InitiateTradeRequest
            {
                inSignal = accepted, settlement = plan.settlement, requestedThingDef = item,
                requestedCount = plan.count, requestDuration = plan.deadlineTicks,
            });
            string delivered = QuestGenUtility.HardcodedSignalWithQuestID("settlement.TradeRequestFulfilled");
            quest.AddPart(new QuestPart_ProductionContractPayout
            {
                inSignal = delivered, reward = plan.reward, deposit = plan.deposit, mapParent = plan.map.Parent,
            });

            string timeout = QuestGen.GenerateNewSignal("HighContactLowCrudeTimeout");
            quest.Delay(plan.deadlineTicks, null, inSignalEnable: accepted, outSignalComplete: timeout, isQuestTimeout: true);
            quest.End(QuestEndOutcome.Success, inSignal: delivered, sendStandardLetter: true);
            quest.End(QuestEndOutcome.Fail, failureGoodwill, plan.settlement.Faction, timeout, sendStandardLetter: true);
            quest.End(QuestEndOutcome.Fail, inSignal: QuestGenUtility.HardcodedSignalWithQuestID("faction.BecameHostileToPlayer"),
                sendStandardLetter: true);
        }
    }
}
