using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace
{
    public class WorkGiver_AdministerRequiredDrug : WorkGiver_Scanner
    {
        public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

        public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
        {
            if (pawn?.Map?.mapPawns == null)
            {
                yield break;
            }

            List<Pawn> colonists = pawn.Map.mapPawns.FreeColonistsSpawned;
            for (int i = 0; i < colonists.Count; i++)
            {
                yield return colonists[i];
            }

            List<Pawn> prisoners = pawn.Map.mapPawns.PrisonersOfColonySpawned;
            for (int i = 0; i < prisoners.Count; i++)
            {
                yield return prisoners[i];
            }
        }

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (t is not Pawn patient || patient == pawn || patient.Dead || !patient.Spawned)
            {
                return false;
            }

            if (!patient.Downed && !patient.InBed())
            {
                return false;
            }

            if (patient.IsForbidden(pawn) || !pawn.CanReserve(patient, 1, -1, null, forced))
            {
                return false;
            }

            ChemicalDef neededChemical = GetNeededChemical(patient);
            if (neededChemical == null)
            {
                return false;
            }

            Thing drug = BTXDrugUtility.FindBestChemicalDrugFor(pawn, patient, neededChemical, allowMap: true);
            return drug != null;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (t is not Pawn patient)
            {
                return null;
            }

            ChemicalDef neededChemical = GetNeededChemical(patient);
            if (neededChemical == null)
            {
                return null;
            }

            Thing drug = BTXDrugUtility.FindBestChemicalDrugFor(pawn, patient, neededChemical, allowMap: true);
            if (drug == null)
            {
                return null;
            }

            JobDef jobDef = DefDatabase<JobDef>.GetNamedSilentFail(BTXDrugUtility.AdministerJobDefName);
            if (jobDef == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(jobDef, drug, patient);
            job.count = 1;
            return job;
        }

        private static ChemicalDef GetNeededChemical(Pawn patient)
        {
            if (patient?.health?.hediffSet == null)
            {
                return null;
            }

            if (BTXUtility.HasBTXDependency(patient))
            {
                Need_Chemical btxNeed = BTXDrugUtility.GetBTXNeed(patient);
                if (btxNeed != null && btxNeed.CurLevel < BTXUtility.AutomaticRefillThreshold)
                {
                    return BTXDrugUtility.GetBTXChemical();
                }
            }

            List<Hediff> hediffs = patient.health.hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                if (hediffs[i] is Hediff_ChemicalDependency dep
                    && dep.chemical != null
                    && dep.ShouldSatify)
                {
                    return dep.chemical;
                }
            }

            return null;
        }
    }

    public class JobDriver_AdministerRequiredDrug : JobDriver
    {
        private const int AdministerDurationTicks = 120;

        private Thing Drug => job.GetTarget(TargetIndex.A).Thing;
        private Pawn Patient => (Pawn)job.GetTarget(TargetIndex.B).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(Patient, job, 1, -1, null, errorOnFailed))
            {
                return false;
            }

            Thing drug = Drug;
            if (drug != null && drug.Spawned && !pawn.Reserve(drug, job, 1, 1, null, errorOnFailed))
            {
                return false;
            }

            return true;
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.B);
            this.FailOn(() => Patient == null || Patient.Dead);

            bool drugInInventory = Drug != null && pawn.inventory?.innerContainer?.Contains(Drug) == true;
            if (!drugInInventory)
            {
                this.FailOnDestroyedNullOrForbidden(TargetIndex.A);
                yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
                yield return Toils_Haul.StartCarryThing(TargetIndex.A, putRemainderInQueue: false, subtractNumTakenFromJobCount: false);
            }

            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_General.WaitWith(TargetIndex.B, AdministerDurationTicks, useProgressBar: true, maintainPosture: true);

            Toil administer = ToilMaker.MakeToil("AdministerRequiredDrug");
            administer.initAction = () =>
            {
                Pawn patient = Patient;
                if (patient == null || patient.Dead)
                {
                    return;
                }

                Thing dose = null;
                if (pawn.carryTracker?.CarriedThing != null)
                {
                    Thing carried = pawn.carryTracker.CarriedThing;
                    dose = carried.stackCount > 1 ? carried.SplitOff(1) : carried;
                    if (dose == carried)
                    {
                        pawn.carryTracker.innerContainer.Remove(carried);
                    }
                }
                else
                {
                    Thing invDrug = Drug;
                    if (invDrug != null && pawn.inventory?.innerContainer?.Contains(invDrug) == true)
                    {
                        dose = invDrug.stackCount > 1 ? invDrug.SplitOff(1) : invDrug;
                        if (dose == invDrug)
                        {
                            pawn.inventory.innerContainer.Remove(invDrug);
                        }
                    }
                }

                if (dose != null && !dose.Destroyed)
                {
                    dose.Ingested(patient, 0f);
                }
            };
            administer.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return administer;
        }
    }
}
