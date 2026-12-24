using System;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Ui = Helodrace.IntranetUi;

namespace Helodrace
{
    // GridCore Energy: a utility company's customer account, with meters, plan comparison and port orders.
    public sealed partial class Dialog_VesenicaIntranet
    {
        private static readonly Color GridNavy = Ui.Rgb(0x0F3D63);
        private static readonly Color GridAmber = Ui.Rgb(0xFFB81C);
        private static readonly Color GridInk = Ui.Rgb(0x1C2B38);
        private static readonly Color GridMuted = Ui.Rgb(0x5F7487);
        private static readonly Color GridPage = Ui.Rgb(0xF1F6FA);
        private static readonly Color GridLine = Ui.Rgb(0xD4E0EA);

        private void DrawGridCorePage(Rect viewport, CompTelegraphTable comp, PageMeta meta)
        {
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            VesenicaCompanyTermsDef terms = VesenicaCompanyTermsDef.Terms;
            if (companies == null || terms == null) return;
            GridCorePlan plan = companies.GridCorePlan;
            bool signed = plan != GridCorePlan.None;

            const float navHeight = 60f;
            const float heroHeight = 176f;
            const float margin = 40f;
            const float gap = 16f;

            var nav = new Rect(viewport.x, viewport.y, viewport.width, navHeight);
            Ui.Fill(nav, Color.white);
            Ui.Image(new Rect(nav.x + margin - 6f, nav.y + 8f, 44f, 44f), meta.Logo);
            Ui.Wordmark(nav.x + margin + 46f, nav.y + 11f, 40f, meta.Wordmark);
            Ui.Fill(new Rect(nav.x, nav.yMax - 1f, nav.width, 1f), GridLine);

            var page = new Rect(viewport.x, nav.yMax, viewport.width, viewport.height - navHeight);
            Ui.Fill(page, GridPage);
            float width = page.width - 16f - margin * 2f;
            string termsText = "HD_Company_GridCoreDesc".Translate(
                terms.GridCorePortWatts.ToString("0"), terms.gridCorePortFee, terms.gridCorePayPerKWh.ToString("0.##"),
                terms.gridCoreCapWeeklyFee, terms.gridCoreCapKWh.ToString("0"), terms.gridCoreMaxPorts);
            float termsHeight = Ui.Height(termsText, width - 40f, GameFont.Tiny) + 32f;
            float alertHeight = companies.GridCoreOutstanding > 0 ? 76f : 0f;
            const float meterHeight = 128f;
            const float planHeight = 206f;
            const float portHeight = 104f;
            float plansTop = heroHeight + 24f + alertHeight + (signed ? meterHeight + gap : 0f);
            float portsTop = plansTop + 40f + planHeight + gap;
            float termsTop = portsTop + portHeight + gap;

            // Page links in the navigation bar.
            string plansLabel = "HD_Intranet_GridCore_PlansTitle".Translate();
            string portsLabel = "HD_Intranet_GridCore_PortsLabel".Translate();
            float linkRight = nav.xMax - margin;
            float portsWidth = Ui.Width(portsLabel) + 4f;
            if (Ui.Link(new Rect(linkRight - portsWidth, nav.y, portsWidth, navHeight), portsLabel, GridNavy)) activeTab.ScrollTarget = portsTop - 16f;
            float plansWidth = Ui.Width(plansLabel) + 4f;
            if (Ui.Link(new Rect(linkRight - portsWidth - 28f - plansWidth, nav.y, plansWidth, navHeight), plansLabel, GridNavy)) activeTab.ScrollTarget = plansTop - 16f;
            DrawTrustChip(new Rect(linkRight - portsWidth - plansWidth - 56f - 118f, nav.y + 18f, 118f, 24f), TelegraphCompany.GridCoreEnergy, GridPage, GridNavy);

            Rect view = BeginPage(page, termsTop + termsHeight + 24f + FooterHeight);
            Ui.Banner(new Rect(0f, 0f, view.width, heroHeight), meta.Hero);
            Ui.Fill(new Rect(0f, heroHeight - 4f, view.width, 4f), GridAmber);
            Ui.Label(new Rect(margin, 34f, 420f, 20f), "HD_Intranet_GridCore_AccountTitle".Translate(), GridMuted, GameFont.Tiny);
            string headline = signed ? GameComponent_VesenicaCompanies.PlanLabel(plan).CapitalizeFirst() : "HD_Intranet_GridCore_Headline".Translate().ToString();
            Ui.Label(new Rect(margin, 54f, 460f, 34f), headline, GridNavy, GameFont.Medium);
            string change = !signed ? "HD_GridCore_NoContract".Translate()
                : companies.GridCoreNextPlan == plan ? "HD_Intranet_GridCore_NextBill".Translate(companies.GridCoreTicksToBilling.ToStringTicksToPeriod())
                : companies.GridCoreNextPlan == GridCorePlan.None ? "HD_GridCore_EndsAtBilling".Translate()
                : "HD_GridCore_NextPlan".Translate(GameComponent_VesenicaCompanies.PlanLabel(companies.GridCoreNextPlan));
            Ui.Label(new Rect(margin, 92f, 460f, 48f), change, signed && companies.GridCoreNextPlan != plan ? WarnInk : GridInk);

            float y = heroHeight + 24f;
            string linkFailure = comp.TransmissionFailure(comp.HighProvider);
            if (alertHeight > 0f)
            {
                DrawGridCoreAlert(new Rect(margin, y, width, 60f), companies, comp, linkFailure);
                y += alertHeight;
            }
            if (signed) DrawGridCoreMeters(margin, y, width, meterHeight, gap, companies, terms);

            Ui.Label(new Rect(margin, plansTop, width, 32f), plansLabel, GridNavy, GameFont.Medium);
            float planWidth = (width - gap) * 0.5f;
            DrawGridCorePlan(new Rect(margin, plansTop + 40f, planWidth, planHeight), GridCorePlan.PayAsYouGo, companies, terms, comp, linkFailure);
            DrawGridCorePlan(new Rect(margin + planWidth + gap, plansTop + 40f, planWidth, planHeight), GridCorePlan.WeeklyCap, companies, terms, comp, linkFailure);
            DrawGridCorePorts(new Rect(margin, portsTop, width, portHeight), portsLabel, companies, terms, comp, signed, linkFailure);

            var termsRect = new Rect(margin, termsTop, width, termsHeight);
            Ui.Card(termsRect, Color.white, GridLine);
            Ui.Label(new Rect(termsRect.x + 20f, termsRect.y + 16f, width - 40f, termsHeight - 32f), termsText, GridMuted, GameFont.Tiny);
            DrawFooter(view.height - FooterHeight, view.width, meta, GridNavy, Ui.Rgb(0xC5D8E8));
            EndPage();
        }

        private void DrawGridCoreAlert(Rect rect, GameComponent_VesenicaCompanies companies, CompTelegraphTable comp, string linkFailure)
        {
            Ui.Card(rect, Ui.Rgb(0xFDECEA), Ui.Rgb(0xE8A19B));
            Ui.Fill(new Rect(rect.x + 1f, rect.y + 8f, 4f, rect.height - 16f), DangerInk);
            Ui.Image(new Rect(rect.x + 20f, rect.y + 20f, 20f, 20f), Ui.Bolt, DangerInk);
            string label = "HD_GridCore_PayOutstanding".Translate(companies.GridCoreOutstanding);
            float buttonWidth = Ui.Width(label) + 36f;
            Ui.Line(new Rect(rect.x + 52f, rect.y, rect.width - buttonWidth - 84f, rect.height),
                "HD_GridCore_SuspendedStatus".Translate(companies.GridCoreOutstanding), Ui.Rgb(0x8C1D18));
            if (!Ui.Button(new Rect(rect.xMax - buttonWidth - 14f, rect.y + 12f, buttonWidth, 36f), label, DangerInk, Color.white, failure: linkFailure)) return;
            if (!companies.TryPayGridCoreOutstanding(operatorPawn, comp, out string reason)) Reject(reason);
        }

        private static void DrawGridCoreMeters(float x, float y, float width, float height, float gap,
            GameComponent_VesenicaCompanies companies, VesenicaCompanyTermsDef terms)
        {
            float cardWidth = (width - gap * 2f) / 3f;
            var usage = new Rect(x, y, cardWidth, height);
            DrawGridCoreMeter(usage, "HD_Intranet_GridCore_UsageLabel".Translate(), $"{companies.GridCorePeriodUsageKWh:0.0} kWh");
            if (companies.GridCorePlan == GridCorePlan.WeeklyCap && terms.gridCoreCapKWh > 0f)
            {
                float share = Mathf.Clamp01(companies.GridCorePeriodUsageKWh / terms.gridCoreCapKWh);
                var bar = new Rect(usage.x + 20f, usage.y + 86f, usage.width - 40f, 8f);
                Ui.Round(bar, Ui.Rgb(0xE3EBF2), 4);
                if (share > 0f) Ui.Round(new Rect(bar.x, bar.y, Mathf.Max(8f, bar.width * share), bar.height), share >= 1f ? DangerInk : GridAmber, 4);
                Ui.Label(new Rect(bar.x, bar.yMax + 4f, bar.width, 20f), $"{companies.GridCorePeriodUsageKWh:0.0} / {terms.gridCoreCapKWh:0} kWh",
                    GridMuted, GameFont.Tiny, TextAnchor.MiddleRight, wrap: false);
            }
            DrawGridCoreMeter(new Rect(x + cardWidth + gap, y, cardWidth, height), "HD_Intranet_GridCore_EstimateLabel".Translate(),
                "HD_Intranet_Sthaler".Translate(Math.Ceiling(companies.GridCoreBillEstimate).ToString("0")));
            DrawGridCoreMeter(new Rect(x + (cardWidth + gap) * 2f, y, cardWidth, height), "HD_Intranet_GridCore_NextBillLabel".Translate(),
                companies.GridCoreTicksToBilling.ToStringTicksToPeriod());
        }

        private static void DrawGridCoreMeter(Rect rect, string label, string value)
        {
            Ui.Card(rect, Color.white, GridLine);
            Ui.Line(new Rect(rect.x + 20f, rect.y + 16f, rect.width - 40f, 22f), label, GridMuted, GameFont.Tiny);
            Ui.Line(new Rect(rect.x + 20f, rect.y + 42f, rect.width - 40f, 34f), value, GridNavy, GameFont.Medium);
        }

        private void DrawGridCorePlan(Rect rect, GridCorePlan plan, GameComponent_VesenicaCompanies companies, VesenicaCompanyTermsDef terms,
            CompTelegraphTable comp, string linkFailure)
        {
            bool signed = companies.GridCorePlan != GridCorePlan.None;
            bool current = companies.GridCorePlan == plan;
            bool payg = plan == GridCorePlan.PayAsYouGo;
            string planLabel = GameComponent_VesenicaCompanies.PlanLabel(plan);
            Ui.Card(rect, Color.white, current ? GridAmber : GridLine);
            Ui.RoundTop(new Rect(rect.x, rect.y, rect.width, 8f), current ? GridAmber : GridNavy);
            Ui.Label(new Rect(rect.x + 24f, rect.y + 22f, rect.width - 160f, 24f), planLabel.CapitalizeFirst(), GridInk);
            if (current) Ui.Chip(new Rect(rect.xMax - 122f, rect.y + 22f, 104f, 22f), "HD_Intranet_GridCore_CurrentPlan".Translate(), GridAmber, GridNavy);
            Ui.Label(new Rect(rect.x + 24f, rect.y + 48f, rect.width - 48f, 36f), payg
                ? "HD_Intranet_GridCore_PaygPrice".Translate(terms.gridCorePayPerKWh.ToString("0.##"))
                : "HD_Intranet_GridCore_CapPrice".Translate(terms.gridCoreCapWeeklyFee), GridNavy, GameFont.Medium);
            Ui.Label(new Rect(rect.x + 24f, rect.y + 88f, rect.width - 48f, 44f), payg
                ? "HD_Intranet_GridCore_PaygPitch".Translate(terms.gridCorePortFee)
                : "HD_Intranet_GridCore_CapPitch".Translate(terms.gridCoreCapKWh.ToString("0"), terms.gridCorePortFee), GridMuted, GameFont.Tiny);

            var button = new Rect(rect.x + 24f, rect.yMax - 58f, rect.width - 48f, 38f);
            if (!signed)
            {
                if (Ui.Button(button, "HD_GridCore_Sign".Translate(planLabel, terms.gridCorePortFee), GridNavy, Color.white, failure: companies.GridCoreSignFailure(comp)))
                {
                    Confirm("HD_GridCore_SignConfirm".Translate(planLabel, terms.gridCorePortFee, terms.gridCoreDeliveryTicks.ToStringTicksToPeriod()), () =>
                    {
                        if (!companies.TrySignGridCore(operatorPawn, comp, plan, out string reason)) Reject(reason);
                    });
                }
                return;
            }
            if (companies.GridCoreNextPlan == plan)
            {
                // Already what the next week runs on; the current plan can be ended from here.
                if (!current)
                {
                    Ui.Label(button, "HD_GridCore_NextPlan".Translate(planLabel), WarnInk, GameFont.Small, TextAnchor.MiddleCenter);
                }
                else if (Ui.Button(button, "HD_GridCore_Cancel".Translate(), Color.white, DangerInk, failure: linkFailure, border: Ui.Rgb(0xE8A19B)))
                {
                    Confirm("HD_GridCore_CancelConfirm".Translate(), () => companies.SetGridCoreNextPlan(GridCorePlan.None));
                }
                return;
            }
            string label = current ? "HD_GridCore_KeepPlan".Translate(planLabel) : "HD_GridCore_SwitchTo".Translate(planLabel);
            if (Ui.Button(button, label, Color.white, GridNavy, failure: linkFailure, border: GridNavy)) companies.SetGridCoreNextPlan(plan);
        }

        private void DrawGridCorePorts(Rect rect, string title, GameComponent_VesenicaCompanies companies, VesenicaCompanyTermsDef terms,
            CompTelegraphTable comp, bool signed, string linkFailure)
        {
            Ui.Card(rect, Color.white, GridLine);
            Ui.Label(new Rect(rect.x + 20f, rect.y + 14f, rect.width * 0.5f, 24f), title, GridInk);
            Ui.Line(new Rect(rect.x + 20f, rect.y + 38f, rect.width * 0.5f, 20f), "HD_GridCore_PortsStatus".Translate(
                companies.GridCorePortsDelivered, companies.GridCorePortsInTransit, terms.gridCoreMaxPorts), GridMuted, GameFont.Tiny);
            // One socket per port the contract allows: delivered, on the way, free.
            for (int i = 0; i < terms.gridCoreMaxPorts; i++)
            {
                var socket = new Rect(rect.x + 20f + i * 34f, rect.y + 64f, 26f, 26f);
                bool delivered = i < companies.GridCorePortsDelivered;
                bool transit = !delivered && i < companies.GridCorePortsDelivered + companies.GridCorePortsInTransit;
                Ui.Card(socket, delivered ? GridAmber : transit ? Ui.Rgb(0xFFF1CC) : GridPage, delivered || transit ? GridAmber : GridLine, 4);
                Ui.Image(UiMath.Inset(socket, 5f), transit ? Ui.Truck : Ui.Bolt, delivered ? GridNavy : transit ? WarnInk : GridLine);
            }
            if (!signed) return;
            string label = "HD_GridCore_OrderPort".Translate(terms.gridCorePortFee);
            float buttonWidth = Ui.Width(label) + 40f;
            if (Ui.Button(new Rect(rect.xMax - buttonWidth - 20f, rect.y + 32f, buttonWidth, 40f), label, GridNavy, Color.white, failure: companies.GridCorePortFailure(comp)))
            {
                Confirm("HD_GridCore_OrderPortConfirm".Translate(terms.gridCorePortFee, terms.gridCoreDeliveryTicks.ToStringTicksToPeriod()), () =>
                {
                    if (!companies.TryOrderGridCorePort(operatorPawn, comp, out string reason)) Reject(reason);
                });
            }
        }

        private static void Confirm(string text, Action action)
            => Find.WindowStack.Add(new Dialog_MessageBox(text, "Confirm".Translate(), action, "CancelButton".Translate(), null));

        private static void Reject(string reason)
        {
            if (reason != null) Messages.Message(reason, MessageTypeDefOf.RejectInput);
        }
    }
}
