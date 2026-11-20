using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Quaternion = System.Numerics.Quaternion;
using Color = Waylith.Math.Color;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// Airframe, attack profile and fuzing of a guided missile (Docs/Guided_Missile_Flight.md). Map units: cells and
    /// ticks, heights in cells above the ground. Every figure is a game value [game].
    /// </summary>
    public sealed class GuidedMissileExtension : DefModExtension
    {
        // Airframe (MissileAirframe).
        /// <summary>Sustained speed, cells/tick; zero or less takes the def's projectile speed.</summary>
        public float poweredSpeed = -1f;
        public float launchSpeed = 0.4f;
        public int ignitionDelayTicks = 3;
        public int boostTicks = 12;
        public int thrustTicks = 96;
        public float dragPerCell = 0.008f;
        public float inducedDrag = 0.15f;
        public float maxLoadG = 8f;
        public float controlSpeed = 0.45f;
        public int autopilotLagTicks = 4;
        public float gravity = 0.004f;
        /// <summary>Boost cancels drag: the speed rises in a straight line to the powered speed (MissileAirframe.LinearBoost).</summary>
        public bool linearBoost;
        /// <summary>Body texture once the motor has stopped (before ignition and after burnout); null keeps the def's.</summary>
        public string motorOffTexPath;

        // Attack profile (MissileProfileSettings).
        public MissileAttackProfile profile = MissileAttackProfile.Direct;
        public float cruiseHeight = 1f;
        public float terminalRange = 6f;
        public float loftHeight = 10f;
        public float diveDegrees = 60f;
        public float overflyHeight = 1f;
        public float maximumSlope = 0.6f;
        public float heightLookAhead = 6f;

        // Launch, guidance and fuzing.
        public float launchHeight = 0.6f;
        /// <summary>Climb angle at launch, degrees (a lofted missile leaves the tube pointing up).</summary>
        public float launchElevationDegrees;
        /// <summary>Ticks over which the guidance asks to close a heading error; smaller is more aggressive.</summary>
        public float guidanceResponseTicks = 6f;
        /// <summary>Off-boresight limit of an onboard seeker, degrees; a target outside it breaks the lock.</summary>
        public float seekerFieldDegrees = 60f;
        /// <summary>Horizontal reach of the impact fuze around the target centre, cells.</summary>
        public float hitRadius = 0.6f;
        /// <summary>Overfly profile: horizontal reach of the downward-looking fuze, cells.</summary>
        public float overflyFuzeRadius = 0.7f;
        /// <summary>Height above which pawns in the path cannot intercept the missile, cells.</summary>
        public float interceptCeiling = 1.1f;
        /// <summary>Ticks of guidance before the command link runs out (wire length); zero for no limit.</summary>
        public int guidanceTicks;
        /// <summary>Self-destruct, ticks after launch.</summary>
        public int maximumLifetimeTicks = 1200;

        private MissileAirframe airframe;
        private MissileProfileSettings settings;

        public MissileAirframe Airframe(ThingDef projectileDef) => airframe ??= new MissileAirframe
        {
            PoweredSpeed = poweredSpeed > 0f ? poweredSpeed : Math.Max(0.01f, projectileDef.projectile.SpeedTilesPerTick),
            LaunchSpeed = launchSpeed,
            IgnitionDelayTicks = ignitionDelayTicks,
            BoostTicks = boostTicks,
            ThrustTicks = thrustTicks,
            DragPerCell = dragPerCell,
            InducedDrag = inducedDrag,
            MaxLoadG = maxLoadG,
            ControlSpeed = controlSpeed,
            AutopilotLagTicks = autopilotLagTicks,
            Gravity = gravity,
            LinearBoost = linearBoost,
        };

        public MissileProfileSettings Settings => settings ??= new MissileProfileSettings
        {
            Profile = profile,
            CruiseHeight = cruiseHeight,
            TerminalRange = terminalRange,
            LoftHeight = loftHeight,
            DiveDegrees = diveDegrees,
            OverflyHeight = overflyHeight,
            MaximumSlope = maximumSlope,
            HeightLookAhead = heightLookAhead,
        };

        public static readonly GuidedMissileExtension Default = new GuidedMissileExtension();

        public override IEnumerable<string> ConfigErrors()
        {
            if (maxLoadG <= 0f) yield return "Guided missile needs a positive maxLoadG.";
            if (gravity < 0f) yield return "Guided missile gravity cannot be negative.";
            if (hitRadius <= 0f) yield return "Guided missile needs a positive hitRadius.";
        }
    }

    /// <summary>
    /// Guided missile flown by <see cref="MissileFlightModel"/>: altitude, fin-limited turns, motor burn and drag. A
    /// missile nothing steers (wire cut, lock lost, target passed) keeps flying on its momentum and arcs down to the
    /// ground, where it bursts. Subclasses supply the guidance (where to aim, how to steer); the profile decides the
    /// height of the approach and the fuze how the warhead is delivered (impact, or straight down from overhead).
    /// The base class is itself a fire-and-forget seeker that homes on its intended target.
    /// </summary>
    [StaticConstructorOnStartup]
    public class Projectile_GuidedMissile : Projectile_Explosive, IProjectileFlightState
    {
        private const float SampleSpacing = 0.1f;
        private const float TreeHeight = 3f;
        private const float WallHeight = 2.2f;
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.28f);
        private static Material shadowMaterial;

        /// <summary>Integrations that know a target's height better than its def (vehicles). Null when unknown.</summary>
        public static readonly List<Func<Thing, float?>> TargetHeightProviders = new List<Func<Thing, float?>>();

        protected MissileState state;
        protected bool flightInitialized;
        protected bool guidanceActive = true;
        private bool diving;
        private bool passedTarget;
        private bool strikingFromAbove;
        private IntVec3 lastObstacleCell = IntVec3.Invalid;
        private Vector3 lastTargetPosition;
        private Vector3 targetVelocity;
        private int lastTargetTick = -1;

        private Material bodyMaterial;
        private Material motorOffMaterial;
        /// <summary>Speed of the aircraft that fired it, cells/tick; the missile leaves at that speed (0: the airframe's launch speed).</summary>
        private float carrierSpeed;

        /// <summary>Call before Launch for an air-launched missile: it leaves at its carrier's speed and boosts from there.</summary>
        public void SetCarrierSpeed(float speed) => carrierSpeed = Math.Max(0f, speed);

        protected GuidedMissileExtension Missile => def.GetModExtension<GuidedMissileExtension>() ?? GuidedMissileExtension.Default;
        protected MissileAirframe Airframe => Missile.Airframe(def);

        public bool GuidanceActive => guidanceActive;
        public float Altitude => state.Position.Y;
        public float Speed => state.Speed;
        public bool MotorBurning => state.MotorBurning(Airframe);
        public int FlightTicks => state.Ticks;
        /// <summary>Horizontal unit direction of travel.</summary>
        public Vector3 FlightDirection
        {
            get
            {
                var flat = new Vector3(state.Velocity.X, 0f, state.Velocity.Z);
                return flat.LengthSquared() > 1e-10f ? Vector3.Normalize(flat) : Vector3.UnitZ;
            }
        }

        public float FlightHeadingDegrees => MissileFlightModel.HeadingDegrees(state.Velocity);
        /// <summary>An overflying warhead fires straight down; otherwise the missile's own descent.</summary>
        public float FlightDescentDegrees => strikingFromAbove ? 90f : MissileFlightModel.DescentDegrees(state.Velocity);

        /// <summary>Ground position (Y = 0) of the missile in map coordinates.</summary>
        protected Vector3 GroundPosition => new Vector3(state.Position.X, 0f, state.Position.Z);
        public override UnityEngine.Vector3 ExactPosition => (flightInitialized ? GroundPosition : base.ExactPosition.ToNative() with { Y = 0f }).ToGame();
        /// <summary>Where the missile appears: lifted toward the top of the screen by its height, as vanilla arcs do.</summary>
        public override UnityEngine.Vector3 DrawPos => VisualPosition(AltitudeLayer.Projectile.AltitudeFor()).ToGame();

        private static Material ShadowMaterial => shadowMaterial ??= SolidColorMaterials.SimpleSolidColorMaterial(ShadowColor.ToGame(), false);

        public override void Launch(Thing launcher, UnityEngine.Vector3 origin, LocalTargetInfo usedTarget, LocalTargetInfo intendedTarget,
            ProjectileHitFlags hitFlags, bool preventFriendlyFire, Thing equipment = null, ThingDef targetCoverDef = null)
        {
            base.Launch(launcher, origin, usedTarget, intendedTarget, hitFlags, preventFriendlyFire, equipment, targetCoverDef);
            InitializeFlight(origin.ToNative(), intendedTarget.CenterVector3.ToNative());
        }

        private void InitializeFlight(Vector3 from, Vector3 toward)
        {
            Vector3 flat = toward - from;
            flat.Y = 0f;
            flat = flat.LengthSquared() > 1e-4f ? Vector3.Normalize(flat) : Vector3.UnitZ;
            float elevation = Math.Clamp(Missile.launchElevationDegrees, -30f, 80f) * (MathF.PI / 180f);
            Vector3 direction = flat * MathF.Cos(elevation) + Vector3.UnitY * MathF.Sin(elevation);
            Vector3 start = new Vector3(from.X, Math.Max(0.05f, Missile.launchHeight), from.Z);
            state = carrierSpeed > 0f
                ? MissileFlightModel.Launch(Airframe, start, direction, carrierSpeed)
                : MissileFlightModel.Launch(Airframe, start, direction);
            flightInitialized = true;
            OnFlightInitialized(flat);
        }

        /// <summary>Called once the launch state exists, with the horizontal launch direction.</summary>
        protected virtual void OnFlightInitialized(Vector3 launchDirection) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref flightInitialized, "missileFlightInitialized");
            Scribe_Values.Look(ref carrierSpeed, "missileCarrierSpeed");
            Scribe_Values.Look(ref guidanceActive, "missileGuidanceActive", true);
            NativeVectorScribe.Look(ref state.Position, "missilePosition");
            NativeVectorScribe.Look(ref state.Velocity, "missileVelocity");
            NativeVectorScribe.Look(ref state.Lateral, "missileLateral");
            Scribe_Values.Look(ref state.Ticks, "missileTicks");
            Scribe_Values.Look(ref state.Distance, "missileDistance");
            Scribe_Values.Look(ref diving, "missileDiving");
            Scribe_Values.Look(ref passedTarget, "missilePassedTarget");
            Scribe_Values.Look(ref lastObstacleCell, "missileLastObstacleCell", IntVec3.Invalid);
            NativeVectorScribe.Look(ref lastTargetPosition, "missileLastTargetPosition");
            NativeVectorScribe.Look(ref targetVelocity, "missileTargetVelocity");
            Scribe_Values.Look(ref lastTargetTick, "missileLastTargetTick", -1);
        }

        protected override void Tick()
        {
            if (!flightInitialized) InitializeFlight(base.ExactPosition.ToNative(), destination.ToNative());
            if (Map == null)
            {
                Destroy();
                return;
            }

            BeforeGuidance();
            if (guidanceActive && Missile.guidanceTicks > 0 && state.Ticks >= Missile.guidanceTicks) LoseGuidance();
            Vector3? command = guidanceActive ? GuidanceCommand() : UnguidedCommand();
            Vector3 before = state.Position;
            MissileFlightModel.Step(Airframe, ref state, command);
            AfterStep();
            if (!state.Position.ToGame().ToIntVec3().InBounds(Map))
            {
                // Flown off the map: it lands somewhere nobody here will see.
                Destroy();
                return;
            }

            // Vanilla keeps the map cell, ambient sound and shield interception; this sentinel stops its own
            // fixed-time flight from ending the missile.
            ticksToImpact = 1000000;
            base.Tick();
            if (Destroyed || TryCollide(before, state.Position)) return;

            AfterFlightTick();
            if (!Destroyed && state.Ticks >= Math.Max(1, Missile.maximumLifetimeTicks)) Impact(null, false);
        }

        /// <summary>Guidance housekeeping before the command is computed (wire checks, launcher loss).</summary>
        protected virtual void BeforeGuidance() { }
        /// <summary>After the airframe moved this tick, before collisions (steering pulses act here).</summary>
        protected virtual void AfterStep() { }
        /// <summary>After a tick in which the missile flew on (effects, wire, sight checks).</summary>
        protected virtual void AfterFlightTick() { }
        /// <summary>Command while unguided: nothing flies the missile.</summary>
        protected virtual Vector3? UnguidedCommand() => null;

        public void LoseGuidance()
        {
            if (!guidanceActive) return;
            guidanceActive = false;
            OnGuidanceLost();
        }

        protected virtual void OnGuidanceLost() { }

        /// <summary>
        /// Command of a guided missile this tick: the profile's desired direction toward the aim point, turned into a
        /// fin command. Once the target falls behind the missile it stops steering; turning back is beyond any fin.
        /// </summary>
        protected Vector3? GuidanceCommand()
        {
            if (passedTarget || !TryGetAimPoint(out Vector3 aim)) return null;
            Thing target = LiveTarget;
            float top = target != null ? TargetTop(target) : 0.3f;
            aim.Y = target != null ? TargetAimHeight(target) : 0.2f;
            Vector3 flat = new Vector3(aim.X - state.Position.X, 0f, aim.Z - state.Position.Z);
            if (Vector3.Dot(flat, FlightDirection) < 0f && flat.LengthSquared() > 0.25f)
            {
                passedTarget = true;
                return null;
            }

            Vector3 desired = MissileAttackGeometry.DesiredDirection(Missile.Settings, state.Position, aim, top, ref diving,
                MissileFlightModel.TurnRadius(Airframe, state.Speed),
                MissileFlightModel.ReactionDistance(Airframe, state.Speed, Missile.guidanceResponseTicks));
            if (desired == Vector3.Zero) return null;
            desired = ShapeDesiredDirection(desired, flat.Length());
            if (!WithinGuidanceField(aim, desired))
            {
                LoseGuidance();
                return null;
            }

            return SteeringCommand(desired);
        }

        /// <summary>Aim point on the ground (Y is replaced by the target's aim height). Default: lead on the intended target.</summary>
        protected virtual bool TryGetAimPoint(out Vector3 aim)
        {
            aim = intendedTarget.CenterVector3.ToNative();
            aim.Y = 0f;
            if (!intendedTarget.IsValid) return false;
            aim += TrackTargetVelocity(aim, 0.5f) * Math.Min(60f, Vector3.Distance(GroundPosition, aim) / Math.Max(0.05f, state.Speed));
            return true;
        }

        /// <summary>Smoothed ground velocity of the intended target, cells/tick, sampled once per tick.</summary>
        protected Vector3 TrackTargetVelocity(Vector3 targetGround, float smoothing)
        {
            int now = Find.TickManager.TicksGame;
            if (!intendedTarget.HasThing)
            {
                lastTargetTick = -1;
                return targetVelocity = Vector3.Zero;
            }
            if (lastTargetTick < 0)
            {
                lastTargetTick = now;
                lastTargetPosition = targetGround;
                return targetVelocity = Vector3.Zero;
            }
            if (now == lastTargetTick) return targetVelocity;
            Vector3 measured = (targetGround - lastTargetPosition) / Math.Max(1, now - lastTargetTick);
            measured.Y = 0f;
            targetVelocity = Vector3.Lerp(targetVelocity, measured, Math.Clamp(smoothing, 0f, 1f));
            lastTargetPosition = targetGround;
            lastTargetTick = now;
            return targetVelocity;
        }

        /// <summary>Forget the target track (a new target was ordered).</summary>
        protected void ResetTargetTrack()
        {
            lastTargetTick = -1;
            targetVelocity = Vector3.Zero;
            passedTarget = false;
            diving = false;
        }

        /// <summary>Hook for weave or deliberate error on the desired direction.</summary>
        protected virtual Vector3 ShapeDesiredDirection(Vector3 desired, float range) => desired;

        /// <summary>Seeker gimbal: the target must stay within the seeker's field of the missile's nose.</summary>
        protected virtual bool WithinGuidanceField(Vector3 aim, Vector3 desired)
        {
            Vector3 to = aim - state.Position;
            float speed = state.Speed;
            if (to.LengthSquared() < 1e-6f || speed < 1e-6f) return true;
            float cos = Vector3.Dot(Vector3.Normalize(to), state.Velocity / speed);
            return cos >= MathF.Cos(Math.Clamp(Missile.seekerFieldDegrees, 1f, 180f) * (MathF.PI / 180f));
        }

        /// <summary>
        /// Command-guided missiles are seen by a tracker at the launcher; beyond <paramref name="limitDegrees"/> of the
        /// launch line it loses the missile. Near the launcher the bearing is not yet meaningful.
        /// </summary>
        protected bool InsideTrackerField(Vector3 launcherGround, Vector3 launchLine, float limitDegrees)
        {
            Vector3 fromLauncher = GroundPosition - (launcherGround with { Y = 0f });
            if (fromLauncher.Length() < 2f || launchLine.LengthSquared() < 0.001f) return true;
            return SpatialMath.AngleBetween(launchLine with { Y = 0f }, fromLauncher) <= Math.Clamp(limitDegrees, 1f, 89f);
        }

        /// <summary>Fin command toward <paramref name="desired"/>; null for missiles that steer by other means.</summary>
        protected virtual Vector3? SteeringCommand(Vector3 desired) =>
            MissileFlightModel.SteerToward(state, desired, Missile.guidanceResponseTicks);

        protected Thing LiveTarget
        {
            get
            {
                Thing thing = intendedTarget.Thing;
                return thing != null && !thing.Destroyed && thing.Spawned && thing.Map == Map ? thing : null;
            }
        }

        public static float TargetTop(Thing thing)
        {
            foreach (Func<Thing, float?> provider in TargetHeightProviders)
            {
                float? height = provider(thing);
                if (height.HasValue) return height.Value;
            }
            if (thing is Pawn pawn)
            {
                if (pawn.Downed || pawn.GetPosture() != PawnPosture.Standing) return 0.35f;
                if (pawn.def.size.x * pawn.def.size.z > 1) return 1.8f;
                return Math.Clamp(0.35f + 0.55f * MathF.Sqrt(Math.Max(0.05f, pawn.BodySize)), 0.3f, 1.6f);
            }
            if (thing.def.category == ThingCategory.Building)
                return thing.def.Fillage == FillCategory.Full ? WallHeight : Math.Max(0.4f, thing.def.fillPercent * 1.5f);
            return 0.3f;
        }

        public static float TargetAimHeight(Thing thing) => TargetTop(thing) * 0.55f;

        /// <summary>Things the missile flies through without striking (its own launcher).</summary>
        protected virtual bool IgnoresObstacle(Thing thing) => thing == Launcher;

        /// <summary>Walks the tick's flight segment: target, overfly fuze, obstacles and ground, in that order per sample.</summary>
        private bool TryCollide(Vector3 from, Vector3 to)
        {
            Thing target = LiveTarget;
            float top = target != null ? TargetTop(target) : 0f;
            float hitRadius = Math.Max(0.05f, Missile.hitRadius);
            // The downward fuze looks for the target on its own; it does not need the guidance still locked.
            bool overfly = Missile.profile == MissileAttackProfile.Overfly;
            int samples = Math.Max(1, (int)MathF.Ceiling(Vector3.Distance(from, to) / SampleSpacing));
            for (int i = 1; i <= samples; i++)
            {
                Vector3 point = Vector3.Lerp(from, to, i / (float)samples);
                IntVec3 cell = point.ToGame().ToIntVec3();
                if (!cell.InBounds(Map)) continue;
                if (target != null)
                {
                    Vector3 center = target.DrawPos.ToNative();
                    if (overfly && MissileAttackGeometry.OverflyFuze(point, center, top, Missile.overflyFuzeRadius))
                    {
                        StrikeFromAbove(target, point);
                        return true;
                    }
                    bool inside = target.def.size.x * target.def.size.z > 1 || target.def.category == ThingCategory.Building
                        ? target.OccupiedRect().Contains(cell)
                        : new Vector2(point.X - center.X, point.Z - center.Z).Length() <= hitRadius;
                    if (inside && point.Y <= top)
                    {
                        ImpactAt(point, target);
                        return true;
                    }
                }
                if (TryObstacle(cell, point.Y, out Thing obstacle))
                {
                    ImpactAt(point, obstacle);
                    return true;
                }
                if (point.Y <= 0f)
                {
                    ImpactAt(point with { Y = 0f }, null);
                    return true;
                }
            }
            return false;
        }

        private bool TryObstacle(IntVec3 cell, float height, out Thing obstacle)
        {
            obstacle = null;
            Building edifice = cell.GetEdifice(Map);
            if (edifice != null && !IgnoresObstacle(edifice) && edifice != intendedTarget.Thing)
            {
                float edificeTop = edifice.def.Fillage == FillCategory.Full ? WallHeight : edifice.def.fillPercent * 1.5f;
                if (height <= edificeTop)
                {
                    obstacle = edifice;
                    return true;
                }
            }
            if (cell == lastObstacleCell || height > TreeHeight) return false;
            lastObstacleCell = cell;
            Plant plant = cell.GetPlant(Map);
            if (plant != null && plant.def.plant.IsTree && !IgnoresObstacle(plant) && Rand.Chance(plant.def.fillPercent))
            {
                obstacle = plant;
                return true;
            }
            return false;
        }

        /// <summary>Overfly warhead: fires straight down into the target as the missile crosses it.</summary>
        private void StrikeFromAbove(Thing target, Vector3 point)
        {
            strikingFromAbove = true;
            state.Position = point;
            IntVec3 cell = target.Position;
            if (cell.InBounds(Map) && Position != cell) Position = cell;
            Impact(target, false);
        }

        private void ImpactAt(Vector3 point, Thing hit)
        {
            state.Position = point;
            IntVec3 cell = point.ToGame().ToIntVec3();
            if (cell.InBounds(Map) && Position != cell) Position = cell;
            Impact(hit, false);
        }

        private Vector3 VisualPosition(float layer) =>
            new Vector3(state.Position.X, layer, state.Position.Z + Math.Max(0f, state.Position.Y));

        /// <summary>Screen-space angle of travel: climbing reads as moving up the screen, as the body is drawn.</summary>
        protected float ScreenRotationDegrees
        {
            get
            {
                float x = state.Velocity.X, z = state.Velocity.Z + state.Velocity.Y;
                if (x * x + z * z < 1e-10f) return FlightHeadingDegrees;
                return MathF.Atan2(x, z) * (180f / MathF.PI);
            }
        }

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            if (!flightInitialized)
            {
                base.DrawAt(drawLoc, flip);
                return;
            }
            Vector2 size = def.graphicData?.drawSize.ToNative() ?? new Vector2(0.9f, 0.9f);
            float height = Math.Max(0f, state.Position.Y);
            float shadowScale = 0.32f * Math.Min(size.X, size.Y) / (1f + height * 0.15f);
            Vector3 shadowPos = new Vector3(state.Position.X, AltitudeLayer.Shadows.AltitudeFor(), state.Position.Z);
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(shadowPos, Quaternion.Identity,
                new Vector3(shadowScale, 1f, shadowScale)).ToGame(), ShadowMaterial, 0);

            float grow = 1f + Math.Min(height, 12f) * 0.02f;
            Vector3 position = VisualPosition(AltitudeLayer.MoteOverhead.AltitudeFor());
            float rotation = ScreenRotationDegrees + TextureRotationOffsetDegrees;
            Graphics.DrawMesh(MeshPool.plane10, SpatialMath.CreateTransform(position,
                Quaternion.CreateFromAxisAngle(Vector3.UnitY, rotation * (MathF.PI / 180f)),
                new Vector3(size.X * grow, 1f, size.Y * grow)).ToGame(), BodyMaterial, 0);
            DrawExtras();
        }

        protected virtual float TextureRotationOffsetDegrees => 0f;
        /// <summary>Material of the missile body this frame.</summary>
        protected virtual Material BodyMaterial => !MotorBurning && !Missile.motorOffTexPath.NullOrEmpty()
            ? motorOffMaterial ??= MaterialPool.MatFrom(Missile.motorOffTexPath, ShaderDatabase.Cutout)
            : bodyMaterial ??= MaterialPool.MatFrom(def.graphicData.texPath, ShaderDatabase.Cutout);
        /// <summary>Drawn after the body (guidance wires).</summary>
        protected virtual void DrawExtras() { }

        /// <summary>Visual position of the missile's tail, for motor effects.</summary>
        protected UnityEngine.Vector3 EffectPosition => VisualPosition(AltitudeLayer.MoteOverhead.AltitudeFor()).ToGame();

        /// <summary>Above the intercept ceiling nothing standing in the path is in the way.</summary>
        internal bool AbovePawns => flightInitialized && state.Position.Y > Missile.interceptCeiling;
    }

    [HarmonyPatch(typeof(Projectile), "CheckForFreeInterceptBetween")]
    internal static class GuidedMissileInterceptPatch
    {
        private static bool Prefix(Projectile __instance, ref bool __result)
        {
            if (!(__instance is Projectile_GuidedMissile missile) || !missile.AbovePawns) return true;
            __result = false;
            return false;
        }
    }
}
