using System;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Amber oil: a persistent, oily nerve agent (Defs/ColdWar/AmberOil.xml). Part of a dose is breathed in and acts
    /// at once; the rest settles on the skin and soaks in over the next hour or so. A gas mask stops only the breathed
    /// part; toxic-environment resistance (protective clothing) reduces the skin part.
    /// </summary>
    public sealed class HelodGasWorker_AmberOil : HelodGasWorker
    {
        /// <summary>Share of a dose that is breathed in; the rest lands on the skin.</summary>
        public const float InhaledShare = 0.4f;

        public override void Apply(Pawn pawn, float density, float severityAtFullDensity)
        {
            if (pawn?.health == null || pawn.Dead || pawn.RaceProps?.IsFlesh != true || density <= 0f) return;
            HediffDef poisoning = HelodAmberOilDefOf.HD_AmberOilPoisoning;
            if (poisoning == null) return;

            float dose = severityAtFullDensity * Math.Clamp(density, 0f, 1f);
            bool masked = GasMaskPouchUtility.HasActiveMask(pawn)
                || (pawn.RaceProps.Humanlike && !GasUtility.IsAffectedByExposure(pawn));
            float inhaled = masked ? 0f : dose * InhaledShare;
            float skin = dose * (1f - InhaledShare)
                * Math.Clamp(1f - pawn.GetStatValue(StatDefOf.ToxicEnvironmentResistance), 0f, 1f);
            if (inhaled <= 0f && skin <= 0f) return;

            if (!(pawn.health.hediffSet.GetFirstHediffOfDef(poisoning) is Hediff_AmberOilPoisoning hediff))
            {
                hediff = (Hediff_AmberOilPoisoning)HediffMaker.MakeHediff(poisoning, pawn);
                hediff.Severity = 0.001f;
                pawn.health.AddHediff(hediff);
            }
            hediff.AddDose(inhaled, skin);
        }
    }

    /// <summary>
    /// Nerve-agent poisoning: severity is the agent acting on the body (1 kills). Agent still on the skin keeps soaking
    /// in; treatment decontaminates part of it and speeds recovery.
    /// </summary>
    public class Hediff_AmberOilPoisoning : HediffWithComps
    {
        /// <summary>Ticks between transfers from the skin.</summary>
        private const int AbsorbIntervalTicks = 60;
        /// <summary>Share of the skin dose soaking in per interval: most of it within an in-game hour.</summary>
        private const float AbsorbedShare = 0.04f;

        private float skinDose;

        public float SkinDose => skinDose;

        public override bool ShouldRemove => skinDose <= 0.001f && base.ShouldRemove;

        public override float TendPriority => 2f;

        public override string LabelInBrackets
        {
            get
            {
                string label = base.LabelInBrackets;
                if (skinDose < 0.01f) return label;
                string skin = "HD_AmberOil_OnSkin".Translate(skinDose.ToStringPercent()).ToString();
                return label.NullOrEmpty() ? skin : label + ", " + skin;
            }
        }

        public void AddDose(float inhaled, float skin)
        {
            if (inhaled > 0f) Severity = Math.Min(def.maxSeverity, Severity + inhaled);
            if (skin > 0f) skinDose = Math.Min(2f, skinDose + skin);
        }

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (skinDose <= 0f || pawn == null || !pawn.IsHashIntervalTick(AbsorbIntervalTicks, delta)) return;
            float absorbed = skinDose <= 0.002f ? skinDose : skinDose * AbsorbedShare;
            skinDose -= absorbed;
            Severity = Math.Min(def.maxSeverity, Severity + absorbed);
        }

        public override void Tended(float quality, float maxQuality, int batchPosition = 0)
        {
            base.Tended(quality, maxQuality, batchPosition);
            // Washing off the skin: better treatment removes more of what has not soaked in yet.
            skinDose *= 1f - Math.Clamp(0.4f + 0.5f * quality, 0f, 0.95f);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref skinDose, "skinDose");
        }
    }

    [DefOf]
    public static class HelodAmberOilDefOf
    {
        public static HelodGasDef HD_AmberOilGrid;
        public static HediffDef HD_AmberOilPoisoning;

        static HelodAmberOilDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(HelodAmberOilDefOf));
        }
    }
}
