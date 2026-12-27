using System.Collections.Generic;
using Verse;

namespace Helodrace.Foundation.Roe
{
    // Saving for the records that RoeRecords.cs and RoeAssessment.cs define without game types.

    public sealed partial class RoeViolation : IExposable
    {
        public void ExposeData()
        {
            Scribe_Values.Look(ref kind, "kind");
            Scribe_Values.Look(ref detailKey, "detailKey", "");
            Scribe_Values.Look(ref detailLabel, "detailLabel", "");
            Scribe_Values.Look(ref firstTick, "firstTick");
            Scribe_Values.Look(ref lastTick, "lastTick");
            Scribe_Values.Look(ref rounds, "rounds");
            Scribe_Values.Look(ref culpritId, "culpritId", "");
            Scribe_Values.Look(ref culpritLabel, "culpritLabel", "");
            Scribe_Values.Look(ref weaponLabel, "weaponLabel", "");
            Scribe_Values.Look(ref harm, "harm");
            Scribe_Collections.Look(ref victimIds, "victimIds", LookMode.Value);
            Scribe_Collections.Look(ref victimLabels, "victimLabels", LookMode.Value);
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            victimIds ??= new List<string>();
            victimLabels ??= new List<string>();
        }
    }

    public sealed partial class RoeCasualty : IExposable
    {
        public void ExposeData()
        {
            Scribe_Values.Look(ref pawnId, "pawnId", "");
            Scribe_Values.Look(ref label, "label", "");
            Scribe_Values.Look(ref status, "status");
            Scribe_Values.Look(ref marketValue, "marketValue");
            Scribe_Values.Look(ref harm, "harm");
            Scribe_Values.Look(ref otherHarm, "otherHarm");
            Scribe_Values.Look(ref playerDamage, "playerDamage");
            Scribe_Values.Look(ref otherDamage, "otherDamage");
            Scribe_Values.Look(ref intentional, "intentional");
            Scribe_Values.Look(ref culpritId, "culpritId", "");
            Scribe_Values.Look(ref culpritLabel, "culpritLabel", "");
        }
    }

    public sealed partial class RoePropertyLoss : IExposable
    {
        public void ExposeData()
        {
            Scribe_Values.Look(ref owner, "owner");
            Scribe_Values.Look(ref defName, "defName", "");
            Scribe_Values.Look(ref label, "label", "");
            Scribe_Values.Look(ref destroyed, "destroyed");
            Scribe_Values.Look(ref value, "value");
        }
    }

    public sealed partial class RoeAssessment : IExposable
    {
        public void ExposeData()
        {
            Scribe_Values.Look(ref grade, "grade");
            Scribe_Values.Look(ref points, "points");
            Scribe_Values.Look(ref casualtyCost, "casualtyCost");
            Scribe_Values.Look(ref propertyCost, "propertyCost");
            Scribe_Values.Look(ref fines, "fines");
            Scribe_Values.Look(ref rewardFactor, "rewardFactor", 1f);
            Scribe_Values.Look(ref goodwillChange, "goodwillChange");
        }
    }

    /// <summary>The finished damage report of one operation.</summary>
    public sealed class RoeReport : IExposable
    {
        public string operationId = "";
        public string operationLabel = "";
        public RulesOfEngagementDef rules;
        public string mapLabel = "";
        public int startTick;
        public int endTick;
        /// <summary>Fought on a focus map: times are minutes and seconds at normal speed, not hours of the calendar.</summary>
        public bool realTime;
        public List<RoeViolation> violations = new List<RoeViolation>();
        /// <summary>Everyone harmed, including those only others harmed (<see cref="RoeCasualty.harm"/> is None for them).</summary>
        public List<RoeCasualty> casualties = new List<RoeCasualty>();
        public List<RoePropertyLoss> property = new List<RoePropertyLoss>();
        public RoeAssessment assessment = new RoeAssessment();

        public void ExposeData()
        {
            Scribe_Values.Look(ref operationId, "operationId", "");
            Scribe_Values.Look(ref operationLabel, "operationLabel", "");
            Scribe_Defs.Look(ref rules, "rules");
            Scribe_Values.Look(ref mapLabel, "mapLabel", "");
            Scribe_Values.Look(ref startTick, "startTick");
            Scribe_Values.Look(ref endTick, "endTick");
            Scribe_Values.Look(ref realTime, "realTime");
            Scribe_Collections.Look(ref violations, "violations", LookMode.Deep);
            Scribe_Collections.Look(ref casualties, "casualties", LookMode.Deep);
            Scribe_Collections.Look(ref property, "property", LookMode.Deep);
            Scribe_Deep.Look(ref assessment, "assessment");
            if (Scribe.mode != LoadSaveMode.PostLoadInit) return;
            violations ??= new List<RoeViolation>();
            casualties ??= new List<RoeCasualty>();
            property ??= new List<RoePropertyLoss>();
            assessment ??= new RoeAssessment();
        }
    }
}
