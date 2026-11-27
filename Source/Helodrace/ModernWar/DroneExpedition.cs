using System;
using System.Collections.Generic;
using HarmonyLib;
using Helodrace.Ballistics;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Texture2D = UnityEngine.Texture2D;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    /// <summary>
    /// An aircraft that can go on an expedition (<see cref="DroneExpedition"/>): the MQ-1 Predator, the RQ-11 Raven and the
    /// FPV drone. It flies off its map, crosses the world, comes in over another map and flies home again.
    /// </summary>
    public interface IExpeditionAircraft
    {
        Thing AircraftThing { get; }
        Map Map { get; }
        /// <summary>The map it took off from; null for a drone sent from a caravan on the world map.</summary>
        Map HomeMap { get; }
        /// <summary>The caravan that sent it from the world map; it waits for the drone.</summary>
        Caravan HomeCaravan { get; }
        Faction OwnerFaction { get; }
        bool CanTakeCommands { get; }
        int EnduranceTicksLeft { get; }
        /// <summary>Whether only a tile right next to the one it is on can be chosen.</summary>
        bool AdjacentOnly { get; }
        string TransitDefName { get; }
        /// <summary>Time over the destination the expedition has to leave fuel for, ticks.</summary>
        int LoiterTicks { get; }
        int ExpeditionTicks(MapParent target);
        void BeginDeparture(MapParent destination, bool homeward);
        void ReturnToBase();
        bool TickTransit();
        void LoseAircraft();
        void ArriveOver(Map map, PlanetTile fromTile, bool homeward);
        /// <summary>Back at the caravan that sent it: the item and what it carried go back into the caravan.</summary>
        void ReturnToCaravan(Caravan caravan);
    }

    /// <summary>
    /// Expeditions: the aircraft flies off its map, crosses the world as a <see cref="HelodUavTransit"/> and comes
    /// in over another map. That map is either one already open (a colony, a caravan's encounter) or a site or hostile
    /// settlement whose map the aircraft's arrival loads ahead of any caravan. The map stays open while the aircraft is
    /// over it or on its way to it. The MQ-1 may go anywhere on its planet layer; the RQ-11 and the FPV drone only to a
    /// place on a tile right next to the one they are on. All numbers are map/world units [game].
    /// </summary>
    public static class DroneExpedition
    {
        public const string TransitDefName = "HD_MQ1Transit";
        /// <summary>Flight time per world tile, ticks [game] (0.075 in-game hours; four times faster than the first version's 750).</summary>
        public const int TransitTicksPerTile = 188;
        /// <summary>Shortest stay over the destination an MQ-1 expedition has to leave fuel for, ticks (1 in-game hour).</summary>
        public const int MinimumLoiterTicks = 2500;
        /// <summary>The same for the small drones, ticks (0.24 in-game hours).</summary>
        public const int SmallDroneLoiterTicks = 600;
        /// <summary>Reserve every expedition keeps, ticks.</summary>
        public const int ReserveTicks = 1500;
        /// <summary>The reserve of an RQ-11 or FPV expedition, ticks.</summary>
        public const int SmallDroneReserveTicks = 400;
        /// <summary>How far past the map edge it is out of the map, and where it comes in from, cells.</summary>
        public const float EdgeMarginCells = 6f;

        public static int TransitTicks(PlanetTile from, PlanetTile to)
        {
            if (!from.Valid || !to.Valid || from == to)
            {
                return 0;
            }

            return (int)MathF.Ceiling(Find.WorldGrid.ApproxDistanceInTiles(from, to) * TransitTicksPerTile);
        }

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

        private static float LongestSide(Map map)
        {
            IntVec3 size = map?.Size ?? Find.World.info.initialMapSize;
            return Math.Max(size.x, size.z);
        }

        public static int TicksFor(float cells, float speed) => (int)MathF.Ceiling(Math.Max(0f, cells) / speed);

        /// <summary>Worst-case time to fly off a map: across its longest side and the edge margin.</summary>
        public static int TicksToLeave(Map map, float speed) => TicksFor(LongestSide(map) + EdgeMarginCells, speed);

        /// <summary>Time from a map's centre to the way out of it (half its longest side and the edge margin).</summary>
        public static int TicksFromCentreToLeave(Map map, float speed) => TicksFor(LongestSide(map) * 0.5f + EdgeMarginCells, speed);

        /// <summary>Time from the home map's edge to the parking spot, approach legs included.</summary>
        public static int TicksToLandAt(Map home, float approachLength, float speed) =>
            TicksFor(LongestSide(home) + EdgeMarginCells + approachLength * 2f, speed);

        /// <summary>Time to fly out of a map from a point along a heading.</summary>
        public static int TicksToClear(Vector2 position, float heading, Vector2 mapSize, float speed)
        {
            Vector2 direction = DroneFlightModel.Direction(heading);
            float toX = float.MaxValue;
            float toZ = float.MaxValue;
            if (direction.X > 1e-4f)
            {
                toX = (mapSize.X + EdgeMarginCells - position.X) / direction.X;
            }
            else if (direction.X < -1e-4f)
            {
                toX = (-EdgeMarginCells - position.X) / direction.X;
            }

            if (direction.Y > 1e-4f)
            {
                toZ = (mapSize.Y + EdgeMarginCells - position.Y) / direction.Y;
            }
            else if (direction.Y < -1e-4f)
            {
                toZ = (-EdgeMarginCells - position.Y) / direction.Y;
            }

            return TicksFor(MathF.Min(toX, toZ), speed);
        }

        /// <summary>Map heading (0 north, clockwise) from one world tile toward another; eight ways, as caravans exit.</summary>
        public static float HeadingFromTo(PlanetTile from, PlanetTile to, float fallback)
        {
            if (!from.Valid || !to.Valid || from == to)
            {
                return DroneFlightModel.NormalizeHeading(fallback);
            }

            Direction8Way direction = Find.WorldGrid.GetDirection8WayFromTo(from, to);
            return direction == Direction8Way.Invalid ? DroneFlightModel.NormalizeHeading(fallback) : (int)direction * 45f;
        }

        /// <summary>The point just outside the map edge in <paramref name="heading"/> from the map's centre.</summary>
        public static Vector2 EdgeEntryPoint(Vector2 mapSize, float heading)
        {
            Vector2 half = mapSize * 0.5f;
            Vector2 direction = DroneFlightModel.Direction(heading);
            float toEdgeX = MathF.Abs(direction.X) > 1e-4f ? half.X / MathF.Abs(direction.X) : float.MaxValue;
            float toEdgeZ = MathF.Abs(direction.Y) > 1e-4f ? half.Y / MathF.Abs(direction.Y) : float.MaxValue;
            return half + direction * (MathF.Min(toEdgeX, toEdgeZ) + EdgeMarginCells);
        }

        public static bool IsClearOfMap(Vector2 position, Vector2 mapSize) =>
            position.X < -EdgeMarginCells || position.Y < -EdgeMarginCells
            || position.X > mapSize.X + EdgeMarginCells || position.Y > mapSize.Y + EdgeMarginCells;

        /// <summary>A site or hostile settlement with no map yet: the aircraft's arrival generates it.</summary>
        public static bool CanPreload(MapParent parent)
        {
            if (parent == null || parent.HasMap || parent.Destroyed)
            {
                return false;
            }

            return parent is Site || parent is Settlement settlement && settlement.Faction != Faction.OfPlayer && settlement.Attackable;
        }

        public static MapParent TargetParent(GlobalTargetInfo target)
        {
            if (target.WorldObject is MapParent parent)
            {
                return parent;
            }

            return target.Tile.Valid ? Find.WorldObjects.MapParentAt(target.Tile) : null;
        }

        /// <summary>Why a place cannot be flown to from <paramref name="origin"/>, or null if it can.</summary>
        public static string PlaceReason(PlanetTile origin, Map currentMap, bool adjacentOnly, MapParent target)
        {
            if (target == null || target.Destroyed || target.Tile.Layer != origin.Layer)
            {
                return "HD_Mq1_Expedition_NoTarget".Translate();
            }

            if (target.HasMap && target.Map == currentMap)
            {
                return "HD_Mq1_Expedition_Here".Translate();
            }

            if (adjacentOnly && !IsAdjacent(origin, target.Tile))
            {
                return "HD_Expedition_NotAdjacent".Translate();
            }

            if (!target.HasMap && !CanPreload(target))
            {
                return "HD_Mq1_Expedition_NoMap".Translate();
            }

            return null;
        }

        /// <summary>Why <paramref name="uav"/> cannot fly to <paramref name="target"/>, or null if it can.</summary>
        public static string RejectReason(IExpeditionAircraft uav, MapParent target)
        {
            if (uav?.Map == null || !uav.CanTakeCommands)
            {
                return "HD_Uav_Busy".Translate();
            }

            string place = PlaceReason(uav.Map.Tile, uav.Map, uav.AdjacentOnly, target);
            if (place != null)
            {
                return place;
            }

            int needed = uav.ExpeditionTicks(target);
            if (needed > uav.EnduranceTicksLeft)
            {
                return "HD_Mq1_Expedition_OutOfRange".Translate(needed.ToStringTicksToPeriod(), uav.EnduranceTicksLeft.ToStringTicksToPeriod());
            }

            return null;
        }

        public static void BeginTargeting(IExpeditionAircraft uav)
        {
            if (uav?.Map == null)
            {
                return;
            }

            BeginWorldTargeting(uav.Map.Tile, parent => RejectReason(uav, parent), parent =>
            {
                string kind = parent.HasMap ? "HD_Mq1_Expedition_EnterOpen".Translate() : "HD_Mq1_Expedition_Preload".Translate();
                return kind + "\n" + "HD_Mq1_Expedition_Flight".Translate(
                    TransitTicks(uav.Map.Tile, parent.Tile).ToStringTicksToPeriod(), uav.EnduranceTicksLeft.ToStringTicksToPeriod());
            }, parent =>
            {
                if (parent.HasMap && parent.Map == uav.HomeMap)
                {
                    uav.ReturnToBase();
                }
                else
                {
                    uav.BeginDeparture(parent, false);
                }

                return true;
            }, jumpToAircraft: uav.AircraftThing);
        }

        /// <summary>Picks a place on the world map; <paramref name="go"/> runs on it when <paramref name="reject"/> allows it.</summary>
        public static void BeginWorldTargeting(PlanetTile origin, Func<MapParent, string> reject, Func<MapParent, TaggedString> detail,
            Func<MapParent, bool> go, Thing jumpToAircraft = null)
        {
            CameraJumper.TryJump(new GlobalTargetInfo(origin));
            bool closeWorld = jumpToAircraft != null;
            Find.WorldTargeter.BeginTargeting(target =>
            {
                MapParent parent = TargetParent(target);
                string reason = reject(parent);
                if (reason != null)
                {
                    Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                    return false;
                }

                if (!go(parent))
                {
                    return false;
                }

                if (jumpToAircraft != null)
                {
                    CameraJumper.TryJump(new GlobalTargetInfo(jumpToAircraft));
                }

                return true;
            }, true, closeWorldTabWhenFinished: closeWorld, extraLabelGetter: target =>
            {
                MapParent parent = TargetParent(target);
                if (parent == null)
                {
                    return TaggedString.Empty;
                }

                string reason = reject(parent);
                return reason != null ? reason.Colorize(ColoredText.WarningColor) : detail(parent);
            });
        }

        /// <summary>Takes the aircraft off its map into a world object flying to the destination.</summary>
        public static void Depart(IExpeditionAircraft uav, MapParent destination, bool homeward)
        {
            Map map = uav.Map;
            if (map == null)
            {
                return;
            }

            PlanetTile from = map.Tile;
            PlanetTile to = homeward ? HomeTile(uav, from) : destination?.Tile ?? from;
            uav.AircraftThing.DeSpawn();
            string label = homeward ? HomeLabel(uav) : destination?.LabelCap ?? "";
            if (!Launch(uav, from, to, homeward ? null : destination, homeward, label))
            {
                GenSpawn.Spawn(uav.AircraftThing, map.Center, map);
            }
        }

        /// <summary>Sends a drone that was prepared from a caravan's inventory (not on any map) on its first leg.</summary>
        public static bool DepartFromCaravan(IExpeditionAircraft uav, Caravan caravan, MapParent destination)
        {
            return Launch(uav, caravan.Tile, destination.Tile, destination, false, destination.LabelCap);
        }

        private static bool Launch(IExpeditionAircraft uav, PlanetTile from, PlanetTile to, MapParent destination, bool homeward, string label)
        {
            WorldObjectDef def = DefDatabase<WorldObjectDef>.GetNamedSilentFail(uav.TransitDefName);
            if (def == null)
            {
                Log.ErrorOnce("Helodrace: " + uav.TransitDefName + " WorldObjectDef is missing.", 97160412);
                return false;
            }

            HelodUavTransit transit = (HelodUavTransit)WorldObjectMaker.MakeWorldObject(def);
            transit.Tile = from;
            transit.SetFaction(uav.OwnerFaction);
            transit.Begin(uav, from, to, destination, homeward);
            Find.WorldObjects.Add(transit);
            Messages.Message("HD_Expedition_Departed".Translate(uav.AircraftThing.LabelNoCount, label, TransitTicks(from, to).ToStringTicksToPeriod()),
                transit, MessageTypeDefOf.NeutralEvent, false);
            return true;
        }

        public static PlanetTile HomeTile(IExpeditionAircraft uav, PlanetTile fallback)
        {
            if (uav.HomeMap != null)
            {
                return uav.HomeMap.Tile;
            }

            return uav.HomeCaravan != null ? uav.HomeCaravan.Tile : fallback;
        }

        private static string HomeLabel(IExpeditionAircraft uav) =>
            uav.HomeMap?.Parent?.LabelCap ?? uav.HomeCaravan?.LabelCap ?? "";

        private static readonly string[] FlyingDefNames =
        {
            PredatorUav.FlyingDefName, RavenUav.FlyingDefName, FpvDrone.FlyingDefName
        };

        /// <summary>A player aircraft is over this map or flying to it, so the map is not closed.</summary>
        public static bool KeepsMap(Map map)
        {
            foreach (string defName in FlyingDefNames)
            {
                ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (flyingDef == null)
                {
                    continue;
                }

                foreach (Thing thing in map.listerThings.ThingsOfDef(flyingDef))
                {
                    if (thing is IExpeditionAircraft uav && uav.OwnerFaction == Faction.OfPlayer)
                    {
                        return true;
                    }
                }
            }

            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
            {
                if (worldObject is HelodUavTransit transit && transit.Destination?.Map == map)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The player's MQ-1 from <paramref name="home"/> that is away: over another map or in the world.</summary>
        public static GlobalTargetInfo AwayAircraft(Map home)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(PredatorUav.FlyingDefName);
            if (flyingDef != null)
            {
                foreach (Map map in Find.Maps)
                {
                    if (map == home)
                    {
                        continue;
                    }

                    foreach (Thing thing in map.listerThings.ThingsOfDef(flyingDef))
                    {
                        if (thing is PredatorUav uav && uav.HomeMap == home)
                        {
                            return new GlobalTargetInfo(uav);
                        }
                    }
                }
            }

            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
            {
                if (worldObject is HelodUavTransit transit && transit.Aircraft is PredatorUav uav && uav.HomeMap == home)
                {
                    return new GlobalTargetInfo(transit);
                }
            }

            return GlobalTargetInfo.Invalid;
        }

        /// <summary>The caravan's drone that is away: flying over a map or in the world.</summary>
        public static GlobalTargetInfo AwayDrone(Caravan caravan)
        {
            foreach (string defName in FlyingDefNames)
            {
                ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                if (flyingDef == null)
                {
                    continue;
                }

                foreach (Map map in Find.Maps)
                {
                    foreach (Thing thing in map.listerThings.ThingsOfDef(flyingDef))
                    {
                        if (thing is IExpeditionAircraft uav && uav.HomeCaravan == caravan)
                        {
                            return new GlobalTargetInfo(thing);
                        }
                    }
                }
            }

            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
            {
                if (worldObject is HelodUavTransit transit && transit.Aircraft?.HomeCaravan == caravan)
                {
                    return new GlobalTargetInfo(transit);
                }
            }

            return GlobalTargetInfo.Invalid;
        }

        /// <summary>Where a drone is now: over a map, or the world object carrying it between maps.</summary>
        public static GlobalTargetInfo LocationOf(Thing aircraft)
        {
            if (aircraft == null || aircraft.Destroyed)
            {
                return GlobalTargetInfo.Invalid;
            }

            if (aircraft.Spawned)
            {
                return new GlobalTargetInfo(aircraft);
            }

            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
            {
                if (worldObject is HelodUavTransit transit && transit.Aircraft?.AircraftThing == aircraft)
                {
                    return new GlobalTargetInfo(transit);
                }
            }

            return GlobalTargetInfo.Invalid;
        }

        /// <summary>A caravan whose drone is away does not move: it waits for it.</summary>
        public static bool IsDroneAway(Caravan caravan) => caravan != null && AwayDrone(caravan).IsValid;
    }

    /// <summary>An aircraft crossing the world between maps. It burns fuel on the way and is lost if the tank runs dry.</summary>
    public class HelodUavTransit : WorldObject, IThingHolder
    {
        private ThingOwner<Thing> aircraft;
        private PlanetTile from = PlanetTile.Invalid;
        private PlanetTile to = PlanetTile.Invalid;
        private MapParent destination;
        private bool homeward;
        private int totalTicks;
        private int elapsedTicks;

        public HelodUavTransit()
        {
            aircraft = new ThingOwner<Thing>(this, LookMode.Deep, false);
        }

        public IExpeditionAircraft Aircraft => aircraft.Count > 0 ? aircraft[0] as IExpeditionAircraft : null;
        /// <summary>The map parent it is flying to; null when it is flying home.</summary>
        public MapParent Destination => homeward ? null : destination;
        private int TicksLeft => Math.Max(0, totalTicks - elapsedTicks);

        public ThingOwner GetDirectlyHeldThings() => aircraft;

        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());

        public void Begin(IExpeditionAircraft uav, PlanetTile fromTile, PlanetTile toTile, MapParent target, bool flyingHome)
        {
            aircraft.TryAdd(uav.AircraftThing);
            SetLeg(fromTile, toTile, target, flyingHome);
        }

        private void SetLeg(PlanetTile fromTile, PlanetTile toTile, MapParent target, bool flyingHome)
        {
            from = fromTile;
            to = toTile;
            destination = target;
            homeward = flyingHome;
            totalTicks = DroneExpedition.TransitTicks(from, to);
            elapsedTicks = 0;
            Tile = from;
        }

        public override UnityEngine.Vector3 DrawPos
        {
            get
            {
                // World draw positions are game vectors (WorldObject.DrawPos contract); the arc is computed natively.
                Vector3 start = Find.WorldGrid.GetTileCenter(from).ToNative();
                Vector3 end = Find.WorldGrid.GetTileCenter(to).ToNative();
                float share = totalTicks <= 0 ? 1f : Math.Clamp(elapsedTicks / (float)totalTicks, 0f, 1f);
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
            Scribe_Values.Look(ref from, "from", PlanetTile.Invalid);
            Scribe_Values.Look(ref to, "to", PlanetTile.Invalid);
            Scribe_References.Look(ref destination, "destination");
            Scribe_Values.Look(ref homeward, "homeward");
            Scribe_Values.Look(ref totalTicks, "totalTicks");
            Scribe_Values.Look(ref elapsedTicks, "elapsedTicks");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && aircraft == null)
            {
                aircraft = new ThingOwner<Thing>(this, LookMode.Deep, false);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            IExpeditionAircraft uav = Aircraft;
            if (uav == null)
            {
                Destroy();
                return;
            }

            if (!uav.TickTransit())
            {
                Messages.Message("HD_Expedition_Lost".Translate(uav.AircraftThing.LabelNoCount), this, MessageTypeDefOf.NegativeEvent, false);
                aircraft.Remove(uav.AircraftThing);
                uav.LoseAircraft();
                Destroy();
                return;
            }

            if (++elapsedTicks >= totalTicks)
            {
                Arrive(uav);
            }
        }

        private void Arrive(IExpeditionAircraft uav)
        {
            string name = uav.AircraftThing.LabelNoCount;
            Map home = uav.HomeMap != null && Find.Maps.Contains(uav.HomeMap) ? uav.HomeMap : null;
            Caravan caravan = uav.HomeCaravan != null && !uav.HomeCaravan.Destroyed && Find.WorldObjects.Contains(uav.HomeCaravan) ? uav.HomeCaravan : null;
            if (homeward && uav.HomeMap == null && uav.HomeCaravan != null)
            {
                // Back at the caravan that sent it from the world map.
                aircraft.Remove(uav.AircraftThing);
                if (caravan == null)
                {
                    Messages.Message("HD_Expedition_HomeGone".Translate(name), this, MessageTypeDefOf.NegativeEvent, false);
                    uav.LoseAircraft();
                }
                else
                {
                    uav.ReturnToCaravan(caravan);
                    Messages.Message("HD_Expedition_ArrivedCaravan".Translate(name, caravan.LabelCap), caravan, MessageTypeDefOf.NeutralEvent, false);
                }

                Destroy();
                return;
            }

            Map map;
            if (homeward)
            {
                map = home;
            }
            else if (destination == null || destination.Destroyed)
            {
                map = null;
            }
            else if (destination.HasMap)
            {
                map = destination.Map;
            }
            else
            {
                // Loads the site's map ahead of any caravan, as a caravan's arrival would.
                map = DroneExpedition.CanPreload(destination) ? GetOrGenerateMapUtility.GetOrGenerateMap(destination.Tile, null) : null;
            }

            if (map == null)
            {
                PlanetTile homeTile = home != null ? home.Tile : caravan != null ? caravan.Tile : PlanetTile.Invalid;
                if (homeward || !homeTile.Valid)
                {
                    Messages.Message("HD_Expedition_HomeGone".Translate(name), this, MessageTypeDefOf.NegativeEvent, false);
                    aircraft.Remove(uav.AircraftThing);
                    uav.LoseAircraft();
                    Destroy();
                    return;
                }

                Messages.Message("HD_Expedition_TargetGone".Translate(name), this, MessageTypeDefOf.NeutralEvent, false);
                SetLeg(to, homeTile, null, true);
                return;
            }

            aircraft.Remove(uav.AircraftThing);
            GenSpawn.Spawn(uav.AircraftThing, map.Center, map);
            uav.ArriveOver(map, from, homeward);
            string key = homeward ? "HD_Expedition_ArrivedHome" : "HD_Expedition_Arrived";
            Messages.Message(key.Translate(name, map.Parent?.LabelCap ?? ""), uav.AircraftThing, MessageTypeDefOf.NeutralEvent, false);
            Destroy();
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            IExpeditionAircraft uav = Aircraft;
            string target = homeward ? (uav?.HomeMap?.Parent?.LabelCap ?? uav?.HomeCaravan?.LabelCap ?? "") : destination?.LabelCap ?? "";
            string own = "HD_Mq1_Expedition_Inspect".Translate(target, TicksLeft.ToStringTicksToPeriod()).ToString();
            if (uav != null)
            {
                own += "\n" + "HD_Uav_Endurance".Translate(uav.EnduranceTicksLeft.ToStringTicksToPeriod()).ToString();
                if (uav is PredatorUav predator)
                {
                    own += "\n" + "HD_Mq1_Hellfires".Translate(Building_Mq1.RailsLabel(predator.Rails)).ToString();
                }
            }

            return text.NullOrEmpty() ? own : text + "\n" + own;
        }
    }

    /// <summary>Keeps a map open while the player's aircraft is over it or on its way to it, as a caravan would.</summary>
    [HarmonyPatch(typeof(MapPawns), nameof(MapPawns.AnyPawnBlockingMapRemoval), MethodType.Getter)]
    public static class DroneExpeditionMapRetention
    {
        public static void Postfix(Map ___map, ref bool __result)
        {
            if (!__result && ___map != null && Current.ProgramState == ProgramState.Playing)
            {
                __result = DroneExpedition.KeepsMap(___map);
            }
        }
    }
}
