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
        // MGM-140A: 950 M74 over a 16-cell footprint, 64 representatives.
        ClusterWarheadPlan a = ClusterWarheadModel.Plan(950, 64, 16f, 1.2f, 16);
        Check(a.Representatives == 64, "MGM-140A keeps 64 representatives");
        Check(Math.Abs(a.RepresentativeOverlap - 1.6f) < 0.01f, $"MGM-140A overlap capped at 1.6 ({a.RepresentativeOverlap:F2})");
        Check(a.RepresentativeRadius > 2.4f && a.RepresentativeRadius < 2.7f, $"MGM-140A representative radius {a.RepresentativeRadius:F2}");
        Check(a.RepresentativeDamage == 48, $"MGM-140A damage capped at 3 bomblets ({a.RepresentativeDamage})");

        // A sparse pattern keeps the real multiplicity and single-bomblet damage.
        ClusterWarheadPlan sparse = ClusterWarheadModel.Plan(20, 20, 20f, 1f, 10);
        Check(sparse.RepresentativeOverlap < 0.06f && sparse.RepresentativeDamage == 10, "sparse pattern is not inflated");
        Check(Math.Abs(sparse.RepresentativeRadius - 1f) < 0.01f, "representative never smaller than one bomblet");

        // Fewer real bomblets than representatives flies only the real ones.
        Check(ClusterWarheadModel.Plan(5, 30, 4f, 1f, 10).Representatives == 5, "representatives capped by real count");

        // Damage conservation below the cap: representatives deliver the expected point damage.
        ClusterWarheadPlan b = ClusterWarheadModel.Plan(300, 32, 11f, 1.2f, 16, 1.6f, 10f);
        float delivered = b.RepresentativeOverlap * b.RepresentativeDamage;
        float expected = b.PointMultiplicity * 16f;
        Check(Math.Abs(delivered - expected) / expected < 0.03f, $"uncapped damage conserves point damage ({delivered:F1} vs {expected:F1})");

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
