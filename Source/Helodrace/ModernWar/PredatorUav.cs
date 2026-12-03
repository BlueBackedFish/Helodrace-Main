using System;
using System.Collections.Generic;
using Helodrace.Ballistics;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Verse;
using Verse.Sound;

namespace Helodrace
{
    /// <summary>
    /// MQ-1C Gray Eagle parked on the ground: a constructed building that holds its chemfuel (a full tank is 30 in-game
    /// hours of flight) and up to four AGM-114 Hellfire missiles (two hardpoints under each wing). With a powered computer on the map it takes off along
    /// the way it faces, flies as a <see cref="PredatorUav"/> and lands back on this spot.
    /// </summary>
    public class Building_Mq1 : Building
    {
        public const string DefName = "HD_MQ1Predator";
        /// <summary>Hellfire items the rails take: laser AGM-114K and radar AGM-114L.</summary>
        public static readonly string[] HellfireItemDefNames = { "HD_AGM114K_Missile", "HD_AGM114L_Missile" };
        public const int FullFuelFlightTicks = 75000; // 30 in-game hours
        public const float PartsRadius = 8f;
        private const string TexturePrefix = "Weapons/ModernWar/Drones/HD_MQ1_Hellfire";
        private static readonly Dictionary<int, Graphic> Graphics = new Dictionary<int, Graphic>();

        /// <summary>Hellfire item defs on the rails, in firing order.</summary>
        private List<ThingDef> rails = new List<ThingDef>();

        public int Hellfires => rails.Count;
        public List<ThingDef> Rails => rails;
        public CompRefuelable Fuel => GetComp<CompRefuelable>();
        public float FuelShare => Fuel == null || Fuel.Props.fuelCapacity <= 0f ? 0f : Mathf.Clamp01(Fuel.Fuel / Fuel.Props.fuelCapacity);
        public int EnduranceTicks => Mathf.FloorToInt(FuelShare * FullFuelFlightTicks);

        public override Graphic Graphic
        {
            get
            {
                int loaded = Math.Clamp(rails.Count, 0, PredatorUav.MaxHellfires);
                if (!Graphics.TryGetValue(loaded, out Graphic graphic))
                {
                    graphic = GraphicDatabase.Get<Graphic_Single>(TexturePrefix + loaded, ShaderDatabase.Transparent,
                        def.graphicData.drawSize, new Waylith.Math.Color(1f, 1f, 1f, 1f).ToGame());
                    Graphics[loaded] = graphic;
                }

                return graphic;
            }
        }

        public void SetRails(List<ThingDef> loaded)
        {
            rails = loaded ?? new List<ThingDef>();
            if (rails.Count > PredatorUav.MaxHellfires)
            {
                rails.RemoveRange(PredatorUav.MaxHellfires, rails.Count - PredatorUav.MaxHellfires);
            }
        }

        public static string RailsLabel(List<ThingDef> rails)
        {
            if (rails == null || rails.Count == 0)
            {
                return "-";
            }

            List<string> labels = new List<string>();
            foreach (ThingDef missile in rails)
            {
                labels.Add(missile.label);
            }

            return string.Join(", ", labels);
        }

        public static IEnumerable<ThingDef> HellfireDefs()
        {
            foreach (string name in HellfireItemDefNames)
            {
                ThingDef missile = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                if (missile != null)
                {
                    yield return missile;
                }
            }
        }

        /// <summary>Burns the fuel of a flight that lasted <paramref name="flownTicks"/>.</summary>
        public void Notify_Flown(int flownTicks)
        {
            CompRefuelable fuel = Fuel;
            if (fuel != null && flownTicks > 0)
            {
                fuel.ConsumeFuel(fuel.Props.fuelCapacity * flownTicks / (float)FullFuelFlightTicks);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref rails, "rails", LookMode.Def);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                rails ??= new List<ThingDef>();
                rails.RemoveAll(missile => missile == null);
            }
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (mode == DestroyMode.Deconstruct && Spawned)
            {
                DropRails();
            }

            base.Destroy(mode);
        }

        /// <summary>Takes every missile off the rails and sets them down beside the aircraft.</summary>
        private void DropRails()
        {
            if (Spawned)
            {
                foreach (ThingDef missile in rails)
                {
                    FpvModules.Drop(missile, 1, Position, Map);
                }
            }

            rails.Clear();
        }

        /// <summary>A powered computer of this faction on the map flies the MQ-1.</summary>
        public static bool ControlAvailable(Map map, Faction faction)
        {
            if (map == null)
            {
                return false;
            }

            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                if (building.Faction == faction && building.TryGetComp<CompMq1GroundStation>() != null
                    && building.TryGetComp<CompPowerTrader>()?.PowerOn != false)
                {
                    return true;
                }
            }

            return false;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (Faction != Faction.OfPlayer)
            {
                yield break;
            }

            Command_Action takeOff = new Command_Action
            {
                defaultLabel = "HD_Mq1_TakeOff_Label".Translate().ToString(),
                defaultDesc = "HD_Mq1_TakeOff_Desc".Translate(EnduranceTicks.ToStringTicksToPeriod()).ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                action = BeginTakeOff
            };
            if (!ControlAvailable(Map, Faction))
            {
                takeOff.Disable("HD_Mq1_NoComputer".Translate());
            }
            else if (EnduranceTicks < 2500)
            {
                takeOff.Disable("HD_Mq1_NoFuel".Translate());
            }

            yield return takeOff;

            ThingDef missile = rails.Count > 0 ? rails[0] : DefDatabase<ThingDef>.GetNamedSilentFail(HellfireItemDefNames[0]);
            Command_Action load = new Command_Action
            {
                defaultLabel = "HD_Mq1_LoadHellfire_Label".Translate(rails.Count, PredatorUav.MaxHellfires).ToString(),
                defaultDesc = "HD_Mq1_LoadHellfire_Desc".Translate(PartsRadius.ToString("0"), PredatorUav.MaxHellfires).ToString(),
                icon = missile?.uiIcon ?? BaseContent.BadTex,
                action = OpenLoadMenu
            };
            if (rails.Count >= PredatorUav.MaxHellfires)
            {
                load.Disable("HD_Mq1_HellfireFull".Translate());
            }

            yield return load;

            if (rails.Count > 0)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_Mq1_UnloadHellfire_Label".Translate().ToString(),
                    defaultDesc = "HD_Mq1_UnloadHellfire_Desc".Translate().ToString(),
                    icon = missile?.uiIcon ?? BaseContent.BadTex,
                    action = DropRails
                };
            }
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string own = "HD_Mq1_Hellfires".Translate(RailsLabel(rails)).ToString() + "\n"
                + "HD_Uav_Endurance".Translate(EnduranceTicks.ToStringTicksToPeriod()).ToString();
            return text.NullOrEmpty() ? own : text + "\n" + own;
        }

        /// <summary>Choose which Hellfire to load; the free rails take that type from items nearby.</summary>
        private void OpenLoadMenu()
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (ThingDef missile in HellfireDefs())
            {
                ThingDef type = missile;
                int nearby = FpvModules.CountNear(this, thing => thing.def == type);
                string label = "HD_Mq1_HellfireOption".Translate(type.LabelCap, nearby).ToString();
                options.Add(nearby > 0 ? new FloatMenuOption(label, () => Load(type)) : new FloatMenuOption(label, null));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void Load(ThingDef missile)
        {
            int taken = FpvModules.TakeNear(this, thing => thing.def == missile, PredatorUav.MaxHellfires - rails.Count, out _);
            if (taken == 0)
            {
                Messages.Message("HD_Mq1_NoHellfireNearby".Translate(PartsRadius.ToString("0")), this, MessageTypeDefOf.RejectInput, false);
                return;
            }

            for (int i = 0; i < taken; i++)
            {
                rails.Add(missile);
            }
        }

        private void BeginTakeOff()
        {
            Map map = Map;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target => target.Cell.InBounds(map)
            }, target =>
            {
                if (Spawned && Map == map)
                {
                    TakeOff(target.Cell);
                }
            });
        }

        public void TakeOff(IntVec3 orbitCenter)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(PredatorUav.FlyingDefName);
            if (flyingDef == null || !ControlAvailable(Map, Faction) || EnduranceTicks < 2500)
            {
                return;
            }

            Map map = Map;
            Vector3 center = this.TrueCenter().ToNative();
            Rot4 rotation = Rotation;
            IntVec3 cell = Position;
            bool wasSelected = Find.Selector.IsSelected(this);
            DeSpawn();
            if (!(GenSpawn.Spawn(ThingMaker.MakeThing(flyingDef), cell, map) is PredatorUav uav))
            {
                GenSpawn.Spawn(this, cell, map, rotation);
                return;
            }

            uav.TakeOff(this, cell, rotation, new Vector2(center.X, center.Z), orbitCenter);
            SoundDef.Named("HD_DroneFlight_Start").PlayOneShot(new TargetInfo(cell, map));
            if (wasSelected)
            {
                Find.Selector.Select(uav, playSound: false, forceDesignatorDeselect: false);
            }
        }
    }

    /// <summary>
    /// MQ-1 Predator in flight, flown from a powered computer. It rolls along its parking spot's facing and lifts off,
    /// orbits a chosen point, fires its Hellfires, and on return flies to a final approach point behind the spot,
    /// lines up, descends and rolls out onto the spot, where it becomes the parked building again. It turns home on
    /// its own when its fuel is down to what the way back needs.
    /// </summary>
    public class PredatorUav : FixedWingUav, IExpeditionAircraft
    {
        public const string FlyingDefName = "HD_MQ1_Flying";
        public const int MaxHellfires = 4;
        public const float HellfireMinimumRange = 15f;
        public const float HellfireMaximumRange = 60f;
        public const float CruiseSpeed = 20f / 60f; // 20 cells per second
        /// <summary>Tightest turn at cruise, cells.</summary>
        public const float MinimumTurnRadius = 30f;
        private const float HellfireFieldDegrees = 75f;
        private const float LiftOffSpeed = 0.2f;
        private const int ClimbAfterLiftOffTicks = 120;
        /// <summary>Final approach, cells; the approach legs scale with the turn radius.</summary>
        private const float ApproachLength = 3f * MinimumTurnRadius;
        /// <summary>Intercept angle per cell off the centreline, degrees (capped at 45).</summary>
        private const float InterceptGain = 2.5f;
        private const float RolloutDeceleration = 0.01f;
        private const float GoAroundDegrees = 35f;
        private const int FuelReserveTicks = 1500;
        private const string TexturePrefix = "Weapons/ModernWar/Drones/HD_MQ1_Hellfire";

        /// <summary>
        /// An integration that flies the loaded Hellfire's projectile def as its own projectile class (a combat
        /// overhaul) spawns and launches it here and returns true; otherwise the def's Projectile is launched. Arguments:
        /// the aircraft, the projectile def, the launch point on the ground (map coordinates), the target and the
        /// aircraft's speed in cells per tick.
        /// </summary>
        public static Func<PredatorUav, ThingDef, Vector3, LocalTargetInfo, float, bool> ExternalHellfireLaunch;

        internal static readonly DroneFlightProfile PredatorProfile = new DroneFlightProfile
        {
            CruiseSpeed = CruiseSpeed,
            MaxSpeed = 0.4f,
            MinSpeed = 0.27f,
            Acceleration = 0.006f,
            Deceleration = 0.006f,
            // Turn rate for a 30-cell radius at cruise: v / r radians per tick.
            MaxTurnDegreesPerTick = CruiseSpeed / MinimumTurnRadius * DroneFlightModel.RadToDeg,
            TurnRateChangePerTick = 0.08f,
            HeadingGain = 0.12f
        };

        private Thing grounded;
        private IntVec3 padCell = IntVec3.Invalid;
        private Rot4 padRotation = Rot4.North;
        private Vector2 padCenter;
        /// <summary>Hellfire item defs on the rails, in firing order.</summary>
        private List<ThingDef> rails = new List<ThingDef>();
        private int liftOffTick = -1;
        private int flownTicks;
        /// <summary>Flying out behind the spot before turning onto the centreline (kept until far enough out).</summary>
        private bool outbound;
        private LocalTargetInfo strikeTarget = LocalTargetInfo.Invalid;
        /// <summary>The map it took off from and lands back on.</summary>
        private Map homeMap;
        /// <summary>While leaving a map: where it flies to across the world (null and homeward = back to its home map).</summary>
        private MapParent departDestination;
        private bool departHomeward;
        private float departHeading;
        /// <summary>A new aircraft flown in by its maker (Loomwing): it only lands, and takes no commands on the way.</summary>
        private bool ferrying;

        protected override DroneFlightProfile Profile => PredatorProfile;
        protected override float OrbitRadius => 40f;
        protected override float RevealRadius => 24f;
        protected override float LiftCells => 2.5f;
        protected override float ShadowOffsetCells => 4f;
        protected override string ShadowTexPath => "Weapons/ModernWar/Drones/HD_MQ1_Shadow";
        protected override int MaxEnduranceTicks => Building_Mq1.FullFuelFlightTicks;
        protected override string BodyTexPath => TexturePrefix + Math.Clamp(rails.Count, 0, MaxHellfires);
        public override Faction OwnerFaction => grounded?.Faction;
        public int Hellfires => rails.Count;
        public Map HomeMap => homeMap;
        public List<ThingDef> Rails => rails;
        public bool IsAway => Map != null && Map != homeMap;
        public Thing AircraftThing => this;
        public Caravan HomeCaravan => null;
        public bool AdjacentOnly => false;
        public string TransitDefName => DroneExpedition.TransitDefName;
        public int LoiterTicks => DroneExpedition.MinimumLoiterTicks;

        /// <summary>The MQ-1 is parked at its home map's station; nothing sends it from a caravan.</summary>
        public void ReturnToCaravan(Caravan caravan)
        {
        }
        private float RunwayHeading => padRotation.AsAngle;

        public void TakeOff(Building_Mq1 parked, IntVec3 cell, Rot4 rotation, Vector2 center, IntVec3 orbitCenter)
        {
            grounded = parked;
            padCell = cell;
            padRotation = rotation;
            padCenter = center;
            rails = new List<ThingDef>(parked.Rails);
            int endurance = parked.EnduranceTicks;
            homeMap = Map;
            BeginFlight(center, rotation.AsAngle, 0f, orbitCenter);
            enduranceTicks = endurance;
            flownTicks = 0;
            liftOffTick = -1;
            mode = UavMode.TakeOff;
        }

        /// <summary>
        /// Flies a new aircraft in over the edge of <paramref name="map"/> from the side facing <paramref name="fromTile"/>
        /// to land on <paramref name="cell"/> facing <paramref name="rotation"/>, where it parks as <paramref name="parked"/>
        /// with an empty tank and empty rails. False (nothing sent) when the flight def is missing.
        /// </summary>
        public static bool TryFerryIn(Building_Mq1 parked, Map map, IntVec3 cell, Rot4 rotation, PlanetTile fromTile)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(FlyingDefName);
            if (parked == null || map == null || flyingDef == null)
            {
                return false;
            }

            PredatorUav uav = (PredatorUav)ThingMaker.MakeThing(flyingDef);
            Vector3 center = GenThing.TrueCenter(cell, rotation, parked.def.Size, 0f).ToNative();
            uav.grounded = parked;
            uav.padCell = cell;
            uav.padRotation = rotation;
            uav.padCenter = new Vector2(center.X, center.Z);
            uav.rails = new List<ThingDef>();
            uav.homeMap = map;
            uav.ferrying = true;
            uav.flownTicks = 0;
            GenSpawn.Spawn(uav, map.Center, map);
            uav.enduranceTicks = Building_Mq1.FullFuelFlightTicks;
            uav.ArriveOver(map, fromTile.Valid ? fromTile : map.Tile, true);
            return true;
        }

        public void DesignateStrike(LocalTargetInfo target)
        {
            if (!CanTakeCommands || rails.Count == 0 || Map == null || !target.Cell.InBounds(Map))
            {
                return;
            }

            // A laser spot near the chosen point is taken as the target, so an AGM-114K rides the ground laser.
            strikeTarget = LaserDesignation.TryGetSpotNear(Map, target.Cell, LaserDesignation.SnapRadius, OwnerFaction, out LaserSpot spot)
                ? spot.Target
                : target;
            mode = UavMode.Strike;
        }

        public void ReturnToBase()
        {
            if (!CanTakeCommands)
            {
                return;
            }

            strikeTarget = LocalTargetInfo.Invalid;
            if (IsAway)
            {
                BeginDeparture(null, true);
            }
            else
            {
                mode = UavMode.Return;
            }
        }

        protected override void OnOrbitSet()
        {
            strikeTarget = LocalTargetInfo.Invalid;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref grounded, "grounded");
            Scribe_Values.Look(ref padCell, "padCell", IntVec3.Invalid);
            Scribe_Values.Look(ref padRotation, "padRotation", Rot4.North);
            Scribe_Values.Look(ref padCenter.X, "padCenterX");
            Scribe_Values.Look(ref padCenter.Y, "padCenterZ");
            Scribe_Collections.Look(ref rails, "rails", LookMode.Def);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                rails ??= new List<ThingDef>();
                rails.RemoveAll(missile => missile == null);
            }
            Scribe_Values.Look(ref liftOffTick, "liftOffTick", -1);
            Scribe_Values.Look(ref flownTicks, "flownTicks");
            Scribe_Values.Look(ref outbound, "outbound");
            Scribe_TargetInfo.Look(ref strikeTarget, "strikeTarget");
            Scribe_References.Look(ref homeMap, "homeMap");
            Scribe_References.Look(ref departDestination, "departDestination");
            Scribe_Values.Look(ref departHomeward, "departHomeward");
            Scribe_Values.Look(ref departHeading, "departHeading");
            Scribe_Values.Look(ref ferrying, "ferrying");
        }

        protected override void TickMode()
        {
            flownTicks++;
            switch (mode)
            {
                case UavMode.TakeOff:
                    TickTakeOff();
                    break;
                case UavMode.Strike:
                    TickStrike();
                    break;
                case UavMode.Return:
                    TickReturn();
                    break;
                case UavMode.Landing:
                    TickLanding();
                    break;
                case UavMode.Rollout:
                    TickRollout();
                    break;
                case UavMode.Leaving:
                    TickDeparture();
                    break;
                default:
                    base.TickMode();
                    break;
            }

            if (!Destroyed && Spawned && mode != UavMode.Return && mode != UavMode.Landing && mode != UavMode.Rollout
                && mode != UavMode.TakeOff && mode != UavMode.Leaving && enduranceTicks <= TicksHome() + FuelReserveTicks)
            {
                Messages.Message("HD_Mq1_EnduranceOut".Translate(), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent, false);
                ReturnToBase();
            }
        }

        /// <summary>Flight time left to the parking spot: across this map, over the world and down the approach at home.</summary>
        private int TicksHome()
        {
            if (!IsAway)
            {
                return Mathf.CeilToInt((Vector2.Distance(FlatPosition, padCenter) + ApproachLength * 2f) / CruiseSpeed);
            }

            return DroneExpedition.TicksToLeave(Map, CruiseSpeed) + DroneExpedition.TransitTicks(Map.Tile, homeMap?.Tile ?? Map.Tile)
                + DroneExpedition.TicksToLandAt(homeMap, ApproachLength, CruiseSpeed);
        }

        /// <summary>Flight time of an expedition from here to <paramref name="target"/>, a loiter there and home again.</summary>
        public int ExpeditionTicks(MapParent target)
        {
            PlanetTile here = Map.Tile;
            PlanetTile home = homeMap?.Tile ?? here;
            if (target.Map == homeMap)
            {
                return TicksHome() + FuelReserveTicks;
            }

            return DroneExpedition.TicksToLeave(Map, CruiseSpeed) + DroneExpedition.TransitTicks(here, target.Tile)
                + DroneExpedition.MinimumLoiterTicks + DroneExpedition.TicksToLeave(target.Map, CruiseSpeed)
                + DroneExpedition.TransitTicks(target.Tile, home) + DroneExpedition.TicksToLandAt(homeMap, ApproachLength, CruiseSpeed)
                + FuelReserveTicks;
        }

        /// <summary>
        /// Sets off across the world: flies straight out over the map edge toward <paramref name="destination"/> (or
        /// home), then travels as a world object. Commands wait until it comes in over its next map.
        /// </summary>
        public void BeginDeparture(MapParent destination, bool homeward)
        {
            if (Map == null || (!homeward && destination == null))
            {
                return;
            }

            PlanetTile to = homeward ? homeMap?.Tile ?? Map.Tile : destination.Tile;
            strikeTarget = LocalTargetInfo.Invalid;
            departDestination = homeward ? null : destination;
            departHomeward = homeward;
            departHeading = DroneExpedition.HeadingFromTo(Map.Tile, to, heading);
            mode = UavMode.Leaving;
        }

        /// <summary>Straight out toward the destination until clear of the map, then into the world.</summary>
        private void TickDeparture()
        {
            --enduranceTicks; // the base tick counts fuel only while it takes commands
            Fly(departHeading, Profile.CruiseSpeed, mayLeave: true);
            if (DroneExpedition.IsClearOfMap(FlatPosition, MapSize))
            {
                DroneExpedition.Depart(this, departDestination, departHomeward);
            }
        }

        /// <summary>One tick in the world between maps: burns fuel. Returns false once the tank is empty.</summary>
        public bool TickTransit()
        {
            flownTicks++;
            flightTicks++;
            return --enduranceTicks > 0;
        }

        /// <summary>
        /// Comes in over the edge of <paramref name="map"/> from the side facing <paramref name="fromTile"/>: back home
        /// it flies the approach and lands; elsewhere it circles the map's centre.
        /// </summary>
        public void ArriveOver(Map map, PlanetTile fromTile, bool homeward)
        {
            Vector2 size = new Vector2(map.Size.x, map.Size.z);
            float inbound = DroneExpedition.HeadingFromTo(map.Tile, fromTile, heading + 180f);
            Vector2 entry = DroneExpedition.EdgeEntryPoint(size, inbound);
            departDestination = null;
            departHomeward = false;
            outbound = false;
            PlaceInFlight(entry, inbound + 180f, Profile.CruiseSpeed);
            if (homeward && map == homeMap)
            {
                mode = UavMode.Return;
            }
            else
            {
                mode = UavMode.Orbit;
                SetOrbit(map.Center);
            }
        }

        /// <summary>Ground roll along the parking spot's facing; lifts off at lift-off speed, then climbs to the orbit.</summary>
        private void TickTakeOff()
        {
            Fly(RunwayHeading, Profile.CruiseSpeed);
            if (liftOffTick < 0 && speed >= LiftOffSpeed)
            {
                liftOffTick = flightTicks;
            }

            if (liftOffTick >= 0 && flightTicks - liftOffTick >= ClimbAfterLiftOffTicks / 2)
            {
                mode = UavMode.Orbit;
            }
        }

        private Vector2 RunwayDirection => DroneFlightModel.Direction(RunwayHeading);

        /// <summary>
        /// Captures the extended runway centreline with an intercept angle, as an instrument approach does: the
        /// heading is the runway heading turned toward the line by 2.5 degrees per cell off it, at most 45. Too close
        /// to or past the spot, it first flies out to 3 turn radii behind the final approach and keeps going until it is
        /// 2 radii behind it, so the turn back cannot drop it into this case again. Lined up within 3 cells and 10
        /// degrees on the final approach, it descends. These legs may pass the map edge.
        /// </summary>
        private void TickReturn()
        {
            Vector2 direction = RunwayDirection;
            Vector2 toPad = padCenter - FlatPosition;
            float along = Vector2.Dot(toPad, direction);
            DroneFlightState state = FlightState;
            if (along < ApproachLength * 0.6f)
            {
                outbound = true;
            }
            else if (along >= ApproachLength + 2f * MinimumTurnRadius)
            {
                outbound = false;
            }

            if (outbound)
            {
                Vector2 outward = padCenter - direction * (ApproachLength + 3f * MinimumTurnRadius);
                Fly(DroneFlightModel.HeadingToward(Profile, state, outward), Profile.CruiseSpeed, mayLeave: true);
                return;
            }

            Vector2 right = new Vector2(direction.Y, -direction.X);
            float cross = Vector2.Dot(FlatPosition - padCenter, right);
            Fly(RunwayHeading - Math.Clamp(cross * InterceptGain, -45f, 45f), Profile.CruiseSpeed, mayLeave: true);
            toPad = padCenter - FlatPosition;
            along = Vector2.Dot(toPad, direction);
            float offLine = (toPad - direction * along).Length();
            if (offLine < 3f && along <= ApproachLength + 10f
                && MathF.Abs(DroneFlightModel.DeltaAngle(heading, RunwayHeading)) < 10f)
            {
                mode = UavMode.Landing;
            }
        }

        /// <summary>Final approach along the runway line, descending; touches down so the rollout stops on the spot.</summary>
        private void TickLanding()
        {
            Vector2 direction = RunwayDirection;
            Vector2 toPad = padCenter - FlatPosition;
            float along = Vector2.Dot(toPad, direction);
            Vector2 aim = padCenter - direction * MathF.Max(0f, along - 6f);
            Fly(DroneFlightModel.HeadingOf(aim - FlatPosition), Profile.MinSpeed, mayLeave: true);
            float stopping = speed * speed / (2f * RolloutDeceleration);
            if (along <= stopping)
            {
                float offTrack = MathF.Abs(DroneFlightModel.DeltaAngle(heading, RunwayHeading));
                if (offTrack > GoAroundDegrees || along < 0f)
                {
                    mode = UavMode.Return; // go around
                    return;
                }

                heading = RunwayHeading;
                mode = UavMode.Rollout;
            }
        }

        /// <summary>On the ground: brakes straight along the runway and parks on the spot.</summary>
        private void TickRollout()
        {
            speed = MathF.Max(0f, speed - RolloutDeceleration);
            Vector2 next = FlatPosition + RunwayDirection * speed;
            exactPosition = new Vector3(next.X, exactPosition.Y, next.Y);
            SyncPosition();
            if (speed <= 0f)
            {
                Park();
            }
        }

        /// <summary>Back on its spot as the parked building; the flight's fuel is burnt and unfired missiles stay loaded.</summary>
        private void Park()
        {
            Map map = Map;
            Thing parked = grounded;
            grounded = null;
            bool wasSelected = Find.Selector.IsSelected(this);
            int flown = flownTicks;
            List<ThingDef> missiles = new List<ThingDef>(rails);
            Destroy(DestroyMode.Vanish);
            if (!(parked is Building_Mq1 building) || building.Destroyed || map == null)
            {
                return;
            }

            building.SetRails(missiles);
            if (!ferrying)
            {
                building.Notify_Flown(flown);
            }

            GenSpawn.Spawn(building, padCell, map, padRotation, WipeMode.VanishOrMoveAside);
            if (ferrying)
            {
                Messages.Message("HD_Vesenica_AircraftLanded".Translate(building.LabelCap), building, MessageTypeDefOf.PositiveEvent, false);
            }

            if (wasSelected)
            {
                Find.Selector.Select(building, playSound: false, forceDesignatorDeselect: false);
            }
        }

        /// <summary>Out of fuel in the air: the aircraft is lost.</summary>
        protected override void OnEnduranceSpent()
        {
            Messages.Message("HD_Mq1_Lost".Translate(), new TargetInfo(Position, Map), MessageTypeDefOf.NegativeEvent, false);
            LoseAircraft();
        }

        /// <summary>The aircraft and the parked building it stands for are gone.</summary>
        public void LoseAircraft()
        {
            Thing parked = grounded;
            grounded = null;
            Destroy(DestroyMode.Vanish);
            if (parked != null && !parked.Destroyed)
            {
                parked.Destroy(DestroyMode.Vanish);
            }
        }

        /// <summary>
        /// Lines up and fires one Hellfire between the minimum and maximum range with the target within the seeker's
        /// field off the nose. Inside the minimum range it holds its heading, passes and comes round again.
        /// </summary>
        private void TickStrike()
        {
            Thing thing = strikeTarget.Thing;
            if (!strikeTarget.IsValid || rails.Count == 0 || thing != null && (thing.Destroyed || !thing.Spawned || thing.Map != Map))
            {
                strikeTarget = LocalTargetInfo.Invalid;
                mode = UavMode.Orbit;
                return;
            }

            Vector2 aim = new Vector2(strikeTarget.CenterVector3.x, strikeTarget.CenterVector3.z);
            DroneFlightState state = FlightState;
            float range = Vector2.Distance(state.Position, aim);
            float desiredHeading = range < HellfireMinimumRange + 6f ? state.Heading : DroneFlightModel.HeadingToward(Profile, state, aim);
            Fly(desiredHeading, Profile.CruiseSpeed);

            float offNose = MathF.Abs(DroneFlightModel.DeltaAngle(heading, DroneFlightModel.HeadingOf(aim - FlatPosition)));
            range = Vector2.Distance(FlatPosition, aim);
            if (IsOverMap && range >= HellfireMinimumRange && range <= HellfireMaximumRange && offNose <= HellfireFieldDegrees)
            {
                FireHellfire();
            }
        }

        private void FireHellfire()
        {
            ThingDef projectileDef = rails.Count > 0 ? rails[0].projectileWhenLoaded : null;
            if (projectileDef == null)
            {
                Log.ErrorOnce("Helodrace: the loaded Hellfire has no projectileWhenLoaded.", 97160501);
                rails.Clear();
                mode = UavMode.Orbit;
                return;
            }

            Vector3 ground = new Vector3(exactPosition.X, 0f, exactPosition.Z);
            if (ExternalHellfireLaunch?.Invoke(this, projectileDef, ground, strikeTarget, speed) != true)
            {
                Projectile missile = (Projectile)GenSpawn.Spawn(projectileDef, Position, Map);
                // It leaves the rail at the aircraft's speed and boosts from there.
                (missile as Projectile_GuidedMissile)?.SetCarrierSpeed(speed);
                missile.Launch(this, ground.ToGame(), strikeTarget, strikeTarget, ProjectileHitFlags.IntendedTarget, false);
            }
            rails.RemoveAt(0);
            SoundDef.Named("HD_DroneFlight_Start").PlayOneShot(new TargetInfo(Position, Map));
            strikeTarget = LocalTargetInfo.Invalid;
            mode = UavMode.Orbit;
        }

        /// <summary>On the runway it sits on the ground; after lift-off it climbs; on final it descends to the spot.</summary>
        protected override float AltitudeFactor
        {
            get
            {
                switch (mode)
                {
                    case UavMode.TakeOff:
                        return liftOffTick < 0 ? 0f : Mathf.Clamp01((flightTicks - liftOffTick) / (float)ClimbAfterLiftOffTicks);
                    case UavMode.Rollout:
                        return 0f;
                    case UavMode.Landing:
                        float along = Vector2.Dot(padCenter - FlatPosition, RunwayDirection);
                        return Mathf.Clamp01(along / ApproachLength);
                    default:
                        return liftOffTick < 0 ? 1f : Mathf.Clamp01((flightTicks - liftOffTick) / (float)ClimbAfterLiftOffTicks);
                }
            }
        }

        public override IEnumerable<Gizmo> CommandGizmos()
        {
            // Flown over a satellite link from the computer at home, wherever it is. A ferry flight only lands.
            if (ferrying || OwnerFaction != Faction.OfPlayer || Destroyed || !Spawned || !Building_Mq1.ControlAvailable(homeMap ?? Map, OwnerFaction))
            {
                yield break;
            }

            foreach (Gizmo gizmo in base.CommandGizmos())
            {
                yield return gizmo;
            }

            Command_Action strike = new Command_Action
            {
                defaultLabel = "HD_Mq1_Hellfire_Label".Translate(rails.Count).ToString(),
                defaultDesc = "HD_Mq1_Hellfire_Desc".Translate(HellfireMinimumRange.ToString("0"), HellfireMaximumRange.ToString("0")).ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", false) ?? BaseContent.BadTex,
                action = BeginStrikeTargeting
            };
            if (!CanTakeCommands)
            {
                strike.Disable("HD_Uav_Busy".Translate());
            }
            else if (rails.Count == 0)
            {
                strike.Disable("HD_Mq1_NoHellfire".Translate());
            }

            yield return strike;

            // Measured by a colonist at a powered ground station on the home map; no range limit over this map.
            Thing station = TargetAcquisition.GroundStation(homeMap ?? Map, OwnerFaction);
            Command_Action acquire = TargetAcquisition.Command(station ?? this, () =>
                TargetAcquisition.BeginTargeting(Map, IntVec3.Invalid, 0f, point =>
                    TargetAcquisition.ChooseOperator(station.Map, station, point, Map)));
            if (station == null || !CanTakeCommands)
            {
                acquire.Disable(station == null ? "HD_Acquire_NoStation".Translate() : "HD_Uav_Busy".Translate());
            }
            yield return acquire;

            Command_Action home = new Command_Action
            {
                defaultLabel = "HD_Mq1_Return_Label".Translate().ToString(),
                defaultDesc = "HD_Mq1_Return_Desc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Halt", false) ?? BaseContent.BadTex,
                action = ReturnToBase
            };
            if (!CanTakeCommands || mode == UavMode.Return)
            {
                home.Disable("HD_Uav_Busy".Translate());
            }

            yield return home;

            Command_Action expedition = new Command_Action
            {
                defaultLabel = "HD_Mq1_Expedition_Label".Translate().ToString(),
                defaultDesc = "HD_Mq1_Expedition_Desc".Translate(DroneExpedition.TransitTicksPerTile.ToStringTicksToPeriod()).ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/FormCaravan", false) ?? def.uiIcon ?? BaseContent.BadTex,
                action = () => DroneExpedition.BeginTargeting(this)
            };
            if (!CanTakeCommands)
            {
                expedition.Disable("HD_Uav_Busy".Translate());
            }

            yield return expedition;
        }

        private void BeginStrikeTargeting()
        {
            Map map = Map;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = true,
                canTargetBuildings = true,
                canTargetItems = false,
                validator = target => target.Cell.InBounds(map)
            }, target =>
            {
                if (Spawned && !Destroyed)
                {
                    DesignateStrike(target);
                }
            });
        }

        public override string GetInspectString()
        {
            return base.GetInspectString() + "\n" + "HD_Mq1_Hellfires".Translate(Building_Mq1.RailsLabel(rails)).ToString();
        }
    }

    public class CompProperties_Mq1GroundStation : CompProperties
    {
        public CompProperties_Mq1GroundStation()
        {
            compClass = typeof(CompMq1GroundStation);
        }
    }

    /// <summary>The computer's MQ-1 control: while powered it shows the commands of the faction's MQ-1s in the air.</summary>
    public class CompMq1GroundStation : ThingComp
    {
        private bool Powered => parent.TryGetComp<CompPowerTrader>()?.PowerOn != false;

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }

            if (parent.Faction != Faction.OfPlayer || !Powered || parent.Map == null)
            {
                yield break;
            }

            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(PredatorUav.FlyingDefName);
            if (flyingDef == null)
            {
                yield break;
            }

            foreach (Thing thing in parent.Map.listerThings.ThingsOfDef(flyingDef))
            {
                if (thing is PredatorUav uav && uav.OwnerFaction == parent.Faction)
                {
                    foreach (Gizmo gizmo in uav.CommandGizmos())
                    {
                        yield return gizmo;
                    }

                    yield break; // one aircraft's commands at a time
                }
            }

            // Away on an expedition: select it over its map or in the world, where its commands are.
            GlobalTargetInfo away = DroneExpedition.AwayAircraft(parent.Map);
            if (away.IsValid)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_Mq1_ShowAway_Label".Translate().ToString(),
                    defaultDesc = "HD_Mq1_ShowAway_Desc".Translate().ToString(),
                    icon = flyingDef.uiIcon ?? BaseContent.BadTex,
                    action = () => CameraJumper.TryJumpAndSelect(away)
                };
            }
        }
    }
}
