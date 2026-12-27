using System;

namespace Helodrace.Foundation.Suspects
{
    /// <summary>
    /// What a suspect is doing about the order to give up. Hesitating, Refusing and Fleeing can
    /// all still turn into Complying while the pressure is kept up.
    /// </summary>
    public enum SuspectState { None, Unconfronted, Hesitating, Refusing, Complying, Surrendered, Fleeing, Attacking, Restrained }

    /// <summary>Everything that pushes a suspect toward (+) or away from (-) giving up.</summary>
    public enum SuspectFactor
    {
        Resistance, Fortitude, Traits, PsychicSensitivity,
        Suppression, Pain, Injury, Unarmed, Outnumbered,
        Stimulants, Sedatives, Intoxication, Withdrawal,
        Uniform, BodyArmor, Helmet, FaceCover,
        WeaponDrawn, Proximity, Voice, Committed
    }

    /// <summary>
    /// Weights read from XML (<see cref="SuspectComplianceDef"/>). A factor contributes
    /// weight × value; values are 0..1 unless noted. Engine-free so balance can be checked alone.
    /// </summary>
    public sealed class SuspectWeights
    {
        public float baseScore = -0.35f;
        // Suspect. Fortitude, traits, psychic sensitivity and outnumbered are signed (-1..1).
        public float resistance = -1.20f, fortitude = -0.50f, traits = 0.35f, psychicSensitivity = 0.10f;
        public float suppression = 0.90f, pain = 0.50f, injury = 0.35f, unarmed = 0.25f, outnumbered = 0.40f;
        public float stimulants = -0.45f, sedatives = 0.35f, intoxication = -0.10f, withdrawal = 0.20f;
        // Commander. Uniform is signed: an undressed commander loses authority.
        public float uniform = 0.30f, bodyArmor = 0.20f, helmet = 0.12f, faceCover = 0.10f;
        public float weaponAimed = 0.45f, weaponLowered = 0.15f, proximity = 0.20f, voice = 0.40f;
        // A suspect who already gave up needs less pressure to stay that way.
        public float committed = 0.45f;

        // Score -> pressure the suspect settles at, and how fast it gets there (ticks).
        public float steepness = 3.5f, initialShock = 0.35f, watchedShare = 0.60f;
        public float riseTicks = 240f, decayTicks = 900f, surrenderedDecayTicks = 3600f;
        public float complyAt = 0.60f, hesitateAt = 0.35f, relapseAt = 0.25f, proneAt = 0.80f, stopAttackAt = 0.75f;
        public int hesitationTicks = 120, complyTicks = 60, relapseMinTicks = 600, fleeTicks = 1200, attackTicks = 900, attackMinTicks = 180;

        // Attack and flight, per second.
        public float attackRate = 0.035f, fleeRate = 0.035f, loweredWeaponCalm = 0.60f, unarmedAttackFactor = 0.35f;
        // False surrender.
        public float feignBase = 0.06f, feignResistance = 0.25f, feignAggression = 0.15f, feignPressure = 0.20f, feignMax = 0.50f;
        public float feignStrikeRate = 0.35f, feignIdleRate = 0.01f, feignGiveUpRate = 0.05f, feignGiveUpAt = 0.90f;
    }

    /// <summary>Readings of one suspect facing one commander.</summary>
    public struct SuspectReadings
    {
        // Suspect
        public float Resistance, Fortitude, TraitWill, TraitAggression, PsychicSensitivity;
        public float Suppression, Pain, Injury, Outnumbered;
        public float Stimulants, Sedatives, Intoxication, Withdrawal;
        public bool Armed, CanFlee, CanFight, Committed;
        // Commander
        public float Uniform, BodyArmor, Helmet, FaceCover;
        public bool CommanderArmed, WeaponAimed;
        public float Proximity, Voice;
        // 0..1: how well the suspect sees and hears the commander.
        public float Visibility, Audibility;
    }

    public sealed class SuspectAssessment
    {
        public static readonly int FactorCount = Enum.GetValues<SuspectFactor>().Length;
        public readonly float[] Contributions = new float[FactorCount];
        public float Base, Score, Aggression, Flight;
        /// <summary>The pressure this situation settles at while the order is being given.</summary>
        public float TargetPressure;
        public float this[SuspectFactor factor] => Contributions[(int)factor];
    }

    public struct SuspectStatus
    {
        public SuspectState State;
        public float Pressure;
        public int TicksInState;
        /// <summary>The surrender is a trick. Never shown to the player.</summary>
        public bool Feigned;
    }

    public struct SuspectSituation
    {
        /// <summary>Somebody is giving the order right now.</summary>
        public bool Commanded;
        /// <summary>An armed opponent has the suspect in view.</summary>
        public bool Watched;
        /// <summary>An opponent is within arm's reach.</summary>
        public bool OpponentAdjacent;
        public bool Armed, CanFlee, CanFight, WeaponAimed;
        public float Resistance;
        public int Ticks;
        /// <summary>Two independent 0..1 rolls.</summary>
        public float Roll, SecondRoll;
    }

    public static class SuspectCompliance
    {
        public static float Clamp01(float value) => MathF.Max(0f, MathF.Min(1f, value));
        private static float Signed(float value) => MathF.Max(-1f, MathF.Min(1f, value));

        public static SuspectAssessment Assess(in SuspectReadings r, SuspectWeights w)
        {
            var result = new SuspectAssessment { Base = w.baseScore };
            float seen = Clamp01(r.Visibility), heard = Clamp01(r.Audibility);
            void Add(SuspectFactor factor, float weight, float value) => result.Contributions[(int)factor] = weight * value;

            Add(SuspectFactor.Resistance, w.resistance, Clamp01(r.Resistance));
            Add(SuspectFactor.Fortitude, w.fortitude, Signed(r.Fortitude));
            Add(SuspectFactor.Traits, w.traits, Signed(r.TraitWill));
            Add(SuspectFactor.PsychicSensitivity, w.psychicSensitivity, Signed(r.PsychicSensitivity));
            Add(SuspectFactor.Suppression, w.suppression, Clamp01(r.Suppression));
            Add(SuspectFactor.Pain, w.pain, Clamp01(r.Pain));
            Add(SuspectFactor.Injury, w.injury, Clamp01(r.Injury));
            Add(SuspectFactor.Unarmed, w.unarmed, r.Armed ? 0f : 1f);
            Add(SuspectFactor.Outnumbered, w.outnumbered, Signed(r.Outnumbered));
            Add(SuspectFactor.Stimulants, w.stimulants, Clamp01(r.Stimulants));
            Add(SuspectFactor.Sedatives, w.sedatives, Clamp01(r.Sedatives));
            Add(SuspectFactor.Intoxication, w.intoxication, Clamp01(r.Intoxication));
            Add(SuspectFactor.Withdrawal, w.withdrawal, Clamp01(r.Withdrawal));
            // Clothing and weapons only work on someone who can see them.
            Add(SuspectFactor.Uniform, w.uniform, Signed(r.Uniform) * seen);
            Add(SuspectFactor.BodyArmor, w.bodyArmor, Clamp01(r.BodyArmor) * seen);
            Add(SuspectFactor.Helmet, w.helmet, Clamp01(r.Helmet) * seen);
            Add(SuspectFactor.FaceCover, w.faceCover, Clamp01(r.FaceCover) * seen);
            Add(SuspectFactor.WeaponDrawn, r.WeaponAimed ? w.weaponAimed : w.weaponLowered, r.CommanderArmed ? seen : 0f);
            Add(SuspectFactor.Proximity, w.proximity, Clamp01(r.Proximity));
            Add(SuspectFactor.Voice, w.voice, Clamp01(r.Voice) * heard);
            Add(SuspectFactor.Committed, w.committed, r.Committed ? 1f : 0f);

            float score = w.baseScore;
            foreach (float contribution in result.Contributions) score += contribution;
            result.Score = score;
            result.TargetPressure = Logistic(score * w.steepness);

            float suppression = Clamp01(r.Suppression);
            result.Aggression = !r.CanFight ? 0f : MathF.Max(0f, 0.30f + r.TraitAggression
                + 0.50f * Clamp01(r.Stimulants) + 0.35f * Clamp01(r.Intoxication) + 0.25f * Clamp01(r.Withdrawal)
                + 0.30f * Clamp01(r.Resistance) + (r.CanFlee ? 0f : 0.30f)
                // A hidden face reads as a threat to life, not as a promise of arrest.
                + 0.15f * Clamp01(r.FaceCover) * seen
                - 0.50f * suppression - 0.40f * Clamp01(r.Sedatives) - 0.30f * Clamp01(r.Injury));
            result.Flight = !r.CanFlee ? 0f : MathF.Max(0f, 0.40f - 0.30f * Signed(r.Fortitude)
                + 0.40f * (1f - Clamp01(r.Proximity)) + (r.Armed ? 0f : 0.25f) + 0.20f * Clamp01(r.Withdrawal)
                - 0.60f * suppression - 0.50f * Clamp01(r.Sedatives) - 0.40f * Clamp01(r.Pain));
            return result;
        }

        public static float Logistic(float value) => 1f / (1f + MathF.Exp(-value));

        /// <summary>Chance that something happening at <paramref name="perSecond"/> happens within the step.</summary>
        public static float ChanceWithin(float perSecond, int ticks) =>
            perSecond <= 0f || ticks <= 0 ? 0f : 1f - MathF.Exp(-perSecond * ticks / 60f);

        public static float Approach(float value, float target, float ticks, float timeConstant) =>
            target + (value - target) * MathF.Exp(-ticks / MathF.Max(1f, timeConstant));

        public static float FeignChance(float resistance, float aggression, float pressure, SuspectWeights w) =>
            MathF.Max(0f, MathF.Min(w.feignMax, w.feignBase + w.feignResistance * Clamp01(resistance)
                + w.feignAggression * aggression - w.feignPressure * Clamp01(pressure)));

        /// <summary>The first words of an order. Repeating it soon after gives no second shock.</summary>
        public static SuspectStatus Confront(SuspectStatus status, SuspectAssessment assessment, SuspectWeights w)
        {
            if (status.State != SuspectState.Unconfronted && status.State != SuspectState.Refusing) return status;
            status.Pressure = MathF.Max(status.Pressure, w.initialShock * assessment.TargetPressure);
            return Enter(status, SuspectState.Hesitating);
        }

        private static SuspectStatus Enter(SuspectStatus status, SuspectState state)
        {
            if (status.State == state) return status;
            status.State = state;
            status.TicksInState = 0;
            if (state != SuspectState.Complying && state != SuspectState.Surrendered) status.Feigned = false;
            return status;
        }

        /// <summary>
        /// Advances one suspect by one interval. Pressure moves toward what the situation supports,
        /// and the state follows the pressure; the rolls only decide attack, flight and trickery.
        /// </summary>
        public static SuspectStatus Step(SuspectStatus status, SuspectAssessment a, in SuspectSituation s, SuspectWeights w)
        {
            if (status.State is SuspectState.None or SuspectState.Unconfronted or SuspectState.Restrained) return status;
            float target = s.Commanded ? a.TargetPressure : s.Watched ? a.TargetPressure * w.watchedShare : 0f;
            float time = target > status.Pressure ? w.riseTicks
                : status.State == SuspectState.Surrendered ? w.surrenderedDecayTicks : w.decayTicks;
            status.Pressure = Clamp01(Approach(status.Pressure, target, s.Ticks, time));
            status.TicksInState += s.Ticks;

            switch (status.State)
            {
                case SuspectState.Complying:
                    return status.TicksInState >= w.complyTicks ? Enter(status, SuspectState.Surrendered) : status;
                case SuspectState.Surrendered:
                    return StepSurrendered(status, s, w);
                case SuspectState.Attacking:
                    if (status.TicksInState >= w.attackMinTicks && status.Pressure >= w.stopAttackAt) return Comply(status, a, s, w);
                    return status.TicksInState >= w.attackTicks ? Enter(status, SuspectState.Refusing) : status;
                case SuspectState.Fleeing:
                    if (status.Pressure >= w.complyAt) return Comply(status, a, s, w);
                    return !s.CanFlee || status.TicksInState >= w.fleeTicks ? Enter(status, SuspectState.Refusing) : status;
            }

            // Hesitating or Refusing.
            if (status.Pressure >= w.complyAt) return Comply(status, a, s, w);
            if (status.State == SuspectState.Hesitating && status.TicksInState < w.hesitationTicks) return status;
            if (s.Commanded || s.Watched)
            {
                float open = 1f - status.Pressure;
                float attack = !s.CanFight ? 0f : w.attackRate * a.Aggression * open
                    * (s.WeaponAimed ? 1f : w.loweredWeaponCalm) * (s.Armed ? 1f : w.unarmedAttackFactor);
                float flee = s.CanFlee ? w.fleeRate * a.Flight * open : 0f;
                if (s.Roll < ChanceWithin(attack + flee, s.Ticks))
                    return Enter(status, s.SecondRoll * (attack + flee) < attack ? SuspectState.Attacking : SuspectState.Fleeing);
            }
            return Enter(status, status.Pressure >= w.hesitateAt ? SuspectState.Hesitating : SuspectState.Refusing);
        }

        private static SuspectStatus Comply(SuspectStatus status, SuspectAssessment a, in SuspectSituation s, SuspectWeights w)
        {
            status = Enter(status, SuspectState.Complying);
            status.Feigned = s.CanFight && s.SecondRoll < FeignChance(s.Resistance, a.Aggression, status.Pressure, w);
            return status;
        }

        private static SuspectStatus StepSurrendered(SuspectStatus status, in SuspectSituation s, SuspectWeights w)
        {
            if (status.Feigned)
            {
                if (!s.CanFight) { status.Feigned = false; return status; }
                bool chance = s.OpponentAdjacent || !s.Watched && !s.Commanded;
                if (s.Roll < ChanceWithin(chance ? w.feignStrikeRate : w.feignIdleRate, s.Ticks))
                    // With nobody around there is no one to strike, only a way out.
                    return Enter(status, s.OpponentAdjacent || s.Watched || s.Commanded || !s.CanFlee
                        ? SuspectState.Attacking : SuspectState.Fleeing);
                if (status.Pressure >= w.feignGiveUpAt && s.SecondRoll < ChanceWithin(w.feignGiveUpRate, s.Ticks)) status.Feigned = false;
                return status;
            }
            if (!s.Commanded && !s.Watched && status.TicksInState >= w.relapseMinTicks && status.Pressure < w.relapseAt)
                return Enter(status, s.CanFlee ? SuspectState.Fleeing : SuspectState.Refusing);
            return status;
        }

        /// <summary>-1 (alone against many) .. 1; positive means the suspect's side is outnumbered.</summary>
        public static float Outnumbered(int opponents, int suspectSide)
        {
            opponents = Math.Max(0, opponents); suspectSide = Math.Max(1, suspectSide);
            return (opponents - suspectSide) / (float)(opponents + suspectSide);
        }

        /// <summary>1 at conversation distance, 0 at the edge of command range.</summary>
        public static float ProximityOf(float distance, float near, float far) =>
            far <= near ? (distance <= near ? 1f : 0f) : Clamp01((far - distance) / (far - near));

        /// <summary>Mental break threshold (lower is steadier) against the ordinary one, -1..1.</summary>
        public static float FortitudeOf(float breakThreshold, float ordinary) =>
            ordinary <= 0f ? 0f : Signed((ordinary - breakThreshold) / ordinary * 2f);
    }
}
