using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Waylith.Math;
using Rect = Waylith.Math.Rect;

namespace Helodrace
{
    // Service pages of the Vesenica intranet companies. Vanguard uses the forward base desk in
    // Dialog_TelegraphTable; GridCore Energy and Forward Dynamics are drawn here.
    public partial class Dialog_TelegraphTable
    {
        private const float VesenicaRowHeight = 24f;
        private const float VesenicaButtonHeight = 36f;
        private const float ForwardDynamicsRowHeight = 30f;
        private readonly Dictionary<ThingDef, int> forwardDynamicsLots = new Dictionary<ThingDef, int>();
        private Map forwardDynamicsDestination;

        private static float CompanyPageHeight(TelegraphCompany company)
        {
            switch (company)
            {
                case TelegraphCompany.GridCoreEnergy: return 340f;
                case TelegraphCompany.ForwardDynamics:
                    return 230f + VesenicaCompanyTermsDef.Terms.forwardDynamicsCatalog.Count * ForwardDynamicsRowHeight;
                default: return 240f;
            }
        }

        private bool DrawVesenicaCompanyPage(Rect rect, CompTelegraphTable comp)
        {
            switch (SelectedCompany)
            {
                case TelegraphCompany.GridCoreEnergy:
                    DrawGridCorePage(rect, comp);
                    return true;
                case TelegraphCompany.ForwardDynamics:
                    DrawForwardDynamicsPage(rect, comp);
                    return true;
                case TelegraphCompany.SpearpointGuided:
                case TelegraphCompany.LongwatchAerial:
                    DrawManufacturerPage(rect);
                    return true;
                default:
                    return false;
            }
        }

        // Profile of a Vesenica manufacturer that has no business open to the colony.
        private void DrawManufacturerPage(Rect rect)
        {
            string profile = TelegraphCompanies.DescriptionKey(SelectedCompany).Translate();
            float height = Text.CalcHeight(profile, rect.width);
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, height).ToGame(), profile);
            float y = rect.y + height + 10f;
            VesenicaLine(rect, ref y, "HD_Company_Service_Unavailable".Translate());
        }

        private void DrawGridCorePage(Rect rect, CompTelegraphTable comp)
        {
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            VesenicaCompanyTermsDef terms = VesenicaCompanyTermsDef.Terms;
            if (companies == null) return;

            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 84f).ToGame(), "HD_Company_GridCoreDesc".Translate(
                terms.GridCorePortWatts.ToString("0"), terms.gridCorePortFee, terms.gridCorePayPerKWh.ToString("0.##"),
                terms.gridCoreCapWeeklyFee, terms.gridCoreCapKWh.ToString("0"), terms.gridCoreMaxPorts));

            float y = rect.y + 90f;
            GridCorePlan plan = companies.GridCorePlan;
            if (plan == GridCorePlan.None)
            {
                VesenicaLine(rect, ref y, "HD_GridCore_NoContract".Translate());
            }
            else
            {
                VesenicaLine(rect, ref y, "HD_GridCore_Status".Translate(GameComponent_VesenicaCompanies.PlanLabel(plan),
                    companies.GridCorePeriodUsageKWh.ToString("0.0"), System.Math.Ceiling(companies.GridCoreBillEstimate).ToString("0"),
                    companies.GridCoreTicksToBilling.ToStringTicksToPeriod()));
                if (companies.GridCoreNextPlan != plan)
                    VesenicaLine(rect, ref y, companies.GridCoreNextPlan == GridCorePlan.None ? "HD_GridCore_EndsAtBilling".Translate()
                        : "HD_GridCore_NextPlan".Translate(GameComponent_VesenicaCompanies.PlanLabel(companies.GridCoreNextPlan)));
                if (companies.GridCoreOutstanding > 0)
                    VesenicaLine(rect, ref y, "HD_GridCore_SuspendedStatus".Translate(companies.GridCoreOutstanding));
            }
            VesenicaLine(rect, ref y, "HD_GridCore_PortsStatus".Translate(companies.GridCorePortsDelivered, companies.GridCorePortsInTransit,
                terms.gridCoreMaxPorts));

            y += 10f;
            float half = (rect.width - 12f) * 0.5f;
            Rect left = new Rect(rect.x, y, half, VesenicaButtonHeight);
            Rect right = new Rect(rect.x + half + 12f, y, half, VesenicaButtonHeight);
            if (plan == GridCorePlan.None)
            {
                string failure = companies.GridCoreSignFailure(comp);
                DrawGridCoreSignButton(left, comp, GridCorePlan.PayAsYouGo, failure);
                DrawGridCoreSignButton(right, comp, GridCorePlan.WeeklyCap, failure);
                return;
            }

            string portFailure = companies.GridCorePortFailure(comp);
            DrawCompanyButton(left, "HD_GridCore_OrderPort".Translate(terms.gridCorePortFee), portFailure == null,
                () => Find.WindowStack.Add(new Dialog_MessageBox("HD_GridCore_OrderPortConfirm".Translate(terms.gridCorePortFee,
                        terms.gridCoreDeliveryTicks.ToStringTicksToPeriod()), "Confirm".Translate(), () =>
                    {
                        if (!companies.TryOrderGridCorePort(operatorPawn, comp, out string reason)) Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    }, "CancelButton".Translate(), null)));
            if (portFailure != null) TooltipHandler.TipRegion(left.ToGame(), portFailure);

            string linkFailure = comp.TransmissionFailure(comp.HighProvider);
            if (companies.GridCoreNextPlan == plan)
            {
                GridCorePlan other = plan == GridCorePlan.PayAsYouGo ? GridCorePlan.WeeklyCap : GridCorePlan.PayAsYouGo;
                DrawCompanyButton(right, "HD_GridCore_SwitchTo".Translate(GameComponent_VesenicaCompanies.PlanLabel(other)), linkFailure == null,
                    () => companies.SetGridCoreNextPlan(other));
            }
            else
            {
                DrawCompanyButton(right, "HD_GridCore_KeepPlan".Translate(GameComponent_VesenicaCompanies.PlanLabel(plan)), linkFailure == null,
                    () => companies.SetGridCoreNextPlan(plan));
            }
            if (linkFailure != null) TooltipHandler.TipRegion(right.ToGame(), linkFailure);

            y += VesenicaButtonHeight + 8f;
            left = new Rect(rect.x, y, half, VesenicaButtonHeight);
            right = new Rect(rect.x + half + 12f, y, half, VesenicaButtonHeight);
            if (companies.GridCoreNextPlan != GridCorePlan.None)
                DrawCompanyButton(left, "HD_GridCore_Cancel".Translate(), linkFailure == null,
                    () => Find.WindowStack.Add(new Dialog_MessageBox("HD_GridCore_CancelConfirm".Translate(), "Confirm".Translate(),
                        () => companies.SetGridCoreNextPlan(GridCorePlan.None), "CancelButton".Translate(), null)));
            if (companies.GridCoreOutstanding > 0)
                DrawCompanyButton(right, "HD_GridCore_PayOutstanding".Translate(companies.GridCoreOutstanding), linkFailure == null,
                    () =>
                    {
                        if (!companies.TryPayGridCoreOutstanding(operatorPawn, comp, out string reason) && reason != null)
                            Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    });
        }

        private void DrawGridCoreSignButton(Rect rect, CompTelegraphTable comp, GridCorePlan plan, string failure)
        {
            VesenicaCompanyTermsDef terms = VesenicaCompanyTermsDef.Terms;
            string planLabel = GameComponent_VesenicaCompanies.PlanLabel(plan);
            DrawCompanyButton(rect, "HD_GridCore_Sign".Translate(planLabel, terms.gridCorePortFee), failure == null,
                () => Find.WindowStack.Add(new Dialog_MessageBox("HD_GridCore_SignConfirm".Translate(planLabel, terms.gridCorePortFee,
                        terms.gridCoreDeliveryTicks.ToStringTicksToPeriod()), "Confirm".Translate(), () =>
                    {
                        if (!GameComponent_VesenicaCompanies.Instance.TrySignGridCore(operatorPawn, comp, plan, out string reason))
                            Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    }, "CancelButton".Translate(), null)));
            if (failure != null) TooltipHandler.TipRegion(rect.ToGame(), failure);
        }

        private void DrawForwardDynamicsPage(Rect rect, CompTelegraphTable comp)
        {
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            VesenicaCompanyTermsDef terms = VesenicaCompanyTermsDef.Terms;
            if (companies == null) return;

            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 64f).ToGame(), "HD_Company_ForwardDynamicsDesc".Translate(
                terms.forwardDynamicsBaseFee, terms.forwardDynamicsFeePerTile.ToString("0.##"), terms.forwardDynamicsRange.ToString("0"),
                terms.forwardDynamicsLeadTicks.ToStringTicksToPeriod()));
            float y = rect.y + 68f;
            VesenicaDelivery pending = companies.PendingForwardDynamicsOrder;
            if (pending != null)
            {
                Map pendingMap = Find.Maps.FirstOrDefault(m => m.uniqueID == pending.mapId);
                VesenicaLine(rect, ref y, "HD_FD_Pending".Translate(
                    System.Math.Max(0, pending.arrivalTick - Find.TickManager.TicksGame).ToStringTicksToPeriod(),
                    pendingMap?.Parent?.LabelCap ?? "?"));
            }
            else
            {
                VesenicaLine(rect, ref y, "HD_Company_Ready".Translate());
            }

            y += 4f;
            foreach (ForwardDynamicsItem item in terms.forwardDynamicsCatalog)
            {
                if (item.thing == null) continue;
                Rect row = new Rect(rect.x, y, rect.width, ForwardDynamicsRowHeight - 4f);
                Widgets.DrawHighlightIfMouseover(row.ToGame());
                forwardDynamicsLots.TryGetValue(item.thing, out int lots);
                Widgets.Label(new Rect(row.x + 6f, row.y, row.width * 0.5f, row.height).ToGame(),
                    "HD_FD_ItemRow".Translate(item.thing.LabelCap, item.lot));
                Widgets.Label(new Rect(row.x + row.width * 0.5f, row.y, row.width * 0.25f, row.height).ToGame(),
                    "HD_FD_LotPrice".Translate(terms.LotPrice(item)));
                Rect minus = new Rect(row.xMax - 116f, row.y, 32f, row.height);
                Rect count = new Rect(row.xMax - 80f, row.y, 44f, row.height);
                Rect plus = new Rect(row.xMax - 32f, row.y, 32f, row.height);
                Widgets.Label(count.ToGame(), lots.ToString());
                if (Widgets.ButtonText(minus.ToGame(), "-") && lots > 0) forwardDynamicsLots[item.thing] = lots - 1;
                if (Widgets.ButtonText(plus.ToGame(), "+") && lots < terms.forwardDynamicsMaxLots) forwardDynamicsLots[item.thing] = lots + 1;
                TooltipHandler.TipRegion(row.ToGame(), item.thing.description);
                y += ForwardDynamicsRowHeight;
            }

            List<Map> destinations = GameComponent_VesenicaCompanies.ForwardDynamicsDestinations().ToList();
            if (forwardDynamicsDestination == null || !destinations.Contains(forwardDynamicsDestination))
                forwardDynamicsDestination = destinations.Contains(telegraphTable.Map) ? telegraphTable.Map : destinations.FirstOrDefault();
            float? distance = GameComponent_VesenicaCompanies.ForwardDynamicsDistance(forwardDynamicsDestination);
            int goods = GameComponent_VesenicaCompanies.ForwardDynamicsGoodsCost(forwardDynamicsLots);
            int fee = forwardDynamicsDestination == null ? 0 : terms.DeliveryFee(distance ?? 0f);

            y += 6f;
            Rect destinationRect = new Rect(rect.x, y, rect.width, 30f);
            string destinationLabel = forwardDynamicsDestination == null ? "HD_FD_NoDestination".Translate().ToString()
                : "HD_FD_Destination".Translate(forwardDynamicsDestination.Parent.LabelCap, (distance ?? 0f).ToString("0")).ToString();
            if (Widgets.ButtonText(destinationRect.ToGame(), destinationLabel) && destinations.Count > 0)
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                foreach (Map map in destinations)
                {
                    Map target = map;
                    float mapDistance = GameComponent_VesenicaCompanies.ForwardDynamicsDistance(map) ?? 0f;
                    options.Add(new FloatMenuOption("HD_FD_DestinationOption".Translate(map.Parent.LabelCap, mapDistance.ToString("0"),
                        terms.DeliveryFee(mapDistance)), () => forwardDynamicsDestination = target));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            y += 36f;
            VesenicaLine(rect, ref y, "HD_FD_Total".Translate(goods, fee, goods + fee));

            y += 6f;
            Rect orderRect = new Rect(rect.x, y, rect.width, VesenicaButtonHeight);
            string failure = companies.ForwardDynamicsOrderFailure(comp, forwardDynamicsLots, forwardDynamicsDestination);
            Map destination = forwardDynamicsDestination;
            DrawCompanyButton(orderRect, "HD_FD_PlaceOrder".Translate(goods + fee), failure == null,
                () => Find.WindowStack.Add(new Dialog_MessageBox("HD_FD_OrderConfirm".Translate(goods + fee, destination.Parent.LabelCap,
                        terms.forwardDynamicsLeadTicks.ToStringTicksToPeriod()), "Confirm".Translate(), () =>
                    {
                        Dictionary<ThingDef, int> order = new Dictionary<ThingDef, int>(forwardDynamicsLots);
                        if (companies.TryOrderForwardDynamics(operatorPawn, comp, order, destination, out string reason))
                            forwardDynamicsLots.Clear();
                        else if (reason != null)
                            Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    }, "CancelButton".Translate(), null)));
            if (failure != null) TooltipHandler.TipRegion(orderRect.ToGame(), failure);
        }

        private static void VesenicaLine(Rect rect, ref float y, string text)
        {
            Widgets.Label(new Rect(rect.x, y, rect.width, VesenicaRowHeight).ToGame(), text);
            y += VesenicaRowHeight;
        }
    }
}
