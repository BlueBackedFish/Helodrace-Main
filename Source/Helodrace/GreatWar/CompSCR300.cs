using System.Collections.Generic;
using System.Linq;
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

        // A colonist on the map who can call on an SCR-300: the selected one first.
        public static bool TryFindOperator(Map map, out Pawn radioOperator, out CompSCR300 radio)
        {
            radioOperator = null;
            radio = null;
            if (map == null) return false;
            IEnumerable<Pawn> candidates = Find.Selector.SelectedPawns.Where(p => p.Map == map)
                .Concat(map.mapPawns.FreeColonistsSpawned);
            foreach (Pawn pawn in candidates)
            {
                if (pawn.Dead || pawn.Downed || pawn.apparel == null) continue;
                foreach (Apparel apparel in pawn.apparel.WornApparel)
                {
                    CompSCR300 comp = apparel.GetComp<CompSCR300>();
                    if (comp == null) continue;
                    radioOperator = pawn;
                    radio = comp;
                    return true;
                }
            }
            return false;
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

        public void Remember(SupportRequest request) => lastRequest = request;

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
                parent.def.uiIcon, lastRequest, Remember))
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

            Helodrace.Economy.GameComponent_CommercialUnionProtection protection =
                Helodrace.Economy.GameComponent_CommercialUnionProtection.Current;
            if (protection != null && protection.IsProtectionActive)
            {
                Command_Action fireSupport = new Command_Action
                {
                    defaultLabel = "HD_UnionProtection_FireSupport_Label".Translate(),
                    defaultDesc = "HD_UnionProtection_FireSupport_Desc".Translate(),
                    icon = parent.def.uiIcon,
                    action = () => protection.BeginFireSupportTargeting(wearer)
                };
                if (!protection.CanCallFireSupport(wearer, out string fireSupportDisabled))
                {
                    fireSupport.Disable(fireSupportDisabled);
                }
                yield return fireSupport;
            }

            if (protection != null && protection.AnyFreeInitialCaravanCallRemaining())
            {
                Command_Action initCaravan = new Command_Action
                {
                    defaultLabel = "HD_UnionProtection_InitialCaravan_Label".Translate(),
                    defaultDesc = "HD_UnionProtection_InitialCaravan_Desc".Translate(),
                    icon = TexCommand.DesirePower,
                    action = () =>
                    {
                        var options = new List<FloatMenuOption>();
                        foreach (TelegraphCompany company in TelegraphCompanies.CaravanCompanies)
                        {
                            if (!protection.HasFreeInitialCaravanCall(company))
                            {
                                continue;
                            }

                            TelegraphCompany selected = company;
                            options.Add(new FloatMenuOption(
                                TelegraphCompanies.Name(selected),
                                () =>
                                {
                                    if (!protection.TryRequestInitialCaravanViaRadio(wearer, selected, out string reason)
                                        && !string.IsNullOrEmpty(reason))
                                    {
                                        Messages.Message(reason, MessageTypeDefOf.RejectInput);
                                    }
                                }));
                        }

                        if (options.Count > 0)
                        {
                            Find.WindowStack.Add(new FloatMenu(options));
                        }
                    }
                };
                if (wearer.Map != null && SCR300RadioUtility.IsBlackout(wearer.Map))
                {
                    initCaravan.Disable("HD_SCR300_SolarFlare".Translate());
                }
                yield return initCaravan;
            }
        }
    }
}
