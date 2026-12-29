using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Waylith.Math;
using Rect = Waylith.Math.Rect;

namespace Helodrace
{
    // Service pages of the Vesenica intranet companies. Vanguard uses the forward base desk in
    // Dialog_TelegraphTable; GridCore Energy and the catalog shops (Forward Dynamics, Halberd Aerospace, Loomwing)
    // are drawn here.
    public partial class Dialog_TelegraphTable
    {
        private const float VesenicaRowHeight = 24f;
        private const float VesenicaButtonHeight = 36f;
        private const float ShopRowHeight = 30f;
        private readonly Dictionary<TelegraphCompany, Dictionary<ThingDef, int>> shopLots = new Dictionary<TelegraphCompany, Dictionary<ThingDef, int>>();
        private readonly Dictionary<TelegraphCompany, Map> shopDestinations = new Dictionary<TelegraphCompany, Map>();

        private static float CompanyPageHeight(TelegraphCompany company)
        {
            if (company == TelegraphCompany.GridCoreEnergy) return 340f;
            if (company is TelegraphCompany.CentralHardwareSupply or TelegraphCompany.WhitmoreArms or TelegraphCompany.ContinentalPetroleum) return 335f;
            VesenicaShopTerms shop = VesenicaCompanyTermsDef.Terms.Shop(company);
            return shop != null ? 250f + shop.catalog.Count * ShopRowHeight : 240f;
        }

        private bool DrawVesenicaCompanyPage(Rect rect, CompTelegraphTable comp)
        {
            if (SelectedCompany == TelegraphCompany.GridCoreEnergy)
            {
                DrawGridCorePage(rect, comp);
                return true;
            }

            if (VesenicaCompanyTermsDef.Terms.Shop(SelectedCompany) != null)
            {
                DrawShopPage(rect, comp, SelectedCompany);
                return true;
            }

            return false;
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

        // Catalog page of a shop company: lots per item, destination, total and order button.
        private void DrawShopPage(Rect rect, CompTelegraphTable comp, TelegraphCompany company)
        {
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            VesenicaShopTerms shop = VesenicaCompanyTermsDef.Terms.Shop(company);
            if (companies == null || shop == null) return;
            if (!shopLots.TryGetValue(company, out Dictionary<ThingDef, int> lots))
            {
                lots = new Dictionary<ThingDef, int>();
                shopLots[company] = lots;
            }

            string profile = TelegraphCompanies.DescriptionKey(company).Translate(shop.baseFee, shop.feePerTile.ToString("0.##"),
                shop.range.ToString("0"), shop.leadTicks.ToStringTicksToPeriod());
            float profileHeight = Text.CalcHeight(profile, rect.width);
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, profileHeight).ToGame(), profile);
            float y = rect.y + profileHeight + 4f;
            VesenicaDelivery pending = companies.PendingOrder(company);
            if (pending != null)
            {
                Map pendingMap = Find.Maps.FirstOrDefault(m => m.uniqueID == pending.mapId);
                VesenicaLine(rect, ref y, "HD_Shop_Pending".Translate(
                    System.Math.Max(0, pending.arrivalTick - Find.TickManager.TicksGame).ToStringTicksToPeriod(),
                    pendingMap?.Parent?.LabelCap ?? "?"));
            }
            else
            {
                VesenicaLine(rect, ref y, "HD_Company_Ready".Translate());
            }

            y += 4f;
            foreach (VesenicaCatalogItem item in shop.catalog)
            {
                if (item.thing == null) continue;
                Rect row = new Rect(rect.x, y, rect.width, ShopRowHeight - 4f);
                Widgets.DrawHighlightIfMouseover(row.ToGame());
                lots.TryGetValue(item.thing, out int count);
                Widgets.Label(new Rect(row.x + 6f, row.y, row.width * 0.5f, row.height).ToGame(),
                    "HD_Shop_ItemRow".Translate(item.thing.LabelCap, item.lot));
                Widgets.Label(new Rect(row.x + row.width * 0.5f, row.y, row.width * 0.25f, row.height).ToGame(),
                    "HD_Shop_LotPrice".Translate(shop.LotPrice(item)));
                Rect minus = new Rect(row.xMax - 116f, row.y, 32f, row.height);
                Rect countRect = new Rect(row.xMax - 80f, row.y, 44f, row.height);
                Rect plus = new Rect(row.xMax - 32f, row.y, 32f, row.height);
                Widgets.Label(countRect.ToGame(), count.ToString());
                if (Widgets.ButtonText(minus.ToGame(), "-") && count > 0) lots[item.thing] = count - 1;
                if (Widgets.ButtonText(plus.ToGame(), "+") && count < shop.maxLots) lots[item.thing] = count + 1;
                TooltipHandler.TipRegion(row.ToGame(), item.thing.description);
                y += ShopRowHeight;
            }

            List<Map> destinations = GameComponent_VesenicaCompanies.ShopDestinations(company).ToList();
            shopDestinations.TryGetValue(company, out Map chosen);
            if (chosen == null || !destinations.Contains(chosen))
            {
                chosen = destinations.Contains(telegraphTable.Map) ? telegraphTable.Map : destinations.FirstOrDefault();
                shopDestinations[company] = chosen;
            }

            float? distance = GameComponent_VesenicaCompanies.SettlementDistance(chosen);
            int goods = GameComponent_VesenicaCompanies.GoodsCost(company, lots);
            int fee = chosen == null ? 0 : shop.DeliveryFee(distance ?? 0f);

            y += 6f;
            Rect destinationRect = new Rect(rect.x, y, rect.width, 30f);
            string destinationLabel = chosen == null ? "HD_Shop_NoDestination".Translate().ToString()
                : "HD_Shop_Destination".Translate(chosen.Parent.LabelCap, (distance ?? 0f).ToString("0")).ToString();
            if (Widgets.ButtonText(destinationRect.ToGame(), destinationLabel) && destinations.Count > 0)
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                foreach (Map map in destinations)
                {
                    Map target = map;
                    float mapDistance = GameComponent_VesenicaCompanies.SettlementDistance(map) ?? 0f;
                    options.Add(new FloatMenuOption("HD_Shop_DestinationOption".Translate(map.Parent.LabelCap, mapDistance.ToString("0"),
                        shop.DeliveryFee(mapDistance)), () => shopDestinations[company] = target));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            y += 36f;
            VesenicaLine(rect, ref y, "HD_Shop_Total".Translate(goods, fee, goods + fee));

            y += 6f;
            Rect orderRect = new Rect(rect.x, y, rect.width, VesenicaButtonHeight);
            string failure = companies.OrderFailure(company, comp, lots, chosen);
            Map destination = chosen;
            string confirmKey = shop.landingSpots ? "HD_Shop_OrderConfirmLanding" : "HD_Shop_OrderConfirm";
            DrawCompanyButton(orderRect, "HD_Shop_PlaceOrder".Translate(goods + fee), failure == null,
                () => Find.WindowStack.Add(new Dialog_MessageBox(confirmKey.Translate(goods + fee, destination.Parent.LabelCap,
                        shop.leadTicks.ToStringTicksToPeriod(), TelegraphCompanies.Name(company)), "Confirm".Translate(), () =>
                    {
                        Dictionary<ThingDef, int> order = new Dictionary<ThingDef, int>(lots);
                        if (shop.landingSpots)
                        {
                            BeginLandingSpots(company, comp, order, lots, destination);
                            return;
                        }

                        if (companies.TryOrder(company, operatorPawn, comp, order, destination, out string reason))
                            lots.Clear();
                        else if (reason != null)
                            Messages.Message(reason, MessageTypeDefOf.RejectInput);
                    }, "CancelButton".Translate(), null)));
            if (failure != null) TooltipHandler.TipRegion(orderRect.ToGame(), failure);
        }

        // Aircraft orders: closes the terminal, shows the destination map and has the player mark where each aircraft
        // lands; the order is paid and placed when the last spot is marked.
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
                if (companies != null && companies.TryOrder(company, negotiator, comp, order, destination, out reason, landings))
                    lots.Clear();
                else if (reason != null)
                    Messages.Message(reason, MessageTypeDefOf.RejectInput);
            }));
        }

        private static void VesenicaLine(Rect rect, ref float y, string text)
        {
            Widgets.Label(new Rect(rect.x, y, rect.width, VesenicaRowHeight).ToGame(), text);
            y += VesenicaRowHeight;
        }
    }
}
