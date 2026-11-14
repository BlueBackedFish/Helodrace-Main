using RimWorld;
using System;
using System.Collections.Generic;
using Helodrace.Ballistics;
using UnityEngine;
using Verse;
using Verse.Sound;
using Vector3 = System.Numerics.Vector3;
using Color = Waylith.Math.Color;

namespace Helodrace
{
    /// <summary>
    /// M222 guidance and steering-pulse figures. The airframe and profile are the projectile's
    /// <see cref="GuidedMissileExtension"/>; Combat Extended's M222 (Projectile_M47DragonCE) reads these fields too.
    /// </summary>
    public class M47DragonProjectileExtension : DefModExtension
    {
        public float steeringOscillationDegrees = 1.1f;
        public float accuracyInfluence = 0.45f;
        public float oscillationStepRadians = 1.35f;
        public float vectorLeadStartDistance = 45f;
        public float vectorLeadFullDistance = 10f;
        public float maximumLeadTicks = 45f;
        public float targetVectorSmoothing = 0.45f;
        public float terminalGuidanceDistance = 14f;
        public float terminalOscillationFactor = 0.15f;
        public float terminalSteeringMultiplier = 1.6f;
        public float alignedCoastAngleDegrees = 2f;
        /// <summary>Tracker field of view around the launch line; a missile outside it can no longer be guided.</summary>
        public float maximumLaunchDeviationDegrees = 55f;
    }

    /// <summary>
    /// M222 missile with a pair of command wires back to the M47 tracker. It has no fins to fly on: side thrusters
    /// fire in pulses that both steer it and hold it up, so it weaves and bobs, and once the wire is cut the pulses
    /// stop and it sinks to the ground (Docs/Guided_Missile_Flight.md).
    /// </summary>
    [StaticConstructorOnStartup]
    public class Projectile_M47Dragon : Projectile_GuidedMissile
    {
        private const int SteeringPulseIntervalTicks = 6;
        private const int SteeringFlameTicks = 2;
        private const float SteeringSmokeSize = 0.28f;
        private const float WeakSteeringThresholdDegrees = 12f;
        private const float WeakSteeringDegreesPerPulse = 2.5f;
        private const float StrongSteeringDegreesPerPulse = 7f;
        private const string PulseTextureRoot = "Weapons/ColdWar/Projectiles/M222/HD_M47M222Missile_";

        private Vector3 initialGuidanceDirection;
        private int steeringFlameTicksLeft;
        private string steeringTextureSuffix;
        private bool registeredWithLauncher;
        private int steeringPulseCount;
        private GuidanceWire wire;

        private static Material wireMaterial;

        private M47DragonProjectileExtension Extension => def.GetModExtension<M47DragonProjectileExtension>();
        private GuidanceWire Wire => wire ??= new GuidanceWire(0.025f, 0.09f, WireMaterial);
        public List<Vector3> WirePath => Wire.Path;

        private static Material WireMaterial => wireMaterial ??=
            SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.24f, 0.20f, 0.14f).ToGame());

        private bool HasActiveSteeringFrame => steeringFlameTicksLeft > 0 && !steeringTextureSuffix.NullOrEmpty();

        protected override void OnFlightInitialized(Vector3 launchDirection)
        {
            if (initialGuidanceDirection.LengthSquared() < 0.001f) initialGuidanceDirection = launchDirection;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            NativeVectorScribe.Look(ref initialGuidanceDirection, "initialGuidanceDirection");
            Scribe_Values.Look(ref steeringFlameTicksLeft, "steeringFlameTicksLeft");
            Scribe_Values.Look(ref steeringTextureSuffix, "steeringTextureSuffix");
            Scribe_Values.Look(ref registeredWithLauncher, "registeredWithLauncher");
            Wire.ExposeData("wirePath");
            Scribe_Values.Look(ref steeringPulseCount, "steeringPulseCount");
        }

        protected override void BeforeGuidance()
        {
            RegisterWithLauncher();
            if (steeringFlameTicksLeft > 0) steeringFlameTicksLeft--;
            if (guidanceActive && (Launcher == null || Launcher.Destroyed || Launcher.Map != Map)) SeverGuidanceWire();
        }

        protected override void AfterFlightTick()
        {
            EmitSteeringEffects();
            if (guidanceActive && TryGetWireEndpoints(out Vector3 launcherPoint, out Vector3 missilePoint))
            {
                Wire.Update(launcherPoint, missilePoint);
                if (Wire.Snagged(Map, launcherPoint, missilePoint, thing => thing == Launcher || thing == this, out Thing tree))
                    SeverGuidanceWire(tree);
            }
        }

        public bool TryChangeTarget(LocalTargetInfo newTarget)
        {
            if (!guidanceActive || Map == null || !newTarget.IsValid || !newTarget.Cell.InBounds(Map)) return false;
            intendedTarget = newTarget;
            usedTarget = newTarget;
            destination = newTarget.CenterVector3;
            ResetTargetTrack();
            return true;
        }

        private void RegisterWithLauncher()
        {
            if (registeredWithLauncher) return;
            CompM47DragonLauncher launcherComp = equipment?.TryGetComp<CompM47DragonLauncher>();
            if (launcherComp == null) return;
            launcherComp.SetActiveMissile(this);
            registeredWithLauncher = true;
            if (Launcher is Pawn operatorPawn && operatorPawn.Faction == Faction.OfPlayer && Find.Targeter.IsTargeting)
                Find.Targeter.StopTargeting();
        }

        protected override bool TryGetAimPoint(out Vector3 aim)
        {
            aim = intendedTarget.CenterVector3.ToNative();
            aim.Y = 0f;
            if (!intendedTarget.IsValid) return false;
            M47DragonProjectileExtension extension = Extension;
            Vector3 velocity = TrackTargetVelocity(aim, extension?.targetVectorSmoothing ?? 0.45f);
            if (velocity.LengthSquared() < 1e-6f) return true;

            // Almost no velocity compensation at long range, full lead near the target.
            float start = Math.Max(1f, extension?.vectorLeadStartDistance ?? 45f);
            float full = Math.Clamp(extension?.vectorLeadFullDistance ?? 10f, 0f, start - 0.1f);
            float distance = Vector3.Distance(GroundPosition, aim);
            float proximity = Math.Clamp((start - distance) / (start - full), 0f, 1f);
            proximity = proximity * proximity * (3f - 2f * proximity);
            float ticks = Math.Min(distance / Math.Max(0.05f, Speed), Math.Max(0f, extension?.maximumLeadTicks ?? 45f)) * proximity;
            aim += velocity * ticks;
            return true;
        }

        protected override Vector3 ShapeDesiredDirection(Vector3 desired, float range) =>
            SpatialMath.RotateAroundY(desired, SteeringOscillationDegrees(TerminalGuidanceFactor(range)));

        protected override bool WithinGuidanceField(Vector3 aim, Vector3 desired) => Launcher == null ||
            InsideTrackerField(Launcher.DrawPos.ToNative(), initialGuidanceDirection, Extension?.maximumLaunchDeviationDegrees ?? 55f);

        /// <summary>
        /// No fins: every few ticks a ring of side thrusters fires one charge that turns the velocity toward the
        /// desired direction by a limited angle. Small errors get a weak charge, large ones a strong charge; the same
        /// pulses lift the missile back up as it sinks between them.
        /// </summary>
        protected override Vector3? SteeringCommand(Vector3 desired)
        {
            if (FlightTicks % SteeringPulseIntervalTicks != 0) return null;
            M47DragonProjectileExtension extension = Extension;
            float speed = state.Speed;
            if (speed < 1e-4f) return null;
            Vector3 heading = state.Velocity / speed;
            float error = SpatialMath.AngleBetween(heading, desired);
            steeringPulseCount++;
            if (error <= Math.Max(0f, extension?.alignedCoastAngleDegrees ?? 2f))
            {
                steeringFlameTicksLeft = 0;
                steeringTextureSuffix = null;
                return null;
            }

            float range = DistanceToTarget;
            float maximumTurn = error <= WeakSteeringThresholdDegrees ? WeakSteeringDegreesPerPulse : StrongSteeringDegreesPerPulse;
            maximumTurn *= 1f + (Math.Max(1f, extension?.terminalSteeringMultiplier ?? 1.6f) - 1f) * TerminalGuidanceFactor(range);
            float turn = Math.Min(error, maximumTurn) * (MathF.PI / 180f);
            // The charge also carries the lift lost to gravity since the last pulse.
            Vector3 lift = new Vector3(0f, Airframe.Gravity * SteeringPulseIntervalTicks, 0f);
            MissileFlightModel.Impulse(ref state, desired * speed - state.Velocity + lift, speed * MathF.Sin(turn) * 1.05f + lift.Y);

            float signed = SpatialMath.SignedAngleBetween(heading with { Y = 0f }, desired with { Y = 0f }, Vector3.UnitY);
            steeringTextureSuffix = TextureSuffixForFinalDirection(signed);
            steeringFlameTicksLeft = SteeringFlameTicks;
            if (Map != null) SoundDef.Named("Shot_Revolver").PlayOneShot(new TargetInfo(Position, Map));
            return null;
        }

        private float DistanceToTarget => Vector3.Distance(GroundPosition, intendedTarget.CenterVector3.ToNative() with { Y = 0f });

        public void SeverGuidanceWire(Thing obstruction = null)
        {
            if (!guidanceActive) return;
            LoseGuidance();
            if (Map != null && Launcher?.Faction == Faction.OfPlayer)
            {
                string reason = obstruction == null
                    ? "HD_M47Dragon_WireSevered".Translate().ToString()
                    : "HD_M47Dragon_WireSnagged".Translate(obstruction.LabelNoCount).ToString();
                Messages.Message(reason, this, MessageTypeDefOf.NegativeEvent, false);
            }
        }

        protected override void OnGuidanceLost()
        {
            steeringFlameTicksLeft = 0;
            steeringTextureSuffix = null;
        }

        private float TerminalGuidanceFactor(float distanceToTarget)
        {
            float terminalDistance = Math.Max(0.1f, Extension?.terminalGuidanceDistance ?? 14f);
            float factor = 1f - Math.Clamp(distanceToTarget / terminalDistance, 0f, 1f);
            return factor * factor * (3f - 2f * factor);
        }

        private float SteeringOscillationDegrees(float terminalFactor)
        {
            M47DragonProjectileExtension extension = Extension;
            float baseAmplitude = Math.Max(0f, extension?.steeringOscillationDegrees ?? 1.1f);
            float accuracyInfluence = Math.Clamp(extension?.accuracyInfluence ?? 0.45f, 0f, 1f);
            float phaseStep = Math.Max(0.01f, extension?.oscillationStepRadians ?? 1.35f);
            float operatorAccuracy = Launcher is Pawn operatorPawn ? operatorPawn.GetStatValue(StatDefOf.ShootingAccuracyPawn) : 1f;
            float accuracyFactor = Math.Clamp((operatorAccuracy - 0.45f) / 1f, 0f, 1f);
            float high = 1f + accuracyInfluence, low = 1f - accuracyInfluence * 0.7f;
            float amplitude = high + (low - high) * accuracyFactor;
            float terminalOscillation = Math.Clamp(extension?.terminalOscillationFactor ?? 0.15f, 0f, 1f);
            amplitude *= 1f + (terminalOscillation - 1f) * terminalFactor;
            float phase = thingIDNumber * 0.173f + steeringPulseCount * phaseStep;
            return MathF.Sin(phase) * baseAmplitude * amplitude;
        }

        private void EmitSteeringEffects()
        {
            if (!HasActiveSteeringFrame || Map == null) return;
            FleckMaker.ThrowFireGlow(EffectPosition, Map, 0.42f);
            FleckMaker.ThrowMicroSparks(EffectPosition, Map);
            FleckMaker.ThrowSmoke(EffectPosition, Map, SteeringSmokeSize);
        }

        private static string TextureSuffixForFinalDirection(float signedAngle)
        {
            // The signed yaw is opposite to the left/right placement used by the authored M222 steering frames.
            signedAngle = -signedAngle;
            if (Math.Abs(signedAngle) <= 0.35f) return "up";
            float a = ((signedAngle + 180f) % 360f + 360f) % 360f - 180f;
            if (a >= -22.5f && a < 22.5f) return a > 0f ? "midright" : "midleft";
            if (a >= 22.5f && a < 67.5f) return "upright";
            if (a >= 67.5f && a < 112.5f) return "right";
            if (a >= 112.5f && a < 157.5f) return "downright";
            if (a >= 157.5f || a < -157.5f) return "down";
            if (a >= -157.5f && a < -112.5f) return "downleft";
            if (a >= -112.5f && a < -67.5f) return "left";
            return "upleft";
        }

        protected override Material BodyMaterial => HasActiveSteeringFrame
            ? MaterialPool.MatFrom(PulseTextureRoot + steeringTextureSuffix, ShaderDatabase.Cutout)
            : base.BodyMaterial;

        protected override void DrawExtras()
        {
            if (guidanceActive && TryGetWireEndpoints(out Vector3 launcherPoint, out Vector3 missilePoint))
                Wire.Draw(launcherPoint, missilePoint, AltitudeLayer.MoteOverhead.AltitudeFor());
        }

        private bool TryGetWireEndpoints(out Vector3 launcherPoint, out Vector3 missilePoint)
        {
            launcherPoint = default;
            missilePoint = default;
            if (Map == null || Launcher == null || Launcher.Destroyed || Launcher.Map != Map) return false;
            launcherPoint = Launcher.DrawPos.ToNative() with { Y = 0f };
            missilePoint = DrawPos.ToNative() with { Y = 0f };
            return true;
        }
    }
}
