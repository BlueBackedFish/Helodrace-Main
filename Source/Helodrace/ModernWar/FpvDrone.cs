using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.Ballistics;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Color = Waylith.Math.Color;
using Verse;
using Verse.Sound;

namespace Helodrace
{
    public enum FpvDroneMode
    {
        Hover,
        Strike,
        DropRun,
        Return,
        Landing,
        /// <summary>Flying straight out over the map edge on an expedition.</summary>
        Leaving
    }

    /// <summary>
    /// A flying rotary-wing FPV drone. What it can do comes from the module of the ground building it carries
    /// (<see cref="Building_FpvDrone"/>): HEAT and HE strike a target, mortar drop releases rounds over one, target
    /// acquisition watches ground for artillery; any drone can hover, move and fly back to land. There is no control
    /// range. A fiber-optic spool pays its thread out along the flown path. It is either launched from a ground
    /// building or thrown from a colonist's inventory as a packed item with a module chosen at launch. When its
    /// battery runs flat it lands where it is. On landing it becomes the ground building again (or the packed item and
    /// its module go back to the operator). It can also go on an expedition (<see cref="DroneExpedition"/>) to a place on
    /// a tile right next to its map's, and be sent from a caravan on the world map. The player commands it by selecting
    /// it, or from the military tablet.
    /// </summary>
    [StaticConstructorOnStartup]
    public class FpvDrone : ThingWithComps, IExpeditionAircraft
    {
        public const string FlyingDefName = "HD_FPVDrone_Flying";

        private const int BatteryTicks = 5000; // 2 in-game hours
        private const int LandingTicks = 45;
        private const float ImpactDistance = 0.6f;
        private const float ArrivalDistance = 0.15f;
        private const float LandDistance = 0.6f;
        private const float DropDistance = 0.4f;
        private const float DropSpeed = 0.05f;
        private const int RevealIntervalTicks = 60;
        private const int LandingSearchCells = 40;
        private const string FlyingTexPrefix = "Weapons/ModernWar/Drones/HD_FPVDrone_Flying";
        private const string ShadowTexPrefix = "Weapons/ModernWar/Drones/HD_FPVDrone_Shadow";
        private static readonly Color ShadowColor = new Color(1f, 1f, 1f, 0.3f);
        private const float FiberSpacing = 0.6f;
        private const float FiberSagCells = 5f;
        private const float FiberLiftCells = 0.45f;
        private static readonly Dictionary<string, Material> ShadowMaterials = new Dictionary<string, Material>();
        private static Material[] fiberCoreMaterials;
        private static Material fiberHaloMaterial;

        private static readonly DroneFlightProfile Profile = new DroneFlightProfile
        {
            CruiseSpeed = 0.3f,
            MaxSpeed = 0.42f,
            MinSpeed = 0f,
            Acceleration = 0.012f,
            Deceleration = 0.02f,
            MaxTurnDegreesPerTick = 9f,
            TurnRateChangePerTick = 1.5f,
            HeadingGain = 0.25f,
            TurningSlowdown = 0.85f
        };

        /// <summary>The ground building this flight came from; spawned again on landing.</summary>
        private Thing grounded;
        private IntVec3 home = IntVec3.Invalid;
        private Vector3 exactPosition;
        private float heading;
        private float speed;
        private float turnRate;
        private float lastDesiredHeading;
        private bool hasDesiredHeading;
        private FpvDroneMode mode = FpvDroneMode.Hover;
        private IntVec3 destination = IntVec3.Invalid;
        private Thing targetThing;
        /// <summary>The colonist that threw it from their inventory (item launch); the packed drone and modules go back to them.</summary>
        private Pawn operatorPawn;
        private bool fromItem;
        /// <summary>Flown path of the fiber-optic thread as x, z cell coordinates, starting at the launch spot.</summary>
        private List<float> fiberPath = new List<float>();
        /// <summary>The map it was launched on; it comes back there from an expedition. Null for one sent from a caravan.</summary>
        private Map homeMap;
        private Caravan homeCaravan;
        private MapParent departDestination;
        private bool departHomeward;
        private float departHeading;
        private int batteryTicks = BatteryTicks;
        private int landingTicks;
        private int ticksSinceLaunch;
        private Sustainer loopSustainer;

        private Vector3 NativeDrawPosition => exactPosition == default ? base.DrawPos.ToNative() : exactPosition;
        public override UnityEngine.Vector3 DrawPos => NativeDrawPosition.ToGame();
        private Vector2 FlatPosition => new Vector2(exactPosition.X, exactPosition.Z);
        public Faction OwnerFaction => grounded?.Faction ?? operatorPawn?.Faction;
        public Pawn Operator => operatorPawn;
        public int BatteryTicksLeft => Math.Max(0, batteryTicks);
        public bool HasFiber => Ground?.Fiber == true;
        public bool CanTakeCommands => mode != FpvDroneMode.Landing && mode != FpvDroneMode.Leaving;
        public Thing AircraftThing => this;
        public Map HomeMap => homeMap;
        public Caravan HomeCaravan => homeCaravan;
        public bool AdjacentOnly => true;
        public string TransitDefName => "HD_FPVTransit";
        public int LoiterTicks => DroneExpedition.SmallDroneLoiterTicks;
        public int EnduranceTicksLeft => BatteryTicksLeft;
        public bool IsAway => Map != null && Map != homeMap;
        public static float CruiseSpeedValue => Profile.CruiseSpeed;
        public static int BatteryValue => BatteryTicks;
        private Building_FpvDrone Ground => grounded as Building_FpvDrone;
        public FpvModule Module => Ground?.Module ?? FpvModule.None;
        public bool IsSpotting => Module == FpvModule.TargetAcquisition && mode != FpvDroneMode.Landing && IsOverMap && ticksSinceLaunch > 30;
        /// <summary>Flying a strike run with an armed warhead module.</summary>
        public bool IsStriking => mode == FpvDroneMode.Strike && FpvModules.IsWarhead(Module);
        /// <summary>Planar flight state (map cells, heading 0 = north), for integrations that predict where it flies.</summary>
        public DroneFlightState Flight => FlightState;
        /// <summary>Over the map and drawn (not past the edge on a wide turn or out on an expedition leg).</summary>
        public bool OverMap => IsOverMap;
        /// <summary>Height as a share of hover height: 0 on the ground, 1 at hover; sinks on a strike run or landing.</summary>
        public float AltitudeShare => AltitudeFactor;

        /// <summary>
        /// Integrations that detonate a strike warhead with their own model. Called on impact after the drone and its
        /// carried building are gone and the module's fragment burst has been thrown; arguments are the drone, its map,
        /// the impact cell, the struck target (null when there is none left) and the module. Return true when handled;
        /// Main's direct hit and blast are then skipped.
        /// </summary>
        public static Func<FpvDrone, Map, IntVec3, Thing, FpvModule, bool> ExternalWarheadImpact;

        public void Launch(Thing groundBuilding, LocalTargetInfo target)
        {
            grounded = groundBuilding;
            homeMap = Map;
            home = Position;
            exactPosition = Position.ToVector3Shifted().ToNative();
            Vector2 offset = new Vector2(target.Cell.x + 0.5f, target.Cell.z + 0.5f) - FlatPosition;
            heading = offset.LengthSquared() > 0.01f ? DroneFlightModel.HeadingOf(offset) : groundBuilding.Rotation.AsAngle;
            speed = 0f;
            turnRate = 0f;
            hasDesiredHeading = false;
            batteryTicks = BatteryTicks;
            ticksSinceLaunch = 0;
            fiberPath.Clear();
            fiberPath.Add(home.x + 0.5f);
            fiberPath.Add(home.z + 0.5f);
            if (target.Thing != null && FpvModules.IsWarhead(Module))
            {
                Strike(target);
            }
            else if (target.Thing != null && Module == FpvModule.MortarDrop)
            {
                DropOn(target);
            }
            else
            {
                MoveTo(target.Cell);
            }
        }

        /// <summary>
        /// Throws the packed FPV drone a colonist carries, with the chosen module (and the round of a drop release, and
        /// the fiber spool) taken from their inventory. Returns null when it cannot be launched.
        /// </summary>
        public static FpvDrone LaunchFromItem(Pawn wearer, MinifiedThing item, FpvModule module, bool fiber, ThingDef round, LocalTargetInfo target)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(FlyingDefName);
            Building_FpvDrone frame = item?.InnerThing as Building_FpvDrone;
            Map map = wearer?.Map;
            if (flyingDef == null || frame == null || map == null || !wearer.Spawned || wearer.inventory == null || !target.Cell.InBounds(map))
            {
                return null;
            }

            ThingDef moduleDef = FpvModules.ItemDef(module);
            ThingDef spoolDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvModules.FiberSpoolDefName);
            bool roundLoaded = module == FpvModule.MortarDrop && round != null;
            if (module != FpvModule.None && (moduleDef == null || DroneCarry.CountCarried(wearer, moduleDef) < 1)
                || fiber && (spoolDef == null || DroneCarry.CountCarried(wearer, spoolDef) < 1)
                || roundLoaded && DroneCarry.CountCarried(wearer, round) < 1
                || !wearer.inventory.innerContainer.Contains(item))
            {
                return null;
            }

            wearer.inventory.innerContainer.Remove(item);
            item.GetDirectlyHeldThings().Remove(frame);
            item.Destroy(DestroyMode.Vanish);
            if (module != FpvModule.None)
            {
                DroneCarry.TakeCarried(wearer, moduleDef, 1);
            }

            if (fiber)
            {
                DroneCarry.TakeCarried(wearer, spoolDef, 1);
            }

            if (roundLoaded)
            {
                DroneCarry.TakeCarried(wearer, round, 1);
            }

            if (frame.Faction == null)
            {
                frame.SetFactionDirect(wearer.Faction);
            }

            frame.SetFitting(module, fiber, round, roundLoaded ? 1 : 0);
            IntVec3 cell = wearer.Position;
            if (!(GenSpawn.Spawn(ThingMaker.MakeThing(flyingDef), cell, map) is FpvDrone drone))
            {
                Recover(frame, true, wearer, map, cell, wearer.Rotation, false);
                return null;
            }

            drone.operatorPawn = wearer;
            drone.fromItem = true;
            drone.Launch(frame, target);
            SoundDef.Named("HD_DroneFlight_Start").PlayOneShot(new TargetInfo(cell, map));
            return drone;
        }

        /// <summary>Flies over a target and releases one mortar round on it.</summary>
        public void DropOn(LocalTargetInfo target)
        {
            if (Map == null || !target.Cell.InBounds(Map) || !CanTakeCommands || Module != FpvModule.MortarDrop
                || (Ground?.Rounds ?? 0) <= 0)
            {
                return;
            }

            targetThing = target.Thing;
            destination = target.Cell;
            mode = FpvDroneMode.DropRun;
        }

        public void MoveTo(IntVec3 cell)
        {
            if (Map == null || !cell.InBounds(Map) || !CanTakeCommands)
            {
                return;
            }

            destination = cell;
            targetThing = null;
            mode = FpvDroneMode.Hover;
        }

        public void Strike(LocalTargetInfo target)
        {
            if (Map == null || !target.Cell.InBounds(Map) || !CanTakeCommands || !FpvModules.IsWarhead(Module))
            {
                return;
            }

            targetThing = target.Thing;
            destination = target.Cell;
            mode = FpvDroneMode.Strike;
        }

        /// <summary>Back to where it was launched: over another map it first flies back across the world.</summary>
        public void ReturnToBase()
        {
            if (!CanTakeCommands)
            {
                return;
            }

            targetThing = null;
            if (IsAway)
            {
                BeginDeparture(null, true);
            }
            else
            {
                mode = FpvDroneMode.Return;
            }
        }

        /// <summary>
        /// Takes a packed FPV drone out of a caravan pawn's pack with the chosen module and round (no fiber) and makes the
        /// flying drone for its first leg across the world. It is on no map yet. Returns null when the parts are not carried.
        /// </summary>
        public static FpvDrone PrepareFromCaravan(Pawn pawn, FpvModule module, ThingDef round, Caravan caravan)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(FlyingDefName);
            MinifiedThing packed = FpvLaunchMenu.CarriedFpv(pawn);
            Building_FpvDrone frame = packed?.InnerThing as Building_FpvDrone;
            ThingDef moduleDef = FpvModules.ItemDef(module);
            bool roundLoaded = module == FpvModule.MortarDrop && round != null;
            if (flyingDef == null || frame == null || module != FpvModule.None && (moduleDef == null || DroneCarry.CountCarried(pawn, moduleDef) < 1)
                || roundLoaded && DroneCarry.CountCarried(pawn, round) < 1)
            {
                return null;
            }

            pawn.inventory.innerContainer.Remove(packed);
            packed.GetDirectlyHeldThings().Remove(frame);
            packed.Destroy(DestroyMode.Vanish);
            if (module != FpvModule.None)
            {
                DroneCarry.TakeCarried(pawn, moduleDef, 1);
            }

            if (roundLoaded)
            {
                DroneCarry.TakeCarried(pawn, round, 1);
            }

            if (frame.Faction == null)
            {
                frame.SetFactionDirect(pawn.Faction);
            }

            frame.SetFitting(module, false, round, roundLoaded ? 1 : 0);
            FpvDrone drone = (FpvDrone)ThingMaker.MakeThing(flyingDef);
            drone.grounded = frame;
            drone.operatorPawn = pawn;
            drone.fromItem = true;
            drone.homeCaravan = caravan;
            drone.batteryTicks = BatteryTicks;
            drone.ticksSinceLaunch = 60;
            drone.mode = FpvDroneMode.Hover;
            return drone;
        }

        public void BeginDeparture(MapParent destination, bool homeward)
        {
            if (Map == null || !homeward && destination == null)
            {
                return;
            }

            PlanetTile to = homeward ? DroneExpedition.HomeTile(this, Map.Tile) : destination.Tile;
            departDestination = homeward ? null : destination;
            departHomeward = homeward;
            departHeading = DroneExpedition.HeadingFromTo(Map.Tile, to, heading);
            targetThing = null;
            mode = FpvDroneMode.Leaving;
        }

        /// <summary>Flight time left to its launch spot: out of this map, across the world, and in from the edge.</summary>
        private int TicksHome()
        {
            PlanetTile here = Map.Tile;
            PlanetTile home = DroneExpedition.HomeTile(this, here);
            float cruise = Profile.CruiseSpeed;
            int leave = DroneExpedition.TicksToClear(FlatPosition, DroneExpedition.HeadingFromTo(here, home, heading), new Vector2(Map.Size.x, Map.Size.z), cruise);
            return (IsAway ? leave + DroneExpedition.TransitTicks(here, home) : 0) + HomeLandingTicks();
        }

        private int HomeLandingTicks() => homeMap != null ? DroneExpedition.TicksFromCentreToLeave(homeMap, Profile.CruiseSpeed) : 0;

        /// <summary>Flight time of an expedition from here to <paramref name="target"/>, a short look over it and home again.</summary>
        public int ExpeditionTicks(MapParent target)
        {
            float cruise = Profile.CruiseSpeed;
            PlanetTile here = Map?.Tile ?? homeCaravan.Tile;
            PlanetTile homeTile = DroneExpedition.HomeTile(this, here);
            if (target.HasMap && target.Map == homeMap)
            {
                return TicksHome() + DroneExpedition.SmallDroneReserveTicks;
            }

            int leave = Map != null
                ? DroneExpedition.TicksToClear(FlatPosition, DroneExpedition.HeadingFromTo(here, target.Tile, heading), new Vector2(Map.Size.x, Map.Size.z), cruise)
                : 0;
            return leave + DroneExpedition.TransitTicks(here, target.Tile) + LoiterTicks
                + DroneExpedition.TicksFromCentreToLeave(target.Map, cruise) + DroneExpedition.TransitTicks(target.Tile, homeTile)
                + HomeLandingTicks() + DroneExpedition.SmallDroneReserveTicks;
        }

        /// <summary>One tick in the world between maps: burns battery. Returns false once it is flat.</summary>
        public bool TickTransit()
        {
            ticksSinceLaunch++;
            return --batteryTicks > 0;
        }

        /// <summary>Comes in over the edge of <paramref name="map"/> from the side facing <paramref name="fromTile"/>.</summary>
        public void ArriveOver(Map map, PlanetTile fromTile, bool homeward)
        {
            Vector2 size = new Vector2(map.Size.x, map.Size.z);
            float inbound = DroneExpedition.HeadingFromTo(map.Tile, fromTile, heading + 180f);
            Vector2 entry = DroneExpedition.EdgeEntryPoint(size, inbound);
            departDestination = null;
            departHomeward = false;
            exactPosition = new Vector3(entry.X, exactPosition.Y, entry.Y);
            heading = DroneFlightModel.NormalizeHeading(inbound + 180f);
            speed = Profile.CruiseSpeed;
            turnRate = 0f;
            hasDesiredHeading = false;
            Position = new IntVec3(Math.Clamp((int)MathF.Floor(entry.X), 0, map.Size.x - 1), 0, Math.Clamp((int)MathF.Floor(entry.Y), 0, map.Size.z - 1));
            targetThing = null;
            if (homeward && map == homeMap)
            {
                mode = FpvDroneMode.Return;
            }
            else
            {
                destination = map.Center;
                mode = FpvDroneMode.Hover;
            }
        }

        public void ReturnToCaravan(Caravan caravan)
        {
            Thing carried = grounded;
            grounded = null;
            Destroy(DestroyMode.Vanish);
            if (carried is Building_FpvDrone frame)
            {
                foreach (Thing thing in Unpack(frame))
                {
                    CaravanInventoryUtility.GiveThing(caravan, thing);
                }
            }
        }

        public void LoseAircraft()
        {
            Thing carried = grounded;
            grounded = null;
            Destroy(DestroyMode.Vanish);
            if (carried != null && !carried.Destroyed)
            {
                carried.Destroy(DestroyMode.Vanish);
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                exactPosition = Position.ToVector3Shifted().ToNative();
                destination = Position;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref grounded, "grounded");
            Scribe_Values.Look(ref home, "home", IntVec3.Invalid);
            NativeVectorScribe.Look(ref exactPosition, "exactPosition");
            Scribe_Values.Look(ref heading, "heading");
            Scribe_Values.Look(ref speed, "speed");
            Scribe_Values.Look(ref turnRate, "turnRate");
            Scribe_Values.Look(ref lastDesiredHeading, "lastDesiredHeading");
            Scribe_Values.Look(ref hasDesiredHeading, "hasDesiredHeading");
            Scribe_Values.Look(ref mode, "mode", FpvDroneMode.Hover);
            Scribe_Values.Look(ref destination, "destination", IntVec3.Invalid);
            Scribe_References.Look(ref targetThing, "targetThing");
            Scribe_Values.Look(ref batteryTicks, "batteryTicks", BatteryTicks);
            Scribe_Values.Look(ref landingTicks, "landingTicks");
            Scribe_Values.Look(ref ticksSinceLaunch, "ticksSinceLaunch");
            Scribe_References.Look(ref operatorPawn, "operatorPawn");
            Scribe_Values.Look(ref fromItem, "fromItem");
            Scribe_References.Look(ref homeMap, "homeMap");
            Scribe_References.Look(ref homeCaravan, "homeCaravan");
            Scribe_References.Look(ref departDestination, "departDestination");
            Scribe_Values.Look(ref departHomeward, "departHomeward");
            Scribe_Values.Look(ref departHeading, "departHeading");
            Scribe_Collections.Look(ref fiberPath, "fiberPath", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && fiberPath == null)
            {
                fiberPath = new List<float>();
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (Map == null)
            {
                return;
            }

            ticksSinceLaunch++;
            if (mode != FpvDroneMode.Landing && --batteryTicks <= 0)
            {
                mode = FpvDroneMode.Landing;
                landingTicks = 0;
                Messages.Message("HD_FpvDrone_BatteryFlat".Translate(), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent, false);
            }

            switch (mode)
            {
                case FpvDroneMode.Strike:
                    TickStrike();
                    break;
                case FpvDroneMode.DropRun:
                    TickDropRun();
                    break;
                case FpvDroneMode.Return:
                    TickReturn();
                    break;
                case FpvDroneMode.Landing:
                    TickLanding();
                    break;
                case FpvDroneMode.Leaving:
                    TickLeaving();
                    break;
                default:
                    TickHover();
                    break;
            }

            if (!Destroyed && Spawned && IsAway && mode == FpvDroneMode.Hover && batteryTicks <= TicksHome() + DroneExpedition.SmallDroneReserveTicks)
            {
                Messages.Message("HD_Expedition_EnduranceOut".Translate(LabelNoCount), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent, false);
                ReturnToBase();
            }

            if (!Destroyed)
            {
                if (ticksSinceLaunch % RevealIntervalTicks == 0 && IsSpotting)
                {
                    RevealBelow();
                }

                MaintainLoopSound();
            }
        }

        /// <summary>Target acquisition: uncovers fogged open-sky ground the camera can see.</summary>
        private void RevealBelow()
        {
            // The fog grid is the player's view; a hostile drone's camera is not.
            if (OwnerFaction != Faction.OfPlayer) return;
            int cells = GenRadial.NumCellsInRadius(FpvModules.SpotterRadius);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 cell = Position + GenRadial.RadialPattern[i];
                if (cell.InBounds(Map) && Map.fogGrid.IsFogged(cell) && !cell.Roofed(Map))
                {
                    Map.fogGrid.Unfog(cell);
                }
            }
        }

        private void TickDropRun()
        {
            if (targetThing != null)
            {
                if (targetThing.Destroyed || !targetThing.Spawned || targetThing.Map != Map)
                {
                    targetThing = null;
                }
                else
                {
                    destination = targetThing.Position;
                }
            }

            if ((Ground?.Rounds ?? 0) <= 0)
            {
                mode = FpvDroneMode.Hover;
                return;
            }

            Vector2 target = CellCenter(destination);
            FlyToward(target, stop: true, Profile.CruiseSpeed);
            if (Vector2.Distance(FlatPosition, target) <= DropDistance && speed <= DropSpeed)
            {
                ReleaseRound();
            }
        }

        private void ReleaseRound()
        {
            ThingDef dropDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvDroppedRound.DefName);
            Building_FpvDrone ground = Ground;
            if (dropDef != null && ground?.RoundDef != null
                && GenSpawn.Spawn(ThingMaker.MakeThing(dropDef), Position, Map) is FpvDroppedRound round)
            {
                round.Release(ground.RoundDef, exactPosition + new Vector3(0f, 0f, AltitudeFactor * 0.45f));
                ground.Notify_RoundReleased();
            }

            targetThing = null;
            mode = FpvDroneMode.Hover;
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            EndLoopSound();
            base.Destroy(mode);
        }

        private void TickHover()
        {
            if (!destination.IsValid || !destination.InBounds(Map))
            {
                destination = Position;
            }

            FlyToward(CellCenter(destination), stop: true, Profile.CruiseSpeed);
        }

        private void TickStrike()
        {
            if (targetThing != null)
            {
                if (targetThing.Destroyed || !targetThing.Spawned || targetThing.Map != Map)
                {
                    targetThing = null;
                }
                else
                {
                    destination = targetThing.Position;
                }
            }

            Vector2 target = CellCenter(destination);
            Vector2 previous = FlatPosition;
            FlyToward(target, stop: false, Profile.MaxSpeed);
            if (DistanceToSegment(target, previous, FlatPosition) <= ImpactDistance)
            {
                Impact();
            }
        }

        private void TickReturn()
        {
            if (!home.IsValid || !home.InBounds(Map))
            {
                home = Position;
            }

            Vector2 target = CellCenter(home);
            FlyToward(target, stop: true, Profile.CruiseSpeed);
            if (Vector2.Distance(FlatPosition, target) <= LandDistance)
            {
                mode = FpvDroneMode.Landing;
                landingTicks = 0;
            }
        }

        /// <summary>Straight out toward the destination until clear of the map, then into the world.</summary>
        private void TickLeaving()
        {
            Fly(departHeading, Profile.CruiseSpeed, mayLeave: true);
            if (DroneExpedition.IsClearOfMap(FlatPosition, new Vector2(Map.Size.x, Map.Size.z)))
            {
                DroneExpedition.Depart(this, departDestination, departHomeward);
            }
        }

        private void TickLanding()
        {
            landingTicks++;
            Fly(heading, 0f);
            if (landingTicks >= LandingTicks)
            {
                SetDown();
            }
        }

        /// <summary>Flies to a point; with <paramref name="stop"/> it slows to hover on it.</summary>
        private void FlyToward(Vector2 point, bool stop, float cruise)
        {
            DroneFlightState state = FlightState;
            float distance = Vector2.Distance(state.Position, point);
            float wanted = stop ? MathF.Min(cruise, DroneFlightModel.StoppingSpeed(Profile, distance - ArrivalDistance)) : cruise;
            float desiredHeading = distance > ArrivalDistance * 2f ? DroneFlightModel.HeadingToward(Profile, state, point) : heading;
            Fly(desiredHeading, wanted);
        }

        private void Fly(float desiredHeading, float desiredSpeed, bool mayLeave = false)
        {
            DroneFlightState state = FlightState;
            Vector2 mapSize = new Vector2(Map.Size.x, Map.Size.z);
            if (!mayLeave)
            {
                desiredHeading = DroneFlightModel.KeepNearMap(state.Position, mapSize, DroneFlightModel.OffMapMargin(Profile), desiredHeading);
            }

            DroneFlightModel.Step(Profile, ref state, desiredHeading, desiredSpeed);
            exactPosition = new Vector3(state.Position.X, exactPosition.Y, state.Position.Y);
            heading = state.Heading;
            speed = state.Speed;
            turnRate = state.TurnRate;
            lastDesiredHeading = state.LastDesiredHeading;
            hasDesiredHeading = state.HasDesiredHeading;

            IntVec3 cell = new IntVec3(
                Math.Clamp((int)MathF.Floor(exactPosition.X), 0, Map.Size.x - 1),
                0,
                Math.Clamp((int)MathF.Floor(exactPosition.Z), 0, Map.Size.z - 1));
            if (cell != Position)
            {
                Position = cell;
            }

            RecordFiber();
        }

        /// <summary>The fiber lies where the drone has flown: a new point every <see cref="FiberSpacing"/> cells of path.</summary>
        private void RecordFiber()
        {
            if (Ground?.Fiber != true || fiberPath.Count < 2 || !IsOverMap)
            {
                return;
            }

            float dx = exactPosition.X - fiberPath[fiberPath.Count - 2];
            float dz = exactPosition.Z - fiberPath[fiberPath.Count - 1];
            if (dx * dx + dz * dz >= FiberSpacing * FiberSpacing)
            {
                fiberPath.Add(exactPosition.X);
                fiberPath.Add(exactPosition.Z);
            }
        }

        private DroneFlightState FlightState => new DroneFlightState
        {
            Position = FlatPosition,
            Heading = heading,
            Speed = speed,
            TurnRate = turnRate,
            LastDesiredHeading = lastDesiredHeading,
            HasDesiredHeading = hasDesiredHeading
        };

        private bool IsOverMap => Map != null && DroneFlightModel.IsInside(FlatPosition, new Vector2(Map.Size.x, Map.Size.z));

        private static Vector2 CellCenter(IntVec3 cell) => new Vector2(cell.x + 0.5f, cell.z + 0.5f);

        private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float lengthSquared = segment.LengthSquared();
            float t = lengthSquared < 1e-6f ? 0f : Math.Clamp(Vector2.Dot(point - start, segment) / lengthSquared, 0f, 1f);
            return Vector2.Distance(point, start + segment * t);
        }

        private void Impact()
        {
            Map map = Map;
            IntVec3 cell = destination.IsValid && destination.InBounds(map) ? destination : Position;
            Thing target = targetThing;
            FpvModule module = Module;
            Thing carried = grounded;
            grounded = null;
            FpvModules.ThrowFragments(cell, map, FpvModules.WarheadFragments(module), this);
            Destroy(DestroyMode.Vanish);
            if (carried != null && !carried.Destroyed)
            {
                carried.Destroy(DestroyMode.Vanish);
            }

            Thing struck = target != null && !target.Destroyed && target.Spawned && target.Map == map ? target : null;
            if (ExternalWarheadImpact != null && ExternalWarheadImpact(this, map, cell, struck, module))
            {
                return;
            }

            // Direct hit, then the blast (WarheadDelivery): no blast on the corpse of a target the hit killed.
            FpvModules.Warhead(module, out float radius, out int damage, out float penetration, out int directDamage, out float directPenetration);
            if (target != null && !target.Destroyed && target.Spawned && target.Map == map)
            {
                WarheadDelivery.Strike(target, new DamageInfo(DamageDefOf.Bomb, directDamage, directPenetration, heading));
            }

            GenExplosion.DoExplosion(cell, map, radius, DamageDefOf.Bomb, null, damage, penetration);
        }

        /// <summary>Lands: the ground building comes back on the nearest free cell, or the packed drone and modules go back to the operator.</summary>
        private void SetDown()
        {
            Map map = Map;
            IntVec3 near = Position;
            Thing carried = grounded;
            grounded = null;
            bool wasSelected = Find.Selector.IsSelected(this);
            Pawn pawn = operatorPawn;
            bool item = fromItem;
            Rot4 rotation = Rot4.FromAngleFlat(heading);
            Destroy(DestroyMode.Vanish);
            if (carried == null || carried.Destroyed || map == null)
            {
                return;
            }

            Recover(carried, item, pawn, map, near, rotation, wasSelected);
        }

        /// <summary>The items a packed-item flight leaves: the unused module, the loaded round and the packed drone (spent fiber is gone).</summary>
        public static List<Thing> Unpack(Building_FpvDrone frame)
        {
            frame.Notify_FlightEnded();
            frame.StripFitting(out FpvModule module, out ThingDef round, out int rounds);
            List<Thing> things = new List<Thing>();
            AddStack(things, FpvModules.ItemDef(module), module == FpvModule.None ? 0 : 1);
            AddStack(things, round, rounds);
            Thing packed = MinifyUtility.MakeMinified(frame);
            if (packed != null)
            {
                things.Add(packed);
            }

            return things;
        }

        private static void AddStack(List<Thing> things, ThingDef def, int count)
        {
            if (def == null || count <= 0)
            {
                return;
            }

            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            things.Add(thing);
        }

        /// <summary>
        /// Puts a carried FPV back: a drone launched from a building is set down as that building on the nearest free
        /// cell (packed up if there is none); one thrown from an inventory goes back as the packed item with its module
        /// and loaded round (the spent fiber is gone), into the operator's inventory when close, else onto the ground.
        /// </summary>
        public static void Recover(Thing carried, bool wasItem, Pawn pawn, Map map, IntVec3 near, Rot4 rotation, bool select)
        {
            Building_FpvDrone frame = carried as Building_FpvDrone;
            frame?.Notify_FlightEnded();
            if (wasItem && frame != null)
            {
                foreach (Thing thing in Unpack(frame))
                {
                    DroneCarry.HandBack(thing, pawn, map, near);
                }

                return;
            }

            for (int i = 0; i < LandingSearchCells; i++)
            {
                IntVec3 cell = near + GenRadial.RadialPattern[i];
                if (CanLandOn(cell, map))
                {
                    GenSpawn.Spawn(carried, cell, map, rotation);
                    if (select)
                    {
                        Find.Selector.Select(carried, playSound: false, forceDesignatorDeselect: false);
                    }

                    return;
                }
            }

            GenPlace.TryPlaceThing(MinifyUtility.MakeMinified(carried), near, map, ThingPlaceMode.Near);
        }

        private static bool CanLandOn(IntVec3 cell, Map map)
        {
            return cell.InBounds(map) && cell.Standable(map) && !cell.Fogged(map)
                && cell.GetEdifice(map) == null && cell.GetFirstBuilding(map) == null;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            foreach (Gizmo gizmo in CommandGizmos())
            {
                yield return gizmo;
            }
        }

        /// <summary>Commands shown on the drone and, for one thrown from an inventory, on the military tablet.</summary>
        public IEnumerable<Gizmo> CommandGizmos()
        {
            if (OwnerFaction != Faction.OfPlayer || Destroyed || !Spawned)
            {
                yield break;
            }

            bool landing = mode == FpvDroneMode.Landing;
            string landingReason = "HD_FpvDrone_Landing".Translate().ToString();

            if (FpvModules.IsWarhead(Module))
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_FpvDrone_Strike_Label".Translate().ToString(),
                    defaultDesc = "HD_FpvDrone_Strike_Desc".Translate(FpvModules.Label(Module)).ToString(),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", false) ?? BaseContent.BadTex,
                    Disabled = landing,
                    disabledReason = landingReason,
                    action = () => BeginTargeting(FpvDroneMode.Strike)
                };
            }

            if (Module == FpvModule.MortarDrop)
            {
                int rounds = Ground?.Rounds ?? 0;
                Command_Action drop = new Command_Action
                {
                    defaultLabel = "HD_FpvDrone_Drop_Label".Translate().ToString(),
                    defaultDesc = "HD_FpvDrone_Drop_Desc".Translate().ToString(),
                    icon = Ground?.RoundDef?.uiIcon ?? ContentFinder<Texture2D>.Get("UI/Commands/Attack", false) ?? BaseContent.BadTex,
                    action = () => BeginTargeting(FpvDroneMode.DropRun)
                };
                if (landing)
                {
                    drop.Disable(landingReason);
                }
                else if (rounds <= 0)
                {
                    drop.Disable("HD_FpvDrone_NoRounds".Translate());
                }

                yield return drop;
            }

            if (Module == FpvModule.TargetAcquisition)
            {
                float range = TargetAcquisition.DeviceProps(this)?.range ?? 0f;
                Command_Action acquire = TargetAcquisition.Command(this, () =>
                    TargetAcquisition.BeginTargeting(Map, Position, range, point => TargetAcquisition.ChooseOperator(Map, this, point, Map)));
                if (!IsSpotting)
                {
                    acquire.Disable(landing ? landingReason : "HD_Acquire_DroneNotReady".Translate().ToString());
                }
                yield return acquire;
            }

            yield return new Command_Action
            {
                defaultLabel = "HD_FpvDrone_Move_Label".Translate().ToString(),
                defaultDesc = "HD_FpvDrone_Move_Desc".Translate().ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                Disabled = landing,
                disabledReason = landingReason,
                action = () => BeginTargeting(FpvDroneMode.Hover)
            };

            yield return new Command_Action
            {
                defaultLabel = "HD_FpvDrone_Return_Label".Translate().ToString(),
                defaultDesc = "HD_FpvDrone_Return_Desc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Halt", false) ?? BaseContent.BadTex,
                Disabled = landing,
                disabledReason = landingReason,
                action = ReturnToBase
            };

            Command_Action expedition = new Command_Action
            {
                defaultLabel = "HD_Mq1_Expedition_Label".Translate().ToString(),
                defaultDesc = "HD_SmallDrone_Expedition_Desc".Translate(DroneExpedition.TransitTicksPerTile.ToStringTicksToPeriod(),
                    LoiterTicks.ToStringTicksToPeriod()).ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/FormCaravan", false) ?? def.uiIcon ?? BaseContent.BadTex,
                action = () => DroneExpedition.BeginTargeting(this)
            };
            if (landing || !CanTakeCommands)
            {
                expedition.Disable(landing ? landingReason : "HD_Uav_Busy".Translate().ToString());
            }
            else if (HasFiber)
            {
                expedition.Disable("HD_FpvDrone_Expedition_Fiber".Translate());
            }

            yield return expedition;
        }

        private void BeginTargeting(FpvDroneMode order)
        {
            Map map = Map;
            if (map == null)
            {
                return;
            }

            bool things = order != FpvDroneMode.Hover;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetBuildings = things,
                canTargetItems = false,
                canTargetPawns = things,
                validator = target => target.Cell.InBounds(map)
            }, target =>
            {
                if (Destroyed || !Spawned)
                {
                    return;
                }

                if (order == FpvDroneMode.Strike)
                {
                    Strike(target);
                }
                else if (order == FpvDroneMode.DropRun)
                {
                    DropOn(target);
                }
                else
                {
                    MoveTo(target.Cell);
                }
            });
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string battery = "HD_FpvDrone_Battery".Translate(Math.Max(0, batteryTicks).ToStringTicksToPeriod()).ToString()
                + "\n" + "HD_FpvDrone_Inspect_Module".Translate(FpvModules.Label(Module)).ToString();
            if (Module == FpvModule.MortarDrop)
            {
                battery += "\n" + "HD_FpvDrone_Inspect_Rounds".Translate(Ground?.Rounds ?? 0, Ground?.RoundDef?.label ?? "-").ToString();
            }

            return text.NullOrEmpty() ? battery : text + "\n" + battery;
        }

        private void MaintainLoopSound()
        {
            if (loopSustainer == null || loopSustainer.Ended)
            {
                SoundInfo info = SoundInfo.InMap(new TargetInfo(this), MaintenanceType.PerTick);
                info.volumeFactor = 0.7f;
                loopSustainer = SoundStarter.TrySpawnSustainer(SoundDef.Named("HD_DroneFlight_Loop"), info);
            }

            loopSustainer?.Maintain();
        }

        private void EndLoopSound()
        {
            if (loopSustainer != null && !loopSustainer.Ended)
            {
                loopSustainer.End();
            }

            loopSustainer = null;
        }

        /// <summary>0 on the ground, 1 at hover height; climbs after launch, sinks when landing or striking.</summary>
        private float AltitudeFactor
        {
            get
            {
                float factor = Math.Clamp(ticksSinceLaunch / 30f, 0f, 1f);
                if (mode == FpvDroneMode.Landing)
                {
                    factor = MathF.Min(factor, 1f - landingTicks / (float)LandingTicks);
                }
                else if (mode == FpvDroneMode.Strike)
                {
                    float distance = Vector2.Distance(FlatPosition, CellCenter(destination));
                    factor = MathF.Min(factor, Math.Clamp(distance / 6f, 0.1f, 1f));
                }

                float bob = MathF.Sin((Find.TickManager?.TicksGame ?? 0) * 0.09f + thingIDNumber) * 0.04f;
                return Math.Clamp(factor + bob * factor, 0f, 1f);
            }
        }

        /// <summary>
        /// Drawn with the three-direction 64-degree flight sprites (rotor discs instead of blades): the one nearest
        /// the heading, unrotated (west mirrors east), lifted and enlarged slightly with altitude over a ground shadow.
        /// </summary>
        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            if (!IsOverMap)
            {
                return;
            }

            float altitude = AltitudeFactor;
            Rot4 facing = Rot4.FromAngleFlat(heading);
            Vector3 position = NativeDrawPosition;
            string suffix = Ground?.VariantSuffix ?? "";
            Graphic graphic = Building_FpvDrone.VariantGraphic(FlyingTexPrefix + suffix, ShaderDatabase.Transparent, def.graphicData.drawSize);
            Vector2 drawSize = new Vector2(graphic.drawSize.x, graphic.drawSize.y);

            if (Ground?.Fiber == true)
            {
                DrawFiber(position, altitude);
            }

            // Top-down silhouette of the flying drone (rotor discs included), turned with the heading.
            Vector3 shadow = position;
            shadow.Y = AltitudeLayer.Shadows.AltitudeFor();
            float shadowScale = 1f - altitude * 0.12f;
            Vector3 shadowSize = new Vector3(drawSize.X * shadowScale, 1f, drawSize.Y * shadowScale);
            Quaternion shadowRotation = Quaternion.AngleAxis(heading, Vector3.UnitY);
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(shadow, shadowRotation, shadowSize).ToGame(), ShadowMaterial(suffix), 0);

            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            position.Z += altitude * 0.45f;
            float scale = 0.9f + altitude * 0.15f;
            Vector3 size = new Vector3(scale, 1f, scale);
            Graphics.DrawMesh(graphic.MeshAt(facing), SpatialMath.CreateTransform(position, Quaternion.Identity, size).ToGame(), graphic.MatAt(facing), 0);
        }

        private static Material ShadowMaterial(string suffix)
        {
            if (!ShadowMaterials.TryGetValue(suffix, out Material material))
            {
                material = MaterialPool.MatFrom(ShadowTexPrefix + suffix, ShaderDatabase.Transparent, ShadowColor.ToGame());
                ShadowMaterials[suffix] = material;
            }

            return material;
        }

        /// <summary>
        /// The optical fiber as it lies in life: a hair-thin glassy thread left along the whole flown path (it is paid out
        /// from the drone, not stretched to it), pale with a faint halo and a glint that runs along it. Only the last
        /// few cells behind the drone rise off the ground in a sag up to it; the rest lies on the ground. Each point of
        /// the path is drawn at its own position, so it follows every turn the drone made.
        /// </summary>
        private void DrawFiber(Vector3 dronePosition, float altitude)
        {
            int count = fiberPath.Count / 2;
            if (count < 1)
            {
                return;
            }

            fiberCoreMaterials ??= new[] { 0.28f, 0.5f, 0.85f }.Select(alpha =>
                SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.88f, 0.93f, 0.95f, alpha).ToGame(), false)).ToArray();
            fiberHaloMaterial ??= SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.8f, 0.9f, 1f, 0.1f).ToGame(), false);

            CellRect view = Find.CameraDriver.CurrentViewRect.ExpandedBy(3);
            float groundY = AltitudeLayer.Shadows.AltitudeFor() + 0.01f;
            float liftedY = AltitudeLayer.MoteLow.AltitudeFor();
            float lift = altitude * FiberLiftCells;
            int ticks = Find.TickManager?.TicksGame ?? 0;

            // Walk back from the drone; the sag is measured along the path.
            float prevX = dronePosition.X;
            float prevZ = dronePosition.Z;
            float prevHeight = lift;
            float along = 0f;
            for (int i = count - 1; i >= 0; i--)
            {
                float x = fiberPath[i * 2];
                float z = fiberPath[i * 2 + 1];
                float dx = prevX - x;
                float dz = prevZ - z;
                float step = MathF.Sqrt(dx * dx + dz * dz);
                along += step;
                float height = lift * Sag(along);
                if (step > 0.001f && (view.Contains(new IntVec3((int)x, 0, (int)z)) || view.Contains(new IntVec3((int)prevX, 0, (int)prevZ))))
                {
                    float y = height > 0.02f || prevHeight > 0.02f ? liftedY : groundY;
                    UnityEngine.Vector3 from = new Vector3(x, y, z + height).ToGame();
                    UnityEngine.Vector3 to = new Vector3(prevX, y, prevZ + prevHeight).ToGame();
                    GenDraw.DrawLineBetween(from, to, fiberHaloMaterial, 0.07f);
                    int glint = ((int)(i * 0.4f + ticks * 0.05f)) % fiberCoreMaterials.Length;
                    GenDraw.DrawLineBetween(from, to, fiberCoreMaterials[glint], 0.018f);
                }

                prevX = x;
                prevZ = z;
                prevHeight = height;
            }
        }

        /// <summary>Share of the drone's height the fiber still has at this path distance behind it: a smooth sag to the ground.</summary>
        private static float Sag(float distance)
        {
            float t = Math.Clamp(1f - distance / FiberSagCells, 0f, 1f);
            return t * t;
        }
    }
}
