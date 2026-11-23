using System;
using System.Collections.Generic;
using Helodrace.Ballistics;
using RimWorld;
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
        Landing
    }

    /// <summary>
    /// A flying rotary-wing FPV drone. What it can do comes from the module of the ground building it carries
    /// (<see cref="Building_FpvDrone"/>): HEAT and HE strike a target, mortar drop releases rounds over one, target
    /// acquisition watches ground for artillery; any drone can hover, move and fly back to land. It must stay within
    /// control range of its launch spot (longer with a fiber-optic spool). When its battery runs flat it lands where
    /// it is. On landing it becomes the ground building again. The player commands it by selecting it.
    /// </summary>
    [StaticConstructorOnStartup]
    public class FpvDrone : ThingWithComps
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
        private static readonly Color FiberColor = new Color(0.82f, 0.84f, 0.8f, 0.45f);
        private static readonly Dictionary<string, Material> ShadowMaterials = new Dictionary<string, Material>();
        private static Material fiberMaterial;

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
        private int batteryTicks = BatteryTicks;
        private int landingTicks;
        private int ticksSinceLaunch;
        private Sustainer loopSustainer;

        private Vector3 NativeDrawPosition => exactPosition == default ? base.DrawPos.ToNative() : exactPosition;
        public override UnityEngine.Vector3 DrawPos => NativeDrawPosition.ToGame();
        private Vector2 FlatPosition => new Vector2(exactPosition.X, exactPosition.Z);
        public Faction OwnerFaction => grounded?.Faction;
        private Building_FpvDrone Ground => grounded as Building_FpvDrone;
        public FpvModule Module => Ground?.Module ?? FpvModule.None;
        private float ControlRange => Ground?.ControlRange ?? FpvModules.RadioRange;
        public bool IsSpotting => Module == FpvModule.TargetAcquisition && mode != FpvDroneMode.Landing && IsOverMap && ticksSinceLaunch > 30;

        public void Launch(Thing groundBuilding, LocalTargetInfo target)
        {
            grounded = groundBuilding;
            home = Position;
            exactPosition = Position.ToVector3Shifted().ToNative();
            Vector2 offset = new Vector2(target.Cell.x + 0.5f, target.Cell.z + 0.5f) - FlatPosition;
            heading = offset.LengthSquared() > 0.01f ? DroneFlightModel.HeadingOf(offset) : groundBuilding.Rotation.AsAngle;
            speed = 0f;
            turnRate = 0f;
            hasDesiredHeading = false;
            batteryTicks = BatteryTicks;
            ticksSinceLaunch = 0;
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

        private bool WithinControl(IntVec3 cell) => !home.IsValid || cell.InHorDistOf(home, ControlRange);

        /// <summary>Flies over a target and releases one mortar round on it.</summary>
        public void DropOn(LocalTargetInfo target)
        {
            if (Map == null || !target.Cell.InBounds(Map) || mode == FpvDroneMode.Landing || Module != FpvModule.MortarDrop
                || (Ground?.Rounds ?? 0) <= 0 || !WithinControl(target.Cell))
            {
                return;
            }

            targetThing = target.Thing;
            destination = target.Cell;
            mode = FpvDroneMode.DropRun;
        }

        public void MoveTo(IntVec3 cell)
        {
            if (Map == null || !cell.InBounds(Map) || mode == FpvDroneMode.Landing || !WithinControl(cell))
            {
                return;
            }

            destination = cell;
            targetThing = null;
            mode = FpvDroneMode.Hover;
        }

        public void Strike(LocalTargetInfo target)
        {
            if (Map == null || !target.Cell.InBounds(Map) || mode == FpvDroneMode.Landing || !FpvModules.IsWarhead(Module) || !WithinControl(target.Cell))
            {
                return;
            }

            targetThing = target.Thing;
            destination = target.Cell;
            mode = FpvDroneMode.Strike;
        }

        public void ReturnHome()
        {
            if (mode == FpvDroneMode.Landing)
            {
                return;
            }

            targetThing = null;
            mode = FpvDroneMode.Return;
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
                default:
                    TickHover();
                    break;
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

        private void Fly(float desiredHeading, float desiredSpeed)
        {
            DroneFlightState state = FlightState;
            Vector2 mapSize = new Vector2(Map.Size.x, Map.Size.z);
            desiredHeading = DroneFlightModel.KeepNearMap(state.Position, mapSize, DroneFlightModel.OffMapMargin(Profile), desiredHeading);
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

            // Direct hit, then the blast (WarheadDelivery): no blast on the corpse of a target the hit killed.
            FpvModules.Warhead(module, out float radius, out int damage, out float penetration, out int directDamage, out float directPenetration);
            if (target != null && !target.Destroyed && target.Spawned && target.Map == map)
            {
                WarheadDelivery.Strike(target, new DamageInfo(DamageDefOf.Bomb, directDamage, directPenetration, heading));
            }

            GenExplosion.DoExplosion(cell, map, radius, DamageDefOf.Bomb, null, damage, penetration);
        }

        /// <summary>Lands: the ground building comes back on the nearest free cell, or packed up if there is none.</summary>
        private void SetDown()
        {
            Map map = Map;
            IntVec3 near = Position;
            Thing carried = grounded;
            grounded = null;
            bool wasSelected = Find.Selector.IsSelected(this);
            Destroy(DestroyMode.Vanish);
            if (carried == null || carried.Destroyed || map == null)
            {
                return;
            }

            (carried as Building_FpvDrone)?.Notify_FlightEnded();
            Rot4 rotation = Rot4.FromAngleFlat(heading);
            for (int i = 0; i < LandingSearchCells; i++)
            {
                IntVec3 cell = near + GenRadial.RadialPattern[i];
                if (CanLandOn(cell, map))
                {
                    GenSpawn.Spawn(carried, cell, map, rotation);
                    if (wasSelected)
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

            if (OwnerFaction != Faction.OfPlayer)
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
                action = ReturnHome
            };
        }

        private void BeginTargeting(FpvDroneMode order)
        {
            Map map = Map;
            if (map == null)
            {
                return;
            }

            bool things = order != FpvDroneMode.Hover;
            IntVec3 origin = home.IsValid ? home : Position;
            float range = ControlRange;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetBuildings = things,
                canTargetItems = false,
                canTargetPawns = things,
                validator = target => target.Cell.InBounds(map) && target.Cell.InHorDistOf(origin, range)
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
            }, target => GenDraw.DrawRadiusRing(origin, range));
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

            if (Ground?.Fiber == true && home.IsValid)
            {
                Vector3 spool = new Vector3(home.x + 0.5f, AltitudeLayer.Shadows.AltitudeFor() + 0.01f, home.z + 0.5f);
                Vector3 drone = position with { Y = spool.Y, Z = position.Z + altitude * 0.45f };
                GenDraw.DrawLineBetween(spool.ToGame(), drone.ToGame(), FiberMaterial, 0.03f);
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

        private static Material FiberMaterial => fiberMaterial ??= SolidColorMaterials.SimpleSolidColorMaterial(FiberColor.ToGame(), false);
    }
}
