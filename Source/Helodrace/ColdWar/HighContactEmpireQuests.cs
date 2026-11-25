using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.Economy.ProductionContracts;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// An Empire route step done over the radio (steps 1 and 2): accepting the quest is making the call. It needs a
    /// powered radio on a home map (<see cref="QuestPart_HighContactLowRadio.HasPoweredRadio"/>) and, when
    /// <see cref="paymentValue"/> is set, silver or gold worth that much silver on the same map. Step 2 also needs a
    /// place for the public trade city, since what the Empire sells is its location.
    /// </summary>
    public sealed class QuestNode_Root_HighContactEmpireRadio : QuestNode
    {
        public int paymentValue;
        public bool needsCity;

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Empire.AllowedFlag) && (!needsCity || HighContactRoute_Empire.CityAvailable());

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            slate.Set("payment", paymentValue.ToString("N0"));
            slate.Set("goldValue", QuestPart_HighContactEmpireRadio.GoldValue.ToString("0.#"));
            quest.AddPart(new QuestPart_HighContactEmpireRadio { paymentValue = paymentValue });
            quest.End(QuestEndOutcome.Success, inSignal: slate.Get<string>("inSignal"));
        }
    }

    public sealed class QuestPart_HighContactEmpireRadio : QuestPart_RequirementsToAccept
    {
        public int paymentValue;
        public bool paid;

        /// <summary>Market value of one gold, in silver.</summary>
        public static float GoldValue => Math.Max(0.01f, ThingDefOf.Gold.BaseMarketValue);

        /// <summary>Silver plus gold at market value stored on <paramref name="map"/>, in silver.</summary>
        public static float ValueOn(Map map) =>
            ContractMoney.Available(map, ThingDefOf.Silver) + ContractMoney.Available(map, ThingDefOf.Gold) * GoldValue;

        /// <summary>A home map with a working radio and the payment in silver or gold, or null.</summary>
        public static Map PayingMap(int value) => Find.Maps.FirstOrDefault(m => m.IsPlayerHome && QuestPart_HighContactLowRadio.HasPoweredRadio(m)
            && (value <= 0 || ValueOn(m) >= value));

        public override AcceptanceReport CanAccept()
        {
            if (paid || PayingMap(paymentValue) != null)
            {
                return true;
            }

            if (!Find.Maps.Any(m => m.IsPlayerHome && QuestPart_HighContactLowRadio.HasPoweredRadio(m)))
            {
                return new AcceptanceReport("HD_HighContactEmpire_NeedRadio".Translate());
            }

            return new AcceptanceReport("HD_HighContactEmpire_NeedValue".Translate(paymentValue.ToString("N0")));
        }

        /// <summary>Takes silver first, then gold for whatever is left (rounded up to whole gold).</summary>
        public override void PreQuestAccept()
        {
            base.PreQuestAccept();
            if (paid || paymentValue <= 0)
            {
                return;
            }

            Map map = PayingMap(paymentValue);
            if (map == null)
            {
                Log.Error("[Helodrace] HIGH contact Empire payment could not be taken after the acceptance check.");
                return;
            }

            int silver = Math.Min(paymentValue, ContractMoney.Available(map, ThingDefOf.Silver));
            int gold = (int)Math.Ceiling((paymentValue - silver) / GoldValue - 0.0001f);
            if (!ContractMoney.TryTake(map, ThingDefOf.Silver, silver) || !ContractMoney.TryTake(map, ThingDefOf.Gold, gold))
            {
                Log.Error("[Helodrace] HIGH contact Empire payment was only partly taken.");
            }

            paid = true;
            Messages.Message("HD_HighContactEmpire_Paid".Translate(silver.ToString("N0"), gold.ToString("N0"), quest.name),
                MessageTypeDefOf.NeutralEvent, false);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref paymentValue, "paymentValue");
            Scribe_Values.Look(ref paid, "paid");
        }
    }

    /// <summary>
    /// Step 3, Expedition: reach the public trade city the route keeps (<see cref="HighContactRoute_Empire.City"/>) by
    /// caravan. The quest holds a <see cref="QuestPart_HighContactEmpireCity"/> without cargo.
    /// </summary>
    public sealed class QuestNode_Root_HighContactEmpireExpedition : QuestNode
    {
        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Empire.AllowedFlag) && HighContactRoute_Empire.Usable(slate.Get<Settlement>("city"));

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Settlement city = slate.Get<Settlement>("city");
            HighContactRoute_Empire.SetCitySlate(slate, city);
            string reached = QuestGen.GenerateNewSignal("HighContactEmpireReached");
            string lost = QuestGen.GenerateNewSignal("HighContactEmpireCityLost");
            quest.AddPart(new QuestPart_HighContactEmpireCity
            {
                inSignalEnable = slate.Get<string>("inSignal"), city = city, outSignalDone = reached, outSignalLost = lost,
            });
            quest.End(QuestEndOutcome.Success, inSignal: reached);
            quest.End(QuestEndOutcome.Fail, inSignal: lost);
        }
    }

    /// <summary>
    /// Step 4, Border Control: an abandoned logistics warehouse near home holds the cargo the city's border office
    /// asks for, with a little to spare. The cargo is carried in the site part until the map is generated
    /// (<see cref="GenStep_HighContactEmpireWarehouse"/>); delivery is checked by <see cref="QuestPart_HighContactEmpireCity"/>.
    /// </summary>
    public sealed class QuestNode_Root_HighContactEmpireBorder : QuestNode
    {
        public SitePartDef sitePart;
        public List<ThingDefCountClass> cargo = new List<ThingDefCountClass>();
        /// <summary>Extra stock in the warehouse as a share of each delivered count, rounded up.</summary>
        public float spareFraction = 0.05f;
        public IntRange tileDistance = new IntRange(2, 6);

        private bool TryFindTile(out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            Map home = HighContactRoute_Empire.HomeMap();
            return home != null && TileFinder.TryFindNewSiteTile(out tile, home.Tile, tileDistance.min, tileDistance.max);
        }

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Empire.AllowedFlag) && sitePart != null && cargo.Count > 0
            && HighContactRoute_Empire.Usable(slate.Get<Settlement>("city")) && TryFindTile(out _);

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Settlement city = slate.Get<Settlement>("city");
            if (!TryFindTile(out PlanetTile tile))
            {
                Log.Error("[Helodrace] HIGH contact Empire border control passed its test run but found no warehouse tile.");
                return;
            }

            Site site = QuestGen_Sites.GenerateSite(new[] { new SitePartDefWithParams(sitePart, new SitePartParams()) }, tile, null,
                false, null, WorldObjectDefOf.Site);
            SitePart part = site.parts[0];
            part.things = new ThingOwner<Thing>(part, false);
            foreach (ThingDefCountClass entry in cargo)
            {
                int stock = (int)Math.Ceiling(entry.count * (1f + spareFraction) - 0.0001f);
                while (stock > 0)
                {
                    Thing stack = ThingMaker.MakeThing(entry.thingDef);
                    stack.stackCount = Math.Min(stock, entry.thingDef.stackLimit);
                    stock -= stack.stackCount;
                    part.things.TryAdd(stack, false);
                }
            }

            HighContactRoute_Empire.SetCitySlate(slate, city);
            slate.Set("site", site);
            slate.Set("cargoList", HighContactRoute_Empire.CargoList(cargo));
            string accepted = slate.Get<string>("inSignal");
            quest.AddPart(new QuestPart_SpawnWorldObject { worldObject = site, inSignal = accepted });

            string delivered = QuestGen.GenerateNewSignal("HighContactEmpireDelivered");
            string lost = QuestGen.GenerateNewSignal("HighContactEmpireCityLost");
            quest.AddPart(new QuestPart_HighContactEmpireCity
            {
                inSignalEnable = accepted, city = city, site = site, outSignalDone = delivered, outSignalLost = lost,
                cargo = cargo.Select(c => new ThingDefCountClass(c.thingDef, c.count)).ToList(),
            });
            quest.End(QuestEndOutcome.Success, inSignal: delivered);
            quest.End(QuestEndOutcome.Fail, inSignal: lost);
        }
    }

    /// <summary>
    /// Watches the public trade city for a player caravan. Without <see cref="cargo"/> the caravan's arrival is the
    /// goal; with it the caravan must carry every item and count, which are taken on arrival. Arrival only counts
    /// while the city's faction is not hostile to the player (a hostile visit would be an attack). Fails when the city
    /// is gone or changes hands. Removes an untouched warehouse <see cref="site"/> at the end.
    /// </summary>
    public sealed class QuestPart_HighContactEmpireCity : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public Settlement city;
        public Faction cityFaction;
        public Site site;
        public List<ThingDefCountClass> cargo = new List<ThingDefCountClass>();
        public string outSignalDone;
        public string outSignalLost;
        private int lastWarnedCaravan = -1;

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            cityFaction ??= city?.Faction;
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State == QuestPartState.Enabled && Find.TickManager.TicksGame % CheckInterval == 0)
            {
                Check();
            }
        }

        private void Check()
        {
            if (!HighContactRoute_Empire.Usable(city) || (cityFaction != null && city.Faction != cityFaction))
            {
                Finish(outSignalLost);
                return;
            }

            foreach (Caravan caravan in Find.WorldObjects.Caravans)
            {
                if (!caravan.IsPlayerControlled || caravan.Tile != city.Tile)
                {
                    continue;
                }

                if (city.Faction.HostileTo(Faction.OfPlayer))
                {
                    Warn(caravan, "HD_HighContactEmpire_CityHostile".Translate(city.Label, city.Faction.Name));
                    continue;
                }

                if (cargo.Count == 0)
                {
                    Finish(outSignalDone);
                    return;
                }

                List<string> missing = Missing(caravan);
                if (missing.Count == 0)
                {
                    TakeCargo(caravan);
                    Finish(outSignalDone);
                    return;
                }

                Warn(caravan, "HD_HighContactEmpire_CargoShort".Translate(city.Label, string.Join(", ", missing)));
            }
        }

        private List<string> Missing(Caravan caravan)
        {
            List<Thing> items = CaravanInventoryUtility.AllInventoryItems(caravan);
            List<string> missing = new List<string>();
            foreach (ThingDefCountClass entry in cargo)
            {
                int have = items.Where(t => t.def == entry.thingDef).Sum(t => t.stackCount);
                if (have < entry.count)
                {
                    missing.Add("HD_HighContactEmpire_CargoLine".Translate(entry.thingDef.label, entry.count - have).Resolve());
                }
            }

            return missing;
        }

        private void TakeCargo(Caravan caravan)
        {
            List<Thing> items = CaravanInventoryUtility.AllInventoryItems(caravan);
            foreach (ThingDefCountClass entry in cargo)
            {
                int left = entry.count;
                foreach (Thing thing in items.Where(t => t.def == entry.thingDef).ToList())
                {
                    if (left <= 0)
                    {
                        break;
                    }

                    int take = Math.Min(left, thing.stackCount);
                    thing.SplitOff(take).Destroy();
                    left -= take;
                }
            }
        }

        private void Warn(Caravan caravan, TaggedString text)
        {
            if (lastWarnedCaravan == caravan.ID)
            {
                return;
            }

            lastWarnedCaravan = caravan.ID;
            Messages.Message(text, caravan, MessageTypeDefOf.RejectInput, false);
        }

        private void Finish(string signal)
        {
            Complete();
            Find.SignalManager.SendSignal(new Signal(signal));
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (site != null && site.Spawned && !site.Destroyed && !site.HasMap)
            {
                site.Destroy();
            }
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (GlobalTargetInfo target in base.QuestLookTargets)
                {
                    yield return target;
                }

                if (city is { Spawned: true })
                {
                    yield return city;
                }

                if (site is { Spawned: true })
                {
                    yield return site;
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref city, "city");
            Scribe_References.Look(ref cityFaction, "cityFaction");
            Scribe_References.Look(ref site, "site");
            Scribe_Collections.Look(ref cargo, "cargo", LookMode.Deep);
            Scribe_Values.Look(ref outSignalDone, "outSignalDone");
            Scribe_Values.Look(ref outSignalLost, "outSignalLost");
            Scribe_Values.Look(ref lastWarnedCaravan, "lastWarnedCaravan", -1);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                cargo ??= new List<ThingDefCountClass>();
            }
        }
    }

    /// <summary>
    /// The abandoned logistics warehouse: a roofed steel shed with a gap where the doors were and a few fallen wall
    /// sections, the cargo stacked inside. No guards.
    /// </summary>
    public sealed class GenStep_HighContactEmpireWarehouse : GenStep_Scatterer
    {
        private const int Width = 11;
        private const int Height = 9;
        private const float MissingWallChance = 0.12f;

        public override int SeedPart => 418203557;

        private static CellRect RectAt(IntVec3 c) => CellRect.CenteredOn(c, Width / 2, Height / 2);

        protected override bool CanScatterAt(IntVec3 c, Map map)
        {
            if (!base.CanScatterAt(c, map))
            {
                return false;
            }

            CellRect rect = RectAt(c);
            if (!rect.FullyContainedWithin(new CellRect(0, 0, map.Size.x, map.Size.z).ContractedBy(3)))
            {
                return false;
            }

            foreach (IntVec3 cell in rect)
            {
                TerrainDef terrain = cell.GetTerrain(map);
                if (terrain.IsWater || terrain.passability == Traversability.Impassable || cell.GetRoof(map) is { isThickRoof: true })
                {
                    return false;
                }
            }

            return true;
        }

        protected override void ScatterAt(IntVec3 loc, Map map, GenStepParams parms, int count = 1)
        {
            CellRect rect = RectAt(loc);
            foreach (IntVec3 cell in rect)
            {
                foreach (Thing thing in cell.GetThingList(map).ToList())
                {
                    if (thing is not Pawn && thing.def.destroyable)
                    {
                        thing.Destroy();
                    }
                }
            }

            // The entrance: two cells in the middle of the south wall, where the doors were.
            IntVec3 gateA = new IntVec3(rect.CenterCell.x, 0, rect.minZ);
            IntVec3 gateB = gateA + IntVec3.East;
            foreach (IntVec3 cell in rect.EdgeCells)
            {
                if (cell == gateA || cell == gateB || Rand.Chance(MissingWallChance))
                {
                    continue;
                }

                GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.Steel), cell, map);
            }

            CellRect inside = rect.ContractedBy(1);
            foreach (IntVec3 cell in inside)
            {
                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            }

            SitePart part = parms.sitePart;
            if (part?.things != null)
            {
                List<IntVec3> spots = inside.Cells.InRandomOrder().ToList();
                int next = 0;
                while (part.things.Any)
                {
                    Thing stack = part.things.Take(part.things[0]);
                    IntVec3 spot = next < spots.Count ? spots[next++] : inside.CenterCell;
                    GenPlace.TryPlaceThing(stack, spot, map, ThingPlaceMode.Near);
                }
            }

            MapGenerator.SetVar("RectOfInterest", rect);
        }
    }
}
