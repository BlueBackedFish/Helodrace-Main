using System;
using System.Collections.Generic;
using System.Numerics;
using Helodrace.Ballistics;

// Combat Extended phase 2 (Docs/CombatExtended_Integration.md §4.3): the pure pieces the CE armour-loop bridge uses.
internal static class CombatExtendedBridgeTests
{
    private static Action<bool, string> check;
    private static Action<double, double, double, string> near;

    public static void Run(Action<bool, string> checkFn, Action<double, double, double, string> nearFn)
    {
        check = checkFn;
        near = nearFn;
        LayupLimit();
        HeightPinnedHits();
        ShieldFace();
        PartialPenetrationShare();
        FragmentationSlowdown();
    }

    private static KineticMaterial Material(ArmorMaterialFamily family, float k, float erosion = 0f, float mushroom = 1f) =>
        new KineticMaterial("test-" + family, family, 1000f, new[] { k, k, k, k },
            new[] { erosion, erosion, erosion, erosion }, new[] { mushroom, mushroom, mushroom, mushroom }, 0f, 0.2f, 0.01f);

    private static void LayupLimit()
    {
        const float mass = 0.008f, diameter = 0.00782f;
        KineticMaterial fiber = Material(ArmorMaterialFamily.Fiber, 2000f);
        var one = new[] { new KineticLayer(fiber, 0.01f) };
        float v50 = KineticBulletModel.LimitVelocity(fiber, PenetratorClass.Soft,
            KineticBulletModel.LosArealDensity(fiber, 0.01f, 0f, 1f), mass, diameter);
        near(v50, KineticBulletModel.LayupLimitVelocity(one, PenetratorClass.Soft, mass, diameter), v50 * 1e-4,
            "One-layer layup limit is the layer's V50");
        var two = new[] { new KineticLayer(fiber, 0.01f), new KineticLayer(fiber, 0.01f) };
        near(v50 * Math.Sqrt(2), KineticBulletModel.LayupLimitVelocity(two, PenetratorClass.Soft, mass, diameter), v50 * 1e-4,
            "Lambert-Jonas layers add in squares");

        // An RHA layup is its own RHA equivalent; the rating is the inverse of the round's equivalent thickness.
        KineticMaterial rha = Material(ArmorMaterialFamily.Metal, 1680f);
        near(0.006, KineticBulletModel.LayupEquivalentThickness(new[] { new KineticLayer(rha, 0.006f) }, rha,
            PenetratorClass.Soft, mass, diameter), 1e-6, "RHA layup is its own RHA equivalent");
        check(KineticBulletModel.LayupEquivalentThickness(two, null, PenetratorClass.Soft, mass, diameter) == 0f,
            "No RHA material, no rating");
        check(KineticBulletModel.LayupLimitVelocity(Array.Empty<KineticLayer>(), PenetratorClass.Soft, mass, diameter) == 0f,
            "Empty layup has no limit");

        // A ceramic face erodes and flattens the core, so the backing costs more than behind a fibre face.
        KineticMaterial ceramic = Material(ArmorMaterialFamily.Ceramic, 2000f, 0.3f, 1.3f);
        float ceramicLimit = KineticBulletModel.LayupLimitVelocity(new[] { new KineticLayer(ceramic, 0.01f), new KineticLayer(fiber, 0.01f) },
            PenetratorClass.Soft, mass, diameter);
        check(ceramicLimit > v50 * Math.Sqrt(2) * 1.01, "Ceramic face raises the layup limit");

        // The deterministic limit agrees with the layer model without scatter.
        var layers = new[] { new KineticLayer(ceramic, 0.01f), new KineticLayer(fiber, 0.01f) };
        var rng = new BallisticRng(3);
        var above = PenetratorState.Projectile(PenetrationMechanism.KineticBullet, mass, new Vector3(0, 0, -ceramicLimit * 1.001f), 0f, diameter);
        var below = PenetratorState.Projectile(PenetrationMechanism.KineticBullet, mass, new Vector3(0, 0, -ceramicLimit * 0.999f), 0f, diameter);
        check(KineticBulletModel.ResolveLayup(above, PenetratorClass.Soft, layers, 0f, 1f, 9).Perforated, "Just above the layup limit perforates");
        check(!KineticBulletModel.ResolveLayup(below, PenetratorClass.Soft, layers, 0f, 1f, 9).Perforated, "Just below the layup limit stops");
    }

    private static void HeightPinnedHits()
    {
        var travels = new List<Vector3>
        {
            new Vector3(0, 0, -1),
            Vector3.Normalize(new Vector3(0.6f, -0.3f, -0.7f)),
            Vector3.Normalize(new Vector3(-1f, 0.2f, 0.1f)),
            Vector3.Normalize(new Vector3(0.1f, -0.9f, 0.2f))
        };
        float[] heights = { -0.95f, -0.4f, 0f, 0.5f, 0.92f };
        int pinned = 0;
        for (int t = 0; t < travels.Count; t++)
        {
            for (int h = 0; h < heights.Length; h++)
            {
                for (int i = 0; i < 40; i++)
                {
                    var rng = new BallisticRng((ulong)(t * 1000 + h * 100 + i + 1));
                    BodyHit hit = BodyHitGeometry.SampleAtHeight(BodyHitGeometry.Head, travels[t], heights[h], ref rng);
                    check(!float.IsNaN(hit.HeightFraction) && !float.IsNaN(hit.AzimuthDegrees), "Pinned hit is finite");
                    check(Vector3.Dot(hit.LocalNormal, travels[t]) <= 1e-4f, "Pinned hit faces the arriving round");
                    if (Math.Abs(hit.HeightFraction - heights[h]) < 1e-5f) pinned++;
                }
            }
        }
        // Every flat or rising beam reaches every height. The plunging beam only meets the upper head (h >= 0 here);
        // below that the known height is unreachable from its side and the hit is sampled freely.
        near(3 * 5 * 40 + 3 * 40, pinned, 0, "Pinned hits keep every reachable known height");

        // Flat fire at a level height spreads around the arriving half of the head.
        float minAz = 999f, maxAz = -999f;
        for (int i = 0; i < 400; i++)
        {
            var rng = new BallisticRng((ulong)(i + 7));
            BodyHit hit = BodyHitGeometry.SampleAtHeight(BodyHitGeometry.Head, new Vector3(0, 0, -1), 0.3f, ref rng);
            near(0.3, hit.HeightFraction, 1e-5, "Pinned height kept");
            minAz = Math.Min(minAz, hit.AzimuthDegrees);
            maxAz = Math.Max(maxAz, hit.AzimuthDegrees);
        }
        check(minAz < -80f && maxAz > 80f && minAz > -90.5f && maxAz < 90.5f, "Frontal shot covers the front half only");
    }

    private static void ShieldFace()
    {
        check(BallisticGeometry.ArrivesWithinFrontalArc(new Vector3(0, 0, -1), 90f), "Round from the front meets the face");
        check(!BallisticGeometry.ArrivesWithinFrontalArc(new Vector3(0, 0, 1), 90f), "Round from behind passes");
        Vector3 FromBearing(float degrees)
        {
            float r = degrees * BallisticGeometry.DegToRad;
            return -new Vector3(MathF.Sin(r), 0f, MathF.Cos(r));
        }
        check(BallisticGeometry.ArrivesWithinFrontalArc(FromBearing(40f), 90f), "40 deg off the face is inside a 90 deg arc");
        check(!BallisticGeometry.ArrivesWithinFrontalArc(FromBearing(-50f), 90f), "50 deg off the face is outside a 90 deg arc");
        check(BallisticGeometry.ArrivesWithinFrontalArc(Vector3.Normalize(FromBearing(10f) + new Vector3(0, -1.5f, 0)), 90f),
            "A plunging round keeps its bearing");
        check(!BallisticGeometry.ArrivesWithinFrontalArc(new Vector3(0, -1, 0), 90f), "A vertical round has no bearing");
    }

    /// <summary>CE's partial-penetration blunt (ArmorUtilityCE.GetDeflectDamageInfo, partialPen) blocked share.</summary>
    private static float CEPenMulti(float hitDamage, float hitPen, float remainingDamage, float remainingPen) =>
        (hitPen - remainingPen) * (hitDamage - remainingDamage) / hitDamage / hitPen;

    private static void PartialPenetrationShare()
    {
        // Hit: 20 damage, 10 mm. Helodrace layers took 6 damage and 4 mm; CE layers 2 damage and 1 mm.
        float dmg = 12f, pen = 5f;
        KineticBulletModel.ExcludeRemovedShare(20f, 10f, 6f, 4f, ref dmg, ref pen);
        near(18, dmg, 1e-5, "CE sees only its own blocked damage");
        near(9, pen, 1e-5, "CE sees only its own blocked penetration");
        near(1f * 2f / 20f / 10f, CEPenMulti(20f, 10f, dmg, pen), 1e-6, "Partial blunt from CE's share only");

        // Only Helodrace layers reduced the hit: no partial blunt from CE.
        dmg = 14f; pen = 6f;
        KineticBulletModel.ExcludeRemovedShare(20f, 10f, 6f, 4f, ref dmg, ref pen);
        near(0, CEPenMulti(20f, 10f, dmg, pen), 1e-6, "No CE partial blunt for Helodrace-only reduction");

        // Never above the hit itself (rounding), so CE's share is never negative.
        dmg = 15f; pen = 7f;
        KineticBulletModel.ExcludeRemovedShare(20f, 10f, 6f, 4f, ref dmg, ref pen);
        check(dmg == 20f && pen == 10f, "Remaining is capped at the hit's values");
        dmg = 12f; pen = 5f;
        KineticBulletModel.ExcludeRemovedShare(20f, 10f, 0f, 0f, ref dmg, ref pen);
        check(dmg == 12f && pen == 5f, "Nothing removed leaves CE's values");
    }
    // §26: a CE-judged layer slows a fragmenting round by the reference round's speed ratio at CE's penetration
    // before and after the layer (HelodraceCombatExtended.CEBulletFragmentation.SpeedRatio).
    private static void FragmentationSlowdown()
    {
        const float mass = 0.008f, diameter = 0.00782f;
        KineticMaterial rha = Material(ArmorMaterialFamily.Metal, 1680f);
        float Speed(float mm) => KineticBulletModel.SpeedForThickness(rha, PenetratorClass.Soft, mm * 0.001f, mass, diameter);
        float full = Speed(10.5f), half = Speed(5.25f), small = Speed(9.5f);
        check(full > half && half > 0f, "Less RHA penetration is a slower reference round");
        float ratio = half / full;
        check(ratio > 0.5f && ratio < 1f, "Halving penetration keeps more than half the speed (V50 grows faster than linear)");
        check(small / full > ratio && small / full < 1f, "A thin CE layer slows the round less than a thick one");
        near(1.0, Speed(10.5f) / full, 1e-6, "No penetration lost, no slowdown");
    }
}
