using System;

namespace Helodrace.Ballistics
{
    /// <summary>
    /// Blast and fragment figures an explosion system with explicit fragment projectiles needs, estimated from a
    /// warhead's TNT equivalent, case mass and Mott parameter (design doc 5.3, 5.4). The physics is BlastModel's
    /// (Kingery-Bulmash overpressure, Gurney speed, Mott distribution); the mapping onto game figures is anchored to a
    /// hand grenade and is a game value throughout. [game]
    /// </summary>
    public readonly struct BlastWarheadEstimate
    {
        /// <summary>Radius at which incident overpressure falls to <see cref="BlastWarheadEstimator.RadiusOverpressureKPa"/>, cells.</summary>
        public readonly float RadiusCells;
        /// <summary>Blast damage at the burst point, game units.</summary>
        public readonly float Damage;
        /// <summary>Mott fragment count of the whole case.</summary>
        public readonly int PhysicalFragments;
        /// <summary>Explicit fragments to fly, by mass class (small &lt; 7.7 g &lt; medium &lt; 32 g &lt; large).</summary>
        public readonly int SmallFragments;
        public readonly int MediumFragments;
        public readonly int LargeFragments;
        /// <summary>Gurney initial speed of the case fragments, m/s.</summary>
        public readonly float FragmentSpeedMs;
        /// <summary>Fragment speed relative to the reference hand grenade.</summary>
        public readonly float FragmentSpeedFactor;

        public BlastWarheadEstimate(float radiusCells, float damage, int physicalFragments, int small, int medium, int large,
            float fragmentSpeedMs, float fragmentSpeedFactor)
        {
            RadiusCells = radiusCells;
            Damage = damage;
            PhysicalFragments = physicalFragments;
            SmallFragments = small;
            MediumFragments = medium;
            LargeFragments = large;
            FragmentSpeedMs = fragmentSpeedMs;
            FragmentSpeedFactor = fragmentSpeedFactor;
        }

        public int ExplicitFragments => SmallFragments + MediumFragments + LargeFragments;
    }

    public static class BlastWarheadEstimator
    {
        /// <summary>
        /// Overpressure that bounds the damaging blast. [game] With 5 m per cell it puts an M67-class charge
        /// (0.25 kg TNT) at 1.5 cells and a 40 mm low-velocity HE grenade (0.042 kg) at about 0.85 cells.
        /// </summary>
        public const float RadiusOverpressureKPa = 12f;
        /// <summary>Blast damage = this x sqrt(TNT kg): 56 for 0.25 kg, 23 for 0.042 kg. [game]</summary>
        public const float DamagePerRootKg = 112f;
        /// <summary>Share of the Mott fragments flown as explicit projectiles; the rest are too small to matter. [game]</summary>
        public const float ExplicitFragmentShare = 0.08f;
        /// <summary>Upper bound of explicit fragments per burst (a 155 mm shell's load), for frame cost. [game]</summary>
        public const int MaxExplicitFragments = 120;
        /// <summary>Mass class boundaries, kg: geometric means of the 4 g, 15 g and 70 g fragment classes. [game]</summary>
        public const float SmallMediumBoundaryKg = 0.0077f;
        public const float MediumLargeBoundaryKg = 0.032f;
        /// <summary>Gurney speed of the reference hand grenade (0.15 kg case, 0.25 kg TNT), m/s. [game]</summary>
        public static readonly float ReferenceFragmentSpeedMs = BlastModel.GurneyCylinderSpeed(0.15f, 0.25f);
        public const float MinFragmentSpeedFactor = 0.5f;
        public const float MaxFragmentSpeedFactor = 1.5f;

        /// <param name="metresPerCell">Horizontal size of one map cell, m, in the receiving explosion system.</param>
        public static BlastWarheadEstimate Estimate(float tntKg, float caseKg, float mottMuGrams, float metresPerCell)
        {
            if (!(tntKg > 0f) || !(metresPerCell > 0f)) return default;
            float radiusM = RangeForOverpressure(tntKg, RadiusOverpressureKPa);
            float damage = DamagePerRootKg * MathF.Sqrt(tntKg);

            float muKg = MathF.Max(1e-6f, mottMuGrams * 0.001f);
            int physical = caseKg > 0f ? BlastModel.MottCount(caseKg, muKg) : 0;
            int explicitCount = ExplicitFragmentCount(physical);
            // Mott number share heavier than m: exp(-sqrt(m / mu)).
            float heavierThanSmall = MathF.Exp(-MathF.Sqrt(SmallMediumBoundaryKg / muKg));
            float heavierThanMedium = MathF.Exp(-MathF.Sqrt(MediumLargeBoundaryKg / muKg));
            int large = (int)MathF.Round(explicitCount * heavierThanMedium);
            int medium = (int)MathF.Round(explicitCount * (heavierThanSmall - heavierThanMedium));
            int small = Math.Max(0, explicitCount - large - medium);

            float speed = caseKg > 0f ? BlastModel.GurneyCylinderSpeed(caseKg, tntKg) : 0f;
            float factor = speed > 0f
                ? Math.Clamp(speed / ReferenceFragmentSpeedMs, MinFragmentSpeedFactor, MaxFragmentSpeedFactor)
                : 1f;
            return new BlastWarheadEstimate(radiusM / metresPerCell, damage, physical, small, medium, large, speed, factor);
        }

        /// <summary>Explicit projectiles for a burst of <paramref name="physicalFragments"/>; at least one when any.</summary>
        public static int ExplicitFragmentCount(int physicalFragments) => physicalFragments <= 0
            ? 0
            : Math.Clamp((int)MathF.Round(physicalFragments * ExplicitFragmentShare), 1, MaxExplicitFragments);

        /// <summary>Range at which incident overpressure falls to <paramref name="kPa"/>, m (bisection on the fit).</summary>
        public static float RangeForOverpressure(float tntKg, float kPa)
        {
            if (!(tntKg > 0f) || !(kPa > 0f)) return 0f;
            float cube = MathF.Cbrt(tntKg);
            // The fit is defined on 0.2-198 m/kg^(1/3) (0.5-500 ft/lb^(1/3)) and falls monotonically there.
            float low = 0.2f * cube, high = 198f * cube;
            if (BlastModel.IncidentOverpressureKPa(low, tntKg, out _) <= kPa) return low;
            if (BlastModel.IncidentOverpressureKPa(high, tntKg, out _) >= kPa) return high;
            for (int i = 0; i < 60; i++)
            {
                float mid = 0.5f * (low + high);
                if (BlastModel.IncidentOverpressureKPa(mid, tntKg, out _) > kPa) low = mid;
                else high = mid;
            }
            return 0.5f * (low + high);
        }
    }
}
