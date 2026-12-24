using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Ui = Helodrace.IntranetUi;

namespace Helodrace
{
    // Browser frame: tab strip, toolbar with the address bar, bookmarks bar and the connection error page.
    public sealed partial class Dialog_VesenicaIntranet
    {
        private const float TabStripHeight = 41f;
        private const float ToolbarHeight = 40f;
        private const float BookmarksHeight = 32f;
        private const float DragThreshold = 4f;

        private static readonly Color StripBg = Ui.Rgb(0xD3DDEC);
        private static readonly Color StripHover = Ui.Rgb(0xE4EBF6);
        private static readonly Color FrameBg = Ui.Rgb(0xFFFFFF);
        private static readonly Color FrameBorder = Ui.Rgb(0xAEBBCD);
        private static readonly Color AddressBg = Ui.Rgb(0xE9EEF6);
        private static readonly Color FrameInk = Ui.Rgb(0x1F2023);
        private static readonly Color FrameMuted = Ui.Rgb(0x5F6368);
        private static readonly Color FrameLine = Ui.Rgb(0xDDE2EA);
        private static readonly Color FrameBlue = Ui.Rgb(0x1A66D6);
        private static readonly Color OkInk = Ui.Rgb(0x1E8E3E);
        private static readonly Color WarnInk = Ui.Rgb(0xB06000);
        private static readonly Color DangerInk = Ui.Rgb(0xC5221F);

        private BrowserTab draggedTab;
        private bool dragMoved;
        private float dragStartX;
        private float dragGrabX;
        private double lastRepaint;
        private float frameSeconds;

        /// <summary>Share of the remaining way to cover this frame, the same at any frame rate.</summary>
        private float Ease(float speed) => 1f - Mathf.Exp(-speed * frameSeconds);

        private Rect DrawBrowserFrame(Rect inRect, CompTelegraphTable comp, string failure)
        {
            if (Event.current.type == EventType.Repaint)
            {
                double now = Waylith.Time.RealtimeSinceStartupAsDouble;
                frameSeconds = Mathf.Clamp((float)(now - lastRepaint), 0f, 0.05f);
                lastRepaint = now;
            }

            Ui.Fill(inRect, FrameBg);
            DrawTabStrip(new Rect(inRect.x, inRect.y, inRect.width, TabStripHeight));
            if (tabs.Count == 0) return default;

            var toolbar = new Rect(inRect.x, inRect.y + TabStripHeight, inRect.width, ToolbarHeight);
            DrawToolbar(toolbar, comp, failure);
            var bookmarks = new Rect(inRect.x, toolbar.yMax, inRect.width, BookmarksHeight);
            DrawBookmarks(bookmarks);
            Ui.Fill(new Rect(inRect.x, bookmarks.yMax, inRect.width, 1f), FrameLine);
            DrawLoadingLine(new Rect(inRect.x, bookmarks.yMax - 1f, inRect.width, 2f));

            float top = bookmarks.yMax + 1f;
            return new Rect(inRect.x + 1f, top, inRect.width - 2f, inRect.yMax - top - 1f);
        }

        // ---- Tabs ---------------------------------------------------------------------------------------------

        private void DrawTabStrip(Rect strip)
        {
            Ui.Fill(strip, StripBg);
            var closeWindow = new Rect(strip.xMax - 46f, strip.y, 46f, 32f);
            float left = strip.x + 10f;
            float room = closeWindow.x - left - 46f;
            float width = Mathf.Clamp(room / tabs.Count, 48f, 232f);
            float top = strip.y + 7f;
            float height = strip.yMax - top;

            HandleTabMouse(left, top, width, height);
            if (tabs.Count == 0) return;
            if (Event.current.type == EventType.Repaint) SlideTabs(left, width);

            BrowserTab closing = null;
            for (int i = 0; i < tabs.Count; i++)
            {
                BrowserTab tab = tabs[i];
                if (tab == activeTab) continue;
                bool divider = i + 1 < tabs.Count && tabs[i + 1] != activeTab;
                if (DrawTab(tab, new Rect(TabX(tab, left, width), top, width, height), divider)) closing = tab;
            }
            // The active tab lies over its neighbours, which matters while it is dragged across them.
            if (DrawTab(activeTab, new Rect(TabX(activeTab, left, width), top, width, height), false)) closing = activeTab;

            float plusX = Mathf.Min(left + tabs.Count * width + 8f, closeWindow.x - 36f);
            if (Ui.IconButton(new Rect(plusX, strip.y + 8f, 28f, 28f), Ui.Plus, FrameInk, "HD_Intranet_NewTabTip".Translate()))
            {
                OpenTab(IntranetPage.Portal, activate: true);
            }

            bool overClose = Ui.Over(closeWindow);
            if (overClose) Ui.Fill(closeWindow, Ui.Rgb(0xE81123));
            Ui.Image(new Rect(closeWindow.center.X - 8f, closeWindow.center.Y - 8f, 16f, 16f), Ui.Close, overClose ? Color.white : FrameInk);
            TooltipHandler.TipRegion(closeWindow.ToGame(), "HD_Intranet_CloseBrowserTip".Translate());
            if (Widgets.ButtonInvisible(closeWindow.ToGame())) Close();

            if (closing != null) CloseTab(closing);
        }

        private float TabX(BrowserTab tab, float left, float width)
            => float.IsNaN(tab.X) ? left + tabs.IndexOf(tab) * width : tab.X;

        private static Rect TabCloseRect(Rect tab) => new Rect(tab.xMax - 28f, tab.y + 7f, 20f, 20f);

        private void HandleTabMouse(float left, float top, float width, float height)
        {
            Event e = Event.current;
            int control = GUIUtility.GetControlID(574210, FocusType.Passive);
            if (draggedTab != null)
            {
                if (GUIUtility.hotControl != control || e.type == EventType.Ignore)
                {
                    draggedTab = null;
                    if (GUIUtility.hotControl == control) GUIUtility.hotControl = 0;
                    return;
                }
                if (e.rawType == EventType.MouseUp)
                {
                    draggedTab = null;
                    GUIUtility.hotControl = 0;
                    e.Use();
                    return;
                }
                if (e.type == EventType.Repaint || e.type == EventType.MouseDrag) DragTab(e.mousePosition.x, left, width);
                if (e.type == EventType.MouseDrag) e.Use();
                return;
            }

            if (e.type != EventType.MouseDown || GUIUtility.hotControl != 0) return;
            for (int i = 0; i < tabs.Count; i++)
            {
                BrowserTab tab = tabs[i];
                var rect = new Rect(TabX(tab, left, width), top, width, height);
                if (!Ui.Over(rect)) continue;
                if (e.button == 2)
                {
                    CloseTab(tab);
                    if (tabs.Count > 0) e.Use();
                    return;
                }
                if (e.button != 0 || Ui.Over(TabCloseRect(rect))) return;
                activeTab = tab;
                draggedTab = tab;
                dragMoved = false;
                dragStartX = e.mousePosition.x;
                dragGrabX = e.mousePosition.x - rect.x;
                GUIUtility.hotControl = control;
                e.Use();
                return;
            }
        }

        /// <summary>Holds the grabbed point of the tab under the pointer and moves it into the slot it covers most.</summary>
        private void DragTab(float mouseX, float left, float width)
        {
            dragMoved |= Mathf.Abs(mouseX - dragStartX) > DragThreshold;
            if (!dragMoved) return;
            draggedTab.X = Mathf.Clamp(mouseX - dragGrabX, left, left + (tabs.Count - 1) * width);
            int slot = Mathf.Clamp(Mathf.RoundToInt((draggedTab.X - left) / width), 0, tabs.Count - 1);
            if (tabs[slot] == draggedTab) return;
            tabs.Remove(draggedTab);
            tabs.Insert(slot, draggedTab);
        }

        private void SlideTabs(float left, float width)
        {
            for (int i = 0; i < tabs.Count; i++)
            {
                BrowserTab tab = tabs[i];
                float slot = left + i * width;
                if (tab == draggedTab && dragMoved) continue;
                tab.X = float.IsNaN(tab.X) || Mathf.Abs(tab.X - slot) < 0.5f ? slot : Mathf.Lerp(tab.X, slot, Ease(18f));
            }
        }

        /// <summary>Returns true when the tab's close button is clicked.</summary>
        private bool DrawTab(BrowserTab tab, Rect rect, bool divider)
        {
            bool active = tab == activeTab;
            PageMeta meta = MetaFor(tab.Page);
            if (active)
            {
                if (tab == draggedTab && dragMoved) Ui.Shadow(new Rect(rect.x, rect.y + 2f, rect.width, rect.height - 12f), 0.3f);
                Ui.RoundTop(rect, FrameBg, 8);
                Ui.Image(new Rect(rect.x - 8f, rect.yMax - 8f, 8f, 8f), Ui.FlareLeft, FrameBg);
                Ui.Image(new Rect(rect.xMax, rect.yMax - 8f, 8f, 8f), Ui.FlareRight, FrameBg);
            }
            else
            {
                if (draggedTab == null && Ui.Over(rect)) Ui.Round(new Rect(rect.x + 2f, rect.y, rect.width - 4f, rect.height - 6f), StripHover, 8);
                if (divider) Ui.Fill(new Rect(rect.xMax - 1f, rect.y + 8f, 1f, 16f), FrameBorder);
            }

            Ui.Image(new Rect(rect.x + 11f, rect.y + 8f, 18f, 18f), meta.Logo);
            string title = meta.TabKey.Translate();
            int unread = tab.Page == IntranetPage.Mail ? GameComponent_VesenicaCompanies.Instance?.UnreadEmailCount ?? 0 : 0;
            if (unread > 0) title = $"({unread}) {title}";
            Rect close = TabCloseRect(rect);
            bool showClose = active || rect.width > 90f;
            float titleWidth = (showClose ? close.x : rect.xMax) - rect.x - 40f;
            if (titleWidth > 14f)
            {
                Ui.Line(new Rect(rect.x + 36f, rect.y, titleWidth, 34f), title, active ? FrameInk : Ui.Rgb(0x3C4452));
            }
            return showClose && Ui.IconButton(close, IntranetUi.Close, FrameInk, "HD_Intranet_CloseTabTip".Translate(), iconSize: 12f);
        }

        // ---- Toolbar and bookmarks ----------------------------------------------------------------------------

        private void DrawToolbar(Rect rect, CompTelegraphTable comp, string failure)
        {
            float x = rect.x + 8f;
            float y = rect.y + 5f;
            if (ToolbarIcon(ref x, y, Ui.Back, "HD_Intranet_Back", activeTab.CanGoBack)) activeTab.Step(-1);
            if (ToolbarIcon(ref x, y, Ui.Forward, "HD_Intranet_Forward", activeTab.CanGoForward)) activeTab.Step(1);
            if (ToolbarIcon(ref x, y, Ui.Reload, "HD_Intranet_Reload", true)) activeTab.Reload();
            if (ToolbarIcon(ref x, y, Ui.Home, "HD_Intranet_Home", true)) activeTab.Navigate(IntranetPage.Portal);

            // Account, connection and balance on the right.
            var profile = new Rect(rect.xMax - 40f, y + 1f, 28f, 28f);
            Ui.Circle(profile, FrameBlue);
            Ui.Image(new Rect(profile.x + 6f, profile.y + 6f, 16f, 16f), Ui.Person, Color.white);
            TooltipHandler.TipRegion(profile.ToGame(), "HD_Intranet_Portal_AccountLine".Translate(
                Find.FactionManager?.OfPlayer?.Name ?? "?", operatorPawn?.LabelShortCap ?? "?"));

            string status = (failure == null ? "HD_Intranet_StatusOnline" : "HD_Intranet_StatusOffline").Translate();
            float statusWidth = Ui.Width(status, GameFont.Tiny) + 34f;
            var statusRect = new Rect(profile.x - 10f - statusWidth, y + 1f, statusWidth, 28f);
            Color statusInk = failure == null ? OkInk : DangerInk;
            Ui.Round(statusRect, new Color(statusInk.r, statusInk.g, statusInk.b, 0.12f), 16);
            Ui.Circle(new Rect(statusRect.x + 11f, statusRect.y + 10f, 8f, 8f), statusInk);
            Ui.Label(new Rect(statusRect.x + 25f, statusRect.y, statusWidth - 25f, 28f), status, statusInk, GameFont.Tiny, TextAnchor.MiddleLeft, wrap: false);
            if (comp?.HighProvider != null)
            {
                TooltipHandler.TipRegion(statusRect.ToGame(), "HD_Intranet_Connected".Translate(comp.HighProvider.Name));
            }

            string balance = "HD_Intranet_Balance".Translate(ColonySthaler());
            float balanceWidth = Ui.Width(balance, GameFont.Tiny) + 24f;
            var balanceRect = new Rect(statusRect.x - 6f - balanceWidth, y + 1f, balanceWidth, 28f);
            Ui.Round(balanceRect, Ui.Rgb(0xFDF1D3), 16);
            Ui.Label(balanceRect, balance, Ui.Rgb(0x7A5200), GameFont.Tiny, TextAnchor.MiddleCenter, wrap: false);

            // Address bar.
            PageMeta meta = MetaFor(activeTab.Page);
            var address = new Rect(x + 4f, y, balanceRect.x - x - 14f, 30f);
            Ui.Round(address, AddressBg, 16);
            Ui.Circle(new Rect(address.x + 3f, address.y + 3f, 24f, 24f), FrameBg);
            Ui.Image(new Rect(address.x + 8f, address.y + 8f, 14f, 14f), failure == null ? Ui.Lock : Ui.Offline, FrameMuted);
            float hostWidth = Ui.Width(meta.Host);
            Ui.Label(new Rect(address.x + 36f, address.y, hostWidth + 2f, 30f), meta.Host, FrameInk, GameFont.Small, TextAnchor.MiddleLeft, wrap: false);
            Ui.Line(new Rect(address.x + 36f + hostWidth, address.y, address.width - hostWidth - 50f, 30f), meta.Path, FrameMuted);
        }

        private static bool ToolbarIcon(ref float x, float y, Texture2D icon, string tooltipKey, bool enabled)
        {
            bool clicked = Ui.IconButton(new Rect(x, y, 30f, 30f), icon, FrameMuted, tooltipKey.Translate(), enabled);
            x += 33f;
            return clicked;
        }

        private void DrawBookmarks(Rect rect)
        {
            float x = rect.x + 8f;
            DrawBookmark(rect, ref x, MetaFor(IntranetPage.Mail));
            Ui.Fill(new Rect(x + 3f, rect.y + 8f, 1f, 14f), FrameLine);
            x += 8f;
            IReadOnlyList<TelegraphCompany> companies = UnlockedCompanies;
            for (int i = 0; i < companies.Count; i++)
            {
                DrawBookmark(rect, ref x, MetaFor(PageForCompany(companies[i])));
            }
        }

        private void DrawBookmark(Rect bar, ref float x, PageMeta meta)
        {
            string label = meta.TabKey.Translate();
            var rect = new Rect(x, bar.y + 2f, Ui.Width(label, GameFont.Tiny) + 36f, 26f);
            if (rect.xMax > bar.xMax) return;
            if (Ui.Over(rect)) Ui.Round(rect, AddressBg, 16);
            Ui.Image(new Rect(rect.x + 8f, rect.y + 5f, 16f, 16f), meta.Logo);
            Ui.Label(new Rect(rect.x + 29f, rect.y, rect.width - 29f, 26f), label, FrameInk, GameFont.Tiny, TextAnchor.MiddleLeft, wrap: false);
            FollowLink(rect, meta.Page);
            x = rect.xMax + 2f;
        }

        private void DrawLoadingLine(Rect rect)
        {
            float progress = (float)(Waylith.Time.RealtimeSinceStartupAsDouble - activeTab.LoadedAt) / 0.4f;
            if (progress < 1f) Ui.Fill(new Rect(rect.x, rect.y, rect.width * Mathf.Sqrt(Mathf.Clamp01(progress)), rect.height), FrameBlue);
        }

        private void DrawOfflinePage(Rect rect, PageMeta meta, string failure)
        {
            float x = rect.x + Mathf.Max(40f, (rect.width - 560f) * 0.5f);
            float y = rect.y + 110f;
            float width = Mathf.Min(560f, rect.width - 80f);
            Ui.Image(new Rect(x - 6f, y, 72f, 72f), Ui.Offline, FrameMuted);
            Ui.Label(new Rect(x, y + 92f, width, 34f), "HD_Intranet_OfflineTitle".Translate(), FrameInk, GameFont.Medium);
            Ui.Label(new Rect(x, y + 134f, width, 24f), meta.Host, FrameMuted);
            Ui.Label(new Rect(x, y + 166f, width, 48f), failure, DangerInk);
            Ui.Label(new Rect(x, y + 216f, width, 48f), "HD_Intranet_OfflineDirectory".Translate(), FrameMuted);
            if (Ui.Button(new Rect(x, y + 272f, 130f, 36f), "HD_Intranet_Reload".Translate(), FrameBlue, Color.white, 16)) activeTab.Reload();
        }
    }
}
