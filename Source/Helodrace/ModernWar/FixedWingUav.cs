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
    public enum UavMode
    {
        Orbit,
        Strike,
        Return,
        Landing,
        Leaving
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
        public bool CanTakeCommands => mode != UavMode.Landing && mode != UavMode.Leaving;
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

        public void SetOrbit(IntVec3 center)
        {
            if (Map == null || !center.InBounds(Map) || !CanTakeCommands)
            {
                return;
            }

            orbitCenter = center;
            orbitSign = DroneFlightModel.OrbitSign(FlightState, CellCenter(center));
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

            DroneFlightState state = FlightState;
            Fly(DroneFlightModel.OrbitHeading(state, CellCenter(orbitCenter), OrbitRadius, orbitSign), Profile.CruiseSpeed);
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

        private void SyncPosition()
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

            Vector3 shadow = position;
            shadow.Y = AltitudeLayer.Shadows.AltitudeFor();
            shadow.Z -= altitude * ShadowOffsetCells;
            float shadowSize = size * (1f - altitude * 0.1f);
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(shadow, rotation, new Vector3(shadowSize, 1f, shadowSize)).ToGame(),
                MaterialFor(ShadowTexPath, ShadowAlpha), 0);

            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            position.Z += altitude * LiftCells;
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(position, rotation, new Vector3(size, 1f, size)).ToGame(),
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

        /// <summary>Nearest standable, building-free cell for a landed drone; Invalid when none is near.</summary>
        protected static IntVec3 FindLandingCell(IntVec3 near, Map map)
        {
            for (int i = 0; i < 60; i++)
            {
                IntVec3 cell = near + GenRadial.RadialPattern[i];
                if (cell.InBounds(map) && cell.Standable(map) && !cell.Fogged(map) && cell.GetEdifice(map) == null && cell.GetFirstBuilding(map) == null)
                {
                    return cell;
                }
            }

            return IntVec3.Invalid;
        }
    }

    /// <summary>
    /// RQ-11 Raven: hand-launched from its ground case by a colonist wearing a military tablet, flown from the tablet,
    /// and brought back to land beside the operator. A flat battery glides it down where it is.
    /// </summary>
    public class RavenUav : FixedWingUav
    {
        public const string FlyingDefName = "HD_RQ11_Flying";
        public const string GroundDefName = "HD_RQ11";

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

        private Thing grounded;
        private Pawn linkedOperator;
        private Thing linkedTablet;

        protected override DroneFlightProfile Profile => RavenProfile;
        protected override float OrbitRadius => 6f;
        protected override float RevealRadius => 10f;
        protected override float LiftCells => 0.8f;
        protected override float ShadowOffsetCells => 1.2f;
        protected override string ShadowTexPath => "Weapons/ModernWar/Drones/HD_RQ11_Shadow";
        protected override int MaxEnduranceTicks => 6000;
        protected override float LoopVolume => 0.5f;
        protected override int LandingDuration => 40;
        public override Faction OwnerFaction => grounded?.Faction ?? linkedOperator?.Faction;

        public void Launch(Thing groundCase, Pawn operatorPawn, Thing tablet, IntVec3 center)
        {
            grounded = groundCase;
            linkedOperator = operatorPawn;
            linkedTablet = tablet;
            Vector2 start = CellCenter(Position);
            Vector2 toward = CellCenter(center) - start;
            BeginFlight(start, toward.LengthSquared() > 0.01f ? DroneFlightModel.HeadingOf(toward) : operatorPawn.Rotation.AsAngle,
                RavenProfile.CruiseSpeed, center);
        }

        public void Recall()
        {
            if (CanTakeCommands)
            {
                mode = UavMode.Return;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref grounded, "grounded");
            Scribe_References.Look(ref linkedOperator, "linkedOperator");
            Scribe_References.Look(ref linkedTablet, "linkedTablet");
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
                default:
                    base.TickMode();
                    break;
            }
        }

        private void TickReturn()
        {
            IntVec3 home = linkedOperator != null && linkedOperator.Spawned && linkedOperator.Map == Map ? linkedOperator.Position : orbitCenter;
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

        /// <summary>Lands: the ground case comes back on the nearest free cell, or packed up if there is none.</summary>
        private void SetDown()
        {
            Map map = Map;
            Thing carried = grounded;
            grounded = null;
            IntVec3 near = Position;
            Destroy(DestroyMode.Vanish);
            if (carried == null || carried.Destroyed || map == null)
            {
                return;
            }

            IntVec3 cell = FindLandingCell(near, map);
            if (cell.IsValid)
            {
                GenSpawn.Spawn(carried, cell, map, Rot4.North);
            }
            else
            {
                GenPlace.TryPlaceThing(MinifyUtility.MakeMinified(carried), near, map, ThingPlaceMode.Near);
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
        }
    }

    public class CompProperties_RavenTablet : CompProperties
    {
        public float launchRadius = 6f;

        public CompProperties_RavenTablet()
        {
            compClass = typeof(CompRavenTablet);
        }
    }

    /// <summary>Military tablet: launches an RQ-11 from a ground case near the wearer and flies it.</summary>
    public class CompRavenTablet : ThingComp
    {
        private Thing activeRaven;

        private CompProperties_RavenTablet Props => (CompProperties_RavenTablet)props;
        private Pawn Wearer => (parent.ParentHolder as Pawn_ApparelTracker)?.pawn;
        private RavenUav ActiveRaven => activeRaven is RavenUav raven && !raven.Destroyed && raven.Spawned ? raven : null;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref activeRaven, "activeRaven");
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra())
            {
                yield return gizmo;
            }

            Pawn wearer = Wearer;
            if (wearer == null || wearer.Faction != Faction.OfPlayer || !wearer.Spawned)
            {
                yield break;
            }

            RavenUav raven = ActiveRaven;
            if (raven != null && raven.Map == wearer.Map)
            {
                foreach (Gizmo gizmo in raven.CommandGizmos())
                {
                    yield return gizmo;
                }

                yield break;
            }

            Thing groundCase = NearestCase(wearer);
            yield return new Command_Action
            {
                defaultLabel = "HD_Raven_Launch_Label".Translate().ToString(),
                defaultDesc = "HD_Raven_Launch_Desc".Translate(Props.launchRadius.ToString("0")).ToString(),
                icon = groundCase?.def.uiIcon ?? DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.GroundDefName)?.uiIcon ?? BaseContent.BadTex,
                Disabled = groundCase == null,
                disabledReason = "HD_Raven_NoneNearby".Translate(Props.launchRadius.ToString("0")).ToString(),
                action = () => BeginLaunch(wearer)
            };
        }

        private Thing NearestCase(Pawn wearer)
        {
            ThingDef caseDef = DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.GroundDefName);
            if (caseDef == null)
            {
                return null;
            }

            Thing best = null;
            float bestDistance = float.MaxValue;
            foreach (Thing thing in wearer.Map.listerThings.ThingsOfDef(caseDef))
            {
                float distance = thing.Position.DistanceToSquared(wearer.Position);
                if (thing.Faction == wearer.Faction && !thing.IsForbidden(wearer) && distance <= Props.launchRadius * Props.launchRadius && distance < bestDistance)
                {
                    best = thing;
                    bestDistance = distance;
                }
            }

            return best;
        }

        private void BeginLaunch(Pawn wearer)
        {
            Map map = wearer.Map;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target => target.Cell.InBounds(map)
            }, target =>
            {
                Thing groundCase = NearestCase(wearer);
                ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.FlyingDefName);
                if (groundCase == null || flyingDef == null || ActiveRaven != null)
                {
                    Messages.Message("HD_Raven_NoneNearby".Translate(Props.launchRadius.ToString("0")), wearer, MessageTypeDefOf.RejectInput, false);
                    return;
                }

                IntVec3 cell = groundCase.Position;
                groundCase.DeSpawn();
                if (!(GenSpawn.Spawn(ThingMaker.MakeThing(flyingDef), cell, map) is RavenUav raven))
                {
                    GenSpawn.Spawn(groundCase, cell, map);
                    return;
                }

                raven.Launch(groundCase, wearer, parent, target.Cell);
                activeRaven = raven;
                SoundDef.Named("HD_DroneFlight_Start").PlayOneShot(new TargetInfo(cell, map));
            });
        }
    }
}
