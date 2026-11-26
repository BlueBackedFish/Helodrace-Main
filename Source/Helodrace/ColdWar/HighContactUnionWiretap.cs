using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Helodrace.Recon;
using Helodrace.Tactics;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace
{
    /// <summary>
    /// Step 3, Wiretap: the union sends analysis equipment by drop pod and points out a Vesenica radio station nearby
    /// (<see cref="GenStep_HighContactUnionStation"/>). A colonist carrying the equipment installs it anywhere in the
    /// zone round the station, outside the outer wall included, and the team must leave the map without being
    /// detected or fighting anyone. Detection uses the reconnaissance quest's rules (<see cref="CovertDetection"/>),
    /// with the station's CROWS II cameras as extra observers.
    /// </summary>
    public sealed class QuestNode_Root_HighContactUnionWiretap : QuestNode
    {
        public SitePartDef sitePart;
        public ThingDef kitDef;
        /// <summary>How far outside the station's outer wall the equipment may be installed.</summary>
        public int installZoneMargin = 8;
        public IntRange tileDistance = new IntRange(4, 12);
        public IntRange timeoutDays = new IntRange(15, 25);
        public int installTicks = 600;
        public float cameraRange = 30f;
        public float cameraConeDegrees = 90f;

        private static bool TryFindTile(IntRange distance, out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            Map home = HighContactRoute_Empire.HomeMap();
            return home != null && HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, distance, out tile);
        }

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Union.AllowedFlag) && sitePart != null && kitDef != null
            && GameComponent_HighContact.HighFaction != null && HighContactRoute_Empire.HomeMap() != null && TryFindTile(tileDistance, out _);

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Faction high = GameComponent_HighContact.HighFaction;
            Map home = HighContactRoute_Empire.HomeMap();
            if (high == null || home == null || !TryFindTile(tileDistance, out PlanetTile tile))
            {
                Log.Error("[Helodrace] HIGH contact union wiretap passed its test run but could not be set up.");
                return;
            }

            Site site = QuestGen_Sites.GenerateSite(new[] { new SitePartDefWithParams(sitePart, new SitePartParams()) }, tile, high,
                false, null, WorldObjectDefOf.Site);
            Thing kit = ThingMaker.MakeThing(kitDef);
            slate.Set("site", site);
            slate.Set("kit", kit);
            slate.Set("kitLabel", kitDef.label);
            slate.Set("zoneMargin", installZoneMargin.ToString());

            string accepted = slate.Get<string>("inSignal");
            quest.AddPart(new QuestPart_SpawnWorldObject { worldObject = site, inSignal = accepted });
            quest.DropPods(home.Parent, new List<Thing> { kit }, "HD_HighContactUnion_KitArrivedLabel".Translate(), null,
                "HD_HighContactUnion_KitArrivedText".Translate(kitDef.label, slate.Get<Faction>("unionFaction")?.Name ?? "?"), null,
                useTradeDropSpot: true, inSignal: accepted, destroyItemsOnCleanup: false);

            string expired = QuestGen.GenerateNewSignal("HighContactUnionWiretapExpired");
            quest.WorldObjectTimeout(site, timeoutDays.RandomInRange * GenDate.TicksPerDay, accepted,
                QuestGenUtility.HardcodedSignalWithQuestID("site.MapGenerated"), false, new List<string> { expired });

            string succeeded = QuestGen.GenerateNewSignal("HighContactUnionWiretapDone");
            string failed = QuestGen.GenerateNewSignal("HighContactUnionWiretapFailed");
            quest.AddPart(new QuestPart_HighContactUnionWiretap
            {
                inSignalEnable = accepted, site = site, kit = kit, highFaction = high, installZoneMargin = installZoneMargin,
                installTicks = installTicks, cameraRange = cameraRange, cameraConeDegrees = cameraConeDegrees,
                outSignalSuccess = succeeded, outSignalFail = failed,
            });
            quest.End(QuestEndOutcome.Success, inSignal: succeeded);
            quest.End(QuestEndOutcome.Fail, inSignal: failed);
            quest.End(QuestEndOutcome.Fail, inSignal: expired);
        }
    }

    /// <summary>
    /// Watches the wiretap. Fails when the team is detected, fights anyone (attacks or comes under fire), loses the
    /// equipment, or leaves the station before installing it; succeeds when the team leaves after installing it,
    /// still unseen.
    /// </summary>
    public sealed class QuestPart_HighContactUnionWiretap : QuestPartActivable
    {
        private const int Interval = 60;
        private const int ScanEvery = 4;

        public Site site;
        public Thing kit;
        public Faction highFaction;
        public int installZoneMargin = 8;
        public int installTicks = 600;
        public float cameraRange = 30f;
        public float cameraConeDegrees = 90f;
        public string outSignalSuccess;
        public string outSignalFail;

        private float detection;
        private int lastCheckTick;
        private int scanCounter;
        private bool arrived;
        private bool installed;
        private bool finished;

        private readonly TacticalContactState sight = new TacticalContactState();
        private readonly List<Pawn> players = new List<Pawn>();

        private Map Map => site?.Map;
        public bool Installed => installed;

        /// <summary>The wiretap whose station is on <paramref name="map"/> and still running, or null.</summary>
        public static QuestPart_HighContactUnionWiretap ActiveOn(Map map)
        {
            if (map == null)
            {
                return null;
            }

            foreach (Quest quest in Find.QuestManager.QuestsListForReading)
            {
                if (quest.State != QuestState.Ongoing)
                {
                    continue;
                }

                foreach (QuestPart part in quest.PartsListForReading)
                {
                    if (part is QuestPart_HighContactUnionWiretap wiretap && wiretap.State == QuestPartState.Enabled && !wiretap.finished
                        && wiretap.Map == map)
                    {
                        return wiretap;
                    }
                }
            }

            return null;
        }

        private CellRect Station => Map?.GetComponent<MapComponent_HighContactUnionStation>()?.Station ?? CellRect.Empty;

        /// <summary>The station and <see cref="installZoneMargin"/> cells round its outer wall; empty before the map exists.</summary>
        public CellRect InstallZone => Station.Area <= 0 ? CellRect.Empty : Station.ExpandedBy(installZoneMargin).ClipInsideMap(Map);

        private void ShowZone(bool show)
        {
            if (Map?.GetComponent<MapComponent_HighContactUnionStation>() is { } station)
            {
                station.ShownZone = show ? InstallZone : CellRect.Empty;
            }
        }

        public bool Carries(Pawn pawn) =>
            kit is { Destroyed: false } && (pawn.inventory?.innerContainer.Contains(kit) == true || pawn.carryTracker?.CarriedThing == kit);

        /// <summary>The equipment is in place: it is consumed, and the team only has to get away.</summary>
        public void Install(Pawn installer)
        {
            if (installed || finished || !Carries(installer))
            {
                return;
            }

            installed = true;
            kit.Destroy();
            ShowZone(false);
            Messages.Message("HD_HighContactUnion_KitInstalled".Translate(installer.LabelShort), installer, MessageTypeDefOf.PositiveEvent, false);
        }

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            lastCheckTick = Find.TickManager.TicksGame;
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (finished || State != QuestPartState.Enabled || Find.TickManager.TicksGame % Interval != 0)
            {
                return;
            }

            if (!installed && (kit == null || kit.Destroyed))
            {
                Fail("HD_HighContactUnion_FailKitLost", false);
                return;
            }

            Map map = Map;
            if (map == null)
            {
                if (arrived)
                {
                    Resolve();
                }

                return;
            }

            players.Clear();
            foreach (Pawn pawn in map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer))
            {
                if (pawn.RaceProps.Humanlike || pawn.IsColonyMech)
                {
                    players.Add(pawn);
                }
            }

            if (players.Count == 0)
            {
                if (arrived)
                {
                    Resolve();
                }

                return;
            }

            int tick = Find.TickManager.TicksGame;
            if (!arrived)
            {
                arrived = true;
                AnnounceZone(map);
                lastCheckTick = tick;
            }

            if (!installed)
            {
                ShowZone(true);
            }

            // Any fighting ends the attempt: our people attacking, or being shot at or hurt.
            bool fired = players.Any(p => p.mindState.lastAttackTargetTick > lastCheckTick);
            bool underFire = players.Any(p => p.mindState.lastHarmTick > lastCheckTick) || UnderFire(map, lastCheckTick);
            lastCheckTick = tick;
            if (fired || underFire)
            {
                Fail(fired ? "HD_HighContactUnion_FailFired" : "HD_HighContactUnion_FailAttacked", true);
                return;
            }

            if (++scanCounter % ScanEvery == 0)
            {
                Scan(map);
                if (detection >= CovertDetection.Full)
                {
                    Fail("HD_HighContactUnion_FailDetected", true);
                }
            }
        }

        /// <summary>Whether anyone on the map, or any turret, has attacked one of our people since <paramref name="since"/>.</summary>
        private static bool UnderFire(Map map, int since)
        {
            foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned)
            {
                if (pawn.Faction != Faction.OfPlayer && pawn.mindState != null && pawn.mindState.lastAttackTargetTick > since
                    && pawn.mindState.lastAttackedTarget.Thing is { } target && target.Faction == Faction.OfPlayer)
                {
                    return true;
                }
            }

            foreach (Building building in map.listerBuildings.allBuildingsNonColonist)
            {
                if (building is Building_Turret turret && turret.LastAttackTargetTick > since
                    && turret.LastAttackedTarget.Thing is { } target && target.Faction == Faction.OfPlayer)
                {
                    return true;
                }
            }

            return false;
        }

        private TargetInfo StationTarget(Map map) =>
            Station.Area > 0 ? new TargetInfo(Station.CenterCell, map) : TargetInfo.Invalid;

        private void AnnounceZone(Map map)
        {
            Find.LetterStack.ReceiveLetter("HD_HighContactUnion_ZoneLabel".Translate(),
                "HD_HighContactUnion_ZoneText".Translate(kit?.LabelShort ?? "?", installZoneMargin),
                LetterDefOf.NeutralEvent, new LookTargets(StationTarget(map)), null, quest);
        }

        /// <summary>
        /// The recon quest's scan, watched by the station's people (whatever their relation to the colony) and by each
        /// CROWS II whose computer is connected and powered, which sees <see cref="cameraRange"/> cells within
        /// <see cref="cameraConeDegrees"/> around where its turret points.
        /// </summary>
        private void Scan(Map map)
        {
            float gain = 0f;
            List<Pawn> observers = map.mapPawns.AllPawnsSpawned
                .Where(p => (p.Faction == highFaction || p.HostileTo(Faction.OfPlayer)) && CovertDetection.IsObserver(p)).ToList();
            List<Building_Crows> cameras = map.listerBuildings.allBuildingsNonColonist.OfType<Building_Crows>()
                .Where(t => t.Faction == highFaction && CrowsControlUtility.Powered(t) && t.Computer is { Connected: true } computer
                    && CrowsControlUtility.Powered(computer)).ToList();
            foreach (Pawn target in players)
            {
                foreach (Pawn observer in observers)
                {
                    gain += CovertDetection.PawnGain(map, observer, target, sight);
                }

                foreach (Building_Crows camera in cameras)
                {
                    if (InCone(camera, target.Position))
                    {
                        gain += CovertDetection.Gain(map, camera.Position, cameraRange, 0f, target, sight);
                    }
                }
            }

            detection = CovertDetection.Next(detection, gain);
        }

        private bool InCone(Building_Crows camera, IntVec3 cell)
        {
            float dx = cell.x - camera.Position.x;
            float dz = cell.z - camera.Position.z;
            if (dx * dx + dz * dz < 1f)
            {
                return true;
            }

            // Turret rotation: degrees clockwise from north (+z).
            float facing = (camera.Top?.CurRotation ?? 0f) * MathF.PI / 180f;
            float angle = MathF.Atan2(dx, dz) - facing;
            angle = MathF.Abs(MathF.IEEERemainder(angle, 2f * MathF.PI));
            return angle <= cameraConeDegrees * 0.5f * MathF.PI / 180f;
        }

        private void Resolve()
        {
            if (finished)
            {
                return;
            }

            if (installed)
            {
                Succeed();
            }
            else
            {
                Fail("HD_HighContactUnion_FailAbandoned", false);
            }
        }

        private void Succeed()
        {
            finished = true;
            ShowZone(false);
            Find.SignalManager.SendSignal(new Signal(outSignalSuccess));
            Complete();
        }

        /// <summary>
        /// Fails the attempt. A station of a faction hostile to the colony also sends its guards after the team; a
        /// neutral one only orders it away (default: no goodwill change).
        /// </summary>
        private void Fail(string reasonKey, bool alert)
        {
            finished = true;
            ShowZone(false);
            Map map = Map;
            bool hostile = highFaction != null && highFaction.HostileTo(Faction.OfPlayer);
            if (alert && map != null && hostile)
            {
                CovertDetection.AlertHostiles(map);
            }

            TaggedString text = reasonKey.Translate();
            if (alert && map != null)
            {
                text += "\n\n" + (hostile ? "HD_HighContactUnion_FailHostile" : "HD_HighContactUnion_FailNeutral").Translate(highFaction?.Name ?? "?");
            }

            text += "\n\n" + "HD_HighContactUnion_FailRetry".Translate();
            Find.LetterStack.ReceiveLetter("HD_HighContactUnion_FailLabel".Translate(quest.name), text, LetterDefOf.NegativeEvent,
                map != null ? new LookTargets(StationTarget(map)) : LookTargets.Invalid, null, quest);
            Find.SignalManager.SendSignal(new Signal(outSignalFail));
            Complete();
        }

        public override void Cleanup()
        {
            base.Cleanup();
            ShowZone(false);
            if (!installed && kit is { Destroyed: false })
            {
                kit.Destroy();
            }

            if (site != null && site.Spawned && !site.Destroyed && !site.HasMap)
            {
                site.Destroy();
            }
        }

        private string Status()
        {
            StringBuilder text = new StringBuilder();
            text.Append((installed ? "HD_HighContactUnion_StatusInstalled" : "HD_HighContactUnion_StatusNotInstalled").Translate());
            text.AppendLine().Append("HD_HighContactUnion_StatusDetection".Translate(((int)detection).ToString()));
            return text.ToString();
        }

        public override string AlertLabel => "HD_HighContactUnion_AlertLabel".Translate();
        public override string AlertExplanation => Status();

        public override AlertReport AlertReport =>
            State == QuestPartState.Enabled && !finished && arrived && Map != null && Station.Area > 0
                ? AlertReport.CulpritIs(StationTarget(Map)) : AlertReport.Inactive;

        public override string ExtraInspectString(ISelectable target)
        {
            if (State != QuestPartState.Enabled || finished || target is not Pawn pawn || pawn.Map == null || pawn.Map != Map
                || pawn.Faction != Faction.OfPlayer)
            {
                return null;
            }

            return Status();
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (GlobalTargetInfo target in base.QuestLookTargets)
                {
                    yield return target;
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
            Scribe_References.Look(ref site, "site");
            Scribe_References.Look(ref kit, "kit");
            Scribe_References.Look(ref highFaction, "highFaction");
            Scribe_Values.Look(ref installZoneMargin, "installZoneMargin", 8);
            Scribe_Values.Look(ref installTicks, "installTicks", 600);
            Scribe_Values.Look(ref cameraRange, "cameraRange", 30f);
            Scribe_Values.Look(ref cameraConeDegrees, "cameraConeDegrees", 90f);
            Scribe_Values.Look(ref outSignalSuccess, "outSignalSuccess");
            Scribe_Values.Look(ref outSignalFail, "outSignalFail");
            Scribe_Values.Look(ref detection, "detection");
            Scribe_Values.Look(ref lastCheckTick, "lastCheckTick");
            Scribe_Values.Look(ref scanCounter, "scanCounter");
            Scribe_Values.Look(ref arrived, "arrived");
            Scribe_Values.Look(ref installed, "installed");
            Scribe_Values.Look(ref finished, "finished");
        }
    }

    /// <summary>
    /// The Vesenica radio station, laid out procedurally inside a fixed frame. A paved compound inside an outer wall
    /// of random size, its main gate (a five-cell vehicle entrance with a door beside it) on whichever side reaches
    /// the map edge, and a road from the gate to the back row. A conduit ring runs one cell inside the wall and an
    /// alley for the CROWS II stations lies between it and the buildings. Along the back stand the control room (one
    /// computer per CROWS II) and the radio room with the signal console, in random order; a generator room takes
    /// one side and one or two of a bunkhouse, a store and a garage fill the other places. Sandbag posts stand in
    /// the yard. Guards walk the yard and a crew sits at every computer.
    /// </summary>
    public sealed class GenStep_HighContactUnionStation : GenStep
    {
        /// <summary>Cells between the outer wall and the buildings: the conduit ring, then a two-cell alley.</summary>
        private const int RoomInset = 4;
        private const int TurretInset = 2;
        private const int GateHalf = 2;
        private const int ClearMargin = 4;

        public IntRange widthRange = new IntRange(31, 37);
        public IntRange heightRange = new IntRange(25, 31);
        public IntRange postCount = new IntRange(2, 4);
        public PawnKindDef guardKind;
        public IntRange guardCount = new IntRange(5, 7);
        public CrowsWeaponDef turretWeapon;
        public ThingDef consoleDef;
        public ThingDef computerDef;
        public ThingDef turretDef;
        public ThingDef generatorDef;
        public ThingDef conduitDef;
        public ThingDef wallStuff;
        public TerrainDef floor;
        public TerrainDef road;

        public override int SeedPart => 520447193;

        private enum Module { Control, Radio, Generator, Bunkhouse, Store, Garage }

        /// <summary>
        /// The station in its own frame: <c>u</c> runs along the gate wall (0..L-1) and <c>v</c> from the gate wall
        /// (0) to the back wall (D-1). Everything is laid out in this frame and turned to face the chosen gate side.
        /// </summary>
        private readonly struct Frame
        {
            public readonly CellRect rect;
            public readonly Rot4 gate;
            public readonly int L, D;

            public Frame(CellRect rect, Rot4 gate)
            {
                this.rect = rect;
                this.gate = gate;
                bool across = gate == Rot4.East || gate == Rot4.West;
                L = across ? rect.Height : rect.Width;
                D = across ? rect.Width : rect.Height;
            }

            public IntVec3 At(int u, int v)
            {
                if (gate == Rot4.North) return new IntVec3(rect.maxX - u, 0, rect.maxZ - v);
                if (gate == Rot4.East) return new IntVec3(rect.maxX - v, 0, rect.minZ + u);
                if (gate == Rot4.West) return new IntVec3(rect.minX + v, 0, rect.maxZ - u);
                return new IntVec3(rect.minX + u, 0, rect.minZ + v);
            }

            public CellRect Rect(int u0, int v0, int u1, int v1)
            {
                IntVec3 a = At(u0, v0), b = At(u1, v1);
                return CellRect.FromLimits(Math.Min(a.x, b.x), Math.Min(a.z, b.z), Math.Max(a.x, b.x), Math.Max(a.z, b.z));
            }

            /// <summary>A rotation in the frame (North = toward the back wall) turned to the map.</summary>
            public Rot4 Rot(Rot4 local) => new Rot4((local.AsInt + gate.AsInt + 2) % 4);
        }

        /// <summary>A building in frame coordinates: walls from (u0, v0) to (u1, v1), doors facing the yard.</summary>
        private sealed class Room
        {
            public Module module;
            public int u0, v0, u1, v1;
            /// <summary>Where the room faces the yard: South (front) for the back row, East or West for the sides.</summary>
            public Rot4 face;
            public CellRect walls;
        }

        public override void Generate(Map map, GenStepParams parms)
        {
            Faction high = map.ParentFaction ?? GameComponent_HighContact.HighFaction;
            ThingDef stuff = wallStuff ?? ThingDefOf.Steel;
            int width = widthRange.RandomInRange, height = heightRange.RandomInRange;
            CellRect RectAt(IntVec3 c) => new CellRect(c.x - width / 2, c.z - height / 2, width, height);

            IntVec3 loc = HighContactSiteLayout.FindSpot(map, RectAt, ClearMargin, 6);
            CellRect r = RectAt(loc).ClipInsideMap(map);
            HighContactSiteLayout.Clear(map, r.ExpandedBy(ClearMargin));
            foreach (IntVec3 cell in r)
            {
                map.terrainGrid.SetTerrain(cell, floor ?? TerrainDefOf.Concrete);
            }

            Frame f = new Frame(r, ChooseGate(map, r));
            int cu = f.L / 2;

            List<Room> rooms = PlanRooms(f);
            CellRect yardRoad = f.Rect(cu - GateHalf, 0, cu + GateHalf, rooms.Where(x => x.face == Rot4.South).Select(x => x.v0).DefaultIfEmpty(f.D - 6).Min() - 1);
            foreach (IntVec3 cell in yardRoad)
            {
                map.terrainGrid.SetTerrain(cell, road ?? TerrainDefOf.PavedTile);
            }

            // Outer wall with the main gate: a five-cell vehicle entrance and a door beside it.
            IntVec3 door = f.At(cu + GateHalf + 2, 0);
            HashSet<IntVec3> gap = new HashSet<IntVec3>(Enumerable.Range(-GateHalf, GateHalf * 2 + 1).Select(i => f.At(cu + i, 0)));
            foreach (IntVec3 cell in r.EdgeCells)
            {
                if (gap.Contains(cell))
                {
                    continue;
                }

                if (cell == door)
                {
                    SpawnDoor(map, cell, stuff);
                    continue;
                }

                HighContactSiteLayout.Spawn(map, ThingDefOf.Wall, cell, Rot4.North, high, stuff);
            }

            foreach (Room room in rooms)
            {
                BuildRoom(map, f, room, high, stuff);
            }

            List<Building_CrowsComputer> computers = new List<Building_CrowsComputer>();
            foreach (Room room in rooms)
            {
                Furnish(map, f, room, high, stuff, computers);
            }

            PlaceTurrets(map, f, high, computers);
            PlacePosts(map, f, rooms, yardRoad);

            // The conduit ring goes in last, on the cells one inside the wall that nothing else stands on.
            if (conduitDef != null)
            {
                foreach (IntVec3 cell in r.ContractedBy(1).EdgeCells)
                {
                    if (cell.GetEdifice(map) == null)
                    {
                        HighContactSiteLayout.Spawn(map, conduitDef, cell, Rot4.North, high);
                    }
                }
            }

            if (high != null && guardKind != null)
            {
                List<CellRect> blocked = rooms.Select(x => x.walls).ToList();
                SpawnGuards(map, r, blocked, yardRoad.CenterCell, high);
                SpawnCrews(map, computers, high);
            }

            map.GetComponent<MapComponent_HighContactUnionStation>()?.SetStation(r);
            MapGenerator.SetVar("RectOfInterest", r);
        }

        /// <summary>A side whose outside reaches the map edge, chosen at random; south when none does.</summary>
        private static Rot4 ChooseGate(Map map, CellRect r)
        {
            List<Rot4> open = new List<Rot4>();
            foreach (Rot4 side in new[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West })
            {
                IntVec3 outside = HighContactSiteLayout.WallMiddle(r, side) + side.FacingCell * 3;
                if (outside.InBounds(map) && outside.Standable(map)
                    && map.reachability.CanReachMapEdge(outside, TraverseParms.For(TraverseMode.PassDoors)))
                {
                    open.Add(side);
                }
            }

            return open.TryRandomElement(out Rot4 gate) ? gate : Rot4.South;
        }

        /// <summary>
        /// The back row (control and radio rooms in random order, and a store when there is room) along the back
        /// wall, and one module on each side between the alley and the road: the generator room on one, an optional
        /// bunkhouse, store or garage on the other.
        /// </summary>
        private static List<Room> PlanRooms(Frame f)
        {
            List<Room> rooms = new List<Room>();
            int cu = f.L / 2;
            int back = f.D - 1 - RoomInset;
            int depth = Rand.RangeInclusive(6, 8);
            int front = back - depth + 1;

            List<Module> optional = new List<Module> { Module.Bunkhouse, Module.Store, Module.Garage }.InRandomOrder()
                .Take(Rand.RangeInclusive(1, 2)).ToList();

            // Back row.
            int span = f.L - 2 * RoomInset;
            List<(Module module, int width)> row = new List<(Module, int)> { (Module.Control, 11), (Module.Radio, 9) };
            if (optional.Contains(Module.Store) && span - 21 >= 7)
            {
                row.Add((Module.Store, Math.Min(8, span - 22)));
                optional.Remove(Module.Store);
            }

            row = row.InRandomOrder().ToList();
            int slack = span - row.Sum(x => x.width) - (row.Count - 1);
            int u = RoomInset + Rand.RangeInclusive(0, Math.Max(0, slack));
            slack -= u - RoomInset;
            foreach ((Module module, int width) in row)
            {
                rooms.Add(new Room { module = module, u0 = u, v0 = front, u1 = u + width - 1, v1 = back, face = Rot4.South });
                int gap = 1 + Rand.RangeInclusive(0, Math.Max(0, slack));
                slack -= gap - 1;
                u += width + gap;
            }

            // Sides: between the front alley and the back row, clear of the road.
            int sideFront = RoomInset + 1;
            int sideBack = front - 3;
            int sideDepth = sideBack - sideFront + 1;
            if (sideDepth >= 6)
            {
                bool generatorLeft = Rand.Bool;
                foreach (bool left in new[] { true, false })
                {
                    Module module;
                    if (left == generatorLeft)
                    {
                        module = Module.Generator;
                    }
                    else if (optional.Count > 0)
                    {
                        module = optional[0];
                        optional.RemoveAt(0);
                    }
                    else
                    {
                        continue;
                    }

                    int w = module == Module.Garage ? 8 : module == Module.Generator ? 6 : 7;
                    w = Math.Min(w, cu - GateHalf - 2 - RoomInset);
                    int h = Math.Min(sideDepth, module == Module.Bunkhouse ? 8 : 7);
                    int v0 = sideFront + Rand.RangeInclusive(0, sideDepth - h);
                    int u0 = left ? RoomInset : f.L - 1 - RoomInset - w + 1;
                    rooms.Add(new Room { module = module, u0 = u0, v0 = v0, u1 = u0 + w - 1, v1 = v0 + h - 1, face = left ? Rot4.East : Rot4.West });
                }
            }

            return rooms;
        }

        private static void BuildRoom(Map map, Frame f, Room room, Faction faction, ThingDef stuff)
        {
            room.walls = f.Rect(room.u0, room.v0, room.u1, room.v1);
            List<IntVec3> doors = new List<IntVec3>();
            bool garage = room.module == Module.Garage;
            if (room.face == Rot4.South)
            {
                doors.Add(f.At(Rand.RangeInclusive(room.u0 + 2, room.u1 - 2), room.v0));
            }
            else
            {
                int u = room.face == Rot4.East ? room.u1 : room.u0;
                int v = Rand.RangeInclusive(room.v0 + 2, room.v1 - (garage ? 4 : 2));
                doors.Add(f.At(u, v));
                if (garage)
                {
                    doors.Add(f.At(u, v + 1));
                    doors.Add(f.At(u, v + 2));
                }
            }

            foreach (IntVec3 cell in room.walls.EdgeCells)
            {
                if (doors.Contains(cell))
                {
                    // The garage has an open vehicle bay instead of doors.
                    if (!garage)
                    {
                        SpawnDoor(map, cell, stuff);
                    }
                }
                else
                {
                    HighContactSiteLayout.Spawn(map, ThingDefOf.Wall, cell, Rot4.North, faction, stuff);
                }
            }

            foreach (IntVec3 cell in room.walls.ContractedBy(1))
            {
                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            }
        }

        private void Furnish(Map map, Frame f, Room room, Faction faction, ThingDef stuff, List<Building_CrowsComputer> computers)
        {
            CellRect inside = room.walls.ContractedBy(1);
            // Powered things stand on the wall side away from the yard, close to the conduit ring.
            switch (room.module)
            {
                case Module.Control:
                    for (int i = 0; i < 4 && computerDef != null; i++)
                    {
                        IntVec3 at = f.At(room.u0 + 1 + i * 2 + 1, room.v1 - 1);
                        if (Fit(map, computerDef, at, f.Rot(Rot4.North), inside, faction, null) is Building_CrowsComputer computer)
                        {
                            computers.Add(computer);
                        }
                    }

                    break;
                case Module.Radio:
                    Fit(map, consoleDef, f.At((room.u0 + room.u1) / 2, room.v1 - 2), f.Rot(Rot4.South), inside, faction, null);
                    Fit(map, ThingDefOf.Table1x2c, f.At(room.u0 + 2, room.v0 + 2), f.Rot(Rot4.North), inside, null, stuff);
                    break;
                case Module.Generator:
                    int outer = room.face == Rot4.East ? room.u0 + 2 : room.u1 - 2;
                    foreach (int v in new[] { room.v0 + 2, room.v1 - 2 })
                    {
                        if (Fit(map, generatorDef, f.At(outer, v), f.Rot(Rot4.North), inside, faction, null) is { } generator
                            && generator.TryGetComp<CompRefuelable>() is { } fuel)
                        {
                            fuel.Refuel(fuel.Props.fuelCapacity);
                        }
                    }

                    break;
                case Module.Bunkhouse:
                    int wallU = room.face == Rot4.East ? room.u0 + 1 : room.u1 - 1;
                    for (int v = room.v0 + 1; v + 1 <= room.v1 - 1; v += 2)
                    {
                        Fit(map, ThingDefOf.Bed, f.At(wallU, v), f.Rot(room.face == Rot4.East ? Rot4.East : Rot4.West), inside, null, stuff);
                    }

                    break;
                case Module.Store:
                    foreach (IntVec3 c in inside.EdgeCells.InRandomOrder().Take(6))
                    {
                        if (Fit(map, ThingDefOf.ShelfSmall, c, Rot4.North, inside, null, stuff) != null && Rand.Chance(0.5f))
                        {
                            Thing goods = ThingMaker.MakeThing(Rand.Bool ? ThingDefOf.Steel : ThingDefOf.ComponentIndustrial);
                            goods.stackCount = goods.def == ThingDefOf.Steel ? Rand.RangeInclusive(15, 40) : Rand.RangeInclusive(1, 4);
                            GenPlace.TryPlaceThing(goods, c, map, ThingPlaceMode.Direct);
                        }
                    }

                    break;
                case Module.Garage:
                    for (int i = 0; i < 4; i++)
                    {
                        FilthMaker.TryMakeFilth(inside.RandomCell, map, ThingDefOf.Filth_OilSmear);
                    }

                    break;
            }
        }

        /// <summary>
        /// Spawns <paramref name="def"/> at or near <paramref name="at"/> where its whole footprint (and interaction cell)
        /// lies inside <paramref name="within"/> on free ground. Rotated multi-cell buildings shift by a cell or two.
        /// </summary>
        private static Thing Fit(Map map, ThingDef def, IntVec3 at, Rot4 rot, CellRect within, Faction faction, ThingDef stuff)
        {
            if (def == null)
            {
                return null;
            }

            foreach (IntVec3 c in GenRadial.RadialCellsAround(at, 2.9f, true))
            {
                CellRect footprint = GenAdj.OccupiedRect(c, rot, def.size);
                if (!footprint.FullyContainedWithin(within) || footprint.Cells.Any(x => !x.Standable(map) || x.GetEdifice(map) != null))
                {
                    continue;
                }

                if (def.hasInteractionCell)
                {
                    IntVec3 interaction = ThingUtility.InteractionCellWhenAt(def, c, rot, map);
                    if (!within.Contains(interaction) || !interaction.Standable(map))
                    {
                        continue;
                    }
                }

                return HighContactSiteLayout.Spawn(map, def, c, rot, faction, stuff);
            }

            return null;
        }

        /// <summary>
        /// Four CROWS II in the alley inside the wall: the four corners, or the two gate corners and the middle of
        /// each side wall. Each is joined to a control room computer and turned toward the middle of the compound.
        /// </summary>
        private void PlaceTurrets(Map map, Frame f, Faction faction, List<Building_CrowsComputer> computers)
        {
            if (turretDef == null)
            {
                return;
            }

            int far = f.L - 1 - TurretInset - 1;
            int back = f.D - 1 - TurretInset - 1;
            (int u, int v)[] spots = Rand.Bool
                ? new[] { (TurretInset, TurretInset), (far, TurretInset), (TurretInset, back), (far, back) }
                : new[] { (TurretInset, TurretInset), (far, TurretInset), (TurretInset, f.D / 2), (far, f.D / 2) };
            CellRect alley = f.rect.ContractedBy(TurretInset);
            IntVec3 middle = f.rect.CenterCell;
            for (int i = 0; i < spots.Length; i++)
            {
                if (Fit(map, turretDef, f.At(spots[i].u, spots[i].v), f.Rot(Rot4.North), alley, faction, null) is not Building_Crows turret)
                {
                    continue;
                }

                turret.InstallWeaponNow(turretWeapon);
                if (turret.GetComp<CompCrowsAmmo>() is { } ammo)
                {
                    ammo.Refuel(ammo.Props.fuelCapacity);
                }

                if (turret.Top != null)
                {
                    turret.Top.CurRotation = MathF.Atan2(middle.x - turret.Position.x, middle.z - turret.Position.z) * 180f / MathF.PI;
                }

                if (i < computers.Count)
                {
                    computers[i].Connect(turret);
                }
            }
        }

        /// <summary>Sandbag posts in the yard: an L of sandbags facing the gate, by the road and in the open yard.</summary>
        private void PlacePosts(Map map, Frame f, List<Room> rooms, CellRect road)
        {
            ThingDef sandbags = DefDatabase<ThingDef>.GetNamedSilentFail("Sandbags");
            if (sandbags == null)
            {
                return;
            }

            CellRect yard = f.rect.ContractedBy(RoomInset);
            List<CellRect> keepOut = rooms.Select(x => x.walls.ExpandedBy(1)).Append(road.ExpandedBy(1)).ToList();
            int cu = f.L / 2;
            int wanted = postCount.RandomInRange;
            int backFront = rooms.Where(x => x.face == Rot4.South).Select(x => x.v0).DefaultIfEmpty(f.D - 6).Min();
            List<(int u, int v)> spots = new List<(int u, int v)>();
            foreach (int v in new[] { RoomInset + 1, f.D / 2, backFront - 3 })
            {
                foreach (int offset in new[] { 3, 5, 7 })
                {
                    spots.Add((cu - GateHalf - offset, v));
                    spots.Add((cu + GateHalf + offset, v));
                }
            }

            int placed = 0;
            List<IntVec3> used = new List<IntVec3>();
            foreach ((int u, int v) in spots.InRandomOrder())
            {
                if (placed >= wanted)
                {
                    break;
                }

                bool leftOfRoad = u < cu;
                List<IntVec3> cells = new List<IntVec3> { f.At(u - 1, v), f.At(u, v), f.At(u + 1, v), f.At(leftOfRoad ? u - 1 : u + 1, v + 1) };
                if (cells.All(c => yard.Contains(c) && c.Standable(map) && c.GetEdifice(map) == null && !keepOut.Any(k => k.Contains(c)))
                    && used.All(x => x.DistanceToSquared(cells[1]) > 25))
                {
                    foreach (IntVec3 c in cells)
                    {
                        HighContactSiteLayout.Spawn(map, sandbags, c, Rot4.North);
                    }

                    used.Add(cells[1]);
                    placed++;
                }
            }
        }

        /// <summary>Doors belong to no faction, so the guards and the player's team can both open them (default).</summary>
        private static void SpawnDoor(Map map, IntVec3 cell, ThingDef stuff) =>
            HighContactSiteLayout.Spawn(map, ThingDefOf.Door, cell, Rot4.North, null, stuff);

        private Pawn MakePawn(Map map, Faction faction) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(guardKind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                mustBeCapableOfViolence: true));

        private void SpawnGuards(Map map, CellRect r, List<CellRect> rooms, IntVec3 yard, Faction faction)
        {
            CellRect inside = r.ContractedBy(2);
            List<Pawn> guards = new List<Pawn>();
            int count = guardCount.RandomInRange;
            for (int i = 0; i < count; i++)
            {
                if (!CellFinder.TryFindRandomCellInsideWith(inside, c => c.Standable(map) && !rooms.Any(x => x.Contains(c))
                        && c.GetFirstPawn(map) == null, out IntVec3 at))
                {
                    break;
                }

                guards.Add((Pawn)GenSpawn.Spawn(MakePawn(map, faction), at, map));
            }

            if (guards.Count > 0)
            {
                LordMaker.MakeNewLord(faction, new LordJob_DefendPoint(yard, 10f, 16f, false, false), map, guards);
            }
        }

        private void SpawnCrews(Map map, List<Building_CrowsComputer> computers, Faction faction)
        {
            List<Pawn> crews = new List<Pawn>();
            foreach (Building_CrowsComputer computer in computers)
            {
                IntVec3 at = computer.InteractionCell;
                if (at.InBounds(map) && at.Standable(map))
                {
                    crews.Add((Pawn)GenSpawn.Spawn(MakePawn(map, faction), at, map));
                }
            }

            if (crews.Count > 0)
            {
                LordMaker.MakeNewLord(faction, new LordJob_HighContactUnionCrews(computers), map, crews);
            }
        }
    }

    /// <summary>
    /// Remembers the radio station's outer wall on its map and draws the equipment's install zone while a wiretap
    /// still needs it (<see cref="QuestPart_HighContactUnionWiretap.InstallZone"/>).
    /// </summary>
    public sealed class MapComponent_HighContactUnionStation : MapComponent
    {
        private CellRect station = CellRect.Empty;
        private List<IntVec3> zoneCells;

        /// <summary>Set by the wiretap while its equipment is not installed; the zone is drawn only then.</summary>
        public CellRect ShownZone { get; set; } = CellRect.Empty;

        public MapComponent_HighContactUnionStation(Map map) : base(map)
        {
        }

        public CellRect Station => station;

        public void SetStation(CellRect rect) => station = rect;

        public override void MapComponentUpdate()
        {
            if (ShownZone.Area <= 0 || Find.CurrentMap != map)
            {
                zoneCells = null;
                return;
            }

            zoneCells ??= ShownZone.Cells.ToList();
            GenDraw.DrawFieldEdges(zoneCells, 2900);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref station, "station", CellRect.Empty);
        }
    }

    /// <summary>Keeps one crew member at each CROWS II computer of the radio station.</summary>
    public sealed class LordJob_HighContactUnionCrews : LordJob
    {
        public List<Building_CrowsComputer> computers = new List<Building_CrowsComputer>();

        public LordJob_HighContactUnionCrews()
        {
        }

        public LordJob_HighContactUnionCrews(IEnumerable<Building_CrowsComputer> computers)
        {
            this.computers = computers.ToList();
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            graph.AddToil(new LordToil_HighContactUnionCrews(this));
            return graph;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref computers, "computers", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                computers ??= new List<Building_CrowsComputer>();
                computers.RemoveAll(c => c == null);
            }
        }
    }

    public sealed class LordToil_HighContactUnionCrews : LordToil
    {
        public const string DutyName = "HD_HighContactUnion_OperateCrows";

        private readonly LordJob_HighContactUnionCrews job;

        public LordToil_HighContactUnionCrews(LordJob_HighContactUnionCrews job)
        {
            this.job = job;
        }

        public override void UpdateAllDuties()
        {
            DutyDef duty = DefDatabase<DutyDef>.GetNamedSilentFail(DutyName);
            List<Building_CrowsComputer> computers = job.computers.Where(c => c is { Spawned: true }).ToList();
            for (int i = 0; i < lord.ownedPawns.Count; i++)
            {
                Pawn pawn = lord.ownedPawns[i];
                pawn.mindState.duty = duty != null && computers.Count > 0
                    ? new PawnDuty(duty, computers[i % computers.Count])
                    : new PawnDuty(DutyDefOf.Defend, pawn.Position);
            }
        }
    }

    /// <summary>Duty job: sit at the duty's CROWS II computer while it can be used.</summary>
    public sealed class JobGiver_HighContactUnionOperateCrows : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (pawn.mindState.duty?.focus.Thing is not Building_CrowsComputer computer || !computer.CanUseNow
                || !CrowsControlUtility.CanOperate(pawn, computer) || !pawn.CanReserve(computer) || !pawn.CanReserve(computer.InteractionCell)
                || !pawn.CanReach(computer, PathEndMode.InteractionCell, Danger.Deadly))
            {
                return null;
            }

            return JobMaker.MakeJob(CrowsDefOf.HD_OperateCrows, computer, computer.LinkedTurret);
        }
    }

    /// <summary>Install the equipment: right-click a cell inside the station's install zone.</summary>
    public sealed class FloatMenuOptionProvider_HighContactUnionInstall : FloatMenuOptionProvider
    {
        public const string JobName = "HD_HighContactUnion_InstallAnalyzer";

        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOption(FloatMenuContext context)
        {
            Pawn actor = context.FirstSelectedPawn;
            IntVec3 cell = context.ClickedCell;
            QuestPart_HighContactUnionWiretap wiretap = QuestPart_HighContactUnionWiretap.ActiveOn(actor?.Map);
            if (wiretap == null || wiretap.Installed || !wiretap.InstallZone.Contains(cell))
            {
                return null;
            }

            string label = "HD_HighContactUnion_InstallKit".Translate();
            if (!wiretap.Carries(actor))
            {
                return new FloatMenuOption(label + ": " + "HD_HighContactUnion_InstallNeedsKit".Translate(), null);
            }

            if (!cell.Standable(actor.Map) || !actor.CanReach(cell, PathEndMode.OnCell, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
            }

            return new FloatMenuOption(label, () =>
                actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(JobName), cell), JobTag.Misc));
        }
    }

    public sealed class JobDriver_HighContactUnionInstall : JobDriver
    {
        private QuestPart_HighContactUnionWiretap Wiretap => QuestPart_HighContactUnionWiretap.ActiveOn(pawn.Map);

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => Wiretap is not { Installed: false } wiretap || !wiretap.Carries(pawn) || !wiretap.InstallZone.Contains(job.targetA.Cell));
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.OnCell);
            yield return Toils_General.Wait(Wiretap?.installTicks ?? 600).WithProgressBarToilDelay(TargetIndex.A);
            yield return Toils_General.Do(() => Wiretap?.Install(pawn));
        }
    }
}
