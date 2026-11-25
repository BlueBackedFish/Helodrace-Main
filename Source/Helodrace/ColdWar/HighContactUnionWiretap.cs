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
    /// (<see cref="GenStep_HighContactUnionStation"/>). A colonist carrying the equipment installs it at the station's
    /// signal console, and the team must leave the map without being detected. Detection uses the reconnaissance
    /// quest's rules (<see cref="CovertDetection"/>), with the station's CROWS II cameras as extra observers.
    /// </summary>
    public sealed class QuestNode_Root_HighContactUnionWiretap : QuestNode
    {
        public SitePartDef sitePart;
        public ThingDef kitDef;
        public ThingDef consoleDef;
        public IntRange tileDistance = new IntRange(4, 12);
        public IntRange timeoutDays = new IntRange(15, 25);
        public int installTicks = 600;
        public float cameraRange = 30f;
        public float cameraConeDegrees = 90f;

        private static bool TryFindTile(IntRange distance, out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            Map home = HighContactRoute_Empire.HomeMap();
            return home != null && TileFinder.TryFindNewSiteTile(out tile, home.Tile, distance.min, distance.max);
        }

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Union.AllowedFlag) && sitePart != null && kitDef != null && consoleDef != null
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
                inSignalEnable = accepted, site = site, kit = kit, highFaction = high, consoleDef = consoleDef,
                installTicks = installTicks, cameraRange = cameraRange, cameraConeDegrees = cameraConeDegrees,
                outSignalSuccess = succeeded, outSignalFail = failed,
            });
            quest.End(QuestEndOutcome.Success, inSignal: succeeded);
            quest.End(QuestEndOutcome.Fail, inSignal: failed);
            quest.End(QuestEndOutcome.Fail, inSignal: expired);
        }
    }

    /// <summary>
    /// Watches the wiretap. Fails when the team is detected, attacks anyone, loses the equipment, or leaves the
    /// station before installing it; succeeds when the team leaves after installing it, still unseen.
    /// </summary>
    public sealed class QuestPart_HighContactUnionWiretap : QuestPartActivable
    {
        private const int Interval = 60;
        private const int ScanEvery = 4;
        private const int ConsoleUnfogRadius = 4;

        public Site site;
        public Thing kit;
        public Faction highFaction;
        public ThingDef consoleDef;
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

        public static QuestPart_HighContactUnionWiretap ActiveFor(Thing console)
        {
            if (console?.Map == null)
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
                        && wiretap.Map == console.Map && console.def == wiretap.consoleDef)
                    {
                        return wiretap;
                    }
                }
            }

            return null;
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
                MarkConsole(map);
                lastCheckTick = tick;
            }

            bool fired = players.Any(p => p.mindState.lastAttackTargetTick > lastCheckTick);
            lastCheckTick = tick;
            if (fired)
            {
                Fail("HD_HighContactUnion_FailFired", true);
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

        private Thing Console(Map map) => consoleDef == null ? null : map.listerThings.ThingsOfDef(consoleDef).FirstOrDefault();

        private void MarkConsole(Map map)
        {
            Thing console = Console(map);
            if (console == null)
            {
                return;
            }

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(console.Position, ConsoleUnfogRadius, true))
            {
                if (cell.InBounds(map))
                {
                    map.fogGrid.Unfog(cell);
                }
            }

            Find.LetterStack.ReceiveLetter("HD_HighContactUnion_ConsoleLabel".Translate(),
                "HD_HighContactUnion_ConsoleText".Translate(console.LabelShort, kit?.LabelShort ?? "?"),
                LetterDefOf.NeutralEvent, new LookTargets(console), null, quest);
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
                map != null && Console(map) is { } console ? new LookTargets(console) : LookTargets.Invalid, null, quest);
            Find.SignalManager.SendSignal(new Signal(outSignalFail));
            Complete();
        }

        public override void Cleanup()
        {
            base.Cleanup();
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
            State == QuestPartState.Enabled && !finished && arrived && Map != null && Console(Map) is { } console
                ? AlertReport.CulpritIs(console) : AlertReport.Inactive;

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
            Scribe_Defs.Look(ref consoleDef, "consoleDef");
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
    /// The Vesenica radio station: a paved compound inside an outer wall, its main gate a wide vehicle entrance with a
    /// pedestrian door beside it. Along the north side stand a control room with one computer for each CROWS II and a
    /// radio room with the signal console where the equipment goes. Four CROWS II, two chemfuel generators and a
    /// conduit ring inside the wall; riflemen on guard and a crew at every computer.
    /// </summary>
    public sealed class GenStep_HighContactUnionStation : GenStep_Scatterer
    {
        private const int HalfWidth = 16;
        private const int HalfHeight = 13;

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

        [Unsaved] private bool placed;

        public override int SeedPart => 520447193;

        private static CellRect RectAt(IntVec3 c) => CellRect.CenteredOn(c, HalfWidth, HalfHeight);

        public override void Generate(Map map, GenStepParams parms)
        {
            placed = false;
            base.Generate(map, parms);
            if (!placed)
            {
                ScatterAt(map.Center, map, parms);
            }
        }

        protected override bool CanScatterAt(IntVec3 c, Map map) =>
            base.CanScatterAt(c, map) && RectAt(c).FullyContainedWithin(new CellRect(0, 0, map.Size.x, map.Size.z).ContractedBy(6));

        protected override void ScatterAt(IntVec3 loc, Map map, GenStepParams parms, int count = 1)
        {
            placed = true;
            Faction high = map.ParentFaction ?? GameComponent_HighContact.HighFaction;
            CellRect r = RectAt(loc).ClipInsideMap(map);
            int cx = r.CenterCell.x;
            int cz = r.CenterCell.z;
            ThingDef stuff = wallStuff ?? ThingDefOf.Steel;

            Clear(map, r);

            // Outer wall with the main gate in the south: a five-cell vehicle entrance and a door beside it.
            foreach (IntVec3 cell in r.EdgeCells)
            {
                if (cell.z == r.minZ && Math.Abs(cell.x - cx) <= 2)
                {
                    continue;
                }

                if (cell.z == r.minZ && cell.x == cx + 4)
                {
                    SpawnDoor(map, cell, stuff);
                    continue;
                }

                Spawn(map, ThingDefOf.Wall, cell, Rot4.North, high, stuff);
            }

            // Conduit ring one cell inside the wall; every powered building stands within reach of it.
            if (conduitDef != null)
            {
                foreach (IntVec3 cell in r.ContractedBy(1).EdgeCells)
                {
                    Spawn(map, conduitDef, cell, Rot4.North, high);
                }
            }

            int top = r.maxZ - 3;
            CellRect control = new CellRect(cx - 12, top - 6, 11, 7);
            CellRect radio = new CellRect(cx + 2, top - 6, 9, 7);
            BuildRoom(map, control, new IntVec3(cx - 7, 0, control.minZ), high, stuff);
            BuildRoom(map, radio, new IntVec3(cx + 6, 0, radio.minZ), high, stuff);

            if (consoleDef != null)
            {
                Spawn(map, consoleDef, new IntVec3(cx + 6, 0, top - 2), Rot4.North, high);
            }

            if (generatorDef != null)
            {
                foreach (IntVec3 at in new[] { new IntVec3(r.minX + 3, 0, r.minZ + 7), new IntVec3(r.minX + 3, 0, r.minZ + 10) })
                {
                    Thing generator = Spawn(map, generatorDef, at, Rot4.North, high);
                    if (generator.TryGetComp<CompRefuelable>() is { } fuel)
                    {
                        fuel.Refuel(fuel.Props.fuelCapacity);
                    }
                }
            }

            List<Building_CrowsComputer> computers = new List<Building_CrowsComputer>();
            IntVec3[] turretCells =
            {
                new IntVec3(r.minX + 3, 0, r.minZ + 3), new IntVec3(r.maxX - 4, 0, r.minZ + 3),
                new IntVec3(r.minX + 3, 0, cz + 2), new IntVec3(r.maxX - 4, 0, cz + 2),
            };
            for (int i = 0; i < turretCells.Length && turretDef != null && computerDef != null; i++)
            {
                Building_Crows turret = Spawn(map, turretDef, turretCells[i], Rot4.North, high) as Building_Crows;
                Building_CrowsComputer computer = Spawn(map, computerDef, new IntVec3(cx - 11 + 2 * i, 0, top - 1), Rot4.North, high)
                    as Building_CrowsComputer;
                if (turret == null || computer == null)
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
                    turret.Top.CurRotation = MathF.Atan2(cx - turret.Position.x, cz - turret.Position.z) * 180f / MathF.PI;
                }

                computer.Connect(turret);
                computers.Add(computer);
            }

            if (high != null && guardKind != null)
            {
                SpawnGuards(map, r, control, radio, high);
                SpawnCrews(map, computers, high);
            }

            MapGenerator.SetVar("RectOfInterest", r);
        }

        private void Clear(Map map, CellRect r)
        {
            TerrainDef paving = floor ?? TerrainDefOf.Soil;
            foreach (IntVec3 cell in r.ExpandedBy(1).ClipInsideMap(map))
            {
                foreach (Thing thing in cell.GetThingList(map).ToList())
                {
                    if (thing is not Pawn && thing.def.destroyable)
                    {
                        thing.Destroy();
                    }
                }

                map.roofGrid.SetRoof(cell, null);
                if (r.Contains(cell))
                {
                    map.terrainGrid.SetTerrain(cell, paving);
                }
            }
        }

        private static void BuildRoom(Map map, CellRect walls, IntVec3 door, Faction faction, ThingDef stuff)
        {
            foreach (IntVec3 cell in walls.EdgeCells)
            {
                if (cell == door)
                {
                    SpawnDoor(map, cell, stuff);
                }
                else
                {
                    Spawn(map, ThingDefOf.Wall, cell, Rot4.North, faction, stuff);
                }
            }

            foreach (IntVec3 cell in walls.ContractedBy(1))
            {
                map.roofGrid.SetRoof(cell, RoofDefOf.RoofConstructed);
            }
        }

        /// <summary>Doors belong to no faction, so the guards and the player's team can both open them (default).</summary>
        private static void SpawnDoor(Map map, IntVec3 cell, ThingDef stuff) =>
            GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, stuff), cell, map, Rot4.North);

        private static Thing Spawn(Map map, ThingDef def, IntVec3 cell, Rot4 rot, Faction faction, ThingDef stuff = null)
        {
            Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
            if (faction != null && def.CanHaveFaction)
            {
                thing.SetFaction(faction);
            }

            return GenSpawn.Spawn(thing, cell, map, rot);
        }

        private Pawn MakePawn(Map map, Faction faction) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(guardKind, faction, PawnGenerationContext.NonPlayer, map.Tile,
                mustBeCapableOfViolence: true));

        private void SpawnGuards(Map map, CellRect r, CellRect control, CellRect radio, Faction faction)
        {
            CellRect yard = r.ContractedBy(2);
            List<Pawn> guards = new List<Pawn>();
            int count = guardCount.RandomInRange;
            for (int i = 0; i < count; i++)
            {
                if (!CellFinder.TryFindRandomCellInsideWith(yard, c => c.Standable(map) && !control.Contains(c) && !radio.Contains(c)
                        && c.GetFirstPawn(map) == null, out IntVec3 at))
                {
                    break;
                }

                guards.Add((Pawn)GenSpawn.Spawn(MakePawn(map, faction), at, map));
            }

            if (guards.Count > 0)
            {
                LordMaker.MakeNewLord(faction, new LordJob_DefendPoint(r.CenterCell, 10f, 16f, false, false), map, guards);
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

    public sealed class FloatMenuOptionProvider_HighContactUnionInstall : FloatMenuOptionProvider
    {
        public const string JobName = "HD_HighContactUnion_InstallAnalyzer";

        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(Thing clickedThing, FloatMenuContext context)
        {
            QuestPart_HighContactUnionWiretap wiretap = QuestPart_HighContactUnionWiretap.ActiveFor(clickedThing);
            if (wiretap == null || wiretap.Installed)
            {
                return null;
            }

            Pawn actor = context.FirstSelectedPawn;
            string label = "HD_HighContactUnion_InstallKit".Translate(clickedThing.LabelShort);
            if (!wiretap.Carries(actor))
            {
                return new FloatMenuOption(label + ": " + "HD_HighContactUnion_InstallNeedsKit".Translate(), null);
            }

            if (!actor.CanReach(clickedThing, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
            }

            return new FloatMenuOption(label, () =>
                actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(JobName), clickedThing), JobTag.Misc));
        }
    }

    public sealed class JobDriver_HighContactUnionInstall : JobDriver
    {
        private QuestPart_HighContactUnionWiretap Wiretap => QuestPart_HighContactUnionWiretap.ActiveFor(job.targetA.Thing);

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOn(() => Wiretap is not { Installed: false } wiretap || !wiretap.Carries(pawn));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(Wiretap?.installTicks ?? 600, TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
            yield return Toils_General.Do(() => Wiretap?.Install(pawn));
        }
    }
}
