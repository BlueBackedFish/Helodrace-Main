using System;
using System.Collections.Generic;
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
    public enum UavMode
    {
        Orbit,
        Strike,
        Return,
        Landing,
        Leaving,
        /// <summary>Ground roll and lift-off (MQ-1).</summary>
        TakeOff,
        /// <summary>Braking on the ground after touchdown (MQ-1).</summary>
        Rollout
    }

    /// <summary>
    /// A fixed-wing reconnaissance drone (Docs/Drone_Flight.md): it holds an orbit round a point on the fixed-wing
    /// profile of <see cref="DroneFlightModel"/>, uncovers fogged open ground below it, and is drawn as a top-down
    /// sprite turned with its heading over a shadow offset by its height. A turn too wide for the map is finished
    /// off the map. Subclasses decide how it arrives, ends its flight and what extra commands it has.
    /// </summary>
    [StaticConstructorOnStartup]
    public abstract class FixedWingUav : ThingWithComps
    {
        private const int RevealIntervalTicks = 60;
        private const float ShadowAlpha = 0.25f;
        private static readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();

        protected Vector3 exactPosition;
        protected float heading;
        protected float speed;
        private float turnRate;
        private float lastDesiredHeading;
        private bool hasDesiredHeading;
        protected UavMode mode = UavMode.Orbit;
        protected IntVec3 orbitCenter = IntVec3.Invalid;
        private int orbitSign = 1;
        protected int flightTicks;
        protected int enduranceTicks;
        protected int landingTicks;
        private Sustainer loopSustainer;

        protected abstract DroneFlightProfile Profile { get; }
        protected abstract float OrbitRadius { get; }
        protected abstract float RevealRadius { get; }
        /// <summary>Draw-lift and shadow offset south at full height, cells.</summary>
        protected abstract float LiftCells { get; }
        protected abstract float ShadowOffsetCells { get; }
        protected abstract string ShadowTexPath { get; }
        protected abstract int MaxEnduranceTicks { get; }
        protected virtual string BodyTexPath => def.graphicData.texPath;
        protected virtual float LoopVolume => 0.8f;
        protected virtual int ClimbTicks => 60;
        public abstract Faction OwnerFaction { get; }

        private Vector3 NativeDrawPosition => exactPosition == default ? base.DrawPos.ToNative() : exactPosition;
        public override UnityEngine.Vector3 DrawPos => NativeDrawPosition.ToGame();
        protected Vector2 FlatPosition => new Vector2(exactPosition.X, exactPosition.Z);
        protected Vector2 MapSize => new Vector2(Map.Size.x, Map.Size.z);
        protected bool IsOverMap => Map != null && DroneFlightModel.IsInside(FlatPosition, MapSize);
        public bool CanTakeCommands => mode != UavMode.Landing && mode != UavMode.Leaving && mode != UavMode.TakeOff && mode != UavMode.Rollout;
        public int EnduranceTicksLeft => Math.Max(0, enduranceTicks);

        protected void BeginFlight(Vector2 position, float startHeading, float startSpeed, IntVec3 center)
        {
            exactPosition = new Vector3(position.X, 0f, position.Y);
            heading = DroneFlightModel.NormalizeHeading(startHeading);
            speed = startSpeed;
            turnRate = 0f;
            hasDesiredHeading = false;
            flightTicks = 0;
            enduranceTicks = MaxEnduranceTicks;
            SetOrbit(center);
            SyncPosition();
        }

        /// <summary>Puts the aircraft at a point in level flight, as when it comes in over the edge of another map.</summary>
        protected void PlaceInFlight(Vector2 position, float startHeading, float startSpeed)
        {
            exactPosition = new Vector3(position.X, 0f, position.Y);
            heading = DroneFlightModel.NormalizeHeading(startHeading);
            speed = startSpeed;
            turnRate = 0f;
            hasDesiredHeading = false;
            SyncPosition();
        }

        public void SetOrbit(IntVec3 center)
        {
            if (Map == null || !center.InBounds(Map) || !CanTakeCommands)
            {
                return;
            }

            orbitCenter = center;
            orbitSign = DroneFlightModel.EntrySign(FlightState, CellCenter(center), OrbitRadius);
            mode = UavMode.Orbit;
            OnOrbitSet();
        }

        protected virtual void OnOrbitSet() { }

        public override void ExposeData()
        {
            base.ExposeData();
            NativeVectorScribe.Look(ref exactPosition, "exactPosition");
            Scribe_Values.Look(ref heading, "heading");
            Scribe_Values.Look(ref speed, "speed");
            Scribe_Values.Look(ref turnRate, "turnRate");
            Scribe_Values.Look(ref lastDesiredHeading, "lastDesiredHeading");
            Scribe_Values.Look(ref hasDesiredHeading, "hasDesiredHeading");
            Scribe_Values.Look(ref mode, "mode", UavMode.Orbit);
            Scribe_Values.Look(ref orbitCenter, "orbitCenter", IntVec3.Invalid);
            Scribe_Values.Look(ref orbitSign, "orbitSign", 1);
            Scribe_Values.Look(ref flightTicks, "flightTicks");
            Scribe_Values.Look(ref enduranceTicks, "enduranceTicks");
            Scribe_Values.Look(ref landingTicks, "landingTicks");
        }

        protected override void Tick()
        {
            base.Tick();
            if (Map == null)
            {
                return;
            }

            flightTicks++;
            if (CanTakeCommands && --enduranceTicks <= 0)
            {
                OnEnduranceSpent();
            }

            TickMode();
            if (Destroyed)
            {
                return;
            }

            if (flightTicks % RevealIntervalTicks == 0 && IsOverMap && mode != UavMode.Landing)
            {
                RevealBelow();
            }

            MaintainLoopSound();
        }

        /// <summary>One tick of the current mode; the base flies the orbit.</summary>
        protected virtual void TickMode()
        {
            if (!orbitCenter.IsValid || !orbitCenter.InBounds(Map))
            {
                orbitCenter = Position;
            }

            // Like an aircraft: straight along the tangent line into the circle, then a steady turn round it.
            DroneFlightState state = FlightState;
            Fly(DroneFlightModel.LoiterHeading(state, CellCenter(orbitCenter), OrbitRadius, orbitSign), Profile.CruiseSpeed);
        }

        protected abstract void OnEnduranceSpent();

        /// <summary>Flies one tick. Off the map it keeps its edge cell; past the margin it turns back unless leaving.</summary>
        protected void Fly(float desiredHeading, float desiredSpeed, bool mayLeave = false)
        {
            DroneFlightState state = FlightState;
            if (!mayLeave)
            {
                desiredHeading = DroneFlightModel.KeepNearMap(state.Position, MapSize, DroneFlightModel.OffMapMargin(Profile), desiredHeading);
            }

            DroneFlightModel.Step(Profile, ref state, desiredHeading, desiredSpeed);
            exactPosition = new Vector3(state.Position.X, exactPosition.Y, state.Position.Y);
            heading = state.Heading;
            speed = state.Speed;
            turnRate = state.TurnRate;
            lastDesiredHeading = state.LastDesiredHeading;
            hasDesiredHeading = state.HasDesiredHeading;
            SyncPosition();
        }

        protected void SyncPosition()
        {
            if (Map == null)
            {
                return;
            }

            IntVec3 cell = new IntVec3(
                Math.Clamp((int)MathF.Floor(exactPosition.X), 0, Map.Size.x - 1),
                0,
                Math.Clamp((int)MathF.Floor(exactPosition.Z), 0, Map.Size.z - 1));
            if (cell != Position)
            {
                Position = cell;
            }
        }

        protected DroneFlightState FlightState => new DroneFlightState
        {
            Position = FlatPosition,
            Heading = heading,
            Speed = speed,
            TurnRate = turnRate,
            LastDesiredHeading = lastDesiredHeading,
            HasDesiredHeading = hasDesiredHeading
        };

        protected static Vector2 CellCenter(IntVec3 cell) => new Vector2(cell.x + 0.5f, cell.z + 0.5f);

        /// <summary>Uncovers fogged open-sky cells below: the camera sees ground, not under roofs.</summary>
        private void RevealBelow()
        {
            Map map = Map;
            int cells = GenRadial.NumCellsInRadius(RevealRadius);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 cell = Position + GenRadial.RadialPattern[i];
                if (cell.InBounds(map) && map.fogGrid.IsFogged(cell) && !cell.Roofed(map))
                {
                    map.fogGrid.Unfog(cell);
                }
            }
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

        /// <summary>Commands shown on the drone and on whatever controls it (tablet, computer).</summary>
        public virtual IEnumerable<Gizmo> CommandGizmos()
        {
            if (OwnerFaction != Faction.OfPlayer || Destroyed || !Spawned)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "HD_Uav_SetOrbit_Label".Translate().ToString(),
                defaultDesc = "HD_Uav_SetOrbit_Desc".Translate().ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                Disabled = !CanTakeCommands,
                disabledReason = "HD_Uav_Busy".Translate().ToString(),
                action = BeginOrbitTargeting
            };
        }

        private void BeginOrbitTargeting()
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
                if (Spawned && !Destroyed)
                {
                    SetOrbit(target.Cell);
                }
            }, target =>
            {
                if (target.Cell.InBounds(map))
                {
                    GenDraw.DrawRadiusRing(target.Cell, OrbitRadius);
                }
            });
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string endurance = "HD_Uav_Endurance".Translate(EnduranceTicksLeft.ToStringTicksToPeriod()).ToString();
            return text.NullOrEmpty() ? endurance : text + "\n" + endurance;
        }

        public override void Destroy(DestroyMode destroyMode = DestroyMode.Vanish)
        {
            EndLoopSound();
            base.Destroy(destroyMode);
        }

        private void MaintainLoopSound()
        {
            if (!IsOverMap)
            {
                EndLoopSound();
                return;
            }

            if (loopSustainer == null || loopSustainer.Ended)
            {
                SoundInfo info = SoundInfo.InMap(new TargetInfo(this), MaintenanceType.PerTick);
                info.volumeFactor = LoopVolume;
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

        /// <summary>0 on the ground, 1 at working height: climbs after launch, sinks while landing.</summary>
        protected virtual float AltitudeFactor
        {
            get
            {
                float factor = Math.Clamp(flightTicks / (float)Math.Max(1, ClimbTicks), 0f, 1f);
                return mode == UavMode.Landing ? MathF.Min(factor, 1f - Math.Clamp(landingTicks / (float)LandingDuration, 0f, 1f)) : factor;
            }
        }

        protected virtual int LandingDuration => 60;

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            if (!IsOverMap)
            {
                return;
            }

            float altitude = AltitudeFactor;
            float size = def.graphicData.drawSize.x;
            Quaternion rotation = Quaternion.AngleAxis(heading, Vector3.UnitY);
            Vector3 position = NativeDrawPosition;
            // Rolled into a turn, the top-down sprite and its shadow are drawn narrower across the wings.
            float span = DroneFlightModel.BankSpanScale(DroneFlightModel.BankShare(Profile, turnRate));

            Vector3 shadow = position;
            shadow.Y = AltitudeLayer.Shadows.AltitudeFor();
            shadow.Z -= altitude * ShadowOffsetCells;
            float shadowSize = size * (1f - altitude * 0.1f);
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(shadow, rotation, new Vector3(shadowSize * span, 1f, shadowSize)).ToGame(),
                MaterialFor(ShadowTexPath, ShadowAlpha), 0);

            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            position.Z += altitude * LiftCells;
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(position, rotation, new Vector3(size * span, 1f, size)).ToGame(),
                MaterialFor(BodyTexPath, 1f), 0);
        }

        private static Material MaterialFor(string texPath, float alpha)
        {
            string key = texPath + "|" + alpha;
            if (!Materials.TryGetValue(key, out Material material))
            {
                material = MaterialPool.MatFrom(texPath, ShaderDatabase.Transparent, new Color(1f, 1f, 1f, alpha).ToGame());
                Materials[key] = material;
            }

            return material;
        }

    }

    /// <summary>
    /// RQ-11 Raven: an item a colonist carries; a colonist wearing a military tablet throws it by hand and flies it
    /// from the tablet. Recalled, it glides in to the operator, who catches it back into their inventory (it lands
    /// beside them if they cannot). A flat battery (2 in-game hours) glides it down where it is. It can also go on an
    /// expedition (<see cref="DroneExpedition"/>) to a place on a tile right next to its map's, and be sent from a caravan.
    /// </summary>
    public class RavenUav : FixedWingUav, IExpeditionAircraft
    {
        public const string FlyingDefName = "HD_RQ11_Flying";
        public const string ItemDefName = "HD_RQ11Raven";
        private const float CatchDistance = 2.5f;

        private static readonly DroneFlightProfile RavenProfile = new DroneFlightProfile
        {
            CruiseSpeed = 0.12f,
            MaxSpeed = 0.16f,
            MinSpeed = 0.09f,
            Acceleration = 0.004f,
            Deceleration = 0.004f,
            MaxTurnDegreesPerTick = 4f,
            TurnRateChangePerTick = 0.5f,
            HeadingGain = 0.15f
        };

        /// <summary>The RQ-11 item this flight came from; caught or set down again on landing.</summary>
        private Thing grounded;
        private Pawn linkedOperator;
        private Thing linkedTablet;
        /// <summary>The map it was thrown on, and where its operator stood; it comes back there from an expedition.</summary>
        private Map homeMap;
        private IntVec3 launchCell = IntVec3.Invalid;
        private Caravan homeCaravan;
        private MapParent departDestination;
        private bool departHomeward;
        private float departHeading;

        protected override DroneFlightProfile Profile => RavenProfile;
        protected override float OrbitRadius => 6f;
        protected override float RevealRadius => 10f;
        protected override float LiftCells => 0.8f;
        protected override float ShadowOffsetCells => 1.2f;
        protected override string ShadowTexPath => "Weapons/ModernWar/Drones/HD_RQ11_Shadow";
        protected override int MaxEnduranceTicks => 5000; // 2 in-game hours
        protected override float LoopVolume => 0.5f;
        protected override int LandingDuration => 40;
        public override Faction OwnerFaction => grounded?.Faction ?? linkedOperator?.Faction;
        /// <summary>The colonist flying it from the tablet.</summary>
        public Pawn Operator => linkedOperator;
        public Thing AircraftThing => this;
        public Map HomeMap => homeMap;
        public Caravan HomeCaravan => homeCaravan;
        public bool AdjacentOnly => true;
        public string TransitDefName => "HD_RQ11Transit";
        public int LoiterTicks => DroneExpedition.SmallDroneLoiterTicks;
        public bool IsAway => Map != null && Map != homeMap;
        public static float CruiseSpeedValue => RavenProfile.CruiseSpeed;
        public static int EnduranceValue => 5000;

        public void Launch(Thing raven, Pawn operatorPawn, Thing tablet, IntVec3 center)
        {
            grounded = raven;
            linkedOperator = operatorPawn;
            linkedTablet = tablet;
            homeMap = Map;
            launchCell = Position;
            Vector2 start = CellCenter(Position);
            Vector2 toward = CellCenter(center) - start;
            BeginFlight(start, toward.LengthSquared() > 0.01f ? DroneFlightModel.HeadingOf(toward) : operatorPawn.Rotation.AsAngle,
                RavenProfile.CruiseSpeed, center);
        }

        /// <summary>Prepares a Raven taken from a caravan pawn's pack for its first leg across the world (it is on no map yet).</summary>
        public void PrepareFromCaravan(Thing raven, Pawn operatorPawn, Caravan caravan)
        {
            grounded = raven;
            linkedOperator = operatorPawn;
            homeCaravan = caravan;
            enduranceTicks = MaxEnduranceTicks;
        }

        public void Recall() => ReturnToBase();

        /// <summary>Back to its operator: over another map it first flies back across the world.</summary>
        public void ReturnToBase()
        {
            if (!CanTakeCommands)
            {
                return;
            }

            if (IsAway)
            {
                BeginDeparture(null, true);
            }
            else
            {
                mode = UavMode.Return;
            }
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
            mode = UavMode.Leaving;
        }

        /// <summary>Flight time left to its operator: out of this map, across the world, and in from the edge.</summary>
        private int TicksHome()
        {
            PlanetTile here = Map.Tile;
            PlanetTile home = DroneExpedition.HomeTile(this, here);
            float speed = RavenProfile.CruiseSpeed;
            int leave = DroneExpedition.TicksToClear(FlatPosition, DroneExpedition.HeadingFromTo(here, home, heading), MapSize, speed);
            return (IsAway ? leave + DroneExpedition.TransitTicks(here, home) : 0) + HomeLandingTicks();
        }

        private int HomeLandingTicks() => homeMap != null ? DroneExpedition.TicksFromCentreToLeave(homeMap, RavenProfile.CruiseSpeed) : 0;

        /// <summary>Flight time of an expedition from here to <paramref name="target"/>, a short look over it and home again.</summary>
        public int ExpeditionTicks(MapParent target)
        {
            float speed = RavenProfile.CruiseSpeed;
            PlanetTile here = Map?.Tile ?? homeCaravan.Tile;
            PlanetTile home = DroneExpedition.HomeTile(this, here);
            if (target.HasMap && target.Map == homeMap)
            {
                return TicksHome() + DroneExpedition.SmallDroneReserveTicks;
            }

            int leave = Map != null
                ? DroneExpedition.TicksToClear(FlatPosition, DroneExpedition.HeadingFromTo(here, target.Tile, heading), MapSize, speed)
                : 0;
            return leave + DroneExpedition.TransitTicks(here, target.Tile) + LoiterTicks
                + DroneExpedition.TicksFromCentreToLeave(target.Map, speed) + DroneExpedition.TransitTicks(target.Tile, home)
                + HomeLandingTicks() + DroneExpedition.SmallDroneReserveTicks;
        }

        /// <summary>One tick in the world between maps: burns battery. Returns false once it is flat.</summary>
        public bool TickTransit()
        {
            flightTicks++;
            return --enduranceTicks > 0;
        }

        /// <summary>Comes in over the edge of <paramref name="map"/> from the side facing <paramref name="fromTile"/>.</summary>
        public void ArriveOver(Map map, PlanetTile fromTile, bool homeward)
        {
            Vector2 size = new Vector2(map.Size.x, map.Size.z);
            float inbound = DroneExpedition.HeadingFromTo(map.Tile, fromTile, heading + 180f);
            Vector2 entry = DroneExpedition.EdgeEntryPoint(size, inbound);
            departDestination = null;
            departHomeward = false;
            PlaceInFlight(entry, inbound + 180f, RavenProfile.CruiseSpeed);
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

        public void ReturnToCaravan(Caravan caravan)
        {
            Thing carried = grounded;
            grounded = null;
            Destroy(DestroyMode.Vanish);
            if (carried != null && !carried.Destroyed)
            {
                CaravanInventoryUtility.GiveThing(caravan, carried);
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

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref grounded, "grounded");
            Scribe_References.Look(ref linkedOperator, "linkedOperator");
            Scribe_References.Look(ref linkedTablet, "linkedTablet");
            Scribe_References.Look(ref homeMap, "homeMap");
            Scribe_Values.Look(ref launchCell, "launchCell", IntVec3.Invalid);
            Scribe_References.Look(ref homeCaravan, "homeCaravan");
            Scribe_References.Look(ref departDestination, "departDestination");
            Scribe_Values.Look(ref departHomeward, "departHomeward");
            Scribe_Values.Look(ref departHeading, "departHeading");
        }

        protected override void TickMode()
        {
            switch (mode)
            {
                case UavMode.Return:
                    TickReturn();
                    break;
                case UavMode.Landing:
                    landingTicks++;
                    Fly(heading, Profile.MinSpeed);
                    if (landingTicks >= LandingDuration)
                    {
                        SetDown();
                    }
                    break;
                case UavMode.Leaving:
                    --enduranceTicks; // the base tick counts battery only while it takes commands
                    Fly(departHeading, Profile.CruiseSpeed, mayLeave: true);
                    if (DroneExpedition.IsClearOfMap(FlatPosition, MapSize))
                    {
                        DroneExpedition.Depart(this, departDestination, departHomeward);
                    }
                    break;
                default:
                    base.TickMode();
                    break;
            }

            if (!Destroyed && Spawned && IsAway && mode == UavMode.Orbit && enduranceTicks <= TicksHome() + DroneExpedition.SmallDroneReserveTicks)
            {
                Messages.Message("HD_Expedition_EnduranceOut".Translate(LabelNoCount), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent, false);
                ReturnToBase();
            }
        }

        private void TickReturn()
        {
            IntVec3 home = linkedOperator != null && linkedOperator.Spawned && linkedOperator.Map == Map ? linkedOperator.Position
                : Map == homeMap && launchCell.IsValid ? launchCell : orbitCenter;
            if (!home.IsValid)
            {
                home = Position;
            }

            Vector2 target = CellCenter(home);
            DroneFlightState state = FlightState;
            Fly(DroneFlightModel.HeadingToward(Profile, state, target), Profile.MinSpeed);
            // Land on a short final glide that ends about at the operator.
            if (IsOverMap && Vector2.Distance(FlatPosition, target) <= Profile.MinSpeed * LandingDuration)
            {
                mode = UavMode.Landing;
                landingTicks = 0;
            }
        }

        protected override void OnEnduranceSpent()
        {
            Messages.Message("HD_Raven_BatteryFlat".Translate(), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent, false);
            if (IsOverMap)
            {
                mode = UavMode.Landing;
                landingTicks = 0;
            }
            else
            {
                mode = UavMode.Return;
            }
        }

        /// <summary>Lands: the operator catches it into their inventory when close and able, else it lies where it came down.</summary>
        private void SetDown()
        {
            Map map = Map;
            Thing carried = grounded;
            grounded = null;
            IntVec3 near = Position;
            Pawn catcher = linkedOperator;
            bool canCatch = catcher != null && catcher.Spawned && catcher.Map == map && !catcher.Downed && !catcher.Dead
                && catcher.inventory != null && catcher.Position.InHorDistOf(near, CatchDistance);
            Destroy(DestroyMode.Vanish);
            if (carried == null || carried.Destroyed || map == null)
            {
                return;
            }

            if (!(canCatch && catcher.inventory.innerContainer.TryAdd(carried)))
            {
                GenPlace.TryPlaceThing(carried, near, map, ThingPlaceMode.Near);
            }
        }

        public override IEnumerable<Gizmo> CommandGizmos()
        {
            foreach (Gizmo gizmo in base.CommandGizmos())
            {
                yield return gizmo;
            }

            if (OwnerFaction != Faction.OfPlayer || Destroyed || !Spawned)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "HD_Raven_Recall_Label".Translate().ToString(),
                defaultDesc = "HD_Raven_Recall_Desc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Halt", false) ?? BaseContent.BadTex,
                Disabled = !CanTakeCommands || mode == UavMode.Return,
                disabledReason = "HD_Uav_Busy".Translate().ToString(),
                action = Recall
            };

            Command_Action acquire = TargetAcquisition.Command(this, () =>
                TargetAcquisition.BeginTargeting(Map, Position, TargetAcquisition.DeviceProps(this)?.range ?? 0f, point =>
                {
                    if (TargetAcquisition.CanAcquire(linkedOperator, this, point, Map, out string reason))
                    {
                        TargetAcquisition.Order(linkedOperator, this, point, Map);
                    }
                    else
                    {
                        Messages.Message(reason, MessageTypeDefOf.RejectInput, false);
                    }
                }));
            if (!CanTakeCommands || linkedOperator == null || !linkedOperator.Spawned || linkedOperator.Downed)
            {
                acquire.Disable("HD_Acquire_DroneNotReady".Translate());
            }
            yield return acquire;

            Command_Action expedition = new Command_Action
            {
                defaultLabel = "HD_Mq1_Expedition_Label".Translate().ToString(),
                defaultDesc = "HD_SmallDrone_Expedition_Desc".Translate(DroneExpedition.TransitTicksPerTile.ToStringTicksToPeriod(),
                    LoiterTicks.ToStringTicksToPeriod()).ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/FormCaravan", false) ?? def.uiIcon ?? BaseContent.BadTex,
                action = () => DroneExpedition.BeginTargeting(this)
            };
            if (!CanTakeCommands)
            {
                expedition.Disable("HD_Uav_Busy".Translate());
            }

            yield return expedition;
        }
    }
}
