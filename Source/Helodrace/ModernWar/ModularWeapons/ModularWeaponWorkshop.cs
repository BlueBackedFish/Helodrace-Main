using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace Helodrace.ModernWar
{
    public sealed class CompProperties_ModularWeaponPartsBox : CompProperties
    {
        public CompProperties_ModularWeaponPartsBox()
        {
            compClass = typeof(CompModularWeaponPartsBox);
        }
    }

    /// <summary>A parts box: a weapon workbench needs one installed before it can modify weapons.</summary>
    public sealed class CompModularWeaponPartsBox : ThingComp
    {
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;

            if (parent.Spawned)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_ModularPartsBox_InsertAtBench".Translate(),
                    defaultDesc = "HD_ModularPartsBox_InsertAtBenchDesc".Translate(),
                    icon = parent.def.uiIcon,
                    action = QueueInstallJob
                };
            }
        }

        private void QueueInstallJob()
        {
            Map map = parent.Map;
            if (map == null || !parent.Spawned) return;

            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(
                "HD_InsertModularWeaponPartsBox");
            if (jobDef == null)
            {
                Log.ErrorOnce("Helodrace: parts-box insertion JobDef is missing.", 73852104);
                return;
            }

            ThingDef benchDef = DefDatabase<ThingDef>.GetNamedSilentFail("HD_GunSmithTable");
            Pawn chosenPawn = null;
            Thing chosenBench = null;
            float bestDistance = float.MaxValue;
            if (benchDef != null)
            {
                foreach (Thing bench in map.listerThings.ThingsOfDef(benchDef))
                {
                    if (bench?.Spawned != true || bench.Faction != Faction.OfPlayer
                        || bench.TryGetComp<CompModularWeaponWorkbench>() == null
                        || bench.TryGetComp<CompModularWeaponWorkbench>().InstalledPartsBox != null)
                        continue;

                    foreach (Pawn worker in map.mapPawns.FreeColonistsSpawned)
                    {
                        if (worker.Drafted || worker.Downed
                            || worker.WorkTagIsDisabled(WorkTags.Hauling)
                            || !worker.health.capacities.CapableOf(PawnCapacityDefOf.Moving)
                            || !worker.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                            || parent.IsForbidden(worker) || bench.IsForbidden(worker)
                            || !worker.CanReserveAndReach(parent,
                                PathEndMode.ClosestTouch, Danger.Some)
                            || !worker.CanReserveAndReach(bench,
                                PathEndMode.InteractionCell, Danger.Some))
                            continue;

                        float distance = worker.Position.DistanceToSquared(parent.Position)
                            + parent.Position.DistanceToSquared(bench.Position);
                        if (distance >= bestDistance) continue;
                        bestDistance = distance;
                        chosenPawn = worker;
                        chosenBench = bench;
                    }
                }
            }

            if (chosenPawn == null)
            {
                Messages.Message("HD_ModularPartsBox_NoInstallJob".Translate(),
                    parent, MessageTypeDefOf.RejectInput, false);
                return;
            }

            Job job = JobMaker.MakeJob(jobDef, parent, chosenBench);
            job.count = 1;
            if (!chosenPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc))
                Messages.Message("HD_ModularPartsBox_NoInstallJob".Translate(),
                    parent, MessageTypeDefOf.RejectInput, false);
        }
    }

    public sealed class CompProperties_ModularWeaponWorkbench : CompProperties
    {
        public CompProperties_ModularWeaponWorkbench()
        {
            compClass = typeof(CompModularWeaponWorkbench);
        }
    }

    public sealed class CompModularWeaponWorkbench : ThingComp, IThingHolder
    {
        private ThingOwner<Thing> partsBoxes;

        public CompModularWeaponPartsBox InstalledPartsBox
        {
            get
            {
                EnsureContainer();
                return partsBoxes.Count > 0
                    ? partsBoxes[0].TryGetComp<CompModularWeaponPartsBox>()
                    : null;
            }
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            EnsureContainer();
            return partsBoxes;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            EnsureContainer();
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, partsBoxes);
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            EnsureContainer();
            partsBoxes.ExposeData();
        }

        public override void PostDestroy(DestroyMode mode, Map previousMap)
        {
            EnsureContainer();
            if (previousMap != null && partsBoxes.Count > 0)
            {
                Thing box = partsBoxes.Take(partsBoxes[0], 1);
                if (box != null)
                    GenPlace.TryPlaceThing(box, parent.Position, previousMap, ThingPlaceMode.Near);
            }
            base.PostDestroy(mode, previousMap);
        }

        private void EnsureContainer()
        {
            if (partsBoxes == null)
                partsBoxes = new ThingOwner<Thing>(this, false, LookMode.Deep);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;

            Command_Action command = new Command_Action
            {
                defaultLabel = "HD_ModularWeaponBench_Command".Translate(),
                defaultDesc = "HD_ModularWeaponBench_CommandDesc".Translate(),
                icon = parent.def.uiIcon,
                action = OpenWeaponMenu
            };
            if (InstalledPartsBox == null)
                command.Disable("HD_ModularWeaponBench_NoPartsBox".Translate());
            else if (AvailableWeaponOwners().Count == 0)
                command.Disable("HD_ModularWeaponBench_NoWeapon".Translate());
            yield return command;

            if (InstalledPartsBox != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_ModularWeaponBench_RemoveBox".Translate(),
                    icon = InstalledPartsBox.parent.def.uiIcon,
                    action = RemovePartsBox
                };
            }
        }

        public bool TryInstallPartsBox(Thing box)
        {
            EnsureContainer();
            if (parent.Map == null || InstalledPartsBox != null
                || box == null || box.Destroyed || box.Spawned
                || box.TryGetComp<CompModularWeaponPartsBox>() == null
                || box.ParentHolder != null) return false;
            return partsBoxes.TryAdd(box, false);
        }

        private void RemovePartsBox()
        {
            EnsureContainer();
            if (partsBoxes.Count == 0 || parent.Map == null) return;
            Thing box = partsBoxes.Take(partsBoxes[0], 1);
            if (box != null)
                GenPlace.TryPlaceThing(box, parent.Position, parent.Map, ThingPlaceMode.Near);
        }

        private void OpenWeaponMenu()
        {
            Find.WindowStack.Add(new Dialog_ModularWeaponSelection(this));
        }

        internal Thing BenchThing => parent;

        internal bool QueueModificationJob(Pawn owner)
        {
            if (owner?.Map != parent.Map || InstalledPartsBox == null) return false;
            Thing weapon = owner.equipment?.Primary;
            if (!CanModifyAtBench(weapon)
                || !owner.CanReserveAndReach(parent,
                    PathEndMode.InteractionCell, Danger.Some))
                return false;

            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(
                "HD_ModifyModularWeaponAtBench");
            if (jobDef == null) return false;
            Job job = JobMaker.MakeJob(jobDef, parent, weapon);
            return owner.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }

        internal List<Pawn> AvailableWeaponOwners()
        {
            Map map = parent.Map;
            if (map == null) return new List<Pawn>();
            return map.mapPawns.FreeColonistsSpawned
                .Where(pawn => !pawn.Drafted && !pawn.Downed
                    && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving)
                    && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                    && !parent.IsForbidden(pawn)
                    && pawn.CanReserveAndReach(parent,
                        PathEndMode.InteractionCell, Danger.Some))
                .Where(pawn => CanModifyAtBench(pawn.equipment?.Primary))
                .OrderBy(pawn => pawn.LabelShortCap.ToString())
                .ToList();
        }

        /// <summary>A weapon whose frame can be modified; it is modified only at this bench.</summary>
        internal static bool CanModifyAtBench(Thing weapon)
        {
            ModularGraph.GraphWeaponFrameDef frame = weapon?.TryGetComp<ModularGraph.CompGraphModularWeapon>()?.Frame;
            return frame != null && frame.moddable;
        }
    }

    /// <summary>One modification session: the worker, the bench and the parts box it started with.</summary>
    public sealed class ModularWeaponWorkshopSession
    {
        private readonly Thing bench;
        private readonly CompModularWeaponPartsBox box;
        private readonly Pawn worker;

        public ModularWeaponWorkshopSession(Thing bench, CompModularWeaponPartsBox box, Pawn worker)
        {
            this.bench = bench;
            this.box = box;
            this.worker = worker;
        }

        /// <summary>The worker still holds this weapon beside the bench with the same parts box installed.</summary>
        public bool IsValidFor(Thing weapon)
            => box != null && worker != null
                && bench?.Spawned == true && worker.Spawned
                && worker.Map == bench.Map
                && weapon != null && worker.equipment?.Primary == weapon
                && worker.Position.InHorDistOf(bench.Position, 2.5f)
                && bench.TryGetComp<CompModularWeaponWorkbench>()?.InstalledPartsBox == box;
    }
}
