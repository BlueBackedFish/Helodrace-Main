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
    // Catalogue shops. They share the order (lots, destination, totals); every shop lays its page out itself.
    public sealed partial class Dialog_VesenicaIntranet
    {
        private readonly Dictionary<TelegraphCompany, Dictionary<ThingDef, int>> shopLots = new Dictionary<TelegraphCompany, Dictionary<ThingDef, int>>();
        private readonly Dictionary<TelegraphCompany, Map> shopDestinations = new Dictionary<TelegraphCompany, Map>();
        private Vector2 orderScroll;
        private Vector2 halberdIndexScroll;
        private Vector2 halberdSheetScroll;
        private ThingDef halberdSelected;

        private sealed class ShopOrder
        {
            public TelegraphCompany Company;
            public VesenicaShopTerms Shop;
            public List<VesenicaCatalogItem> Items;
            public Dictionary<ThingDef, int> Lots;
            public List<Map> Destinations;
            public Map Destination;
            public float Distance;
            public int Goods;
            public int Fee;
            public string Pending;
            public string Failure;

            public int Total => Goods + Fee;
            public int LotCount => Lots.Values.Sum();
            public IEnumerable<VesenicaCatalogItem> Chosen => Items.Where(item => Count(item) > 0);
            public int Count(VesenicaCatalogItem item) => Lots.TryGetValue(item.thing, out int count) ? count : 0;

            public void Set(VesenicaCatalogItem item, int count)
            {
                if (count <= 0) Lots.Remove(item.thing);
                else Lots[item.thing] = count;
            }
        }

        private ShopOrder ReadOrder(TelegraphCompany company, CompTelegraphTable comp)
        {
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            VesenicaShopTerms shop = VesenicaCompanyTermsDef.Terms?.Shop(company);
            if (companies == null || shop == null) return null;
            if (!shopLots.TryGetValue(company, out Dictionary<ThingDef, int> lots))
            {
                lots = new Dictionary<ThingDef, int>();
                shopLots[company] = lots;
            }

            List<Map> destinations = GameComponent_VesenicaCompanies.ShopDestinations(company).ToList();
            shopDestinations.TryGetValue(company, out Map chosen);
            if (chosen == null || !destinations.Contains(chosen))
            {
                chosen = destinations.Contains(telegraphTable.Map) ? telegraphTable.Map : destinations.FirstOrDefault();
                shopDestinations[company] = chosen;
            }
            float distance = GameComponent_VesenicaCompanies.SettlementDistance(chosen) ?? 0f;
            VesenicaDelivery pending = companies.PendingOrder(company);
            return new ShopOrder
            {
                Company = company,
                Shop = shop,
                Items = shop.catalog.Where(item => item?.thing != null).ToList(),
                Lots = lots,
                Destinations = destinations,
                Destination = chosen,
                Distance = distance,
                Goods = GameComponent_VesenicaCompanies.GoodsCost(company, lots),
                Fee = chosen == null ? 0 : shop.DeliveryFee(distance),
                Pending = pending == null ? null
                    : "HD_Shop_Pending".Translate(TimeUntil(pending.arrivalTick), MapLabel(pending.mapId)).ToString(),
                Failure = companies.OrderFailure(company, comp, lots, chosen)
            };
        }

        private static string ShopProfile(ShopOrder order) => TelegraphCompanies.DescriptionKey(order.Company).Translate(
            order.Shop.baseFee, order.Shop.feePerTile.ToString("0.##"), order.Shop.range.ToString("0"), order.Shop.leadTicks.ToStringTicksToPeriod());

        private static string ItemLabel(VesenicaCatalogItem item) => "HD_Shop_ItemRow".Translate(item.thing.LabelCap, item.lot);

        private static void DrawProduct(Rect rect, VesenicaCatalogItem item, float inset)
        {
            float side = Mathf.Min(rect.width, rect.height) - inset * 2f;
            Widgets.ThingIcon(new Rect(rect.center.X - side * 0.5f, rect.center.Y - side * 0.5f, side, side).ToGame(), item.thing);
        }

        /// <summary>"Add" button that turns into a quantity stepper once a lot is in the order.</summary>
        private static void DrawAddControl(Rect rect, ShopOrder order, VesenicaCatalogItem item, Color fill, Color ink, Color surface, Color text, int radius)
        {
            int count = order.Count(item);
            if (count > 0)
            {
                int next = Ui.Stepper(rect, count, order.Shop.maxLots, surface, text, fill, radius);
                if (next != count) order.Set(item, next);
            }
            else if (Ui.Button(rect, "HD_Intranet_Shop_Add".Translate(), fill, ink, radius, icon: Ui.Cart))
            {
                order.Set(item, 1);
            }
        }

        private void DrawDestination(Rect rect, ShopOrder order, Color fill, Color ink, Color border, int radius)
        {
            string label = order.Destination == null
                ? "HD_Shop_NoDestination".Translate()
                : "HD_Shop_Destination".Translate(order.Destination.Parent.LabelCap, order.Distance.ToString("0"));
            Ui.Card(rect, Ui.Over(rect) ? Color.Lerp(fill, ink, 0.08f) : fill, border, radius);
            Ui.Image(new Rect(rect.x + 10f, rect.center.Y - 8f, 16f, 16f), Ui.Pin, ink);
            Ui.Line(new Rect(rect.x + 33f, rect.y, rect.width - 60f, rect.height), label, ink);
            Ui.Image(new Rect(rect.xMax - 24f, rect.center.Y - 7f, 14f, 14f), Ui.Chevron, ink);
            if (!Widgets.ButtonInvisible(rect.ToGame()) || order.Destinations.Count == 0) return;
            var options = new List<FloatMenuOption>();
            foreach (Map map in order.Destinations)
            {
                Map target = map;
                float distance = GameComponent_VesenicaCompanies.SettlementDistance(map) ?? 0f;
                options.Add(new FloatMenuOption(
                    "HD_Shop_DestinationOption".Translate(map.Parent.LabelCap, distance.ToString("0"), order.Shop.DeliveryFee(distance)),
                    () => shopDestinations[order.Company] = target));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        /// <summary>Ordered lots with their prices; scrolls when they do not fit.</summary>
        private void DrawOrderLines(Rect rect, ShopOrder order, Color ink, Color priceInk, Color line)
        {
            List<VesenicaCatalogItem> chosen = order.Chosen.ToList();
            if (chosen.Count == 0)
            {
                Ui.Label(rect, "HD_Shop_EmptyOrder".Translate(), new Color(ink.r, ink.g, ink.b, 0.65f), GameFont.Tiny, TextAnchor.MiddleCenter);
                return;
            }
            const float rowHeight = 30f;
            var view = new Rect(0f, 0f, rect.width - 16f, Mathf.Max(rect.height, chosen.Count * rowHeight));
            orderScroll = Ui.BeginScroll(rect, orderScroll, view);
            for (int i = 0; i < chosen.Count; i++)
            {
                VesenicaCatalogItem item = chosen[i];
                int count = order.Count(item);
                float y = i * rowHeight;
                Widgets.ThingIcon(new Rect(0f, y + 3f, 24f, 24f).ToGame(), item.thing);
                // The quantity stays readable when the name is cut.
                string amount = "×" + item.lot * count;
                float amountWidth = Ui.Width(amount);
                string name = item.thing.LabelCap;
                float nameWidth = Mathf.Min(Ui.Width(name) + 2f, view.width - 102f - amountWidth - 6f);
                Ui.Line(new Rect(32f, y, nameWidth, rowHeight), name, ink);
                Ui.Label(new Rect(32f + nameWidth + 6f, y, amountWidth + 2f, rowHeight), amount, ink, GameFont.Small, TextAnchor.MiddleLeft, wrap: false);
                Ui.Label(new Rect(view.width - 66f, y, 66f, rowHeight), (order.Shop.LotPrice(item) * count).ToString(), priceInk,
                    GameFont.Small, TextAnchor.MiddleRight, wrap: false);
                Ui.Fill(new Rect(0f, y + rowHeight - 1f, view.width, 1f), line);
            }
            Widgets.EndScrollView();
        }

        /// <summary>Goods, delivery and total as a bill, followed by the money at hand. Uses 102 px of height.</summary>
        private void DrawTotals(Rect rect, ShopOrder order, Color ink, Color muted, Color accent)
        {
            DrawTotalRow(rect, 0f, "HD_Intranet_Shop_Goods".Translate(), order.Goods, muted, GameFont.Small);
            DrawTotalRow(rect, 22f, "HD_Intranet_Shop_Delivery".Translate(), order.Fee, muted, GameFont.Small);
            Ui.Fill(new Rect(rect.x, rect.y + 47f, rect.width, 1f), new Color(ink.r, ink.g, ink.b, 0.25f));
            DrawTotalRow(rect, 50f, "HD_Intranet_Shop_Total".Translate(), order.Total, accent, GameFont.Medium);
            DrawOrderNote(new Rect(rect.x, rect.y + 82f, rect.width, 20f), order, muted, ink.r + ink.g + ink.b > 1.5f);
        }

        /// <summary>Money at hand, or why the filled order cannot be placed.</summary>
        private void DrawOrderNote(Rect rect, ShopOrder order, Color muted, bool dark)
        {
            bool blocked = order.Failure != null && order.LotCount > 0;
            Ui.Line(rect, blocked ? order.Failure : "HD_Intranet_Shop_BalanceOnMap".Translate(ColonySthaler()).ToString(),
                blocked ? Ui.Rgb(dark ? 0xFF8A80 : 0xC62828) : muted, GameFont.Tiny);
        }

        private static void DrawTotalRow(Rect rect, float y, string label, int value, Color ink, GameFont font)
        {
            float height = font == GameFont.Medium ? 30f : 22f;
            Ui.Label(new Rect(rect.x, rect.y + y, rect.width * 0.5f, height), label, ink, GameFont.Small, TextAnchor.MiddleLeft, wrap: false);
            Ui.Label(new Rect(rect.x + rect.width * 0.3f, rect.y + y, rect.width * 0.7f, height), "HD_Intranet_Sthaler".Translate(value), ink, font,
                TextAnchor.MiddleRight, wrap: false);
        }

        private void DrawOrderButton(Rect rect, ShopOrder order, CompTelegraphTable comp, Color fill, Color ink, int radius)
        {
            if (!Ui.Button(rect, "HD_Shop_PlaceOrder".Translate(order.Total), fill, ink, radius, order.Failure)) return;
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            string key = order.Shop.landingSpots ? "HD_Shop_OrderConfirmLanding" : "HD_Shop_OrderConfirm";
            Confirm(key.Translate(order.Total, order.Destination.Parent.LabelCap, order.Shop.leadTicks.ToStringTicksToPeriod(), TelegraphCompanies.Name(order.Company)), () =>
            {
                var lots = new Dictionary<ThingDef, int>(order.Lots);
                if (order.Shop.landingSpots) BeginLandingSpots(order.Company, comp, lots, order.Lots, order.Destination);
                else if (companies.TryOrder(order.Company, operatorPawn, comp, lots, order.Destination, out string reason)) order.Lots.Clear();
                else Reject(reason);
            });
        }

        private void BeginLandingSpots(TelegraphCompany company, CompTelegraphTable comp, Dictionary<ThingDef, int> order,
            Dictionary<ThingDef, int> lots, Map destination)
        {
            List<ThingDef> aircraft = GameComponent_VesenicaCompanies.OrderedAircraft(company, order);
            if (aircraft.Count == 0 || destination == null) return;
            Pawn negotiator = operatorPawn;
            Close();
            if (Find.CurrentMap != destination)
            {
                CameraJumper.TryHideWorld();
                Current.Game.CurrentMap = destination;
            }

            Find.DesignatorManager.Select(new Designator_AircraftLanding(aircraft, landings =>
            {
                GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
                string reason = null;
                if (companies != null && companies.TryOrder(company, negotiator, comp, order, destination, out reason, landings)) lots.Clear();
                else Reject(reason);
            }));
        }

        private static void DrawPendingStrip(Rect rect, ShopOrder order, Color fill, Color ink)
        {
            if (order.Pending == null) return;
            Ui.Round(rect, fill, 8);
            Ui.Image(new Rect(rect.x + 14f, rect.center.Y - 9f, 18f, 18f), Ui.Truck, ink);
            Ui.Line(new Rect(rect.x + 42f, rect.y, rect.width - 54f, rect.height), order.Pending, ink);
        }

        // ---- HarvestMart: a grocer's front page, tiles of produce and a basket beside them -----------------------

        private static readonly Color HarvestGreen = Ui.Rgb(0x1D6B33);
        private static readonly Color HarvestLeaf = Ui.Rgb(0x2F9E4A);
        private static readonly Color HarvestCream = Ui.Rgb(0xFFFAEB);
        private static readonly Color HarvestInk = Ui.Rgb(0x2A3A2C);
        private static readonly Color HarvestMuted = Ui.Rgb(0x6D7D6E);
        private static readonly Color HarvestLine = Ui.Rgb(0xE8DFC2);
        private static readonly Color HarvestOrange = Ui.Rgb(0xE8891C);

        private void DrawHarvestMartPage(Rect viewport, CompTelegraphTable comp, PageMeta meta)
        {
            ShopOrder order = ReadOrder(TelegraphCompany.HarvestMart, comp);
            if (order == null) return;
            const float headerHeight = 66f;
            const float basketWidth = 308f;

            var header = new Rect(viewport.x, viewport.y, viewport.width, headerHeight);
            Ui.Fill(header, Color.white);
            Ui.Image(new Rect(header.x + 28f, header.y + 8f, 50f, 50f), meta.Logo);
            Ui.Wordmark(header.x + 88f, header.y + 13f, 42f, meta.Wordmark);
            Ui.Line(new Rect(header.x + 320f, header.y, header.width - 320f - 300f, headerHeight), TelegraphCompanies.ServiceKey(order.Company).Translate(), HarvestMuted);
            DrawTrustChip(new Rect(header.xMax - 150f, header.y + 21f, 122f, 24f), order.Company, HarvestCream, HarvestGreen);
            Ui.Fill(new Rect(header.x, header.yMax - 3f, header.width, 3f), HarvestLeaf);

            var page = new Rect(viewport.x, header.yMax, viewport.width - basketWidth, viewport.height - headerHeight);
            Ui.Fill(new Rect(page.x, page.y, viewport.width, page.height), HarvestCream);
            const float heroHeight = 184f;
            const float margin = 28f;
            const float gap = 14f;
            const float tileHeight = 214f;
            float width = page.width - 16f;
            string profile = ShopProfile(order);
            float profileHeight = Ui.Height(profile, width - margin * 2f - 36f, GameFont.Tiny) + 28f;
            int columns = 3;
            float tileWidth = (width - margin * 2f - gap * (columns - 1)) / columns;
            float gridTop = heroHeight + 20f + (order.Pending != null ? 52f : 0f);
            int rows = (order.Items.Count + columns - 1) / columns;
            float profileTop = gridTop + rows * (tileHeight + gap) + 8f;

            Rect view = BeginPage(page, profileTop + profileHeight + 24f + FooterHeight);
            Ui.Banner(new Rect(0f, 0f, view.width, heroHeight), meta.Hero);
            Ui.Label(new Rect(margin, 74f, 300f, 34f), "HD_Intranet_HarvestMart_Headline".Translate(), HarvestGreen, GameFont.Medium);
            Ui.Label(new Rect(margin, 110f, 240f, 48f), "HD_Intranet_Tag_HarvestMart".Translate(), HarvestOrange);
            DrawPendingStrip(new Rect(margin, heroHeight + 16f, view.width - margin * 2f, 38f), order, Ui.Rgb(0xFFE9BF), Ui.Rgb(0x7A4B00));

            for (int i = 0; i < order.Items.Count; i++)
            {
                VesenicaCatalogItem item = order.Items[i];
                var tile = new Rect(margin + i % columns * (tileWidth + gap), gridTop + i / columns * (tileHeight + gap), tileWidth, tileHeight);
                if (Ui.Over(tile)) Ui.Shadow(tile, 0.18f);
                Ui.Card(tile, Color.white, order.Count(item) > 0 ? HarvestLeaf : HarvestLine, 12);
                DrawProduct(new Rect(tile.x, tile.y + 8f, tile.width, 100f), item, 6f);
                Ui.Line(new Rect(tile.x + 14f, tile.y + 112f, tile.width - 28f, 24f), ItemLabel(item), HarvestInk);
                Ui.Line(new Rect(tile.x + 14f, tile.y + 136f, tile.width - 28f, 22f), "HD_Intranet_Sthaler".Translate(order.Shop.LotPrice(item)), HarvestOrange);
                DrawAddControl(new Rect(tile.x + 14f, tile.yMax - 46f, tile.width - 28f, 32f), order, item, HarvestLeaf, Color.white, Color.white, HarvestGreen, 16);
                TooltipHandler.TipRegion(new Rect(tile.x, tile.y, tile.width, 160f).ToGame(), item.thing.description);
            }

            var about = new Rect(margin, profileTop, view.width - margin * 2f, profileHeight);
            Ui.Card(about, Ui.Rgb(0xF1F7E9), Ui.Rgb(0xD5E5C4), 12);
            Ui.Label(new Rect(about.x + 18f, about.y + 14f, about.width - 36f, about.height - 28f), profile, HarvestMuted, GameFont.Tiny);
            DrawFooter(view.height - FooterHeight, view.width, meta, HarvestGreen, Ui.Rgb(0xD8EBD0));
            EndPage();

            // Basket: a till receipt pinned beside the shelves.
            var basket = new Rect(page.xMax + 12f, page.y + 16f, basketWidth - 30f, page.height - 32f);
            Ui.Shadow(basket, 0.14f);
            Ui.Card(basket, Color.white, HarvestLine, 12);
            Ui.RoundTop(new Rect(basket.x, basket.y, basket.width, 48f), HarvestLeaf, 12);
            Ui.Image(new Rect(basket.x + 16f, basket.y + 14f, 20f, 20f), Ui.Cart, Color.white);
            Ui.Line(new Rect(basket.x + 46f, basket.y, basket.width - 100f, 48f), "HD_Intranet_HarvestMart_Basket".Translate(), Color.white);
            Ui.Label(new Rect(basket.x, basket.y, basket.width - 16f, 48f), order.LotCount.ToString(), Color.white, GameFont.Small, TextAnchor.MiddleRight, wrap: false);
            float foot = basket.yMax - 210f;
            DrawOrderLines(new Rect(basket.x + 16f, basket.y + 60f, basket.width - 24f, foot - basket.y - 68f), order, HarvestInk, HarvestGreen, HarvestLine);
            DrawDestination(new Rect(basket.x + 14f, foot, basket.width - 28f, 34f), order, HarvestCream, HarvestInk, HarvestLine, 8);
            DrawTotals(new Rect(basket.x + 18f, foot + 44f, basket.width - 36f, 102f), order, HarvestInk, HarvestMuted, HarvestGreen);
            DrawOrderButton(new Rect(basket.x + 14f, basket.yMax - 54f, basket.width - 28f, 40f), order, comp, HarvestOrange, Color.white, 16);
        }

        // ---- Forward Dynamics: outdoor-gear shop, wide product cards over a checkout bar ---------------------------

        private static readonly Color ForwardOrange = Ui.Rgb(0xE8501F);
        private static readonly Color ForwardInk = Ui.Rgb(0x1D1D1F);
        private static readonly Color ForwardMuted = Ui.Rgb(0x6B6F76);
        private static readonly Color ForwardPlate = Ui.Rgb(0xEEF0F2);

        private void DrawForwardDynamicsPage(Rect viewport, CompTelegraphTable comp, PageMeta meta)
        {
            ShopOrder order = ReadOrder(TelegraphCompany.ForwardDynamics, comp);
            if (order == null) return;
            const float headerHeight = 60f;
            const float checkoutHeight = 76f;
            const float margin = 40f;
            const float gap = 18f;

            var header = new Rect(viewport.x, viewport.y, viewport.width, headerHeight);
            Ui.Fill(header, Color.white);
            Ui.Image(new Rect(header.x + margin, header.y + 10f, 40f, 40f), meta.Logo);
            Ui.Wordmark(header.x + margin + 52f, header.y + 11f, 38f, meta.Wordmark);
            DrawTrustChip(new Rect(header.xMax - margin - 122f, header.y + 18f, 122f, 24f), order.Company, ForwardPlate, ForwardInk);
            Ui.Line(new Rect(header.xMax - margin - 400f, header.y, 262f, headerHeight), "HD_Intranet_Tag_ForwardDynamics".Translate(), ForwardMuted, GameFont.Small, TextAnchor.MiddleRight);

            var page = new Rect(viewport.x, header.yMax, viewport.width, viewport.height - headerHeight - checkoutHeight);
            Ui.Fill(page, Color.white);
            const float heroHeight = 200f;
            const float cardHeight = 158f;
            float width = page.width - 16f;
            float cardWidth = (width - margin * 2f - gap) * 0.5f;
            float gridTop = heroHeight + 62f + (order.Pending != null ? 50f : 0f);
            int rows = (order.Items.Count + 1) / 2;
            string profile = ShopProfile(order);
            float profileHeight = Ui.Height(profile, width - margin * 2f - 28f, GameFont.Tiny);
            float profileTop = gridTop + rows * (cardHeight + gap) + 10f;

            Rect view = BeginPage(page, profileTop + profileHeight + 28f + FooterHeight);
            Ui.Banner(new Rect(0f, 0f, view.width, heroHeight), meta.Hero);
            Ui.Label(new Rect(margin, 62f, 280f, 68f), "HD_Intranet_ForwardDynamics_Headline".Translate(), ForwardInk, GameFont.Medium, TextAnchor.LowerLeft);
            Ui.Label(new Rect(margin, 134f, 260f, 44f), TelegraphCompanies.ServiceKey(order.Company).Translate(), ForwardMuted);
            float y = heroHeight + 14f;
            if (order.Pending != null)
            {
                DrawPendingStrip(new Rect(margin, y, view.width - margin * 2f, 38f), order, Ui.Rgb(0xFFE3D8), Ui.Rgb(0x8A2A08));
                y += 50f;
            }
            Ui.Fill(new Rect(margin, y + 8f, 6f, 22f), ForwardOrange);
            Ui.Label(new Rect(margin + 16f, y + 4f, 500f, 32f), "HD_Intranet_Shop_Products".Translate(), ForwardInk, GameFont.Medium);

            for (int i = 0; i < order.Items.Count; i++)
            {
                VesenicaCatalogItem item = order.Items[i];
                var card = new Rect(margin + i % 2 * (cardWidth + gap), gridTop + i / 2 * (cardHeight + gap), cardWidth, cardHeight);
                var plate = new Rect(card.x, card.y, cardHeight, cardHeight);
                Ui.Round(plate, Ui.Over(card) ? Ui.Rgb(0xE2E5E9) : ForwardPlate, 4);
                DrawProduct(plate, item, 20f);
                if (order.Count(item) > 0) Ui.Fill(new Rect(plate.x, plate.yMax - 4f, plate.width, 4f), ForwardOrange);
                float x = plate.xMax + 18f;
                float textWidth = card.xMax - x;
                Ui.Line(new Rect(x, card.y + 4f, textWidth, 24f), item.thing.LabelCap, ForwardInk);
                Ui.Line(new Rect(x, card.y + 28f, textWidth, 20f), "HD_Intranet_Shop_PackOf".Translate(item.lot), ForwardMuted, GameFont.Tiny);
                Ui.Line(new Rect(x, card.y + 54f, textWidth, 34f), "HD_Intranet_Sthaler".Translate(order.Shop.LotPrice(item)), ForwardInk, GameFont.Medium);
                DrawAddControl(new Rect(x, card.yMax - 40f, Mathf.Min(170f, textWidth), 36f), order, item, ForwardInk, Color.white, Color.white, ForwardInk, 4);
                TooltipHandler.TipRegion(plate.ToGame(), item.thing.description);
            }
            Ui.Fill(new Rect(margin, profileTop, 4f, profileHeight), ForwardOrange);
            Ui.Label(new Rect(margin + 18f, profileTop, view.width - margin * 2f - 28f, profileHeight), profile, ForwardMuted, GameFont.Tiny);
            DrawFooter(view.height - FooterHeight, view.width, meta, ForwardPlate, ForwardMuted);
            EndPage();

            // Checkout bar along the bottom of the window.
            var bar = new Rect(viewport.x, viewport.yMax - checkoutHeight, viewport.width, checkoutHeight);
            Ui.Fill(bar, ForwardInk);
            Ui.Fill(new Rect(bar.x, bar.y, bar.width, 3f), ForwardOrange);
            var cart = new Rect(bar.x + margin, bar.y + 14f, 50f, 50f);
            Ui.Circle(cart, Ui.Rgb(0x34353A));
            Ui.Image(UiMath.Inset(cart, 13f), Ui.Cart, Color.white);
            if (order.LotCount > 0)
            {
                Ui.Circle(new Rect(cart.xMax - 18f, cart.y - 4f, 22f, 22f), ForwardOrange);
                Ui.Label(new Rect(cart.xMax - 18f, cart.y - 4f, 22f, 22f), order.LotCount.ToString(), Color.white, GameFont.Tiny, TextAnchor.MiddleCenter, wrap: false);
            }
            float buttonWidth = 220f;
            float destinationWidth = 270f;
            float sumX = cart.xMax + 18f;
            float sumWidth = bar.xMax - margin - buttonWidth - destinationWidth - 40f - sumX;
            List<VesenicaCatalogItem> chosen = order.Chosen.ToList();
            string contents = chosen.Count == 0 ? "HD_Shop_EmptyOrder".Translate().ToString()
                : string.Join(", ", chosen.Select(item => "HD_Shop_ItemRow".Translate(item.thing.LabelCap, item.lot * order.Count(item)).ToString()));
            Ui.Line(new Rect(sumX, bar.y + 12f, sumWidth, 24f), contents, Color.white);
            Ui.Line(new Rect(sumX, bar.y + 34f, sumWidth, 18f), "HD_Shop_Total".Translate(order.Goods, order.Fee, order.Total), Ui.Rgb(0xC9CCD1), GameFont.Tiny);
            DrawOrderNote(new Rect(sumX, bar.y + 51f, sumWidth, 18f), order, Ui.Rgb(0x9A9EA6), dark: true);
            DrawDestination(new Rect(bar.xMax - margin - buttonWidth - destinationWidth - 14f, bar.y + 19f, destinationWidth, 40f), order,
                Ui.Rgb(0x2B2C30), Color.white, Ui.Rgb(0x55575E), 4);
            DrawOrderButton(new Rect(bar.xMax - margin - buttonWidth, bar.y + 19f, buttonWidth, 40f), order, comp, ForwardOrange, Color.white, 4);
        }

        // ---- Halberd Aerospace: procurement catalogue, index / data sheet / requisition ---------------------------

        private static readonly Color HalberdNight = Ui.Rgb(0x0C131D);
        private static readonly Color HalberdPanel = Ui.Rgb(0x141F2D);
        private static readonly Color HalberdRaised = Ui.Rgb(0x1D2B3D);
        private static readonly Color HalberdLine = Ui.Rgb(0x2E4158);
        private static readonly Color HalberdInk = Ui.Rgb(0xE8EDF3);
        private static readonly Color HalberdMuted = Ui.Rgb(0x93A5B9);
        private static readonly Color HalberdRed = Ui.Rgb(0xD63A36);

        private void DrawHalberdPage(Rect viewport, CompTelegraphTable comp, PageMeta meta)
        {
            ShopOrder order = ReadOrder(TelegraphCompany.HalberdAerospace, comp);
            if (order == null || order.Items.Count == 0) return;
            Ui.Fill(viewport, HalberdNight);
            const float bannerHeight = 150f;
            const float margin = 24f;
            const float indexWidth = 262f;
            const float formWidth = 286f;

            var banner = new Rect(viewport.x, viewport.y, viewport.width, bannerHeight);
            Ui.Banner(banner, meta.Hero);
            Ui.Image(new Rect(banner.x + margin, banner.y + 22f, 58f, 58f), meta.Logo);
            Ui.Wordmark(banner.x + margin + 74f, banner.y + 26f, 50f, meta.Wordmark);
            Ui.Label(new Rect(banner.x + margin, banner.y + 98f, 420f, 24f), "HD_Intranet_Tag_Halberd".Translate(), HalberdInk);
            if (order.Pending != null) Ui.Line(new Rect(banner.x + margin, banner.y + 120f, 520f, 22f), order.Pending, Ui.Rgb(0xFFB347), GameFont.Tiny);
            else Ui.Line(new Rect(banner.x + margin, banner.y + 120f, 520f, 22f), TelegraphCompanies.ServiceKey(order.Company).Translate(), HalberdMuted, GameFont.Tiny);
            DrawTrustChip(new Rect(banner.xMax - margin - 124f, banner.yMax - 36f, 124f, 24f), order.Company, HalberdNight, HalberdInk);
            Ui.Fill(new Rect(banner.x, banner.yMax, banner.width, 3f), HalberdRed);

            float top = banner.yMax + 3f;
            float height = viewport.yMax - top;

            // Catalogue index.
            VesenicaCatalogItem selected = order.Items.FirstOrDefault(item => item.thing == halberdSelected) ?? order.Items[0];
            var index = new Rect(viewport.x, top, indexWidth, height);
            Ui.Fill(index, HalberdPanel);
            const float rowHeight = 64f;
            var indexView = new Rect(0f, 0f, index.width - 16f, Mathf.Max(index.height, order.Items.Count * rowHeight));
            halberdIndexScroll = Ui.BeginScroll(index, halberdIndexScroll, indexView);
            for (int i = 0; i < order.Items.Count; i++)
            {
                VesenicaCatalogItem item = order.Items[i];
                var row = new Rect(0f, i * rowHeight, index.width, rowHeight);
                bool open = item == selected;
                if (open || Ui.Over(row)) Ui.Fill(row, HalberdRaised);
                if (open) Ui.Fill(new Rect(row.x, row.y, 4f, row.height), HalberdRed);
                Ui.Fill(new Rect(row.x, row.yMax - 1f, row.width, 1f), HalberdLine);
                Widgets.ThingIcon(new Rect(row.x + 14f, row.y + 12f, 40f, 40f).ToGame(), item.thing);
                Ui.Line(new Rect(row.x + 66f, row.y + 9f, indexView.width - 74f, 24f), item.thing.LabelCap, open ? Color.white : HalberdInk);
                Ui.Line(new Rect(row.x + 66f, row.y + 32f, indexView.width - 110f, 20f), "HD_Intranet_Sthaler".Translate(order.Shop.LotPrice(item)), HalberdMuted, GameFont.Tiny);
                int count = order.Count(item);
                if (count > 0) Ui.Chip(new Rect(indexView.width - 42f, row.y + 33f, 36f, 18f), "×" + count, HalberdRed, Color.white);
                if (Widgets.ButtonInvisible(row.ToGame()))
                {
                    halberdSelected = item.thing;
                    halberdSheetScroll = Vector2.Zero;
                }
            }
            Widgets.EndScrollView();

            // Data sheet of the selected product.
            var sheet = new Rect(index.xMax + margin, top + 20f, viewport.width - indexWidth - formWidth - margin * 3f, height - 40f);
            var picture = new Rect(sheet.x, sheet.y, sheet.width, Mathf.Clamp(sheet.height * 0.46f, 150f, 250f));
            Ui.Fill(picture, Ui.Rgb(0xDCE3EA));
            for (float x = picture.x + 24f; x < picture.xMax; x += 24f) Ui.Fill(new Rect(x, picture.y, 1f, picture.height), Ui.Rgb(0xCCD6E0));
            for (float y = picture.y + 24f; y < picture.yMax; y += 24f) Ui.Fill(new Rect(picture.x, y, picture.width, 1f), Ui.Rgb(0xCCD6E0));
            DrawProduct(picture, selected, 14f);
            float controlsY = sheet.yMax - 44f;
            Ui.Line(new Rect(sheet.x, picture.yMax + 12f, sheet.width, 34f), selected.thing.LabelCap, HalberdInk, GameFont.Medium);
            string details = selected.thing.description + "\n\n" + ShopProfile(order);
            var textOuter = new Rect(sheet.x, picture.yMax + 52f, sheet.width, controlsY - picture.yMax - 64f);
            float textHeight = Ui.Height(details, sheet.width - 20f, GameFont.Tiny) + 6f;
            var textView = new Rect(0f, 0f, sheet.width - 16f, Mathf.Max(textOuter.height, textHeight));
            halberdSheetScroll = Ui.BeginScroll(textOuter, halberdSheetScroll, textView);
            Ui.Label(new Rect(0f, 0f, sheet.width - 20f, textHeight), details, HalberdMuted, GameFont.Tiny);
            Widgets.EndScrollView();
            Ui.Line(new Rect(sheet.x, controlsY, sheet.width - 190f, 40f), "HD_Shop_LotPrice".Translate(order.Shop.LotPrice(selected)), HalberdInk);
            DrawAddControl(new Rect(sheet.xMax - 180f, controlsY, 180f, 40f), order, selected, HalberdRed, Color.white, HalberdPanel, HalberdInk, 4);

            // Requisition form.
            var form = new Rect(viewport.xMax - formWidth - margin, top + 20f, formWidth, height - 40f);
            Ui.Card(form, HalberdPanel, HalberdLine, 4);
            Ui.Label(new Rect(form.x + 18f, form.y + 12f, form.width - 36f, 26f), "HD_Intranet_Halberd_Requisition".Translate(), HalberdInk);
            Ui.Fill(new Rect(form.x + 18f, form.y + 42f, 28f, 2f), HalberdRed);
            float foot = form.yMax - 210f;
            DrawOrderLines(new Rect(form.x + 18f, form.y + 54f, form.width - 26f, foot - form.y - 62f), order, HalberdInk, HalberdInk, HalberdLine);
            DrawDestination(new Rect(form.x + 16f, foot, form.width - 32f, 34f), order, HalberdRaised, HalberdInk, HalberdLine, 4);
            DrawTotals(new Rect(form.x + 18f, foot + 44f, form.width - 36f, 102f), order, HalberdInk, HalberdMuted, Color.white);
            DrawOrderButton(new Rect(form.x + 16f, form.yMax - 54f, form.width - 32f, 40f), order, comp, HalberdRed, Color.white, 4);
        }

        // ---- Loomwing: a showroom, one full-width scene per aircraft ------------------------------------------------

        private static readonly Color LoomDeep = Ui.Rgb(0x0B4F8A);
        private static readonly Color LoomBlue = Ui.Rgb(0x1C86C8);
        private static readonly Color LoomPale = Ui.Rgb(0xEAF5FC);
        private static readonly Color LoomInk = Ui.Rgb(0x16324A);
        private static readonly Color LoomMuted = Ui.Rgb(0x5B7488);
        private static readonly Color LoomLine = Ui.Rgb(0xCDE3F1);

        private void DrawLoomwingPage(Rect viewport, CompTelegraphTable comp, PageMeta meta)
        {
            ShopOrder order = ReadOrder(TelegraphCompany.Loomwing, comp);
            if (order == null) return;
            const float headerHeight = 60f;
            const float heroHeight = 250f;
            const float sceneHeight = 284f;
            const float orderHeight = 316f;
            const float margin = 56f;
            float orderTop = heroHeight + order.Items.Count * sceneHeight;

            var header = new Rect(viewport.x, viewport.y, viewport.width, headerHeight);
            Ui.Fill(header, Color.white);
            Ui.Image(new Rect(header.x + margin - 6f, header.y + 8f, 44f, 44f), meta.Logo);
            Ui.Wordmark(header.x + margin + 46f, header.y + 11f, 38f, meta.Wordmark);
            string orderLabel = "HD_Intranet_Loomwing_OrderLink".Translate(order.LotCount);
            float right = header.xMax - margin;
            float orderWidth = Ui.Width(orderLabel) + 36f;
            if (Ui.Button(new Rect(right - orderWidth, header.y + 13f, orderWidth, 34f), orderLabel, LoomBlue, Color.white, 16)) activeTab.ScrollTarget = orderTop;
            float linkX = right - orderWidth - 24f;
            for (int i = order.Items.Count - 1; i >= 0; i--)
            {
                string label = order.Items[i].thing.LabelCap;
                float linkWidth = Mathf.Min(200f, Ui.Width(label) + 4f);
                if (linkX - linkWidth < header.x + 330f) break;
                if (Ui.Link(new Rect(linkX - linkWidth, header.y, linkWidth, headerHeight), label, LoomInk)) activeTab.ScrollTarget = heroHeight + i * sceneHeight;
                linkX -= linkWidth + 26f;
            }

            var page = new Rect(viewport.x, header.yMax, viewport.width, viewport.height - headerHeight);
            Ui.Fill(page, Color.white);
            Rect view = BeginPage(page, orderTop + orderHeight + FooterHeight);
            Ui.Banner(new Rect(0f, 0f, view.width, heroHeight), meta.Hero);
            Ui.Label(new Rect(margin, 70f, 340f, 68f), "HD_Intranet_Loomwing_Headline".Translate(), LoomDeep, GameFont.Medium, TextAnchor.LowerLeft);
            Ui.Label(new Rect(margin, 142f, 320f, 24f), "HD_Intranet_Tag_Loomwing".Translate(), LoomBlue);
            DrawTrustChip(new Rect(margin, 176f, 124f, 24f), order.Company, Color.white, LoomDeep);

            for (int i = 0; i < order.Items.Count; i++)
            {
                VesenicaCatalogItem item = order.Items[i];
                var scene = new Rect(0f, heroHeight + i * sceneHeight, view.width, sceneHeight);
                bool pictureLeft = i % 2 == 0;
                if (!pictureLeft) Ui.Fill(scene, LoomPale);
                float half = (view.width - margin * 2f - 48f) * 0.5f;
                var picture = new Rect(pictureLeft ? margin : margin + half + 48f, scene.y + 26f, half, sceneHeight - 52f);
                Ui.Round(picture, pictureLeft ? LoomPale : Color.white, 16);
                DrawProduct(picture, item, 8f);
                float x = pictureLeft ? picture.xMax + 48f : margin;
                Ui.Line(new Rect(x, scene.y + 34f, half, 34f), item.thing.LabelCap, LoomDeep, GameFont.Medium);
                Ui.Label(new Rect(x, scene.y + 74f, half, 112f), item.thing.description, LoomMuted, GameFont.Tiny);
                Ui.Line(new Rect(x, scene.yMax - 72f, half - 190f, 38f), "HD_Intranet_Sthaler".Translate(order.Shop.LotPrice(item)), LoomInk, GameFont.Medium);
                DrawAddControl(new Rect(x + half - 180f, scene.yMax - 72f, 180f, 38f), order, item, LoomDeep, Color.white, Color.white, LoomDeep, 16);
            }

            // Order desk at the foot of the page.
            var desk = new Rect(0f, orderTop, view.width, orderHeight);
            Ui.Fill(desk, LoomDeep);
            Ui.Label(new Rect(margin, desk.y + 26f, 420f, 34f), "HD_Intranet_Loomwing_OrderTitle".Translate(), Color.white, GameFont.Medium);
            float textColumn = (view.width - margin * 2f) * 0.42f;
            Ui.Label(new Rect(margin, desk.y + 68f, textColumn, 180f), ShopProfile(order), Ui.Rgb(0xBFDDF1), GameFont.Tiny);
            DrawPendingStrip(new Rect(margin, desk.yMax - 58f, textColumn, 38f), order, Ui.Rgb(0xFFE9BF), Ui.Rgb(0x7A4B00));
            var ticket = new Rect(margin + textColumn + 40f, desk.y + 24f, view.width - margin * 2f - textColumn - 40f, orderHeight - 48f);
            Ui.Round(ticket, Color.white, 12);
            float column = (ticket.width - 60f) * 0.5f;
            DrawOrderLines(new Rect(ticket.x + 20f, ticket.y + 18f, column, ticket.height - 36f), order, LoomInk, LoomDeep, LoomLine);
            Ui.Fill(new Rect(ticket.x + 30f + column, ticket.y + 18f, 1f, ticket.height - 36f), LoomLine);
            float ticketX = ticket.x + 42f + column;
            float ticketWidth = ticket.xMax - 20f - ticketX;
            DrawDestination(new Rect(ticketX, ticket.y + 18f, ticketWidth, 36f), order, LoomPale, LoomInk, LoomLine, 8);
            DrawTotals(new Rect(ticketX, ticket.y + 70f, ticketWidth, 102f), order, LoomInk, LoomMuted, LoomDeep);
            DrawOrderButton(new Rect(ticketX, ticket.yMax - 58f, ticketWidth, 40f), order, comp, LoomBlue, Color.white, 16);
            DrawFooter(view.height - FooterHeight, view.width, meta, Ui.Rgb(0x083A66), Ui.Rgb(0xBFDDF1));
            EndPage();
        }
    }
}
