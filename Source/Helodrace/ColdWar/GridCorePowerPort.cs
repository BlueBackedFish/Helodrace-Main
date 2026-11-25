using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>GridCore Energy power port. Supplies its rated output while the colony's GridCore contract
    /// is in force and meters what it delivers for the weekly bill.</summary>
    public class CompPowerPlantGridCore : CompPowerPlant
    {
        private const int MeterInterval = 250;
        private const float TicksPerHour = 2500f;

        protected override float DesiredPowerOutput
            => GameComponent_VesenicaCompanies.Instance?.GridCoreSupplyFailure == null ? base.DesiredPowerOutput : 0f;

        public override void CompTick()
        {
            base.CompTick();
            if (PowerOutput > 0f && parent.IsHashIntervalTick(MeterInterval))
            {
                GameComponent_VesenicaCompanies.Instance?.RecordGridCoreUsage(PowerOutput * MeterInterval / TicksPerHour);
            }
        }

        public override string CompInspectStringExtra()
        {
            string text = base.CompInspectStringExtra();
            GameComponent_VesenicaCompanies companies = GameComponent_VesenicaCompanies.Instance;
            if (companies == null) return text;
            string line = companies.GridCoreSupplyFailure ?? "HD_GridCore_Port_Supplying".Translate(
                GameComponent_VesenicaCompanies.PlanLabel(companies.GridCorePlan), companies.GridCorePeriodUsageKWh.ToString("0.0")).ToString();
            return text.NullOrEmpty() ? line : text + "\n" + line;
        }
    }
}
