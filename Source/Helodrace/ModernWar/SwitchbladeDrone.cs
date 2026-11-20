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
    /// Shared tablet control surface.  The main mod's visual drone and CE's
    /// physical ProjectileCE implementation can both be operated without the
    /// main assembly taking a dependency on Combat Extended.
    /// </summary>
    public interface ISwitchbladeDroneControl
    {
        Thing DroneThing { get; }
        bool IsAttackRunActive { get; }
        float LoiterRadius { get; }
        void SetLoiterCenter(IntVec3 center);
        void DesignateTarget(LocalTargetInfo target);
        void ReturnToLoiter();
    }

    public enum SwitchbladeDroneMode
    {
        Deploying,
        Loiter,
        TurningToTarget,
        Diving
    }

    public class CompProperties_SwitchbladeTablet : CompProperties
    {
        public CompProperties_SwitchbladeTablet()
        {
            compClass = typeof(CompSwitchbladeTablet);
        }
    }

    public class CompSwitchbladeTablet : ThingComp
    {
        private Thing activeDrone;

        public ISwitchbladeDroneControl ActiveDrone => activeDrone as ISwitchbladeDroneControl;
        public bool HasActiveDrone => ActiveDrone?.DroneThing is Thing drone && !drone.Destroyed && drone.Spawned;

        private Pawn Wearer
        {
            get
            {
                if (parent.ParentHolder is Pawn_ApparelTracker tracker)
                {
                    return tracker.pawn;
                }

                return null;
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref activeDrone, "activeDrone");
        }

        public void SetActiveDrone(Thing drone)
        {
            activeDrone = drone;
        }

        public bool CanLinkDrone()
        {
            return !HasActiveDrone;
        }

        private void BeginSelectLoiterCenter()
        {
            Pawn wearer = Wearer;
            ISwitchbladeDroneControl drone = ActiveDrone;
            Thing droneThing = drone?.DroneThing;
            if (wearer?.Map == null || droneThing == null || droneThing.Destroyed || droneThing.Map != wearer.Map)
            {
                Messages.Message("HD_SwitchbladeTablet_NoLinkedDrone".Translate(), parent, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetBuildings = false,
                canTargetItems = false,
                canTargetPawns = false,
                validator = target => target.Cell.InBounds(wearer.Map)
            }, target =>
            {
                drone.SetLoiterCenter(target.Cell);
                Messages.Message("HD_SwitchbladeTablet_LoiterUpdated".Translate(), droneThing, MessageTypeDefOf.NeutralEvent, false);
            }, target =>
            {
                if (target.Cell.InBounds(wearer.Map))
                {
                    GenDraw.DrawRadiusRing(target.Cell, drone.LoiterRadius);
                }
            });
            MapComponent_PersistentTargetingOverlay.Set(wearer.Map, target =>
            {
                if (target.Cell.InBounds(wearer.Map)) GenDraw.DrawRadiusRing(target.Cell, drone.LoiterRadius);
            });
        }

        private void BeginDesignateTarget()
        {
            Pawn wearer = Wearer;
            ISwitchbladeDroneControl drone = ActiveDrone;
            Thing droneThing = drone?.DroneThing;
            if (wearer?.Map == null || droneThing == null || droneThing.Destroyed || droneThing.Map != wearer.Map)
            {
                Messages.Message("HD_SwitchbladeTablet_NoLinkedDrone".Translate(), parent, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetBuildings = true,
                canTargetItems = false,
                canTargetPawns = true,
                validator = target => target.Cell.InBounds(wearer.Map)
            }, target =>
            {
                drone.DesignateTarget(target);
                Messages.Message("HD_SwitchbladeTablet_TargetDesignated".Translate(), droneThing, MessageTypeDefOf.NeutralEvent, false);
            });
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra())
            {
                yield return gizmo;
            }

            Pawn wearer = Wearer;
            if (wearer == null || wearer.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            ISwitchbladeDroneControl drone = ActiveDrone;
            Thing droneThing = drone?.DroneThing;
            bool hasDrone = droneThing != null && !droneThing.Destroyed && droneThing.Spawned && droneThing.Map == wearer.Map;
            if (!hasDrone)
            {
                yield break;
            }

            yield return new Command_Action
            {
                defaultLabel = "HD_SwitchbladeTablet_SelectLoiter_Label".Translate().ToString(),
                defaultDesc = "HD_SwitchbladeTablet_SelectLoiter_Desc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("Items/HD_MilitaryTablet", false) ?? BaseContent.BadTex,
                action = BeginSelectLoiterCenter
            };

            yield return new Command_Action
            {
                defaultLabel = "HD_SwitchbladeTablet_Target_Label".Translate().ToString(),
                defaultDesc = "HD_SwitchbladeTablet_Target_Desc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", false) ?? BaseContent.BadTex,
                action = BeginDesignateTarget
            };

            yield return new Command_Action
            {
                defaultLabel = "HD_SwitchbladeTablet_ReturnLoiter_Label".Translate().ToString(),
                defaultDesc = "HD_SwitchbladeTablet_ReturnLoiter_Desc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Halt", false) ?? BaseContent.BadTex,
                Disabled = !drone.IsAttackRunActive,
                disabledReason = "HD_SwitchbladeTablet_ReturnLoiter_NotNeeded".Translate().ToString(),
                action = () => drone.ReturnToLoiter()
            };
        }
    }

    [StaticConstructorOnStartup]
    public class SwitchbladeDrone : ThingWithComps, ISwitchbladeDroneControl
    {
        private IntVec3 loiterCenter;
        private float loiterRadius = 8f;
        private Vector3 exactPosition;
        private Thing linkedTablet;
        private Pawn linkedOperator;
        private int ticksSinceSmoke;
        private Sustainer loopSustainer;
        private bool loopSustainerDiving;
        private int deploymentTicks;
        private float drawRotationDegrees;
        private SwitchbladeDroneMode mode = SwitchbladeDroneMode.Deploying;
        private IntVec3 targetCell;
        private Thing targetThing;
        private float diveStartDistance;
        private int loiterTurnSign = 1;
        private float speed = CruiseSpeed;
        private float turnRate;
        private float lastDesiredHeading;
        private bool hasDesiredHeading;

        private const int DeploymentStageTicks = 3;
        private const int DeploymentCompleteTicks = 9;
        private const float CruiseSpeed = 0.384f;
        private const float AttackTurnDegreesPerTick = 5.2f;
        private const float DiveSpeedMultiplier = 1.8f;
        private const float ImpactDistance = 0.65f;
        private const float ExplosionRadius = 2.0f;
        private const int ExplosionDamage = 220;
        private const float ExplosionArmorPenetration = 3.0f;
        private const int DirectHitDamage = 520;
        private const float DirectHitArmorPenetration = 4.0f;
        private static readonly Vector2 DroneDrawSize = new Vector2(14.85f, 14.85f);
        private static readonly Color ZoomHighlightColor = new Color(0.2f, 0.9f, 1f, 0.28f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.22f);
        private static Material foldedMaterial;
        private static Material halfBladeMaterial;
        private static Material fullBladeMaterial;
        private static Material zoomHighlightMaterial;
        private static Material shadowMaterial;

        private Vector3 NativeDrawPosition => exactPosition == default ? base.DrawPos.ToNative() : exactPosition;
        public override UnityEngine.Vector3 DrawPos => NativeDrawPosition.ToGame();
        public Thing DroneThing => this;
        public bool IsAttackRunActive => mode == SwitchbladeDroneMode.TurningToTarget || mode == SwitchbladeDroneMode.Diving;
        public float LoiterRadius => loiterRadius;

        public void InitializeLoiter(IntVec3 center, float radius, Thing tablet, Pawn operatorPawn, Vector3 launchDirection)
        {
            loiterCenter = center;
            loiterRadius = MathF.Max(2f, radius);
            linkedTablet = tablet;
            linkedOperator = operatorPawn;
            exactPosition = Position.ToVector3Shifted().ToNative();
            drawRotationDegrees = DroneFlightModel.HeadingOf(MapPoint(launchDirection));
            speed = CruiseSpeed;
            turnRate = 0f;
            UpdateLoiterTurnSign();
            deploymentTicks = 0;
            mode = SwitchbladeDroneMode.Deploying;
        }

        public void SetLoiterCenter(IntVec3 center)
        {
            if (Map != null && center.InBounds(Map))
            {
                loiterCenter = center;
                UpdateLoiterTurnSign();
                mode = SwitchbladeDroneMode.Loiter;
                deploymentTicks = DeploymentCompleteTicks;
            }
        }

        public void DesignateTarget(LocalTargetInfo target)
        {
            if (Map == null || !target.Cell.InBounds(Map))
            {
                return;
            }

            targetThing = target.Thing;
            targetCell = target.Cell;
            deploymentTicks = DeploymentCompleteTicks;
            mode = SwitchbladeDroneMode.TurningToTarget;
        }

        public void ReturnToLoiter()
        {
            if (mode == SwitchbladeDroneMode.Loiter)
            {
                return;
            }

            loiterCenter = Position;
            UpdateLoiterTurnSign();
            deploymentTicks = DeploymentCompleteTicks;
            mode = SwitchbladeDroneMode.Loiter;
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                loiterCenter = Position;
                exactPosition = Position.ToVector3Shifted().ToNative();
                mode = SwitchbladeDroneMode.Deploying;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref loiterCenter, "loiterCenter");
            Scribe_Values.Look(ref loiterRadius, "loiterRadius", 8f);
            Scribe_Values.Look(ref speed, "speed", CruiseSpeed);
            Scribe_Values.Look(ref turnRate, "turnRate");
            Scribe_Values.Look(ref lastDesiredHeading, "lastDesiredHeading");
            Scribe_Values.Look(ref hasDesiredHeading, "hasDesiredHeading");
            NativeVectorScribe.Look(ref exactPosition, "exactPosition");
            Scribe_Values.Look(ref ticksSinceSmoke, "ticksSinceSmoke");
            Scribe_Values.Look(ref deploymentTicks, "deploymentTicks");
            Scribe_Values.Look(ref drawRotationDegrees, "drawRotationDegrees");
            Scribe_Values.Look(ref mode, "mode", SwitchbladeDroneMode.Deploying);
            Scribe_Values.Look(ref targetCell, "targetCell");
            Scribe_Values.Look(ref diveStartDistance, "diveStartDistance");
            Scribe_Values.Look(ref loiterTurnSign, "loiterTurnSign", 1);
            Scribe_References.Look(ref linkedTablet, "linkedTablet");
            Scribe_References.Look(ref linkedOperator, "linkedOperator");
            Scribe_References.Look(ref targetThing, "targetThing");
        }

        protected override void Tick()
        {
            base.Tick();
            TickMovement();
            ticksSinceSmoke++;
            if (Map != null && IsOverMap && ticksSinceSmoke >= 18)
            {
                FleckMaker.ThrowSmoke(exactPosition.ToGame(), Map, 0.25f);
                ticksSinceSmoke = 0;
            }

            MaintainLoopSound();
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            EndLoopSound();
            base.Destroy(mode);
        }

        private void MaintainLoopSound()
        {
            if (Map == null || deploymentTicks < DeploymentCompleteTicks)
            {
                return;
            }

            bool diving = mode == SwitchbladeDroneMode.Diving;
            if (loopSustainer == null || loopSustainer.Ended || loopSustainerDiving != diving)
            {
                RestartLoopSound(diving);
            }

            loopSustainer?.Maintain();
        }

        private void RestartLoopSound(bool diving)
        {
            EndLoopSound();

            SoundInfo soundInfo = SoundInfo.InMap(new TargetInfo(this), MaintenanceType.PerTick);
            soundInfo.volumeFactor = diving ? 2.15f : 1.2f;
            loopSustainer = SoundStarter.TrySpawnSustainer(SoundDef.Named("HD_DroneFlight_Loop"), soundInfo);
            loopSustainerDiving = diving;
        }

        private void EndLoopSound()
        {
            if (loopSustainer != null && !loopSustainer.Ended)
            {
                loopSustainer.End();
            }

            loopSustainer = null;
            loopSustainerDiving = false;
        }

        private void TickMovement()
        {
            switch (mode)
            {
                case SwitchbladeDroneMode.Deploying:
                    TickDeploying();
                    break;
                case SwitchbladeDroneMode.TurningToTarget:
                    TickTurningToTarget();
                    break;
                case SwitchbladeDroneMode.Diving:
                    TickDiving();
                    break;
                default:
                    TickLoiter();
                    break;
            }
        }

        private void TickDeploying()
        {
            deploymentTicks++;
            Fly(drawRotationDegrees, Profile.CruiseSpeed);
            if (deploymentTicks >= DeploymentCompleteTicks)
            {
                mode = SwitchbladeDroneMode.Loiter;
            }
        }

        private void TickLoiter()
        {
            DroneFlightState state = FlightState;
            Vector2 center = MapPoint(loiterCenter.ToVector3Shifted().ToNative());
            Fly(DroneFlightModel.LoiterHeading(state, center, loiterRadius, loiterTurnSign), Profile.CruiseSpeed);
        }

        private void TickTurningToTarget()
        {
            if (!TryUpdateTargetCell())
            {
                mode = SwitchbladeDroneMode.Loiter;
                UpdateLoiterTurnSign();
                return;
            }

            Vector2 target = MapPoint(targetCell.ToVector3Shifted().ToNative());
            DroneFlightState state = FlightState;
            Fly(DroneFlightModel.HeadingToward(Profile, state, target), Profile.CruiseSpeed);

            state = FlightState;
            Vector2 offset = target - state.Position;
            if (Map != null && IsOverMap && MathF.Abs(DroneFlightModel.DeltaAngle(state.Heading, DroneFlightModel.HeadingOf(offset))) < 4f)
            {
                diveStartDistance = MathF.Max(1f, offset.Length());
                mode = SwitchbladeDroneMode.Diving;
            }
        }

        private void TickDiving()
        {
            if (!TryUpdateTargetCell())
            {
                mode = SwitchbladeDroneMode.Loiter;
                UpdateLoiterTurnSign();
                return;
            }

            Vector2 target = MapPoint(targetCell.ToVector3Shifted().ToNative());
            Vector2 previous = FlightState.Position;
            DroneFlightState state = FlightState;
            Fly(DroneFlightModel.HeadingToward(Profile, state, target), Profile.MaxSpeed);

            Vector2 current = FlightState.Position;
            if (DistanceToSegment(target, previous, current) <= ImpactDistance)
            {
                exactPosition = new Vector3(target.X, exactPosition.Y, target.Y);
                SetPositionFromExactPosition();
                Impact();
                return;
            }

            // Missed the turn onto a moving target: come round and line up again.
            if (Vector2.Distance(current, target) > diveStartDistance + 2f)
            {
                mode = SwitchbladeDroneMode.TurningToTarget;
            }
        }

        private static readonly DroneFlightProfile Profile = new DroneFlightProfile
        {
            CruiseSpeed = CruiseSpeed,
            MaxSpeed = CruiseSpeed * DiveSpeedMultiplier,
            MinSpeed = CruiseSpeed * 0.8f,
            Acceleration = 0.012f,
            Deceleration = 0.01f,
            MaxTurnDegreesPerTick = AttackTurnDegreesPerTick,
            TurnRateChangePerTick = 0.6f,
            HeadingGain = 0.15f
        };

        private DroneFlightState FlightState => new DroneFlightState
        {
            Position = MapPoint(exactPosition),
            Heading = drawRotationDegrees,
            Speed = speed,
            TurnRate = turnRate,
            LastDesiredHeading = lastDesiredHeading,
            HasDesiredHeading = hasDesiredHeading
        };

        private static float Clamp01(float value) => Math.Clamp(value, 0f, 1f);

        private static Vector2 MapPoint(Vector3 position) => new Vector2(position.X, position.Z);

        /// <summary>
        /// Flies one tick. The drone may leave the map to finish a wide turn: it then stays on the edge cell for the
        /// game, is not drawn and does not act, and heads back in once it is past the off-map margin.
        /// </summary>
        private void Fly(float desiredHeading, float desiredSpeed)
        {
            if (Map == null)
            {
                return;
            }

            DroneFlightState state = FlightState;
            Vector2 mapSize = new Vector2(Map.Size.x, Map.Size.z);
            desiredHeading = DroneFlightModel.KeepNearMap(state.Position, mapSize, DroneFlightModel.OffMapMargin(Profile), desiredHeading);
            DroneFlightModel.Step(Profile, ref state, desiredHeading, desiredSpeed);
            exactPosition = new Vector3(state.Position.X, exactPosition.Y, state.Position.Y);
            drawRotationDegrees = state.Heading;
            speed = state.Speed;
            turnRate = state.TurnRate;
            lastDesiredHeading = state.LastDesiredHeading;
            hasDesiredHeading = state.HasDesiredHeading;
            SetPositionFromExactPosition();
        }

        private bool IsOverMap => Map != null && DroneFlightModel.IsInside(MapPoint(exactPosition), new Vector2(Map.Size.x, Map.Size.z));

        private static float DistanceToSegment(Vector2 point, Vector2 start, Vector2 end)
        {
            Vector2 segment = end - start;
            float lengthSquared = segment.LengthSquared();
            float t = lengthSquared < 1e-6f ? 0f : Clamp01(Vector2.Dot(point - start, segment) / lengthSquared);
            return Vector2.Distance(point, start + segment * t);
        }

        private bool TryUpdateTargetCell()
        {
            if (Map == null)
            {
                return false;
            }

            if (targetThing != null)
            {
                if (targetThing.Destroyed || !targetThing.Spawned || targetThing.Map != Map)
                {
                    return false;
                }

                targetCell = targetThing.Position;
            }

            return targetCell.InBounds(Map);
        }

        private void UpdateLoiterTurnSign()
        {
            Vector2 center = MapPoint(loiterCenter.ToVector3Shifted().ToNative());
            if (Vector2.DistanceSquared(FlightState.Position, center) < 0.001f)
            {
                return;
            }

            loiterTurnSign = DroneFlightModel.EntrySign(FlightState, center, loiterRadius);
        }

        /// <summary>
        /// Direct hit, then the warhead's blast, through <see cref="WarheadDelivery"/>: the blast skips the corpse of a
        /// target the hit killed (it used to burst the body) and a surviving target takes only its blast share.
        /// </summary>
        private void Impact()
        {
            Map map = Map;
            if (map != null)
            {
                if (targetThing != null && !targetThing.Destroyed && targetThing.Spawned && targetThing.Map == map)
                {
                    WarheadDelivery.Strike(targetThing,
                        new DamageInfo(DamageDefOf.Bomb, DirectHitDamage, DirectHitArmorPenetration, drawRotationDegrees, linkedOperator));
                }

                GenExplosion.DoExplosion(Position, map, ExplosionRadius, DamageDefOf.Bomb, linkedOperator, ExplosionDamage, ExplosionArmorPenetration);
            }

            Destroy(DestroyMode.Vanish);
        }

        /// <summary>The game cell is the nearest map cell; the exact position may lie beyond the edge.</summary>
        private void SetPositionFromExactPosition()
        {
            if (Map == null)
            {
                return;
            }

            IntVec3 cell = exactPosition.ToGame().ToIntVec3();
            cell = new IntVec3(
                Math.Clamp(cell.x, 0, Map.Size.x - 1),
                0,
                Math.Clamp(cell.z, 0, Map.Size.z - 1));
            if (cell != Position)
            {
                Position = cell;
            }
        }

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            if (!IsOverMap)
            {
                return;
            }

            Material material = CurrentMaterial;
            if (material == null)
            {
                base.DrawAt(drawLoc, flip);
                return;
            }

            Vector3 position = NativeDrawPosition;
            float altitudeScale = VisualAltitudeScale;
            DrawGroundShadow(position);
            position.Y = AltitudeLayer.MoteOverhead.AltitudeFor();
            DrawZoomHighlight(position, altitudeScale);
            // Rolled into a turn, the top-down sprite is drawn narrower across the wings.
            Vector3 scale = new Vector3(DroneDrawSize.X * altitudeScale * BankSpan / 10f, 1f, DroneDrawSize.Y * altitudeScale / 10f);
            var matrix = SpatialMath.CreateTransform(position, Quaternion.AngleAxis(drawRotationDegrees, Vector3.UnitY), scale);
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), material, 0);
        }

        private float BankSpan => DroneFlightModel.BankSpanScale(DroneFlightModel.BankShare(Profile, turnRate));

        private void DrawGroundShadow(Vector3 drawLoc)
        {
            float altitudeFactor = VisualAltitudeFactor;
            drawLoc.Y = AltitudeLayer.Shadows.AltitudeFor();
            Vector3 scale = new Vector3(
                DroneDrawSize.X * Mathf.Lerp(0.55f, 0.9f, altitudeFactor) * BankSpan / 10f,
                1f,
                DroneDrawSize.Y * Mathf.Lerp(0.28f, 0.48f, altitudeFactor) / 10f);
            var matrix = SpatialMath.CreateTransform(drawLoc, Quaternion.AngleAxis(drawRotationDegrees, Vector3.UnitY), scale);
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), ShadowMaterial, 0);
        }

        private void DrawZoomHighlight(Vector3 drawLoc, float altitudeScale)
        {
            if (!ShouldDrawZoomHighlight)
            {
                return;
            }

            float pulse = 1f + Mathf.Sin((Find.TickManager?.TicksGame ?? 0) * 0.08f) * 0.08f;
            drawLoc.Y -= 0.02f;
            Vector3 scale = new Vector3(DroneDrawSize.X * altitudeScale * 1.18f * pulse / 10f, 1f, DroneDrawSize.Y * altitudeScale * 1.18f * pulse / 10f);
            var matrix = SpatialMath.CreateTransform(drawLoc, Quaternion.AngleAxis(45f, Vector3.UnitY), scale);
            Graphics.DrawMesh(MeshPool.plane10, matrix.ToGame(), ZoomHighlightMaterial, 0);
        }

        private static bool ShouldDrawZoomHighlight
        {
            get
            {
                if (Find.CameraDriver == null)
                {
                    return false;
                }

                CameraZoomRange zoom = Find.CameraDriver.CurrentZoom;
                return zoom == CameraZoomRange.Far || zoom == CameraZoomRange.Furthest;
            }
        }

        private float VisualAltitudeScale
        {
            get
            {
                return Mathf.Lerp(0.86f, 1.55f, VisualAltitudeFactor);
            }
        }

        private float VisualAltitudeFactor
        {
            get
            {
                if (mode == SwitchbladeDroneMode.Deploying)
                {
                    return Mathf.Lerp(0.95f, 0.78f, Mathf.Clamp01(deploymentTicks / (float)DeploymentCompleteTicks));
                }

                if (mode == SwitchbladeDroneMode.Diving)
                {
                    float targetDistance = targetCell.IsValid ? (exactPosition - targetCell.ToVector3Shifted().ToNative()).Length() : diveStartDistance;
                    float diveProgress = 1f - Mathf.Clamp01(targetDistance / Mathf.Max(1f, diveStartDistance));
                    return Mathf.Lerp(0.82f, 0.03f, diveProgress);
                }

                float pulse = Mathf.Sin((Find.TickManager?.TicksGame ?? 0) * 0.035f) * 0.06f;
                return Mathf.Clamp01(0.78f + pulse);
            }
        }

        private Material CurrentMaterial
        {
            get
            {
                if (deploymentTicks < DeploymentStageTicks)
                {
                    return FoldedMaterial;
                }

                if (deploymentTicks < DeploymentStageTicks * 2)
                {
                    return HalfBladeMaterial;
                }

                return FullBladeMaterial;
            }
        }

        private static Material FoldedMaterial => foldedMaterial ?? (foldedMaterial = MaterialPool.MatFrom("Weapons/ModernWar/Projectiles/HD_SwitchBlade600_FoldBlade", ShaderDatabase.Cutout));
        private static Material HalfBladeMaterial => halfBladeMaterial ?? (halfBladeMaterial = MaterialPool.MatFrom("Weapons/ModernWar/Projectiles/HD_SwitchBlade600_halfBlade", ShaderDatabase.Cutout));
        private static Material FullBladeMaterial => fullBladeMaterial ?? (fullBladeMaterial = MaterialPool.MatFrom("Weapons/ModernWar/Projectiles/HD_SwitchBlade600_FullBlade", ShaderDatabase.Cutout));
        private static Material ZoomHighlightMaterial => zoomHighlightMaterial ?? (zoomHighlightMaterial = SolidColorMaterials.SimpleSolidColorMaterial(ZoomHighlightColor.ToGame(), false));
        private static Material ShadowMaterial => shadowMaterial ?? (shadowMaterial = SolidColorMaterials.SimpleSolidColorMaterial(ShadowColor.ToGame(), false));
    }

}
