using System;

namespace Helodrace.Economy
{
    public enum CompanyTrustTier
    {
        Unfamiliar,
        Known,
        Trusted,
        Preferred,
        Partner
    }

    public static class CompanyTrustRules
    {
        public const float Minimum = 0f;
        public const float Maximum = 100f;
        public const float ActivityMinimum = -100f;
        public const float ActivityMaximum = 100f;
        public const float ActivityDecayPerDay = 1.0f;
        public const int DecayIntervalTicks = 15000;

        public const float SthalerPerTrustPoint = 50f;
        public const float MaxPaymentTrustGain = 12f;
        public const float SilverPerTrustPoint = 250f;
        public const float MaxTradeTrustGain = 10f;
        public const float CommitmentFulfilledBonus = 4f;
        public const float CommitmentDefaultPenalty = -10f;
        public const float LoanOverduePenalty = -20f;
        public const float ForwardBaseArrearsPenalty = -15f;
        public const float GridCoreOverduePenalty = -10f;
        public const float SafeConductBreachPenalty = -25f;

        public static float ClampRound(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return Minimum;
            }

            float clamped = value < Minimum ? Minimum : (value > Maximum ? Maximum : value);
            return (float)Math.Round(clamped, 2, MidpointRounding.AwayFromZero);
        }

        public static float ClampBase(float value) => ClampRound(value);

        public static float ClampActivity(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 0f;
            }

            float clamped = value < ActivityMinimum ? ActivityMinimum : (value > ActivityMaximum ? ActivityMaximum : value);
            return (float)Math.Round(clamped, 2, MidpointRounding.AwayFromZero);
        }

        public static float EffectiveTrust(float baseTrust, float activityDelta)
            => ClampRound(ClampBase(baseTrust) + ClampActivity(activityDelta));

        public static float Add(float current, float delta)
        {
            if (float.IsNaN(current) || float.IsInfinity(current))
            {
                current = Minimum;
            }

            if (float.IsNaN(delta) || float.IsInfinity(delta))
            {
                return ClampRound(current);
            }

            return ClampRound(current + delta);
        }

        public static float AddBase(float currentBase, float delta)
        {
            if (float.IsNaN(currentBase) || float.IsInfinity(currentBase))
            {
                currentBase = Minimum;
            }

            if (float.IsNaN(delta) || float.IsInfinity(delta))
            {
                return ClampBase(currentBase);
            }

            return ClampBase(currentBase + delta);
        }

        public static float AddActivity(float currentActivity, float delta)
        {
            if (float.IsNaN(currentActivity) || float.IsInfinity(currentActivity))
            {
                currentActivity = 0f;
            }

            if (float.IsNaN(delta) || float.IsInfinity(delta))
            {
                return ClampActivity(currentActivity);
            }

            return ClampActivity(currentActivity + delta);
        }

        public static float DecayActivity(float activityDelta, float daysElapsed)
        {
            if (float.IsNaN(activityDelta) || float.IsInfinity(activityDelta))
            {
                return 0f;
            }

            float current = ClampActivity(activityDelta);
            if (daysElapsed <= 0f || float.IsNaN(daysElapsed) || float.IsInfinity(daysElapsed))
            {
                return current;
            }

            float step = daysElapsed * ActivityDecayPerDay;
            if (Math.Abs(current) <= step)
            {
                return 0f;
            }

            return ClampActivity(current > 0f ? current - step : current + step);
        }

        public static float FromSthalerPayment(int sthalerPaid)
        {
            if (sthalerPaid <= 0)
            {
                return 0f;
            }

            return ClampRound(Math.Min(MaxPaymentTrustGain, sthalerPaid / SthalerPerTrustPoint));
        }

        public static float FromTradeSilver(float silverValue)
        {
            if (silverValue <= 0f || float.IsNaN(silverValue) || float.IsInfinity(silverValue))
            {
                return 0f;
            }

            return ClampRound(Math.Min(MaxTradeTrustGain, silverValue / SilverPerTrustPoint));
        }

        public static CompanyTrustTier TierFor(float trust)
        {
            if (float.IsNaN(trust) || float.IsInfinity(trust))
            {
                return CompanyTrustTier.Unfamiliar;
            }

            if (trust >= 90f) return CompanyTrustTier.Partner;
            if (trust >= 70f) return CompanyTrustTier.Preferred;
            if (trust >= 40f) return CompanyTrustTier.Trusted;
            if (trust >= 20f) return CompanyTrustTier.Known;
            return CompanyTrustTier.Unfamiliar;
        }

        public static string TierKey(CompanyTrustTier tier) => "HD_Company_TrustTier_" + tier;
    }
}
