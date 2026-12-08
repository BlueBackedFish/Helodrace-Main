using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Helodrace;
using Helodrace.RaidAI;
using RimWorld;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Tests.RaidAI;

// Cost of the doctrine raid AI against a vanilla raid of the same 24 pawns (N2R, design 14).
// Run once with -hdTacticalEngine=doctrine and once with -hdTacticalEngine=vanilla. Both runs
// spawn the same billets (1945 rifle squad + modern rifle squad, same PawnKinds and gear) under
// vanilla assault Lords against four invulnerable defenders, and capture DoSingleTick with the
// AgentMethodProfiler after a warmup.
// With -hdRaidAIPlatoon (Step 8): one 40-man Marine rifle platoon (6500 points) against six defenders instead.
// With -hdRaidAIPlatoon1945 (Step 12): one 41-man 1945 rifle platoon (3400 points) against six defenders instead.
// Every doctrine force keeps the deliberate attack (no mission auto-selection) so it assaults like the vanilla Lord.
public sealed class ProfileChecks : GameComponent
{
    public const int WarmupTicks = 300, SampleTicks = 1800;
    private bool started, complete, capturing, ending;
    private int startTick;
    private string output;
    private Map map;
    private static bool Platoon1945 => GenCommandLine.CommandLineArgPassed("hdRaidAIPlatoon1945");
    private static bool Platoon => !Platoon1945 && GenCommandLine.CommandLineArgPassed("hdRaidAIPlatoon");
    private static bool AnyPlatoon => Platoon || Platoon1945;
    private static string Label => Platoon1945 ? "raid-ai-p41-" : Platoon ? "raid-ai-p40-" : "raid-ai-n2r-";
    private static int Pawns => Platoon1945 ? 41 : Platoon ? 40 : 24;

    public ProfileChecks(Game game) { }

    private void Write(string text) => File.AppendAllText(Path.Combine(output, "profile.txt"), text + "\n");

    public override void GameComponentTick()
    {
        if (complete || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdRaidAIProfile", out output)) return;
        try
        {
            if (!started) { started = true; Setup(); return; }
            int tick = GenTicks.TicksGame;
            if (!capturing && tick >= startTick + WarmupTicks)
            {
                capturing = true;
                Profiler("Begin", Label + TacticalEngineSelection.EffectiveEngine, -1, Pawns, 3, true, 300.0, null, null, null, null);
                Write($"capture start tick {tick}");
            }
            else if (capturing && !ending && tick >= startTick + WarmupTicks + SampleTicks)
            {
                ending = true;
                Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
                int raiders = map.mapPawns.AllPawnsSpawned.Count(p => p.Faction != null && p.Faction != Faction.OfPlayer && !p.Dead && !p.Downed);
                Write($"capture end tick {tick}; raiders standing {raiders}; job loop errors {Patch_Checks_JobLoops.Count}");
            }
        }
        catch (Exception e)
        {
            complete = true; Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1);
        }
    }

    // The profiler only writes its capture between frames: end it from Update and wait for it.
    public override void GameComponentUpdate()
    {
        if (!ending || complete) return;
        Profiler("End");
        Type type = AccessTools.TypeByName("Helodrace.Profiling.AgentMethodProfiler");
        if ((bool)AccessTools.Property(type, "Capturing").GetValue(null)) return;
        complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0);
    }

    private static void Profiler(string name, params object[] args)
    {
        Type type = AccessTools.TypeByName("Helodrace.Profiling.AgentMethodProfiler") ?? throw new InvalidOperationException("No profiler.");
        MethodInfo method = AccessTools.Method(type, name) ?? throw new InvalidOperationException("No profiler " + name);
        method.Invoke(null, args.Length == 0 ? null : args);
    }

    private Faction Hostile(string defName)
    {
        Faction faction = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(defName));
        faction.TryAffectGoodwillWith(Faction.OfPlayer, -200, false, false);
        return faction;
    }

    private static IEnumerable<RaidBillet> Billets(RaidUnitDef unit)
    {
        foreach (RaidBillet billet in unit.billets)
            for (int i = 0; i < billet.count; i++) yield return billet;
        foreach (RaidChildUnit child in unit.children)
            for (int i = 0; i < child.count; i++)
                foreach (RaidBillet billet in Billets(child.unit)) yield return billet;
    }

    // Under the vanilla engine: the same billets and gear, generated without the doctrine registry.
    private List<Pawn> Plain(Faction faction, string unitDef)
    {
        var pawns = new List<Pawn>();
        foreach (RaidBillet billet in Billets(DefDatabase<RaidUnitDef>.GetNamed(unitDef)))
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(billet.pawnKind, faction, PawnGenerationContext.NonPlayer,
                map.Tile, forceGenerateNewPawn: true, mustBeCapableOfViolence: true, forceAddFreeWarmLayerIfNeeded: false));
            RaidForceGenerator.Equip(pawn, billet);
            pawns.Add(pawn);
        }
        return pawns;
    }

    private List<Pawn> Raid(Faction faction, float points, string unitDef)
    {
        if (GameComponent_RaidForces.Instance == null) return Plain(faction, unitDef);
        return PawnGroupMakerUtility.GeneratePawns(new PawnGroupMakerParms { groupKind = PawnGroupKindDefOf.Combat, faction = faction,
            points = points, raidStrategy = RaidStrategyDefOf.ImmediateAttack, tile = map.Tile }).ToList();
    }

    private void Setup()
    {
        map = Find.CurrentMap;
        DebugSettings.enableStoryteller = false;
        RaidPlaybooks.EnableAutoMissionSelection = false;
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "profile.txt"), $"Raid AI cost profile, engine={TacticalEngineSelection.EffectiveEngine}, {(Platoon1945 ? "41-man 1945 platoon" : Platoon ? "40-man platoon" : "two 12-man squads")}\n");
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList()) p.Destroy(DestroyMode.Vanish);
        foreach (IntVec3 c in CellRect.FromLimits(20, 40, 130, 130))
        {
            foreach (Thing t in c.GetThingList(map).ToList())
                if (!(t is Pawn) && !t.Destroyed && t.def.destroyable) t.Destroy(DestroyMode.Vanish);
            if (!c.Standable(map) || c.GetTerrain(map).IsWater) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
            map.roofGrid.SetRoof(c, null);
        }
        Checks.PatchOnce();
        int defenders = AnyPlatoon ? 6 : 4;
        for (int i = 0; i < defenders; i++)
        {
            Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, mustBeCapableOfViolence: true));
            p.equipment.DestroyAllEquipment();
            p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Gun_AssaultRifle")));
            GenSpawn.Spawn(p, new IntVec3(40, 0, (AnyPlatoon ? 55 : 65) + 10 * i), map);
            p.drafter.Drafted = true;
            Checks.Invulnerable.Add(p);
        }
        Faction low = Hostile("HD_HelodCivilLowFaction"), high = Hostile("HD_HelodCivilHighFaction");
        if (low.HostileTo(high)) low.SetRelationDirect(high, FactionRelationKind.Neutral, false);
        var raids = Platoon1945 ? new[] { (low, 3400f, "HD_RaidUnit_1945_RiflePlatoon", 65) }
            : Platoon ? new[] { (high, 6500f, "HD_RaidUnit_Marine_RiflePlatoon", 65) }
            : new[] { (low, 1500f, "HD_RaidUnit_1945_RifleSquad", 65), (high, 2000f, "HD_RaidUnit_Marine_RifleSquad", 90) };
        foreach ((Faction faction, float points, string unit, int z) in raids)
        {
            List<Pawn> pawns = Raid(faction, points, unit);
            int columns = AnyPlatoon ? 4 : 3;
            for (int i = 0; i < pawns.Count; i++) GenSpawn.Spawn(pawns[i], new IntVec3(100 + i % columns, 0, z + i / columns), map);
            LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction, false, false, false, false, false), map, pawns);
        }
        Write($"raiders {map.mapPawns.AllPawnsSpawned.Count(p => p.Faction != Faction.OfPlayer)}, doctrine forces {GameComponent_RaidForces.Instance?.Forces.Count ?? 0}");
        startTick = GenTicks.TicksGame;
        Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
    }
}
