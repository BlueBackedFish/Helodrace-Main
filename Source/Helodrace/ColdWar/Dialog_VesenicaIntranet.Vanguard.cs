using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Ui = Helodrace.IntranetUi;

namespace Helodrace
{
    // Vanguard Expeditionary Group: a contractor's site with a wide field picture, key figures and a contract table.
    public sealed partial class Dialog_VesenicaIntranet
    {
        private static readonly Color VanguardNight = Ui.Rgb(0x12160F);
        private static readonly Color VanguardPaper = Ui.Rgb(0xEFEADC);
        private static readonly Color VanguardInk = Ui.Rgb(0x262B1E);
        private static readonly Color VanguardMuted = Ui.Rgb(0x6A6B57);
        private static readonly Color VanguardGold = Ui.Rgb(0xD9B566);
        private static readonly Color VanguardLine = Ui.Rgb(0xCFC7B0);

        private void DrawVanguardPage(Rect viewport, CompTelegraphTable comp, PageMeta meta)
        {
            Faction high = comp?.HighProvider;
            List<WorldObject> contracts = ForwardBaseObjects(high);
            const float navHeight = 62f;
            const float heroHeight = 264f;
            const float figuresHeight = 92f;
            const float rowHeight = 58f;
            const float margin = 48f;
            float tableTop = heroHeight + figuresHeight + 34f;
            float tableHeight = 88f + Mathf.Max(1, contracts.Count) * rowHeight;

            // The navigation bar stays while the page scrolls below it.
            var nav = new Rect(viewport.x, viewport.y, viewport.width, navHeight);
            Ui.Fill(nav, VanguardNight);
            Ui.Fill(new Rect(nav.x, nav.yMax - 2f, nav.width, 2f), VanguardGold);
            Ui.Image(new Rect(nav.x + margin - 8f, nav.y + 8f, 44f, 44f), Ui.VanguardLight);
            Ui.Wordmark(nav.x + margin + 48f, nav.y + 12f, 38f, meta.Wordmark);
            string contractsLabel = "HD_TelegraphTable_ForwardBaseContracts_Title".Translate();
            string newLabel = "HD_TelegraphTable_Military_ForwardBase".Translate();
            float newWidth = Ui.Width(newLabel) + 36f;
            bool open = Ui.Button(new Rect(nav.xMax - margin - newWidth, nav.y + 13f, newWidth, 34f), newLabel, VanguardGold, VanguardNight);
            float listWidth = Ui.Width(contractsLabel) + 4f;
            if (Ui.Link(new Rect(nav.xMax - margin - newWidth - 26f - listWidth, nav.y, listWidth, navHeight), contractsLabel, VanguardPaper))
            {
                activeTab.ScrollTarget = tableTop - 20f;
            }
            DrawTrustChip(new Rect(nav.xMax - margin - newWidth - 52f - listWidth - 118f, nav.y + 19f, 118f, 24f),
                TelegraphCompany.VanguardExpeditionary, new Color(1f, 1f, 1f, 0.1f), VanguardGold);

            var page = new Rect(viewport.x, nav.yMax, viewport.width, viewport.height - navHeight);
            Ui.Fill(page, VanguardPaper);
            float height = tableTop + tableHeight + 34f + FooterHeight;
            Rect view = BeginPage(page, height);

            Ui.Banner(new Rect(0f, 0f, view.width, heroHeight), meta.Hero);
            Ui.Fill(new Rect(margin, 52f, 34f, 3f), VanguardGold);
            Ui.Label(new Rect(margin, 62f, 420f, 20f), "HD_Intranet_Tag_Vanguard".Translate(), VanguardGold, GameFont.Tiny);
            Ui.Label(new Rect(margin, 84f, 470f, 34f), "HD_Intranet_Vanguard_Headline".Translate(), Color.white, GameFont.Medium);
            Ui.Label(new Rect(margin, 124f, 440f, 88f), "HD_Company_VanguardDesc".Translate(), Ui.Rgb(0xD5D2C2));

            // Key figures.
            var figures = new Rect(0f, heroHeight, view.width, figuresHeight);
            Ui.Fill(figures, Ui.Rgb(0x2C3524));
            float credit = Dialog_TelegraphTable.GetMilitaryCredit(telegraphTable.Map, high);
            float third = (view.width - margin * 2f) / 3f;
            DrawVanguardFigure(new Rect(margin, heroHeight, third, figuresHeight), credit.ToString("0"), "HD_Intranet_Vanguard_Credit".Translate());
            DrawVanguardFigure(new Rect(margin + third, heroHeight, third, figuresHeight),
                high != null ? high.PlayerGoodwill.ToString("+#;-#;0") : "?", "HD_Intranet_Vanguard_Standing".Translate(high?.Name ?? "?"));
            DrawVanguardFigure(new Rect(margin + third * 2f, heroHeight, third, figuresHeight), contracts.Count.ToString(), "HD_Intranet_Vanguard_Contracts".Translate());

            DrawVanguardTable(new Rect(margin, tableTop, view.width - margin * 2f, tableHeight), contractsLabel, contracts, rowHeight);
            DrawFooter(view.height - FooterHeight, view.width, meta, VanguardNight, Ui.Rgb(0xB9B59F));
            EndPage();

            if (!open) return;
            Close();
            Dialog_TelegraphTable.OpenVanguardContractForm(telegraphTable, operatorPawn);
        }

        private static void DrawVanguardFigure(Rect rect, string value, string label)
        {
            Ui.Fill(new Rect(rect.x, rect.y + 24f, 2f, rect.height - 48f), VanguardGold);
            Ui.Line(new Rect(rect.x + 16f, rect.y + 18f, rect.width - 24f, 32f), value, Color.white, GameFont.Medium);
            Ui.Line(new Rect(rect.x + 16f, rect.y + 50f, rect.width - 24f, 22f), label, Ui.Rgb(0xB9BFA6), GameFont.Tiny);
        }

        private static void DrawVanguardTable(Rect rect, string title, List<WorldObject> contracts, float rowHeight)
        {
            Ui.Label(new Rect(rect.x, rect.y, rect.width, 34f), title, VanguardInk, GameFont.Medium);
            float statusX = rect.x + rect.width * 0.42f;
            float tileX = rect.x + rect.width * 0.64f;
            var head = new Rect(rect.x, rect.y + 44f, rect.width, 32f);
            Ui.Fill(head, Ui.Rgb(0x3C4A31));
            Ui.Label(new Rect(head.x + 16f, head.y, 300f, 32f), "HD_Intranet_Vanguard_ColumnBase".Translate(), VanguardPaper, GameFont.Tiny, TextAnchor.MiddleLeft);
            Ui.Label(new Rect(statusX, head.y, 240f, 32f), "HD_Intranet_Vanguard_ColumnStatus".Translate(), VanguardPaper, GameFont.Tiny, TextAnchor.MiddleLeft);
            Ui.Label(new Rect(tileX, head.y, 120f, 32f), "HD_Intranet_Vanguard_ColumnTile".Translate(), VanguardPaper, GameFont.Tiny, TextAnchor.MiddleLeft);

            if (contracts.Count == 0)
            {
                var empty = new Rect(rect.x, head.yMax, rect.width, rowHeight);
                Ui.Fill(empty, Ui.Rgb(0xF8F5EB));
                Ui.Label(empty, "HD_TelegraphTable_ForwardBaseContracts_None".Translate(), VanguardMuted, GameFont.Small, TextAnchor.MiddleCenter);
                return;
            }
            for (int i = 0; i < contracts.Count; i++)
            {
                WorldObject contract = contracts[i];
                var row = new Rect(rect.x, head.yMax + i * rowHeight, rect.width, rowHeight);
                Ui.Fill(row, Ui.Over(row) ? Ui.Rgb(0xE6DFC9) : i % 2 == 0 ? Ui.Rgb(0xF8F5EB) : Ui.Rgb(0xF2EDDF));
                Ui.Fill(new Rect(row.x, row.yMax - 1f, row.width, 1f), VanguardLine);
                Ui.Line(new Rect(row.x + 16f, row.y, statusX - row.x - 28f, rowHeight), contract.LabelCap, VanguardInk);
                Ui.Line(new Rect(statusX, row.y, tileX - statusX - 12f, rowHeight), Dialog_TelegraphTable.GetForwardBaseContractStatus(contract), VanguardMuted);
                Ui.Line(new Rect(tileX, row.y, row.xMax - 200f - tileX, rowHeight), contract.Tile.ToString(), VanguardMuted);
                if (Ui.Button(new Rect(row.xMax - 188f, row.y + 13f, 84f, 32f), "HD_TelegraphTable_ForwardBaseContracts_Info".Translate(),
                    Ui.Rgb(0xF8F5EB), VanguardInk, border: VanguardMuted))
                {
                    Dialog_TelegraphTable.OpenForwardBaseContractViewer(contract);
                }
                if (Ui.Button(new Rect(row.xMax - 96f, row.y + 13f, 84f, 32f), "HD_TelegraphTable_ForwardBaseContracts_Jump".Translate(),
                    Ui.Rgb(0x3C4A31), VanguardPaper))
                {
                    CameraJumper.TryJump(new GlobalTargetInfo(contract.Tile));
                }
            }
        }

        private static List<WorldObject> ForwardBaseObjects(Faction faction)
        {
            var result = new List<WorldObject>();
            if (faction == null || Find.WorldObjects?.AllWorldObjects == null) return result;
            List<WorldObject> all = Find.WorldObjects.AllWorldObjects;
            for (int i = 0; i < all.Count; i++)
            {
                WorldObject obj = all[i];
                if ((obj is HelodForwardBaseConstruction || obj is HelodForwardBase) && obj.Faction == faction) result.Add(obj);
            }
            result.Sort((a, b) => a.Tile.tileId.CompareTo(b.Tile.tileId));
            return result;
        }
    }
}
