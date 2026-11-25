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

        private static float CompanyPageHeight(TelegraphCompany company)
        {
            switch (company)
            {
                case TelegraphCompany.GridCoreEnergy: return 340f;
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
                default:
                    return false;
            }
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

        private static void VesenicaLine(Rect rect, ref float y, string text)
        {
            Widgets.Label(new Rect(rect.x, y, rect.width, VesenicaRowHeight).ToGame(), text);
            y += VesenicaRowHeight;
        }
    }
}
