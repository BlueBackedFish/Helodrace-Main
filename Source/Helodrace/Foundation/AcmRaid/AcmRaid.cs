using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Foundation
{
    /// <summary>The Archotech Counter Measures a raid brings along, on its <see cref="RaidStrategyDef"/>.</summary>
    public sealed class AcmRaidExtension : DefModExtension
    {
        /// <summary>Apparel with a <see cref="CompProperties_TargetDenial"/>; optional.</summary>
        public ThingDef wornDevice;
        /// <summary>One wearer for every this many raiders, and at least one.</summary>
        public int raidersPerWornDevice = 12;
        public int maxWornDevices = 2;
        /// <summary>Building with a <see cref="CompProperties_AcmJammer"/> that raiders carry and set up; optional.</summary>
        public ThingDef jammer;
        public int jammers = 2;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (wornDevice != null && wornDevice.GetCompProperties<CompProperties_TargetDenial>() == null) yield return "wornDevice must have CompProperties_TargetDenial";
            if (jammer != null && jammer.GetCompProperties<CompProperties_AcmJammer>() == null) yield return "jammer must have CompProperties_AcmJammer";
            if (raidersPerWornDevice < 1) yield return "raidersPerWornDevice must be at least 1";
        }
    }

    /// <summary>The game's staged raid, with ACM equipment handed out to some of the raiders.</summary>
    public sealed class RaidStrategyWorker_AcmStage : RaidStrategyWorker_StageThenAttack
    {
        public override void MakeLords(IncidentParms parms, List<Pawn> pawns)
        {
            Equip(pawns);
            base.MakeLords(parms, pawns);
        }

        protected override LordJob MakeLordJob(IncidentParms parms, Map map, List<Pawn> pawns, int raidSeed)
        {
            IntVec3 stageLoc = RCellFinder.FindSiegePositionFrom(parms.spawnCenter.IsValid ? parms.spawnCenter : pawns[0].PositionHeld,
                map, allowRoofed: true, errorOnFail: false);
            return new LordJob_AcmStage(parms.faction, stageLoc.IsValid ? stageLoc : pawns[0].PositionHeld, raidSeed);
        }

        private void Equip(List<Pawn> pawns)
        {
            AcmRaidExtension acm = def.GetModExtension<AcmRaidExtension>();
            List<Pawn> free = pawns.Where(pawn => pawn.apparel != null && pawn.inventory != null && pawn != pawn.Faction?.leader).InRandomOrder().ToList();
            if (acm.jammer != null)
            {
                foreach (Pawn pawn in free.Take(acm.jammers).ToList())
                {
                    if (pawn.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(acm.jammer))) free.Remove(pawn);
                }
            }
            if (acm.wornDevice != null)
            {
                int count = Math.Clamp(pawns.Count / acm.raidersPerWornDevice, 1, Math.Max(1, acm.maxWornDevices));
                foreach (Pawn pawn in free.Where(pawn => ApparelUtility.HasPartsToWear(pawn, acm.wornDevice)).Take(count).ToList())
                {
                    pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(acm.wornDevice), dropReplacedApparel: false);
                }
            }
        }
    }

    /// <summary>
    /// Has the carried jammers set up: one where the raid gathers, the others once their carriers come near the colony.
    /// The screen effects of the raid are run by <see cref="MapComponent_AcmRaid"/>.
    /// </summary>
    public sealed class LordJob_AcmStage : LordJob_StageThenAttack
    {
        private const int CheckInterval = 90;
        private const float StageRange = 14f, ColonyRange = 26f;

        private bool stageJammed;

        public LordJob_AcmStage() { }

        public LordJob_AcmStage(Faction faction, IntVec3 stageLoc, int raidSeed) : base(faction, stageLoc, raidSeed) { }

        public override void LordJobTick()
        {
            base.LordJobTick();
            if (GenTicks.TicksGame % CheckInterval == 0) SetUpJammers();
        }

        private void SetUpJammers()
        {
            LordToil toil = lord.CurLordToil;
            bool staging = toil is LordToil_Stage;
            if (staging ? stageJammed : !(toil is LordToil_AssaultColony)) return;
            JobDef jobDef = DefDatabase<JobDef>.GetNamed("HD_SetUpAcmJammer");
            List<Pawn> pawns = lord.ownedPawns;
            if (staging && pawns.Any(pawn => pawn.CurJobDef == jobDef)) return;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn pawn = pawns[i];
                if (!pawn.Spawned || pawn.Downed || pawn.InMentalState || !pawn.Awake() || pawn.CurJobDef == jobDef) continue;
                Thing jammer = CompAcmJammer.CarriedBy(pawn);
                if (jammer == null || !(staging ? pawn.Position.InHorDistOf(toil.FlagLoc, StageRange) : NearColony(pawn))) continue;
                if (!CellFinder.TryFindRandomCellNear(pawn.Position, pawn.Map, 3, cell => CompAcmJammer.CanStandOn(jammer.def, cell, pawn.Map)
                    && pawn.CanReserveAndReach(cell, PathEndMode.Touch, Danger.Deadly), out IntVec3 spot)) continue;
                pawn.jobs.StartJob(JobMaker.MakeJob(jobDef, spot), JobCondition.InterruptForced);
                if (staging) return;
            }
        }

        private static bool NearColony(Pawn pawn)
        {
            foreach (Building building in pawn.Map.listerBuildings.allBuildingsColonist)
                if (building.Position.InHorDistOf(pawn.Position, ColonyRange)) return true;
            foreach (Pawn colonist in pawn.Map.mapPawns.FreeColonistsSpawned)
                if (colonist.Position.InHorDistOf(pawn.Position, ColonyRange)) return true;
            return false;
        }

        internal void JammerSetUp()
        {
            if (lord.CurLordToil is LordToil_Stage) stageJammed = true;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref stageJammed, "acmStageJammed");
        }
    }

    /// <summary>Puts the carried jammer down on target A, which starts it.</summary>
    public sealed class JobDriver_SetUpAcmJammer : JobDriver
    {
        private const int WorkTicks = 240;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOn(() => CompAcmJammer.CarriedBy(pawn) == null);
            yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Wait(WorkTicks, TargetIndex.A).WithProgressBarToilDelay(TargetIndex.A);
            yield return Toils_General.Do(() =>
            {
                Thing jammer = CompAcmJammer.CarriedBy(pawn);
                if (!CompAcmJammer.CanStandOn(jammer.def, TargetLocA, Map))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                pawn.inventory.innerContainer.Remove(jammer);
                jammer.SetFactionDirect(pawn.Faction);
                GenSpawn.Spawn(jammer, TargetLocA, Map);
                (pawn.GetLord()?.LordJob as LordJob_AcmStage)?.JammerSetUp();
            });
        }
    }
}
