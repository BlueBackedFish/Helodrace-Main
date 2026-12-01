using System;
using System.Collections.Generic;
using Helodrace.Ballistics;

// Combat Extended phase 3 (Docs/CombatExtended_Integration.md §5.1): blast and fragment figures derived from a
// BlastWarheadExtension for an explosion system with explicit fragments, and shaped-charge jets through personal armour.
internal static class CombatExtendedWarheadTests
{
    private const float CeMetresPerCell = 5f;
    private static Action<bool, string> check;
    private static Action<double, double, double, string> near;

    public static void Run(Action<bool, string> checkFn, Action<double, double, double, string> nearFn)
    {
        check = checkFn;
        near = nearFn;
        BlastAnchors();
        BlastScaling();
        FragmentClasses();
        JetThroughPersonalArmour();
    }

    private static void BlastAnchors()
    {
        // M67-class hand grenade: 0.25 kg TNT equivalent. CE's own frag grenade: 56 damage, radius 1.5 cells.
        BlastWarheadEstimate grenade = BlastWarheadEstimator.Estimate(0.25f, 0.15f, 0.15f, CeMetresPerCell);
        near(1.5, grenade.RadiusCells, 0.15, "Hand grenade blast radius is CE's 1.5 cells");
        near(56, grenade.Damage, 1.0, "Hand grenade blast damage is CE's 56");
        near(1.0, grenade.FragmentSpeedFactor, 0.02, "Reference grenade fragments fly at the CE fragment speed");
        // 40 mm low-velocity HE (M381/M406 class): 0.042 kg. CE's 40x46 mm HE: 22 damage, radius 1.0.
        BlastWarheadEstimate grenade40 = BlastWarheadEstimator.Estimate(0.042f, 0.1f, 0.1f, CeMetresPerCell);
        check(grenade40.RadiusCells > 0.7f && grenade40.RadiusCells < 1.1f, "40 mm HE radius near CE's 1.0 cells: " + grenade40.RadiusCells);
        check(grenade40.Damage > 19f && grenade40.Damage < 26f, "40 mm HE damage near CE's 22: " + grenade40.Damage);

        // The radius is where the fit gives the threshold overpressure.
        float range = BlastWarheadEstimator.RangeForOverpressure(0.25f, BlastWarheadEstimator.RadiusOverpressureKPa);
        near(BlastWarheadEstimator.RadiusOverpressureKPa, BlastModel.IncidentOverpressureKPa(range, 0.25f, out _), 0.05,
            "Radius range inverts the overpressure fit");
        check(BlastWarheadEstimator.Estimate(0f, 1f, 1f, CeMetresPerCell).RadiusCells == 0f, "No charge, no blast");
        check(BlastWarheadEstimator.Estimate(1f, 1f, 1f, 0f).Damage == 0f, "No cell scale, no estimate");
    }

    private static void BlastScaling()
    {
        // Hopkinson-Cranz: 8x the charge doubles the radius; damage grows with the square root.
        BlastWarheadEstimate one = BlastWarheadEstimator.Estimate(0.5f, 0f, 1f, CeMetresPerCell);
        BlastWarheadEstimate eight = BlastWarheadEstimator.Estimate(4f, 0f, 1f, CeMetresPerCell);
        near(2.0 * one.RadiusCells, eight.RadiusCells, one.RadiusCells * 0.02, "Radius scales with the cube root of the charge");
        near(Math.Sqrt(8.0) * one.Damage, eight.Damage, 1e-3, "Damage scales with the square root of the charge");
        check(one.ExplicitFragments == 0 && one.PhysicalFragments == 0, "No case, no fragments");
        near(5.0, BlastWarheadEstimator.Estimate(0.5f, 0f, 1f, 1f).RadiusCells / one.RadiusCells, 1e-3, "Radius is in cells");
    }

    private static void FragmentClasses()
    {
        // Mott count of the case and the explicit share.
        BlastWarheadEstimate grenade = BlastWarheadEstimator.Estimate(0.25f, 0.15f, 0.15f, CeMetresPerCell);
        near(BlastModel.MottCount(0.15f, 0.00015f), grenade.PhysicalFragments, 0, "Physical fragments are the Mott count");
        check(grenade.ExplicitFragments == BlastWarheadEstimator.ExplicitFragmentCount(grenade.PhysicalFragments),
            "Explicit fragments are the classes summed");
        check(grenade.ExplicitFragments >= 30 && grenade.ExplicitFragments <= 50, "Grenade throws about CE's 40 fragments: " + grenade.ExplicitFragments);
        check(grenade.LargeFragments == 0 && grenade.SmallFragments > grenade.MediumFragments, "A fine grenade case is mostly small fragments");

        // A coarse case (large mu) throws heavier fragments; the count is capped for frame cost.
        BlastWarheadEstimate shell = BlastWarheadEstimator.Estimate(7f, 35f, 6f, CeMetresPerCell);
        check(shell.ExplicitFragments == BlastWarheadEstimator.MaxExplicitFragments, "Large shells are capped at " + BlastWarheadEstimator.MaxExplicitFragments);
        check(shell.LargeFragments > 0 && shell.MediumFragments > 0, "A coarse case throws medium and large fragments");
        check(BlastWarheadEstimator.ExplicitFragmentCount(1) == 1 && BlastWarheadEstimator.ExplicitFragmentCount(0) == 0,
            "Any case throws at least one explicit fragment");

        // Gurney speed: a heavy case slows its fragments; the factor stays within its clamp.
        BlastWarheadEstimate heavy = BlastWarheadEstimator.Estimate(0.1f, 2f, 1f, CeMetresPerCell);
        BlastWarheadEstimate light = BlastWarheadEstimator.Estimate(2f, 0.1f, 1f, CeMetresPerCell);
        check(heavy.FragmentSpeedMs < grenade.FragmentSpeedMs && light.FragmentSpeedMs > grenade.FragmentSpeedMs, "Case-to-charge ratio sets fragment speed");
        check(heavy.FragmentSpeedFactor >= BlastWarheadEstimator.MinFragmentSpeedFactor
            && light.FragmentSpeedFactor <= BlastWarheadEstimator.MaxFragmentSpeedFactor, "Fragment speed factor is clamped");
    }

    private static void JetThroughPersonalArmour()
    {
        // A ceramic/UHMWPE plate as a jet sees it: line-of-sight thickness x density ratio x jet efficiency.
        var ceramic = new VehicleArmorMaterial(new KineticMaterial("b4c", ArmorMaterialFamily.Ceramic, 2520f,
            new[] { 2000f, 2000f, 2000f, 2000f }, new[] { 0.3f, 0.3f, 0.3f, 0.3f }, new[] { 1.3f, 1.3f, 1.3f, 1.3f }, 0f, 0.2f, 0.01f),
            2000f, 1f, false, 1.5f);
        var fibre = new VehicleArmorMaterial(new KineticMaterial("uhmwpe", ArmorMaterialFamily.Fiber, 970f,
            new[] { 2600f, 2600f, 2600f, 2600f }, null, null, 0f, 0.2f, 0.01f), 100f, 1f, false, 0.5f);
        var plate = new List<VehicleArmorLayer> { new VehicleArmorLayer(ceramic, 0.0065f), new VehicleArmorLayer(fibre, 0.0075f) };
        var warhead = new ShapedChargeWarhead { PenetrationRhaM = 0.076f, Scatter = 0f };
        var result = new JetResult();
        ShapedChargeModel.Resolve(warhead, warhead.PenetrationRhaM, plate, 0f, 1, result);
        float spent = ceramic.RhaEquivalentVsJet(0.0065f) + fibre.RhaEquivalentVsJet(0.0075f);
        check(result.Perforated, "A 76 mm jet perforates a personal armour plate");
        near(0.076 - spent, result.PotentialOutRhaM, 1e-6, "The plate spends its jet RHA equivalent");
        check(ShapedChargeModel.DamageFactor(result) > 0.95f, "The wound after a plate is nearly the full jet wound");
        // Each layup is resolved on the potential the previous one left (shield, then plate).
        var second = new JetResult();
        ShapedChargeModel.Resolve(warhead, result.PotentialOutRhaM, plate, 0f, 1, second);
        near(0.076 - 2 * spent, second.PotentialOutRhaM, 1e-6, "Successive layups spend the jet in turn");
        // A spent jet is stopped by the next layer.
        var weak = new JetResult();
        ShapedChargeModel.Resolve(warhead, spent * 0.5f, plate, 0f, 1, weak);
        check(!weak.Perforated && ShapedChargeModel.DamageFactor(weak) == 0f, "A jet with less potential than the plate stops in it");
    }
}
