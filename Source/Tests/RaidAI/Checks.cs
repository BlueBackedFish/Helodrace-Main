using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Helodrace;
using Helodrace.RaidAI;
using RimWorld;
using Verse;

namespace Helodrace.Tests.RaidAI;

// Actual-game audit of the doctrine raid AI, stage N1: complete-unit generation,
// billet gear, command succession and save/load on RimWorld 1.7.
public sealed class Checks : GameComponent
{
    private bool started, complete, load;
    private int phase, step, deadline;
    private string output, snapshot;
    private Map map;
    private RaidForce lowSquad, highSquad, lowPlatoon;
    private Pawn expected;

    public Checks(Game game) { }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref phase, "raidAIChecksPhase");
        Scribe_Values.Look(ref snapshot, "raidAIChecksSnapshot");
    }

    private void Write(string text) => File.AppendAllText(Path.Combine(output, "checks.txt"), text + "\n");
    private void Check(bool ok, string text) { if (!ok) throw new InvalidOperationException(text); Write("PASS: " + text); }
    private static void Body(Pawn p) { if (p.story != null && p.story.bodyType == null) p.story.bodyType = p.gender == Gender.Female ? BodyTypeDefOf.Female : BodyTypeDefOf.Male; }
    private static GameComponent_RaidForces Registry => GameComponent_RaidForces.Instance;

    public override void GameComponentTick()
    {
        if (complete || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdRaidAIChecks", out output)) return;
        try
        {
            if (!started)
            {
                started = true; map = Find.CurrentMap;
                if (phase == 0) Setup(); else AfterLoad();
                return;
            }
            Advance();
        }
        catch (Exception e) { Fail(e); }
    }

    public override void GameComponentUpdate()
    {
        if (!load) return;
        load = false; GameDataSaveLoader.LoadGame("HelodRaidAIChecks");
    }

    private Faction Hostile(string defName)
    {
        FactionDef def = DefDatabase<FactionDef>.GetNamed(defName);
        Faction faction = Find.FactionManager.FirstFactionOfDef(def);
        if (faction == null) { faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def)); Find.FactionManager.Add(faction); }
        faction.TryAffectGoodwillWith(Faction.OfPlayer, -200, false, false);
        faction.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Hostile, false);
        return faction;
    }

    private List<Pawn> Generate(Faction faction, float points, out RaidForce force)
    {
        var parms = new PawnGroupMakerParms { groupKind = PawnGroupKindDefOf.Combat, faction = faction, points = points,
            raidStrategy = RaidStrategyDefOf.ImmediateAttack, tile = map.Tile };
        // Through the real Harmony patch, as a raid incident does.
        List<Pawn> pawns = PawnGroupMakerUtility.GeneratePawns(parms).ToList();
        force = pawns.Count == 0 ? null : Registry.MemberOf(pawns[0])?.unit.force;
        return pawns;
    }

    private void Spawn(IEnumerable<Pawn> pawns, IntVec3 at)
    {
        foreach (Pawn p in pawns) { Body(p); GenSpawn.Spawn(p, CellFinder.StandableCellNear(at, map, 6), map); }
    }

    private static void Discard(IEnumerable<Pawn> pawns) { foreach (Pawn p in pawns) if (!p.Destroyed) p.Destroy(DestroyMode.Vanish); }
    private static RaidMember Billet(RaidUnit unit, string role) => unit.members.First(m => m.Role.defName == role);
    private static string Weapon(Pawn p) => p.equipment?.Primary?.def.defName ?? "";
    private static void Down(Pawn p) => HealthUtility.DamageUntilDowned(p, false);

    private void Setup()
    {
        DebugSettings.enableStoryteller = false;
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 doctrine raid AI audit (N1)\n");
        foreach (Corpse c in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>()) Body(c.InnerPawn);
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList()) { Body(p); p.Destroy(DestroyMode.Vanish); }

        // Engine isolation.
        Check(TacticalEngineSelection.Kind == TacticalEngineKind.Doctrine && Registry != null, "Command line selects the doctrine engine and its registry is installed");
        var prefixes = Harmony.GetPatchInfo(AccessTools.Method(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.GeneratePawns)))
            .Prefixes.Select(p => p.PatchMethod.DeclaringType.Name).ToList();
        Check(prefixes.Contains("Patch_RaidAI_GeneratePawns") && !prefixes.Contains("Patch_PawnGroupMaker_Organization"),
            "Only the doctrine generator patches raid pawn generation: " + string.Join(",", prefixes));
        Check(map.components.All(c => c.GetType().Name != "MapComponent_SquadAI"), "The older squad AI map component is not installed");

        Faction low = Hostile("HD_HelodCivilLowFaction"), high = Hostile("HD_HelodCivilHighFaction");
        // The test forces stand near each other; they must not fight.
        if (low.HostileTo(high)) low.SetRelationDirect(high, FactionRelationKind.Neutral, false);
        var incident = new IncidentParms { faction = low, target = map, points = 2000 };
        Check(!new Helodrace.Squads.RaidStrategyWorker_HelodSweep().CanUseWith(incident, PawnGroupKindDefOf.Combat), "Older sweep raids are unavailable under the doctrine engine");
        float lowMin = RaidStrategyDefOf.ImmediateAttack.Worker.MinimumPoints(low, PawnGroupKindDefOf.Combat);
        float highMin = RaidStrategyDefOf.ImmediateAttack.Worker.MinimumPoints(high, PawnGroupKindDefOf.Combat);
        Check(Math.Abs(lowMin - 1000f / 1.1f) < 0.5f && Math.Abs(highMin - 1960f / 1.1f) < 0.5f, $"Raid minimum points buy one complete squad (low={lowMin:0.0} high={highMin:0.0})");

        // 1945 squad: 12 billets, A/B/C material, gear.
        List<Pawn> pawns = Generate(low, 1500, out lowSquad);
        RaidUnit squad = lowSquad.roots.Single();
        Check(pawns.Count == 12 && squad.def.defName == "HD_RaidUnit_1945_RifleSquad" && squad.children.Count == 0
            && lowSquad.spent == 1000 && lowSquad.support == 500, $"1500pt 1945 raid: one 12-man squad, 500 support (pawns={pawns.Count} support={lowSquad.support})");
        Check(squad.members.Count(m => m.Role.defName == "HD_RaidRole_Scout") == 2 && squad.members.Count(m => m.Role.defName == "HD_RaidRole_Rifleman") == 4
            && Weapon(Billet(squad, "HD_RaidRole_AutomaticRifleman").pawn) == "HD_Gun_M1918A2HAR_Weapon",
            "1945 squad has two scouts, four riflemen and a BAR on the automatic rifleman");
        Check(squad.leader == Billet(squad, "HD_RaidRole_SquadLeader").pawn && squad.state == CommandState.Normal && !lowSquad.arrived,
            $"1945 squad leader leads before arrival (state={squad.state} leader={squad.leader?.LabelShort})");
        var unarmed = squad.members.Where(m => !m.pawn.inventory.innerContainer.Any(t => t.def.defName == "HD_Grenade_MKII")).Select(m => m.Role.defName).ToList();
        Check(unarmed.Count == 0, "Every 1945 squad member carries hand grenades; missing: " + string.Join(",", unarmed));
        Spawn(pawns, map.Center + new IntVec3(-20, 0, 0));

        // 1945 platoon: headquarters 5 + 3 squads; the radio messenger wears the SCR-300.
        pawns = Generate(low, 3400, out lowPlatoon);
        RaidUnit platoon = lowPlatoon.roots.Single();
        Check(pawns.Count == 41 && platoon.children.Count == 3 && platoon.children.All(c => c.members.Count == 12) && platoon.members.Count == 5,
            $"3400pt 1945 raid: 41-man platoon with 5 headquarters and 3 squads (pawns={pawns.Count})");
        Check(platoon.members.Count(m => m.pawn.apparel.WornApparel.Any(a => a.def.defName == "HD_Apparel_SCR300_Radio")) == 1, "One platoon messenger carries the SCR-300");
        Spawn(pawns, map.Center + new IntVec3(20, 0, 0));

        // Modern squad: leader, assistant, drone operator, three 3-man fireteams.
        pawns = Generate(high, 2000, out highSquad);
        squad = highSquad.roots.Single();
        Check(pawns.Count == 12 && squad.members.Count == 3 && squad.children.Count == 3 && squad.children.All(t => t.members.Count == 3)
            && Math.Abs(highSquad.support - 40) < 0.5f, $"2000pt modern raid: 12-man squad with three 3-man fireteams, 40 support (pawns={pawns.Count})");
        Pawn operatorPawn = Billet(squad, "HD_RaidRole_SquadSystemsOperator").pawn;
        var packed = operatorPawn.inventory.innerContainer.OfType<MinifiedThing>().Where(m => m.InnerThing?.def.defName == "HD_FPVDrone").ToList();
        Check(packed.Count == 2 && operatorPawn.inventory.innerContainer.Any(t => t.def.defName == "HD_FPVModule_TargetAcquisition")
            && operatorPawn.inventory.innerContainer.Any(t => t.def.defName == "HD_FPVFiberSpool"),
            "The squad systems operator carries two packed FPV drones, the target acquisition module and a fiber spool");
        RaidUnit alpha = squad.children[0];
        string ar = Weapon(Billet(alpha, "HD_RaidRole_AutomaticRifleman").pawn), gl = Weapon(Billet(alpha, "HD_RaidRole_Grenadier").pawn);
        Check(ar.Contains("M249") && gl.Length > 0 && Billet(alpha, "HD_RaidRole_Grenadier").pawn.inventory.innerContainer.Any(t => t.def.defName == "HD_40mmM381HE_Round"),
            $"Fireteam automatic rifleman has an M249 ({ar}); the grenadier carries 40mm rounds ({gl})");
        Spawn(pawns, map.Center + new IntVec3(0, 0, 20));

        pawns = Generate(high, 6500, out RaidForce highPlatoon);
        Check(pawns.Count == 40 && highPlatoon.roots.Single().members.Count == 4, $"6500pt modern raid: 40-man platoon (pawns={pawns.Count})");
        Discard(pawns);
        pawns = Generate(high, 20000, out RaidForce capped);
        Check(pawns.Count == 40 && Math.Abs(capped.support - 13500) < 0.5f, "20000pt modern raid is capped at one platoon; the rest is support");
        Discard(pawns);

        // Succession 1: 1945 squad leader goes down.
        RaidUnit low1 = lowSquad.roots.Single();
        Down(Billet(low1, "HD_RaidRole_SquadLeader").pawn);
        expected = Billet(low1, "HD_RaidRole_AssistantSquadLeader").pawn;
        step = 1; deadline = GenTicks.TicksGame + 600;
        Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
    }

    private void Advance()
    {
        int tick = GenTicks.TicksGame;
        if (tick > deadline) throw new InvalidOperationException($"Step {step} timed out:\n" + string.Join("\n", Registry.Forces.Select(RaidForceDebug.Describe)));
        RaidUnit low1 = lowSquad.roots.Single(), high1 = highSquad.roots.Single(), plt = lowPlatoon.roots.Single();
        switch (step)
        {
            case 1:
                // Confusion lasts the doctrine's 300 ticks before the assistant takes over.
                if (low1.state != CommandState.Acting) return;
                Check(low1.leader == expected && low1.confusedUntilTick < 0, "1945 squad: assistant squad leader takes over after the leader is downed");
                Down(expected);
                expected = low1.members.Where(m => lowSquad.CanLead(m.pawn) && m.Role.defName != "HD_RaidRole_SquadLeader" && m.Role.defName != "HD_RaidRole_AssistantSquadLeader")
                    .OrderByDescending(m => m.Role.authority).ThenBy(m => m.pawn.thingIDNumber).First().pawn;
                step = 2; deadline = tick + 600; return;
            case 2:
                // Wait for the downed assistant to be replaced (the state reads Acting throughout).
                if (low1.state != CommandState.Acting || low1.leader == Billet(low1, "HD_RaidRole_AssistantSquadLeader").pawn) return;
                Check(low1.leader == expected, $"1945 squad: with both leaders down the highest-authority member leads ({expected.LabelShort})");
                foreach (Hediff h in Billet(low1, "HD_RaidRole_SquadLeader").pawn.health.hediffSet.hediffs.ToList())
                    Billet(low1, "HD_RaidRole_SquadLeader").pawn.health.RemoveHediff(h);
                step = 3; deadline = tick + 300; return;
            case 3:
                if (low1.state != CommandState.Normal) return;
                Check(low1.leader == Billet(low1, "HD_RaidRole_SquadLeader").pawn, "1945 squad: the recovered squad leader takes command back");
                // Modern squad: leader down, and Alpha's team leader killed.
                Down(Billet(high1, "HD_RaidRole_SquadLeader").pawn);
                Billet(high1.children[0], "HD_RaidRole_FireteamLeader").pawn.Kill(null);
                step = 4; deadline = tick + 400; return;
            case 4:
                if (high1.state != CommandState.Acting || high1.children[0].state != CommandState.Acting) return;
                Check(high1.leader == Billet(high1, "HD_RaidRole_AssistantSquadLeader").pawn
                    && high1.children[0].leader == Billet(high1.children[0], "HD_RaidRole_AutomaticRifleman").pawn
                    && Billet(high1.children[0], "HD_RaidRole_FireteamLeader").pawn == null,
                    "Modern squad: assistant takes the squad, the automatic rifleman takes Alpha, the dead team leader's billet is vacant");
                // 1945 platoon: leader and platoon sergeant killed.
                Billet(plt, "HD_RaidRole_PlatoonLeader").pawn.Kill(null);
                Billet(plt, "HD_RaidRole_PlatoonSergeant").pawn.Kill(null);
                expected = Billet(plt, "HD_RaidRole_PlatoonGuide").pawn;
                step = 5; deadline = tick + 600; return;
            case 5:
                if (plt.state != CommandState.Acting) return;
                Check(plt.leader == expected && plt.children.All(c => c.state == CommandState.Normal),
                    "1945 platoon: the platoon guide leads after leader and sergeant die; squads keep their own leaders");
                Check(Registry.Forces.Count == 3, $"Forces whose pawns were all discarded are dropped (forces={Registry.Forces.Count})");
                snapshot = string.Join("\n", Registry.Forces.Select(RaidForceDebug.Describe));
                Write("Snapshot before save:\n" + snapshot);
                phase = 1; GameDataSaveLoader.SaveGame("HelodRaidAIChecks");
                load = true; complete = true; return;
        }
    }

    private void AfterLoad()
    {
        Check(TacticalEngineSelection.Kind == TacticalEngineKind.Doctrine && Registry != null, "Registry restored after load");
        // RimWorld's XML writer stores "\n" as "\r\n"; compare the text, not line endings.
        snapshot = snapshot.Replace("\r", "");
        string now = string.Join("\n", Registry.Forces.Select(RaidForceDebug.Describe));
        if (now != snapshot)
        {
            string[] before = snapshot.Split('\n'), after = now.Split('\n');
            for (int i = 0; i < Math.Max(before.Length, after.Length); i++)
            {
                string b = i < before.Length ? before[i] : "<none>", a = i < after.Length ? after[i] : "<none>";
                if (b != a) Write($"  line {i}: before [{b}] after [{a}]");
            }
        }
        Check(now == snapshot, "Forces, billets, command states, leaders and support points survive save/load");
        RaidForce force = Registry.Forces.First(f => f.roots[0].def.defName == "HD_RaidUnit_Marine_RifleSquad");
        RaidUnit squad = force.roots[0];
        Check(squad.state == CommandState.Acting && squad.children.All(c => c.parent == squad && c.force == force)
            && Registry.MemberOf(squad.leader)?.unit == squad, "Loaded tree links parents, force and the pawn index");
        Finish();
    }

    private void Finish() { complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0); }
    private void Fail(Exception e) { complete = true; Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }
}
