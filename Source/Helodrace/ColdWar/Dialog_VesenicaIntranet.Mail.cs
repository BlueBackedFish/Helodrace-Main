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
using Vector2 = System.Numerics.Vector2;

namespace Helodrace
{
    // Webmail: folders on the left, message list, reading pane.
    public sealed partial class Dialog_VesenicaIntranet
    {
        private enum MailFilterMode
        {
            All,
            Unread,
            Quest
        }

        private static readonly Color MailBg = Ui.Rgb(0xF6F8FC);
        private static readonly Color MailSelected = Ui.Rgb(0xD3E3FD);
        private static readonly Color MailRead = Ui.Rgb(0xF2F6FC);

        private int selectedEmailId = -1;
        private MailFilterMode mailFilterMode = MailFilterMode.All;
        private string mailSearch = string.Empty;
        private string mailSenderFilter;
        private Vector2 mailListScroll;
        private Vector2 mailBodyScroll;

        private void DrawMailPage(Rect rect, PageMeta meta)
        {
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            if (companies == null) return;
            Ui.Fill(rect, MailBg);

            const float folderWidth = 196f;
            const float headerHeight = 60f;
            Ui.Image(new Rect(rect.x + 20f, rect.y + 14f, 32f, 32f), meta.Logo);
            Ui.Wordmark(rect.x + 60f, rect.y + 14f, 34f, meta.Wordmark);
            DrawMailSearch(new Rect(rect.x + folderWidth, rect.y + 10f, Mathf.Min(620f, rect.width - folderWidth - 16f), 40f));

            float top = rect.y + headerHeight;
            float height = rect.yMax - top - 12f;
            DrawMailFolders(new Rect(rect.x + 10f, top + 4f, folderWidth - 20f, height - 4f), companies);

            string query = mailSearch.Trim();
            // An opened message stays listed until another one is opened, even if it no longer matches "unread".
            List<VesenicaIntranetEmail> emails = companies.IntranetEmails
                .Where(email => MatchesMailFilter(email, query))
                .ToList();
            float listWidth = Mathf.Floor((rect.width - folderWidth) * 0.4f);
            DrawMailList(new Rect(rect.x + folderWidth, top, listWidth, height), companies, emails);

            var reading = new Rect(rect.x + folderWidth + listWidth + 12f, top, rect.width - folderWidth - listWidth - 24f, height);
            Ui.Round(reading, Color.white, 16);
            VesenicaIntranetEmail open = emails.FirstOrDefault(email => email.id == selectedEmailId);
            if (open == null)
            {
                Ui.Image(new Rect(reading.center.X - 24f, reading.center.Y - 60f, 48f, 48f), Ui.Unread, Ui.Rgb(0xC4C9D1));
                Ui.Label(new Rect(reading.x, reading.center.Y, reading.width, 30f), "HD_Intranet_Mail_SelectPrompt".Translate(),
                    FrameMuted, GameFont.Small, TextAnchor.UpperCenter);
                return;
            }
            DrawMailMessage(UiMath.Inset(reading, 20f), companies, open);
        }

        private void DrawMailSearch(Rect rect)
        {
            Ui.Round(rect, Ui.Rgb(0xE9EEF6), 16);
            Ui.Image(new Rect(rect.x + 14f, rect.y + 11f, 18f, 18f), Ui.Search, FrameMuted);
            mailSearch = Ui.TextField(new Rect(rect.x + 42f, rect.y + 6f, rect.width - 84f, 28f), mailSearch, FrameInk);
            if (mailSearch.Length == 0)
            {
                Ui.Label(new Rect(rect.x + 46f, rect.y, rect.width - 60f, rect.height), "HD_Intranet_Mail_SearchPlaceholder".Translate(),
                    FrameMuted, GameFont.Small, TextAnchor.MiddleLeft, wrap: false);
            }
            else if (Ui.IconButton(new Rect(rect.xMax - 36f, rect.y + 6f, 28f, 28f), IntranetUi.Close, FrameMuted, null, iconSize: 14f))
            {
                mailSearch = string.Empty;
            }
        }

        private void DrawMailFolders(Rect rect, GameComponent_VesenicaCompanies companies)
        {
            float y = rect.y;
            DrawMailFolder(rect, ref y, Ui.Inbox, "HD_Intranet_Mail_FilterAll".Translate(), companies.IntranetEmails.Count, MailFilterMode.All);
            DrawMailFolder(rect, ref y, Ui.Unread, "HD_Intranet_Mail_FilterUnread".Translate(), companies.UnreadEmailCount, MailFilterMode.Unread);
            DrawMailFolder(rect, ref y, Ui.Quest, "HD_Intranet_Mail_FilterQuest".Translate(),
                companies.IntranetEmails.Count(email => email.category == VesenicaEmailCategory.Quest), MailFilterMode.Quest);

            y += 10f;
            Ui.Fill(new Rect(rect.x + 6f, y, rect.width - 12f, 1f), FrameLine);
            y += 10f;
            string sender = string.IsNullOrEmpty(mailSenderFilter)
                ? "HD_Intranet_Mail_SenderAll".Translate()
                : "HD_Intranet_Mail_SenderFilter".Translate(mailSenderFilter);
            if (DrawMailCommand(rect, ref y, Ui.Person, sender)) OpenSenderMenu(companies);
            if (DrawMailCommand(rect, ref y, Ui.Check, "HD_Intranet_Mail_MarkAllRead".Translate())) companies.MarkAllEmailsRead();
        }

        private void DrawMailFolder(Rect area, ref float y, Texture2D icon, string label, int count, MailFilterMode mode)
        {
            var row = new Rect(area.x, y, area.width, 34f);
            bool active = mailFilterMode == mode;
            if (active) Ui.Round(row, MailSelected, 16);
            else if (Ui.Over(row)) Ui.Round(row, Ui.Rgb(0xE6EAF1), 16);
            Color ink = active ? Ui.Rgb(0x0B2B5E) : Ui.Rgb(0x3C4043);
            Ui.Image(new Rect(row.x + 13f, row.y + 9f, 16f, 16f), icon, ink);
            Ui.Line(new Rect(row.x + 40f, row.y, row.width - 86f, row.height), label, ink);
            if (count > 0) Ui.Label(new Rect(row.x, row.y, row.width - 14f, row.height), count.ToString(), ink, GameFont.Tiny, TextAnchor.MiddleRight, wrap: false);
            if (Widgets.ButtonInvisible(row.ToGame()))
            {
                mailFilterMode = mode;
                mailListScroll = Vector2.Zero;
            }
            y += 38f;
        }

        private static bool DrawMailCommand(Rect area, ref float y, Texture2D icon, string label)
        {
            var row = new Rect(area.x, y, area.width, 32f);
            if (Ui.Over(row)) Ui.Round(row, Ui.Rgb(0xE6EAF1), 16);
            Ui.Image(new Rect(row.x + 13f, row.y + 8f, 16f, 16f), icon, FrameMuted);
            Ui.Line(new Rect(row.x + 40f, row.y, row.width - 50f, row.height), label, Ui.Rgb(0x3C4043), GameFont.Tiny);
            y += 36f;
            return Widgets.ButtonInvisible(row.ToGame());
        }

        private void OpenSenderMenu(GameComponent_VesenicaCompanies companies)
        {
            var options = new List<FloatMenuOption>
            {
                new FloatMenuOption("HD_Intranet_Mail_SenderAll".Translate(), () => mailSenderFilter = null)
            };
            foreach (IGrouping<string, VesenicaIntranetEmail> group in companies.IntranetEmails
                .Where(email => !string.IsNullOrEmpty(email.senderName))
                .GroupBy(email => email.senderName)
                .OrderBy(group => group.Key))
            {
                string sender = group.Key;
                options.Add(new FloatMenuOption($"{sender} ({group.Count()})", () => mailSenderFilter = sender));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void DrawMailList(Rect rect, GameComponent_VesenicaCompanies companies, List<VesenicaIntranetEmail> emails)
        {
            Ui.Round(rect, Color.white, 16);
            if (emails.Count == 0)
            {
                Ui.Label(rect, "HD_Intranet_Mail_Empty".Translate(), FrameMuted, GameFont.Small, TextAnchor.MiddleCenter);
                return;
            }

            const float rowHeight = 74f;
            var outer = new Rect(rect.x, rect.y + 10f, rect.width - 2f, rect.height - 20f);
            var view = new Rect(0f, 0f, outer.width - 16f, emails.Count * rowHeight);
            mailListScroll = Ui.BeginScroll(outer, mailListScroll, view);
            for (int i = 0; i < emails.Count; i++)
            {
                VesenicaIntranetEmail mail = emails[i];
                var row = new Rect(0f, i * rowHeight, view.width, rowHeight);
                bool selected = mail.id == selectedEmailId;
                Ui.Fill(row, selected ? MailSelected : Ui.Over(row) ? Ui.Rgb(0xE8EEF8) : mail.read ? MailRead : Color.white);
                Ui.Fill(new Rect(row.x, row.yMax - 1f, row.width, 1f), Ui.Rgb(0xE3E7EE));
                if (!mail.read)
                {
                    Ui.Fill(new Rect(row.x, row.y, 3f, row.height - 1f), FrameBlue);
                    Ui.Circle(new Rect(row.xMax - 20f, row.y + 46f, 9f, 9f), FrameBlue);
                }

                DrawSenderDisc(new Rect(row.x + 12f, row.y + 17f, 38f, 38f), mail);
                float x = row.x + 60f;
                float width = row.width - 72f;
                Color ink = mail.read ? Ui.Rgb(0x4A4F57) : FrameInk;
                string date = FormatMailDate(mail.sentTick);
                float dateWidth = Mathf.Min(Ui.Width(date, GameFont.Tiny) + 2f, width * 0.55f);
                Ui.Line(new Rect(x, row.y + 5f, width - dateWidth - 8f, 22f), mail.senderName, ink);
                Ui.Line(new Rect(x + width - dateWidth, row.y + 5f, dateWidth, 22f), date, FrameMuted, GameFont.Tiny, TextAnchor.MiddleRight);
                Ui.Line(new Rect(x, row.y + 25f, width - 20f, 22f), mail.subject, ink);
                string preview = mail.body?.Replace('\n', ' ') ?? string.Empty;
                Text.Font = GameFont.Tiny;
                string shown = preview.Truncate(width - 24f);
                Ui.Label(new Rect(x, row.y + 46f, width - 20f, 20f), shown, FrameMuted, GameFont.Tiny, TextAnchor.MiddleLeft, wrap: false);

                if (Widgets.ButtonInvisible(row.ToGame()))
                {
                    selectedEmailId = mail.id;
                    mail.read = true;
                    mailBodyScroll = Vector2.Zero;
                }
            }
            Widgets.EndScrollView();
        }

        private static void DrawSenderDisc(Rect rect, VesenicaIntranetEmail mail)
        {
            Ui.Circle(rect, ShortcutBg);
            PageMeta sender = MetaFor(mail.hasCompanyLink ? PageForCompany(mail.linkedCompany) : IntranetPage.Portal);
            Ui.Image(UiMath.Inset(rect, 8f), sender.Logo);
        }

        private void DrawMailMessage(Rect rect, GameComponent_VesenicaCompanies companies, VesenicaIntranetEmail mail)
        {
            float x = rect.xMax - 34f;
            if (Ui.IconButton(new Rect(x, rect.y, 34f, 34f), Ui.Trash, FrameMuted, "HD_Intranet_Mail_Delete".Translate()))
            {
                companies.DeleteEmail(mail.id);
                selectedEmailId = -1;
                return;
            }
            float subjectWidth = rect.width - 46f;
            float subjectHeight = Ui.Height(mail.subject, subjectWidth, GameFont.Medium);
            Ui.Label(new Rect(rect.x, rect.y, subjectWidth, subjectHeight), mail.subject, FrameInk, GameFont.Medium);

            float y = rect.y + Mathf.Max(38f, subjectHeight + 8f);
            string category = EmailCategoryLabel(mail.category);
            Color categoryInk = EmailCategoryColor(mail.category);
            Ui.Chip(new Rect(rect.x, y, Ui.Width(category, GameFont.Tiny) + 24f, 20f), category,
                new Color(categoryInk.r, categoryInk.g, categoryInk.b, 0.13f), categoryInk);

            y += 32f;
            DrawSenderDisc(new Rect(rect.x, y, 42f, 42f), mail);
            Ui.Line(new Rect(rect.x + 54f, y, rect.width - 54f, 22f), "HD_Intranet_Mail_FromLine".Translate(mail.senderName, mail.senderAddress), FrameInk);
            Ui.Line(new Rect(rect.x + 54f, y + 21f, rect.width - 54f, 20f), FormatMailDate(mail.sentTick), FrameMuted, GameFont.Tiny);

            y += 58f;
            float footer = mail.hasCompanyLink ? 52f : 0f;
            var outer = new Rect(rect.x, y, rect.width, rect.yMax - y - footer);
            float bodyHeight = Ui.Height(mail.body, outer.width - 24f) + 12f;
            var view = new Rect(0f, 0f, outer.width - 16f, Mathf.Max(outer.height, bodyHeight));
            mailBodyScroll = Ui.BeginScroll(outer, mailBodyScroll, view);
            Ui.Label(new Rect(0f, 0f, outer.width - 24f, bodyHeight), mail.body, Ui.Rgb(0x2B2E33));
            Widgets.EndScrollView();

            if (mail.hasCompanyLink)
            {
                string label = "HD_Intranet_Mail_VisitSite".Translate();
                if (Ui.Button(new Rect(rect.x, rect.yMax - 38f, Ui.Width(label) + 44f, 38f), label, FrameBlue, Color.white, 16))
                {
                    OpenTab(PageForCompany(mail.linkedCompany), activate: true);
                }
            }
        }

        private bool MatchesMailFilter(VesenicaIntranetEmail email, string query)
        {
            if (email == null) return false;
            if (mailFilterMode == MailFilterMode.Unread && email.read && email.id != selectedEmailId) return false;
            if (mailFilterMode == MailFilterMode.Quest && email.category != VesenicaEmailCategory.Quest) return false;
            if (!string.IsNullOrEmpty(mailSenderFilter) && email.senderName != mailSenderFilter) return false;
            return query.Length == 0 || Contains(email.senderName, query) || Contains(email.senderAddress, query) || Contains(email.subject, query);
        }

        private static bool Contains(string text, string query)
            => text != null && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string EmailCategoryLabel(VesenicaEmailCategory category)
        {
            switch (category)
            {
                case VesenicaEmailCategory.Billing: return "HD_Intranet_Mail_Category_Billing".Translate();
                case VesenicaEmailCategory.Order: return "HD_Intranet_Mail_Category_Order".Translate();
                case VesenicaEmailCategory.Quest: return "HD_Intranet_Mail_Category_Quest".Translate();
                default: return "HD_Intranet_Mail_Category_General".Translate();
            }
        }

        private static Color EmailCategoryColor(VesenicaEmailCategory category)
        {
            switch (category)
            {
                case VesenicaEmailCategory.Billing: return WarnInk;
                case VesenicaEmailCategory.Order: return OkInk;
                case VesenicaEmailCategory.Quest: return Ui.Rgb(0x8430CE);
                default: return FrameBlue;
            }
        }

        private string FormatMailDate(int sentTick)
        {
            Map map = telegraphTable?.Map;
            Vector2 longLat = map != null ? Find.WorldGrid.LongLatOf(map.Tile).ToNative() : Vector2.Zero;
            return GenDate.DateFullStringAt(GenDate.TickGameToAbs(sentTick), longLat.ToGame());
        }
    }
}
