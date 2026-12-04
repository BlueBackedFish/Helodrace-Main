using System.Collections.Generic;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.ModernWar
{
    public sealed class JobDriver_ModifyModularWeaponAtBench : JobDriver
    {
        private const TargetIndex BenchInd = TargetIndex.A;
        private const TargetIndex WeaponInd = TargetIndex.B;

        private Thing Bench => job.GetTarget(BenchInd).Thing;
        private Thing Weapon => job.GetTarget(WeaponInd).Thing;
        private CompModularWeaponWorkbench BenchComp =>
            Bench?.TryGetComp<CompModularWeaponWorkbench>();

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return BenchComp?.InstalledPartsBox != null
                && pawn.equipment?.Primary == Weapon
                && pawn.Reserve(Bench, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(BenchInd);
            this.FailOn(() => BenchComp?.InstalledPartsBox == null
                || pawn.equipment?.Primary != Weapon);

            yield return Toils_Goto.GotoThing(BenchInd, PathEndMode.InteractionCell);
            yield return new Toil
            {
                initAction = delegate
                {
                    Thing weapon = Weapon;
                    CompModularWeaponPartsBox box = BenchComp?.InstalledPartsBox;
                    if (!CompModularWeaponWorkbench.CanModifyAtBench(weapon) || box == null)
                    {
                        EndJobWith(JobCondition.Incompletable);
                        return;
                    }

                    pawn.pather.StopDead();
                    pawn.rotationTracker.FaceTarget(Bench);
                    Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
                    ModularWeaponWorkshopSession session = new ModularWeaponWorkshopSession(
                        Bench, new List<CompModularWeaponPartsBox> { box }, pawn);
                    CompModularWeaponNode root = weapon.TryGetComp<CompModularWeaponNode>();
                    Find.WindowStack.Add(root != null
                        ? new Dialog_ModularWeapon(root, session)
                        : new Dialog_GraphModularWeapon(
                            weapon.TryGetComp<CompGraphModularWeapon>(), session));
                },
                tickAction = delegate
                {
                    if (!Find.WindowStack.IsOpen<Dialog_ModularWeapon>()
                        && !Find.WindowStack.IsOpen<Dialog_GraphModularWeapon>())
                        ReadyForNextToil();
                },
                defaultCompleteMode = ToilCompleteMode.Never,
                handlingFacing = true
            };
        }
    }
}
