using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Ui = Helodrace.IntranetUi;

namespace Helodrace
{
    // New-tab page: search box, round shortcuts, company status and shipments.
    public sealed partial class Dialog_VesenicaIntranet
    {
        private static readonly Color ShortcutBg = Ui.Rgb(0xEEF1F6);
        private static readonly Color PanelBg = Ui.Rgb(0xF7F9FC);

        private string portalSearch = string.Empty;

        private static string SiteName(PageMeta meta) => meta.Company.HasValue ? TelegraphCompanies.Name(meta.Company.Value) : meta.TabKey.Translate().ToString();

        private void DrawPortalPage(Rect viewport, CompTelegraphTable comp, PageMeta portal)
        {
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            IReadOnlyList<TelegraphCompany> unlocked = UnlockedCompanies;
            string query = portalSearch.Trim();
            var sites = new List<PageMeta> { MetaFor(IntranetPage.Mail) };
            sites.AddRange(unlocked.Select(company => MetaFor(PageForCompany(company))));
            if (query.Length > 0)
            {
                sites.RemoveAll(site => SiteName(site).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && site.TabKey.Translate().ToString().IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                    && site.Host.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0);
            }

            const float slotWidth = 124f;
            const float slotHeight = 122f;
            const float statusRow = 44f;
            // Two even rows once the shortcuts outgrow one, as on a browser's start page.
            int perRow = sites.Count > 5 ? (sites.Count + 1) / 2 : Math.Max(1, sites.Count);
            int rows = Math.Max(1, (sites.Count + perRow - 1) / perRow);
            float panelsTop = 212f + rows * slotHeight + 18f;
            int deliveries = companies?.ActiveDeliveries.Count ?? 0;
            float panelHeight = Mathf.Max(56f + Math.Max(1, unlocked.Count) * statusRow, 178f + Math.Max(1, deliveries) * 26f);

            // Enter opens the first match; read before the text field takes the key.
            Event e = Event.current;
            if (query.Length > 0 && sites.Count > 0 && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                e.Use();
                portalSearch = string.Empty;
                activeTab.Navigate(sites[0].Page);
                return;
            }

            Rect view = BeginPage(viewport, panelsTop + panelHeight + 32f);
            float middle = view.width * 0.5f;
            float markWidth = 74f * portal.Wordmark.width / portal.Wordmark.height;
            Ui.Wordmark(middle - markWidth * 0.5f, 42f, 74f, portal.Wordmark);

            float searchWidth = Mathf.Min(560f, view.width - 80f);
            var search = new Rect(middle - searchWidth * 0.5f, 134f, searchWidth, 44f);
            Ui.Shadow(new Rect(search.x + 4f, search.y + 2f, search.width - 8f, search.height - 4f), 0.16f);
            Ui.Card(search, Color.white, FrameLine, 16);
            Ui.Image(new Rect(search.x + 15f, search.y + 13f, 18f, 18f), Ui.Search, FrameMuted);
            portalSearch = Ui.TextField(new Rect(search.x + 42f, search.y + 8f, search.width - 84f, 28f), portalSearch, FrameInk);
            if (portalSearch.Length == 0)
            {
                Ui.Label(new Rect(search.x + 46f, search.y, search.width - 60f, search.height), "HD_Intranet_Portal_SearchPlaceholder".Translate(),
                    FrameMuted, GameFont.Small, TextAnchor.MiddleLeft, wrap: false);
            }
            else if (Ui.IconButton(new Rect(search.xMax - 36f, search.y + 8f, 28f, 28f), IntranetUi.Close, FrameMuted, null, iconSize: 14f))
            {
                portalSearch = string.Empty;
            }

            if (sites.Count == 0)
            {
                Ui.Label(new Rect(0f, 212f, view.width, slotHeight), "HD_Intranet_Portal_NoMatch".Translate(query), FrameMuted, GameFont.Small, TextAnchor.MiddleCenter);
            }
            for (int i = 0; i < sites.Count; i++)
            {
                int inRow = Math.Min(perRow, sites.Count - i / perRow * perRow);
                var slot = new Rect(middle + (i % perRow - inRow * 0.5f) * slotWidth, 212f + i / perRow * slotHeight, slotWidth, slotHeight);
                if (DrawShortcut(slot, sites[i], companies, comp)) break;
            }

            float panelWidth = Mathf.Min(980f, view.width - 64f);
            float panelLeft = middle - panelWidth * 0.5f;
            float statusWidth = Mathf.Floor(panelWidth * 0.6f);
            DrawServicePanel(new Rect(panelLeft, panelsTop, statusWidth, panelHeight), unlocked, companies, comp, statusRow);
            DrawAccountPanel(new Rect(panelLeft + statusWidth + 16f, panelsTop, panelWidth - statusWidth - 16f, panelHeight), companies, comp);
            EndPage();
        }

        private bool DrawShortcut(Rect slot, PageMeta site, GameComponent_VesenicaCompanies companies, CompTelegraphTable comp)
        {
            var button = new Rect(slot.x + 4f, slot.y, slot.width - 8f, slot.height - 8f);
            bool over = Ui.Over(button);
            if (over) Ui.Round(button, ShortcutBg, 12);

            var disc = new Rect(slot.center.X - 29f, slot.y + 12f, 58f, 58f);
            Ui.Circle(disc, over ? Color.white : ShortcutBg);
            Ui.Image(new Rect(disc.x + 11f, disc.y + 11f, 36f, 36f), site.Logo);

            string tip = SiteName(site) + "\n" + site.Host;
            if (site.Company.HasValue)
            {
                TelegraphCompany company = site.Company.Value;
                tip += "\n\n" + TelegraphCompanies.ServiceKey(company).Translate() + "\n" + CompanyStatus(company, companies, comp, out Color ink);
                if (ink != FrameMuted && ink != OkInk) DrawBadge(new Rect(disc.xMax - 17f, disc.y - 1f, 18f, 18f), "!", ink);
            }
            else
            {
                int unread = companies?.UnreadEmailCount ?? 0;
                string count = unread > 99 ? "99+" : unread.ToString();
                if (unread > 0) DrawBadge(new Rect(disc.xMax - 17f, disc.y - 2f, Mathf.Max(20f, Ui.Width(count, GameFont.Tiny) + 10f), 20f), count, Ui.Rgb(0xD93025));
            }
            Ui.Line(new Rect(button.x + 4f, disc.yMax + 6f, button.width - 8f, 24f), site.TabKey.Translate(), FrameInk, GameFont.Small, TextAnchor.MiddleCenter);
            TooltipHandler.TipRegion(button.ToGame(), tip + "\n\n" + "HD_Intranet_Portal_ShortcutTip".Translate());
            return FollowLink(button, site.Page);
        }

        private static void DrawBadge(Rect rect, string text, Color fill)
        {
            Ui.Round(new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f), Color.white, 12);
            Ui.Round(rect, fill, 12);
            Ui.Label(rect, text, Color.white, GameFont.Tiny, TextAnchor.MiddleCenter, wrap: false);
        }

        private void DrawServicePanel(Rect rect, IReadOnlyList<TelegraphCompany> unlocked, GameComponent_VesenicaCompanies companies,
            CompTelegraphTable comp, float rowHeight)
        {
            Ui.Card(rect, PanelBg, FrameLine, 12);
            Ui.Label(new Rect(rect.x + 18f, rect.y + 12f, rect.width - 36f, 24f), "HD_Intranet_Portal_ServicesTitle".Translate(), FrameInk);
            if (unlocked.Count == 0)
            {
                Ui.Label(new Rect(rect.x, rect.y + 40f, rect.width, rect.height - 40f), "HD_Company_NoneUnlocked".Translate(), FrameMuted, GameFont.Small, TextAnchor.MiddleCenter);
                return;
            }
            for (int i = 0; i < unlocked.Count; i++)
            {
                TelegraphCompany company = unlocked[i];
                PageMeta site = MetaFor(PageForCompany(company));
                var row = new Rect(rect.x + 8f, rect.y + 44f + i * rowHeight, rect.width - 16f, rowHeight - 2f);
                if (Ui.Over(row)) Ui.Round(row, Ui.Rgb(0xE9EEF6), 8);
                Ui.Image(new Rect(row.x + 10f, row.y + 10f, 22f, 22f), site.Logo);
                float chipWidth = 112f;
                float textWidth = row.width - 60f - chipWidth;
                Ui.Line(new Rect(row.x + 42f, row.y + 2f, textWidth, 21f), SiteName(site), FrameInk);
                string status = CompanyStatus(company, companies, comp, out Color ink);
                Ui.Line(new Rect(row.x + 42f, row.y + 22f, textWidth, 18f), status, ink, GameFont.Tiny);
                DrawTrustChip(new Rect(row.xMax - chipWidth - 8f, row.y + 10f, chipWidth, 22f), company, Color.white, FrameMuted);
                if (FollowLink(row, site.Page)) return;
            }
        }

        private void DrawAccountPanel(Rect rect, GameComponent_VesenicaCompanies companies, CompTelegraphTable comp)
        {
            Ui.Card(rect, PanelBg, FrameLine, 12);
            float x = rect.x + 18f;
            float width = rect.width - 36f;
            Ui.Label(new Rect(x, rect.y + 12f, width, 24f), "HD_Intranet_Portal_AccountTitle".Translate(), FrameInk);
            float y = rect.y + 42f;
            DrawAccountRow(x, ref y, width, "HD_Intranet_Portal_Subscriber".Translate(), Find.FactionManager?.OfPlayer?.Name ?? "?");
            DrawAccountRow(x, ref y, width, "HD_Intranet_Portal_Operator".Translate(), operatorPawn?.LabelShortCap ?? "?");
            DrawAccountRow(x, ref y, width, "HD_Intranet_Portal_Gateway".Translate(), ProviderLine(comp?.HighProvider));

            y += 8f;
            Ui.Fill(new Rect(x, y, width, 1f), FrameLine);
            y += 10f;
            Ui.Label(new Rect(x, y, width, 24f), "HD_Intranet_Portal_DeliveriesTitle".Translate(), FrameInk);
            y += 28f;
            if (companies == null || companies.ActiveDeliveries.Count == 0)
            {
                Ui.Label(new Rect(x, y, width, 22f), "HD_Intranet_Portal_DeliveriesNone".Translate(), FrameMuted, GameFont.Tiny);
                return;
            }
            for (int i = 0; i < companies.ActiveDeliveries.Count; i++)
            {
                VesenicaDelivery delivery = companies.ActiveDeliveries[i];
                TelegraphCompany company = TelegraphCompanies.IsVesenica(delivery.company) ? delivery.company : TelegraphCompany.ForwardDynamics;
                Ui.Image(new Rect(x, y + 3f, 16f, 16f), MetaFor(PageForCompany(company)).Logo);
                Ui.Line(new Rect(x + 24f, y, width - 24f, 22f), "HD_Intranet_Portal_DeliveryRow".Translate(
                    TelegraphCompanies.Name(company), MapLabel(delivery.mapId), TimeUntil(delivery.arrivalTick)), FrameMuted, GameFont.Tiny);
                y += 26f;
            }
        }

        private static void DrawAccountRow(float x, ref float y, float width, string label, string value)
        {
            Ui.Label(new Rect(x, y, width * 0.4f, 24f), label, FrameMuted, GameFont.Tiny, TextAnchor.MiddleLeft, wrap: false);
            Ui.Line(new Rect(x + width * 0.4f, y, width * 0.6f, 24f), value, FrameInk, GameFont.Tiny, TextAnchor.MiddleRight);
            y += 24f;
        }

        private static string CompanyStatus(TelegraphCompany company, GameComponent_VesenicaCompanies companies, CompTelegraphTable comp, out Color ink)
        {
            ink = OkInk;
            if (company == TelegraphCompany.GridCoreEnergy && companies != null)
            {
                if (companies.GridCoreSuspended)
                {
                    ink = DangerInk;
                    return "HD_GridCore_SuspendedStatus".Translate(companies.GridCoreOutstanding);
                }
                if (companies.GridCorePlan == GridCorePlan.None)
                {
                    ink = FrameMuted;
                    return "HD_GridCore_NoContract".Translate();
                }
                return "HD_Intranet_Portal_GridCoreActive".Translate(
                    GameComponent_VesenicaCompanies.PlanLabel(companies.GridCorePlan), companies.GridCorePortsDelivered);
            }
            if (company == TelegraphCompany.VanguardExpeditionary)
            {
                int count = ForwardBaseObjects(comp?.HighProvider).Count;
                if (count == 0) ink = FrameMuted;
                return "HD_Intranet_Portal_VanguardCount".Translate(count);
            }
            VesenicaDelivery pending = companies?.PendingOrder(company);
            if (pending == null) return "HD_Company_Ready".Translate();
            ink = WarnInk;
            return "HD_Shop_Pending".Translate(TimeUntil(pending.arrivalTick), MapLabel(pending.mapId));
        }
    }
}
