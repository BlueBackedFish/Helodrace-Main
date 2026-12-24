using System.Collections.Generic;
using System.Linq;
using Helodrace.Airdrop;
using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>Terms of the Vesenica intranet companies. Every value is a default the user can tune
    /// (Docs/Vesenica_Intranet.md). The port's output is the port ThingDef's power comp.</summary>
    public sealed class VesenicaCompanyTermsDef : Def
    {
        public const string DefName = "HD_VesenicaCompanyTerms";

        // GridCore Energy
        public ThingDef gridCorePort;
        public int gridCorePortFee = 150;
        public int gridCoreMaxPorts = 4;
        public int gridCoreBillingTicks = 420000;
        public float gridCorePayPerKWh = 0.15f;
        public int gridCoreCapWeeklyFee = 60;
        public float gridCoreCapKWh = 500f;
        public int gridCoreDeliveryTicks = 30000;

        // Catalog shops: goods paid on order and flown to a colony map by a company aircraft.
        public VesenicaShopTerms forwardDynamics = new VesenicaShopTerms();
        public VesenicaShopTerms halberd = new VesenicaShopTerms();
        public VesenicaShopTerms loomwing = new VesenicaShopTerms();
        public VesenicaShopTerms harvestMart = new VesenicaShopTerms();

        /// <summary>The catalog terms of a shop company, or null for a company that sells no catalog.</summary>
        public VesenicaShopTerms Shop(TelegraphCompany company)
        {
            switch (company)
            {
                case TelegraphCompany.ForwardDynamics: return forwardDynamics;
                case TelegraphCompany.HalberdAerospace: return halberd;
                case TelegraphCompany.Loomwing: return loomwing;
                case TelegraphCompany.HarvestMart: return harvestMart;
                default: return null;
            }
        }

        private static VesenicaCompanyTermsDef cached;
        public static VesenicaCompanyTermsDef Terms => cached ??= DefDatabase<VesenicaCompanyTermsDef>.GetNamed(DefName);

        public float GridCorePortWatts => -(gridCorePort?.GetCompProperties<CompProperties_Power>()?.PowerConsumption ?? 0f);
    }

    /// <summary>Catalog and delivery terms of one Vesenica shop company. Prices are Sthaler (HD_Money).</summary>
    public sealed class VesenicaShopTerms
    {
        public List<VesenicaCatalogItem> catalog = new List<VesenicaCatalogItem>();
        public float markup = 1.3f;
        public int maxLots = 10;
        public int baseFee = 20;
        public float feePerTile = 0.5f;
        public float range = 200f;
        public int leadTicks = 60000;
        /// <summary>The catalog is aircraft: each one ordered flies in and lands where the player marked it when ordering.</summary>
        public bool landingSpots;

        /// <summary>Price of one lot in Sthaler: the item's fixed price, or market value (default stuff) x lot x markup,
        /// rounded up.</summary>
        public int LotPrice(VesenicaCatalogItem item)
        {
            if (item?.thing == null) return 0;
            if (item.price > 0) return item.price;
            float value = item.thing.GetStatValueAbstract(StatDefOf.MarketValue, GenStuff.DefaultStuffFor(item.thing));
            return System.Math.Max(1, (int)System.Math.Ceiling(value * item.lot * markup / HelodForwardBaseServiceUtility.SthalerSilverValue));
        }

        public int DeliveryFee(float distance) => baseFee + (int)System.Math.Ceiling(System.Math.Max(0f, distance) * feePerTile);
    }

    public sealed class VesenicaCatalogItem
    {
        public ThingDef thing;
        public int lot = 1;
        /// <summary>Fixed Sthaler price of one lot; 0 prices it from market value and the shop's markup.</summary>
        public int price;
    }

    public enum GridCorePlan
    {
        None,
        PayAsYouGo,
        WeeklyCap
    }

    /// <summary>Colony-wide state of the Vesenica companies: the GridCore power contract and the deliveries
    /// that are still on their way.</summary>
    public sealed class GameComponent_VesenicaCompanies : GameComponent
    {
        private const int CheckInterval = 250;

        private GridCorePlan gridCorePlan;
        private GridCorePlan gridCoreNextPlan;
        private int gridCorePeriodStartTick = -1;
        private float gridCorePeriodUsageWh;
        private int gridCoreOutstanding;
        private bool gridCoreSuspended;
        private int gridCorePortsDelivered;
        private List<VesenicaDelivery> deliveries = new List<VesenicaDelivery>();
        private List<VesenicaIntranetEmail> intranetEmails = new List<VesenicaIntranetEmail>();
        private int nextEmailId = 1;
        private bool welcomeEmailsSeeded;

        public GameComponent_VesenicaCompanies(Game game)
        {
        }

        public static GameComponent_VesenicaCompanies Instance => Current.Game?.GetComponent<GameComponent_VesenicaCompanies>();
        private static VesenicaCompanyTermsDef Terms => VesenicaCompanyTermsDef.Terms;

        // ---- Intranet WebMail ----------------------------------------------------------------------------------

        public IReadOnlyList<VesenicaIntranetEmail> IntranetEmails => intranetEmails;
        public IReadOnlyList<VesenicaDelivery> ActiveDeliveries => deliveries;
        public int UnreadEmailCount => intranetEmails.Count(e => !e.read);

        public void EnsureWelcomeEmails()
        {
            if (welcomeEmailsSeeded) return;
            welcomeEmailsSeeded = true;
            if (intranetEmails.Count > 0) return;

            string colony = Find.FactionManager?.OfPlayer?.Name ?? "Colony";
            AddIntranetEmail(
                "notice@provnet.ves",
                "HD_Intranet_Mail_AdminName".Translate(),
                "HD_Intranet_Mail_DirectorySubject".Translate(),
                "HD_Intranet_Mail_DirectoryBody".Translate(colony),
                TelegraphCompany.VanguardExpeditionary);
            AddIntranetEmail(
                "notice@provnet.ves",
                "HD_Intranet_Mail_AdminName".Translate(),
                "HD_Intranet_Mail_WelcomeSubject".Translate(),
                "HD_Intranet_Mail_WelcomeBody".Translate(colony),
                null);
        }

        public void AddIntranetEmail(string senderAddress, string senderName, string subject, string body,
            TelegraphCompany? linkedCompany = null, VesenicaEmailCategory category = VesenicaEmailCategory.General, string questTag = null)
        {
            var email = new VesenicaIntranetEmail
            {
                id = nextEmailId++,
                senderAddress = senderAddress ?? "notice@provnet.ves",
                senderName = senderName ?? "ProvNet Telecom",
                subject = subject ?? string.Empty,
                body = body ?? string.Empty,
                sentTick = Find.TickManager?.TicksGame ?? 0,
                read = false,
                hasCompanyLink = linkedCompany.HasValue,
                linkedCompany = linkedCompany ?? TelegraphCompany.VanguardExpeditionary,
                category = category,
                questTag = questTag
            };
            intranetEmails.Insert(0, email);
            const int maxEmails = 50;
            if (intranetEmails.Count > maxEmails)
            {
                intranetEmails.RemoveRange(maxEmails, intranetEmails.Count - maxEmails);
            }
        }

        public void MarkAllEmailsRead()
        {
            for (int i = 0; i < intranetEmails.Count; i++)
            {
                intranetEmails[i].read = true;
            }
        }

        public void DeleteEmail(int id)
        {
            intranetEmails.RemoveAll(e => e.id == id);
        }

        private static string SenderAddressFor(TelegraphCompany company)
        {
            switch (company)
            {
                case TelegraphCompany.GridCoreEnergy: return "billing@gridcore.ves";
                case TelegraphCompany.ForwardDynamics: return "orders@forward-dynamics.ves";
                case TelegraphCompany.HalberdAerospace: return "dispatch@halberd.ves";
                case TelegraphCompany.Loomwing: return "ferry@loomwing.ves";
                case TelegraphCompany.HarvestMart: return "orders@harvestmart.ves";
                case TelegraphCompany.VanguardExpeditionary: return "ops@vanguard.ves";
                default: return "notice@provnet.ves";
            }
        }

        // ---- GridCore Energy ----------------------------------------------------------------------------------

        public GridCorePlan GridCorePlan => gridCorePlan;
        public GridCorePlan GridCoreNextPlan => gridCoreNextPlan;
        public bool GridCoreSuspended => gridCoreSuspended;
        public int GridCoreOutstanding => gridCoreOutstanding;
        public int GridCorePortsDelivered => gridCorePortsDelivered;
        public float GridCorePeriodUsageKWh => gridCorePeriodUsageWh / 1000f;
        public int GridCoreTicksToBilling => gridCorePlan == GridCorePlan.None ? 0
            : System.Math.Max(0, gridCorePeriodStartTick + Terms.gridCoreBillingTicks - Find.TickManager.TicksGame);
        public bool GridCoreCapReached => gridCorePlan == GridCorePlan.WeeklyCap && GridCorePeriodUsageKWh >= Terms.gridCoreCapKWh;
        public int GridCorePortsInTransit => deliveries.Where(d => d.gridCorePorts > 0).Sum(d => d.gridCorePorts);

        /// <summary>Why the ports deliver no power right now, or null when they do.</summary>
        public string GridCoreSupplyFailure
        {
            get
            {
                if (gridCorePlan == GridCorePlan.None) return "HD_GridCore_Port_NoContract".Translate();
                if (gridCoreSuspended) return "HD_GridCore_Port_Suspended".Translate(gridCoreOutstanding);
                Faction high = GameComponent_HighContact.HighFaction;
                if (high == null || high.HostileTo(Faction.OfPlayer)) return "HD_GridCore_Port_Hostile".Translate();
                if (GridCoreCapReached) return "HD_GridCore_Port_CapReached".Translate(Terms.gridCoreCapKWh.ToString("0"));
                return null;
            }
        }

        public void RecordGridCoreUsage(float wattHours)
        {
            if (gridCorePlan != GridCorePlan.None && wattHours > 0f) gridCorePeriodUsageWh += wattHours;
        }

        public float GridCoreBillEstimate => gridCorePlan == GridCorePlan.PayAsYouGo
            ? GridCorePeriodUsageKWh * Terms.gridCorePayPerKWh
            : gridCorePlan == GridCorePlan.WeeklyCap ? Terms.gridCoreCapWeeklyFee : 0f;

        public string GridCoreSignFailure(CompTelegraphTable terminal)
        {
            if (Economy.GameComponent_CompanyRelations.Current?.IsUnlocked(TelegraphCompany.GridCoreEnergy) != true)
                return "HD_Company_Locked".Translate(TelegraphCompanies.Name(TelegraphCompany.GridCoreEnergy));
            string failure = terminal?.TransmissionFailure(terminal.HighProvider);
            if (failure != null) return failure;
            if (gridCorePlan != GridCorePlan.None) return "HD_GridCore_AlreadySigned".Translate();
            return null;
        }

        public string GridCorePortFailure(CompTelegraphTable terminal)
        {
            string failure = terminal?.TransmissionFailure(terminal.HighProvider);
            if (failure != null) return failure;
            if (gridCorePlan == GridCorePlan.None) return "HD_GridCore_Port_NoContract".Translate();
            if (gridCoreSuspended) return "HD_GridCore_Port_Suspended".Translate(gridCoreOutstanding);
            if (gridCorePortsDelivered + GridCorePortsInTransit >= Terms.gridCoreMaxPorts)
                return "HD_GridCore_PortLimit".Translate(Terms.gridCoreMaxPorts);
            return null;
        }

        /// <summary>Signs a contract on the given plan. The fee is the first port, which is delivered by air.</summary>
        public bool TrySignGridCore(Pawn negotiator, CompTelegraphTable terminal, GridCorePlan plan, out string reason)
        {
            reason = GridCoreSignFailure(terminal);
            if (reason != null || plan == GridCorePlan.None) return false;
            if (!terminal.Network.TryPay(negotiator, Terms.gridCorePortFee, out reason)) return false;
            gridCorePlan = plan;
            gridCoreNextPlan = plan;
            gridCorePeriodStartTick = Find.TickManager.TicksGame;
            gridCorePeriodUsageWh = 0f;
            gridCoreSuspended = false;
            gridCoreOutstanding = 0;
            RecordPayment(Terms.gridCorePortFee);
            Economy.GameComponent_CompanyRelations.Current?.RecordPaymentTrust(TelegraphCompany.GridCoreEnergy, Terms.gridCorePortFee);
            terminal.TryTransmit();
            ScheduleGridCorePort(terminal.parent.Map);
            string planText = PlanLabel(plan);
            string etaText = Terms.gridCoreDeliveryTicks.ToStringTicksToPeriod();
            Messages.Message("HD_GridCore_Signed".Translate(planText, etaText),
                terminal.parent, MessageTypeDefOf.PositiveEvent);
            AddIntranetEmail(
                "billing@gridcore.ves",
                TelegraphCompanies.Name(TelegraphCompany.GridCoreEnergy),
                "HD_Intranet_Mail_GridCoreSignedSubject".Translate(planText),
                "HD_Intranet_Mail_GridCoreSignedBody".Translate(planText, Terms.gridCorePortFee, etaText),
                TelegraphCompany.GridCoreEnergy,
                VesenicaEmailCategory.Billing);
            return true;
        }

        public bool TryOrderGridCorePort(Pawn negotiator, CompTelegraphTable terminal, out string reason)
        {
            reason = GridCorePortFailure(terminal);
            if (reason != null) return false;
            if (!terminal.Network.TryPay(negotiator, Terms.gridCorePortFee, out reason)) return false;
            RecordPayment(Terms.gridCorePortFee);
            Economy.GameComponent_CompanyRelations.Current?.RecordPaymentTrust(TelegraphCompany.GridCoreEnergy, Terms.gridCorePortFee);
            terminal.TryTransmit();
            ScheduleGridCorePort(terminal.parent.Map);
            string etaText = Terms.gridCoreDeliveryTicks.ToStringTicksToPeriod();
            Messages.Message("HD_GridCore_PortOrdered".Translate(etaText), terminal.parent,
                MessageTypeDefOf.PositiveEvent);
            AddIntranetEmail(
                "billing@gridcore.ves",
                TelegraphCompanies.Name(TelegraphCompany.GridCoreEnergy),
                "HD_Intranet_Mail_GridCorePortSubject".Translate(),
                "HD_Intranet_Mail_GridCorePortBody".Translate(Terms.gridCorePortFee, etaText),
                TelegraphCompany.GridCoreEnergy,
                VesenicaEmailCategory.Billing);
            return true;
        }

        /// <summary>The plan the contract switches to at the next billing. None cancels the contract then.</summary>
        public void SetGridCoreNextPlan(GridCorePlan plan)
        {
            if (gridCorePlan == GridCorePlan.None) return;
            gridCoreNextPlan = plan;
        }

        public bool TryPayGridCoreOutstanding(Pawn negotiator, CompTelegraphTable terminal, out string reason)
        {
            reason = terminal?.TransmissionFailure(terminal.HighProvider);
            if (reason != null || gridCoreOutstanding <= 0) return false;
            if (!terminal.Network.TryPay(negotiator, gridCoreOutstanding, out reason)) return false;
            int paid = gridCoreOutstanding;
            RecordPayment(paid);
            Economy.GameComponent_CompanyRelations.Current?.RecordPaymentTrust(TelegraphCompany.GridCoreEnergy, paid);
            Messages.Message("HD_GridCore_OutstandingPaid".Translate(paid), terminal.parent, MessageTypeDefOf.PositiveEvent);
            AddIntranetEmail(
                "billing@gridcore.ves",
                TelegraphCompanies.Name(TelegraphCompany.GridCoreEnergy),
                "HD_Intranet_Mail_GridCorePaidSubject".Translate(),
                "HD_Intranet_Mail_GridCorePaidBody".Translate(paid),
                TelegraphCompany.GridCoreEnergy,
                VesenicaEmailCategory.Billing);
            gridCoreOutstanding = 0;
            gridCoreSuspended = false;
            return true;
        }

        private void ScheduleGridCorePort(Map map)
        {
            deliveries.Add(new VesenicaDelivery
            {
                company = TelegraphCompany.GridCoreEnergy,
                mapId = map?.uniqueID ?? -1,
                arrivalTick = Find.TickManager.TicksGame + Terms.gridCoreDeliveryTicks,
                gridCorePorts = 1
            });
        }

        // Bills the finished week from the colony's home maps. A failed bill suspends supply until it is paid.
        public void BillGridCore()
        {
            if (gridCorePlan == GridCorePlan.None) return;
            Faction high = GameComponent_HighContact.HighFaction;
            int bill = gridCoreSuspended ? 0 : (int)System.Math.Ceiling(GridCoreBillEstimate);
            float usageKwh = GridCorePeriodUsageKWh;
            gridCorePeriodStartTick = Find.TickManager.TicksGame;
            gridCorePeriodUsageWh = 0f;
            if (bill > 0)
            {
                if (TryCollect(bill))
                {
                    RecordPayment(bill);
                    Economy.GameComponent_CompanyRelations.Current?.RecordPaymentTrust(TelegraphCompany.GridCoreEnergy, bill);
                    Messages.Message("HD_GridCore_Billed".Translate(bill), MessageTypeDefOf.NeutralEvent, false);
                    AddIntranetEmail(
                        "billing@gridcore.ves",
                        TelegraphCompanies.Name(TelegraphCompany.GridCoreEnergy),
                        "HD_Intranet_Mail_GridCoreBilledSubject".Translate(bill),
                        "HD_Intranet_Mail_GridCoreBilledBody".Translate(PlanLabel(gridCorePlan), usageKwh.ToString("0.0"), bill),
                        TelegraphCompany.GridCoreEnergy,
                        VesenicaEmailCategory.Billing);
                }
                else
                {
                    gridCoreOutstanding += bill;
                    gridCoreSuspended = true;
                    Economy.GameComponent_CompanyRelations.Current?.AdjustActivityTrust(TelegraphCompany.GridCoreEnergy, Economy.CompanyTrustRules.GridCoreOverduePenalty);
                    Messages.Message("HD_GridCore_BillFailed".Translate(bill), MessageTypeDefOf.NegativeEvent, false);
                    AddIntranetEmail(
                        "billing@gridcore.ves",
                        TelegraphCompanies.Name(TelegraphCompany.GridCoreEnergy),
                        "HD_Intranet_Mail_GridCoreOverdueSubject".Translate(gridCoreOutstanding),
                        "HD_Intranet_Mail_GridCoreOverdueBody".Translate(bill, gridCoreOutstanding),
                        TelegraphCompany.GridCoreEnergy,
                        VesenicaEmailCategory.Billing);
                }
            }

            if (high == null || high.HostileTo(Faction.OfPlayer))
            {
                gridCoreNextPlan = GridCorePlan.None;
            }

            if (gridCoreNextPlan != gridCorePlan)
            {
                gridCorePlan = gridCoreNextPlan;
                Messages.Message(gridCorePlan == GridCorePlan.None ? "HD_GridCore_Ended".Translate().ToString()
                    : "HD_GridCore_PlanChanged".Translate(PlanLabel(gridCorePlan)).ToString(), MessageTypeDefOf.NeutralEvent, false);
            }
        }

        public static string PlanLabel(GridCorePlan plan) => ("HD_GridCore_Plan_" + plan).Translate();

        // ---- Catalog shops (Forward Dynamics, Halberd Aerospace, Loomwing) -------------------------------------

        public VesenicaDelivery PendingOrder(TelegraphCompany company)
            => deliveries.FirstOrDefault(d => d.company == company && (!d.items.NullOrEmpty() || !d.landings.NullOrEmpty()));

        /// <summary>Distance from the map to the nearest Vesenica settlement, or null when there is none.</summary>
        public static float? SettlementDistance(Map map)
        {
            Faction high = GameComponent_HighContact.HighFaction;
            if (map == null || high == null || Find.WorldObjects?.Settlements == null) return null;
            float? best = null;
            foreach (RimWorld.Planet.Settlement settlement in Find.WorldObjects.Settlements)
            {
                if (settlement.Faction != high || settlement.Destroyed) continue;
                float distance = Find.WorldGrid.ApproxDistanceInTiles(map.Tile, settlement.Tile);
                if (best == null || distance < best) best = distance;
            }
            return best;
        }

        /// <summary>Colony maps the shop can deliver to: player homes and maps with free colonists,
        /// within its range of a Vesenica settlement.</summary>
        public static IEnumerable<Map> ShopDestinations(TelegraphCompany company)
        {
            VesenicaShopTerms shop = Terms.Shop(company);
            if (shop == null) return Enumerable.Empty<Map>();
            return Find.Maps.Where(m => (m.IsPlayerHome || m.mapPawns.FreeColonistsSpawnedCount > 0)
                && SettlementDistance(m) is float d && d <= shop.range);
        }

        public string OrderFailure(TelegraphCompany company, CompTelegraphTable terminal, IReadOnlyDictionary<ThingDef, int> lots, Map destination)
        {
            VesenicaShopTerms shop = Terms.Shop(company);
            if (shop == null) return "HD_Company_Service_Unavailable".Translate();
            if (Economy.GameComponent_CompanyRelations.Current?.IsUnlocked(company) != true)
                return "HD_Company_Locked".Translate(TelegraphCompanies.Name(company));
            string failure = terminal?.TransmissionFailure(terminal.HighProvider);
            if (failure != null) return failure;
            if (PendingOrder(company) != null) return "HD_Shop_OrderPending".Translate();
            if (lots == null || lots.Values.Sum() <= 0) return "HD_Shop_EmptyOrder".Translate();
            if (destination == null) return "HD_Shop_NoDestination".Translate();
            float? distance = SettlementDistance(destination);
            if (distance == null || distance > shop.range)
                return "HD_Shop_OutOfRange".Translate(shop.range.ToString("0"));
            return null;
        }

        public static int GoodsCost(TelegraphCompany company, IReadOnlyDictionary<ThingDef, int> lots)
        {
            VesenicaShopTerms shop = Terms.Shop(company);
            if (shop == null || lots == null) return 0;
            return shop.catalog.Where(i => i.thing != null && lots.ContainsKey(i.thing)).Sum(i => shop.LotPrice(i) * lots[i.thing]);
        }

        /// <summary>The aircraft an order brings, one entry per aircraft, in catalog order: each needs its landing spot.</summary>
        public static List<ThingDef> OrderedAircraft(TelegraphCompany company, IReadOnlyDictionary<ThingDef, int> lots)
        {
            List<ThingDef> aircraft = new List<ThingDef>();
            VesenicaShopTerms shop = Terms.Shop(company);
            if (shop == null || !shop.landingSpots || lots == null) return aircraft;
            foreach (VesenicaCatalogItem item in shop.catalog)
                if (item.thing != null && lots.TryGetValue(item.thing, out int count))
                    for (int i = 0; i < item.lot * count; i++) aircraft.Add(item.thing);
            return aircraft;
        }

        public bool TryOrder(TelegraphCompany company, Pawn negotiator, CompTelegraphTable terminal, IReadOnlyDictionary<ThingDef, int> lots,
            Map destination, out string reason, IReadOnlyList<VesenicaLanding> landings = null)
        {
            reason = OrderFailure(company, terminal, lots, destination);
            if (reason != null) return false;
            VesenicaShopTerms shop = Terms.Shop(company);
            if (shop.landingSpots)
            {
                List<ThingDef> aircraft = OrderedAircraft(company, lots);
                if (landings == null || landings.Count != aircraft.Count || landings.Where((l, i) => l?.def != aircraft[i]).Any())
                {
                    reason = "HD_Shop_LandingCancelled".Translate();
                    return false;
                }
            }

            int total = GoodsCost(company, lots) + shop.DeliveryFee(SettlementDistance(destination) ?? 0f);
            if (!terminal.Network.TryPay(negotiator, total, out reason)) return false;
            RecordPayment(total);
            Economy.GameComponent_CompanyRelations.Current?.RecordPaymentTrust(company, total);
            terminal.TryTransmit();
            VesenicaDelivery delivery = new VesenicaDelivery
            {
                company = company,
                mapId = destination.uniqueID,
                arrivalTick = Find.TickManager.TicksGame + shop.leadTicks
            };
            if (shop.landingSpots)
            {
                delivery.landings.AddRange(landings.Select(l => new VesenicaLanding { def = l.def, cell = l.cell, rotation = l.rotation }));
            }
            else
            {
                foreach (VesenicaCatalogItem item in shop.catalog)
                    if (item.thing != null && lots.TryGetValue(item.thing, out int count) && count > 0)
                        delivery.items.Add(new ThingDefCountClass(item.thing, item.lot * count));
            }

            deliveries.Add(delivery);
            string companyName = TelegraphCompanies.Name(company);
            string destName = destination.Parent.LabelCap;
            string leadText = shop.leadTicks.ToStringTicksToPeriod();
            Messages.Message("HD_Shop_Ordered".Translate(companyName, total, destName, leadText), terminal.parent, MessageTypeDefOf.PositiveEvent);
            string manifest = shop.landingSpots
                ? string.Join("\n", delivery.landings.GroupBy(l => l.def).Select(g => " - " + g.Key.LabelCap + " x" + g.Count()))
                : string.Join("\n", delivery.items.Select(i => " - " + i.thingDef.LabelCap + " x" + i.count));
            AddIntranetEmail(
                SenderAddressFor(company),
                companyName,
                "HD_Intranet_Mail_ShopOrderSubject".Translate(companyName),
                "HD_Intranet_Mail_ShopOrderBody".Translate(companyName, total, destName, leadText, manifest),
                company,
                VesenicaEmailCategory.Order);
            return true;
        }

        private static IEnumerable<Thing> MakeGoods(ThingDefCountClass entry)
        {
            int count = entry.count;
            // Aircraft and other buildings arrive crated, one per crate, for the colony to install.
            if (entry.thingDef.Minifiable)
            {
                for (int i = 0; i < count; i++)
                    yield return MinifyUtility.MakeMinified(ThingMaker.MakeThing(entry.thingDef, GenStuff.DefaultStuffFor(entry.thingDef)));
                yield break;
            }

            while (count > 0)
            {
                Thing thing = ThingMaker.MakeThing(entry.thingDef, GenStuff.DefaultStuffFor(entry.thingDef));
                thing.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Outsider);
                thing.stackCount = System.Math.Min(count, entry.thingDef.stackLimit);
                count -= thing.stackCount;
                yield return thing;
            }
        }

        // ---- Shared ------------------------------------------------------------------------------------------

        private static void RecordPayment(int sthaler)
            => Economy.GameComponent_FinancialGoodwill.Current?.RecordServicePayment(GameComponent_HighContact.HighFaction, sthaler);

        private static bool TryCollect(int sthaler)
        {
            ThingDef money = DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money");
            if (money == null || HelodForwardBase.CountAvailableThing(null, money) < sthaler) return false;
            return HelodForwardBase.ConsumeAvailableThing(null, money, sthaler);
        }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0) return;
            if (gridCorePlan != GridCorePlan.None && now >= gridCorePeriodStartTick + Terms.gridCoreBillingTicks) BillGridCore();
            for (int i = deliveries.Count - 1; i >= 0; i--)
            {
                if (now < deliveries[i].arrivalTick) continue;
                VesenicaDelivery delivery = deliveries[i];
                deliveries.RemoveAt(i);
                Deliver(delivery);
            }
        }

        /// <summary>Flies the delivery in now (debug and scheduled arrival).</summary>
        public void Deliver(VesenicaDelivery delivery)
        {
            Map map = Find.Maps.FirstOrDefault(m => m.uniqueID == delivery.mapId) ?? Find.AnyPlayerHomeMap;
            if (map == null)
            {
                Messages.Message("HD_Vesenica_DeliveryLost".Translate(), MessageTypeDefOf.NegativeEvent, false);
                return;
            }

            List<Thing> things = new List<Thing>();
            for (int i = 0; i < delivery.gridCorePorts && Terms.gridCorePort != null; i++)
            {
                things.Add(MinifyUtility.MakeMinified(ThingMaker.MakeThing(Terms.gridCorePort)));
                gridCorePortsDelivered++;
            }

            foreach (ThingDefCountClass entry in delivery.items)
                if (entry?.thingDef != null) things.AddRange(MakeGoods(entry));

            // Aircraft fly in and land on the marked spots; one that cannot land comes crated with the rest.
            List<CellRect> taken = new List<CellRect>();
            foreach (VesenicaLanding landing in delivery.landings)
            {
                if (landing?.def == null) continue;
                if (!TryFerryIn(map, landing, taken))
                    things.Add(MinifyUtility.MakeMinified(ThingMaker.MakeThing(landing.def, GenStuff.DefaultStuffFor(landing.def))));
            }

            if (things.Count == 0) return;
            if (TelegraphCompanies.IsVesenica(delivery.company))
            {
                string senderName = TelegraphCompanies.Name(delivery.company);
                AddIntranetEmail(
                    SenderAddressFor(delivery.company),
                    senderName,
                    "HD_Intranet_Mail_DeliveryArrivedSubject".Translate(senderName),
                    "HD_Intranet_Mail_DeliveryArrivedBody".Translate(senderName, map.Parent?.LabelCap ?? "?"),
                    delivery.company,
                    VesenicaEmailCategory.Order);
            }
            IntVec3 target = DropCellFinder.TradeDropSpot(map);
            // Cargo heavier than a CQ-10B can lift (a crated aircraft) is dropped from a cargo plane by parachute.
            if (things.Sum(t => ((t as MinifiedThing)?.InnerThing ?? t).GetStatValue(StatDefOf.Mass) * t.stackCount) > SnowGooseLiftKilograms)
            {
                AirResupply.Send(map, target, things);
                Messages.Message("HD_Vesenica_DeliveryHeavyDrop".Translate(), new TargetInfo(target, map), MessageTypeDefOf.PositiveEvent);
                return;
            }

            // A company CQ-10B SnowGoose lands, sets the goods down and flies home. Only a map with nowhere open to land
            // gets a parachute drop instead.
            if (SnowGooseFlight.TrySendCompanyDelivery(map, target, things, NearestSettlementTile(map)))
            {
                Messages.Message("HD_Vesenica_DeliveryArriving".Translate(), new TargetInfo(target, map), MessageTypeDefOf.PositiveEvent);
                return;
            }

            AirResupply.Send(map, target, things);
            Messages.Message("HD_Vesenica_DeliveryParachuted".Translate(), new TargetInfo(target, map), MessageTypeDefOf.PositiveEvent);
        }

        /// <summary>
        /// Sends a new aircraft of <paramref name="landing"/>'s def to land on its marked spot, or the nearest open spot
        /// within 20 cells that no earlier aircraft of this delivery took. False when there is nowhere to land.
        /// </summary>
        private static bool TryFerryIn(Map map, VesenicaLanding landing, List<CellRect> taken)
        {
            IntVec2 size = landing.def.Size;
            IntVec3 preferred = landing.cell.InBounds(map) ? landing.cell : DropCellFinder.TradeDropSpot(map);
            bool Open(IntVec3 cell) => SnowGoose.PadFree(map, cell, landing.rotation, size)
                && !taken.Any(r => r.Overlaps(GenAdj.OccupiedRect(cell, landing.rotation, size)));
            IntVec3 pad = IntVec3.Invalid;
            int cells = GenRadial.NumCellsInRadius(20f);
            for (int i = 0; i < cells && !pad.IsValid; i++)
            {
                IntVec3 cell = preferred + GenRadial.RadialPattern[i];
                if (Open(cell)) pad = cell;
            }

            if (!pad.IsValid) return false;
            Thing aircraft = ThingMaker.MakeThing(landing.def, GenStuff.DefaultStuffFor(landing.def));
            aircraft.SetFaction(Faction.OfPlayer);
            RimWorld.Planet.PlanetTile from = NearestSettlementTile(map);
            bool sent = aircraft is Building_Mq1 mq1 ? PredatorUav.TryFerryIn(mq1, map, pad, landing.rotation, from)
                : aircraft is Building_SnowGoose snowGoose && SnowGooseFlight.TryFerryIn(snowGoose, map, pad, landing.rotation, from);
            if (!sent) return false;
            taken.Add(GenAdj.OccupiedRect(pad, landing.rotation, size));
            Messages.Message("HD_Vesenica_AircraftInbound".Translate(aircraft.LabelCap), new TargetInfo(pad, map), MessageTypeDefOf.PositiveEvent);
            return true;
        }

        /// <summary>Mass the company CQ-10B carries: the parked aircraft's transporter capacity.</summary>
        private static float SnowGooseLiftKilograms
            => DefDatabase<ThingDef>.GetNamedSilentFail(SnowGoose.BuildingDefName)?.GetCompProperties<CompProperties_Transporter>()?.massCapacity ?? 0f;

        /// <summary>The nearest Vesenica settlement's tile, where the delivery flies from; invalid if there is none.</summary>
        private static RimWorld.Planet.PlanetTile NearestSettlementTile(Map map)
        {
            Faction high = GameComponent_HighContact.HighFaction;
            return high == null ? RimWorld.Planet.PlanetTile.Invalid : Find.WorldObjects.Settlements
                .Where(s => s.Faction == high && !s.Destroyed && s.Tile.Layer == map.Tile.Layer)
                .OrderBy(s => Find.WorldGrid.ApproxDistanceInTiles(map.Tile, s.Tile))
                .Select(s => s.Tile).DefaultIfEmpty(RimWorld.Planet.PlanetTile.Invalid).First();
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref gridCorePlan, "gridCorePlan");
            Scribe_Values.Look(ref gridCoreNextPlan, "gridCoreNextPlan");
            Scribe_Values.Look(ref gridCorePeriodStartTick, "gridCorePeriodStartTick", -1);
            Scribe_Values.Look(ref gridCorePeriodUsageWh, "gridCorePeriodUsageWh");
            Scribe_Values.Look(ref gridCoreOutstanding, "gridCoreOutstanding");
            Scribe_Values.Look(ref gridCoreSuspended, "gridCoreSuspended");
            Scribe_Values.Look(ref gridCorePortsDelivered, "gridCorePortsDelivered");
            Scribe_Collections.Look(ref deliveries, "deliveries", LookMode.Deep);
            Scribe_Collections.Look(ref intranetEmails, "intranetEmails", LookMode.Deep);
            Scribe_Values.Look(ref nextEmailId, "nextEmailId", 1);
            Scribe_Values.Look(ref welcomeEmailsSeeded, "welcomeEmailsSeeded", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                deliveries ??= new List<VesenicaDelivery>();
                intranetEmails ??= new List<VesenicaIntranetEmail>();
            }
        }

        // ---- Debug -------------------------------------------------------------------------------------------

        [DebugAction("Helodrace/Vesenica companies", "Log company state", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugLog()
        {
            GameComponent_VesenicaCompanies c = Instance;
            Log.Message($"[Helodrace] Vesenica companies: intranet={GameComponent_HighContact.Instance?.IntranetAccess} "
                + $"gridCore plan={c.gridCorePlan} next={c.gridCoreNextPlan} usage={c.GridCorePeriodUsageKWh:F1}kWh "
                + $"billIn={c.GridCoreTicksToBilling} outstanding={c.gridCoreOutstanding} suspended={c.gridCoreSuspended} "
                + $"ports={c.gridCorePortsDelivered} inTransit={c.GridCorePortsInTransit}; deliveries={c.deliveries.Count}");
        }

        [DebugAction("Helodrace/Vesenica companies", "GridCore: drop a power port here", actionType = DebugActionType.ToolMap,
            allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugDropPort()
        {
            Map map = Find.CurrentMap;
            if (Terms.gridCorePort == null) return;
            AirResupply.Send(map, UI.MouseCell(), new[] { MinifyUtility.MakeMinified(ThingMaker.MakeThing(Terms.gridCorePort)) });
        }

        [DebugAction("Helodrace/Vesenica companies", "GridCore: sign pay-as-you-go (free)", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugSignPayg() => Instance.DebugSign(GridCorePlan.PayAsYouGo);

        [DebugAction("Helodrace/Vesenica companies", "GridCore: sign weekly cap (free)", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugSignCap() => Instance.DebugSign(GridCorePlan.WeeklyCap);

        private void DebugSign(GridCorePlan plan)
        {
            gridCorePlan = plan;
            gridCoreNextPlan = plan;
            gridCorePeriodStartTick = Find.TickManager.TicksGame;
            gridCorePeriodUsageWh = 0f;
            gridCoreSuspended = false;
            gridCoreOutstanding = 0;
        }

        [DebugAction("Helodrace/Vesenica companies", "GridCore: bill the week now", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugBill() => Instance.BillGridCore();

        [DebugAction("Helodrace/Vesenica companies", "Forward Dynamics: deliver one lot of each item here", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugForwardDynamicsSample() => DebugShopSample(TelegraphCompany.ForwardDynamics);

        [DebugAction("Helodrace/Vesenica companies", "Halberd Aerospace: deliver one lot of each item here", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugHalberdSample() => DebugShopSample(TelegraphCompany.HalberdAerospace);

        [DebugAction("Helodrace/Vesenica companies", "Loomwing: deliver one lot of each item here", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugLoomwingSample() => DebugShopSample(TelegraphCompany.Loomwing);

        [DebugAction("Helodrace/Vesenica companies", "HarvestMart: deliver one lot of each item here", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void DebugHarvestMartSample() => DebugShopSample(TelegraphCompany.HarvestMart);

        private static void DebugShopSample(TelegraphCompany company)
        {
            VesenicaDelivery delivery = new VesenicaDelivery { company = company, mapId = Find.CurrentMap.uniqueID };
            VesenicaShopTerms shop = Terms.Shop(company);
            foreach (VesenicaCatalogItem item in shop.catalog)
            {
                if (item.thing == null) continue;
                if (shop.landingSpots)
                    delivery.landings.Add(new VesenicaLanding { def = item.thing, cell = DropCellFinder.TradeDropSpot(Find.CurrentMap), rotation = Rot4.North });
                else
                    delivery.items.Add(new ThingDefCountClass(item.thing, item.lot));
            }
            Instance.Deliver(delivery);
        }

        [DebugAction("Helodrace/Vesenica companies", "Deliver pending orders now", allowedGameStates = AllowedGameStates.Playing)]
        private static void DebugDeliverAll()
        {
            GameComponent_VesenicaCompanies c = Instance;
            List<VesenicaDelivery> pending = c.deliveries.ToList();
            c.deliveries.Clear();
            foreach (VesenicaDelivery delivery in pending) c.Deliver(delivery);
        }
    }

    /// <summary>One air delivery from a Vesenica company, flown in on arrivalTick.</summary>
    public sealed class VesenicaDelivery : IExposable
    {
        public TelegraphCompany company;
        public int mapId = -1;
        public int arrivalTick;
        public int gridCorePorts;
        public List<ThingDefCountClass> items = new List<ThingDefCountClass>();
        /// <summary>Aircraft that fly in and land on these spots.</summary>
        public List<VesenicaLanding> landings = new List<VesenicaLanding>();

        public void ExposeData()
        {
            Scribe_Values.Look(ref company, "company");
            Scribe_Values.Look(ref mapId, "mapId", -1);
            Scribe_Values.Look(ref arrivalTick, "arrivalTick");
            Scribe_Values.Look(ref gridCorePorts, "gridCorePorts");
            Scribe_Collections.Look(ref items, "items", LookMode.Deep);
            Scribe_Collections.Look(ref landings, "landings", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                items ??= new List<ThingDefCountClass>();
                items.RemoveAll(i => i?.thingDef == null);
                landings ??= new List<VesenicaLanding>();
                landings.RemoveAll(l => l?.def == null);
            }
        }
    }

    /// <summary>Where one ordered aircraft lands: its def, the footprint's cell and its facing.</summary>
    public sealed class VesenicaLanding : IExposable
    {
        public ThingDef def;
        public IntVec3 cell = IntVec3.Invalid;
        public Rot4 rotation = Rot4.North;

        public CellRect Rect => GenAdj.OccupiedRect(cell, rotation, def?.Size ?? new IntVec2(1, 1));

        public void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_Values.Look(ref cell, "cell", IntVec3.Invalid);
            Scribe_Values.Look(ref rotation, "rotation", Rot4.North);
        }
    }

    public enum VesenicaEmailCategory
    {
        General,
        Billing,
        Order,
        Quest
    }

    /// <summary>One message stored in the colony's Providence State intranet inbox.</summary>
    public sealed class VesenicaIntranetEmail : IExposable
    {
        public int id;
        public string senderAddress;
        public string senderName;
        public string subject;
        public string body;
        public int sentTick;
        public bool read;
        public bool hasCompanyLink;
        public TelegraphCompany linkedCompany;
        public VesenicaEmailCategory category;
        public string questTag;

        public void ExposeData()
        {
            Scribe_Values.Look(ref id, "id");
            Scribe_Values.Look(ref senderAddress, "senderAddress");
            Scribe_Values.Look(ref senderName, "senderName");
            Scribe_Values.Look(ref subject, "subject");
            Scribe_Values.Look(ref body, "body");
            Scribe_Values.Look(ref sentTick, "sentTick");
            Scribe_Values.Look(ref read, "read");
            Scribe_Values.Look(ref hasCompanyLink, "hasCompanyLink");
            Scribe_Values.Look(ref linkedCompany, "linkedCompany");
            Scribe_Values.Look(ref category, "category", VesenicaEmailCategory.General);
            Scribe_Values.Look(ref questTag, "questTag");
        }
    }
}
