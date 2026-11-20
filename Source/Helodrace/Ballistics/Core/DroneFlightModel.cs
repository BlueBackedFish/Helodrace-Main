using System;
using System.Numerics;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// Handling of a simple drone (Docs/Drone_Flight.md) in map units: cells and ticks, X east, Y north on the map
    /// plane, heading in degrees with 0 = north and clockwise positive (Rot4.AsAngle). No physics: a turn-rate limit
    /// with eased heading and eased speed. Every figure is a game value chosen for readable flight on a map [game].
    /// </summary>
    public sealed class DroneFlightProfile
    {
        /// <summary>Normal transit speed, cells/tick.</summary>
        public float CruiseSpeed = 0.3f;
        /// <summary>Highest speed (dash or terminal dive), cells/tick.</summary>
        public float MaxSpeed = 0.45f;
        /// <summary>Lowest speed. Zero for a rotary-wing drone that can hover; above zero for a fixed wing.</summary>
        public float MinSpeed;
        /// <summary>Speed gained per tick, cells/tick^2.</summary>
        public float Acceleration = 0.01f;
        /// <summary>Speed lost per tick, cells/tick^2.</summary>
        public float Deceleration = 0.015f;
        /// <summary>Largest heading change per tick, degrees.</summary>
        public float MaxTurnDegreesPerTick = 6f;
        /// <summary>How quickly the turn rate itself changes, degrees/tick per tick; rolls into and out of a turn.</summary>
        public float TurnRateChangePerTick = 1f;
        /// <summary>Share of the heading error commanded as turn rate each tick, so the heading eases onto its target.</summary>
        public float HeadingGain = 0.2f;
        /// <summary>Rotary wing: share of the speed given up while the heading error is 90 degrees or more.</summary>
        public float TurningSlowdown;

        public bool FixedWing => MinSpeed > 0f;

        /// <summary>Radius of the tightest turn at this speed, cells.</summary>
        public float TurnRadius(float speed) => speed / (MaxTurnDegreesPerTick * DroneFlightModel.DegToRad);
    }

    public struct DroneFlightState
    {
        public Vector2 Position;
        public float Heading;
        public float Speed;
        /// <summary>Heading change applied last tick, degrees (clockwise positive).</summary>
        public float TurnRate;
        /// <summary>Heading wanted last tick; its change per tick is fed forward so a moving bearing is followed without lag.</summary>
        public float LastDesiredHeading;
        public bool HasDesiredHeading;

        public Vector2 Forward => DroneFlightModel.Direction(Heading);
    }

    public static class DroneFlightModel
    {
        public const float DegToRad = MathF.PI / 180f;
        public const float RadToDeg = 180f / MathF.PI;

        public static Vector2 Direction(float heading)
        {
            float radians = heading * DegToRad;
            return new Vector2(MathF.Sin(radians), MathF.Cos(radians));
        }

        public static float HeadingOf(Vector2 direction) =>
            direction.LengthSquared() < 1e-8f ? 0f : NormalizeHeading(MathF.Atan2(direction.X, direction.Y) * RadToDeg);

        public static float NormalizeHeading(float heading)
        {
            heading %= 360f;
            return heading < 0f ? heading + 360f : heading;
        }

        /// <summary>Signed smallest turn from <paramref name="from"/> to <paramref name="to"/>, -180..180 degrees.</summary>
        public static float DeltaAngle(float from, float to)
        {
            float delta = (to - from) % 360f;
            if (delta > 180f) delta -= 360f;
            else if (delta <= -180f) delta += 360f;
            return delta;
        }

        /// <summary>
        /// Heading that brings the drone onto a point. A fixed wing whose point lies inside its own tightest turn
        /// circle cannot turn onto it; it holds its heading and extends until the point falls outside that circle,
        /// then comes round. A rotary wing slows in the turn instead, so it always turns straight at the point.
        /// </summary>
        public static float HeadingToward(DroneFlightProfile profile, in DroneFlightState state, Vector2 point)
        {
            Vector2 offset = point - state.Position;
            if (offset.LengthSquared() < 1e-6f) return state.Heading;
            float bearing = HeadingOf(offset);
            if (!profile.FixedWing) return bearing;

            float delta = DeltaAngle(state.Heading, bearing);
            float radius = profile.TurnRadius(MathF.Max(state.Speed, profile.MinSpeed));
            Vector2 forward = state.Forward;
            Vector2 right = new Vector2(forward.Y, -forward.X);
            Vector2 center = state.Position + right * (delta >= 0f ? radius : -radius);
            return Vector2.Distance(center, point) < radius * 0.97f ? state.Heading : bearing;
        }

        /// <summary>Heading that holds a circle of <paramref name="radius"/> round <paramref name="center"/>.</summary>
        public static float OrbitHeading(in DroneFlightState state, Vector2 center, float radius, int sign)
        {
            Vector2 radial = state.Position - center;
            float distance = radial.Length();
            if (distance < 1e-3f) return state.Heading;
            Vector2 outward = radial / distance;
            Vector2 tangent = new Vector2(-outward.Y, outward.X) * sign;
            float correction = Math.Clamp((distance - radius) / MathF.Max(radius, 0.5f), -0.85f, 0.85f);
            return HeadingOf(tangent - outward * correction);
        }

        /// <summary>
        /// Heading for loitering round a point the way an aircraft does: from outside the circle it flies straight
        /// along the tangent line that joins the circle in its orbit direction (so it rolls into a steady turn as it
        /// arrives), and on or inside the circle it holds it with <see cref="OrbitHeading"/>. Sign +1 circles
        /// counter-clockwise (keeps the centre on its left), -1 clockwise. Continuous where the two meet.
        /// </summary>
        public static float LoiterHeading(in DroneFlightState state, Vector2 center, float radius, int sign)
        {
            Vector2 toCenter = center - state.Position;
            float distance = toCenter.Length();
            if (distance <= radius || distance < 1e-3f) return OrbitHeading(state, center, radius, sign);
            float offset = MathF.Asin(Math.Clamp(radius / distance, 0f, 1f)) * RadToDeg;
            return NormalizeHeading(HeadingOf(toCenter) + offset * sign);
        }

        /// <summary>
        /// Orbit direction for a new loiter point: the side whose tangent entry needs the smaller turn from the current
        /// heading; on or inside the circle, the side that continues the current heading.
        /// </summary>
        public static int EntrySign(in DroneFlightState state, Vector2 center, float radius)
        {
            Vector2 toCenter = center - state.Position;
            float distance = toCenter.Length();
            if (distance <= radius * 1.05f) return OrbitSign(state, center);
            float bearing = HeadingOf(toCenter);
            float offset = MathF.Asin(Math.Clamp(radius / distance, 0f, 1f)) * RadToDeg;
            float left = MathF.Abs(DeltaAngle(state.Heading, bearing + offset));
            float right = MathF.Abs(DeltaAngle(state.Heading, bearing - offset));
            return left <= right ? 1 : -1;
        }

        /// <summary>
        /// Bank for drawing a fixed wing: the share of its turn limit it is using, -1 (full left) to 1 (full right).
        /// The sprite's span is drawn cos(bank angle) wide so a turning aircraft looks rolled.
        /// </summary>
        public static float BankShare(DroneFlightProfile profile, float turnRate) =>
            Math.Clamp(turnRate / MathF.Max(1e-4f, profile.MaxTurnDegreesPerTick), -1f, 1f);

        /// <summary>Span scale of a banked top-down sprite at <paramref name="maxBankDegrees"/> full bank.</summary>
        public static float BankSpanScale(float bankShare, float maxBankDegrees = 45f) =>
            MathF.Cos(MathF.Abs(bankShare) * maxBankDegrees * DegToRad);

        /// <summary>Orbit direction that continues the current heading, for <see cref="OrbitHeading"/>.</summary>
        public static int OrbitSign(in DroneFlightState state, Vector2 center)
        {
            Vector2 radial = state.Position - center;
            if (radial.LengthSquared() < 1e-6f) return 1;
            Vector2 outward = Vector2.Normalize(radial);
            return Vector2.Dot(state.Forward, new Vector2(-outward.Y, outward.X)) >= 0f ? 1 : -1;
        }

        /// <summary>Largest speed from which the drone can still stop within <paramref name="distance"/>.</summary>
        public static float StoppingSpeed(DroneFlightProfile profile, float distance) =>
            MathF.Sqrt(2f * profile.Deceleration * MathF.Max(0f, distance));

        /// <summary>
        /// One tick: the turn rate eases toward a share of the heading error plus the change of the wanted heading
        /// since last tick (capped by the turn limit and rolled in at the turn-rate change), the speed eases toward
        /// the wanted speed, then the drone moves along its heading. The fed-forward change lets a drone follow a
        /// bearing that swings as it flies (an orbit, a pursuit) instead of trailing it and circling.
        /// </summary>
        public static void Step(DroneFlightProfile profile, ref DroneFlightState state, float desiredHeading, float desiredSpeed)
        {
            float error = DeltaAngle(state.Heading, desiredHeading);
            float maxTurn = profile.MaxTurnDegreesPerTick;
            float feedForward = 0f;
            if (state.HasDesiredHeading)
            {
                float swing = DeltaAngle(state.LastDesiredHeading, desiredHeading);
                if (MathF.Abs(swing) <= maxTurn * 2f) feedForward = swing;
            }
            state.LastDesiredHeading = desiredHeading;
            state.HasDesiredHeading = true;

            float commanded = Math.Clamp(error * profile.HeadingGain + feedForward, -maxTurn, maxTurn);
            state.TurnRate = MoveTowards(state.TurnRate, commanded, profile.TurnRateChangePerTick);
            float landing = error + feedForward;
            if (MathF.Sign(state.TurnRate) == MathF.Sign(landing) && MathF.Abs(state.TurnRate) > MathF.Abs(landing))
            {
                state.TurnRate = landing;
            }
            state.Heading = NormalizeHeading(state.Heading + state.TurnRate);

            float wanted = desiredSpeed;
            if (profile.TurningSlowdown > 0f)
            {
                float remaining = MathF.Abs(DeltaAngle(state.Heading, desiredHeading));
                wanted *= 1f - profile.TurningSlowdown * Math.Clamp(remaining / 90f, 0f, 1f);
            }
            wanted = Math.Clamp(wanted, profile.MinSpeed, profile.MaxSpeed);
            state.Speed = MoveTowards(state.Speed, wanted, wanted > state.Speed ? profile.Acceleration : profile.Deceleration);
            state.Position += Direction(state.Heading) * state.Speed;
        }

        public static bool IsInside(Vector2 position, Vector2 mapSize) =>
            position.X >= 0f && position.Y >= 0f && position.X < mapSize.X && position.Y < mapSize.Y;

        /// <summary>
        /// A drone may leave the map to finish a wide turn. Within <paramref name="margin"/> cells of the edge it
        /// keeps its own heading; further out it heads for the map centre, so it always comes back in.
        /// </summary>
        public static float KeepNearMap(Vector2 position, Vector2 mapSize, float margin, float desiredHeading)
        {
            bool near = position.X >= -margin && position.Y >= -margin
                && position.X <= mapSize.X + margin && position.Y <= mapSize.Y + margin;
            return near ? desiredHeading : HeadingOf(mapSize * 0.5f - position);
        }

        /// <summary>Margin a drone may fly beyond the map edge: its turn diameter plus a few cells.</summary>
        public static float OffMapMargin(DroneFlightProfile profile) =>
            2f * profile.TurnRadius(MathF.Max(profile.CruiseSpeed, profile.MinSpeed)) + 4f;

        private static float MoveTowards(float current, float target, float maxDelta) =>
            MathF.Abs(target - current) <= maxDelta ? target : current + MathF.Sign(target - current) * maxDelta;
    }
}
