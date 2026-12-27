using System.Collections.Generic;
using Verse;

namespace Helodrace.Foundation.Suspects
{
    /// <summary>A drug effect by hediff name; a name from a mod that is not loaded is ignored.</summary>
    public sealed class SuspectDrugEffect
    {
        public string hediff;
        // Multiplied by the hediff's severity.
        public float stimulant, sedative, intoxication;
    }

    /// <summary>A trait by name; will is toward giving up (+) or holding out (-).</summary>
    public sealed class SuspectTraitEffect
    {
        public string trait;
        public int degree;
        public float will, aggression;
    }

    /// <summary>How official an apparel tag looks, 0..1.</summary>
    public sealed class SuspectUniformTag
    {
        public string tag;
        public float authority;
    }

    /// <summary>Every number behind a suspect's reaction to an order. One def, <see cref="DefName"/>.</summary>
    public sealed class SuspectComplianceDef : Def
    {
        public const string DefName = "HD_SuspectCompliance";

        public SuspectWeights weights = new SuspectWeights();
        public AttireRules attire = new AttireRules();
        public List<SuspectUniformTag> uniformTags = new List<SuspectUniformTag>();
        public List<string> protectiveTags = new List<string>();
        public List<SuspectDrugEffect> drugs = new List<SuspectDrugEffect>();
        public List<SuspectTraitEffect> traits = new List<SuspectTraitEffect>();
        public FloatRange resistanceRange = new FloatRange(0.15f, 0.85f);
        public float commandRange = 14f, closeRange = 4f, approachRange = 9f, watchRange = 20f, forceRange = 20f;
        public float ordinaryBreakThreshold = 0.35f;
        public float darknessVisibility = 0.40f;

        private static SuspectComplianceDef cached;
        public static SuspectComplianceDef Current => cached ??= DefDatabase<SuspectComplianceDef>.GetNamed(DefName);

        public override void ClearCachedData()
        {
            base.ClearCachedData();
            cached = null;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (weights.relapseAt >= weights.complyAt) yield return "relapseAt must be below complyAt";
            if (weights.hesitateAt >= weights.complyAt) yield return "hesitateAt must be below complyAt";
            if (approachRange > commandRange) yield return "approachRange must be within commandRange";
        }
    }
}
