using System;
using Helodrace.Ballistics;

internal static class Program
{
    private static int failures;

    private static void Check(bool condition, string message)
    {
        Console.WriteLine((condition ? "PASS: " : "FAIL: ") + message);
        if (!condition) failures++;
    }

    private static void Main()
    {
        // Per-bomblet fragment fields (Docs/Cluster_Munitions_and_White_Phosphorus.md): every bomblet of the load
        // bursts, so a standing man inside the pattern is reached by the fragments of the bomblets around him.
        // Expected strikes = bomblets per cell x integral of the per-burst hit chance over the plane.
        // M30A2 alternative warhead: one airburst of tungsten pellets over the M30 footprint, about as hard on a
        // standing man as the M30's bomblets (4.5 pellets of 8 -> 36, against about 38).
        // M30A2: about 182,000 tungsten pellets bursting about 9 m up. On a man (0.5 m² side-on) that is about 7 pellets at
        // 30 m and 3.4 at 45 m (1 cell = 3.1 m); the virtual field is matched there, not by pellet count, because a
        // pawn presents far more area in cells than a man does in metres.
        var m30a2 = new FragmentBurstSpec { Count = 20000, Radius = 24f, MinimumRangeFactor = 0.1f, LongRangeFraction = 0.2f,
            LongRangeRadius = 34f, LongRangeMinimumFactor = 0.7f, MaxElevationDegrees = 60f, Isotropic = true };
        float at30 = FragmentFieldModel.HitProbability(m30a2, new FragmentTarget { Distance = 9.7f, HalfWidth = 0.3f, Height = 1f }) * m30a2.Count;
        float at45 = FragmentFieldModel.HitProbability(m30a2, new FragmentTarget { Distance = 14.5f, HalfWidth = 0.3f, Height = 1f }) * m30a2.Count;
        Check(at30 > 5f && at30 < 10f && at45 > 2f && at45 < 5f,
            $"M30A2: pellets on a standing man at 30 m and 45 m near the 182,000-pellet warhead's 7 and 3.4 ({at30:F1}, {at45:F1})");

        var random = new Random(7);
        // Scatter stays inside the disc and fills it uniformly (half the points inside r/sqrt2).
        int inside = 0, inner = 0;
        for (int i = 0; i < 20000; i++)
        {
            var p = ClusterWarheadModel.ScatterPoint(10f, (float)random.NextDouble(), (float)random.NextDouble());
            if (p.Length() <= 10.0001f) inside++;
            if (p.Length() <= 10f / MathF.Sqrt(2f)) inner++;
        }
        Check(inside == 20000, "scatter stays inside the footprint");
        Check(Math.Abs(inner / 20000f - 0.5f) < 0.02f, $"scatter is area-uniform ({inner / 20000f:F3})");

        // White phosphorus wedges land in the ring.
        bool ring = true;
        for (int i = 0; i < 5000; i++)
        {
            float r = ClusterWarheadModel.RingPoint(2f, 6f, (float)random.NextDouble(), (float)random.NextDouble()).Length();
            ring &= r >= 1.999f && r <= 6.001f;
        }
        Check(ring, "white-phosphorus fragments land between the inner and outer radius");

        Console.WriteLine(failures == 0 ? "COMPLETE" : $"FAILED {failures}");
        Environment.Exit(failures == 0 ? 0 : 1);
    }
}
