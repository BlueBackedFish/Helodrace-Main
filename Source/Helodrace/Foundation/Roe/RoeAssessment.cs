using System;
using System.Collections.Generic;

namespace Helodrace.Foundation.Roe
{
    /// <summary>Overall judgement of an operation, best first.</summary>
    public enum RoeGrade { Clean, Minor, Serious, Grave, Critical }

    /// <summary>How an operation's harm turns into money, points and a grade. Read from the rules' XML.</summary>
    public sealed class RoeTariff
    {
        // Share of a person's market value paid for each degree of harm.
        public float woundedRate = 0.15f;
        public float incapacitatedRate = 0.4f;
        public float killedRate = 1f;

        // Weight of each group, in money and in points.
        public float friendlyWeight = 1f;
        public float civilianWeight = 1f;
        public float protectedWeight = 1f;
        /// <summary>Points multiplier when the person was the target.</summary>
        public float intentionalPointsFactor = 2f;

        // Share of property market value paid, by owner.
        public float ownPropertyRate = 1f;
        public float neutralPropertyRate = 1f;
        public float hostilePropertyRate = 0f;

        // Silver per violation.
        public float lineObstructedFine = 50f;
        public float strayHitFine = 150f;
        public float excessiveForceFine = 400f;
        public float explosiveRateFine = 200f;
        public float nonThreatFireFine = 300f;
        public float bannedWeaponFine = 800f;

        // Points per violation.
        public float lineObstructedPoints = 1f;
        public float strayHitPoints = 3f;
        public float excessiveForcePoints = 6f;
        public float explosiveRatePoints = 3f;
        public float nonThreatFirePoints = 6f;
        public float bannedWeaponPoints = 12f;

        // Points per casualty.
        public float woundedPoints = 2f;
        public float incapacitatedPoints = 5f;
        public float killedPoints = 15f;
        /// <summary>Points per 1000 silver of chargeable property loss.</summary>
        public float propertyPointsPerThousand = 1f;

        // Points at which each grade starts.
        public float minorAt = 1f;
        public float seriousAt = 12f;
        public float graveAt = 30f;
        public float criticalAt = 60f;

        /// <summary>Suggested share of the reward left at each grade, Clean to Critical.</summary>
        public List<float> rewardFactors = new List<float> { 1f, 0.9f, 0.65f, 0.3f, 0f };
        /// <summary>Suggested goodwill change at each grade, Clean to Critical.</summary>
        public List<int> goodwillChanges = new List<int> { 0, -2, -8, -20, -40 };

        public float Fine(RoeViolationKind kind) => kind switch
        {
            RoeViolationKind.LineObstructed => lineObstructedFine,
            RoeViolationKind.StrayHit => strayHitFine,
            RoeViolationKind.ExcessiveForce => excessiveForceFine,
            RoeViolationKind.ExplosiveRate => explosiveRateFine,
            RoeViolationKind.NonThreatFire => nonThreatFireFine,
            _ => bannedWeaponFine
        };

        public float Points(RoeViolationKind kind) => kind switch
        {
            RoeViolationKind.LineObstructed => lineObstructedPoints,
            RoeViolationKind.StrayHit => strayHitPoints,
            RoeViolationKind.ExcessiveForce => excessiveForcePoints,
            RoeViolationKind.ExplosiveRate => explosiveRatePoints,
            RoeViolationKind.NonThreatFire => nonThreatFirePoints,
            _ => bannedWeaponPoints
        };

        public float Weight(RoePersonStatus status) => status switch
        {
            RoePersonStatus.Friendly => friendlyWeight,
            RoePersonStatus.Civilian => civilianWeight,
            RoePersonStatus.Protected => protectedWeight,
            _ => 0f
        };

        public float HarmRate(RoeHarm harm) => harm switch
        {
            RoeHarm.Wounded => woundedRate,
            RoeHarm.Incapacitated => incapacitatedRate,
            RoeHarm.Killed => killedRate,
            _ => 0f
        };

        public float HarmPoints(RoeHarm harm) => harm switch
        {
            RoeHarm.Wounded => woundedPoints,
            RoeHarm.Incapacitated => incapacitatedPoints,
            RoeHarm.Killed => killedPoints,
            _ => 0f
        };

        public float PropertyRate(RoePropertyOwner owner) => owner switch
        {
            RoePropertyOwner.Own => ownPropertyRate,
            RoePropertyOwner.Neutral => neutralPropertyRate,
            _ => hostilePropertyRate
        };
    }

    /// <summary>The judgement. Money and goodwill here are suggestions: nothing is taken from the player.</summary>
    public sealed partial class RoeAssessment
    {
        public RoeGrade grade;
        public float points;
        public int casualtyCost;
        public int propertyCost;
        public int fines;
        public float rewardFactor = 1f;
        public int goodwillChange;

        public int TotalCost => casualtyCost + propertyCost + fines;
    }

    public static class RoeAssessor
    {
        public static float CasualtyCost(RoeCasualty casualty, RoeTariff tariff)
            => Math.Max(0f, casualty.marketValue) * tariff.HarmRate(casualty.harm) * tariff.Weight(casualty.status);

        public static float PropertyCost(RoePropertyLoss loss, RoeTariff tariff)
            => Math.Max(0f, loss.value) * tariff.PropertyRate(loss.owner);

        public static RoeAssessment Assess(IReadOnlyList<RoeViolation> violations, IReadOnlyList<RoeCasualty> casualties,
            IReadOnlyList<RoePropertyLoss> property, RoeTariff tariff)
        {
            double casualtyCost = 0, propertyCost = 0, fines = 0, points = 0;
            RoeGrade floor = violations.Count > 0 ? RoeGrade.Minor : RoeGrade.Clean;
            foreach (RoeViolation violation in violations)
            {
                fines += tariff.Fine(violation.kind);
                points += tariff.Points(violation.kind);
            }
            foreach (RoeCasualty casualty in casualties)
            {
                if (casualty.harm == RoeHarm.None) continue;
                float weight = tariff.Weight(casualty.status);
                if (weight <= 0f) continue;
                casualtyCost += CasualtyCost(casualty, tariff);
                points += tariff.HarmPoints(casualty.harm) * weight * (casualty.intentional ? tariff.intentionalPointsFactor : 1f);
                RoeGrade least = casualty.harm != RoeHarm.Killed ? RoeGrade.Minor
                    : casualty.intentional ? RoeGrade.Grave : RoeGrade.Serious;
                if (least > floor) floor = least;
            }
            foreach (RoePropertyLoss loss in property) propertyCost += PropertyCost(loss, tariff);
            points += propertyCost / 1000.0 * tariff.propertyPointsPerThousand;

            RoeGrade grade = points >= tariff.criticalAt ? RoeGrade.Critical
                : points >= tariff.graveAt ? RoeGrade.Grave
                : points >= tariff.seriousAt ? RoeGrade.Serious
                : points >= tariff.minorAt ? RoeGrade.Minor : RoeGrade.Clean;
            if (floor > grade) grade = floor;
            return new RoeAssessment
            {
                grade = grade,
                points = (float)points,
                casualtyCost = Silver(casualtyCost),
                propertyCost = Silver(propertyCost),
                fines = Silver(fines),
                rewardFactor = At(tariff.rewardFactors, grade, 1f),
                goodwillChange = At(tariff.goodwillChanges, grade, 0)
            };
        }

        private static int Silver(double value) => (int)Math.Min(int.MaxValue / 4, Math.Round(value, MidpointRounding.AwayFromZero));

        private static T At<T>(List<T> values, RoeGrade grade, T fallback)
            => values == null || values.Count == 0 ? fallback : values[Math.Min((int)grade, values.Count - 1)];
    }
}
