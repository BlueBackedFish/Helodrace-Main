using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace
{
    [DefOf]
    public static class HelodRefugeeJobDefOf
    {
        public static JobDef HD_RefugeeSteal;
        public static JobDef HD_RefugeeArson;
        public static JobDef HD_RefugeeSabotage;

        static HelodRefugeeJobDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(HelodRefugeeJobDefOf));
    }

    // Hidden until the first misdeed someone sees. Between misdeeds it waits a
    // long cooldown, and it only acts on a player home map while nobody is fighting.
    public sealed class Hediff_RefugeeTroublemaker : HediffWithComps
    {
        private const int CheckInterval = 250;

        private bool revealed;
        private int nextMisdeedTick = -1;
        private int checkTicks;

        public override bool Visible => revealed;

        public void Reveal() => revealed = true;

        public override void PostAdd(DamageInfo? dinfo)
        {
            base.PostAdd(dinfo);
            HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
            if (settings != null) Delay(settings.firstMisdeedDelayDays.RandomInRange);
        }

        private void Delay(float days)
        {
            nextMisdeedTick = (Find.TickManager?.TicksGame ?? 0) + (int)(days * GenDate.TicksPerDay);
        }

        public override void PostTickInterval(int delta)
        {
            base.PostTickInterval(delta);
            checkTicks += delta;
            if (checkTicks < CheckInterval) return;
            checkTicks = 0;
            if (nextMisdeedTick < 0 || Find.TickManager.TicksGame < nextMisdeedTick) return;
            HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
            if (settings == null || !HelodRefugeeMisdeeds.CanAct(pawn)) return;
            if (HelodRefugeeMisdeeds.TryStart(pawn, settings))
                Delay(settings.misdeedIntervalDays.RandomInRange);
            else
                Delay(settings.retryDelayDays);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref revealed, "revealed");
            Scribe_Values.Look(ref nextMisdeedTick, "nextMisdeedTick", -1);
        }
    }

    internal static class HelodRefugeeMisdeeds
    {
        internal static bool CanAct(Pawn pawn)
        {
            if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Downed || pawn.Drafted
                || pawn.InMentalState || pawn.IsPrisoner || !RestUtility.Awake(pawn)) return false;
            Map map = pawn.Map;
            if (!map.IsPlayerHome || GenHostility.AnyHostileActiveThreatToPlayer(map)) return false;
            if (pawn.CurJob != null && (pawn.CurJob.playerForced || IsMisdeed(pawn.CurJob.def))) return false;
            return pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving);
        }

        internal static bool IsMisdeed(JobDef def) =>
            def == HelodRefugeeJobDefOf.HD_RefugeeSteal || def == HelodRefugeeJobDefOf.HD_RefugeeArson
            || def == HelodRefugeeJobDefOf.HD_RefugeeSabotage;

        internal static bool TryStart(Pawn pawn, HelodRefugeeSettingsDef settings)
        {
            var kinds = new List<(JobDef def, float weight)>
            {
                (HelodRefugeeJobDefOf.HD_RefugeeSteal, settings.theftWeight),
                (HelodRefugeeJobDefOf.HD_RefugeeArson, settings.arsonWeight),
                (HelodRefugeeJobDefOf.HD_RefugeeSabotage, settings.sabotageWeight),
            };
            while (kinds.Count > 0)
            {
                var chosen = kinds.RandomElementByWeight(k => k.weight);
                kinds.Remove(chosen);
                Job job = MakeJob(pawn, chosen.def, settings);
                if (job == null) continue;
                pawn.jobs.StartJob(job, JobCondition.InterruptForced, null, false, true);
                return true;
            }
            return false;
        }

        private static Job MakeJob(Pawn pawn, JobDef def, HelodRefugeeSettingsDef settings)
        {
            if (def == HelodRefugeeJobDefOf.HD_RefugeeSteal)
            {
                Thing item = FindLoot(pawn, settings, out int count);
                if (item == null) return null;
                Job steal = JobMaker.MakeJob(def, item);
                steal.count = count;
                return steal;
            }
            Building target = def == HelodRefugeeJobDefOf.HD_RefugeeArson
                ? FindBuilding(pawn, b => b.FlammableNow && !b.IsBurning())
                : FindBuilding(pawn, b => b.TryGetComp<CompBreakdownable>() is CompBreakdownable c
                    ? !c.BrokenDown
                    : b.def.useHitPoints && b.HitPoints > b.MaxHitPoints / 2
                        && (b.def.building?.isSittable == true || b.def.IsBed || b.def.IsWorkTable));
            return target == null ? null : JobMaker.MakeJob(def, target);
        }

        private static Thing FindLoot(Pawn pawn, HelodRefugeeSettingsDef settings, out int count)
        {
            count = 0;
            Thing best = null;
            float bestValue = 0f;
            List<Thing> haulables = pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver);
            for (int i = 0; i < haulables.Count; i++)
            {
                Thing thing = haulables[i];
                if (!thing.Spawned || thing is Corpse || thing is MinifiedThing || !thing.IsInAnyStorage()) continue;
                float unit = thing.MarketValue;
                if (unit <= 0f || unit > settings.stealValueRange.max) continue;
                int take = System.Math.Min(thing.stackCount, (int)(settings.stealValueRange.max / unit));
                take = System.Math.Min(take, MassUtility.CountToPickUpUntilOverEncumbered(pawn, thing));
                float value = take * unit;
                if (take < 1 || value < settings.stealValueRange.min) continue;
                // Random tie-breaking keeps the thief from always going for the same shelf.
                value *= Rand.Range(0.6f, 1f);
                if (value <= bestValue || !pawn.CanReserveAndReach(thing, PathEndMode.ClosestTouch, Danger.Some)) continue;
                best = thing;
                bestValue = value;
                count = take;
            }
            return best;
        }

        private static Building FindBuilding(Pawn pawn, System.Predicate<Building> valid)
        {
            Map map = pawn.Map;
            List<Building> candidates = new List<Building>();
            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                if (!building.Spawned || !map.areaManager.Home[building.Position] || !valid(building)) continue;
                if (building == pawn.CurrentBed() || building == pawn.ownership?.OwnedBed) continue;
                candidates.Add(building);
            }
            candidates.Shuffle();
            for (int i = 0; i < candidates.Count; i++)
                if (pawn.CanReserveAndReach(candidates[i], PathEndMode.Touch, Danger.Some))
                    return candidates[i];
            return null;
        }

        internal static void Commit(Pawn pawn, JobDef def, Thing target, int count)
        {
            HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
            if (settings == null || target == null || target.Destroyed) return;
            bool discovered = Rand.Chance(DiscoveryChance(pawn, settings));
            string label = target.LabelShort;
            LookTargets look = new LookTargets(target);
            string keyBase;
            bool vanillaNotice = false;
            if (def == HelodRefugeeJobDefOf.HD_RefugeeSteal)
            {
                Thing taken = target.SplitOff(System.Math.Min(count, target.stackCount));
                label = taken.LabelNoCount;
                if (!pawn.inventory.innerContainer.TryAdd(taken))
                    GenPlace.TryPlaceThing(taken, pawn.Position, pawn.Map, ThingPlaceMode.Near);
                look = new LookTargets(pawn);
                keyBase = "HD_Refugee_Theft";
            }
            else if (def == HelodRefugeeJobDefOf.HD_RefugeeArson)
            {
                if (!FireUtility.TryStartFireIn(target.Position, target.Map, settings.arsonFireSize, pawn)) return;
                keyBase = "HD_Refugee_Arson";
            }
            else
            {
                CompBreakdownable breakdown = target.TryGetComp<CompBreakdownable>();
                vanillaNotice = breakdown != null;
                if (breakdown != null) breakdown.DoBreakdown();
                else target.TakeDamage(new DamageInfo(DamageDefOf.Blunt,
                    target.MaxHitPoints * settings.sabotageDamageFraction));
                keyBase = "HD_Refugee_Sabotage";
            }

            if (discovered)
            {
                (pawn.health.hediffSet.GetFirstHediffOfDef(settings.troublemakerHediff)
                    as Hediff_RefugeeTroublemaker)?.Reveal();
                Find.LetterStack.ReceiveLetter(
                    (keyBase + "CaughtLabel").Translate(pawn.Named("PAWN")),
                    (keyBase + "CaughtText").Translate(pawn.Named("PAWN"), label.Named("THING")),
                    LetterDefOf.NegativeEvent, new LookTargets(pawn));
            }
            // A breakdown already raises the vanilla breakdown message.
            else if (!vanillaNotice)
            {
                Messages.Message((keyBase + "Unseen").Translate(label.Named("THING")), look,
                    MessageTypeDefOf.NegativeEvent);
            }
        }

        private static float DiscoveryChance(Pawn pawn, HelodRefugeeSettingsDef settings)
        {
            int witnesses = 0;
            float radiusSquared = settings.witnessRadius * settings.witnessRadius;
            foreach (Pawn other in pawn.Map.mapPawns.FreeColonistsSpawned)
            {
                if (other == pawn || other.Downed || !RestUtility.Awake(other)) continue;
                if ((other.Position - pawn.Position).LengthHorizontalSquared > radiusSquared) continue;
                if (GenSight.LineOfSight(other.Position, pawn.Position, pawn.Map)) witnesses++;
            }
            return System.Math.Min(0.95f, settings.baseDiscoveryChance + witnesses * settings.discoveryChancePerWitness);
        }
    }

    public sealed class JobDriver_RefugeeMisdeed : JobDriver
    {
        private const TargetIndex TargetInd = TargetIndex.A;

        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.GetTarget(TargetInd), job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetInd);
            bool steal = job.def == HelodRefugeeJobDefOf.HD_RefugeeSteal;
            yield return Toils_Goto.GotoThing(TargetInd, steal ? PathEndMode.ClosestTouch : PathEndMode.Touch);
            int ticks = steal ? 90 : job.def == HelodRefugeeJobDefOf.HD_RefugeeArson ? 150 : 240;
            Toil work = Toils_General.Wait(ticks, TargetInd);
            work.handlingFacing = true;
            yield return work;
            yield return Toils_General.Do(() =>
                HelodRefugeeMisdeeds.Commit(pawn, job.def, job.GetTarget(TargetInd).Thing, job.count));
        }
    }
}
