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
        // Hit probability: r_b^2 / F^2 inside the footprint, tapering to zero past its edge.
        float centre = ClusterWarheadModel.HitProbability(0f, 33f, 1.6f);
        Check(Math.Abs(centre - 1.6f * 1.6f / (33f * 33f)) < 1e-5f, $"inside the footprint p = r_b^2/F^2 ({centre:E3})");
        Check(Math.Abs(ClusterWarheadModel.HitProbability(20f, 33f, 1.6f) - centre) < 1e-5f, "p is flat inside the footprint");
        float edge = ClusterWarheadModel.HitProbability(33f, 33f, 1.6f);
        Check(edge > centre * 0.4f && edge < centre * 0.6f, $"about half at the footprint edge ({edge / centre:F2})");
        Check(ClusterWarheadModel.HitProbability(34.7f, 33f, 1.6f) == 0f, "zero beyond F + r_b");

        // Monte Carlo check of the lens formula at the edge.
        var mc = new Random(3);
        int near = 0, trials = 400000;
        for (int i = 0; i < trials; i++)
        {
            var q = ClusterWarheadModel.ScatterPoint(10f, (float)mc.NextDouble(), (float)mc.NextDouble());
            float dx = q.X - 10.5f, dy = q.Y;
            if (dx * dx + dy * dy <= 4f) near++;
        }
        float lens = ClusterWarheadModel.HitProbability(10.5f, 10f, 2f);
        Check(Math.Abs(near / (float)trials - lens) < 0.002f, $"edge lens matches sampling ({lens:F4} vs {near / (float)trials:F4})");

        // Virtual count: real minus drawn minus duds.
        Check(ClusterWarheadModel.VirtualCount(950, 40, 19) == 891, "MGM-140A leaves 891 virtual bomblets");
        Check(ClusterWarheadModel.VirtualCount(10, 40, 0) == 0, "virtual count never negative");

        // Poisson draws keep their mean, small and large.
        var rng = new Random(11);
        foreach (float lambda in new[] { 0.3f, 2.1f, 45f })
        {
            long sum = 0;
            for (int i = 0; i < 20000; i++) sum += ClusterWarheadModel.SamplePoisson(lambda, () => (float)rng.NextDouble());
            float m = sum / 20000f;
            Check(Math.Abs(m - lambda) < Math.Max(0.05f, lambda * 0.03f), $"Poisson mean {lambda} ({m:F3})");
        }
        Check(ClusterWarheadModel.SamplePoisson(0f, () => 0.5f) == 0, "no hits at zero rate");

        // Dud spread: the share of the footprint one drawn bomblet stands for.
        Check(Math.Abs(ClusterWarheadModel.DudSpread(33f, 40) - 33f / MathF.Sqrt(40f)) < 1e-4f, "dud spread F/sqrt(V)");

        // Duds: 2% of 950 has mean 19; seeded runs stay near it.
        var random = new Random(7);
        int total = 0;
        for (int i = 0; i < 400; i++) total += ClusterWarheadModel.CountDuds(950, 0.02f, () => (float)random.NextDouble());
        float mean = total / 400f;
        Check(mean > 18f && mean < 20f, $"2% dud mean over 950 bomblets ({mean:F2})");
        Check(ClusterWarheadModel.CountDuds(950, 0f, () => 0f) == 0, "no duds at 0%");
        Check(ClusterWarheadModel.CountDuds(10, 1f, () => 0.5f) == 10, "all duds at 100%");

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
