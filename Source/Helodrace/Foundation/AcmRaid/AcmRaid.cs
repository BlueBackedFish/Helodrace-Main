using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Foundation
{
    /// <summary>The Archotech Counter Measure a raid brings along, on its <see cref="RaidStrategyDef"/>.</summary>
    public sealed class AcmRaidExtension : DefModExtension
    {
        /// <summary>Apparel with a <see cref="CompProperties_TargetDenial"/>, worn by the carriers.</summary>
        public ThingDef device;
        /// <summary>One carrier for every this many raiders, and at least one.</summary>
        public int raidersPerDevice = 12;
        public int maxDevices = 2;
        /// <summary>Cells around a carrier that the screen effect hides.</summary>
        public float jamRadius = 7f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (device?.GetCompProperties<CompProperties_TargetDenial>() == null) yield return "device must be apparel with CompProperties_TargetDenial";
            if (raidersPerDevice < 1) yield return "raidersPerDevice must be at least 1";
        }
    }

    /// <summary>The game's staged raid, with some raiders carrying a running device.</summary>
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
            return new LordJob_AcmStage(def, parms.faction, stageLoc.IsValid ? stageLoc : pawns[0].PositionHeld, raidSeed);
        }

        private void Equip(List<Pawn> pawns)
        {
            AcmRaidExtension acm = def.GetModExtension<AcmRaidExtension>();
            int count = Math.Clamp(pawns.Count / acm.raidersPerDevice, 1, Math.Max(1, acm.maxDevices));
            foreach (Pawn pawn in pawns.Where(pawn => pawn.apparel != null && pawn != pawn.Faction?.leader
                && ApparelUtility.HasPartsToWear(pawn, acm.device)).InRandomOrder().Take(count).ToList())
            {
                pawn.apparel.Wear((Apparel)ThingMaker.MakeThing(acm.device), dropReplacedApparel: false);
            }
        }
    }

    /// <summary>
    /// Runs the ACM screen effects, and is the only thing in play that does: they are on while a raider of this group stands
    /// with a running device, and end once every carrier is down, dead or gone. The effects are not saved; the first ticks
    /// after loading or after returning to the map start them again.
    /// </summary>
    public sealed class LordJob_AcmStage : LordJob_StageThenAttack
    {
        private const int UpdateInterval = 15;
        /// <summary>Longer than the interval, so the feed runs through and dies by itself when nobody renews it.</summary>
        private const int FeedTicks = 60;

        private RaidStrategyDef strategy;
        private readonly List<(Pawn carrier, int jam)> jams = new List<(Pawn carrier, int jam)>();

        public LordJob_AcmStage() { }

        public LordJob_AcmStage(RaidStrategyDef strategy, Faction faction, IntVec3 stageLoc, int raidSeed) : base(faction, stageLoc, raidSeed)
        {
            this.strategy = strategy;
        }

        public override void LordJobTick()
        {
            base.LordJobTick();
            if (GenTicks.TicksGame % UpdateInterval == 0) UpdateScreen();
        }

        private void UpdateScreen()
        {
            for (int i = jams.Count - 1; i >= 0; i--)
            {
                if (TargetDenial.IsProtected(jams[i].carrier) && lord.ownedPawns.Contains(jams[i].carrier) && AcmScreen.JamActive(jams[i].jam)) continue;
                AcmScreen.StopJam(jams[i].jam);
                jams.RemoveAt(i);
            }
            Map map = Map;
            if (map != Find.CurrentMap) return;
            bool running = false;
            List<Pawn> pawns = lord.ownedPawns;
            for (int i = 0; i < pawns.Count; i++)
            {
                if (!TargetDenial.IsProtected(pawns[i])) continue;
                running = true;
                if (HasJam(pawns[i])) continue;
                int jam = AcmScreen.JamAround(map, pawns[i], strategy?.GetModExtension<AcmRaidExtension>()?.jamRadius ?? 7f);
                if (jam != 0) jams.Add((pawns[i], jam));
            }
            if (running) AcmScreen.StartFeed(map, FeedTicks);
        }

        private bool HasJam(Pawn pawn)
        {
            for (int i = 0; i < jams.Count; i++)
                if (jams[i].carrier == pawn) return true;
            return false;
        }

        public override void Cleanup()
        {
            base.Cleanup();
            for (int i = 0; i < jams.Count; i++) AcmScreen.StopJam(jams[i].jam);
            jams.Clear();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref strategy, "acmStrategy");
        }
    }
}
