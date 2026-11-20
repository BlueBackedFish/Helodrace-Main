using System;
using System.Numerics;
using Helodrace.Ballistics;

// Simple drone handling (Docs/Drone_Flight.md): eased turns, hover, fixed-wing arcs and off-map turns.
internal static class DroneFlightTests
{
    private static Action<bool, string> check;
    private static Action<double, double, double, string> near;

    public static void Run(Action<bool, string> checkFn, Action<double, double, double, string> nearFn)
    {
        check = checkFn;
        near = nearFn;
        Headings();
        TurnRateIsBoundedAndEased();
        RotaryHoversAtPoint();
        RotaryTurnsTightBehind();
        FixedWingNeverStops();
        FixedWingExtendsBeforeTurningOntoClosePoint();
        FixedWingOrbitHoldsRadius();
        OffMapTurnComesBack();
        SwitchbladeAttackRunNearEdge();
        AirLaunchedHellfireHits();
        Mq1ApproachCapturesCenterline();
        LoiterEntersAlongTangent();
    }

    // A new loiter point far away: the aircraft flies the tangent line in, rolls into the circle and holds it.
    private static void LoiterEntersAlongTangent()
    {
        foreach ((DroneFlightProfile profile, float radius) in new[] { (FixedWing(), 9f), (Mq1Profile(), 40f) })
        {
            float minimumTurn = profile.TurnRadius(profile.CruiseSpeed);
            check(radius >= minimumTurn, $"orbit radius {radius} is no tighter than the turn radius {minimumTurn:F1}");
            foreach (float startHeading in new[] { 0f, 90f, 200f })
            {
                Vector2 center = new Vector2(0f, 0f);
                var s = new DroneFlightState { Position = new Vector2(radius * 4f, radius * 3f), Heading = startHeading, Speed = profile.CruiseSpeed };
                int sign = DroneFlightModel.EntrySign(s, center, radius);
                float straightLine = Vector2.Distance(s.Position, center) - radius;
                int arrive = -1;
                float minimum = float.MaxValue, maximum = 0f;
                for (int t = 0; t < 20000; t++)
                {
                    DroneFlightModel.Step(profile, ref s, DroneFlightModel.LoiterHeading(s, center, radius, sign), profile.CruiseSpeed);
                    float d = Vector2.Distance(s.Position, center);
                    if (arrive < 0 && d <= radius * 1.1f) arrive = t;
                    if (arrive >= 0 && t > arrive + 2000)
                    {
                        minimum = MathF.Min(minimum, d);
                        maximum = MathF.Max(maximum, d);
                    }
                }

                check(arrive >= 0, $"loiter entry reaches the circle (radius {radius}, heading {startHeading})");
                // Straight-ish entry: no more than the line plus a half turn of the tightest circle and some slack.
                float travelled = arrive * profile.CruiseSpeed;
                check(travelled <= straightLine + MathF.PI * minimumTurn + radius,
                    $"loiter entry flies the tangent, not a spiral: {travelled:F0} vs line {straightLine:F0}");
                check(minimum > radius * 0.8f && maximum < radius * 1.2f, $"loiter holds radius {radius}: {minimum:F1}..{maximum:F1}");
            }
        }
    }

    private static DroneFlightProfile Mq1Profile() => new DroneFlightProfile
    {
        CruiseSpeed = 20f / 60f, MaxSpeed = 0.4f, MinSpeed = 0.27f, Acceleration = 0.006f, Deceleration = 0.006f,
        MaxTurnDegreesPerTick = 20f / 60f / 30f * 180f / MathF.PI, TurnRateChangePerTick = 0.08f, HeadingGain = 0.12f
    };

    // Same figures and sequence as PredatorUav: return by extended-centreline capture, final approach, touchdown so
    // the rollout stops on the parking spot. Many start points and headings, all round the spot.
    private static void Mq1ApproachCapturesCenterline()
    {
        var profile = Mq1Profile();
        const float turn = 30f, approach = 3f * turn, deceleration = 0.01f;
        Vector2 pad = new Vector2(60f, 60f);
        foreach (float runway in new[] { 0f, 90f, 225f })
        {
            Vector2 dir = DroneFlightModel.Direction(runway);
            for (int start = 0; start < 8; start++)
            {
                foreach (float startHeading in new[] { 0f, 135f, 270f })
                {
                    Vector2 position = pad + DroneFlightModel.Direction(start * 45f) * 80f;
                    var s = new DroneFlightState { Position = position, Heading = startHeading, Speed = profile.CruiseSpeed };
                    bool landing = false, touched = false, outbound = false;
                    float stopAlong = float.NaN, touchHeadingError = 0f;
                    for (int t = 0; t < 20000 && !touched; t++)
                    {
                        Vector2 toPad = pad - s.Position;
                        float along = Vector2.Dot(toPad, dir);
                        if (!landing)
                        {
                            if (along < approach * 0.6f) outbound = true;
                            else if (along >= approach + 2f * turn) outbound = false;
                            float desired;
                            if (outbound)
                            {
                                desired = DroneFlightModel.HeadingToward(profile, s, pad - dir * (approach + 3f * turn));
                            }
                            else
                            {
                                Vector2 right = new Vector2(dir.Y, -dir.X);
                                float cross = Vector2.Dot(s.Position - pad, right);
                                desired = runway - Math.Clamp(cross * 2.5f, -45f, 45f);
                            }

                            DroneFlightModel.Step(profile, ref s, desired, profile.CruiseSpeed);
                            toPad = pad - s.Position;
                            along = Vector2.Dot(toPad, dir);
                            float offLine = (toPad - dir * along).Length();
                            landing = !outbound && along >= approach * 0.6f && offLine < 3f && along <= approach + 10f
                                && MathF.Abs(DroneFlightModel.DeltaAngle(s.Heading, runway)) < 10f;
                        }
                        else
                        {
                            Vector2 aim = pad - dir * MathF.Max(0f, along - 6f);
                            DroneFlightModel.Step(profile, ref s, DroneFlightModel.HeadingOf(aim - s.Position), profile.MinSpeed);
                            along = Vector2.Dot(pad - s.Position, dir);
                            if (along <= s.Speed * s.Speed / (2f * deceleration))
                            {
                                touched = true;
                                touchHeadingError = MathF.Abs(DroneFlightModel.DeltaAngle(s.Heading, runway));
                                // Rollout straight along the runway.
                                float v = s.Speed;
                                Vector2 p = s.Position;
                                while (v > 0f) { v = MathF.Max(0f, v - deceleration); p += dir * v; }
                                stopAlong = Vector2.Dot(pad - p, dir);
                                check(Vector2.Distance(p, pad) < 1.5f, $"MQ-1 parks on the spot (runway {runway}, start {start}, heading {startHeading}): {Vector2.Distance(p, pad):F2} off");
                            }
                        }
                    }

                    check(touched, $"MQ-1 lands (runway {runway}, start {start}, heading {startHeading})");
                    check(touchHeadingError < 35f, $"MQ-1 touches down lined up: {touchHeadingError:F1} degrees off");
                }
            }
        }
    }

    // MQ-1 Hellfire (HD_AGM114K/L_Proj): air-launched at the MQ-1's speed, the motor burns 2.5 s (150 ticks) and
    // boosts all the way to 100 cells per second; it dives onto the target (same figures as the defs).
    internal const float HellfireLoadG = 45f;
    internal const float HellfireResponseTicks = 3f;

    internal static MissileAirframe HellfireAirframe() => new MissileAirframe
    {
        PoweredSpeed = 100f / 60f, LaunchSpeed = 20f / 60f, IgnitionDelayTicks = 2, BoostTicks = 150, ThrustTicks = 150,
        DragPerCell = 0.0015f, MaxLoadG = HellfireLoadG, AutopilotLagTicks = 2, LinearBoost = true
    };

    private static void AirLaunchedHellfireHits()
    {
        var airframe = HellfireAirframe();
        var settings = new MissileProfileSettings { Profile = MissileAttackProfile.Dive, LoftHeight = 6f, DiveDegrees = 40f };

        // Speed: starts at the carrier's, climbs through the whole burn, reaches the maximum at burnout, then coasts down.
        MissileState level = MissileFlightModel.Launch(airframe, new Vector3(0f, 50f, 0f), Vector3.UnitZ, 20f / 60f);
        float previous = level.Speed;
        for (int t = 0; t < airframe.MotorEndTick; t++)
        {
            MissileFlightModel.Step(airframe, ref level, Vector3.Zero); // zero command: the fins hold it level
            if (t > airframe.IgnitionDelayTicks) check(level.Speed >= previous - 1e-5f, "Hellfire speeds up through the burn");
            if (t == 100) check(level.Speed < airframe.PoweredSpeed * 0.85f, $"Hellfire accelerates gradually: {level.Speed:F3} at 100 ticks");
            previous = level.Speed;
        }
        check(level.Speed >= airframe.PoweredSpeed * 0.95f && level.Speed <= airframe.PoweredSpeed * 1.02f,
            $"Hellfire reaches 100 cells/s at burnout: {level.Speed * 60f:F1}");
        float atBurnout = level.Speed;
        for (int t = 0; t < 60; t++) MissileFlightModel.Step(airframe, ref level, Vector3.Zero); // zero command: the fins hold it level
        check(level.Speed < atBurnout, "Hellfire coasts slower after burnout");

        foreach (float range in new[] { 15f, 20f, 32f, 45f, 60f })
        {
            foreach (float offAxis in new[] { 0f, 50f, 75f })
            {
                float a = offAxis * MathF.PI / 180f;
                Vector3 aim = new Vector3(MathF.Sin(a) * range, 0.3f, MathF.Cos(a) * range);
                Vector3 flat = Vector3.Normalize(new Vector3(aim.X, 0f, aim.Z));
                float elevation = -15f * MathF.PI / 180f;
                MissileState s = MissileFlightModel.Launch(airframe, new Vector3(0f, 6f, 0f),
                    flat * MathF.Cos(elevation) + Vector3.UnitY * MathF.Sin(elevation), 20f / 60f);
                bool diving = false, hit = false;
                for (int i = 0; i < 600 && !hit && s.Position.Y > 0f; i++)
                {
                    Vector3 desired = MissileAttackGeometry.DesiredDirection(settings, s.Position, aim, 0.6f, ref diving,
                        MissileFlightModel.TurnRadius(airframe, s.Speed), MissileFlightModel.ReactionDistance(airframe, s.Speed, HellfireResponseTicks));
                    Vector3? command = desired == Vector3.Zero ? null : MissileFlightModel.SteerToward(s, desired, HellfireResponseTicks);
                    Vector3 before = s.Position;
                    MissileFlightModel.Step(airframe, ref s, command);
                    Vector3 segment = s.Position - before;
                    float t = segment.LengthSquared() < 1e-8f ? 0f : Math.Clamp(Vector3.Dot(aim - before, segment) / segment.LengthSquared(), 0f, 1f);
                    hit = Vector3.Distance(aim, before + segment * t) <= 0.6f;
                }
                check(hit, $"air-launched Hellfire hits at range {range} and {offAxis} degrees off the nose");
            }
        }
    }

    // Same figures and sequence as SwitchbladeDrone: loiter at the edge, turn onto a target behind, dive, impact.
    private static void SwitchbladeAttackRunNearEdge()
    {
        const float cruise = 0.384f;
        var profile = new DroneFlightProfile
        {
            CruiseSpeed = cruise, MaxSpeed = cruise * 1.8f, MinSpeed = cruise * 0.8f, Acceleration = 0.012f, Deceleration = 0.01f,
            MaxTurnDegreesPerTick = 5.2f, TurnRateChangePerTick = 0.6f, HeadingGain = 0.15f
        };
        Vector2 map = new Vector2(120f, 120f);
        float margin = DroneFlightModel.OffMapMargin(profile);
        Vector2 center = new Vector2(115f, 60f);
        var s = new DroneFlightState { Position = new Vector2(100f, 60f), Heading = 90f, Speed = cruise };
        int sign = DroneFlightModel.OrbitSign(s, center);
        bool leftWhileLoitering = false;
        for (int i = 0; i < 600; i++)
        {
            float heading = DroneFlightModel.KeepNearMap(s.Position, map, margin, DroneFlightModel.OrbitHeading(s, center, 8f, sign));
            DroneFlightModel.Step(profile, ref s, heading, cruise);
            if (!DroneFlightModel.IsInside(s.Position, map)) leftWhileLoitering = true;
        }
        check(leftWhileLoitering, "an edge loiter circle passes off the map");

        Vector2 target = new Vector2(112f, 64f);
        bool diving = false, impact = false;
        float diveStart = 0f;
        var trace = new System.Text.StringBuilder();
        for (int i = 0; i < 1500 && !impact; i++)
        {
            if (i % 25 == 0) trace.Append($" [{i} {s.Position.X:F1},{s.Position.Y:F1} h{s.Heading:F0} v{s.Speed:F2} d{diving}]");
            Vector2 previous = s.Position;
            float heading = DroneFlightModel.HeadingToward(profile, s, target);
            heading = DroneFlightModel.KeepNearMap(s.Position, map, margin, heading);
            DroneFlightModel.Step(profile, ref s, heading, diving ? profile.MaxSpeed : cruise);
            check(s.Position.X <= map.X + margin + 1f, "attack run stays within the off-map margin");
            Vector2 segment = s.Position - previous;
            float t = segment.LengthSquared() < 1e-6f ? 0f : Math.Clamp(Vector2.Dot(target - previous, segment) / segment.LengthSquared(), 0f, 1f);
            if (diving && Vector2.Distance(target, previous + segment * t) <= 0.65f) impact = true;
            Vector2 offset = target - s.Position;
            if (!diving && DroneFlightModel.IsInside(s.Position, map)
                && MathF.Abs(DroneFlightModel.DeltaAngle(s.Heading, DroneFlightModel.HeadingOf(offset))) < 4f)
            {
                diving = true;
                diveStart = offset.Length();
            }
            else if (diving && offset.Length() > diveStart + 2f)
            {
                diving = false;
            }
        }
        check(impact, "Switchblade turns onto a target near the edge and impacts" + trace);
    }

    private static DroneFlightProfile Rotary() => new DroneFlightProfile
    {
        CruiseSpeed = 0.32f, MaxSpeed = 0.42f, MinSpeed = 0f, Acceleration = 0.012f, Deceleration = 0.02f,
        MaxTurnDegreesPerTick = 9f, TurnRateChangePerTick = 1.5f, HeadingGain = 0.25f, TurningSlowdown = 0.85f
    };

    private static DroneFlightProfile FixedWing() => new DroneFlightProfile
    {
        CruiseSpeed = 0.38f, MaxSpeed = 0.7f, MinSpeed = 0.3f, Acceleration = 0.01f, Deceleration = 0.01f,
        MaxTurnDegreesPerTick = 2.7f, TurnRateChangePerTick = 0.35f, HeadingGain = 0.15f
    };

    private static void Headings()
    {
        near(0, DroneFlightModel.HeadingOf(new Vector2(0f, 1f)), 1e-4, "north is 0");
        near(90, DroneFlightModel.HeadingOf(new Vector2(1f, 0f)), 1e-4, "east is 90 (clockwise)");
        near(-10, DroneFlightModel.DeltaAngle(5f, 355f), 1e-4, "shortest turn wraps");
        Vector2 east = DroneFlightModel.Direction(90f);
        near(1, east.X, 1e-5, "direction east");
    }

    private static void TurnRateIsBoundedAndEased()
    {
        var profile = Rotary();
        var s = new DroneFlightState { Position = Vector2.Zero, Heading = 0f, Speed = 0f };
        float previousRate = 0f;
        bool overshoot = false;
        for (int i = 0; i < 120; i++)
        {
            float before = s.Heading;
            DroneFlightModel.Step(profile, ref s, 120f, 0f);
            float change = DroneFlightModel.DeltaAngle(before, s.Heading);
            check(MathF.Abs(change) <= profile.MaxTurnDegreesPerTick + 1e-4f, "turn limited per tick");
            check(MathF.Abs(change - previousRate) <= profile.TurnRateChangePerTick + 1e-3f || MathF.Abs(change) <= MathF.Abs(previousRate), "turn rate rolls in");
            if (DroneFlightModel.DeltaAngle(s.Heading, 120f) < -0.5f) overshoot = true;
            previousRate = change;
        }
        check(!overshoot, "eased heading does not overshoot");
        near(120, s.Heading, 0.05, "heading settles on target");
    }

    private static void RotaryHoversAtPoint()
    {
        var profile = Rotary();
        var s = new DroneFlightState { Position = Vector2.Zero, Heading = 0f };
        Vector2 target = new Vector2(10f, 20f);
        for (int i = 0; i < 400; i++)
        {
            float distance = Vector2.Distance(s.Position, target);
            float speed = MathF.Min(profile.CruiseSpeed, DroneFlightModel.StoppingSpeed(profile, distance - 0.1f));
            DroneFlightModel.Step(profile, ref s, DroneFlightModel.HeadingToward(profile, s, target), speed);
        }
        check(Vector2.Distance(s.Position, target) < 0.6f, "rotary drone arrives: " + Vector2.Distance(s.Position, target));
        check(s.Speed < 0.02f, "rotary drone hovers at the point");
    }

    private static void RotaryTurnsTightBehind()
    {
        var profile = Rotary();
        var s = new DroneFlightState { Position = Vector2.Zero, Heading = 0f, Speed = profile.CruiseSpeed };
        Vector2 target = new Vector2(0f, -3f);
        float farthest = 0f;
        for (int i = 0; i < 200 && Vector2.Distance(s.Position, target) > 0.5f; i++)
        {
            DroneFlightModel.Step(profile, ref s, DroneFlightModel.HeadingToward(profile, s, target), profile.CruiseSpeed);
            farthest = MathF.Max(farthest, s.Position.Y);
        }
        check(Vector2.Distance(s.Position, target) <= 0.5f, "rotary drone reaches a point behind it");
        check(farthest < 2.5f, "rotary drone turns tight: overran by " + farthest);
    }

    private static void FixedWingNeverStops()
    {
        var profile = FixedWing();
        var s = new DroneFlightState { Position = Vector2.Zero, Heading = 0f, Speed = profile.CruiseSpeed };
        for (int i = 0; i < 300; i++)
        {
            DroneFlightModel.Step(profile, ref s, 200f, 0f);
            check(s.Speed >= profile.MinSpeed - 1e-5f, "fixed wing keeps flying");
        }
    }

    private static void FixedWingExtendsBeforeTurningOntoClosePoint()
    {
        var profile = FixedWing();
        float radius = profile.TurnRadius(profile.CruiseSpeed);
        var s = new DroneFlightState { Position = Vector2.Zero, Heading = 0f, Speed = profile.CruiseSpeed };
        Vector2 target = new Vector2(radius * 0.8f, 0f); // abeam, inside the right-hand turn circle
        bool reached = false;
        for (int i = 0; i < 1200 && !reached; i++)
        {
            DroneFlightModel.Step(profile, ref s, DroneFlightModel.HeadingToward(profile, s, target), profile.CruiseSpeed);
            reached = Vector2.Distance(s.Position, target) < 0.8f;
        }
        check(reached, "fixed wing extends and comes round onto a point inside its turn circle");
    }

    private static void FixedWingOrbitHoldsRadius()
    {
        var profile = FixedWing();
        Vector2 center = new Vector2(50f, 50f);
        float radius = 9f;
        var s = new DroneFlightState { Position = new Vector2(40f, 30f), Heading = 45f, Speed = profile.CruiseSpeed };
        int sign = DroneFlightModel.OrbitSign(s, center);
        float minimum = float.MaxValue, maximum = 0f;
        for (int i = 0; i < 900; i++)
        {
            DroneFlightModel.Step(profile, ref s, DroneFlightModel.OrbitHeading(s, center, radius, sign), profile.CruiseSpeed);
            if (i < 400) continue;
            float d = Vector2.Distance(s.Position, center);
            minimum = MathF.Min(minimum, d);
            maximum = MathF.Max(maximum, d);
        }
        check(minimum > radius - 2.5f && maximum < radius + 2.5f, "orbit settles near its radius: " + minimum + ".." + maximum);
    }

    private static void OffMapTurnComesBack()
    {
        var profile = FixedWing();
        Vector2 map = new Vector2(100f, 100f);
        float margin = DroneFlightModel.OffMapMargin(profile);
        // Heading out over the north edge with the target just behind it.
        var s = new DroneFlightState { Position = new Vector2(50f, 97f), Heading = 0f, Speed = profile.CruiseSpeed };
        Vector2 target = new Vector2(50f, 92f);
        bool left = false, back = false, reached = false;
        float farthest = 0f;
        for (int i = 0; i < 2000 && !reached; i++)
        {
            float heading = DroneFlightModel.HeadingToward(profile, s, target);
            heading = DroneFlightModel.KeepNearMap(s.Position, map, margin, heading);
            DroneFlightModel.Step(profile, ref s, heading, profile.CruiseSpeed);
            check(float.IsFinite(s.Position.X) && float.IsFinite(s.Position.Y), "finite position");
            bool inside = DroneFlightModel.IsInside(s.Position, map);
            if (!inside) left = true;
            if (left && inside) back = true;
            farthest = MathF.Max(farthest, s.Position.Y - map.Y);
            reached = Vector2.Distance(s.Position, target) < 0.8f;
        }
        check(left, "wide turn leaves the map");
        check(back && reached, "drone comes back in and reaches the target");
        check(farthest <= margin + 1f, "drone stays within the off-map margin: " + farthest + " > " + margin);
    }
}
