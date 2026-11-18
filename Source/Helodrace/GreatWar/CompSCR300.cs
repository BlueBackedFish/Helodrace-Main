using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace
{
    public static class SCR300RadioUtility
    {
        public static bool IsBlackout(Map map)
        {
            GameConditionDef solarFlare = DefDatabase<GameConditionDef>.GetNamedSilentFail("SolarFlare");
            return solarFlare != null && map?.gameConditionManager?.ConditionIsActive(solarFlare) == true
                || map?.GetComponent<Helodrace.Tactics.MapComponent_TacticalCommands>()?.PlayerRadioJammed == true;
        }

        public static bool HasLineOfSight(Pawn radioOperator, Map map, IntVec3 cell)
        {
            return radioOperator == null || (radioOperator.Spawned && radioOperator.Map == map
                && cell.InBounds(map) && GenSight.LineOfSight(radioOperator.Position, cell, map, true));
        }
    }

    public sealed class CompProperties_SCR300 : CompProperties
    {
        public CompProperties_SCR300()
        {
            compClass = typeof(CompSCR300);
        }
    }

    public sealed class CompSCR300 : ThingComp
    {
        private SupportRequest lastRequest;

        private Pawn Wearer => (parent.ParentHolder as Pawn_ApparelTracker)?.pawn;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Deep.Look(ref lastRequest, "lastSupportRequest");
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra())
            {
                yield return gizmo;
            }

            Pawn wearer = Wearer;
            if (wearer == null || wearer.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            foreach (Gizmo gizmo in SupportRadioMenu.Gizmos(new SupportRadioSource(wearer),
                parent.def.uiIcon, lastRequest, request => lastRequest = request))
            {
                yield return gizmo;
            }

            MapComponent_HelodCasSupport casComponent = wearer.Map?
                .GetComponent<MapComponent_HelodCasSupport>();
            if (casComponent?.HasActiveStrike(wearer) == true)
            {
                Command_Action cancelCas = new Command_Action
                {
                    defaultLabel = "HD_CAS_Cancel_Label".Translate(),
                    defaultDesc = "HD_CAS_Cancel_Desc".Translate(),
                    icon = TexCommand.ClearPrioritizedWork,
                    action = () => casComponent.TryCancelStrike(wearer)
                };
                if (!casComponent.CanCancelStrike(wearer, out string cancelRejection))
                {
                    cancelCas.Disable(cancelRejection);
                }
                yield return cancelCas;
            }
        }
    }
}
