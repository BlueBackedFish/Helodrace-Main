using System;
using System.Collections.Generic;
using HarmonyLib;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace
{
    public enum HighContactLowRescueResult
    {
        Pending,
        /// <summary>Freed and gone off the map.</summary>
        Rescued,
        /// <summary>The site expired, or the rescue team left it without the contact.</summary>
        Failed,
        Died,
        /// <summary>Killed by the player.</summary>
        Killed
    }

    /// <summary>
    /// Step 4 / 2C, Missing Person: the Vesenica contact is held in a cell at an outlaw gang hideout. The contact is a
    /// pawn of the HIGH faction kept prisoner by the gang's faction (<see cref="HelodOutlawGangDef.gangFaction"/>); the
    /// site itself has no faction. Built like the vanilla prisoner rescue site, with the pawn carried in the site part's
    /// things until the map is generated.
    /// </summary>
    public sealed class QuestNode_Root_HighContactLowRescue : QuestNode
    {
        public SitePartDef sitePart;
        public IntRange timeoutDays = new IntRange(12, 28);
        public IntRange tileDistance = new IntRange(3, 10);

        private bool TryFindTile(out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            Map home = Find.AnyPlayerHomeMap;
            return home != null && HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, tileDistance, out tile);
        }

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Low.AllowedFlag) && sitePart != null && OutlawGangReplacement.GangFaction() != null
            && GameComponent_HighContact.HighFaction != null && TryFindTile(out _);

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Faction gang = OutlawGangReplacement.GangFaction();
            Faction high = GameComponent_HighContact.HighFaction;
            if (gang == null || high == null || !TryFindTile(out PlanetTile tile))
            {
                Log.Error("[Helodrace] HIGH contact LOW rescue passed its test run but could not be set up.");
                return;
            }

            Pawn contact = GenerateContact(high, gang, tile);
            Site site = QuestGen_Sites.GenerateSite(new[] { new SitePartDefWithParams(sitePart, new SitePartParams()) }, tile, null,
                false, null, WorldObjectDefOf.Site);
            SitePart part = site.parts[0];
            part.things = new ThingOwner<Pawn>(part, true, LookMode.Deep);
            part.things.TryAdd(contact);

            slate.Set("site", site);
            slate.Set("contact", contact);
            slate.Set("gangFaction", gang);
            string accepted = slate.Get<string>("inSignal");
            quest.AddPart(new QuestPart_SpawnWorldObject { worldObject = site, inSignal = accepted });

            string expired = QuestGen.GenerateNewSignal("HighContactLowRescueExpired");
            quest.WorldObjectTimeout(site, timeoutDays.RandomInRange * GenDate.TicksPerDay, accepted,
                QuestGenUtility.HardcodedSignalWithQuestID("site.MapGenerated"), false, new List<string> { expired });

            string rescued = QuestGen.GenerateNewSignal("HighContactLowRescued");
            string failed = QuestGen.GenerateNewSignal("HighContactLowRescueFailed");
            quest.AddPart(new QuestPart_HighContactLowRescue
            {
                inSignalEnable = accepted, contact = contact, site = site, highFaction = high,
                outSignalRescued = rescued, outSignalFailed = failed,
            });
            quest.End(QuestEndOutcome.Success, inSignal: rescued);
            quest.End(QuestEndOutcome.Fail, inSignal: failed);
            quest.End(QuestEndOutcome.Fail, inSignal: expired);
        }

        private static Pawn GenerateContact(Faction high, Faction gang, PlanetTile tile)
        {
            PawnKindDef kind = high.def.basicMemberKind ?? PawnKindDefOf.Villager;
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, high, PawnGenerationContext.NonPlayer, tile,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false));
            pawn.equipment?.DestroyAllEquipment();
            pawn.inventory?.DestroyAll();
            pawn.guest.SetGuestStatus(gang, GuestStatus.Prisoner);
            return pawn;
        }
    }

    /// <summary>
    /// Watches the contact: freed by a colonist (<see cref="Free"/>) the contact joins the player for the escape and is
    /// gone the moment it leaves the map. Fails when the team leaves the site or the map closes without the contact,
    /// and records whether a death was the player's doing.
    /// </summary>
    public sealed class QuestPart_HighContactLowRescue : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public Pawn contact;
        public Site site;
        public Faction highFaction;
        public string outSignalRescued;
        public string outSignalFailed;
        public HighContactLowRescueResult result;
        public bool freed;
        private bool mapSeen;
        private bool teamSeen;

        public static QuestPart_HighContactLowRescue ActiveFor(Pawn pawn)
        {
            if (pawn == null)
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
                    if (part is QuestPart_HighContactLowRescue rescue && rescue.contact == pawn && rescue.State == QuestPartState.Enabled
                        && rescue.result == HighContactLowRescueResult.Pending)
                    {
                        return rescue;
                    }
                }
            }

            return null;
        }

        public bool CanBeFreed => !freed && contact is { Spawned: true, Dead: false } && contact.IsPrisoner && contact.HostFaction != Faction.OfPlayer;

        /// <summary>A colonist has opened the cell: the contact comes along under the player's control.</summary>
        public void Free(Pawn rescuer)
        {
            if (!CanBeFreed)
            {
                return;
            }

            freed = true;
            contact.guest.SetGuestStatus(null);
            if (contact.Faction != Faction.OfPlayer)
            {
                contact.SetFaction(Faction.OfPlayer);
            }

            contact.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            Messages.Message("HD_HighContactLow_Freed".Translate(contact.LabelShort, rescuer?.LabelShort ?? "?"), contact,
                MessageTypeDefOf.PositiveEvent, false);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State == QuestPartState.Enabled && result == HighContactLowRescueResult.Pending && Find.TickManager.TicksGame % CheckInterval == 0)
            {
                Check();
            }
        }

        private void Check()
        {
            if (contact == null || (contact.Destroyed && !contact.Dead))
            {
                Finish(HighContactLowRescueResult.Failed);
                return;
            }

            if (contact.Dead)
            {
                return;
            }

            if (freed)
            {
                if (contact.MapHeld == null)
                {
                    SendAway();
                    Finish(HighContactLowRescueResult.Rescued);
                }

                return;
            }

            if (site != null && site.HasMap)
            {
                mapSeen = true;
                Map map = site.Map;
                if (map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Any(p => p.RaceProps.Humanlike))
                {
                    teamSeen = true;
                }
                else if (teamSeen)
                {
                    Finish(HighContactLowRescueResult.Failed);
                }
            }
            else if (mapSeen || site == null || site.Destroyed)
            {
                Finish(HighContactLowRescueResult.Failed);
            }
        }

        /// <summary>The contact has left the map with the rescuers and goes home: never a colonist.</summary>
        private void SendAway()
        {
            Caravan caravan = contact.GetCaravan();
            if (caravan != null)
            {
                caravan.RemovePawn(contact);
            }
            else
            {
                contact.holdingOwner?.Remove(contact);
            }

            if (highFaction != null && contact.Faction != highFaction)
            {
                contact.SetFaction(highFaction);
            }

            if (!contact.IsWorldPawn())
            {
                Find.WorldPawns.PassToWorld(contact, PawnDiscardDecideMode.Discard);
            }
        }

        public override void Notify_PawnKilled(Pawn pawn, DamageInfo? dinfo)
        {
            base.Notify_PawnKilled(pawn, dinfo);
            if (pawn != contact || State != QuestPartState.Enabled || result != HighContactLowRescueResult.Pending)
            {
                return;
            }

            bool byPlayer = dinfo?.Instigator?.Faction == Faction.OfPlayer;
            Finish(byPlayer ? HighContactLowRescueResult.Killed : HighContactLowRescueResult.Died);
        }

        private void Finish(HighContactLowRescueResult outcome)
        {
            result = outcome;
            Complete();
            Find.SignalManager.SendSignal(new Signal(outcome == HighContactLowRescueResult.Rescued ? outSignalRescued : outSignalFailed));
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

                if (contact is { Spawned: true })
                {
                    yield return contact;
                }
                else if (site is { Spawned: true })
                {
                    yield return site;
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref contact, "contact");
            Scribe_References.Look(ref site, "site");
            Scribe_References.Look(ref highFaction, "highFaction");
            Scribe_Values.Look(ref outSignalRescued, "outSignalRescued");
            Scribe_Values.Look(ref outSignalFailed, "outSignalFailed");
            Scribe_Values.Look(ref result, "result", HighContactLowRescueResult.Pending);
            Scribe_Values.Look(ref freed, "freed");
            Scribe_Values.Look(ref mapSeen, "mapSeen");
            Scribe_Values.Look(ref teamSeen, "teamSeen");
        }
    }

    /// <summary>
    /// The hideout: four plank buildings round a yard (a cell holding the contact, a bunkhouse, a store and a
    /// workshop), guarded by the outlaw gang. Every building belongs to no faction, so shooting them costs no goodwill
    /// with the Association the gang comes from. The cell door keeps the gang out (<see cref="MapComponent_HighContactLowHideout"/>).
    /// </summary>
    public sealed class GenStep_HighContactLowHideout : GenStep
    {
        private const int HalfWidth = 14;
        private const int HalfHeight = 11;
        private const int YardHalf = 1;

        public IntRange gangCount = new IntRange(9, 11);
        public ThingDef wallStuff;
        public TerrainDef floor;

        public override int SeedPart => 735218406;

        // Explicit bounds: in 1.7 CellRect.CenteredOn(center, x, z) takes the full width and height.
        private static CellRect RectAt(IntVec3 c) => new CellRect(c.x - HalfWidth, c.z - HalfHeight, HalfWidth * 2 + 1, HalfHeight * 2 + 1);

        public override void Generate(Map map, GenStepParams parms)
        {
            Faction gang = OutlawGangReplacement.GangFaction();
            ThingDef stuff = wallStuff ?? ThingDefOf.WoodLog;
            IntVec3 loc = HighContactSiteLayout.FindSpot(map, RectAt, 3);
            CellRect site = RectAt(loc).ClipInsideMap(map);
            HighContactSiteLayout.Clear(map, site.ExpandedBy(3));

            // Four quadrants round a yard cross; each holds one building pushed against the yard.
            int cx = site.CenterCell.x, cz = site.CenterCell.z;
            CellRect[] quadrants =
            {
                CellRect.FromLimits(site.minX, site.minZ, cx - YardHalf - 1, cz - YardHalf - 1),
                CellRect.FromLimits(cx + YardHalf + 1, site.minZ, site.maxX, cz - YardHalf - 1),
                CellRect.FromLimits(site.minX, cz + YardHalf + 1, cx - YardHalf - 1, site.maxZ),
                CellRect.FromLimits(cx + YardHalf + 1, cz + YardHalf + 1, site.maxX, site.maxZ),
            };
            List<HideoutRoom> rooms = new List<HideoutRoom> { HideoutRoom.Cell, HideoutRoom.Bunkhouse, HideoutRoom.Store, HideoutRoom.Workshop }
                .InRandomOrder().ToList();

            CellRect cell = CellRect.Empty;
            List<CellRect> buildings = new List<CellRect>();
            for (int i = 0; i < 4; i++)
            {
                CellRect q = quadrants[i];
                bool east = i % 2 == 0;  // the yard lies east of the west quadrants
                bool north = i < 2;      // and north of the south ones
                int w = Rand.RangeInclusive(7, Math.Min(11, q.Width));
                int h = Rand.RangeInclusive(6, Math.Min(9, q.Height));
                int minX = east ? q.maxX - w + 1 : q.minX;
                int minZ = north ? q.maxZ - h + 1 : q.minZ;
                CellRect walls = new CellRect(minX, minZ, w, h);

                Rot4 side = Rand.Bool ? (east ? Rot4.East : Rot4.West) : (north ? Rot4.North : Rot4.South);
                IntVec3 door = DoorOn(walls, side);
                HighContactSiteLayout.BuildRoom(map, walls, new[] { door }, stuff, null, null, floor ?? TerrainDefOf.WoodPlankFloor);
                Furnish(map, walls, door, rooms[i], stuff);
                buildings.Add(walls);
                if (rooms[i] == HideoutRoom.Cell)
                {
                    cell = walls;
                }
            }

            map.GetComponent<MapComponent_HighContactLowHideout>()?.SetCell(cell);
            IntVec3 yard = site.CenterCell;
            HighContactSiteLayout.Spawn(map, ThingDefOf.Campfire, yard + new IntVec3(Rand.Bool ? 2 : -2, 0, 0), Rot4.North);

            SitePart part = parms.sitePart;
            Pawn contact = part?.things != null && part.things.Any ? part.things.Take(part.things[0]) as Pawn : null;
            if (contact != null)
            {
                CellRect inside = cell.ContractedBy(1);
                IntVec3 at = inside.Cells.Where(c => c.Standable(map)).DefaultIfEmpty(inside.CenterCell).RandomElement();
                GenSpawn.Spawn(contact, at, map);
                MapGenerator.rootsToUnfog.Add(at);
            }

            if (gang != null)
            {
                SpawnGang(map, site, cell, yard, gang);
            }

            MapGenerator.SetVar("RectOfInterest", site);
            foreach (CellRect building in buildings)
            {
                map.fogGrid.Refog(building.ContractedBy(1));
            }
        }

        private enum HideoutRoom { Cell, Bunkhouse, Store, Workshop }

        /// <summary>A door on wall <paramref name="side"/>, away from the corners.</summary>
        private static IntVec3 DoorOn(CellRect walls, Rot4 side)
        {
            if (side == Rot4.North || side == Rot4.South)
            {
                int x = Rand.RangeInclusive(walls.minX + 2, walls.maxX - 2);
                return new IntVec3(x, 0, side == Rot4.North ? walls.maxZ : walls.minZ);
            }

            int z = Rand.RangeInclusive(walls.minZ + 2, walls.maxZ - 2);
            return new IntVec3(side == Rot4.East ? walls.maxX : walls.minX, 0, z);
        }

        /// <summary>Furniture along the walls, kept off the cell in front of the door.</summary>
        private static void Furnish(Map map, CellRect walls, IntVec3 door, HideoutRoom room, ThingDef stuff)
        {
            CellRect inside = walls.ContractedBy(1);
            bool Free(IntVec3 c) => inside.Contains(c) && c.Standable(map) && c.GetEdifice(map) == null
                && c.DistanceToSquared(door) > 2 && c.GetFirstPawn(map) == null;
            List<IntVec3> rim = inside.EdgeCells.Where(Free).InRandomOrder().ToList();

            HighContactSiteLayout.Fit(map, ThingDefOf.TorchLamp, inside.Cells.Where(Free).DefaultIfEmpty(inside.CenterCell).RandomElement(), Rot4.North, inside);
            switch (room)
            {
                case HideoutRoom.Cell:
                    // Bare: a bedroll on the floor and filth.
                    if (rim.Count > 0)
                    {
                        HighContactSiteLayout.Fit(map, ThingDefOf.Bedroll, rim[0], Rot4.North, inside, null, ThingDefOf.Cloth, 1.5f);
                    }

                    ScatterFilth(map, inside, ThingDefOf.Filth_Dirt, 4);
                    break;
                case HideoutRoom.Bunkhouse:
                    foreach (IntVec3 c in rim.Where(c => c.x == inside.minX || c.x == inside.maxX).Take(Rand.RangeInclusive(3, 5)))
                    {
                        HighContactSiteLayout.Fit(map, ThingDefOf.Bedroll, c, Rot4.North, inside, null, ThingDefOf.Cloth, 1.5f);
                    }

                    ScatterFilth(map, inside, ThingDefOf.Filth_Trash, 3);
                    break;
                case HideoutRoom.Store:
                    foreach (IntVec3 c in rim.Take(Rand.RangeInclusive(3, 5)))
                    {
                        Thing shelf = HighContactSiteLayout.Fit(map, ThingDefOf.ShelfSmall, c, Rot4.North, inside, null, stuff, 0f);
                        if (shelf != null && Rand.Chance(0.6f))
                        {
                            Thing goods = ThingMaker.MakeThing(Rand.Bool ? ThingDefOf.WoodLog : ThingDefOf.Steel);
                            goods.stackCount = Rand.RangeInclusive(10, 30);
                            GenPlace.TryPlaceThing(goods, c, map, ThingPlaceMode.Direct);
                        }
                    }

                    break;
                case HideoutRoom.Workshop:
                    IntVec3 middle = inside.CenterCell;
                    if (inside.Width >= 4 && inside.Height >= 4)
                    {
                        HighContactSiteLayout.Fit(map, ThingDefOf.Table2x2c, middle, Rot4.North, inside, null, stuff, 1.5f);
                        foreach (IntVec3 c in new[] { middle + new IntVec3(-1, 0, 0), middle + new IntVec3(2, 0, 1) })
                        {
                            if (Free(c))
                            {
                                HighContactSiteLayout.Fit(map, ThingDefOf.DiningChair, c, Rot4.East, inside, null, stuff, 0f);
                            }
                        }
                    }

                    ScatterFilth(map, inside, ThingDefOf.Filth_Trash, 2);
                    break;
            }
        }

        private static void ScatterFilth(Map map, CellRect inside, ThingDef filth, int count)
        {
            for (int i = 0; i < count; i++)
            {
                IntVec3 c = inside.RandomCell;
                if (c.Standable(map))
                {
                    FilthMaker.TryMakeFilth(c, map, filth);
                }
            }
        }

        private void SpawnGang(Map map, CellRect site, CellRect cell, IntVec3 yard, Faction gang)
        {
            List<Pawn> spawned = new List<Pawn>();
            CellRect keepOut = cell.ExpandedBy(1);
            foreach (Pawn pawn in OutlawGangReplacement.Generate(gang, map.Tile, gangCount.RandomInRange))
            {
                if (CellFinder.TryFindRandomCellNear(yard, map, 14,
                        c => site.Contains(c) && c.Standable(map) && !keepOut.Contains(c) && c.GetFirstPawn(map) == null
                            && map.reachability.CanReach(c, yard, PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors)), out IntVec3 at))
                {
                    GenSpawn.Spawn(pawn, at, map);
                    spawned.Add(pawn);
                }
                else
                {
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
                }
            }

            if (spawned.Count > 0)
            {
                LordMaker.MakeNewLord(gang, new LordJob_DefendPoint(yard, 10f, 16f, false, true), map, spawned);
            }
        }
    }

    /// <summary>
    /// Remembers the hideout cell on its map. Only the player's people may open its door, so the gang keeps to the
    /// yard and the other buildings instead of wandering through the cell.
    /// </summary>
    public sealed class MapComponent_HighContactLowHideout : MapComponent
    {
        // Door checks run during pathfinding, so maps with a cell are looked up directly.
        private static readonly Dictionary<Map, MapComponent_HighContactLowHideout> active = new Dictionary<Map, MapComponent_HighContactLowHideout>();

        private CellRect cell = CellRect.Empty;

        public MapComponent_HighContactLowHideout(Map map) : base(map)
        {
        }

        public static MapComponent_HighContactLowHideout On(Map map) =>
            map != null && active.Count > 0 && active.TryGetValue(map, out MapComponent_HighContactLowHideout hideout) ? hideout : null;

        public void SetCell(CellRect rect)
        {
            cell = rect;
            if (cell.Area > 0)
            {
                active[map] = this;
            }
        }

        public bool Keeps(Building_Door door, Pawn pawn) => pawn.Faction != Faction.OfPlayer && cell.Contains(door.Position);

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            if (cell.Area > 0)
            {
                active[map] = this;
            }
        }

        public override void MapRemoved()
        {
            base.MapRemoved();
            active.Remove(map);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref cell, "cell", CellRect.Empty);
        }
    }

    [HarmonyPatch(typeof(Building_Door), nameof(Building_Door.PawnCanOpen))]
    public static class Patch_HighContactLowCellDoor
    {
        public static void Postfix(Building_Door __instance, Pawn p, ref bool __result)
        {
            if (__result && p != null && MapComponent_HighContactLowHideout.On(__instance.Map) is { } hideout
                && hideout.Keeps(__instance, p))
            {
                __result = false;
            }
        }
    }

    public sealed class FloatMenuOptionProvider_HighContactLowFree : FloatMenuOptionProvider
    {
        public const string JobName = "HD_HighContactLow_FreeContact";

        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            QuestPart_HighContactLowRescue rescue = QuestPart_HighContactLowRescue.ActiveFor(clickedPawn);
            if (rescue == null || !rescue.CanBeFreed)
            {
                return null;
            }

            Pawn actor = context.FirstSelectedPawn;
            string label = "HD_HighContactLow_FreeContact".Translate(clickedPawn.LabelShort);
            if (!actor.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
            }

            return new FloatMenuOption(label, () =>
                actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(JobName), clickedPawn), JobTag.Misc));
        }
    }

    public sealed class JobDriver_HighContactLowFree : JobDriver
    {
        private Pawn Contact => (Pawn)job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Do(() => QuestPart_HighContactLowRescue.ActiveFor(Contact)?.Free(pawn));
        }
    }
}
