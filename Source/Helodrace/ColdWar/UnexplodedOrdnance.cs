using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace
{
    /// <summary>
    /// Behaviour of an unexploded bomblet (Docs/Cluster_Munitions_and_White_Phosphorus.md). Chances are per event or
    /// per check (every <see cref="Building_UnexplodedOrdnance.CheckIntervalTicks"/>). Every figure is a game value [game].
    /// </summary>
    public sealed class UnexplodedOrdnanceExtension : DefModExtension
    {
        public DamageDef damageDef;
        public float blastRadius = 1.9f;
        public int blastDamage = 30;
        public float armorPenetration = 0.2f;
        public float chanceToStartFire;
        public SoundDef soundExplode;

        /// <summary>A pawn who does not know of it steps on it.</summary>
        public float stepChance = 0.5f;
        /// <summary>A colony pawn crossing a marked bomblet with care.</summary>
        public float knownStepChance = 0.02f;
        public float explosiveDamageChance = 0.6f;
        public float flameDamageChance = 0.3f;
        public float otherDamageChance = 0.2f;
        public float fireInCellChance = 0.25f;
        public float fireAdjacentChance = 0.04f;
        /// <summary>Per check, per pawn working (standing at a job) right next to an unmarked bomblet.</summary>
        public float nearbyWorkChance = 0.02f;

        public int disposeWorkTicks = 1500;
        /// <summary>Chance a disarming attempt sets it off, at construction skill 0 and 20.</summary>
        public float disposeFailChanceUnskilled = 0.08f;
        public float disposeFailChanceMaster = 0.005f;
        public int chargeWorkTicks = 360;
        public int chargeFuseTicks = 900;
        public float safeDistance = 12f;
    }

    [DefOf]
    public static class UnexplodedOrdnanceDefOf
    {
        public static DesignationDef HD_MarkUXO;
        public static DesignationDef HD_DisposeUXO;
        public static DesignationDef HD_DetonateUXO;
        public static JobDef HD_DisposeUXO_Job;
        public static JobDef HD_DetonateUXO_Job;

        static UnexplodedOrdnanceDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(UnexplodedOrdnanceDefOf));
        }
    }

    public static class UnexplodedOrdnanceUtility
    {
        public static bool CanLieAt(IntVec3 cell, Map map) =>
            cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null && cell.GetFirstBuilding(map) == null;

        public static bool HasDesignation(Thing thing, DesignationDef designation) =>
            thing?.MapHeld?.designationManager.DesignationOn(thing, designation) != null;

        public static void SetDesignation(Thing thing, DesignationDef designation, bool on)
        {
            DesignationManager manager = thing?.MapHeld?.designationManager;
            if (manager == null) return;
            Designation existing = manager.DesignationOn(thing, designation);
            if (on && existing == null) manager.AddDesignation(new Designation(thing, designation));
            else if (!on && existing != null) manager.RemoveDesignation(existing);
        }
    }

    /// <summary>
    /// An unexploded bomblet left by a cluster warhead. It is a factionless trap: whoever does not know of it may step
    /// on it, damage and fire can set it off, and work right beside it can disturb it. The player marks it (colonists
    /// then path around it and cross it with care), has it disarmed, or has a charge laid to blow it in place.
    /// </summary>
    public class Building_UnexplodedOrdnance : Building_Trap, IPathFindCostProvider
    {
        public const int CheckIntervalTicks = 120;
        // Fresh duds lie inside the blast of the bomblet that dropped them; they are not set off by it.
        private const int SettleTicks = 180;

        private int spawnTick = -1;
        private int fuseTicks = -1;
        private bool pendingDetonation;
        private bool detonating;
        private Thing pendingInstigator;

        public UnexplodedOrdnanceExtension Ordnance =>
            def.GetModExtension<UnexplodedOrdnanceExtension>() ?? fallback;
        private static readonly UnexplodedOrdnanceExtension fallback = new UnexplodedOrdnanceExtension();

        public bool Known => Spawned && (UnexplodedOrdnanceUtility.HasDesignation(this, UnexplodedOrdnanceDefOf.HD_MarkUXO)
            || UnexplodedOrdnanceUtility.HasDesignation(this, UnexplodedOrdnanceDefOf.HD_DisposeUXO)
            || UnexplodedOrdnanceUtility.HasDesignation(this, UnexplodedOrdnanceDefOf.HD_DetonateUXO) || ChargePlaced);

        public bool ChargePlaced => fuseTicks > 0;

        private bool KnownTo(Pawn pawn) => pawn != null && Known
            && (pawn.Faction == Faction.OfPlayer || pawn.HostFaction == Faction.OfPlayer);

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad) spawnTick = Find.TickManager.TicksGame;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref spawnTick, "uxoSpawnTick", -1);
            Scribe_Values.Look(ref fuseTicks, "uxoFuseTicks", -1);
            Scribe_Values.Look(ref pendingDetonation, "uxoPendingDetonation");
            Scribe_References.Look(ref pendingInstigator, "uxoPendingInstigator");
        }

        protected override float SpringChance(Pawn p)
        {
            UnexplodedOrdnanceExtension ordnance = Ordnance;
            float chance = KnownTo(p) ? ordnance.knownStepChance : ordnance.stepChance;
            // A small animal may not put its weight on it.
            return Math.Clamp(chance * Math.Clamp(p.BodySize, 0.3f, 1f), 0f, 1f);
        }

        // Building_Trap implements the interface without a virtual slot; re-implementing it routes the path finder here.
        public new ushort PathFindCostFor(Pawn p) => KnownTo(p) ? (ushort)800 : (ushort)0;
        public override ushort PathWalkCostFor(Pawn p) => KnownTo(p) ? (ushort)40 : (ushort)0;
        public override bool IsDangerousFor(Pawn p) => KnownTo(p);

        protected override void SpringSub(Pawn p) => Detonate(p);

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || detonating) return;
            if (pendingDetonation)
            {
                Detonate(pendingInstigator);
                return;
            }
            if (fuseTicks > 0 && --fuseTicks == 0)
            {
                Detonate(null);
                return;
            }
            if (this.IsHashIntervalTick(CheckIntervalTicks)) CheckSurroundings();
        }

        private bool Settling => spawnTick >= 0 && Find.TickManager.TicksGame - spawnTick < SettleTicks;

        private void CheckSurroundings()
        {
            UnexplodedOrdnanceExtension ordnance = Ordnance;
            Map map = Map;
            if (FireUtility.ContainsStaticFire(Position, map) && Rand.Chance(ordnance.fireInCellChance))
            {
                Detonate(null);
                return;
            }
            for (int i = 0; i < 8; i++)
            {
                IntVec3 cell = Position + GenAdj.AdjacentCells[i];
                if (!cell.InBounds(map)) continue;
                if (FireUtility.ContainsStaticFire(cell, map) && Rand.Chance(ordnance.fireAdjacentChance))
                {
                    Detonate(null);
                    return;
                }
                List<Thing> things = map.thingGrid.ThingsListAtFast(cell);
                for (int j = 0; j < things.Count; j++)
                {
                    if (things[j] is Pawn pawn && WorkingBeside(pawn) && !KnownTo(pawn)
                        && Rand.Chance(ordnance.nearbyWorkChance))
                    {
                        Detonate(pawn);
                        return;
                    }
                }
            }
        }

        // Digging, building, cutting or hauling next to it shakes the ground it lies on; walking past does not.
        private static bool WorkingBeside(Pawn pawn)
        {
            if (pawn.Downed || pawn.Dead || pawn.pather == null || pawn.pather.Moving) return false;
            Job job = pawn.CurJob;
            return job != null && job.def != JobDefOf.Wait && job.def != JobDefOf.Wait_Combat && job.def != JobDefOf.Goto
                && job.def != JobDefOf.Wait_MaintainPosture && job.def != JobDefOf.LayDown
                && job.def != UnexplodedOrdnanceDefOf.HD_DisposeUXO_Job && job.def != UnexplodedOrdnanceDefOf.HD_DetonateUXO_Job;
        }

        public override void PreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PreApplyDamage(ref dinfo, out absorbed);
            if (absorbed || detonating) return;
            if (Settling)
            {
                absorbed = true;
                return;
            }
            UnexplodedOrdnanceExtension ordnance = Ordnance;
            DamageDef damage = dinfo.Def;
            float chance = damage == null ? 0f
                : damage.isExplosive ? ordnance.explosiveDamageChance
                : damage == DamageDefOf.Flame || damage == DamageDefOf.Burn ? ordnance.flameDamageChance
                : damage.harmsHealth ? ordnance.otherDamageChance : 0f;
            if (!Rand.Chance(chance)) return;
            pendingDetonation = true;
            pendingInstigator = dinfo.Instigator;
            absorbed = true;
        }

        public void Detonate(Thing instigator)
        {
            if (detonating || !Spawned) return;
            detonating = true;
            Map map = Map;
            IntVec3 cell = Position;
            UnexplodedOrdnanceExtension ordnance = Ordnance;
            Destroy(DestroyMode.Vanish);
            GenExplosion.DoExplosion(cell, map, ordnance.blastRadius, ordnance.damageDef ?? DamageDefOf.Bomb, instigator,
                ordnance.blastDamage, ordnance.armorPenetration, ordnance.soundExplode,
                chanceToStartFire: ordnance.chanceToStartFire);
        }

        /// <summary>A disarming attempt at the end of the work; a slip sets it off.</summary>
        public void FinishDisposal(Pawn pawn)
        {
            if (!Spawned) return;
            UnexplodedOrdnanceExtension ordnance = Ordnance;
            int skill = pawn.skills?.GetSkill(SkillDefOf.Construction)?.Level ?? 0;
            float failChance = ordnance.disposeFailChanceUnskilled
                + (ordnance.disposeFailChanceMaster - ordnance.disposeFailChanceUnskilled) * Math.Clamp(skill / 20f, 0f, 1f);
            if (Rand.Chance(failChance))
            {
                Messages.Message("HD_UXO_DisposeFailed".Translate(pawn.LabelShort, pawn), new TargetInfo(Position, Map),
                    MessageTypeDefOf.NegativeEvent);
                Detonate(pawn);
                return;
            }
            Destroy(DestroyMode.Vanish);
        }

        public void PlaceCharge()
        {
            fuseTicks = Math.Max(1, Ordnance.chargeFuseTicks);
            UnexplodedOrdnanceUtility.SetDesignation(this, UnexplodedOrdnanceDefOf.HD_DetonateUXO, false);
            UnexplodedOrdnanceUtility.SetDesignation(this, UnexplodedOrdnanceDefOf.HD_DisposeUXO, false);
            UnexplodedOrdnanceUtility.SetDesignation(this, UnexplodedOrdnanceDefOf.HD_MarkUXO, true);
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string state = ChargePlaced
                ? "HD_UXO_ChargeFuse".Translate(fuseTicks.ToStringSecondsFromTicks()).ToString()
                : (Known ? "HD_UXO_Known" : "HD_UXO_Unknown").Translate().ToString();
            return text.NullOrEmpty() ? state : text + "\n" + state;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            if (ChargePlaced) yield break;

            yield return new Command_Toggle
            {
                defaultLabel = "HD_UXO_Mark".Translate(),
                defaultDesc = "HD_UXO_MarkDesc".Translate(),
                icon = ContentFinder<UnityEngine.Texture2D>.Get(UnexplodedOrdnanceDefOf.HD_MarkUXO.texturePath),
                isActive = () => UnexplodedOrdnanceUtility.HasDesignation(this, UnexplodedOrdnanceDefOf.HD_MarkUXO),
                toggleAction = () => UnexplodedOrdnanceUtility.SetDesignation(this, UnexplodedOrdnanceDefOf.HD_MarkUXO,
                    !UnexplodedOrdnanceUtility.HasDesignation(this, UnexplodedOrdnanceDefOf.HD_MarkUXO)),
            };
            yield return OrderToggle(UnexplodedOrdnanceDefOf.HD_DisposeUXO, UnexplodedOrdnanceDefOf.HD_DetonateUXO,
                "HD_UXO_Dispose", "HD_UXO_DisposeDesc");
            yield return OrderToggle(UnexplodedOrdnanceDefOf.HD_DetonateUXO, UnexplodedOrdnanceDefOf.HD_DisposeUXO,
                "HD_UXO_Detonate", "HD_UXO_DetonateDesc");
        }

        private Command_Toggle OrderToggle(DesignationDef order, DesignationDef other, string labelKey, string descKey) =>
            new Command_Toggle
            {
                defaultLabel = labelKey.Translate(),
                defaultDesc = descKey.Translate(),
                icon = ContentFinder<UnityEngine.Texture2D>.Get(order.texturePath),
                isActive = () => UnexplodedOrdnanceUtility.HasDesignation(this, order),
                toggleAction = () =>
                {
                    bool on = !UnexplodedOrdnanceUtility.HasDesignation(this, order);
                    UnexplodedOrdnanceUtility.SetDesignation(this, order, on);
                    if (on) UnexplodedOrdnanceUtility.SetDesignation(this, other, false);
                },
            };
    }

    public abstract class WorkGiver_UnexplodedOrdnance : WorkGiver_Scanner
    {
        protected abstract DesignationDef Order { get; }
        protected abstract JobDef OrderJob { get; }

        public override PathEndMode PathEndMode => PathEndMode.Touch;
        public override Danger MaxPathDanger(Pawn pawn) => Danger.Deadly;

        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) =>
            pawn.Map.designationManager.SpawnedDesignationsOfDef(Order).Select(designation => designation.target.Thing);

        public override bool ShouldSkip(Pawn pawn, bool forced = false) =>
            !pawn.Map.designationManager.AnySpawnedDesignationOfDef(Order);

        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) =>
            t is Building_UnexplodedOrdnance ordnance && !ordnance.ChargePlaced
            && UnexplodedOrdnanceUtility.HasDesignation(t, Order) && !t.IsBurning()
            && pawn.CanReserve(t, 1, -1, null, forced);

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => JobMaker.MakeJob(OrderJob, t);
    }

    public sealed class WorkGiver_DisposeUXO : WorkGiver_UnexplodedOrdnance
    {
        protected override DesignationDef Order => UnexplodedOrdnanceDefOf.HD_DisposeUXO;
        protected override JobDef OrderJob => UnexplodedOrdnanceDefOf.HD_DisposeUXO_Job;
    }

    public sealed class WorkGiver_DetonateUXO : WorkGiver_UnexplodedOrdnance
    {
        protected override DesignationDef Order => UnexplodedOrdnanceDefOf.HD_DetonateUXO;
        protected override JobDef OrderJob => UnexplodedOrdnanceDefOf.HD_DetonateUXO_Job;
    }

    public abstract class JobDriver_UnexplodedOrdnance : JobDriver
    {
        protected const TargetIndex OrdnanceInd = TargetIndex.A;
        protected Building_UnexplodedOrdnance Ordnance => job.GetTarget(OrdnanceInd).Thing as Building_UnexplodedOrdnance;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected Toil WorkOn(int ticks)
        {
            Toil work = Toils_General.Wait(Math.Max(1, ticks), OrdnanceInd);
            work.WithProgressBarToilDelay(OrdnanceInd);
            work.handlingFacing = true;
            work.tickAction = () => pawn.skills?.Learn(SkillDefOf.Construction, 0.06f);
            return work;
        }

        protected int ScaledTicks(int baseTicks) =>
            (int)(baseTicks / Math.Max(0.2f, pawn.GetStatValue(StatDefOf.ConstructionSpeed)));
    }

    public sealed class JobDriver_DisposeUXO : JobDriver_UnexplodedOrdnance
    {
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(OrdnanceInd);
            this.FailOn(() => !UnexplodedOrdnanceUtility.HasDesignation(Ordnance, UnexplodedOrdnanceDefOf.HD_DisposeUXO));
            yield return Toils_Goto.GotoThing(OrdnanceInd, PathEndMode.Touch);
            yield return WorkOn(ScaledTicks(Ordnance?.Ordnance.disposeWorkTicks ?? 1500));
            yield return Toils_General.Do(() => Ordnance?.FinishDisposal(pawn));
        }
    }

    public sealed class JobDriver_DetonateUXO : JobDriver_UnexplodedOrdnance
    {
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(OrdnanceInd);
            this.FailOn(() => Ordnance?.ChargePlaced != true
                && !UnexplodedOrdnanceUtility.HasDesignation(Ordnance, UnexplodedOrdnanceDefOf.HD_DetonateUXO));
            yield return Toils_Goto.GotoThing(OrdnanceInd, PathEndMode.Touch);
            yield return WorkOn(ScaledTicks(Ordnance?.Ordnance.chargeWorkTicks ?? 360));
            Toil place = Toils_General.Do(() =>
            {
                Building_UnexplodedOrdnance ordnance = Ordnance;
                ordnance?.PlaceCharge();
                job.SetTarget(TargetIndex.B, SafeCell(ordnance) is IntVec3 cell ? cell : pawn.Position);
            });
            yield return place;
            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);
            // Stay in cover until the charge fires; the job ends when the bomblet is gone.
            Toil cover = Toils_General.Wait((Ordnance?.Ordnance.chargeFuseTicks ?? 900) + 60, OrdnanceInd);
            yield return cover;
        }

        // Nearest reachable standing place at a safe distance from the charge.
        private IntVec3? SafeCell(Building_UnexplodedOrdnance ordnance)
        {
            if (ordnance == null) return null;
            float safe = ordnance.Ordnance.safeDistance;
            IntVec3 best = IntVec3.Invalid;
            float bestDistance = float.MaxValue;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(ordnance.Position, Math.Min(safe + 6f, GenRadial.MaxRadialPatternRadius - 1f), false))
            {
                if (ordnance.Position.DistanceTo(cell) < safe || !cell.InBounds(pawn.Map) || !cell.Standable(pawn.Map)) continue;
                float distance = pawn.Position.DistanceToSquared(cell);
                if (distance >= bestDistance || !pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly)) continue;
                best = cell;
                bestDistance = distance;
            }
            return best.IsValid ? best : null;
        }
    }
}
