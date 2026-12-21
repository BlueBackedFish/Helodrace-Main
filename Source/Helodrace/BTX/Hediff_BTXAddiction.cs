using System.Text;
using RimWorld;
using Verse;

namespace Helodrace
{
    public class Hediff_BTXAddiction : Hediff_Addiction
    {
        public override string LabelInBrackets
        {
            get
            {
                Need_Chemical need = Need;
                if (need == null)
                {
                    return base.LabelInBrackets;
                }

                string pct = need.CurLevel.ToStringPercent();
                string stageLabel = CurStage?.label;
                if (!stageLabel.NullOrEmpty())
                {
                    return stageLabel + ", " + pct;
                }

                return pct;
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

                Need_Chemical need = Need;
                if (need != null)
                {
                    sb.AppendLine("HD_BTX_HediffTip_Level".Translate(need.CurLevel.ToStringPercent()));
                    if (need.CurLevel < BTXUtility.DeficiencyNeedThreshold)
                    {
                        sb.AppendLine("HD_BTX_HediffTip_InDeficiency".Translate());
                    }
                    else
                    {
                        float fallPerDay = need.def?.fallPerDay > 0f ? need.def.fallPerDay : 0.333f;
                        float daysUntilDeficiency = (need.CurLevel - BTXUtility.DeficiencyNeedThreshold) / fallPerDay;
                        sb.AppendLine("HD_BTX_HediffTip_UntilDeficiency".Translate(BTXDrugUtility.FormatDaysRemaining(daysUntilDeficiency)));
                    }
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
