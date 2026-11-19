using System;
using System.Collections.Generic;
using Helodrace.Ballistics;

// Virtual fragment field (Docs/Virtual_Fragments.md): the per-target analytic model against explicit fragment rays.
internal static class FragmentFieldTests
{
    private static Action<bool, string> check;

    public static void Run(Action<bool, string> checkFn, Action<double, double, double, string> nearFn)
    {
        check = checkFn;
        ReachBands();
        SingleTargetMatchesRays();
        IsotropicMatchesRays();
        NearTargetShadowsFarTarget();
        BinomialSampler();
    }

    private static FragmentBurstSpec Spec() => new FragmentBurstSpec
    {
        Count = 400, Radius = 12f, MinimumRangeFactor = 0.5f, LongRangeFraction = 0.2f, LongRangeRadius = 18f,
        LongRangeMinimumFactor = 0.7f, MaxElevationDegrees = 25f
    };

    private static void ReachBands()
    {
        var spec = Spec();
        check(Math.Abs(FragmentFieldModel.ReachFraction(spec, 1f) - 1f) < 1e-6, "everything reaches inside the minimum range");
        check(FragmentFieldModel.ReachFraction(spec, 19f) == 0f, "nothing reaches past the long band");
        float previous = 1f;
        for (float d = 0f; d < 19f; d += 0.25f)
        {
            float r = FragmentFieldModel.ReachFraction(spec, d);
            check(r <= previous + 1e-6f, "reach falls with distance");
            previous = r;
        }
    }

    /// <summary>Explicit fragment: azimuth, elevation, reach; returns the index of the first target its ray enters, or -1.</summary>
    private static int Fly(FragmentBurstSpec spec, IReadOnlyList<FragmentTarget> targets, Random random)
    {
        float azimuth = (float)random.NextDouble() * 360f;
        float elevation;
        if (spec.Isotropic)
        {
            // Uniform on the sphere: z = sin(elevation) uniform in [-1, 1]; downward fragments go into the ground.
            float z = (float)random.NextDouble() * 2f - 1f;
            if (z < 0f) return -1;
            elevation = MathF.Asin(z) * 180f / MathF.PI;
        }
        else
        {
            elevation = (float)random.NextDouble() * spec.MaxElevationDegrees;
        }
        bool longBand = random.NextDouble() < spec.LongRangeFraction;
        float low = longBand ? spec.LongRangeRadius * spec.LongRangeMinimumFactor : spec.Radius * spec.MinimumRangeFactor;
        float high = longBand ? Math.Max(spec.Radius, spec.LongRangeRadius) : spec.Radius;
        float reach = low + (float)random.NextDouble() * (high - low);
        float slope = MathF.Tan(elevation * MathF.PI / 180f);
        int best = -1;
        float bestEntry = float.MaxValue;
        for (int i = 0; i < targets.Count; i++)
        {
            FragmentTarget t = targets[i];
            float delta = FragmentFieldModel.DeltaAngle(t.Bearing, azimuth) * MathF.PI / 180f;
            float side = t.Distance * MathF.Sin(delta);
            if (MathF.Abs(side) > t.HalfWidth || MathF.Cos(delta) <= 0f) continue;
            float entry = t.Distance * MathF.Cos(delta) - MathF.Sqrt(t.HalfWidth * t.HalfWidth - side * side);
            entry = MathF.Max(0f, entry);
            if (entry > reach || entry * slope > t.Height) continue;
            if (entry < bestEntry)
            {
                bestEntry = entry;
                best = i;
            }
        }

        return best;
    }

    private static float[] Simulate(FragmentBurstSpec spec, IReadOnlyList<FragmentTarget> targets, int fragments, int seed)
    {
        var random = new Random(seed);
        float[] hits = new float[targets.Count];
        for (int i = 0; i < fragments; i++)
        {
            int hit = Fly(spec, targets, random);
            if (hit >= 0) hits[hit]++;
        }

        for (int i = 0; i < hits.Length; i++) hits[i] /= fragments;
        return hits;
    }

    private static void SingleTargetMatchesRays()
    {
        var spec = Spec();
        foreach (float distance in new[] { 1.5f, 3f, 6f, 10f, 14f })
        {
            var targets = new[] { new FragmentTarget { Distance = distance, Bearing = 40f, HalfWidth = 0.3f, Height = 1f } };
            float analytic = FragmentFieldModel.HitProbabilities(spec, targets)[0];
            float rays = Simulate(spec, targets, 400000, 11 + (int)distance)[0];
            float tolerance = Math.Max(0.0006f, rays * 0.15f);
            check(Math.Abs(analytic - rays) <= tolerance,
                $"fragment share at {distance} cells: model {analytic:F5}, rays {rays:F5}");
        }
    }

    private static void IsotropicMatchesRays()
    {
        var spec = Spec();
        spec.Isotropic = true;
        foreach (float distance in new[] { 1.5f, 3f, 6f, 10f })
        {
            var targets = new[] { new FragmentTarget { Distance = distance, Bearing = 200f, HalfWidth = 0.3f, Height = 1f } };
            float analytic = FragmentFieldModel.HitProbabilities(spec, targets)[0];
            float rays = Simulate(spec, targets, 600000, 41 + (int)distance)[0];
            check(Math.Abs(analytic - rays) <= Math.Max(0.0004f, rays * 0.15f), $"isotropic share at {distance} cells: model {analytic:F5}, rays {rays:F5}");
        }
    }

    private static void NearTargetShadowsFarTarget()
    {
        var spec = Spec();
        var targets = new[]
        {
            new FragmentTarget { Distance = 3f, Bearing = 0f, HalfWidth = 0.3f, Height = 1f },
            new FragmentTarget { Distance = 6f, Bearing = 6f, HalfWidth = 0.3f, Height = 1f }, // partly behind the first
            new FragmentTarget { Distance = 6f, Bearing = 90f, HalfWidth = 0.3f, Height = 1f },
        };
        float[] analytic = FragmentFieldModel.HitProbabilities(spec, targets);
        float[] rays = Simulate(spec, targets, 600000, 29);
        for (int i = 0; i < targets.Length; i++)
        {
            float tolerance = Math.Max(0.0006f, rays[i] * 0.2f);
            check(Math.Abs(analytic[i] - rays[i]) <= tolerance, $"shadowed target {i}: model {analytic[i]:F5}, rays {rays[i]:F5}");
        }

        check(analytic[1] < analytic[2] * 0.6f, "a pawn behind another takes far fewer fragments than one in the open");
    }

    private static void BinomialSampler()
    {
        var random = new Random(5);
        foreach ((int n, float p) in new[] { (400, 0.03f), (60, 0.2f), (500, 0.2f), (300, 0.0005f) })
        {
            const int draws = 20000;
            double sum = 0, sumSquares = 0;
            for (int i = 0; i < draws; i++)
            {
                int k = FragmentFieldModel.SampleHits(n, p, () => (float)random.NextDouble());
                check(k >= 0 && k <= n, "sample within 0..n");
                sum += k;
                sumSquares += (double)k * k;
            }

            double mean = sum / draws, variance = sumSquares / draws - mean * mean;
            double expected = n * p, expectedVariance = n * p * (1 - p);
            check(Math.Abs(mean - expected) <= Math.Max(0.02, expected * 0.03), $"binomial mean n={n} p={p}: {mean:F3} vs {expected:F3}");
            check(Math.Abs(variance - expectedVariance) <= Math.Max(0.03, expectedVariance * 0.1), $"binomial variance n={n} p={p}: {variance:F3} vs {expectedVariance:F3}");
        }
    }
}
