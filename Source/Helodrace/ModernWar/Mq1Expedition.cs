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
    /// MQ-1 expeditions: the aircraft flies off its map, crosses the world as a <see cref="HelodUavTransit"/> and comes
    /// in over another map. That map is either one already open (a colony, a caravan's encounter) or a site or hostile
    /// settlement whose map the aircraft's arrival loads ahead of any caravan. The map stays open while the aircraft is
    /// over it or on its way to it. All numbers are map/world units [game].
    /// </summary>
    public static class Mq1Expedition
    {
        public const string TransitDefName = "HD_MQ1Transit";
        /// <summary>Flight time per world tile, ticks [game] (0.3 in-game hours).</summary>
        public const int TransitTicksPerTile = 750;
        /// <summary>Shortest stay over the destination an expedition has to leave fuel for, ticks (1 in-game hour).</summary>
        public const int MinimumLoiterTicks = 2500;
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

        private static float LongestSide(Map map)
        {
            IntVec3 size = map?.Size ?? Find.World.info.initialMapSize;
            return Math.Max(size.x, size.z);
        }

        /// <summary>Worst-case time to fly off a map: across its longest side and the edge margin.</summary>
        public static int TicksToLeave(Map map) =>
            (int)MathF.Ceiling((LongestSide(map) + EdgeMarginCells) / PredatorUav.CruiseSpeed);

        /// <summary>Time from the home map's edge to the parking spot, approach legs included.</summary>
        public static int TicksToLandAt(Map home, float approachLength) =>
            (int)MathF.Ceiling((LongestSide(home) + EdgeMarginCells + approachLength * 2f) / PredatorUav.CruiseSpeed);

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

        /// <summary>Why <paramref name="uav"/> cannot fly to <paramref name="target"/>, or null if it can.</summary>
        public static string RejectReason(PredatorUav uav, MapParent target)
        {
            if (uav?.Map == null || !uav.CanTakeCommands)
            {
                return "HD_Uav_Busy".Translate();
            }

            if (target == null || target.Destroyed || target.Tile.Layer != uav.Map.Tile.Layer)
            {
                return "HD_Mq1_Expedition_NoTarget".Translate();
            }

            if (target.HasMap && target.Map == uav.Map)
            {
                return "HD_Mq1_Expedition_Here".Translate();
            }

            if (!target.HasMap && !CanPreload(target))
            {
                return "HD_Mq1_Expedition_NoMap".Translate();
            }

            int needed = uav.ExpeditionTicks(target);
            if (needed > uav.EnduranceTicksLeft)
            {
                return "HD_Mq1_Expedition_OutOfRange".Translate(needed.ToStringTicksToPeriod(), uav.EnduranceTicksLeft.ToStringTicksToPeriod());
            }

            return null;
        }

        public static void BeginTargeting(PredatorUav uav)
        {
            if (uav?.Map == null)
            {
                return;
            }

            CameraJumper.TryJump(new GlobalTargetInfo(uav.Map.Tile));
            Find.WorldTargeter.BeginTargeting(target =>
            {
                MapParent parent = TargetParent(target);
                string reason = RejectReason(uav, parent);
                if (reason != null)
                {
                    Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                    return false;
                }

                if (parent.HasMap && parent.Map == uav.HomeMap)
                {
                    uav.ReturnToBase();
                }
                else
                {
                    uav.BeginDeparture(parent, false);
                }

                CameraJumper.TryJump(new GlobalTargetInfo(uav));
                return true;
            }, true, closeWorldTabWhenFinished: true, extraLabelGetter: target =>
            {
                MapParent parent = TargetParent(target);
                if (parent == null)
                {
                    return TaggedString.Empty;
                }

                string reason = RejectReason(uav, parent);
                if (reason != null)
                {
                    return reason.Colorize(ColoredText.WarningColor);
                }

                string kind = parent.HasMap ? "HD_Mq1_Expedition_EnterOpen".Translate() : "HD_Mq1_Expedition_Preload".Translate();
                return kind + "\n" + "HD_Mq1_Expedition_Flight".Translate(
                    TransitTicks(uav.Map.Tile, parent.Tile).ToStringTicksToPeriod(), uav.EnduranceTicksLeft.ToStringTicksToPeriod());
            });
        }

        /// <summary>Takes the aircraft off its map into a world object flying to the destination.</summary>
        public static void Depart(PredatorUav uav, MapParent destination, bool homeward)
        {
            Map map = uav.Map;
            WorldObjectDef def = DefDatabase<WorldObjectDef>.GetNamedSilentFail(TransitDefName);
            if (map == null || def == null)
            {
                return;
            }

            PlanetTile from = map.Tile;
            PlanetTile to = homeward ? uav.HomeMap?.Tile ?? from : destination?.Tile ?? from;
            uav.DeSpawn();
            HelodUavTransit transit = (HelodUavTransit)WorldObjectMaker.MakeWorldObject(def);
            transit.Tile = from;
            transit.SetFaction(uav.OwnerFaction);
            transit.Begin(uav, from, to, homeward ? null : destination, homeward);
            Find.WorldObjects.Add(transit);
            string label = homeward ? uav.HomeMap?.Parent?.LabelCap ?? "" : destination?.LabelCap ?? "";
            Messages.Message("HD_Mq1_Expedition_Departed".Translate(label, TransitTicks(from, to).ToStringTicksToPeriod()),
                transit, MessageTypeDefOf.NeutralEvent, false);
        }

        /// <summary>An MQ-1 of the player is over this map or flying to it, so the map is not closed.</summary>
        public static bool KeepsMap(Map map)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(PredatorUav.FlyingDefName);
            if (flyingDef != null)
            {
                foreach (Thing thing in map.listerThings.ThingsOfDef(flyingDef))
                {
                    if (thing is PredatorUav uav && uav.OwnerFaction == Faction.OfPlayer)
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
                if (worldObject is HelodUavTransit transit && transit.Aircraft?.HomeMap == home)
                {
                    return new GlobalTargetInfo(transit);
                }
            }

            return GlobalTargetInfo.Invalid;
        }
    }

    /// <summary>An MQ-1 crossing the world between maps. It burns fuel on the way and is lost if the tank runs dry.</summary>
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

        public PredatorUav Aircraft => aircraft.Count > 0 ? aircraft[0] as PredatorUav : null;
        /// <summary>The map parent it is flying to; null when it is flying home.</summary>
        public MapParent Destination => homeward ? null : destination;
        private int TicksLeft => Math.Max(0, totalTicks - elapsedTicks);

        public ThingOwner GetDirectlyHeldThings() => aircraft;

        public void GetChildHolders(List<IThingHolder> outChildren) =>
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, GetDirectlyHeldThings());

        public void Begin(PredatorUav uav, PlanetTile fromTile, PlanetTile toTile, MapParent target, bool flyingHome)
        {
            aircraft.TryAdd(uav);
            SetLeg(fromTile, toTile, target, flyingHome);
        }

        private void SetLeg(PlanetTile fromTile, PlanetTile toTile, MapParent target, bool flyingHome)
        {
            from = fromTile;
            to = toTile;
            destination = target;
            homeward = flyingHome;
            totalTicks = Mq1Expedition.TransitTicks(from, to);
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
            PredatorUav uav = Aircraft;
            if (uav == null)
            {
                Destroy();
                return;
            }

            if (!uav.TickTransit())
            {
                Messages.Message("HD_Mq1_Lost".Translate(), this, MessageTypeDefOf.NegativeEvent, false);
                aircraft.Remove(uav);
                uav.LoseAircraft();
                Destroy();
                return;
            }

            if (++elapsedTicks >= totalTicks)
            {
                Arrive(uav);
            }
        }

        private void Arrive(PredatorUav uav)
        {
            Map home = uav.HomeMap != null && Find.Maps.Contains(uav.HomeMap) ? uav.HomeMap : null;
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
                map = Mq1Expedition.CanPreload(destination) ? GetOrGenerateMapUtility.GetOrGenerateMap(destination.Tile, null) : null;
            }

            if (map == null)
            {
                if (homeward || home == null)
                {
                    Messages.Message("HD_Mq1_Expedition_HomeGone".Translate(), this, MessageTypeDefOf.NegativeEvent, false);
                    aircraft.Remove(uav);
                    uav.LoseAircraft();
                    Destroy();
                    return;
                }

                Messages.Message("HD_Mq1_Expedition_TargetGone".Translate(), this, MessageTypeDefOf.NeutralEvent, false);
                SetLeg(to, home.Tile, null, true);
                return;
            }

            aircraft.Remove(uav);
            GenSpawn.Spawn(uav, map.Center, map);
            uav.ArriveOver(map, from, homeward);
            string key = homeward ? "HD_Mq1_Expedition_ArrivedHome" : "HD_Mq1_Expedition_Arrived";
            Messages.Message(key.Translate(map.Parent?.LabelCap ?? ""), uav, MessageTypeDefOf.NeutralEvent, false);
            Destroy();
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            PredatorUav uav = Aircraft;
            string target = homeward ? Aircraft?.HomeMap?.Parent?.LabelCap ?? "" : destination?.LabelCap ?? "";
            string own = "HD_Mq1_Expedition_Inspect".Translate(target, TicksLeft.ToStringTicksToPeriod()).ToString();
            if (uav != null)
            {
                own += "\n" + "HD_Uav_Endurance".Translate(uav.EnduranceTicksLeft.ToStringTicksToPeriod()).ToString()
                    + "\n" + "HD_Mq1_Hellfires".Translate(Building_Mq1.RailsLabel(uav.Rails)).ToString();
            }

            return text.NullOrEmpty() ? own : text + "\n" + own;
        }
    }

    /// <summary>Keeps a map open while the player's MQ-1 is over it or on its way to it, as a caravan would.</summary>
    [HarmonyPatch(typeof(MapPawns), nameof(MapPawns.AnyPawnBlockingMapRemoval), MethodType.Getter)]
    public static class Mq1ExpeditionMapRetention
    {
        public static void Postfix(Map ___map, ref bool __result)
        {
            if (!__result && ___map != null && Current.ProgramState == ProgramState.Playing)
            {
                __result = Mq1Expedition.KeepsMap(___map);
            }
        }
    }
}
