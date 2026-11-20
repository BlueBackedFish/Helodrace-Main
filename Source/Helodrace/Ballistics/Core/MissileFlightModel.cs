using System;
using System.Numerics;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// Airframe of a guided missile in map units (Docs/Guided_Missile_Flight.md): cells and ticks, X east, Z north,
    /// Y altitude above the ground. Every figure is a game value chosen for readable flight on a map [game].
    /// </summary>
    public sealed class MissileAirframe
    {
        /// <summary>Speed the sustained motor holds in straight, level flight, cells/tick.</summary>
        public float PoweredSpeed = 0.75f;
        /// <summary>Speed at tube exit, cells/tick (soft launch is a low value with a later ignition).</summary>
        public float LaunchSpeed = 0.4f;
        /// <summary>Ticks from launch to motor ignition; no thrust before it.</summary>
        public int IgnitionDelayTicks = 3;
        /// <summary>Ticks after ignition over which the boost brings launch speed up to powered speed.</summary>
        public int BoostTicks = 12;
        /// <summary>Total motor burn after ignition, ticks.</summary>
        public int ThrustTicks = 96;
        /// <summary>Parasite drag k: dv/dt = -k v^2, per cell.</summary>
        public float DragPerCell = 0.008f;
        /// <summary>Induced drag: a turn at the full available load costs this share of that load as deceleration.</summary>
        public float InducedDrag = 0.15f;
        /// <summary>Largest lateral load, g.</summary>
        public float MaxLoadG = 18f;
        /// <summary>Gravity, cells/tick^2.</summary>
        public float Gravity = 0.004f;
        /// <summary>Full fin authority at or above this speed; below it the load limit falls with dynamic pressure.</summary>
        public float ControlSpeed = 0.45f;
        /// <summary>First-order lag of the applied lateral acceleration (autopilot and fin response), ticks.</summary>
        public int AutopilotLagTicks = 4;
        /// <summary>
        /// True: during the boost the motor also cancels the drag, so the speed rises in a straight line from the
        /// launch (or carrier) speed to exactly the powered speed at the end of the boost (Hellfire).
        /// </summary>
        public bool LinearBoost;

        public int MotorEndTick => IgnitionDelayTicks + ThrustTicks;
    }

    public struct MissileState
    {
        public Vector3 Position;
        public Vector3 Velocity;
        /// <summary>Lateral acceleration now applied by the fins, perpendicular to the velocity.</summary>
        public Vector3 Lateral;
        public int Ticks;
        /// <summary>Horizontal distance flown, cells.</summary>
        public float Distance;
        /// <summary>Speed the boost starts from: the airframe's launch speed, or the carrier's speed when air-launched.</summary>
        public float BoostFromSpeed;

        public float Speed => Velocity.Length();
        public bool MotorBurning(MissileAirframe airframe) => Ticks >= airframe.IgnitionDelayTicks && Ticks < airframe.MotorEndTick;
    }

    /// <summary>
    /// Point-mass flight with fin-limited manoeuvre. A guided missile commands a lateral acceleration; what it gets is
    /// capped by its load limit, which falls with speed below the control speed, lags behind the command and costs
    /// speed through induced drag. Holding altitude against gravity draws on the same budget, so a slow missile that
    /// is turning hard sinks, and one without commands (wire cut, past its target, motor out and slowing) arcs down.
    /// </summary>
    public static class MissileFlightModel
    {
        public const float RadToDeg = 180f / MathF.PI;

        public static float Authority(MissileAirframe airframe, float speed)
        {
            float ratio = airframe.ControlSpeed <= 0f ? 1f : speed / airframe.ControlSpeed;
            return Math.Clamp(ratio * ratio, 0f, 1f);
        }

        public static float MaxLateral(MissileAirframe airframe, float speed) =>
            airframe.MaxLoadG * airframe.Gravity * Authority(airframe, speed);

        /// <summary>Distance flown while a new command builds up: the autopilot lag plus half the guidance response.</summary>
        public static float ReactionDistance(MissileAirframe airframe, float speed, float responseTicks) =>
            speed * (Math.Max(1, airframe.AutopilotLagTicks) + Math.Max(1f, responseTicks) * 0.5f);

        /// <summary>Tightest turn radius at this speed, cells.</summary>
        public static float TurnRadius(MissileAirframe airframe, float speed)
        {
            float lateral = MaxLateral(airframe, speed);
            return lateral > 1e-6f ? speed * speed / lateral : 0f;
        }

        /// <summary>Launch state: along <paramref name="direction"/> at the airframe's launch speed.</summary>
        public static MissileState Launch(MissileAirframe airframe, Vector3 position, Vector3 direction)
        {
            return Launch(airframe, position, direction, airframe.LaunchSpeed);
        }

        /// <summary>Launch at <paramref name="speed"/> (an air-launched missile leaves at its carrier's speed); the boost runs from there.</summary>
        public static MissileState Launch(MissileAirframe airframe, Vector3 position, Vector3 direction, float speed)
        {
            Vector3 dir = direction.LengthSquared() > 1e-8f ? Vector3.Normalize(direction) : Vector3.UnitZ;
            return new MissileState { Position = position, Velocity = dir * speed, BoostFromSpeed = speed };
        }

        /// <summary>
        /// Lateral command that turns the velocity toward <paramref name="desiredDirection"/> within
        /// <paramref name="responseTicks"/> (the guidance gain), perpendicular to the current velocity.
        /// </summary>
        public static Vector3 SteerToward(in MissileState state, Vector3 desiredDirection, float responseTicks)
        {
            float speed = state.Speed;
            if (speed < 1e-6f || desiredDirection.LengthSquared() < 1e-8f) return Vector3.Zero;
            Vector3 desired = Vector3.Normalize(desiredDirection) * speed;
            return Perpendicular((desired - state.Velocity) / MathF.Max(1f, responseTicks), state.Velocity / speed);
        }

        /// <summary>
        /// One tick. <paramref name="command"/> is the guidance's lateral command, or null when nothing flies the
        /// missile (the fins then trail and only gravity bends the path). A commanded missile also holds its path
        /// against gravity from the same load budget.
        /// </summary>
        public static void Step(MissileAirframe airframe, ref MissileState state, Vector3? command)
        {
            float speed = state.Speed;
            Vector3 dir = speed > 1e-6f ? state.Velocity / speed : Vector3.UnitZ;
            Vector3 gravity = new Vector3(0f, -airframe.Gravity, 0f);
            Vector3 target = Vector3.Zero;
            if (command.HasValue)
            {
                target = Perpendicular(command.Value - gravity, dir);
                float limit = MaxLateral(airframe, speed);
                float magnitude = target.Length();
                if (magnitude > limit && magnitude > 0f) target *= limit / magnitude;
            }
            float lag = MathF.Max(1f, airframe.AutopilotLagTicks);
            state.Lateral = Perpendicular(state.Lateral + (target - state.Lateral) / lag, dir);

            float thrust = 0f;
            if (state.MotorBurning(airframe))
            {
                thrust = airframe.DragPerCell * airframe.PoweredSpeed * airframe.PoweredSpeed;
                int burned = state.Ticks - airframe.IgnitionDelayTicks;
                if (burned < airframe.BoostTicks && airframe.BoostTicks > 0)
                {
                    if (airframe.LinearBoost) thrust = airframe.DragPerCell * speed * speed;
                    thrust += MathF.Max(0f, airframe.PoweredSpeed - (state.BoostFromSpeed > 0f ? state.BoostFromSpeed : airframe.LaunchSpeed)) / airframe.BoostTicks;
                }
            }
            float lateral = state.Lateral.Length();
            float fullLoad = MathF.Max(1e-6f, airframe.MaxLoadG * airframe.Gravity);
            float induced = airframe.InducedDrag * lateral * lateral / fullLoad;
            float along = thrust - airframe.DragPerCell * speed * speed - induced;

            Vector3 acceleration = dir * along + state.Lateral + gravity;
            Vector3 velocity = state.Velocity + acceleration;
            // Drag never reverses the flight; a stalled missile keeps falling forward.
            if (Vector3.Dot(velocity, dir) < 0f) velocity -= dir * Vector3.Dot(velocity, dir);
            Vector3 before = state.Position;
            state.Velocity = velocity;
            state.Position += velocity;
            state.Distance += new Vector2(state.Position.X - before.X, state.Position.Z - before.Z).Length();
            state.Ticks++;
        }

        /// <summary>Instant velocity change of a steering thruster pulse, capped at <paramref name="maximumDeltaV"/>.</summary>
        public static void Impulse(ref MissileState state, Vector3 deltaV, float maximumDeltaV)
        {
            float magnitude = deltaV.Length();
            if (magnitude > maximumDeltaV && magnitude > 0f) deltaV *= maximumDeltaV / magnitude;
            float speed = state.Speed;
            state.Velocity += deltaV;
            // A side thruster turns the missile; it does not add speed.
            if (state.Velocity.LengthSquared() > 1e-10f) state.Velocity = Vector3.Normalize(state.Velocity) * speed;
        }

        /// <summary>Heading of travel, degrees, 0 = north (+Z), clockwise.</summary>
        public static float HeadingDegrees(Vector3 velocity)
        {
            float degrees = MathF.Atan2(velocity.X, velocity.Z) * RadToDeg;
            return degrees < 0f ? degrees + 360f : degrees;
        }

        /// <summary>Descent of travel, degrees, positive downward.</summary>
        public static float DescentDegrees(Vector3 velocity) =>
            MathF.Atan2(-velocity.Y, new Vector2(velocity.X, velocity.Z).Length()) * RadToDeg;

        public static Vector3 Perpendicular(Vector3 vector, Vector3 unitDirection) =>
            vector - unitDirection * Vector3.Dot(vector, unitDirection);
    }

    public enum MissileAttackProfile
    {
        /// <summary>Flies at cruise height and strikes the target's side.</summary>
        Direct,
        /// <summary>Climbs to a loft height, then dives onto the target's roof.</summary>
        Dive,
        /// <summary>Passes above the target and fires its warhead straight down as it crosses over it.</summary>
        Overfly
    }

    /// <summary>Vertical flight path of an attack profile, map units. Game values [game].</summary>
    public sealed class MissileProfileSettings
    {
        public MissileAttackProfile Profile = MissileAttackProfile.Direct;
        /// <summary>Height held on the way to the target (Direct).</summary>
        public float CruiseHeight = 1f;
        /// <summary>Horizontal range at which a Direct missile leaves cruise height for the aim point.</summary>
        public float TerminalRange = 6f;
        /// <summary>Height a Dive missile climbs to before its dive.</summary>
        public float LoftHeight = 10f;
        /// <summary>Angle below the missile at which the target must lie before the dive begins.</summary>
        public float DiveDegrees = 60f;
        /// <summary>Clearance held above the target's top (Overfly).</summary>
        public float OverflyHeight = 1f;
        /// <summary>Steepest climb or descent asked for while changing height, as a slope (rise over run).</summary>
        public float MaximumSlope = 0.6f;
        /// <summary>Horizontal distance over which a height error is closed.</summary>
        public float HeightLookAhead = 6f;
    }

    /// <summary>Where the guidance wants the missile to head, given an attack profile; turning it there is the airframe's job.</summary>
    public static class MissileAttackGeometry
    {
        /// <summary>
        /// Desired direction of travel toward a target whose aim point is <paramref name="aim"/> (its Y the aim height)
        /// and whose top is at <paramref name="targetTop"/>. <paramref name="diving"/> latches once a dive begins;
        /// <paramref name="turnRadius"/> (speed squared over the load limit) and <paramref name="reactionDistance"/> (distance flown
        /// while the fins and guidance respond) let a fast missile start pulling over early.
        /// </summary>
        public static Vector3 DesiredDirection(MissileProfileSettings settings, Vector3 position, Vector3 aim, float targetTop, ref bool diving,
            float turnRadius = 0f, float reactionDistance = 0f)
        {
            Vector2 horizontal = new Vector2(aim.X - position.X, aim.Z - position.Z);
            float range = horizontal.Length();
            Vector3 flat = range > 1e-4f ? new Vector3(horizontal.X / range, 0f, horizontal.Y / range) : Vector3.Zero;
            float height;
            switch (settings.Profile)
            {
                case MissileAttackProfile.Dive:
                    if (!diving)
                    {
                        // Begin the dive where the pull-over at the airframe's turn radius ends on the dive line.
                        float angle = Math.Clamp(settings.DiveDegrees, 10f, 85f) * (MathF.PI / 180f);
                        float drop = position.Y - targetTop - turnRadius * (1f - MathF.Cos(angle));
                        if (range <= MathF.Max(0f, drop) / MathF.Tan(angle) + turnRadius * MathF.Sin(angle) + reactionDistance) diving = true;
                    }
                    if (diving) return Toward(position, new Vector3(aim.X, (aim.Y + targetTop) * 0.5f, aim.Z), flat);
                    height = settings.LoftHeight;
                    break;
                case MissileAttackProfile.Overfly:
                    height = targetTop + settings.OverflyHeight;
                    break;
                default:
                    if (range <= settings.TerminalRange) return Toward(position, aim, flat);
                    height = MathF.Max(settings.CruiseHeight, aim.Y);
                    break;
            }
            if (flat == Vector3.Zero) return Vector3.Zero;
            float rise = Math.Clamp((height - position.Y) / MathF.Max(0.5f, settings.HeightLookAhead), -settings.MaximumSlope, settings.MaximumSlope);
            return Vector3.Normalize(flat + new Vector3(0f, rise, 0f));
        }

        /// <summary>True once an overflying missile is above the target and within the fuze's reach of its centre.</summary>
        public static bool OverflyFuze(Vector3 position, Vector3 targetCenter, float targetTop, float fuzeRadius) =>
            position.Y > targetTop && new Vector2(position.X - targetCenter.X, position.Z - targetCenter.Z).Length() <= fuzeRadius;

        private static Vector3 Toward(Vector3 position, Vector3 point, Vector3 fallback)
        {
            Vector3 to = point - position;
            return to.LengthSquared() > 1e-8f ? Vector3.Normalize(to) : fallback;
        }
    }
}
