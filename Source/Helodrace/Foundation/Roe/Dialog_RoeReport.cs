using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using TextAnchor = UnityEngine.TextAnchor;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.Foundation.Roe
{
    /// <summary>The damage report of an operation, printed on a form.</summary>
    public sealed class Dialog_RoeReport : Window
    {
        private const float Indent = 46f, AmountWidth = 150f, RowGap = 4f;

        private readonly struct Row
        {
            public readonly string text, amount;
            public readonly Color color;
            public readonly bool heading;

            public Row(string text, string amount, Color color, bool heading = false)
            {
                this.text = text;
                this.amount = amount;
                this.color = color;
                this.heading = heading;
            }
        }

        private readonly RoeReport report;
        private readonly List<Row> rows = new List<Row>();
        private Vector2 scroll;

        public Dialog_RoeReport(RoeReport report)
        {
            this.report = report;
            doWindowBackground = false;
            drawShadow = false;
            absorbInputAroundWindow = true;
            forcePause = true;
            closeOnClickedOutside = false;
            BuildRows();
        }

        public override UnityEngine.Vector2 InitialSize
            => new Vector2(Math.Min(860f, UI.screenWidth - 40f), Math.Min(820f, UI.screenHeight - 40f)).ToGame();

        protected override float Margin => 0f;

        private void Heading(string key) => rows.Add(new Row(key.Translate(), null, ContractPaper.Ink, true));

        private void Line(string text, string amount = null, Color? color = null) => rows.Add(new Row(text, amount, color ?? ContractPaper.Ink));

        private void BuildRows()
        {
            RoeTariff tariff = report.rules?.tariff ?? new RoeTariff();
            if (report.rules != null)
            {
                Heading("HD_Roe_Section_Rules");
                Line(RoeText.Summary(report.rules), null, ContractPaper.Faded);
            }

            Heading("HD_Roe_Section_Violations");
            foreach (RoeViolation v in report.violations.OrderBy(v => v.firstTick))
            {
                string kind = RoeText.Kind(v.kind);
                if (!v.detailLabel.NullOrEmpty()) kind += " (" + v.detailLabel + ")";
                string text = "HD_Roe_ViolationLine".Translate(Elapsed(v.firstTick), kind, v.culpritLabel, v.weaponLabel, v.rounds);
                if (v.victimLabels.Count > 0)
                {
                    string people = string.Join(", ", v.victimLabels.Take(6));
                    if (v.victimLabels.Count > 6) people += " " + "HD_Roe_AndMore".Translate(v.victimLabels.Count - 6);
                    text += "\n" + "HD_Roe_Affected".Translate(people);
                    if (v.harm != RoeHarm.None) text += " - " + RoeText.Harm(v.harm);
                }
                Line(text, RoeText.Silver(tariff.Fine(v.kind)));
            }
            if (report.violations.Count == 0) Line("HD_Roe_None".Translate(), null, ContractPaper.Faded);

            Heading("HD_Roe_Section_Casualties");
            bool any = false;
            foreach (RoeCasualty c in report.casualties.Where(c => c.harm != RoeHarm.None).OrderByDescending(c => c.harm))
            {
                any = true;
                string text = "HD_Roe_CasualtyLine".Translate(c.label, RoeText.Status(c.status), RoeText.Harm(c.harm), c.culpritLabel);
                if (c.intentional) text += " " + "HD_Roe_Intentional".Translate();
                Line(text, RoeText.Silver(RoeAssessor.CasualtyCost(c, tariff)), c.harm == RoeHarm.Killed ? ContractPaper.SealRed : ContractPaper.Ink);
            }
            if (!any) Line("HD_Roe_None".Translate(), null, ContractPaper.Faded);
            int othersKilled = report.casualties.Count(c => c.otherHarm == RoeHarm.Killed);
            int othersHurt = report.casualties.Count(c => c.otherHarm == RoeHarm.Wounded || c.otherHarm == RoeHarm.Incapacitated);
            if (othersKilled + othersHurt > 0) Line("HD_Roe_ByOthers".Translate(othersKilled, othersHurt), null, ContractPaper.Faded);

            Heading("HD_Roe_Section_Property");
            foreach (RoePropertyLoss loss in report.property.OrderByDescending(p => RoeAssessor.PropertyCost(p, tariff)).ThenByDescending(p => p.value))
            {
                string text = "HD_Roe_PropertyLine".Translate(loss.label, RoeText.Owner(loss.owner), loss.destroyed, RoeText.Silver(loss.value));
                bool charged = tariff.PropertyRate(loss.owner) > 0f;
                Line(text, charged ? RoeText.Silver(RoeAssessor.PropertyCost(loss, tariff)) : "HD_Roe_NotCharged".Translate().ToString(),
                    charged ? ContractPaper.Ink : ContractPaper.Faded);
            }
            if (report.property.Count == 0) Line("HD_Roe_None".Translate(), null, ContractPaper.Faded);
        }

        private string Elapsed(int tick)
        {
            if (report.realTime) return FocusTime.ToClock(tick - report.startTick);
            int minutes = Math.Max(0, tick - report.startTick) * 60 / 2500;
            return (minutes / 60) + ":" + (minutes % 60).ToString("00");
        }

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            Rect sheet = gameRect.ToNative();
            ContractPaper.Sheet(sheet);
            if (ContractPaper.CloseMark(sheet))
            {
                Close();
                return;
            }

            float x = sheet.x + Indent, width = sheet.width - Indent * 2f, y = sheet.y + 34f;
            Text.Font = GameFont.Medium;
            ContractPaper.Label(new Rect(x, y, width - 180f, 34f), "HD_Roe_Title".Translate(), ContractPaper.Ink);
            Text.Font = GameFont.Small;
            string header = "HD_Roe_Header".Translate(report.operationLabel, report.rules?.LabelCap ?? "", report.mapLabel,
                report.realTime ? FocusTime.ToText(report.endTick - report.startTick) : (report.endTick - report.startTick).ToStringTicksToPeriod());
            float headerHeight = Text.CalcHeight(header, width - 180f);
            ContractPaper.Label(new Rect(x, y + 38f, width - 180f, headerHeight), header, ContractPaper.Faded);
            RoeAssessment result = report.assessment;
            ContractPaper.Stamp(new Rect(sheet.xMax - Indent - 160f, y + 26f, 160f, 48f), RoeText.Grade(result.grade),
                result.grade >= RoeGrade.Serious ? ContractPaper.SealRed : ContractPaper.StampBlue);

            float top = y + 46f + Math.Max(headerHeight, 44f);
            const float footerHeight = 118f;
            float bottom = sheet.yMax - 34f - footerHeight;
            DrawRows(new Rect(x, top, width, bottom - top));
            DrawTotals(new Rect(x, bottom + 8f, width, footerHeight - 8f), result);
        }

        private void DrawRows(Rect list)
        {
            float textWidth = list.width - 18f - AmountWidth, total = 0f;
            foreach (Row row in rows) total += HeightOf(row, textWidth) + RowGap;
            UnityEngine.Vector2 position = scroll.ToGame();
            Widgets.BeginScrollView(list.ToGame(), ref position, new Rect(0f, 0f, list.width - 18f, Math.Max(total, list.height)).ToGame());
            scroll = position.ToNative();
            float y = 0f;
            foreach (Row row in rows)
            {
                float height = HeightOf(row, textWidth);
                if (y + height >= scroll.Y && y <= scroll.Y + list.height)
                {
                    if (row.heading)
                    {
                        ContractPaper.Label(new Rect(0f, y + 8f, textWidth, 24f), row.text, ContractPaper.Ink);
                        ContractPaper.Solid(0f, y + 32f, list.width - 18f, 1f, ContractPaper.Rule);
                    }
                    else
                    {
                        ContractPaper.Label(new Rect(8f, y, textWidth - 16f, height), row.text, row.color);
                        if (row.amount != null)
                            ContractPaper.Label(new Rect(textWidth, y, AmountWidth, height), row.amount, row.color, TextAnchor.UpperRight);
                    }
                }
                y += height + RowGap;
            }
            Widgets.EndScrollView();
        }

        private static float HeightOf(Row row, float textWidth) => row.heading ? 36f : Text.CalcHeight(row.text, textWidth - 16f);

        private static void DrawTotals(Rect area, RoeAssessment result)
        {
            ContractPaper.Solid(area.x, area.y, area.width, 2f, ContractPaper.Rule);
            float y = area.y + 8f;
            Total(area, ref y, "HD_Roe_Total_Casualties", RoeText.Silver(result.casualtyCost));
            Total(area, ref y, "HD_Roe_Total_Property", RoeText.Silver(result.propertyCost));
            Total(area, ref y, "HD_Roe_Total_Fines", RoeText.Silver(result.fines));
            ContractPaper.Dashed(area.x, y, area.width, ContractPaper.Faded);
            y += 4f;
            Total(area, ref y, "HD_Roe_Total", RoeText.Silver(result.TotalCost));
        }

        private static void Total(Rect area, ref float y, string key, string amount)
        {
            ContractPaper.Label(new Rect(area.x, y, area.width - AmountWidth, 23f), key.Translate(), ContractPaper.Ink);
            ContractPaper.Label(new Rect(area.xMax - AmountWidth, y, AmountWidth, 23f), amount, ContractPaper.Ink, TextAnchor.UpperRight);
            y += 23f;
        }
    }
}
