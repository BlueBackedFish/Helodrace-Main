using System;
using System.Numerics;
using Helodrace.Ballistics;

// Guided missile airframe and attack profiles (Docs/Guided_Missile_Flight.md).
internal static class MissileFlightTests
{
    private static Action<bool, string> check;

    public static void Run(Action<bool, string> checkFn, Action<double, double, double, string> nearFn)
    {
        check = checkFn;
        UnguidedFallsForward();
        HeldFlightStaysUp();
        LoadLimitBoundsTurn();
        SlowMissileLosesAuthority();
        HardTurnBleedsSpeed();
        LagDelaysResponse();
        DirectProfileHitsSide();
        DiveProfileHitsRoof();
        OverflyProfilePassesAbove();
        ImpulseTurnsWithoutSpeed();
        JavelinTopAttackScale();
        JavelinShortRange();
        SideThrusterKineticMissile();
    }

    // HD_FGM148_Proj: top-attack peak 150 m at 10 m per cell is a 15-cell loft.
    private static void JavelinTopAttackScale()
    {
        var airframe = new MissileAirframe
        {
            PoweredSpeed = 0.5f, LaunchSpeed = 0.2f, IgnitionDelayTicks = 8, BoostTicks = 14, ThrustTicks = 300, MaxLoadG = 12f
        };
        var settings = new MissileProfileSettings { Profile = MissileAttackProfile.Dive, LoftHeight = 15f, DiveDegrees = 60f };
        foreach (float range in new[] { 12f, 25f, 45f, 79f })
        {
            var target = new Vector3(0f, 1f, range);
            float peak = 0f;
            var (s, diving) = Fly(settings, target, 1.8f, 18f, m =>
            {
                peak = MathF.Max(peak, m.Position.Y);
                return new Vector2(m.Position.X - target.X, m.Position.Z - target.Z).Length() < 0.6f && m.Position.Y <= 1.8f;
            }, airframe);
            bool hit = new Vector2(s.Position.X - target.X, s.Position.Z - target.Z).Length() < 0.6f && s.Position.Y <= 1.8f;
            check(hit && diving, "Javelin dives onto a target at " + range + " cells: " + s.Position);
            check(MissileFlightModel.DescentDegrees(s.Velocity) >= 30f,
                "Javelin strikes the roof at " + range + " cells: " + MissileFlightModel.DescentDegrees(s.Velocity));
            check(peak <= 15.6f, "Javelin does not climb above 150 m (15 cells) at " + range + " cells: " + peak);
            if (range >= 45f) check(peak >= 13.5f, "Javelin reaches about 150 m on a long shot at " + range + " cells: " + peak);
        }
    }

    // HD_FGM148_Proj as defined: poweredSpeed 0.4 cells/tick (the projectile speed of 50 cells/s made it 0.83 and too fast to pull over), boosted from 0.2 after an 8 tick
    // ignition delay. Targets 10-20 cells out must still be reached from above (2026-12-02 in-game review, M).
    // HDA_LOSATMissile_Projectile (Lobos Arsenal): side thrusters are controlSpeed 0 and no lag.
    private static void SideThrusterKineticMissile()
    {
        var airframe = new MissileAirframe
        {
            PoweredSpeed = 1.6f, LaunchSpeed = 0.8f, IgnitionDelayTicks = 0, BoostTicks = 15, ThrustTicks = 105, LinearBoost = true,
            InducedDrag = 0.05f, MaxLoadG = 40f, ControlSpeed = 0f, AutopilotLagTicks = 1,
        };
        var settings = new MissileProfileSettings { Profile = MissileAttackProfile.Direct, CruiseHeight = 1f, TerminalRange = 10f };
        check(MissileFlightModel.MaxLateral(airframe, 0.1f) == MissileFlightModel.MaxLateral(airframe, 1.6f), "Thrusters steer as hard at low speed as at full speed");
        // Standing at the shortest and longest range, and crossing at 0.12 cells/tick at three ranges.
        foreach (var (range, cross) in new[] { (15f, 0f), (140f, 0f), (20f, 0.12f), (70f, 0.12f), (135f, 0.12f) })
        {
            MissileState s = MissileFlightModel.Launch(airframe, new Vector3(0f, 1.2f, 0f), Vector3.UnitZ);
            bool diving = false;
            float miss = float.MaxValue, turn = 0f;
            for (int i = 0; i < 200 && s.Position.Z < range + 2f && s.Position.Y > 0f; i++)
            {
                float ahead = MathF.Max(0f, range - s.Position.Z) / s.Speed;
                var aim = new Vector3(cross * (s.Ticks + ahead), 1f, range);
                Vector3 desired = MissileAttackGeometry.DesiredDirection(settings, s.Position, aim, 1.8f, ref diving);
                Vector3 before = s.Velocity, from = s.Position;
                MissileFlightModel.Step(airframe, ref s, MissileFlightModel.SteerToward(s, desired, 2f));
                if (from.Z < range) turn = MathF.Max(turn, MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(before), Vector3.Normalize(s.Velocity)), -1f, 1f)) * 180f / MathF.PI);
                if (from.Z < range && s.Position.Z >= range)
                {
                    Vector3 at = Vector3.Lerp(from, s.Position, (range - from.Z) / (s.Position.Z - from.Z));
                    miss = new Vector2(at.X - cross * s.Ticks, at.Y - 1f).Length();
                    check(s.Speed > airframe.PoweredSpeed * (range < 25f ? 0.85f : 0.97f), "It strikes at " + range + " cells with speed " + s.Speed);
                    check(s.MotorBurning(airframe), "Its motor still burns at " + range + " cells, tick " + s.Ticks);
                }
            }
            check(miss < 0.3f, "The thruster-steered missile meets a target at " + range + " cells moving " + cross + ": miss " + miss);
            check(turn < 12f, "It turns smoothly, at most " + turn + " degrees in one tick");
        }
    }

    private static void JavelinShortRange()
    {
        var airframe = new MissileAirframe
        {
            PoweredSpeed = 0.4f, LaunchSpeed = 0.2f, IgnitionDelayTicks = 8, BoostTicks = 14, ThrustTicks = 300, MaxLoadG = 12f
        };
        var settings = new MissileProfileSettings { Profile = MissileAttackProfile.Dive, LoftHeight = 15f, DiveDegrees = 60f };
        foreach (float range in new[] { 10f, 12f, 15f, 20f, 30f, 45f })
        {
            var target = new Vector3(0f, 1f, range);
            float peak = 0f, closest = float.MaxValue;
            var (s, diving) = Fly(settings, target, 1.8f, 18f, m =>
            {
                peak = MathF.Max(peak, m.Position.Y);
                closest = MathF.Min(closest, new Vector2(m.Position.X - target.X, m.Position.Z - target.Z).Length());
                return new Vector2(m.Position.X - target.X, m.Position.Z - target.Z).Length() < 0.6f && m.Position.Y <= 1.8f;
            }, airframe);
            bool hit = new Vector2(s.Position.X - target.X, s.Position.Z - target.Z).Length() < 0.6f && s.Position.Y <= 1.8f;
            check(hit, "Javelin as defined reaches a target at " + range + " cells: " + s.Position);
        }
    }

    private static MissileAirframe Tow() => new MissileAirframe { PoweredSpeed = 0.75f, MaxLoadG = 8f };

    // A slower, harder-turning airframe: a fast low-g missile cannot pull a steep dive from a loft this low.
    private static MissileAirframe Lofted() => new MissileAirframe { PoweredSpeed = 0.5f, LaunchSpeed = 0.25f, MaxLoadG = 12f, ThrustTicks = 300 };

    private static Vector3 Flat(Vector3 v) => new Vector3(v.X, 0f, v.Z);

    private static void UnguidedFallsForward()
    {
        var airframe = Tow();
        MissileState s = MissileFlightModel.Launch(airframe, new Vector3(0f, 1f, 0f), Vector3.UnitZ);
        for (int i = 0; i < 30; i++) MissileFlightModel.Step(airframe, ref s, Vector3.Zero);
        MissileState free = s;
        int ticks = 0;
        float lastDescent = MissileFlightModel.DescentDegrees(free.Velocity);
        bool steepening = true;
        while (free.Position.Y > 0f && ticks < 600)
        {
            MissileFlightModel.Step(airframe, ref free, null);
            float descent = MissileFlightModel.DescentDegrees(free.Velocity);
            if (descent < lastDescent - 1e-4f) steepening = false;
            lastDescent = descent;
            ticks++;
        }
        check(free.Position.Y <= 0f && ticks < 600, "An unsteered missile comes down: " + ticks + " ticks");
        check(free.Position.Z - s.Position.Z > 5f, "It keeps flying forward while it falls: " + (free.Position.Z - s.Position.Z));
        check(steepening && lastDescent > 2f, "Its path curves down rather than stopping dead: final descent " + lastDescent);
        check(MathF.Abs(free.Position.X) < 1e-3f, "Without commands it holds its heading");
    }

    private static void HeldFlightStaysUp()
    {
        var airframe = Tow();
        MissileState s = MissileFlightModel.Launch(airframe, new Vector3(0f, 1f, 0f), Vector3.UnitZ);
        for (int i = 0; i < 90; i++) MissileFlightModel.Step(airframe, ref s, MissileFlightModel.SteerToward(s, Vector3.UnitZ, 6f));
        check(MathF.Abs(s.Position.Y - 1f) < 0.2f, "A guided missile holds its height against gravity: " + s.Position.Y);
        check(MathF.Abs(s.Speed - airframe.PoweredSpeed) < 0.05f, "The motor holds powered speed: " + s.Speed);
    }

    private static void LoadLimitBoundsTurn()
    {
        var airframe = Tow();
        MissileState s = new MissileState { Position = new Vector3(0f, 1f, 0f), Velocity = Vector3.UnitZ * 0.75f, Ticks = 20 };
        float limit = MissileFlightModel.MaxLateral(airframe, 0.75f);
        float maxRate = 0f;
        for (int i = 0; i < 40; i++)
        {
            float before = MissileFlightModel.HeadingDegrees(s.Velocity);
            MissileFlightModel.Step(airframe, ref s, MissileFlightModel.SteerToward(s, Vector3.UnitX, 1f));
            float rate = MathF.Abs(MissileFlightModel.HeadingDegrees(s.Velocity) - before);
            if (rate < 180f) maxRate = MathF.Max(maxRate, rate);
        }
        float allowed = limit / 0.7f * MissileFlightModel.RadToDeg * 1.05f;
        check(maxRate <= allowed, "A full-deflection command cannot turn faster than the load limit: " + maxRate + " vs " + allowed);
        check(maxRate > 1f, "It still turns hard: " + maxRate);
    }

    private static void SlowMissileLosesAuthority()
    {
        var airframe = Tow();
        check(MissileFlightModel.MaxLateral(airframe, 0.2f) < MissileFlightModel.MaxLateral(airframe, 0.45f) * 0.3f,
            "Below control speed the fins lose authority with dynamic pressure");
        check(MissileFlightModel.MaxLateral(airframe, 0.9f) == MissileFlightModel.MaxLateral(airframe, 0.45f),
            "Above control speed the load limit is the structural one");
    }

    private static void HardTurnBleedsSpeed()
    {
        var airframe = Tow();
        var straight = new MissileState { Position = new Vector3(0f, 1f, 0f), Velocity = Vector3.UnitZ * 0.75f, Ticks = 200 };
        MissileState turning = straight;
        for (int i = 0; i < 30; i++)
        {
            MissileFlightModel.Step(airframe, ref straight, MissileFlightModel.SteerToward(straight, Flat(straight.Velocity), 6f));
            Vector3 side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, turning.Velocity));
            MissileFlightModel.Step(airframe, ref turning, MissileFlightModel.SteerToward(turning, turning.Velocity + side * 10f, 1f));
        }
        check(turning.Speed < straight.Speed - 0.02f, "Turning at the load limit costs speed (induced drag): " + turning.Speed + " vs " + straight.Speed);
    }

    private static void LagDelaysResponse()
    {
        var airframe = Tow();
        var s = new MissileState { Position = new Vector3(0f, 1f, 0f), Velocity = Vector3.UnitZ * 0.75f, Ticks = 20 };
        MissileFlightModel.Step(airframe, ref s, MissileFlightModel.SteerToward(s, Vector3.UnitX, 1f));
        float firstTick = s.Lateral.Length();
        for (int i = 0; i < 10; i++) MissileFlightModel.Step(airframe, ref s, MissileFlightModel.SteerToward(s, Vector3.UnitX, 1f));
        check(firstTick < s.Lateral.Length() * 0.5f, "The fins build up their load over the autopilot lag: " + firstTick + " then " + s.Lateral.Length());
    }

    private static (MissileState state, bool diving) Fly(MissileProfileSettings settings, Vector3 target, float top, float elevation, Func<MissileState, bool> stop,
        MissileAirframe airframe = null)
    {
        airframe ??= Tow();
        Vector3 launch = Vector3.Normalize(Vector3.UnitZ + Vector3.UnitY * MathF.Tan(elevation * MathF.PI / 180f));
        MissileState s = MissileFlightModel.Launch(airframe, new Vector3(0f, 0.6f, 0f), launch);
        bool diving = false;
        for (int i = 0; i < 1000 && !stop(s) && s.Position.Y > 0f; i++)
        {
            Vector3 desired = MissileAttackGeometry.DesiredDirection(settings, s.Position, target, top, ref diving,
                MissileFlightModel.TurnRadius(airframe, s.Speed), MissileFlightModel.ReactionDistance(airframe, s.Speed, 6f));
            MissileFlightModel.Step(airframe, ref s, MissileFlightModel.SteerToward(s, desired, 6f));
        }
        return (s, diving);
    }

    private static void DirectProfileHitsSide()
    {
        var settings = new MissileProfileSettings { Profile = MissileAttackProfile.Direct, CruiseHeight = 1f, TerminalRange = 6f };
        var target = new Vector3(0.3f, 0.5f, 40f);
        var (s, _) = Fly(settings, target, 0.9f, 0f, m => m.Position.Z >= target.Z);
        check(MathF.Abs(s.Position.Y - 0.5f) < 0.35f && MathF.Abs(s.Position.X - 0.3f) < 0.4f,
            "A direct-attack missile arrives at the target's aim point: " + s.Position);
        check(MissileFlightModel.DescentDegrees(s.Velocity) < 20f, "It arrives nearly level, on the side: " + MissileFlightModel.DescentDegrees(s.Velocity));
    }

    private static void DiveProfileHitsRoof()
    {
        var settings = new MissileProfileSettings { Profile = MissileAttackProfile.Dive, LoftHeight = 10f, DiveDegrees = 60f };
        var target = new Vector3(0f, 1f, 45f);
        float peak = 0f;
        var (s, diving) = Fly(settings, target, 1.8f, 15f, m =>
        {
            peak = MathF.Max(peak, m.Position.Y);
            return new Vector2(m.Position.X - target.X, m.Position.Z - target.Z).Length() < 0.6f && m.Position.Y <= 1.8f;
        }, Lofted());
        check(peak > 8f, "A dive-attack missile climbs to its loft height first: peak " + peak);
        check(diving, "It begins its dive");
        check(new Vector2(s.Position.X - target.X, s.Position.Z - target.Z).Length() < 0.6f && s.Position.Y <= 1.8f,
            "It comes down on the target: " + s.Position);
        check(MissileFlightModel.DescentDegrees(s.Velocity) >= 30f, "It strikes steeply onto the roof: " + MissileFlightModel.DescentDegrees(s.Velocity));
    }

    private static void OverflyProfilePassesAbove()
    {
        var settings = new MissileProfileSettings { Profile = MissileAttackProfile.Overfly, OverflyHeight = 1f };
        var target = new Vector3(0f, 1f, 40f);
        bool fuzed = false;
        float lowest = float.MaxValue;
        Fly(settings, target, 1.8f, 0f, m =>
        {
            if (m.Position.Z > 30f) lowest = MathF.Min(lowest, m.Position.Y);
            fuzed |= MissileAttackGeometry.OverflyFuze(m.Position, target, 1.8f, 0.7f);
            return fuzed || m.Position.Z > 45f;
        });
        check(fuzed, "An overflying missile triggers its downward fuze over the target");
        check(lowest > 1.8f, "It stays above the target's top on the way in: lowest " + lowest);
        check(!MissileAttackGeometry.OverflyFuze(new Vector3(2f, 3f, 40f), target, 1.8f, 0.7f), "The fuze does not fire beside the target");
        check(!MissileAttackGeometry.OverflyFuze(new Vector3(0f, 1.2f, 40f), target, 1.8f, 0.7f), "The fuze does not fire below the target's top");
    }

    private static void ImpulseTurnsWithoutSpeed()
    {
        var s = new MissileState { Velocity = Vector3.UnitZ * 0.5f };
        MissileFlightModel.Impulse(ref s, Vector3.UnitX * 10f, 0.5f * MathF.Sin(7f * MathF.PI / 180f));
        float turned = MissileFlightModel.HeadingDegrees(s.Velocity);
        check(MathF.Abs(s.Speed - 0.5f) < 1e-5f, "A steering pulse turns the missile without adding speed");
        check(turned > 6.5f && turned < 7.5f, "A pulse turns it by at most its strength: " + turned);
    }
}
