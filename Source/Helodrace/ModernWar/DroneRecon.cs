using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Texture2D = UnityEngine.Texture2D;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    /// <summary>
    /// Long-range reconnaissance of the two small drones (the RQ-11 Raven and the FPV drone): the drone flies off its map to
    /// a world tile right next to its own, looks around for a while, flies back and the operator gets a report of what lies
    /// there. Only adjacent tiles can be chosen. The trip is paid for with the drone's battery, so it needs enough left for
    /// the whole trip. All figures are world/tick units [game].
    /// </summary>
    public static class DroneRecon
    {
        public const string RavenTransitDefName = "HD_ReconTransit_Raven";
        public const string FpvTransitDefName = "HD_ReconTransit_Fpv";
        /// <summary>Flight time to the next tile, ticks (0.5 in-game hours).</summary>
        public const int TransitTicksPerTile = 1250;
        /// <summary>Time spent looking round over the tile, ticks (0.35 in-game hours).</summary>
        public const int ObserveTicks = 875;
        /// <summary>A returning drone is caught by its operator within this many cells of where it lands.</summary>
        public const float CatchDistance = 3f;

        /// <summary>Battery a trip needs: there, the observation and back.</summary>
        public static int TripTicks => TransitTicksPerTile * 2 + ObserveTicks;

        public static bool IsAdjacent(PlanetTile from, PlanetTile to)
        {
            if (!from.Valid || !to.Valid || from == to || from.Layer != to.Layer)
            {
                return false;
            }

            List<PlanetTile> neighbors = new List<PlanetTile>();
            Find.WorldGrid.GetTileNeighbors(from, neighbors);
            return neighbors.Contains(to);
        }

        /// <summary>Why the drone cannot be sent to <paramref name="tile"/>, or null if it can.</summary>
        public static string RejectReason(PlanetTile origin, int batteryTicks, PlanetTile tile)
        {
            if (!origin.Valid || !tile.Valid)
            {
                return "HD_Recon_NoTile".Translate();
            }

            if (tile == origin)
            {
                return "HD_Recon_Here".Translate();
            }

            if (!IsAdjacent(origin, tile))
            {
                return "HD_Recon_NotAdjacent".Translate();
            }

            if (batteryTicks < TripTicks)
            {
                return "HD_Recon_Battery".Translate(TripTicks.ToStringTicksToPeriod(), batteryTicks.ToStringTicksToPeriod());
            }

            return null;
        }

        /// <summary>Opens the world map to choose the adjacent tile to scout; <paramref name="depart"/> runs with the chosen tile.</summary>
        public static void BeginTargeting(Map map, int batteryTicks, Action<PlanetTile> depart)
        {
            if (map != null)
            {
                BeginTargeting(map.Tile, batteryTicks, depart);
            }
        }

        /// <summary>The same from any world tile, such as the tile a caravan stands on.</summary>
        public static void BeginTargeting(PlanetTile origin, int batteryTicks, Action<PlanetTile> depart)
        {
            if (!origin.Valid)
            {
                return;
            }

            CameraJumper.TryJump(new GlobalTargetInfo(origin));
            Find.WorldTargeter.BeginTargeting(target =>
            {
                string reason = RejectReason(origin, batteryTicks, target.Tile);
                if (reason != null)
                {
                    Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                    return false;
                }

                depart(target.Tile);
                return true;
            }, true, closeWorldTabWhenFinished: false, extraLabelGetter: target =>
            {
                string reason = RejectReason(origin, batteryTicks, target.Tile);
                if (reason != null)
                {
                    return reason.Colorize(ColoredText.WarningColor);
                }

                return "HD_Recon_Trip".Translate(TripTicks.ToStringTicksToPeriod(), batteryTicks.ToStringTicksToPeriod());
            });
        }

        /// <summary>Takes the carried drone off its map into a world object flying to the tile.</summary>
        public static void Depart(Thing carried, bool fromItem, Pawn operatorPawn, Map map, IntVec3 launchCell, PlanetTile target)
        {
            if (map == null || !Launch(carried, fromItem, operatorPawn, map.Tile, launchCell, null, target))
            {
                FallBackHome(carried, fromItem, operatorPawn, map, launchCell);
            }
        }

        private static bool Launch(Thing carried, bool fromItem, Pawn operatorPawn, PlanetTile homeTile, IntVec3 launchCell, Caravan caravan, PlanetTile target)
        {
            bool raven = !(carried is Building_FpvDrone);
            WorldObjectDef def = DefDatabase<WorldObjectDef>.GetNamedSilentFail(raven ? RavenTransitDefName : FpvTransitDefName);
            if (def == null)
            {
                Log.ErrorOnce("Helodrace: drone reconnaissance world object def is missing.", 97160411);
                return false;
            }

            HelodDroneRecon recon = (HelodDroneRecon)WorldObjectMaker.MakeWorldObject(def);
            recon.Tile = homeTile;
            recon.SetFaction(operatorPawn?.Faction ?? caravan?.Faction ?? carried.Faction ?? Faction.OfPlayer);
            recon.Begin(carried, fromItem, operatorPawn, homeTile, launchCell, target, caravan);
            Find.WorldObjects.Add(recon);
            Messages.Message("HD_Recon_Departed".Translate(carried.LabelNoCount, TripTicks.ToStringTicksToPeriod()), recon,
                MessageTypeDefOf.NeutralEvent, false);
            return true;
        }

        /// <summary>A caravan's drone is away on a reconnaissance: the caravan cannot move until it is back.</summary>
        public static bool IsReconActive(Caravan caravan)
        {
            if (caravan == null)
            {
                return false;
            }

            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
            {
                if (worldObject is HelodDroneRecon recon && recon.HomeCaravan == caravan)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The drone a pawn carries that can scout: a packed FPV drone, or an RQ-11 Raven.</summary>
        public static Thing CarriedDrone(Pawn pawn, bool fpv)
        {
            if (pawn?.inventory == null)
            {
                return null;
            }

            if (fpv)
            {
                return FpvLaunchMenu.CarriedFpv(pawn);
            }

            ThingDef ravenDef = DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.ItemDefName);
            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (thing.def == ravenDef)
                {
                    return thing;
                }
            }

            return null;
        }

        /// <summary>
        /// Sends a caravan pawn's drone from the world map: the Raven item, or the packed FPV drone with the chosen module
        /// and round from the pawn's inventory (no fiber: a drone trailing fiber cannot leave). The caravan stops and waits.
        /// </summary>
        public static bool DepartFromCaravan(Caravan caravan, Pawn pawn, bool fpv, FpvModule module, ThingDef round, PlanetTile target)
        {
            Thing item = CarriedDrone(pawn, fpv);
            if (caravan == null || item == null || IsReconActive(caravan) || !IsAdjacent(caravan.Tile, target))
            {
                return false;
            }

            Thing carried;
            if (fpv)
            {
                MinifiedThing packed = (MinifiedThing)item;
                Building_FpvDrone frame = (Building_FpvDrone)packed.InnerThing;
                ThingDef moduleDef = FpvModules.ItemDef(module);
                bool roundLoaded = module == FpvModule.MortarDrop && round != null;
                if (module != FpvModule.None && (moduleDef == null || CountCarried(pawn, moduleDef) < 1) || roundLoaded && CountCarried(pawn, round) < 1)
                {
                    return false;
                }

                pawn.inventory.innerContainer.Remove(packed);
                packed.GetDirectlyHeldThings().Remove(frame);
                packed.Destroy(DestroyMode.Vanish);
                if (module != FpvModule.None)
                {
                    TakeCarried(pawn, moduleDef, 1);
                }

                if (roundLoaded)
                {
                    TakeCarried(pawn, round, 1);
                }

                if (frame.Faction == null)
                {
                    frame.SetFactionDirect(pawn.Faction);
                }

                frame.SetFitting(module, false, round, roundLoaded ? 1 : 0);
                carried = frame;
            }
            else
            {
                carried = item.stackCount > 1 ? item.SplitOff(1) : item;
                pawn.inventory.innerContainer.Remove(carried);
            }

            caravan.pather.StopDead();
            return Launch(carried, fpv, pawn, caravan.Tile, IntVec3.Invalid, caravan, target);
        }

        /// <summary>Gives a returned item (and the module and round of a returned FPV drone) back to the caravan.</summary>
        public static void ReturnToCaravan(Thing carried, Caravan caravan)
        {
            if (carried is Building_FpvDrone frame)
            {
                foreach (Thing thing in FpvDrone.Unpack(frame))
                {
                    CaravanInventoryUtility.GiveThing(caravan, thing);
                }
            }
            else
            {
                CaravanInventoryUtility.GiveThing(caravan, carried);
            }
        }

        private static void FallBackHome(Thing carried, bool fromItem, Pawn operatorPawn, Map map, IntVec3 launchCell)
        {
            if (map == null)
            {
                return;
            }

            ReturnHome(carried, fromItem, operatorPawn, map, launchCell);
        }

        /// <summary>Sets a returning drone back down on its home map where it launched.</summary>
        public static void ReturnHome(Thing carried, bool fromItem, Pawn operatorPawn, Map map, IntVec3 launchCell)
        {
            if (carried is Building_FpvDrone)
            {
                FpvDrone.Recover(carried, fromItem, operatorPawn, map, launchCell, Rot4.North, false);
            }
            else
            {
                HandBack(carried, operatorPawn, map, launchCell);
            }
        }

        // ---- Inventory helpers ----------------------------------------------------------------------------------

        public static int CountCarried(Pawn pawn, ThingDef def)
        {
            int total = 0;
            if (pawn?.inventory == null || def == null)
            {
                return 0;
            }

            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (thing.def == def)
                {
                    total += thing.stackCount;
                }
            }

            return total;
        }

        public static void TakeCarried(Pawn pawn, ThingDef def, int count)
        {
            ThingOwner<Thing> container = pawn.inventory.innerContainer;
            for (int i = container.Count - 1; i >= 0 && count > 0; i--)
            {
                Thing thing = container[i];
                if (thing.def != def)
                {
                    continue;
                }

                int take = Math.Min(count, thing.stackCount);
                container.Take(thing, take).Destroy(DestroyMode.Vanish);
                count -= take;
            }
        }

        /// <summary>Gives a returned item to the operator when they are standing close, else sets it down near <paramref name="near"/>.</summary>
        public static void HandBack(Thing thing, Pawn pawn, Map map, IntVec3 near)
        {
            if (thing == null || map == null)
            {
                return;
            }

            bool caught = pawn != null && pawn.Spawned && pawn.Map == map && !pawn.Dead && !pawn.Downed && pawn.inventory != null
                && pawn.Position.InHorDistOf(near, CatchDistance);
            if (!(caught && pawn.inventory.innerContainer.TryAdd(thing)))
            {
                GenPlace.TryPlaceThing(thing, near, map, ThingPlaceMode.Near);
            }
        }

        public static void HandBack(ThingDef def, int count, Pawn pawn, Map map, IntVec3 near)
        {
            if (def == null || count <= 0)
            {
                return;
            }

            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            HandBack(thing, pawn, map, near);
        }

        // ---- Report ---------------------------------------------------------------------------------------------

        /// <summary>What the drone saw over the tile: ground, climate and every place or party on it.</summary>
        public static string Report(PlanetTile tile, WorldObject exclude)
        {
            StringBuilder text = new StringBuilder();
            Tile info = Find.WorldGrid[tile];
            text.AppendLine("HD_Recon_Report_Ground".Translate(info.PrimaryBiome.LabelCap, info.hilliness.GetLabelCap()).Resolve());
            text.AppendLine("HD_Recon_Report_Temperature".Translate(info.temperature.ToStringTemperature("F0")).Resolve());
            int found = 0;
            foreach (WorldObject worldObject in Find.WorldObjects.ObjectsAt(tile))
            {
                if (worldObject == exclude || worldObject is HelodDroneRecon)
                {
                    continue;
                }

                found++;
                string faction = worldObject.Faction != null ? " (" + worldObject.Faction.Name + ")" : "";
                text.AppendLine("HD_Recon_Report_Object".Translate(worldObject.LabelCap, faction).Resolve());
            }

            if (found == 0)
            {
                text.AppendLine("HD_Recon_Report_Empty".Translate().Resolve());
            }

            return text.ToString().TrimEnd();
        }
    }

    /// <summary>
    /// An RQ-11 or an FPV drone crossing to an adjacent world tile and back (<see cref="DroneRecon"/>). It looks over the tile
    /// for a while, sends a report, then flies home and lands where it was launched. If its home map has closed meanwhile
    /// the drone is lost.
    /// </summary>
    public class HelodDroneRecon : WorldObject, IThingHolder
    {
        private enum Phase
        {
            Out,
            Observe,
            Back
        }

        private ThingOwner<Thing> aircraft;
        private bool fromItem;
        private Pawn operatorPawn;
        private PlanetTile homeTile = PlanetTile.Invalid;
        private IntVec3 launchCell = IntVec3.Invalid;
        private PlanetTile targetTile = PlanetTile.Invalid;
        private Caravan homeCaravan;
        private Phase phase;
        private int phaseTicks;
        private int phaseLength;

        public HelodDroneRecon()
        {
            aircraft = new ThingOwner<Thing>(this, LookMode.Deep, false);
        }

        /// <summary>The caravan that sent it from the world map (it waits for the drone); null for one sent from a map.</summary>
        public Caravan HomeCaravan => homeCaravan;
        private Thing Carried => aircraft.Count > 0 ? aircraft[0] : null;
        private int TicksLeft
        {
            get
            {
                int left = Math.Max(0, phaseLength - phaseTicks);
                switch (phase)
                {
                    case Phase.Out:
                        return left + DroneRecon.ObserveTicks + DroneRecon.TransitTicksPerTile;
                    case Phase.Observe:
                        return left + DroneRecon.TransitTicksPerTile;
                    default:
                        return left;
                }
            }
        }

        public ThingOwner GetDirectlyHeldThings() => aircraft;

        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());

        public void Begin(Thing carried, bool item, Pawn pawn, PlanetTile home, IntVec3 cell, PlanetTile target, Caravan caravan)
        {
            homeCaravan = caravan;
            aircraft.TryAdd(carried);
            fromItem = item;
            operatorPawn = pawn;
            homeTile = home;
            launchCell = cell;
            targetTile = target;
            SetPhase(Phase.Out, DroneRecon.TransitTicksPerTile);
        }

        private void SetPhase(Phase next, int length)
        {
            phase = next;
            phaseTicks = 0;
            phaseLength = length;
            // Over the neighbouring tile while it observes; the leg tiles are interpolated in DrawPos.
            Tile = next == Phase.Observe ? targetTile : next == Phase.Out ? homeTile : targetTile;
        }

        public override UnityEngine.Vector3 DrawPos
        {
            get
            {
                Vector3 start = Find.WorldGrid.GetTileCenter(homeTile).ToNative();
                Vector3 end = Find.WorldGrid.GetTileCenter(targetTile).ToNative();
                float share;
                switch (phase)
                {
                    case Phase.Out:
                        share = phaseLength <= 0 ? 1f : Math.Clamp(phaseTicks / (float)phaseLength, 0f, 1f);
                        break;
                    case Phase.Back:
                        share = phaseLength <= 0 ? 0f : 1f - Math.Clamp(phaseTicks / (float)phaseLength, 0f, 1f);
                        break;
                    default:
                        share = 1f;
                        break;
                }

                Vector3 point = Vector3.Lerp(start, end, share);
                if (point.LengthSquared() > 1e-6f)
                {
                    point = Vector3.Normalize(point) * start.Length();
                }

                return point.ToGame();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref aircraft, "aircraft", this);
            Scribe_Values.Look(ref fromItem, "fromItem");
            Scribe_References.Look(ref homeCaravan, "homeCaravan");
            Scribe_References.Look(ref operatorPawn, "operatorPawn");
            Scribe_Values.Look(ref homeTile, "homeTile", PlanetTile.Invalid);
            Scribe_Values.Look(ref launchCell, "launchCell", IntVec3.Invalid);
            Scribe_Values.Look(ref targetTile, "targetTile", PlanetTile.Invalid);
            Scribe_Values.Look(ref phase, "phase");
            Scribe_Values.Look(ref phaseTicks, "phaseTicks");
            Scribe_Values.Look(ref phaseLength, "phaseLength");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && aircraft == null)
            {
                aircraft = new ThingOwner<Thing>(this, LookMode.Deep, false);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (Carried == null)
            {
                Destroy();
                return;
            }

            if (++phaseTicks < phaseLength)
            {
                return;
            }

            switch (phase)
            {
                case Phase.Out:
                    SetPhase(Phase.Observe, DroneRecon.ObserveTicks);
                    break;
                case Phase.Observe:
                    SendReport();
                    SetPhase(Phase.Back, DroneRecon.TransitTicksPerTile);
                    break;
                default:
                    Arrive();
                    break;
            }
        }

        private void SendReport()
        {
            string label = "HD_Recon_Report_Label".Translate(Carried.LabelNoCount).ToString();
            Find.LetterStack.ReceiveLetter(label, DroneRecon.Report(targetTile, this), LetterDefOf.NeutralEvent, new GlobalTargetInfo(targetTile));
        }

        private void Arrive()
        {
            Thing carried = Carried;
            if (homeCaravan != null)
            {
                aircraft.Remove(carried);
                if (homeCaravan.Destroyed || !Find.WorldObjects.Contains(homeCaravan))
                {
                    Messages.Message("HD_Recon_CaravanGone".Translate(carried.LabelNoCount), this, MessageTypeDefOf.NegativeEvent, false);
                    carried.Destroy(DestroyMode.Vanish);
                }
                else
                {
                    DroneRecon.ReturnToCaravan(carried, homeCaravan);
                    Messages.Message("HD_Recon_ReturnedCaravan".Translate(carried.LabelNoCount, homeCaravan.LabelCap), homeCaravan,
                        MessageTypeDefOf.NeutralEvent, false);
                }

                Destroy();
                return;
            }

            Map map = null;
            foreach (Map candidate in Find.Maps)
            {
                if (candidate.Tile == homeTile)
                {
                    map = candidate;
                    break;
                }
            }

            if (map == null)
            {
                Messages.Message("HD_Recon_HomeGone".Translate(carried.LabelNoCount), this, MessageTypeDefOf.NegativeEvent, false);
                aircraft.Remove(carried);
                carried.Destroy(DestroyMode.Vanish);
                Destroy();
                return;
            }

            aircraft.Remove(carried);
            DroneRecon.ReturnHome(carried, fromItem, operatorPawn, map, launchCell);
            Messages.Message("HD_Recon_Returned".Translate(carried.LabelNoCount), new TargetInfo(launchCell, map), MessageTypeDefOf.NeutralEvent, false);
            Destroy();
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string key = phase == Phase.Observe ? "HD_Recon_Inspect_Observing" : phase == Phase.Out ? "HD_Recon_Inspect_Out" : "HD_Recon_Inspect_Back";
            string own = key.Translate(TicksLeft.ToStringTicksToPeriod()).ToString();
            return text.NullOrEmpty() ? own : text + "\n" + own;
        }
    }
}
