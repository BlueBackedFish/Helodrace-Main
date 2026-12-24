using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Ui = Helodrace.IntranetUi;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace
{
    /// <summary>
    /// Web browser on the Providence State (Vesenica) intranet, opened by colonists using <c>HD_CrowsComputer</c>.
    /// This part holds the tabs, their history and the page table; the window frame is in <c>.Browser</c> and each
    /// site in its own part.
    /// </summary>
    public sealed partial class Dialog_VesenicaIntranet : Window
    {
        private enum IntranetPage
        {
            Portal,
            Mail,
            Vanguard,
            GridCore,
            ForwardDynamics,
            Halberd,
            Loomwing,
            HarvestMart
        }

        private sealed class PageMeta
        {
            public readonly IntranetPage Page;
            public readonly string Host;
            public readonly string Path;
            public readonly string TabKey;
            public readonly Texture2D Logo;
            public readonly Texture2D Wordmark;
            public readonly Texture2D Hero;
            public readonly TelegraphCompany? Company;

            public PageMeta(IntranetPage page, string host, string path, string tabKey, string art, TelegraphCompany? company = null)
            {
                Page = page;
                Host = host;
                Path = path;
                TabKey = tabKey;
                Logo = Ui.Load("Logos/HD_Logo_" + art);
                Wordmark = Ui.Load("Logos/HD_Wordmark_" + art);
                Hero = company.HasValue ? Ui.Load("Heroes/HD_Hero_" + art) : null;
                Company = company;
            }
        }

        private sealed class BrowserTab
        {
            private readonly List<IntranetPage> history = new List<IntranetPage>();
            private int historyIndex;

            /// <summary>Left edge as drawn; it trails the tab's slot so that tabs slide instead of jumping.</summary>
            public float X = float.NaN;
            public Vector2 Scroll;
            /// <summary>Page anchor the view is gliding to, or a negative value.</summary>
            public float ScrollTarget = -1f;
            public double LoadedAt = Waylith.Time.RealtimeSinceStartupAsDouble;

            public BrowserTab(IntranetPage initial) => history.Add(initial);

            public IntranetPage Page => history[historyIndex];
            public bool CanGoBack => historyIndex > 0;
            public bool CanGoForward => historyIndex < history.Count - 1;

            public void Navigate(IntranetPage page)
            {
                if (Page != page)
                {
                    history.RemoveRange(historyIndex + 1, history.Count - historyIndex - 1);
                    history.Add(page);
                    historyIndex++;
                }
                Reload();
            }

            public void Step(int offset)
            {
                historyIndex = Mathf.Clamp(historyIndex + offset, 0, history.Count - 1);
                Reload();
            }

            public void Reload()
            {
                Scroll = Vector2.Zero;
                ScrollTarget = -1f;
                LoadedAt = Waylith.Time.RealtimeSinceStartupAsDouble;
            }
        }

        private static readonly PageMeta[] Pages =
        {
            new PageMeta(IntranetPage.Portal, "providence.ves", "/portal", "HD_Intranet_Tab_Portal", "ProvNet"),
            new PageMeta(IntranetPage.Mail, "mail.ves", "/inbox", "HD_Intranet_Tab_Mail", "Mail"),
            new PageMeta(IntranetPage.Vanguard, "vanguard.ves", "/contracts", "HD_Intranet_Tab_Vanguard", "Vanguard", TelegraphCompany.VanguardExpeditionary),
            new PageMeta(IntranetPage.GridCore, "gridcore.ves", "/account", "HD_Intranet_Tab_GridCore", "GridCore", TelegraphCompany.GridCoreEnergy),
            new PageMeta(IntranetPage.HarvestMart, "harvestmart.ves", "/market", "HD_Intranet_Tab_HarvestMart", "HarvestMart", TelegraphCompany.HarvestMart),
            new PageMeta(IntranetPage.ForwardDynamics, "forward-dynamics.ves", "/store", "HD_Intranet_Tab_ForwardDynamics", "ForwardDynamics", TelegraphCompany.ForwardDynamics),
            new PageMeta(IntranetPage.Halberd, "halberd.ves", "/catalog", "HD_Intranet_Tab_Halberd", "Halberd", TelegraphCompany.HalberdAerospace),
            new PageMeta(IntranetPage.Loomwing, "loomwing.ves", "/aircraft", "HD_Intranet_Tab_Loomwing", "Loomwing", TelegraphCompany.Loomwing)
        };

        private readonly Thing telegraphTable;
        private readonly Pawn operatorPawn;
        private readonly List<BrowserTab> tabs = new List<BrowserTab>();
        private BrowserTab activeTab;

        public override UnityEngine.Vector2 InitialSize => new UnityEngine.Vector2(
            Mathf.Min(1180f, UI.screenWidth - 40f),
            Mathf.Min(800f, UI.screenHeight - 40f));

        // The browser frame reaches the window edge.
        protected override float Margin => 0f;

        public Dialog_VesenicaIntranet(Thing telegraphTable, Pawn operatorPawn)
        {
            this.telegraphTable = telegraphTable;
            this.operatorPawn = operatorPawn;
            doCloseX = false;
            doWindowBackground = false;
            drawShadow = false;
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            closeOnAccept = false;
            draggable = false; // Only the empty tab strip moves the window (DrawBrowserFrame).
            OpenTab(IntranetPage.Portal, activate: true);
            GameComponent_VesenicaCompanies.Instance?.EnsureWelcomeEmails();
        }

        private static PageMeta MetaFor(IntranetPage page) => Pages.First(meta => meta.Page == page);

        private static IntranetPage PageForCompany(TelegraphCompany company)
            => Pages.FirstOrDefault(meta => meta.Company == company)?.Page ?? IntranetPage.Portal;

        private static IReadOnlyList<TelegraphCompany> UnlockedCompanies
            => Economy.GameComponent_CompanyRelations.Current?.FilterUnlocked(TelegraphCompanies.VesenicaCompanies)
                ?? TelegraphCompanies.VesenicaCompanies;

        private void OpenTab(IntranetPage page, bool activate)
        {
            var tab = new BrowserTab(page);
            tabs.Add(tab);
            if (activate || activeTab == null) activeTab = tab;
        }

        private void CloseTab(BrowserTab tab)
        {
            int index = tabs.IndexOf(tab);
            if (index < 0) return;
            if (draggedTab == tab) draggedTab = null;
            tabs.RemoveAt(index);
            if (tabs.Count == 0)
            {
                Close();
                return;
            }
            if (activeTab == tab) activeTab = tabs[Mathf.Min(index, tabs.Count - 1)];
        }

        /// <summary>A web link: a click follows it in this tab, a middle click opens it in a new one.</summary>
        private bool FollowLink(Rect rect, IntranetPage page)
        {
            Event e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 2 && Ui.Over(rect))
            {
                OpenTab(page, activate: false);
                e.Use();
                return false;
            }
            if (!Widgets.ButtonInvisible(rect.ToGame())) return false;
            activeTab.Navigate(page);
            return true;
        }

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            Rect inRect = gameRect.ToNative();
            CompTelegraphTable comp = telegraphTable?.TryGetComp<CompTelegraphTable>();
            string failure = comp?.ConnectionFailure ?? (comp == null ? "HD_Intranet_NoProvider".Translate().ToString() : null);

            Rect viewport = DrawBrowserFrame(inRect, comp, failure);
            if (tabs.Count == 0) return;
            PageMeta meta = MetaFor(activeTab.Page);
            if (failure != null)
            {
                DrawOfflinePage(viewport, meta, failure);
            }
            else
            {
                DrawPage(viewport, comp, meta);
            }
            Ui.Fill(new Rect(inRect.x, inRect.yMax - 1f, inRect.width, 1f), FrameBorder);

            // Last, so that tabs and buttons on the strip take the click first.
            GUI.DragWindow(new Rect(inRect.x, inRect.y, inRect.width, TabStripHeight).ToGame());
        }

        private void DrawPage(Rect viewport, CompTelegraphTable comp, PageMeta meta)
        {
            switch (meta.Page)
            {
                case IntranetPage.Mail: DrawMailPage(viewport, meta); break;
                case IntranetPage.Vanguard: DrawVanguardPage(viewport, comp, meta); break;
                case IntranetPage.GridCore: DrawGridCorePage(viewport, comp, meta); break;
                case IntranetPage.HarvestMart: DrawHarvestMartPage(viewport, comp, meta); break;
                case IntranetPage.ForwardDynamics: DrawForwardDynamicsPage(viewport, comp, meta); break;
                case IntranetPage.Halberd: DrawHalberdPage(viewport, comp, meta); break;
                case IntranetPage.Loomwing: DrawLoomwingPage(viewport, comp, meta); break;
                default: DrawPortalPage(viewport, comp, meta); break;
            }
        }

        // ---- Shared page parts --------------------------------------------------------------------------------

        private Rect BeginPage(Rect viewport, float height)
        {
            BrowserTab tab = activeTab;
            var view = new Rect(0f, 0f, viewport.width - 16f, Mathf.Max(viewport.height, height));
            if (tab.ScrollTarget >= 0f && Event.current.type == EventType.ScrollWheel) tab.ScrollTarget = -1f;
            if (tab.ScrollTarget >= 0f && Event.current.type == EventType.Repaint)
            {
                float goal = Mathf.Min(tab.ScrollTarget, view.height - viewport.height);
                tab.Scroll.Y = Mathf.Lerp(tab.Scroll.Y, goal, Ease(14f));
                if (Mathf.Abs(tab.Scroll.Y - goal) < 1f)
                {
                    tab.Scroll.Y = goal;
                    tab.ScrollTarget = -1f;
                }
            }
            Ui.Fill(new Rect(viewport.xMax - 16f, viewport.y, 16f, viewport.height), Ui.Rgb(0xF6F7F9));
            float before = tab.Scroll.Y;
            tab.Scroll = Ui.BeginScroll(viewport, tab.Scroll, view);
            if (Event.current.type == EventType.Used && tab.Scroll.Y != before) tab.ScrollTarget = -1f;
            return view;
        }

        private static void EndPage() => Widgets.EndScrollView();

        /// <summary>Company rating chip in the colours of the page it sits on.</summary>
        private static void DrawTrustChip(Rect rect, TelegraphCompany company, Color fill, Color ink)
        {
            Economy.GameComponent_CompanyRelations relations = Economy.GameComponent_CompanyRelations.Current;
            float trust = relations?.GetTrust(company) ?? 0f;
            float activity = relations?.GetActivityTrust(company) ?? 0f;
            string tier = Economy.GameComponent_CompanyRelations.TierLabel(Economy.CompanyTrustRules.TierFor(trust));
            Ui.Chip(rect, "HD_Company_TrustBadge".Translate(tier, trust.ToString("0.#")), fill, ink);
            TooltipHandler.TipRegion(rect.ToGame(), "HD_Company_TrustTip".Translate(tier, trust.ToString("0.##"),
                (relations?.GetBaseTrust(company) ?? 0f).ToString("0.##"), (activity > 0f ? "+" : "") + activity.ToString("0.##"),
                Economy.CompanyTrustRules.ActivityDecayPerDay.ToString("0.##")));
        }

        private const float FooterHeight = 58f;

        private static void DrawFooter(float y, float width, PageMeta meta, Color fill, Color ink)
        {
            var rect = new Rect(0f, y, width, FooterHeight);
            Ui.Fill(rect, fill);
            Ui.Image(new Rect(32f, y + 17f, 24f, 24f), meta.Logo);
            Ui.Line(new Rect(66f, y, width * 0.5f, FooterHeight), TelegraphCompanies.Name(meta.Company.Value), ink, GameFont.Tiny);
            Ui.Line(new Rect(width * 0.5f, y, width * 0.5f - 32f, FooterHeight), "HD_Intranet_Footer".Translate(meta.Host), ink,
                GameFont.Tiny, TextAnchor.MiddleRight);
        }

        private int ColonySthaler()
        {
            ThingDef money = DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money");
            if (money == null || telegraphTable?.Map == null) return 0;
            return HelodForwardBase.CountAvailableThing(telegraphTable.Map, money);
        }

        private static string MapLabel(int mapId)
            => Find.Maps.FirstOrDefault(map => map.uniqueID == mapId)?.Parent?.LabelCap ?? "?";

        private static string TimeUntil(int tick) => Math.Max(0, tick - Find.TickManager.TicksGame).ToStringTicksToPeriod();

        private static string ProviderLine(Faction high)
            => high != null ? $"{high.Name} ({high.PlayerGoodwill:+#;-#;0})" : "?";
    }
}
