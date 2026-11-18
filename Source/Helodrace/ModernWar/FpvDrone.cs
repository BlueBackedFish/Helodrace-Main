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
    /// <summary>
    /// An FPV drone standing on the ground as a building. Its launch command swaps it for a flying
    /// <see cref="FpvDrone"/>, which carries this building and sets it down again when it lands.
    /// </summary>
    public class Building_FpvDrone : Building
    {
        public const float LaunchRange = 44.9f;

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

            yield return new Command_Action
            {
                defaultLabel = "HD_FpvDrone_Launch_Label".Translate().ToString(),
                defaultDesc = "HD_FpvDrone_Launch_Desc".Translate().ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                action = BeginLaunchTargeting
            };
        }

        private void BeginLaunchTargeting()
        {
            Map map = Map;
            IntVec3 origin = Position;
            if (map == null)
            {
                return;
            }

            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetBuildings = true,
                canTargetItems = false,
                canTargetPawns = true,
                validator = target => target.Cell.InBounds(map) && target.Cell.InHorDistOf(origin, LaunchRange)
            }, target =>
            {
                if (Spawned && Map == map)
                {
                    Launch(target);
                }
            }, target => GenDraw.DrawRadiusRing(origin, LaunchRange));
            MapComponent_PersistentTargetingOverlay.Set(map, target => GenDraw.DrawRadiusRing(origin, LaunchRange));
        }

        public void Launch(LocalTargetInfo target)
        {
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvDrone.FlyingDefName);
            if (flyingDef == null)
            {
                Log.ErrorOnce("Helodrace: " + FpvDrone.FlyingDefName + " ThingDef is missing.", 97160401);
                return;
            }

            Map map = Map;
            IntVec3 cell = Position;
            bool wasSelected = Find.Selector.IsSelected(this);
            DeSpawn();
            if (!(GenSpawn.Spawn(ThingMaker.MakeThing(flyingDef), cell, map) is FpvDrone drone))
            {
                Log.ErrorOnce("Helodrace: " + FpvDrone.FlyingDefName + " does not use the FpvDrone thingClass.", 97160402);
                GenSpawn.Spawn(this, cell, map, Rotation);
                return;
            }

            drone.Launch(this, target);
            SoundDef.Named("HD_DroneFlight_Start").PlayOneShot(new TargetInfo(cell, map));
            if (wasSelected)
            {
                Find.Selector.Select(drone, playSound: false, forceDesignatorDeselect: false);
            }
        }
    }

    public enum FpvDroneMode
    {
        Hover,
        Strike,
        Return,
        Landing
    }

    /// <summary>
    /// A flying rotary-wing FPV drone. It flies to a cell and hovers there, strikes a designated target with its
    /// charge, or flies back to its launch spot and lands. When its battery runs flat it lands where it is. On
    /// landing it becomes the ground building again. The player commands it by selecting it.
    /// </summary>
    [StaticConstructorOnStartup]
    public class FpvDrone : ThingWithComps
    {
        public const string FlyingDefName = "HD_FPVDrone_Flying";

        private const int BatteryTicks = 3600;
        private const int LandingTicks = 45;
        private const float ImpactDistance = 0.6f;
        private const float ArrivalDistance = 0.15f;
        private const float LandDistance = 0.6f;
        private const float ExplosionRadius = 1.9f;
        private const int ExplosionDamage = 55;
        private const float ExplosionArmorPenetration = 1.2f;
        private const int DirectHitDamage = 90;
        private const float DirectHitArmorPenetration = 2.4f;
        private const int LandingSearchCells = 40;
        private const string ShadowTexPath = "Weapons/ModernWar/Drones/HD_FPVDrone_Shadow";
        private static readonly Color ShadowColor = new Color(1f, 1f, 1f, 0.3f);
        private static Material shadowMaterial;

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
        private Faction OwnerFaction => grounded?.Faction;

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
            if (target.Thing != null)
            {
                Strike(target);
            }
            else
            {
                MoveTo(target.Cell);
            }
        }

        public void MoveTo(IntVec3 cell)
        {
            if (Map == null || !cell.InBounds(Map) || mode == FpvDroneMode.Landing)
            {
                return;
            }

            destination = cell;
            targetThing = null;
            mode = FpvDroneMode.Hover;
        }

        public void Strike(LocalTargetInfo target)
        {
            if (Map == null || !target.Cell.InBounds(Map) || mode == FpvDroneMode.Landing)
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
                MaintainLoopSound();
            }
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
            Thing carried = grounded;
            grounded = null;
            Destroy(DestroyMode.Vanish);
            if (carried != null && !carried.Destroyed)
            {
                carried.Destroy(DestroyMode.Vanish);
            }

            List<Thing> ignored = target != null && !target.Destroyed ? new List<Thing> { target } : null;
            GenExplosion.DoExplosion(cell, map, ExplosionRadius, DamageDefOf.Bomb, null, ExplosionDamage, ExplosionArmorPenetration, ignoredThings: ignored);
            if (target != null && !target.Destroyed && target.Spawned && target.Map == map)
            {
                target.TakeDamage(new DamageInfo(DamageDefOf.Bomb, DirectHitDamage, DirectHitArmorPenetration, -1f));
            }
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

            yield return new Command_Action
            {
                defaultLabel = "HD_FpvDrone_Strike_Label".Translate().ToString(),
                defaultDesc = "HD_FpvDrone_Strike_Desc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", false) ?? BaseContent.BadTex,
                Disabled = landing,
                disabledReason = landingReason,
                action = () => BeginTargeting(strike: true)
            };

            yield return new Command_Action
            {
                defaultLabel = "HD_FpvDrone_Move_Label".Translate().ToString(),
                defaultDesc = "HD_FpvDrone_Move_Desc".Translate().ToString(),
                icon = def.uiIcon ?? BaseContent.BadTex,
                Disabled = landing,
                disabledReason = landingReason,
                action = () => BeginTargeting(strike: false)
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

        private void BeginTargeting(bool strike)
        {
            Map map = Map;
            if (map == null)
            {
                return;
            }

            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetBuildings = strike,
                canTargetItems = false,
                canTargetPawns = strike,
                validator = target => target.Cell.InBounds(map)
            }, target =>
            {
                if (Destroyed || !Spawned)
                {
                    return;
                }

                if (strike)
                {
                    Strike(target);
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
            string battery = "HD_FpvDrone_Battery".Translate(Math.Max(0, batteryTicks).ToStringTicksToPeriod()).ToString();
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
            Vector2 drawSize = new Vector2(Graphic.drawSize.x, Graphic.drawSize.y);

            // Top-down silhouette of the flying drone (rotor discs included), turned with the heading.
            Vector3 shadow = position;
            shadow.Y = AltitudeLayer.Shadows.AltitudeFor();
            float shadowScale = 1f - altitude * 0.12f;
            Vector3 shadowSize = new Vector3(drawSize.X * shadowScale, 1f, drawSize.Y * shadowScale);
            Quaternion shadowRotation = Quaternion.AngleAxis(heading, Vector3.UnitY);
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(shadow, shadowRotation, shadowSize).ToGame(), ShadowMaterial, 0);

            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            position.Z += altitude * 0.45f;
            float scale = 0.9f + altitude * 0.15f;
            Vector3 size = new Vector3(scale, 1f, scale);
            Graphics.DrawMesh(Graphic.MeshAt(facing), SpatialMath.CreateTransform(position, Quaternion.Identity, size).ToGame(), Graphic.MatAt(facing), 0);
        }

        private static Material ShadowMaterial => shadowMaterial ?? (shadowMaterial = MaterialPool.MatFrom(ShadowTexPath, ShaderDatabase.Transparent, ShadowColor.ToGame()));
    }
}
