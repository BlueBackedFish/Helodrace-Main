using System.Collections.Generic;
using System.Linq;
using Helodrace.Airdrop;
using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>Terms of the Vesenica intranet companies. Every value is a default the user can tune
    /// (Docs/Vesenica_Intranet.md). The port's output is the port ThingDef's power comp.</summary>
    public sealed class VesenicaCompanyTermsDef : Def
    {
        public const string DefName = "HD_VesenicaCompanyTerms";

        // GridCore Energy
        public ThingDef gridCorePort;
        public int gridCorePortFee = 150;
        public int gridCoreMaxPorts = 4;
        public int gridCoreBillingTicks = 420000;
        public float gridCorePayPerKWh = 0.15f;
        public int gridCoreCapWeeklyFee = 60;
        public float gridCoreCapKWh = 500f;
        public int gridCoreDeliveryTicks = 30000;

        private static VesenicaCompanyTermsDef cached;
        public static VesenicaCompanyTermsDef Terms => cached ??= DefDatabase<VesenicaCompanyTermsDef>.GetNamed(DefName);

        public float GridCorePortWatts => -(gridCorePort?.GetCompProperties<CompProperties_Power>()?.PowerConsumption ?? 0f);
    }

    public enum GridCorePlan
    {
        None,
        PayAsYouGo,
        WeeklyCap
    }

    /// <summary>Colony-wide state of the Vesenica companies: the GridCore power contract and the deliveries
    /// that are still on their way.</summary>
    public sealed class GameComponent_VesenicaCompanies : GameComponent
    {
        private const int CheckInterval = 250;

        private GridCorePlan gridCorePlan;
        private GridCorePlan gridCoreNextPlan;
        private int gridCorePeriodStartTick = -1;
        private float gridCorePeriodUsageWh;
        private int gridCoreOutstanding;
        private bool gridCoreSuspended;
        private int gridCorePortsDelivered;
        private List<VesenicaDelivery> deliveries = new List<VesenicaDelivery>();

        public GameComponent_VesenicaCompanies(Game game)
        {
        }

        public static GameComponent_VesenicaCompanies Instance => Current.Game?.GetComponent<GameComponent_VesenicaCompanies>();
        private static VesenicaCompanyTermsDef Terms => VesenicaCompanyTermsDef.Terms;

        // ---- GridCore Energy ----------------------------------------------------------------------------------

        public GridCorePlan GridCorePlan => gridCorePlan;
        public GridCorePlan GridCoreNextPlan => gridCoreNextPlan;
        public bool GridCoreSuspended => gridCoreSuspended;
        public int GridCoreOutstanding => gridCoreOutstanding;
        public int GridCorePortsDelivered => gridCorePortsDelivered;
        public float GridCorePeriodUsageKWh => gridCorePeriodUsageWh / 1000f;
        public int GridCoreTicksToBilling => gridCorePlan == GridCorePlan.None ? 0
            : System.Math.Max(0, gridCorePeriodStartTick + Terms.gridCoreBillingTicks - Find.TickManager.TicksGame);
        public bool GridCoreCapReached => gridCorePlan == GridCorePlan.WeeklyCap && GridCorePeriodUsageKWh >= Terms.gridCoreCapKWh;
        public int GridCorePortsInTransit => deliveries.Where(d => d.gridCorePorts > 0).Sum(d => d.gridCorePorts);

        /// <summary>Why the ports deliver no power right now, or null when they do.</summary>
        public string GridCoreSupplyFailure
        {
            get
            {
                if (gridCorePlan == GridCorePlan.None) return "HD_GridCore_Port_NoContract".Translate();
                if (gridCoreSuspended) return "HD_GridCore_Port_Suspended".Translate(gridCoreOutstanding);
                Faction high = GameComponent_HighContact.HighFaction;
                if (high == null || high.HostileTo(Faction.OfPlayer)) return "HD_GridCore_Port_Hostile".Translate();
                if (GridCoreCapReached) return "HD_GridCore_Port_CapReached".Translate(Terms.gridCoreCapKWh.ToString("0"));
                return null;
            }
        }

        public void RecordGridCoreUsage(float wattHours)
        {
            if (gridCorePlan != GridCorePlan.None && wattHours > 0f) gridCorePeriodUsageWh += wattHours;
        }

        public float GridCoreBillEstimate => gridCorePlan == GridCorePlan.PayAsYouGo
            ? GridCorePeriodUsageKWh * Terms.gridCorePayPerKWh
            : gridCorePlan == GridCorePlan.WeeklyCap ? Terms.gridCoreCapWeeklyFee : 0f;

        public string GridCoreSignFailure(CompTelegraphTable terminal)
        {
            string failure = terminal?.TransmissionFailure(terminal.HighProvider);
            if (failure != null) return failure;
            if (gridCorePlan != GridCorePlan.None) return "HD_GridCore_AlreadySigned".Translate();
            return null;
        }

        public string GridCorePortFailure(CompTelegraphTable terminal)
        {
            string failure = terminal?.TransmissionFailure(terminal.HighProvider);
            if (failure != null) return failure;
            if (gridCorePlan == GridCorePlan.None) return "HD_GridCore_Port_NoContract".Translate();
            if (gridCoreSuspended) return "HD_GridCore_Port_Suspended".Translate(gridCoreOutstanding);
            if (gridCorePortsDelivered + GridCorePortsInTransit >= Terms.gridCoreMaxPorts)
                return "HD_GridCore_PortLimit".Translate(Terms.gridCoreMaxPorts);
            return null;
        }

        /// <summary>Signs a contract on the given plan. The fee is the first port, which is delivered by air.</summary>
        public bool TrySignGridCore(Pawn negotiator, CompTelegraphTable terminal, GridCorePlan plan, out string reason)
        {
            reason = GridCoreSignFailure(terminal);
            if (reason != null || plan == GridCorePlan.None) return false;
            if (!terminal.Network.TryPay(negotiator, Terms.gridCorePortFee, out reason)) return false;
            gridCorePlan = plan;
            gridCoreNextPlan = plan;
            gridCorePeriodStartTick = Find.TickManager.TicksGame;
            gridCorePeriodUsageWh = 0f;
            gridCoreSuspended = false;
            gridCoreOutstanding = 0;
            RecordPayment(Terms.gridCorePortFee);
            terminal.TryTransmit();
            ScheduleGridCorePort(terminal.parent.Map);
            Messages.Message("HD_GridCore_Signed".Translate(PlanLabel(plan), (Terms.gridCoreDeliveryTicks).ToStringTicksToPeriod()),
                terminal.parent, MessageTypeDefOf.PositiveEvent);
            return true;
        }

        public bool TryOrderGridCorePort(Pawn negotiator, CompTelegraphTable terminal, out string reason)
        {
            reason = GridCorePortFailure(terminal);
            if (reason != null) return false;
            if (!terminal.Network.TryPay(negotiator, Terms.gridCorePortFee, out reason)) return false;
            RecordPayment(Terms.gridCorePortFee);
            terminal.TryTransmit();
            ScheduleGridCorePort(terminal.parent.Map);
            Messages.Message("HD_GridCore_PortOrdered".Translate(Terms.gridCoreDeliveryTicks.ToStringTicksToPeriod()), terminal.parent,
                MessageTypeDefOf.PositiveEvent);
            return true;
        }

        /// <summary>The plan the contract switches to at the next billing. None cancels the contract then.</summary>
        public void SetGridCoreNextPlan(GridCorePlan plan)
        {
            if (gridCorePlan == GridCorePlan.None) return;
            gridCoreNextPlan = plan;
        }

        public bool TryPayGridCoreOutstanding(Pawn negotiator, CompTelegraphTable terminal, out string reason)
        {
            reason = terminal?.TransmissionFailure(terminal.HighProvider);
            if (reason != null || gridCoreOutstanding <= 0) return false;
            if (!terminal.Network.TryPay(negotiator, gridCoreOutstanding, out reason)) return false;
            RecordPayment(gridCoreOutstanding);
            Messages.Message("HD_GridCore_OutstandingPaid".Translate(gridCoreOutstanding), terminal.parent, MessageTypeDefOf.PositiveEvent);
            gridCoreOutstanding = 0;
            gridCoreSuspended = false;
            return true;
        }

        private void ScheduleGridCorePort(Map map)
        {
            deliveries.Add(new VesenicaDelivery
            {
                mapId = map?.uniqueID ?? -1,
                arrivalTick = Find.TickManager.TicksGame + Terms.gridCoreDeliveryTicks,
                gridCorePorts = 1
            });
        }

        // Bills the finished week from the colony's home maps. A failed bill suspends supply until it is paid.
        public void BillGridCore()
        {
            if (gridCorePlan == GridCorePlan.None) return;
            Faction high = GameComponent_HighContact.HighFaction;
            int bill = gridCoreSuspended ? 0 : (int)System.Math.Ceiling(GridCoreBillEstimate);
            gridCorePeriodStartTick = Find.TickManager.TicksGame;
            gridCorePeriodUsageWh = 0f;
            if (bill > 0)
            {
                if (TryCollect(bill))
                {
                    RecordPayment(bill);
                    Messages.Message("HD_GridCore_Billed".Translate(bill), MessageTypeDefOf.NeutralEvent, false);
                }
                else
                {
                    gridCoreOutstanding += bill;
                    gridCoreSuspended = true;
                    Messages.Message("HD_GridCore_BillFailed".Translate(bill), MessageTypeDefOf.NegativeEvent, false);
                }
            }

            if (high == null || high.HostileTo(Faction.OfPlayer))
            {
                gridCoreNextPlan = GridCorePlan.None;
            }

            if (gridCoreNextPlan != gridCorePlan)
            {
                gridCorePlan = gridCoreNextPlan;
                Messages.Message(gridCorePlan == GridCorePlan.None ? "HD_GridCore_Ended".Translate().ToString()
                    : "HD_GridCore_PlanChanged".Translate(PlanLabel(gridCorePlan)).ToString(), MessageTypeDefOf.NeutralEvent, false);
            }
        }

        public static string PlanLabel(GridCorePlan plan) => ("HD_GridCore_Plan_" + plan).Translate();

        // ---- Shared ------------------------------------------------------------------------------------------

        private static void RecordPayment(int sthaler)
            => Economy.GameComponent_FinancialGoodwill.Current?.RecordServicePayment(GameComponent_HighContact.HighFaction, sthaler);

        private static bool TryCollect(int sthaler)
        {
            ThingDef money = DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money");
            if (money == null || HelodForwardBase.CountAvailableThing(null, money) < sthaler) return false;
            return HelodForwardBase.ConsumeAvailableThing(null, money, sthaler);
        }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0) return;
            if (gridCorePlan != GridCorePlan.None && now >= gridCorePeriodStartTick + Terms.gridCoreBillingTicks) BillGridCore();
            for (int i = deliveries.Count - 1; i >= 0; i--)
            {
                if (now < deliveries[i].arrivalTick) continue;
                VesenicaDelivery delivery = deliveries[i];
                deliveries.RemoveAt(i);
                Deliver(delivery);
            }
        }

        /// <summary>Flies the delivery in now (debug and scheduled arrival).</summary>
        public void Deliver(VesenicaDelivery delivery)
        {
            Map map = Find.Maps.FirstOrDefault(m => m.uniqueID == delivery.mapId) ?? Find.AnyPlayerHomeMap;
            if (map == null)
            {
                Messages.Message("HD_Vesenica_DeliveryLost".Translate(), MessageTypeDefOf.NegativeEvent, false);
                return;
            }

            List<Thing> things = new List<Thing>();
            for (int i = 0; i < delivery.gridCorePorts && Terms.gridCorePort != null; i++)
            {
                things.Add(MinifyUtility.MakeMinified(ThingMaker.MakeThing(Terms.gridCorePort)));
                gridCorePortsDelivered++;
            }

            if (things.Count == 0) return;
            IntVec3 target = DropCellFinder.TradeDropSpot(map);
            AirResupply.Send(map, target, things);
            Messages.Message("HD_Vesenica_DeliveryArriving".Translate(), new TargetInfo(target, map), MessageTypeDefOf.PositiveEvent);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref gridCorePlan, "gridCorePlan");
            Scribe_Values.Look(ref gridCoreNextPlan, "gridCoreNextPlan");
            Scribe_Values.Look(ref gridCorePeriodStartTick, "gridCorePeriodStartTick", -1);
            Scribe_Values.Look(ref gridCorePeriodUsageWh, "gridCorePeriodUsageWh");
            Scribe_Values.Look(ref gridCoreOutstanding, "gridCoreOutstanding");
            Scribe_Values.Look(ref gridCoreSuspended, "gridCoreSuspended");
            Scribe_Values.Look(ref gridCorePortsDelivered, "gridCorePortsDelivered");
            Scribe_Collections.Look(ref deliveries, "deliveries", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && deliveries == null) deliveries = new List<VesenicaDelivery>();
        }

        // ---- Debug -------------------------------------------------------------------------------------------

        [DebugAction("Helodrace/Vesenica companies", "Log company state", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugLog()
        {
            GameComponent_VesenicaCompanies c = Instance;
            Log.Message($"[Helodrace] Vesenica companies: intranet={GameComponent_HighContact.Instance?.IntranetAccess} "
                + $"gridCore plan={c.gridCorePlan} next={c.gridCoreNextPlan} usage={c.GridCorePeriodUsageKWh:F1}kWh "
                + $"billIn={c.GridCoreTicksToBilling} outstanding={c.gridCoreOutstanding} suspended={c.gridCoreSuspended} "
                + $"ports={c.gridCorePortsDelivered} inTransit={c.GridCorePortsInTransit}; deliveries={c.deliveries.Count}");
        }

        [DebugAction("Helodrace/Vesenica companies", "GridCore: drop a power port here", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugDropPort()
        {
            Map map = Find.CurrentMap;
            if (Terms.gridCorePort == null) return;
            AirResupply.Send(map, UI.MouseCell(), new[] { MinifyUtility.MakeMinified(ThingMaker.MakeThing(Terms.gridCorePort)) });
        }

        [DebugAction("Helodrace/Vesenica companies", "GridCore: sign pay-as-you-go (free)", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugSignPayg() => Instance.DebugSign(GridCorePlan.PayAsYouGo);

        [DebugAction("Helodrace/Vesenica companies", "GridCore: sign weekly cap (free)", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugSignCap() => Instance.DebugSign(GridCorePlan.WeeklyCap);

        private void DebugSign(GridCorePlan plan)
        {
            gridCorePlan = plan;
            gridCoreNextPlan = plan;
            gridCorePeriodStartTick = Find.TickManager.TicksGame;
            gridCorePeriodUsageWh = 0f;
            gridCoreSuspended = false;
            gridCoreOutstanding = 0;
        }

        [DebugAction("Helodrace/Vesenica companies", "GridCore: bill the week now", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugBill() => Instance.BillGridCore();

        [DebugAction("Helodrace/Vesenica companies", "Deliver pending orders now", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugDeliverAll()
        {
            GameComponent_VesenicaCompanies c = Instance;
            List<VesenicaDelivery> pending = c.deliveries.ToList();
            c.deliveries.Clear();
            foreach (VesenicaDelivery delivery in pending) c.Deliver(delivery);
        }
    }

    /// <summary>One air delivery from a Vesenica company, flown in on arrivalTick.</summary>
    public sealed class VesenicaDelivery : IExposable
    {
        public int mapId = -1;
        public int arrivalTick;
        public int gridCorePorts;

        public void ExposeData()
        {
            Scribe_Values.Look(ref mapId, "mapId", -1);
            Scribe_Values.Look(ref arrivalTick, "arrivalTick");
            Scribe_Values.Look(ref gridCorePorts, "gridCorePorts");
        }
    }
}
