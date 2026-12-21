using System.Text;
using RimWorld;
using Verse;

namespace Helodrace
{
    public class Hediff_BTXDeficiency : HediffWithComps
    {
        private const float DeficiencyDaysToDeath = 10f;

        public override string LabelInBrackets
        {
            get
            {
                string stageLabel = CurStage?.label;
                Need_Chemical need = BTXDrugUtility.GetBTXNeed(pawn);
                if (need == null)
                {
                    return stageLabel;
                }

                string btxPart = "BTX " + need.CurLevel.ToStringPercent();
                return stageLabel.NullOrEmpty() ? btxPart : stageLabel + ", " + btxPart;
            }
        }

        public override string TipStringExtra
        {
            get
            {
                StringBuilder sb = new StringBuilder();
                string baseTip = base.TipStringExtra;
                if (!baseTip.NullOrEmpty())
                {
                    sb.AppendLine(baseTip);
                }

                Need_Chemical need = BTXDrugUtility.GetBTXNeed(pawn);
                if (need != null)
                {
                    sb.AppendLine("HD_BTX_HediffTip_Level".Translate(need.CurLevel.ToStringPercent()));
                }

                sb.AppendLine("HD_BTX_HediffTip_DeficiencySeverity".Translate(Severity.ToStringPercent()));

                if (need != null && need.CurLevel >= BTXUtility.DeficiencyNeedThreshold)
                {
                    sb.AppendLine("HD_BTX_HediffTip_Recovering".Translate());
                }
                else
                {
                    float remainingDays = (1f - Severity) * DeficiencyDaysToDeath;
                    sb.AppendLine("HD_BTX_HediffTip_UntilDeath".Translate(BTXDrugUtility.FormatDaysRemaining(remainingDays)));
                }

                string stockLine = BTXDrugUtility.FormatStockLine(
                    pawn,
                    BTXDrugUtility.GetBTXChemical(),
                    "HD_BTX_HediffTip_StockMap",
                    "HD_BTX_HediffTip_StockCaravan");
                if (!string.IsNullOrEmpty(stockLine))
                {
                    sb.AppendLine(stockLine);
                }

                return sb.ToString().TrimEndNewlines();
            }
        }
    }
}
