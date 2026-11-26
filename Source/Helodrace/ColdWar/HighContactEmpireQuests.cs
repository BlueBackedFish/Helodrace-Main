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
        /// <summary>Where the warehouse lies on the caravan route from home to the city, as a share of the route.</summary>
        public FloatRange pathFraction = new FloatRange(0.3f, 0.7f);
        /// <summary>Fallback distance from home when no tile on the route will do.</summary>
        public IntRange tileDistance = new IntRange(2, 6);

        /// <summary>
        /// A tile on the caravan route between home and the city, within <see cref="pathFraction"/> of the way, so the
        /// pick-up lies on the road to the city. Open ground is preferred; failing that, a tile near home.
        /// </summary>
        private bool TryFindTile(Settlement city, out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            Map home = HighContactRoute_Empire.HomeMap();
            if (home == null)
            {
                return false;
            }

            PlanetTile origin = home.Tile;
            if (city != null && city.Tile.Valid && city.Tile.Layer == origin.Layer)
            {
                List<PlanetTile> path = null;
                using (WorldPath found = origin.Layer.Pather.FindPath(origin, city.Tile, null))
                {
                    if (found is { Found: true })
                    {
                        path = found.NodesReversed.ToList();
                        path.Reverse();
                    }
                }

                if (path != null && path.Count > 2)
                {
                    int from = Math.Max(1, (int)Math.Round((path.Count - 1) * pathFraction.min));
                    int to = Math.Min(path.Count - 2, (int)Math.Round((path.Count - 1) * pathFraction.max));
                    List<PlanetTile> usable = Enumerable.Range(from, Math.Max(0, to - from + 1)).Select(i => path[i])
                        .Where(t => !Find.World.Impassable(t) && !Find.WorldGrid[t].WaterCovered && !Find.WorldObjects.AnyWorldObjectAt(t))
                        .ToList();
                    List<PlanetTile> open = usable.Where(HighContactSiteLayout.OpenTile).ToList();
                    if ((open.Count > 0 ? open : usable).TryRandomElement(out tile))
                    {
                        return true;
                    }
                }
            }

            return HighContactSiteLayout.TryFindOpenSiteTile(origin, tileDistance, out tile);
        }

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Empire.AllowedFlag) && sitePart != null && cargo.Count > 0
            && HighContactRoute_Empire.Usable(slate.Get<Settlement>("city")) && TryFindTile(slate.Get<Settlement>("city"), out _);

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Settlement city = slate.Get<Settlement>("city");
            if (!TryFindTile(city, out PlanetTile tile))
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
    /// The abandoned logistics warehouse: a roofed steel hall on a concrete slab with a loading bay whose doors are
    /// gone, a staff door, a small office in one corner and rows of shelving with aisles between them. The cargo sits on
    /// the shelves and a few loose stacks wait by the bay; some shelves have fallen and a few wall sections are down.
    /// No guards.
    /// </summary>
    public sealed class GenStep_HighContactEmpireWarehouse : GenStep
    {
        private const int HalfWidth = 10;
        private const int HalfHeight = 7;
        private const int BayWidth = 4;
        private const int ApronDepth = 4;
        private const float MissingWallChance = 0.06f;

        public ThingDef wallStuff;
        public TerrainDef floor;
        /// <summary>Share of the free shelf cells that also hold some ordinary stock (cloth, wood, steel).</summary>
        public float fillerShare = 0.35f;

        public override int SeedPart => 418203557;

        // Explicit bounds: in 1.7 CellRect.CenteredOn(center, x, z) takes the full width and height.
        private static CellRect RectAt(IntVec3 c) => new CellRect(c.x - HalfWidth, c.z - HalfHeight, HalfWidth * 2 + 1, HalfHeight * 2 + 1);

        // The apron in front of the bay lies outside the hall, so the footprint includes it.
        private static CellRect FootprintAt(IntVec3 c)
        {
            CellRect hall = RectAt(c);
            return CellRect.FromLimits(hall.minX, hall.minZ - ApronDepth, hall.maxX, hall.maxZ);
        }

        public override void Generate(Map map, GenStepParams parms)
        {
            ThingDef stuff = wallStuff ?? ThingDefOf.Steel;
            TerrainDef slab = floor ?? TerrainDefOf.Concrete;
            IntVec3 loc = HighContactSiteLayout.FindSpot(map, FootprintAt, 3);
            CellRect hall = RectAt(loc).ClipInsideMap(map);
            HighContactSiteLayout.Clear(map, FootprintAt(loc).ExpandedBy(3));

            CellRect inside = hall.ContractedBy(1);
            CellRect apron = CellRect.FromLimits(hall.CenterCell.x - BayWidth / 2 - 1, hall.minZ - ApronDepth,
                hall.CenterCell.x + BayWidth / 2, hall.minZ - 1).ClipInsideMap(map);
            foreach (IntVec3 cell in hall.Cells.Concat(apron.Cells))
            {
                map.terrainGrid.SetTerrain(cell, slab);
            }

            // Loading bay in the middle of the south wall, staff door on the east or west wall.
            HashSet<IntVec3> bay = new HashSet<IntVec3>(Enumerable.Range(0, BayWidth)
                .Select(i => new IntVec3(hall.CenterCell.x - BayWidth / 2 + i, 0, hall.minZ)));
            Rot4 staffSide = Rand.Bool ? Rot4.East : Rot4.West;
            IntVec3 staffDoor = new IntVec3(staffSide == Rot4.East ? hall.maxX : hall.minX, 0, hall.minZ + 3);
            foreach (IntVec3 cell in hall.EdgeCells)
            {
                if (bay.Contains(cell))
                {
                    continue;
                }

                if (cell == staffDoor)
                {
                    HighContactSiteLayout.Spawn(map, ThingDefOf.Door, cell, Rot4.North, null, stuff);
                    continue;
                }

                bool corner = (cell.x == hall.minX || cell.x == hall.maxX) && (cell.z == hall.minZ || cell.z == hall.maxZ);
                if (!corner && Rand.Chance(MissingWallChance))
                {
                    FilthMaker.TryMakeFilth(cell, map, ThingDefOf.Filth_RubbleBuilding);
                    continue;
                }

                HighContactSiteLayout.Spawn(map, ThingDefOf.Wall, cell, Rot4.North, null, stuff);
            }

            foreach (IntVec3 cell in inside)
            {
                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            }

            // Office in a north corner, opposite the staff door side.
            bool officeWest = staffSide == Rot4.East;
            CellRect office = officeWest
                ? new CellRect(hall.minX, hall.maxZ - 4, 6, 5)
                : new CellRect(hall.maxX - 5, hall.maxZ - 4, 6, 5);
            IntVec3 officeDoor = new IntVec3(officeWest ? office.maxX : office.minX, 0, office.minZ + 2);
            foreach (IntVec3 cell in office.EdgeCells.Where(c => inside.Contains(c)))
            {
                HighContactSiteLayout.Spawn(map, cell == officeDoor ? ThingDefOf.Door : ThingDefOf.Wall, cell, Rot4.North, null, stuff);
            }

            CellRect officeInside = office.ContractedBy(1);
            HighContactSiteLayout.Fit(map, ThingDefOf.Table1x2c, officeInside.CenterCell, Rot4.North, officeInside, null, stuff, 1.5f);
            HighContactSiteLayout.Fit(map, ThingDefOf.DiningChair, officeInside.CenterCell + (officeWest ? IntVec3.West : IntVec3.East),
                officeWest ? Rot4.East : Rot4.West, officeInside, null, stuff, 1.5f);
            HighContactSiteLayout.Fit(map, ThingDefOf.ShelfSmall, new IntVec3(officeWest ? officeInside.minX : officeInside.maxX, 0, officeInside.maxZ),
                Rot4.South, officeInside, null, stuff, 1.5f);
            FilthMaker.TryMakeFilth(officeInside.RandomCell, map, ThingDefOf.Filth_ScatteredDocuments);

            List<IntVec3> shelfCells = BuildShelving(map, inside, office.ExpandedBy(1), stuff);
            PlaceCargo(map, parms.sitePart, shelfCells, inside, bay);

            // Dust and debris of a hall left standing for years.
            for (int i = 0; i < 12; i++)
            {
                IntVec3 c = inside.RandomCell;
                if (c.Standable(map))
                {
                    FilthMaker.TryMakeFilth(c, map, Rand.Chance(0.7f) ? ThingDefOf.Filth_Dirt : ThingDefOf.Filth_RubbleBuilding);
                }
            }

            MapGenerator.SetVar("RectOfInterest", hall);
        }

        /// <summary>
        /// East-west shelf rows two cells apart, broken by a central aisle and kept clear of the office, the bay
        /// approach and the staff door. A few shelves have collapsed. Returns the shelf cells that still stand.
        /// </summary>
        private static List<IntVec3> BuildShelving(Map map, CellRect inside, CellRect office, ThingDef stuff)
        {
            List<IntVec3> cells = new List<IntVec3>();
            int aisle = inside.CenterCell.x;
            for (int z = inside.minZ + 3; z <= inside.maxZ - 1; z += 3)
            {
                for (int x = inside.minX + 1; x + 1 <= inside.maxX - 1; x += 2)
                {
                    IntVec3 a = new IntVec3(x, 0, z), b = new IntVec3(x + 1, 0, z);
                    if (Math.Abs(a.x - aisle) <= 1 || Math.Abs(b.x - aisle) <= 1 || office.Contains(a) || office.Contains(b))
                    {
                        continue;
                    }

                    if (Rand.Chance(0.1f))
                    {
                        // A fallen shelf: scrap and rubble where it stood.
                        GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.ChunkSlagSteel), a, map);
                        FilthMaker.TryMakeFilth(b, map, ThingDefOf.Filth_RubbleBuilding);
                        continue;
                    }

                    Thing shelf = HighContactSiteLayout.Fit(map, ThingDefOf.Shelf, a, Rot4.North, inside, null, stuff, 0f);
                    if (shelf != null)
                    {
                        shelf.HitPoints = Math.Max(1, (int)(shelf.MaxHitPoints * Rand.Range(0.45f, 0.95f)));
                        cells.AddRange(shelf.OccupiedRect().Cells);
                    }
                }
            }

            return cells;
        }

        /// <summary>
        /// The cargo goes onto the shelves, a few stacks of it on the floor by the bay as if left mid-unloading; the
        /// rest of the shelves get some ordinary stock.
        /// </summary>
        private void PlaceCargo(Map map, SitePart part, List<IntVec3> shelfCells, CellRect inside, HashSet<IntVec3> bay)
        {
            List<IntVec3> shelves = shelfCells.InRandomOrder().ToList();
            int next = 0;
            List<IntVec3> bayFloor = inside.Cells.Where(c => c.z <= inside.minZ + 1 && bay.Any(b => Math.Abs(b.x - c.x) <= 2)
                && c.Standable(map)).InRandomOrder().ToList();
            int floorStacks = 0;

            if (part?.things != null)
            {
                while (part.things.Any)
                {
                    Thing stack = part.things.Take(part.things[0]);
                    IntVec3 spot;
                    if (floorStacks < 3 && bayFloor.Count > floorStacks && Rand.Chance(0.3f))
                    {
                        spot = bayFloor[floorStacks++];
                    }
                    else
                    {
                        spot = next < shelves.Count ? shelves[next++] : inside.CenterCell;
                    }

                    GenPlace.TryPlaceThing(stack, spot, map, ThingPlaceMode.Near);
                }
            }

            ThingDef[] filler = { ThingDefOf.Cloth, ThingDefOf.WoodLog, ThingDefOf.Steel };
            for (; next < shelves.Count; next++)
            {
                if (Rand.Chance(fillerShare))
                {
                    Thing stock = ThingMaker.MakeThing(filler.RandomElement());
                    stock.stackCount = Rand.RangeInclusive(5, 20);
                    GenPlace.TryPlaceThing(stock, shelves[next], map, ThingPlaceMode.Direct);
                }
            }
        }
    }
}
