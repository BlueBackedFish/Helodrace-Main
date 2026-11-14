using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Waylith.Math;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;
using Color = Waylith.Math.Color;
using Verse;

namespace Helodrace.Economy
{
    // The whole window is drawn as the company's printed loan form: letterhead,
    // party table, numbered articles, collateral schedule, signature block and a
    // detachable repayment slip once the agreement has been signed.
    public sealed class Dialog_LoanContract : Window
    {
        private static readonly Color Paper = new Color(0.955f, 0.937f, 0.882f);
        private static readonly Color Shade = new Color(0.895f, 0.866f, 0.792f);
        private static readonly Color Ink = new Color(0.13f, 0.12f, 0.11f);
        private static readonly Color Faded = new Color(0.42f, 0.39f, 0.34f);
        private static readonly Color Rule = new Color(0.30f, 0.27f, 0.23f);
        private static readonly Color SealRed = new Color(0.72f, 0.13f, 0.10f);
        private static readonly Color StampBlue = new Color(0.16f, 0.27f, 0.55f);
        private const float PageMargin = 44f;
        private const float LabelColumn = 0.38f;

        private readonly Pawn actor;
        private readonly CompTelegraphTable terminal;
        private LoanContract contract;
        private int amount = 100;
        private int days = 15;
        private int repayment;
        private string amountBuffer = "100", daysBuffer = "15", repaymentBuffer;
        private Vector2 scroll;
        private float pageHeight = 1200f;
        public override UnityEngine.Vector2 InitialSize => (new Vector2(760f, Mathf.Min(1000f, UI.screenHeight - 60f))).ToGame();

        public Dialog_LoanContract(Pawn actor, CompTelegraphTable terminal)
        {
            this.actor = actor;
            this.terminal = terminal;
            contract = GameComponent_Loans.Current.OpenContract(terminal.Provider);
            repayment = contract?.Account.Outstanding ?? 0;
            repaymentBuffer = repayment.ToString();
            forcePause = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
            doCloseX = true;
        }

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            Rect inRect = gameRect.ToNative();
            Rect viewport = new Rect(inRect.x, inRect.y, inRect.width, inRect.height - 48f);
            Rect paper = new Rect(0f, 0f, viewport.width - 18f, Mathf.Max(viewport.height, pageHeight));
            UnityEngine.Vector2 gameScroll = scroll.ToGame();
            Widgets.BeginScrollView(viewport.ToGame(), ref gameScroll, paper.ToGame());
            scroll = gameScroll.ToNative();
            Widgets.DrawBoxSolid(paper.ToGame(), Paper.ToGame());
            Outline(UiMath.Inset(paper, 12f), 2f, Rule);
            Outline(UiMath.Inset(paper, 17f), 1f, Rule);
            float end = DrawDocument(new Rect(PageMargin, PageMargin, paper.width - PageMargin * 2f, 0f));
            pageHeight = end + PageMargin;
            GUI.color = Color.white.ToGame();
            GUI.enabled = true;
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.EndScrollView();
            if (Widgets.ButtonText((new Rect(inRect.xMax - 140f, inRect.yMax - 38f, 140f, 38f)).ToGame(), "CloseButton".Translate())) Close();
        }

        private float DrawDocument(Rect page)
        {
            var loans = GameComponent_Loans.Current;
            Faction lender = contract?.Lender ?? terminal.Provider;
            float financial = GameComponent_FinancialGoodwill.Current?.Get(lender) ?? 0f;
            float x = page.x, w = page.width, y = page.y;
            int now = Find.TickManager.TicksGame;

            // Letterhead.
            Text.Font = GameFont.Tiny;
            Label(new Rect(x, y, w * 0.5f, 18f), "HD_Loan_FormNumber".Translate(), Faded);
            string number = contract == null ? "HD_Loan_NumberBlank".Translate().ToString()
                : "HD_Loan_Number".Translate(contract.ContractId.Substring(0, 8).ToUpperInvariant()).ToString();
            Label(new Rect(x + w * 0.5f, y, w * 0.5f, 18f), number, Faded, TextAnchor.UpperRight);
            y += 24f;
            Text.Font = GameFont.Medium;
            Label(new Rect(x, y, w, 34f), TelegraphCompanies.Name(TelegraphCompany.NationalIndustrialCredit), Ink, TextAnchor.UpperCenter);
            y += 40f;
            Solid(x, y, w, 2f, Rule);
            Solid(x, y + 5f, w, 1f, Rule);
            y += 22f;
            Label(new Rect(x, y, w, 34f), "HD_Loan_Title".Translate(), Ink, TextAnchor.UpperCenter);
            string stamp = StampText(now, out Color stampColor);
            if (stamp != null) Stamp(new Rect(x + w - 180f, y - 4f, 180f, 40f), stamp, stampColor);
            y += 36f;
            Solid(x + w * 0.3f, y, w * 0.4f, 1f, Rule);
            y += 16f;

            Text.Font = GameFont.Small;
            y = Paragraph(x, y, w, "HD_Loan_Preamble".Translate()) + 10f;

            int dateTick = contract?.SignedTick ?? now;
            y = Table(x, y, w, new List<(string, string)>
            {
                ("HD_Loan_RowLender".Translate(), lender?.Name ?? "?"),
                ("HD_Loan_RowBorrower".Translate(), actor?.Faction?.Name ?? "?"),
                ("HD_Loan_RowDestination".Translate(), (contract?.Destination ?? terminal.parent.Map)?.Parent?.LabelCap ?? "?"),
                ("HD_Loan_RowDate".Translate(), DateAt(dateTick)),
            }) + 22f;

            // Articles 1-2: the blanks to fill in while drafting, written in once signed.
            if (contract == null)
            {
                y = FillIn(x, y, w, "HD_Loan_Amount".Translate(), "HD_Loan_UnitSthaler".Translate(), ref amount, ref amountBuffer, 1, LoanRules.MaximumAmount);
                y = FillIn(x, y, w, "HD_Loan_Days".Translate(), "HD_Loan_UnitDays".Translate(), ref days, ref daysBuffer, LoanRules.MinimumDays, LoanRules.MaximumDays);
            }
            else
            {
                y = Written(x, y, w, "HD_Loan_Amount".Translate(), "HD_Loan_SthalerValue".Translate(contract.Account.ApprovedAmount));
                y = Written(x, y, w, "HD_Loan_Days".Translate(), "HD_Loan_DaysValue".Translate(contract.Account.DurationDays));
            }
            y += 14f;

            int principal = contract?.Account.ApprovedAmount ?? amount;
            float reserved = LoanRules.CreditFor(principal);
            y = Heading(x, y, w, "HD_Loan_CollateralTitle".Translate());
            var collateral = new List<(string, string)>
            {
                ("HD_Loan_RowDiplomatic".Translate(), (lender?.PlayerGoodwill ?? 0).ToString()),
                ("HD_Loan_RowFinancial".Translate(), financial.ToString("0.##")),
                ("HD_Loan_RowRequirement".Translate(), "HD_Loan_RequirementValue".Translate(LoanRules.RequiredCombinedGoodwill)),
                ("HD_Loan_RowReserved".Translate(), reserved.ToString("0.##")),
            };
            if (contract == null) collateral.Add(("HD_Loan_RowAfter".Translate(), (financial - reserved).ToString("0.##")));
            y = Table(x, y, w, collateral) + 22f;

            string terms = "HD_Loan_Terms".Translate(terminal.TransmissionCostLabel);
            y = Paragraph(x, y, w, terms) + 18f;

            if (contract != null)
            {
                LoanAccount account = contract.Account;
                y = Heading(x, y, w, "HD_Loan_StatementTitle".Translate());
                y = Table(x, y, w, new List<(string, string)>
                {
                    ("HD_Loan_RowDelivered".Translate(), "HD_Loan_SthalerValue".Translate(account.Disbursed)),
                    ("HD_Loan_RowRepaid".Translate(), "HD_Loan_SthalerValue".Translate(account.Repaid)),
                    ("HD_Loan_RowOutstanding".Translate(), "HD_Loan_SthalerValue".Translate(account.Outstanding)),
                    ("HD_Loan_RowStatus".Translate(), StatusText(account, now)),
                }) + 22f;
            }

            string draftFailure = contract == null
                ? terminal.TransmissionFailure(lender, true) ?? loans.BorrowFailure(lender, amount, days) : null;
            if (draftFailure != null) y = Notice(x, y, w, "HD_Loan_Rejected".Translate(draftFailure)) + 18f;

            y = Signatures(x, y, w, lender, loans) + 10f;

            if (contract != null && contract.Account.DeliveryFinished && !contract.Account.Closed)
                y = RepaymentSlip(x, y + 18f, w, lender, loans);
            return y;
        }

        private float Signatures(float x, float y, float w, Faction lender, GameComponent_Loans loans)
        {
            float half = (w - 40f) / 2f, right = x + half + 40f;
            Text.Font = GameFont.Tiny;
            Label(new Rect(x, y, half, 18f), "HD_Loan_SignLender".Translate(), Faded);
            Label(new Rect(right, y, half, 18f), "HD_Loan_SignBorrower".Translate(), Faded);
            float line = y + 72f;
            Text.Font = GameFont.Small;
            Label(new Rect(x, line - 26f, half - 70f, 24f), lender?.Name ?? "?", Ink);
            Rect seal = new Rect(x + half - 60f, line - 52f, 56f, 56f);
            if (contract == null)
            {
                Outline(seal, 1f, Faded);
                Text.Font = GameFont.Tiny;
                Label(seal, "HD_Loan_SealBlank".Translate(), Faded, TextAnchor.MiddleCenter);
            }
            else
            {
                Outline(seal, 2f, SealRed);
                Outline(UiMath.Inset(seal, 4f), 1f, SealRed);
                Text.Font = GameFont.Tiny;
                Label(UiMath.Inset(seal, 5f), "HD_Loan_Seal".Translate(), SealRed, TextAnchor.MiddleCenter);
            }
            Solid(x, line, half, 1f, Rule);
            Solid(right, line, half, 1f, Rule);
            Text.Font = GameFont.Tiny;
            Label(new Rect(x, line + 4f, half, 18f), "HD_Loan_SignatureCaption".Translate(), Faded);
            Label(new Rect(right, line + 4f, half, 18f), "HD_Loan_SignatureCaption".Translate(), Faded);
            Text.Font = GameFont.Small;
            Rect signHere = new Rect(right, line - 40f, half, 36f);
            if (contract == null)
            {
                // Revalidate after the numeric blanks have processed this GUI event.
                Faction provider = terminal.Provider;
                string failure = terminal.TransmissionFailure(provider, true) ?? loans.BorrowFailure(provider, amount, days);
                GUI.color = Color.white.ToGame();
                GUI.enabled = failure == null;
                if (Widgets.ButtonText(signHere.ToGame(), "HD_Loan_Sign".Translate()))
                {
                    if (!loans.TryBorrow(actor, terminal, amount, days, out string reason))
                        Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    else contract = loans.OpenContract(provider);
                }
                GUI.enabled = true;
                if (failure != null) TooltipHandler.TipRegion(signHere.ToGame(), failure);
            }
            else
            {
                Label(new Rect(right + 8f, line - 26f, half - 8f, 24f), contract.SignerName ?? "?", Ink);
            }
            return line + 24f;
        }

        private float RepaymentSlip(float x, float y, float w, Faction lender, GameComponent_Loans loans)
        {
            LoanAccount account = contract.Account;
            for (float dash = x - 20f; dash < x + w + 20f; dash += 12f) Solid(dash, y, 6f, 1f, Faded);
            y += 16f;
            Text.Font = GameFont.Medium;
            Label(new Rect(x, y, w, 32f), "HD_Loan_SlipTitle".Translate(), Ink, TextAnchor.UpperCenter);
            y += 38f;
            Text.Font = GameFont.Tiny;
            Label(new Rect(x, y, w, 18f), "HD_Loan_SlipReference".Translate(contract.ContractId.Substring(0, 8).ToUpperInvariant(),
                account.Outstanding), Faded, TextAnchor.UpperCenter);
            y += 26f;
            Text.Font = GameFont.Small;
            y = Paragraph(x, y, w, "HD_Loan_RepaymentTerms".Translate()) + 14f;
            if (repayment <= 0 || repayment > account.Outstanding)
            {
                repayment = account.Outstanding;
                repaymentBuffer = repayment.ToString();
            }
            y = FillIn(x, y, w, "HD_Loan_Repayment".Translate(), "HD_Loan_UnitSthaler".Translate(), ref repayment, ref repaymentBuffer, 1, account.Outstanding);
            y = Table(x, y + 4f, w, new List<(string, string)>
            {
                ("HD_Loan_RowRestored".Translate(), "HD_Loan_RestoreValue".Translate(LoanRules.CreditFor(repayment).ToString("0.##"))),
            }) + 18f;
            string failure = terminal.TransmissionFailure(lender, true);
            Rect button = new Rect(x + w * 0.5f, y, w * 0.5f, 40f);
            GUI.color = Color.white.ToGame();
            GUI.enabled = failure == null;
            if (Widgets.ButtonText(button.ToGame(), "HD_Loan_Repay".Translate()))
                if (!loans.TryRepay(actor, terminal, contract, repayment, out string reason))
                    Messages.Message(reason, MessageTypeDefOf.RejectInput);
            GUI.enabled = true;
            if (failure != null) TooltipHandler.TipRegion(button.ToGame(), failure);
            return y + 40f;
        }

        private string StampText(int now, out Color color)
        {
            color = SealRed;
            if (contract == null) return null;
            LoanAccount account = contract.Account;
            if (!account.DeliveryFinished) { color = StampBlue; return "HD_Loan_StampPending".Translate(); }
            if (account.Closed)
            {
                if (account.Disbursed == 0) return "HD_Loan_StampCancelled".Translate();
                color = StampBlue;
                return "HD_Loan_StampPaid".Translate();
            }
            if (account.Overdue(now)) return "HD_Loan_StampOverdue".Translate();
            color = StampBlue;
            return "HD_Loan_StampActive".Translate();
        }

        private static string StatusText(LoanAccount account, int now)
            => !account.DeliveryFinished ? "HD_Loan_Pending".Translate().ToString()
                : account.Closed ? (account.Disbursed == 0 ? "HD_Loan_Cancelled" : "HD_Loan_PaidOff").Translate().ToString()
                : account.Overdue(now) ? "HD_Loan_OverdueStatus".Translate().ToString()
                : "HD_Loan_DueIn".Translate((account.DueTick - now).ToStringTicksToPeriod()).ToString();

        private string DateAt(int tick)
        {
            Map map = contract?.Destination ?? terminal.parent.Map;
            if (map == null) return "?";
            // GenDate takes the world grid's game-typed longitude/latitude as is.
            return GenDate.DateFullStringAt(GenDate.TickGameToAbs(tick), Find.WorldGrid.LongLatOf(map.Tile));
        }

        private static float Heading(float x, float y, float w, string text)
        {
            Text.Font = GameFont.Small;
            float h = Text.CalcHeight(text, w);
            Label(new Rect(x, y, w, h), text, Ink);
            return y + h + 4f;
        }

        private static float Paragraph(float x, float y, float w, string text)
        {
            Text.Font = GameFont.Small;
            float h = Text.CalcHeight(text, w);
            Label(new Rect(x, y, w, h), text, Ink);
            return y + h;
        }

        private static float Notice(float x, float y, float w, string text)
        {
            Text.Font = GameFont.Small;
            float h = Text.CalcHeight(text, w - 20f) + 16f;
            Rect box = new Rect(x, y, w, h);
            Outline(box, 1f, SealRed);
            Label(UiMath.Inset(box, 8f), text, SealRed);
            return y + h;
        }

        private static float Table(float x, float y, float w, List<(string Label, string Value)> rows)
        {
            Text.Font = GameFont.Small;
            float labelWidth = Mathf.Round(w * LabelColumn), valueWidth = w - labelWidth;
            float top = y;
            foreach (var (label, value) in rows)
            {
                float h = Mathf.Max(28f, Mathf.Max(Text.CalcHeight(label, labelWidth - 16f), Text.CalcHeight(value, valueWidth - 16f)) + 8f);
                Widgets.DrawBoxSolid((new Rect(x, y, labelWidth, h)).ToGame(), Shade.ToGame());
                Label(new Rect(x + 8f, y + 4f, labelWidth - 16f, h - 8f), label, Faded);
                Label(new Rect(x + labelWidth + 8f, y + 4f, valueWidth - 16f, h - 8f), value, Ink);
                y += h;
                Solid(x, y, w, 1f, Rule);
            }
            Outline(new Rect(x, top, w, y - top), 1f, Rule);
            Solid(x + labelWidth, top, 1f, y - top, Rule);
            return y;
        }

        private static float FillIn(float x, float y, float w, string label, string unit, ref int value, ref string buffer, int min, int max)
        {
            Text.Font = GameFont.Small;
            const float field = 150f, unitWidth = 90f;
            float labelWidth = w - field - unitWidth - 12f;
            float h = Mathf.Max(36f, Text.CalcHeight(label, labelWidth));
            Label(new Rect(x, y + (h - Text.CalcHeight(label, labelWidth)) / 2f, labelWidth, h), label, Ink);
            Rect input = new Rect(x + w - field - unitWidth, y + (h - 32f) / 2f, field, 32f);
            GUI.color = Color.white.ToGame();
            Widgets.TextFieldNumeric(input.ToGame(), ref value, ref buffer, min, max);
            Label(new Rect(input.xMax + 8f, input.y + 5f, unitWidth - 8f, 24f), unit, Ink);
            Solid(x, y + h + 3f, w, 1f, Faded);
            return y + h + 12f;
        }

        private static float Written(float x, float y, float w, string label, string value)
        {
            Text.Font = GameFont.Small;
            const float valueWidth = 250f;
            float labelWidth = w - valueWidth - 12f;
            float h = Mathf.Max(30f, Text.CalcHeight(label, labelWidth));
            Label(new Rect(x, y + 4f, labelWidth, h), label, Ink);
            Label(new Rect(x + w - valueWidth, y + 4f, valueWidth, h), value, Ink, TextAnchor.UpperRight);
            Solid(x, y + h + 3f, w, 1f, Faded);
            return y + h + 12f;
        }

        private static void Stamp(Rect rect, string text, Color color)
        {
            Outline(rect, 2f, color);
            Outline(UiMath.Inset(rect, 4f), 1f, color);
            Text.Font = GameFont.Small;
            Label(rect, text, color, TextAnchor.MiddleCenter);
        }

        private static void Label(Rect rect, string text, Color color, TextAnchor anchor = TextAnchor.UpperLeft)
        {
            GUI.color = color.ToGame();
            Text.Anchor = anchor;
            Widgets.Label(rect.ToGame(), text);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white.ToGame();
        }

        private static void Solid(float x, float y, float width, float height, Color color)
            => Widgets.DrawBoxSolid((new Rect(x, y, width, height)).ToGame(), color.ToGame());

        private static void Outline(Rect rect, float thickness, Color color)
        {
            Solid(rect.x, rect.y, rect.width, thickness, color);
            Solid(rect.x, rect.yMax - thickness, rect.width, thickness, color);
            Solid(rect.x, rect.y, thickness, rect.height, color);
            Solid(rect.xMax - thickness, rect.y, thickness, rect.height, color);
        }
    }
}
