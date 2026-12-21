using System.Collections.Generic;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace
{
    public class Alert_HelodRequiredDrugsLow : Alert
    {
        private const int StockPerDependentPawn = 2;

        private readonly List<Pawn> affectedPawns = new List<Pawn>();
        private readonly StringBuilder explanationBuilder = new StringBuilder();
        private bool anyDepleted;

        public Alert_HelodRequiredDrugsLow()
        {
            requireBiotech = true;
        }

        public override AlertPriority Priority => anyDepleted ? AlertPriority.High : AlertPriority.Medium;

        public override string GetLabel()
        {
            return (anyDepleted ? "HD_Alert_RequiredDrugsDepleted" : "HD_Alert_RequiredDrugsLow").Translate();
        }

        public override TaggedString GetExplanation()
        {
            return explanationBuilder.ToString().TrimEndNewlines();
        }

        public override AlertReport GetReport()
        {
            affectedPawns.Clear();
            explanationBuilder.Clear();
            anyDepleted = false;

            if (Current.ProgramState != ProgramState.Playing)
            {
                return false;
            }

            ChemicalDef btxDef = BTXDrugUtility.GetBTXChemical();
            ChemicalDef amphDef = BTXDrugUtility.GetAmphetamineChemical();
            if (btxDef == null && amphDef == null)
            {
                return false;
            }

            List<Map> maps = Find.Maps;
            for (int m = 0; m < maps.Count; m++)
            {
                Map map = maps[m];
                if (map?.mapPawns == null)
                {
                    continue;
                }

                List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
                if (colonists.Count == 0)
                {
                    continue;
                }

                string locationLabel = map.Parent?.LabelCap ?? map.Index.ToString();
                if (btxDef != null)
                {
                    EvaluateLocation(locationLabel, colonists, btxDef, isBtx: true, map, caravan: null);
                }
                if (amphDef != null)
                {
                    EvaluateLocation(locationLabel, colonists, amphDef, isBtx: false, map, caravan: null);
                }
            }

            List<Caravan> caravans = Find.WorldObjects?.Caravans;
            if (caravans != null)
            {
                for (int c = 0; c < caravans.Count; c++)
                {
                    Caravan caravan = caravans[c];
                    if (caravan == null || !caravan.IsPlayerControlled)
                    {
                        continue;
                    }

                    List<Pawn> pawns = caravan.PawnsListForReading;
                    if (pawns.Count == 0)
                    {
                        continue;
                    }

                    string locationLabel = caravan.LabelCap;
                    if (btxDef != null)
                    {
                        EvaluateLocation(locationLabel, pawns, btxDef, isBtx: true, map: null, caravan);
                    }
                    if (amphDef != null)
                    {
                        EvaluateLocation(locationLabel, pawns, amphDef, isBtx: false, map: null, caravan);
                    }
                }
            }

            if (affectedPawns.Count == 0)
            {
                return false;
            }

            return AlertReport.CulpritsAre(affectedPawns);
        }

        private void EvaluateLocation(
            string locationLabel,
            List<Pawn> pawns,
            ChemicalDef chemical,
            bool isBtx,
            Map map,
            Caravan caravan)
        {
            List<Pawn> dependents = new List<Pawn>();
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn p = pawns[i];
                if (p == null || p.Dead || !p.IsColonist)
                {
                    continue;
                }

                if (isBtx)
                {
                    if (BTXUtility.HasBTXDependency(p))
                    {
                        dependents.Add(p);
                    }
                }
                else
                {
                    if (BTXDrugUtility.HasActiveChemicalDependency(p, chemical, out _))
                    {
                        dependents.Add(p);
                    }
                }
            }

            if (dependents.Count == 0)
            {
                return;
            }

            int totalStock;
            if (map != null)
            {
                BTXDrugUtility.CountChemicalStockOnMap(map, chemical, out int carried, out int mapCount);
                totalStock = carried + mapCount;
            }
            else
            {
                BTXDrugUtility.CountChemicalStockInCaravan(caravan, chemical, out _, out totalStock);
            }

            int threshold = dependents.Count * StockPerDependentPawn;
            if (totalStock >= threshold)
            {
                return;
            }

            if (totalStock == 0)
            {
                anyDepleted = true;
            }

            string key = totalStock == 0
                ? "HD_Alert_RequiredDrugsDepleted_Line"
                : "HD_Alert_RequiredDrugsLow_Line";
            explanationBuilder.AppendLine(key.Translate(locationLabel, chemical.LabelCap, dependents.Count, totalStock));

            for (int i = 0; i < dependents.Count; i++)
            {
                if (!affectedPawns.Contains(dependents[i]))
                {
                    affectedPawns.Add(dependents[i]);
                }
            }
        }
    }

    public class Alert_HelodDrugDeficiency : Alert
    {
        private const float BtxCriticalSeverity = 0.60f;
        private const float DependencyCriticalSeverity = 4f;
        private const float BtxDaysToDeath = 10f;

        private readonly List<Pawn> deficientPawns = new List<Pawn>();
        private readonly StringBuilder explanationBuilder = new StringBuilder();
        private bool anyCritical;

        public Alert_HelodDrugDeficiency()
        {
            requireBiotech = true;
        }

        public override AlertPriority Priority => anyCritical ? AlertPriority.Critical : AlertPriority.High;

        public override string GetLabel()
        {
            return "HD_Alert_DrugDeficiency".Translate();
        }

        public override TaggedString GetExplanation()
        {
            return explanationBuilder.ToString().TrimEndNewlines();
        }

        public override AlertReport GetReport()
        {
            deficientPawns.Clear();
            explanationBuilder.Clear();
            anyCritical = false;

            if (Current.ProgramState != ProgramState.Playing)
            {
                return false;
            }

            HediffDef btxDeficiencyDef = DefDatabase<HediffDef>.GetNamedSilentFail("HD_BTXDeficiency");
            ChemicalDef amphDef = BTXDrugUtility.GetAmphetamineChemical();

            foreach (Pawn pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists)
            {
                if (pawn?.health?.hediffSet == null)
                {
                    continue;
                }

                bool addedPawn = false;
                if (btxDeficiencyDef != null)
                {
                    Hediff btxDef = pawn.health.hediffSet.GetFirstHediffOfDef(btxDeficiencyDef);
                    if (btxDef != null)
                    {
                        if (btxDef.Severity >= BtxCriticalSeverity)
                        {
                            anyCritical = true;
                        }

                        Need_Chemical btxNeed = BTXDrugUtility.GetBTXNeed(pawn);
                        string pct = btxNeed != null ? btxNeed.CurLevel.ToStringPercent() : "?";
                        float remainingDays = (1f - btxDef.Severity) * BtxDaysToDeath;
                        explanationBuilder.AppendLine(
                            "HD_Alert_DrugDeficiency_BTXLine".Translate(
                                pawn.LabelShortCap,
                                pct,
                                BTXDrugUtility.FormatDaysRemaining(remainingDays)));
                        addedPawn = true;
                    }
                }

                if (amphDef != null && BTXDrugUtility.HasActiveChemicalDependency(pawn, amphDef, out Hediff_ChemicalDependency amphDep)
                    && amphDep.Severity >= 1f)
                {
                    if (amphDep.Severity >= DependencyCriticalSeverity)
                    {
                        anyCritical = true;
                    }

                    explanationBuilder.AppendLine(
                        "HD_Alert_DrugDeficiency_DepLine".Translate(
                            pawn.LabelShortCap,
                            amphDef.LabelCap,
                            amphDep.LabelInBrackets));
                    addedPawn = true;
                }

                if (addedPawn)
                {
                    deficientPawns.Add(pawn);
                }
            }

            if (deficientPawns.Count == 0)
            {
                return false;
            }

            return AlertReport.CulpritsAre(deficientPawns);
        }
    }
}
