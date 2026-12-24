using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Helodrace;
using Helodrace.RaidAI;
using Helodrace.Tactics;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Tests.RaidAI;

// Actual-game audit of the doctrine raid AI on RimWorld 1.7.
// N1: complete-unit generation, billet gear, command succession and save/load.
// N2R: squad tactics on top of vanilla autonomy: contact drill as Duty changes,
// DangerMemory in the avoid grid, fatal funnels, and save/load mid-contact.
// Step 3: SuppressionService, built-in suppression and the CE adapter boundary.
// Step 4: TacticalTerrain sectors (N5) and squad maneuver (N6), 1945 vs Marine.
// Step 5: platoon brain (N7: COA, control measures, local combat power) and autonomous withdrawal (N10).
// Step 6: fire control (N8: fire superiority, assault signal, restrictive fire line) and room clearing (N11).
// Step 7: Marine FPV drone operations (N9: honest aerial recon, jamming vs fiber, approved hardpoint strike).
// Step 8: a hostile drone leaves the player's fog alone, drone state survives save/load, the debug overlay draws.
// Step 9: squad-directed smoke and frag orders (one carrier, cooldowns, friendly safety, doctrine hurdle) and their throw node.
// Step 10: mission playbooks (N12: doctrine eligibility, mission will, patrol, outpost, sabotage, ambush) and honest, delayed support fire.
// Step 12: deterministic mission auto-selection by doctrine, and a hostile force's radio jamming on comms and wireless drones.
// Step 13: the decision overlay (mod setting, decision tags, real GUI label pass) and the stalling fixes (flank arrival, patrol review, stale Move, pinned in the open).
// Step 14: pre-breach stack-up (exposure cone, wall-shoulder slots, Forming -> Prep peek and frag -> Execute together, withdrawal and timeout aborts).
// Step 15: no freeze when the player shoots first (close in out of range or sight, blind hold recovery), the Marine sledgehammer, the solo breacher leash.
// Step 16: orders replace the Lord's wall bashing, the walled-colony stack-up and breach without contact, the drone operator follows, no fire line without an objective.
// Step 17: reflexes under fire (duck to cover, buddies, emergency smoke), no halt on a trap, cover-first orders, the 1945 sledgehammer without a walk lockout, the perimeter wall breach.
public sealed class Checks : GameComponent
{
    private bool started, complete, load;
    private int phase, step, deadline, loadTick, lowId, highId, corridorId, hitTick, orderTick, funnelTick, watchUntil, planForceId;
    private string output, snapshot, planSnapshot, droneSnapshot;
    private Map map;
    private RaidForce lowSquad, highSquad, lowPlatoon;
    private Pawn expected, shooter, roomShooter, lowHit, highHit;
    private IntVec3 lowHitCell = IntVec3.Invalid, lowHitPos, highHitPos;
    private List<int> n1Ids = new List<int>();
    // Corridor squad members that had not entered the funnel when it was marked.
    private List<Pawn> outsideAtFunnel = new List<Pawn>();
    private readonly HashSet<Pawn> enteredFunnel = new HashSet<Pawn>();
    private int holdsReplaced, holdsStale;
    private readonly HashSet<Pawn> corridorHit = new HashSet<Pawn>();

    // Test shooters take no damage, so contact lasts across save/load.
    internal static readonly HashSet<Pawn> Invulnerable = new HashSet<Pawn>();
    // The corridor scene's walls take no damage: a wall shot down would open a real way round the funnel.
    internal static readonly HashSet<Thing> FixedWalls = new HashSet<Thing>();
    // The passage as it was marked: a funnel growing over a member standing beside it is not him walking in.
    private readonly HashSet<IntVec3> markedFunnel = new HashSet<IntVec3>();
    private int seededStep = -1;
    private static bool patched;

    public Checks(Game game) { }

    // Each scene draws its pawns and shots from its own seed, whatever ran before it.
    private static void Reseed(string scene) => Rand.Seed = GenText.StableStringHash(CheckSeed.Value + "/" + scene);

    public override void ExposeData()
    {
        Scribe_Values.Look(ref phase, "raidAIChecksPhase");
        Scribe_Values.Look(ref snapshot, "raidAIChecksSnapshot");
        Scribe_Values.Look(ref planSnapshot, "raidAIChecksPlanSnapshot");
        Scribe_Values.Look(ref planForceId, "raidAIChecksPlanForce");
        Scribe_Values.Look(ref droneSnapshot, "raidAIChecksDroneSnapshot");
        Scribe_Collections.Look(ref n1Ids, "raidAIChecksN1", LookMode.Value);
        Scribe_Values.Look(ref lowId, "raidAIChecksLow");
        Scribe_Values.Look(ref highId, "raidAIChecksHigh");
        Scribe_Values.Look(ref corridorId, "raidAIChecksCorridor");
        Scribe_Values.Look(ref lowHitCell, "raidAIChecksLowHitCell", IntVec3.Invalid);
        Scribe_References.Look(ref shooter, "raidAIChecksShooter");
        Scribe_References.Look(ref roomShooter, "raidAIChecksRoomShooter");
        Scribe_Collections.Look(ref outsideAtFunnel, "raidAIChecksOutside", LookMode.Reference);
        n1Ids ??= new List<int>();
        outsideAtFunnel ??= new List<Pawn>();
    }

    internal static void PatchOnce()
    {
        if (patched) return;
        patched = true;
        new Harmony("helodrace.tests.raidai").PatchAll(typeof(Checks).Assembly);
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
        // The checks never pause. A burst of errors mid-run (a pawn name the namer cannot make) left
        // the game paused with the log window open and the checks stalled for good: run on.
        if (started && !complete && !load && Find.TickManager.Paused) Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
        // The game speed stops at a hundred ticks a second here; the checks wait for ticks, not for frames. The GUI check
        // alone needs the picture.
        for (int i = 0; i < 30 && started && !complete && !load && !guiChecking && !LongEventHandler.AnyEventNowOrWaiting; i++)
            Find.TickManager.DoSingleTick();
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
    // Down for good: from wounds alone some were on their feet again before the succession was through.
    private static void Down(Pawn p)
    {
        HealthUtility.DamageUntilDowned(p, false);
        if (!p.Dead) p.health.AddHediff(HediffDefOf.Anesthetic).Severity = 1f;
    }

    private void Setup()
    {
        // The fixed scenes below expect a deliberate attack; Step 12 checks the auto selection on its own.
        RaidPlaybooks.EnableAutoMissionSelection = false;
        DebugSettings.enableStoryteller = false;
        Reseed("setup");
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 doctrine raid AI audit (N1, N2)\n");
        Write("Seed: " + CheckSeed.Value);
        foreach (Corpse c in map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>()) Body(c.InnerPawn);
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList()) { Body(p); p.Destroy(DestroyMode.Vanish); }
        // The scenes stand on open ground: a ruin, a cliff or a pond of the generated map beside one changes what the squads
        // decide, and it is another one on every map.
        Clear(CellRect.WholeMap(map));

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
            && lowSquad.spent == 1000 && lowSquad.supportPoints == 500, $"1500pt 1945 raid: one 12-man squad, 500 support (pawns={pawns.Count} support={lowSquad.supportPoints})");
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
            && Math.Abs(highSquad.supportPoints - 40) < 0.5f, $"2000pt modern raid: 12-man squad with three 3-man fireteams, 40 support (pawns={pawns.Count})");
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
        Check(pawns.Count == 40 && Math.Abs(capped.supportPoints - 13500) < 0.5f, "20000pt modern raid is capped at one platoon; the rest is support");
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
        if (tick > deadline) throw new InvalidOperationException($"Step {step} timed out:\n" + string.Join("\n", Registry.Forces.Select(RaidForceDebug.Describe))
            + "\n" + string.Join("\n", Registry.Forces.Select(RaidForceDebug.DescribeOrders)));
        if (step >= 10) { AdvanceN2R(tick); return; }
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
                n1Ids = Registry.Forces.Select(f => f.id).ToList();
                SetupContact();
                return;
        }
    }

    // ---- N2R: squad tactics on top of vanilla autonomy ----

    private const int ShooterX = 30, LowZ = 48, HighZ = 72;
    // Corridor fixture: a 1-wide corridor east into a closed room with a shooter.
    private const int CorridorX0 = 150, CorridorX1 = 162, CorridorZ = 205, RoomX1 = 172;
    private RaidForce Force(int id) => Registry.Forces.FirstOrDefault(f => f.id == id);
    private static IEnumerable<RaidMember> Present(RaidForce force) =>
        force.AllMembers.Where(m => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed);
    private static bool Ours(Pawn p) => RaidDuties.IsDoctrineDuty(p.mindState.duty?.def);
    private MapComponent_RaidDanger Danger => MapComponent_RaidDanger.For(map);

    private void Clear(CellRect rect)
    {
        var before = new HashSet<Pawn>(map.mapPawns.AllPawnsSpawned);
        foreach (IntVec3 c in rect)
        {
            if (!c.InBounds(map)) continue;
            foreach (Thing t in c.GetThingList(map).ToList())
            {
                if (t is Pawn || t.Destroyed) continue;
                if (t.def.destroyable) t.Destroy(DestroyMode.Vanish);
                // A steam geyser cannot be destroyed, and stood in the middle of a test room.
                else t.DeSpawn();
            }
            if (!c.Standable(map) || c.GetTerrain(map).IsWater) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
            map.roofGrid.SetRoof(c, null);
        }
        // Whatever sat in a casket or a nest that went away with the rest.
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList())
            if (!before.Contains(p) && !p.Destroyed) p.Destroy(DestroyMode.Vanish);
    }

    // What is left of the live scenes stands about or is on its way somewhere, and a friendly near a target or bound for
    // it rightly keeps the grenades in the pouches: everybody stops in the far corner, wild animals go off the map.
    private void Scene(string name)
    {
        ClearTheStage();
        Reseed(name);
    }

    private void ClearTheStage()
    {
        CellRect corner = CellRect.FromLimits(4, 4, 15, 15);
        Clear(corner);
        int n = 0;
        foreach (Pawn p in map.mapPawns.AllPawnsSpawned.ToList())
        {
            if (p.Faction == null || !p.RaceProps.Humanlike) p.Destroy(DestroyMode.Vanish);
            else
            {
                p.jobs?.StopAll();
                p.pather?.StopDead();
                Teleport(p, new IntVec3(corner.minX + n % corner.Width, 0, corner.minZ + n++ / corner.Width % corner.Height));
            }
        }
    }

    private void Wall(int x, int z)
    {
        Thing wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog);
        GenSpawn.Spawn(wall, new IntVec3(x, 0, z), map);
    }

    private Pawn Shooter(IntVec3 at)
    {
        Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, mustBeCapableOfViolence: true));
        Body(p);
        p.equipment.DestroyAllEquipment();
        p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Gun_AssaultRifle")));
        GenSpawn.Spawn(p, at, map);
        p.drafter.Drafted = true;
        Invulnerable.Add(p);
        return p;
    }

    private List<Pawn> SpawnSquad(Faction faction, float points, int x, int z, IntVec3 lordPoint, float defendRadius, out RaidForce force)
    {
        List<Pawn> pawns = Generate(faction, points, out force);
        for (int i = 0; i < pawns.Count; i++)
        {
            Body(pawns[i]);
            GenSpawn.Spawn(pawns[i], new IntVec3(x + i % 2, 0, z - 3 + i / 2), map);
        }
        LordMaker.MakeNewLord(faction, new LordJob_DefendPoint(lordPoint, 3f, defendRadius, false, false), map, pawns);
        return pawns;
    }

    private void SetupContact()
    {
        PatchOnce();
        Check(DefDatabase<ThinkTreeDef>.GetNamed("Humanlike").thinkRoot.subNodes.All(n => n.GetType().Namespace != "Helodrace.RaidAI"),
            "No doctrine node in the Humanlike tree: pawns choose jobs with vanilla nodes only");
        Clear(CellRect.FromLimits(ShooterX - 5, LowZ - 15, 70, HighZ + 15));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        // Both squads walk west toward the shooter's side under a vanilla defend-point Lord.
        SpawnSquad(low, 1500, 60, LowZ, new IntVec3(42, 0, LowZ), 28f, out RaidForce lowForce);
        SpawnSquad(high, 2000, 60, HighZ, new IntVec3(42, 0, HighZ), 28f, out RaidForce highForce);
        lowId = lowForce.id; highId = highForce.id;
        Write($"N2R contact squads: 1945 force #{lowId}, modern force #{highId}");
        step = 10; deadline = GenTicks.TicksGame + 400; hitTick = GenTicks.TicksGame + 150;
    }

    // The scenes about members under orders last longer than a contact is remembered: units in contact stay in it.
    private static void KeepContact(RaidForce force, int tick)
    {
        foreach (RaidUnit u in force.AllUnits)
            if (u.contactState != UnitContactState.None) u.lastContactTick = tick;
    }

    private void AdvanceN2R(int tick)
    {
        if (seededStep != step) { seededStep = step; Reseed("step " + step); }
        RaidForce lowForce = Force(lowId), highForce = Force(highId);
        switch (step)
        {
            case 10:
            {
                if (tick < hitTick) return;
                foreach (RaidForce force in new[] { lowForce, highForce })
                {
                    var members = Present(force).ToList();
                    Check(members.Count == 12 && members.All(m => (m.order == RaidOrder.None && !Ours(m.pawn) || RaidDrones.IsOperatorPost(m)) && m.pawn.mindState.duty != null
                            && m.pawn.TryGetAvoidGrid(out AvoidGrid _)),
                        $"{force.doctrine.defName}: out of contact all 12 (but a drone operator at his post) follow the Lord's vanilla duty, and the Lord uses the avoid grid");
                }
                shooter = Shooter(new IntVec3(ShooterX, 0, (LowZ + HighZ) / 2));
                hitTick = tick;
                lowHit = Present(lowForce).First(m => m.Role.defName == "HD_RaidRole_Rifleman").pawn;
                highHit = Present(highForce).First(m => m.Role.defName == "HD_RaidRole_AutomaticRifleman").pawn;
                // This hit starts the contact: whatever the squads met on the way is over.
                foreach (RaidUnit u in lowForce.AllUnits.Concat(highForce.AllUnits))
                {
                    if (u.contactState != UnitContactState.None) Write($"Contact before the first hit: {u.def.defName} since {u.contactTick}, decision due {u.decisionDueTick}, threat {u.threatCell}");
                    u.contactState = UnitContactState.None; u.contactTick = u.lastContactTick = u.decisionDueTick = -1; u.threatCell = IntVec3.Invalid;
                }
                // The hit team can return the fire: from beyond its reach the drill rightly closes in instead of supporting (Step 15 has that case).
                int back = 0;
                foreach (RaidMember m in Registry.MemberOf(highHit).unit.members.Where(m => m.pawn != null && m.pawn.Spawned && !m.pawn.Downed))
                    if (!m.pawn.Position.InHorDistOf(shooter.Position, RaidSquadBrain.EngageRange - 4f)) Teleport(m.pawn, new IntVec3(ShooterX + 20, 0, HighZ - 2 + back++));
                lowHitCell = lowHit.Position; lowHitPos = lowHit.Position; highHitPos = highHit.Position;
                foreach (Pawn p in new[] { lowHit, highHit })
                    p.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 4f, 0f, -1f, shooter));
                step = 11; deadline = tick + 200; return;
            }
            case 11:
            {
                // Before the modern team leader's 45-tick delay: nobody stopped the hit pawns.
                if (tick < hitTick + 30) return;
                foreach (Pawn p in new[] { lowHit, highHit })
                {
                    RaidMember m = Registry.MemberOf(p);
                    // Vanilla itself may re-pick a fight Job on damage; it must come from a vanilla node, not this mod.
                    Check(m.order == RaidOrder.None && !Ours(p) && p.CurJob != null && p.CurJob.jobGiver?.GetType().Namespace != "Helodrace.RaidAI",
                        $"{p.LabelShort} hit at tick {hitTick}: no forced stop, still on the Lord's vanilla duty ({p.mindState.duty?.def.defName}/{p.CurJobDef?.defName} from {p.CurJob.jobGiver?.GetType().Name})");
                }
                Check(map.avoidGrid[lowHitCell] > 0, $"The hit cell is painted into the vanilla avoid grid ({map.avoidGrid[lowHitCell]})");
                step = 12; deadline = tick + 400; orderTick = -1; return;
            }
            case 12:
            {
                // Modern: the hit team's leader turns it into a fire base after 45 ticks, other teams move to a flank.
                RaidUnit team = Registry.MemberOf(highHit).unit;
                var hitTeam = team.members.Where(m => m.pawn != null && !m.pawn.Dead && !m.pawn.Downed).ToList();
                if (!hitTeam.All(m => m.order == RaidOrder.Support)) return;
                int delay = hitTeam.Min(m => m.orderTick) - hitTick;
                Check(delay >= 45 && delay < 120 && hitTeam.All(m => m.pawn.mindState.duty.def == RaidDutyDefOf.HD_RaidSupport),
                    $"Modern hit team: its leader changes the team to HD_RaidSupport {delay} ticks after the hit");
                var flank = team.parent.children.Where(t => t != team).SelectMany(t => t.members).Where(m => m.pawn != null && m.pawn.Spawned && !m.pawn.Downed).ToList();
                Check(flank.Count > 0 && flank.Any(m => m.order == RaidOrder.Move && m.pawn.mindState.duty.def == RaidDutyDefOf.HD_RaidMove)
                        || flank.Any(m => m.unit.InContact(tick)),
                    "Modern teams not in contact move to a flank (HD_RaidMove): " + string.Join(",", flank.Select(m => m.order).Distinct()));
                Check(lowForce.roots[0].lastDecisionTick < hitTick, "The 1945 squad is still waiting for its slower squad leader");
                step = 13; deadline = tick + 300; return;
            }
            case 13:
            {
                // 1945: after the squad leader's delay (90 ticks, Step 17) the whole squad holds around its position.
                var members = Present(lowForce).ToList();
                // A member stopped before a funnel holds too, before the leader has decided anything.
                orderTick = lowForce.roots[0].lastDecisionTick;
                if (orderTick < hitTick || !members.Any(m => m.order == RaidOrder.Hold)) return;
                int reaction = lowForce.doctrine.contactReactionTicks;
                Check(reaction == 90 && reaction > highForce.doctrine.contactReactionTicks && orderTick - hitTick >= reaction,
                    $"1945 squad leader decides {orderTick - hitTick} ticks after the first hit (doctrine {reaction}, slower than the Marine {highForce.doctrine.contactReactionTicks})");
                Check(members.All(m => m.order == RaidOrder.Hold && m.pawn.mindState.duty.def == RaidDutyDefOf.HD_RaidHold
                        || m.order == RaidOrder.None && Danger.InFunnel(lowForce.faction, m.pawn.Position)),
                    "1945 squad: every member outside a funnel gets HD_RaidHold where it stands");
                // Move and wait Jobs were replaced at once; shooting Jobs keep running until they end.
                var stale = members.Where(m => m.order == RaidOrder.Hold && m.pawn.CurJob != null && m.pawn.CurJob.startTick < m.orderTick && RaidDuties.IsMoveOrWait(m.pawn, m.pawn.CurJob)
                    && !m.pawn.CurJob.playerForced && m.pawn.CurJob.jobGiverThinkTree != m.pawn.thinker.ConstantThinkTree)
                    .Select(m => $"{m.pawn.LabelShort}:{m.pawn.CurJobDef.defName} from {m.pawn.CurJob.jobGiver?.GetType().Name}/{m.pawn.CurJob.jobGiverThinkTree?.defName} at {m.pawn.CurJob.startTick}").ToList();
                int evasion = members.Count(m => m.pawn.CurJob != null && m.pawn.CurJob.jobGiverThinkTree == m.pawn.thinker.ConstantThinkTree);
                int kept = members.Count(m => m.order == RaidOrder.Hold && m.pawn.CurJob != null && m.pawn.CurJob.startTick < m.orderTick);
                Check(stale.Count == 0, $"Duty change replaces move/wait Jobs at once ({members.Count - kept} replaced, {kept} fighting or evasion ({evasion}) Jobs kept, order tick {orderTick}); stale: " + string.Join(",", stale));
                Check(lowForce.roots[0].contactState == UnitContactState.AwaitingOrders, "1945 contact drill state: awaiting the squad leader");
                // Step 14 looks at hitTick + 400, whatever tick the (now faster) 1945 decision came on.
                step = 14; deadline = Math.Max(tick, hitTick + 400) + 300; return;
            }
            case 14:
            {
                // Not frozen: the hit pawns kept fighting or moving on their own.
                if (tick < hitTick + 400) return;
                foreach ((Pawn p, IntVec3 at) in new[] { (lowHit, lowHitPos), (highHit, highHitPos) })
                    if (!p.Dead && !p.Downed)
                        Check(p.mindState.lastAttackTargetTick >= hitTick || p.Position != at,
                            $"{p.LabelShort} kept fighting or moving after the hit (attacked={p.mindState.lastAttackTargetTick >= hitTick} moved={p.Position != at})");
                // Withdraw is the one order that applies immediately, also to fighting Jobs.
                RaidUnit squad = highForce.roots[0];
                int withdrawTick = tick;
                RaidSquadBrain.OrderUnit(squad, RaidOrder.Withdraw, new IntVec3(68, 0, HighZ), 3f, tick);
                var members = Present(highForce).ToList();
                var late = members.Where(m => m.pawn.CurJob == null || m.pawn.CurJob.startTick < withdrawTick).Select(m => m.pawn.LabelShort).ToList();
                Check(members.All(m => m.pawn.mindState.duty.def == RaidDutyDefOf.HD_RaidWithdraw) && late.Count == 0,
                    "Withdraw replaces every member's Job at once; late: " + string.Join(",", late));
                Write(RaidForceDebug.DescribeOrders(lowForce) + RaidForceDebug.DescribeOrders(highForce));
                SetupCorridor();
                return;
            }
            case 15:
            {
                // Wait for the corridor funnel.
                RaidForce corridor = Force(corridorId);
                FatalFunnel funnel = Danger.Funnels.FirstOrDefault(f => f.faction == corridor.faction
                    && f.cells.Contains(new IntVec3(CorridorX1 - 3, 0, CorridorZ)));
                if (funnel == null)
                {
                    // Deterministic fire down the corridor: the first member to enter its line of fire and the one behind
                    // him are hit at once, while the column is still outside; the room shooter's aim is random.
                    RaidMember first = Present(corridor).FirstOrDefault(m => m.pawn.Position.z == CorridorZ
                        && m.pawn.Position.x >= CorridorX0 + 3 && m.pawn.Position.x <= CorridorX1);
                    if (first != null && corridorHit.Count == 0)
                    {
                        RaidMember second = Present(corridor).Where(m => m != first && !RaidDrones.IsOperatorPost(m)).OrderBy(m => m.pawn.Position.DistanceToSquared(first.pawn.Position)).First();
                        Teleport(second.pawn, first.pawn.Position + IntVec3.West);
                        foreach (RaidMember m in new[] { first, second })
                        {
                            corridorHit.Add(m.pawn);
                            m.pawn.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 6f, 0f, -1f, roomShooter));
                        }
                    }
                    // Trace for the evidence file: where the column is and what danger it has met.
                    if (tick % 120 == 0)
                        Write($"tick {tick}: marks near corridor={Danger.Marks.Count(m => m.faction == corridor.faction && m.cell.x >= CorridorX0 - 10 && m.kind != DangerKind.FireLine)} funnels={Danger.Funnels.Count} near: {string.Join(";", Danger.Funnels.Where(f => f.cells.Any(c => c.x >= CorridorX0 - 10)).Select(f => f.faction.Name + "/" + f.cells.Count + "/" + f.cells.First() + "-" + f.cells.Last()))} marks: {string.Join(";", Danger.Marks.Where(m => m.cell.x >= CorridorX0 - 10 && m.kind != DangerKind.FireLine).Select(m => m.kind + "@" + m.cell.x + "," + m.cell.z + "#" + m.victimId))} "
                            + string.Join(" ", Present(corridor).Select(m => $"{m.pawn.Position.x},{m.pawn.Position.z}:{m.order}{(m.funnelHold ? "F" : "")}:{m.pawn.CurJobDef?.defName}")));
                    return;
                }
                funnelTick = tick;
                markedFunnel.Clear(); markedFunnel.UnionWith(funnel.cells);
                HashSet<IntVec3> cells = Danger.FunnelCells(corridor.faction);
                outsideAtFunnel = Present(corridor).Where(m => !cells.Contains(m.pawn.Position) && m.pawn.Position.x < CorridorX0).Select(m => m.pawn).ToList();
                Write($"Funnel marked at tick {tick}: {funnel.cells.Count} cells, {outsideAtFunnel.Count} members outside");
                Check(outsideAtFunnel.Count >= 3, $"Most of the corridor squad was still outside when the funnel was marked ({outsideAtFunnel.Count})");
                step = 16; deadline = tick + 1100; watchUntil = tick + 900; return;
            }
            case 16:
            {
                // The second and later members do not walk into the funnel one by one.
                KeepContact(Force(corridorId), tick);
                HashSet<IntVec3> cells = Danger.FunnelCells(Force(corridorId).faction);
                foreach (Pawn p in outsideAtFunnel)
                    if (p.Spawned && markedFunnel.Contains(p.Position) && enteredFunnel.Add(p)) WriteEntry(p, tick);
                if (tick < watchUntil) return;
                Check(enteredFunnel.Count <= 1, $"After the funnel was marked, {enteredFunnel.Count} of {outsideAtFunnel.Count} outside members entered it within 900 ticks");
                var outsideNow = outsideAtFunnel.Where(p => p.Spawned && !p.Downed).Select(p => Registry.MemberOf(p)).ToList();
                // One who stands in a funnel by now is let go to fight his way out.
                // So is one already in the room: his way on is clear.
                Check(outsideNow.All(m => m.order != RaidOrder.None || cells.Contains(m.pawn.Position) || m.pawn.Position.x > CorridorX1),
                    "Outside members are under their leaders' orders, none on the bare Lord duty: " + string.Join(",", outsideNow.Select(m => m.order + (m.funnelHold ? "F" : "")
                        + (m.order == RaidOrder.None ? $"@{m.pawn.Position}{(cells.Contains(m.pawn.Position) ? " in funnel" : "")} t={m.orderTick} {RaidSquadBrain.SquadOf(m).lastDecision}@{RaidSquadBrain.SquadOf(m).lastDecisionReasonTick}" : ""))));
                Check(Present(Force(corridorId)).All(m => !Danger.IsChoke(m.pawn.Position) || m.order == RaidOrder.None || m.pawn.pather.Moving),
                    "No order keeps anyone standing in the corridor" + string.Concat(Present(Force(corridorId))
                        .Where(m => Danger.IsChoke(m.pawn.Position) && m.order != RaidOrder.None)
                        .Select(m => $" [{m.pawn.LabelShort}@{m.pawn.Position} {m.order}@{m.orderFocus} r={m.orderRadius} t={m.orderTick} {m.pawn.CurJobDef?.defName}; {RaidSquadBrain.SquadOf(m).lastDecision}]")));
                IntVec3 corridorCell = new IntVec3(CorridorX1 - 3, 0, CorridorZ);
                Check(map.avoidGrid[corridorCell] >= 200, $"The funnel is painted very high in the avoid grid ({map.avoidGrid[corridorCell]})");
                Write(RaidForceDebug.DescribeOrders(Force(corridorId)));
                snapshot = string.Join("\n", n1Ids.Select(Force).Where(f => f != null).Select(RaidForceDebug.Describe));
                Write("Snapshot before save:\n" + snapshot);
                SetPlanForSave(tick);
                phase = 1; GameDataSaveLoader.SaveGame("HelodRaidAIChecks");
                load = true; complete = true; return;
            }
            case 20:
            {
                RaidForce corridor = Force(corridorId);
                KeepContact(corridor, tick);
                if (tick < loadTick + 60) return;
                IntVec3 corridorCell = new IntVec3(CorridorX1 - 3, 0, CorridorZ);
                Check(map.avoidGrid[corridorCell] >= 150 && map.avoidGrid[lowHitCell] > 0 && Danger.Funnels.Count > 0,
                    $"Danger memory and the funnel survive save/load and are painted again ({map.avoidGrid[corridorCell]}, {map.avoidGrid[lowHitCell]})");
                var held = outsideAtFunnel.Where(p => p.Spawned && !p.Downed).Select(p => Registry.MemberOf(p)).ToList();
                Check(held.Count > 0 && held.All(m => m.order == RaidOrder.None ? Danger.InFunnel(corridor.faction, m.pawn.Position) : m.pawn.mindState.duty?.def == RaidDuties.DefOf(m.order))
                        && held.Any(m => m.order != RaidOrder.None),
                    "Orders and their Duties survive the load: " + string.Join(",", held.Select(m => m.order + "/" + m.pawn.mindState.duty?.def.defName)));
                enteredFunnel.Clear();
                markedFunnel.Clear(); markedFunnel.UnionWith(Danger.FunnelCells(corridor.faction));
                outsideAtFunnel.RemoveAll(p => p.Spawned && markedFunnel.Contains(p.Position));
                step = 21; deadline = tick + 800; watchUntil = tick + 600; return;
            }
            case 21:
            {
                foreach (Pawn p in outsideAtFunnel)
                    if (p.Spawned && markedFunnel.Contains(p.Position) && enteredFunnel.Add(p)) WriteEntry(p, tick);
                if (tick < watchUntil) return;
                Check(enteredFunnel.Count <= 1, $"After the load, {enteredFunnel.Count} outside members entered the funnel within 600 ticks");
                // The shooters leave; the modern squad's contact ends and its Lord duty runs again.
                foreach (Pawn p in new[] { shooter, roomShooter }) { Invulnerable.Remove(p); if (!p.Destroyed) p.Destroy(DestroyMode.Vanish); }
                RaidSquadBrain.OrderUnit(highForce.roots[0], RaidOrder.None, IntVec3.Invalid, 0f, tick);
                step = 22; deadline = tick + RaidUnit.ContactMemoryTicks + RaidSquadBrain.ReviewIntervalTicks * 3; return;
            }
            case 22:
            {
                var modern = Present(highForce).ToList();
                if (highForce.AllUnits.Any(u => u.contactState != UnitContactState.None) || modern.Any(m => !RaidDrones.IsOperatorPost(m) && (m.order != RaidOrder.None || Ours(m.pawn)))) return;
                Check(modern.All(m => m.pawn.mindState.duty != null && m.pawn.CurJob != null),
                    "Modern squad: after the contact is over every member is back on the Lord's duty");
                // The corridor squad's contact ends too; its Lord would send it into the same corridor again.
                enteredFunnel.Clear();
                step = 23; deadline = tick + RaidUnit.ContactMemoryTicks + 1500; watchUntil = -1;
                return;
            }
            case 23:
            {
                RaidForce corridor = Force(corridorId);
                HashSet<IntVec3> cells = Danger.FunnelCells(corridor.faction);
                var outside = Present(corridor).Where(m => !cells.Contains(m.pawn.Position)).ToList();
                // A funnel hold is a Duty change: a walking member's Job is replaced on the same tick.
                foreach (RaidMember m in outside.Where(m => m.funnelHold && m.orderTick == tick))
                {
                    if (m.pawn.CurJob != null && m.pawn.CurJob.startTick == tick) holdsReplaced++;
                    else if (m.pawn.CurJob != null && RaidDuties.IsMoveOrWait(m.pawn, m.pawn.CurJob)) holdsStale++;
                }
                if (watchUntil < 0)
                {
                    if (corridor.AllUnits.Any(u => u.contactState != UnitContactState.None)) return;
                    outsideAtFunnel = outside.Select(m => m.pawn).ToList();
                    watchUntil = tick + 900;
                    markedFunnel.Clear(); markedFunnel.UnionWith(cells);
                    Write($"Corridor squad contact over at tick {tick}; {outsideAtFunnel.Count} members outside the funnel");
                    return;
                }
                foreach (Pawn p in outsideAtFunnel)
                    if (p.Spawned && markedFunnel.Contains(p.Position) && enteredFunnel.Add(p)) WriteEntry(p, tick);
                if (tick < watchUntil) return;
                Write(RaidForceDebug.DescribeOrders(corridor));
                Check(enteredFunnel.Count <= 1, $"With the contact over and the funnel remembered, {enteredFunnel.Count} of {outsideAtFunnel.Count} members walked back into it in 900 ticks");
                int holds = outside.Count(m => m.funnelHold);
                // A drone operator flying from his post keeps it: the review leaves that order to the drone brain.
                Check(holds > 0 && outside.All(m => m.order == RaidOrder.None || m.funnelHold || RaidDrones.IsOperatorPost(m)),
                    $"Members whose path runs through the funnel are held outside it with no detour ({holds} funnel holds, {outside.Count(RaidDrones.IsOperatorPost)} on a drone post)");
                Check(holdsReplaced > 0 && holdsStale == 0, $"Funnel holds replace walking Jobs on the tick they are given ({holdsReplaced} replaced, {holdsStale} stale)");
                CheckReleaseIsPerMember(corridor, tick);
                Scene("SpatialField"); CheckSpatialField(tick);
                Scene("Situation"); CheckSituation(tick);
                Scene("1945Media"); Check1945Media(tick);
                Scene("ThreatGrid"); CheckThreatGrid(tick);
                Scene("Suppression"); CheckSuppression(tick);
                Scene("1945Maneuver"); Check1945Maneuver(tick);
                Scene("ModernManeuver"); CheckModernManeuver(tick);
                Scene("Terrain"); CheckTerrain(tick);
                Scene("CombatPower"); CheckCombatPower(tick);
                Scene("Withdrawal"); CheckWithdrawal(tick);
                Scene("PlatoonPlan"); CheckPlatoonPlan(tick);
                Scene("FireControl"); CheckFireControl(tick);
                Scene("RoomClear"); CheckRoomClear(tick);
                Scene("Drones"); CheckDrones(tick);
                Scene("DroneFog"); CheckDroneFog();
                Scene("Overlay"); CheckOverlay();
                Scene("Ordnance"); CheckOrdnance(tick);
                Scene("Playbooks"); CheckPlaybooks(tick);
                Scene("SupportFire"); CheckSupportFire(tick);
                Scene("Step12"); CheckStep12(tick);
                Scene("Step13"); CheckStep13(tick);
                Scene("Step14"); CheckStep14(tick);
                Scene("Step15"); CheckStep15(tick);
                Scene("Step16"); CheckStep16(tick);
                Scene("Step17"); CheckStep17(tick);
                Scene("Step18"); CheckStep18(tick);
                Scene("Step19"); CheckStep19(tick);
                // Step 20 reads full paths: the path finder's map data is gathered once per tick, so each
                // compound is built on one tick and reviewed on the next.
                BuildStep20Compound(tick, farOpening: true);
                step = 26; deadline = tick + 300;
                return;
            }
            case 26:
            {
                CheckStep20FarOpening(tick);
                BuildStep20Compound(tick, farOpening: false);
                step = 27; deadline = tick + 300;
                return;
            }
            case 27:
            {
                CheckStep20NearOpening(tick);
                Scene("Step21"); CheckStep21(tick);
                Step22_MineIsInterruptibleByOrders(tick);
                // Step 22: as in Step 20, each compound is built on one tick and reviewed on the next.
                BuildStep22Compound(tick, breachers: false);
                step = 28; deadline = tick + 300;
                return;
            }
            case 28:
            {
                JobDef breachDef = DefDatabase<JobDef>.GetNamed(CompSledgehammerBreach.JobDefName);
                CheckStep22Approach(tick, breachers: false, breachDef);
                BuildStep22Compound(tick, breachers: true);
                step = 29; deadline = tick + 300;
                return;
            }
            case 29:
            {
                JobDef breachDef = DefDatabase<JobDef>.GetNamed(CompSledgehammerBreach.JobDefName);
                CheckStep22Approach(tick, breachers: true, breachDef);
                Write("Step 22: Mine gives way to orders; sappers and breachers assaults march, stack up and breach with the sledgehammer");
                // Step 23: synchronous checks, then (as in Step 20) the post-breach compound built on one tick and run on the next.
                Step23_BreachSlotAndFanOutNeverCrossWalls(tick);
                Step23_FormingUsesAdvanceForFullSight(tick);
                Step23_FragRespectsStrictFriendlySafeRadius(tick);
                BuildStep23Compound(tick);
                step = 30; deadline = tick + 300;
                return;
            }
            case 30:
            {
                // Step 23: the wall falls and a member dies; the squad is reviewed on the next tick (fresh path data).
                if (!Step23_PostBreachCasualtyGoesThrough(tick)) { DiscardWithCorpses(s20Pawns); Clear(S20Area); BeginStep23Overlay(tick); return; }
                step = 31; deadline = tick + 300;
                return;
            }
            case 31:
            {
                Step23_PostBreachCasualtyDoesNotReBreachWall(tick);
                Write("Step 23: stack slots and fan-out stay on their side of walls, Forming on Advance, strict frag safe radius, no re-breach beside a fresh hole");
                // Step 24: the drone operator synchronously; the Marine compound (as in Step 20) built on one tick and reviewed on the next.
                Step24_DroneOperatorHoldsPostWhileFlying(tick);
                BuildStep24Compound(tick);
                step = 32; deadline = tick + 300;
                return;
            }
            case 32:
            {
                Step24_MarineFireteamsOperateByRole(tick);
                Write("Step 24: Marine fireteams march and cover the breach by role, the drone operator holds his launch post while flying");
                // Step 25: a closed building inside the closed compound, built on one tick, broken into on the next, reviewed on the one after.
                BuildStep23Compound(tick);
                foreach (IntVec3 c in S25Inner.EdgeCells) PlayerWall(c.x, c.z);
                step = 33; deadline = tick + 300;
                return;
            }
            case 33:
            {
                if (!Step25_EntryEndsOnceAllAreThrough(tick)) { Discard(s20Pawns); Clear(S20Area); BeginStep23Overlay(tick); return; }
                step = 34; deadline = tick + 300;
                return;
            }
            case 34:
            {
                Step25_NextBarrierPickedAtOnce(tick);
                // The same closed building in a compound open only on the far side.
                BuildStep20Compound(tick, farOpening: true);
                foreach (IntVec3 c in S25Inner.EdgeCells) PlayerWall(c.x, c.z);
                step = 35; deadline = tick + 300;
                return;
            }
            case 35:
            {
                Step25_NearWallBeforeTheWalkRound(tick);
                Write("Step 25: the entry through a perimeter ends once all are through, the next wall behind the hole is taken on at once");
                BeginStep23Overlay(tick);
                return;
            }
            case 24:
            {
                if (guiError != null) EndOverlayGuiCheck();
                if (guiError == null && guiPasses < 3) return;
                EndOverlayGuiCheck();
                Check(guiError == null && guiLabelsDrawn > 0,
                    $"Step 13: with only the mod setting on, MapComponentOnGUI draws the squad banners and member labels in {guiPasses} repaint passes with no exception ({guiError?.GetType().Name}: {guiError?.Message})");
                step = 25; deadline = Math.Max(tick, lockDue) + 600;
                return;
            }
            case 25:
            {
                // Step 17: past the start guard, the interrupted breacher goes back to the same wall with the sledgehammer.
                if (tick < lockDue) return;
                CheckStep17Lockout();
                Finish();
                return;
            }
        }
    }

    private void SetupCorridor()
    {
        // A 1-wide corridor running east into a closed 9x9 room; the only way in.
        Clear(CellRect.FromLimits(CorridorX0 - 50, CorridorZ - 10, RoomX1 + 3, CorridorZ + 10));
        for (int x = CorridorX0; x <= CorridorX1; x++) { Wall(x, CorridorZ - 1); Wall(x, CorridorZ + 1); }
        for (int z = CorridorZ - 5; z <= CorridorZ + 5; z++) { if (z != CorridorZ) Wall(CorridorX1, z); Wall(RoomX1, z); }
        for (int x = CorridorX1; x <= RoomX1; x++) { Wall(x, CorridorZ - 5); Wall(x, CorridorZ + 5); }
        FixCorridorWalls();
        // The shooter looks straight down the corridor: the passage itself is the kill zone.
        roomShooter = Shooter(new IntVec3(RoomX1 - 1, 0, CorridorZ));
        // A modern squad: teams that are not hit keep walking unless the funnel logic stops them.
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        // A marching column: the head reaches the corridor while the tail is still 30 cells out.
        List<Pawn> column = Generate(high, 2000, out RaidForce corridor);
        for (int i = 0; i < column.Count; i++)
        {
            Body(column[i]);
            GenSpawn.Spawn(column[i], new IntVec3(CorridorX0 - 6 - 3 * i, 0, CorridorZ + (i % 2 == 0 ? 1 : -1)), map);
        }
        LordMaker.MakeNewLord(high, new LordJob_DefendPoint(new IntVec3(RoomX1 - 4, 0, CorridorZ), 3f, 3f, false, false), map, column);
        corridorId = corridor.id;
        Write($"N2R corridor squad: modern force #{corridorId}");
        step = 15; deadline = GenTicks.TicksGame + 3000;
    }

    // Synchronous: of two held members bound for the room, the one already in it has a clear way and is let go; the
    // one before the corridor stays held.
    private void CheckReleaseIsPerMember(RaidForce corridor, int tick)
    {
        RaidUnit squad = corridor.roots[0];
        List<RaidMember> two = squad.AllMembers.Where(m => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed && !RaidDrones.IsOperatorPost(m)).Take(2).ToList();
        if (two.Count < 2) { Write("Release check skipped: fewer than two members left"); return; }
        RaidMember inside = two[0], before = two[1];
        var goal = new IntVec3(RoomX1 - 4, 0, CorridorZ);
        Teleport(inside.pawn, new IntVec3(RoomX1 - 3, 0, CorridorZ + 2));
        Teleport(before.pawn, new IntVec3(CorridorX0 - 8, 0, CorridorZ));
        foreach (RaidMember m in two)
        {
            RaidDuties.Order(m, RaidOrder.Hold, m.pawn.Position, RaidSquadBrain.FunnelHoldRadius, tick, funnelHold: true);
            m.funnelGoal = goal;
        }
        // Only a few ways are searched per review: with the whole squad held his turn comes within three.
        for (int i = 0; i < 3 && inside.funnelHold; i++) RaidSquadBrain.Review(squad, tick + i * RaidSquadBrain.ReviewIntervalTicks);
        Check(!inside.funnelHold && before.funnelHold,
            $"A clear way for the member already in the room does not send the one before the corridor into the funnel (inside held {inside.funnelHold}, before it held {before.funnelHold}; {squad.lastDecision})");
    }

    private void WriteEntry(Pawn p, int tick)
    {
        RaidMember em = Registry.MemberOf(p);
        Write($"tick {tick}: {p.LabelShort} entered the funnel at {p.Position}{(Danger.InFunnel(p.Faction, p.Position) ? "" : " (no longer remembered)")}: job={p.CurJobDef?.defName} urgency={p.CurJob?.locomotionUrgency} giver={p.CurJob?.jobGiver?.GetType().Name ?? "-"} "
            + $"jobstart={p.CurJob?.startTick} dest={p.pather?.Destination.Cell} order={em?.order}{(em?.funnelHold == true ? "F" : "")}@{em?.orderTick} squad={(em == null ? "-" : RaidSquadBrain.SquadOf(em).lastDecision)}");
    }

    private void FixCorridorWalls()
    {
        foreach (IntVec3 c in CellRect.FromLimits(CorridorX0, CorridorZ - 5, RoomX1, CorridorZ + 5))
            if (c.GetEdifice(map) is Building b && b.def == ThingDefOf.Wall) FixedWalls.Add(b);
    }

    // ---- Step 1: AntiClumpGrid and the cast-position score ----

    private const int FieldX = 95, FieldZ = 130, FieldTargetX = 115;

    private static bool Rifle(Pawn p) => p.equipment?.PrimaryEq?.PrimaryVerb?.verbProps is VerbProperties v && !v.IsMeleeAttack && v.range >= 25f;

    private IntVec3 CastPosition(Pawn caster, Pawn target)
    {
        Verb verb = caster.equipment.PrimaryEq.PrimaryVerb;
        var req = new CastPositionRequest { caster = caster, target = target, verb = verb, maxRangeFromTarget = verb.verbProps.range };
        Check(CastPositionFinder.TryFindCastPosition(req, out IntVec3 dest) && dest.IsValid,
            $"CastPositionFinder finds a shooting position for {caster.LabelShort} ({dest})");
        return dest;
    }

    // Synchronous: the pawns are placed, searched for and removed within one tick.
    private void CheckSpatialField(int tick)
    {
        var field = MapComponent_RaidSpatialField.For(map);
        Check(field != null, "The spatial field map component is installed with the doctrine engine");
        Clear(CellRect.FromLimits(FieldX - 15, FieldZ - 15, FieldTargetX + 5, FieldZ + 15));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        List<Pawn> squad = Generate(high, 2000, out RaidForce _);
        List<Pawn> riflemen = squad.Where(Rifle).Take(2).ToList();
        Check(riflemen.Count == 2, "Two doctrine raiders with rifles for the spread check");
        Pawn a = riflemen[0], b = riflemen[1];
        // Same faction, not generated as a doctrine force: vanilla scoring only.
        Pawn c = PawnGenerator.GeneratePawn(new PawnGenerationRequest(squad[0].kindDef, high, mustBeCapableOfViolence: true));
        c.equipment.DestroyAllEquipment();
        c.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Gun_AssaultRifle")));
        Check(Registry.MemberOf(c) == null && Registry.MemberOf(a) != null && Registry.MemberOf(b) != null, "Spread check: two doctrine members and one non-doctrine pawn of the same faction");
        foreach (Pawn p in new[] { a, b, c }) Body(p);
        GenSpawn.Spawn(a, new IntVec3(FieldX, 0, FieldZ), map);
        GenSpawn.Spawn(b, new IntVec3(FieldX, 0, FieldZ + 1), map);
        GenSpawn.Spawn(c, new IntVec3(FieldX, 0, FieldZ - 1), map);
        Pawn target = Shooter(new IntVec3(FieldTargetX, 0, FieldZ));
        try
        {
            IntVec3 destA = CastPosition(a, target);
            Check(field.ClumpPenalty(high, b.thingIDNumber, destA, tick) > 0.5f && field.ClumpPenalty(high, a.thingIDNumber, destA, tick) == 0f
                    && field.ClumpPenalty(high, b.thingIDNumber, destA + new IntVec3(0, 0, 2), tick) > 0f,
                $"The chosen spot {destA} is claimed against other raiders, not its owner (b={field.ClumpPenalty(high, b.thingIDNumber, destA, tick):0.00})");
            IntVec3 lineCell = GenSight.PointsOnLineOfSight(destA, target.Position).First(x => x.DistanceTo(destA) > 3f && x.DistanceTo(target.Position) > 3f);
            Check(field.FireLinePenalty(high, b.thingIDNumber, lineCell, tick) > 0.9f && field.FireLinePenalty(high, a.thingIDNumber, lineCell, tick) == 0f
                    && field.FireLinePenalty(high, b.thingIDNumber, lineCell + new IntVec3(0, 0, 1), tick) > 0f,
                $"The fire line {destA}->{target.Position} is claimed one cell to each side, not for its owner ({lineCell})");
            Check(field.ClumpPenalty(high, b.thingIDNumber, destA, tick + MapComponent_RaidSpatialField.ClumpLifetimeTicks) == 0f
                    && field.FireLinePenalty(high, b.thingIDNumber, lineCell, tick + MapComponent_RaidSpatialField.LineLifetimeTicks) == 0f,
                "Claims expire after their lifetimes without a decay loop");
            IntVec3 destB = CastPosition(b, target);
            Check(destB != destA && destB.DistanceTo(destA) > MapComponent_RaidSpatialField.ClumpRadius
                    && field.FireLinePenalty(high, b.thingIDNumber, destB, tick) == 0f,
                $"A second doctrine raider next to the first spreads out of its claim and fire line ({destA} / {destB}, {destB.DistanceTo(destA):0.0} cells)");
            // He may as well find nothing better than where he stands.
            Verb verbC = c.equipment.PrimaryEq.PrimaryVerb;
            IntVec3 destC = CastPositionFinder.TryFindCastPosition(new CastPositionRequest { caster = c, target = target, verb = verbC,
                maxRangeFromTarget = verbC.verbProps.range }, out IntVec3 foundC) ? foundC : c.Position;
            Check(destC.DistanceTo(destA) <= MapComponent_RaidSpatialField.ClumpRadius,
                $"A non-doctrine pawn of the same faction is not pushed off the claim ({destC}, {destC.DistanceTo(destA):0.0} cells from {destA})");
            Check(Patch_RaidAI_CastPosition.ContextCleared, "The search context is cleared after every search");

            // DangerAt: a fresh hit away from the spread area.
            IntVec3 hitCell = new IntVec3(FieldX - 10, 0, FieldZ - 10);
            Danger.Record(high, DangerKind.Hit, hitCell, a.thingIDNumber, 10f, IntVec3.Invalid, tick);
            map.avoidGrid.Regenerate();
            Check(Danger.DangerAt(hitCell) > 0 && Danger.DangerAt(hitCell + new IntVec3(0, 0, 6)) == 0,
                $"DangerAt reads the recorded hit cell from the painted danger grid ({Danger.DangerAt(hitCell)})");
        }
        finally
        {
            Invulnerable.Remove(target);
            foreach (Pawn p in new[] { a, b, c, target }) if (!p.Destroyed) p.Destroy(DestroyMode.Vanish);
            Discard(squad);
        }
    }

    // ---- Step 2: honest situation picture, comm net and FactionThreatGrid ----

    private const int SitX = 140, SitZ = 35, SitWallX = 148;

    private static void Teleport(Pawn p, IntVec3 c) { p.Position = c; p.Notify_Teleported(); }

    private static IEnumerable<ContactTrack> TracksOf(RaidForce force, int targetId) =>
        force.AllUnits.SelectMany(u => u.Situation.contacts).Where(t => t.targetId == targetId);

    // Synchronous: delivery is driven with explicit ticks.
    private void CheckSituation(int tick)
    {
        Clear(CellRect.FromLimits(SitX - 15, SitZ - 15, SitX + 35, SitZ + 40));
        for (int z = SitZ - 10; z <= SitZ + 10; z++) Wall(SitWallX, z);
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        for (int i = 0; i < pawns.Count; i++) { Body(pawns[i]); GenSpawn.Spawn(pawns[i], new IntVec3(SitX + i % 2, 0, SitZ - 3 + i / 2), map); }
        RaidUnit squad = force.roots.Single(), alpha = squad.children[0], bravo = squad.children[1], charlie = squad.children[2];
        RaidCommNet net = force.CommNet;
        IntVec3 hiddenCell = new IntVec3(SitWallX + 8, 0, SitZ);
        Pawn hidden = Shooter(hiddenCell), visible = null;
        try
        {
            List<RaidMember> present = force.AllMembers.Where(m => m.pawn.Spawned).ToList();
            Check(squad.leader != null && alpha.leader != null && bravo.leader != null && present.Count == 12, "Situation check: a spawned modern squad with leaders on every team");

            // Honest picture: an enemy behind a wall is not seen.
            int checks = RaidSquadBrain.ScanSight(present, map, tick);
            Check(checks >= 1 && checks <= RaidSquadBrain.MaxSightChecks && !TracksOf(force, hidden.thingIDNumber).Any(),
                $"An enemy behind a wall is not in any unit's situation after a sight scan ({checks} line-of-sight checks)");

            // Incoming fire: the hit team records the shooter where it fired from and reports by radio.
            RaidMember hitMember = alpha.members.First(m => m.pawn != null && m.pawn.Spawned);
            int sent = net.inFlight.Count;
            hitMember.pawn.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 2f, 0f, -1f, hidden));
            ContactTrack fired = alpha.Situation.Find(hidden.thingIDNumber, IntVec3.Invalid);
            Check(fired != null && fired.estimatedCell == hiddenCell && fired.source == ContactSource.IncomingFire && fired.lastObservedTick == tick
                    && fired.kind == ContactKind.Automatic && fired.estimatedRange >= ContactTrack.MinRange && fired.estimatedRange <= ContactTrack.MaxRange,
                $"Incoming fire records the shooter at its firing cell ({fired?.estimatedCell} {fired?.source} {fired?.kind} range {fired?.estimatedRange})");
            var reports = net.inFlight.Skip(sent).Where(m => m.fromUnit == alpha && m.targetId == hidden.thingIDNumber).ToList();
            Check(reports.Count == 3 && reports.All(m => m.medium == CommMedium.Radio && m.deliverTick == tick + RaidCommNet.RadioDelay)
                    && reports.Select(m => m.toUnit).ToHashSet().SetEquals(new[] { squad, bravo, charlie }),
                $"The hit team reports to its squad and sibling teams by radio, due in {RaidCommNet.RadioDelay} ticks: "
                + string.Join(",", reports.Select(m => m.toUnit.id + "/" + m.medium + "@" + (m.deliverTick - tick))));

            // Only the hidden shooter's reports are counted: live forces from earlier checks can wander into the scan.
            int others = net.inFlight.RemoveAll(m => m.targetId != hidden.thingIDNumber);
            if (others > 0) Write($"Situation check: {others} report(s) about other hostiles in view were dropped before counting");
            int delivered = net.deliveredCount;
            net.Tick(force, map, tick + RaidCommNet.RadioDelay - 1);
            Check(squad.Situation.Find(hidden.thingIDNumber, IntVec3.Invalid) == null && net.deliveredCount == delivered,
                "Before the radio delay has passed the squad does not know the contact");
            net.Tick(force, map, tick + RaidCommNet.RadioDelay);
            bool known = new[] { squad, bravo, charlie }.All(u => u.Situation.Find(hidden.thingIDNumber, IntVec3.Invalid) is ContactTrack t
                && t.source == ContactSource.Report && t.estimatedCell == hiddenCell && t.lastObservedTick == tick);
            Check(known && net.deliveredCount - delivered == 3,
                $"After {RaidCommNet.RadioDelay} ticks the squad and both sibling teams hold the reported contact with its original cell and tick ({net.deliveredCount - delivered} delivered; known "
                + string.Join(",", force.AllUnits.SelectMany(u => u.Situation.contacts).Select(t => t.targetId + ":" + (map.listerThings.AllThings.FirstOrDefault(x => x.thingIDNumber == t.targetId)?.ToString() ?? "?") + "@" + t.estimatedCell + "/" + t.source).Distinct()) + ")");

            // The shooter moves behind the wall; nobody learns its new cell. Another enemy stands in the open.
            Teleport(hidden, hiddenCell + new IntVec3(0, 0, 5));
            visible = Shooter(new IntVec3(SitX - 10, 0, SitZ));
            int scanTick = tick + RaidCommNet.RadioDelay + 1;
            checks = RaidSquadBrain.ScanSight(present, map, scanTick);
            var seen = TracksOf(force, visible.thingIDNumber).ToList();
            Check(seen.Any(t => t.source == ContactSource.DirectSight && t.estimatedCell == visible.Position && t.lastObservedTick == scanTick)
                    && checks <= RaidSquadBrain.MaxSightChecks,
                $"A visible enemy is recorded by direct sight at its cell ({seen.Count} tracks, {checks} checks)");
            var frozen = TracksOf(force, hidden.thingIDNumber).ToList();
            Check(frozen.Count >= 4 && frozen.All(t => t.estimatedCell == hiddenCell && t.lastObservedTick == tick),
                $"The hidden shooter's tracks stay frozen at its last observed cell {hiddenCell}, not its real cell {hidden.Position}");
            Check(Math.Abs(fired.Confidence(tick + UnitSituation.ContactFadeTicks / 2) - 0.5f) < 0.01f && fired.Confidence(tick + UnitSituation.ContactFadeTicks) == 0f,
                "Contact confidence fades linearly to 0 over the fade time");
            alpha.Situation.Prune(tick + UnitSituation.ContactFadeTicks);
            Check(alpha.Situation.Find(hidden.thingIDNumber, IntVec3.Invalid) == null, "Faded contacts are pruned");

            // Jammed radio: out of voice and hand-signal range, the report is dropped and never arrives.
            net.radioJammed = true;
            foreach (RaidMember m in bravo.members.Where(m => m.pawn != null && m.pawn.Spawned)) Teleport(m.pawn, new IntVec3(SitX, 0, SitZ + 35));
            var jamTrack = new ContactTrack { targetId = 900100, estimatedCell = new IntVec3(SitX - 20, 0, SitZ), lastObservedTick = scanTick, kind = ContactKind.Rifle, source = ContactSource.DirectSight, estimatedRange = 25 };
            int dropped = net.droppedCount;
            bool sentJammed = net.SendContactReport(force, alpha, bravo, jamTrack, map, scanTick);
            Check(!sentJammed && net.droppedCount == dropped + 1 && !net.inFlight.Any(m => m.toUnit == bravo && m.targetId == 900100),
                $"With the radio jammed and bravo {alpha.leader.Position.DistanceTo(bravo.leader.Position):0} cells away the report is dropped");
            Check(net.TryResolveMedium(force, alpha, squad, map, scanTick, out CommMedium near, out int nearDelay) && near == CommMedium.Voice && nearDelay == RaidCommNet.ModernVoiceDelay,
                $"With the radio jammed a nearby leader is reached by voice ({near}, {nearDelay} ticks)");
            net.SendContactReport(force, alpha, squad, jamTrack, map, scanTick);
            net.Tick(force, map, scanTick + 400);
            Check(bravo.Situation.Find(900100, IntVec3.Invalid) == null && squad.Situation.Find(900100, IntVec3.Invalid) != null,
                "The dropped report never reaches bravo, also not through the squad's relay (jammed, out of range)");
            CommandState saved = charlie.state;
            charlie.state = CommandState.Leaderless;
            Check(!net.TryResolveMedium(force, alpha, charlie, map, scanTick, out _, out _), "A leaderless unit cannot be reached");
            charlie.state = saved;
            net.radioJammed = false;
        }
        finally
        {
            foreach (Pawn p in new[] { hidden, visible }) if (p != null) { Invulnerable.Remove(p); if (!p.Destroyed) p.Destroy(DestroyMode.Vanish); }
            Discard(pawns);
        }
    }

    // 1945: voice, whistle, runner and nothing beyond, by distance between two squad leaders.
    private void Check1945Media(int tick)
    {
        const int RowZ = 10, RowX = 15;
        Clear(CellRect.FromLimits(RowX - 2, RowZ - 2, RowX + 95, RowZ + 2));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        List<Pawn> pawns = Generate(low, 3400, out RaidForce platoon);
        try
        {
            RaidUnit a = platoon.roots.Single().children[0], b = platoon.roots.Single().children[1];
            Check(a.leader != null && b.leader != null, "1945 media check: two squads with leaders");
            Body(a.leader); Body(b.leader);
            GenSpawn.Spawn(a.leader, new IntVec3(RowX, 0, RowZ), map);
            GenSpawn.Spawn(b.leader, new IntVec3(RowX + 6, 0, RowZ), map);
            var results = new List<string>();
            foreach ((int d, CommMedium want, int delay, bool ok) in new[] {
                (6, CommMedium.Voice, RaidCommNet.OldVoiceDelay, true), (30, CommMedium.Whistle, 0, true),
                (55, CommMedium.Runner, 220, true), (85, CommMedium.None, 0, false) })
            {
                Teleport(b.leader, new IntVec3(RowX + d, 0, RowZ));
                bool got = platoon.CommNet.TryResolveMedium(platoon, a, b, map, tick, out CommMedium medium, out int ticks);
                results.Add($"{d}:{medium}/{ticks}");
                Check(got == ok && medium == want && ticks == delay, $"1945 squads {d} cells apart: {want} with {delay} ticks delay (got {medium}/{ticks})");
            }
            Write("1945 media by distance: " + string.Join(" ", results));
        }
        finally { Discard(pawns); }
    }

    private const int ThreatX = 195, ThreatZ = 110, PrefX = 200, PrefZ = 60;

    private void CheckThreatGrid(int tick)
    {
        var field = MapComponent_RaidSpatialField.For(map);
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        Clear(CellRect.FromLimits(ThreatX - 15, ThreatZ - 10, ThreatX + 20, ThreatZ + 10));
        for (int z = ThreatZ - 3; z <= ThreatZ + 3; z++) Wall(ThreatX + 5, z);
        var origin = new IntVec3(ThreatX, 0, ThreatZ);
        IntVec3 open = origin + new IntVec3(-10, 0, 0), shielded = origin + new IntVec3(8, 0, 0);
        while (field.PendingThreatCasts > 0) field.MapComponentTick();
        field.QueueThreatCast(high, 900200, origin, ContactKind.Rifle, 30, tick);
        Check(field.PendingThreatCasts == 1 && field.ThreatPenalty(high, open, tick) == 0f, "A threat cast waits in the queue until the map component ticks");
        field.QueueThreatCast(high, 900200, origin, ContactKind.Rifle, 30, tick + 10);
        field.QueueThreatCast(high, 900201, origin, ContactKind.Melee, 30, tick);
        Check(field.PendingThreatCasts == 1, "The same contact is not cast again within the cooldown, and melee contacts are not cast");
        field.MapComponentTick();
        Check(field.PendingThreatCasts == 0 && field.ThreatPenalty(high, open, tick) > 0.2f && field.ThreatPenalty(high, shielded, tick) == 0f,
            $"One tick projects the cast: an open cell in sight is threatened ({field.ThreatPenalty(high, open, tick):0.00}), a cell behind a full wall is not");
        Check(field.ThreatPenalty(high, open, tick + MapComponent_RaidSpatialField.ThreatLifetimeTicks) == 0f
                && field.ThreatPenalty(Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction")), open, tick) == 0f,
            "Threat fades after its lifetime and belongs to the faction that knows the contact");

        // The cast-position score: an exposed cell and a wall-shielded mirror cell, equal for vanilla.
        Clear(CellRect.FromLimits(PrefX - 10, PrefZ - 10, PrefX + 25, PrefZ + 20));
        for (int x = PrefX - 4; x <= PrefX + 4; x++) Wall(x, PrefZ - 2);
        IntVec3 exposed = new IntVec3(PrefX, 0, PrefZ + 3), cover = new IntVec3(PrefX, 0, PrefZ - 3);
        List<Pawn> squad = Generate(high, 2000, out RaidForce _);
        Pawn raider = squad.First(Rifle);
        Body(raider);
        GenSpawn.Spawn(raider, new IntVec3(PrefX, 0, PrefZ), map);
        Pawn target = Shooter(new IntVec3(PrefX + 20, 0, PrefZ));
        try
        {
            (float exposedBefore, float coverBefore) = Preferences(raider, target, exposed, cover);
            field.QueueThreatCast(high, 900300, new IntVec3(PrefX, 0, PrefZ + 15), ContactKind.Turret, 30, tick);
            while (field.PendingThreatCasts > 0) field.MapComponentTick();
            float threatExposed = field.ThreatPenalty(high, exposed, tick), threatCover = field.ThreatPenalty(high, cover, tick);
            Check(threatExposed > 0.5f && threatCover == 0f, $"The flanking turret threatens the exposed cell ({threatExposed:0.00}), not the shielded one");
            (float exposedAfter, float coverAfter) = Preferences(raider, target, exposed, cover);
            Write($"Cast preference exposed {exposedBefore:0.000}->{exposedAfter:0.000}, shielded {coverBefore:0.000}->{coverAfter:0.000}");
            Check(Math.Abs(exposedBefore - coverBefore) < 0.05f && Math.Abs(coverAfter - coverBefore) < 0.001f
                    && exposedBefore - exposedAfter > 0.1f && coverAfter > exposedAfter && exposedAfter >= Patch_RaidAI_CastPosition.MinValidScore,
                $"CastPositionPreference prefers the shielded cell over the threatened one (exposed {exposedBefore:0.000}->{exposedAfter:0.000}, shielded {coverAfter:0.000}) and never rejects it");
            Check(Patch_RaidAI_CastPosition.ContextCleared, "The search context is cleared after the threat searches");
        }
        finally
        {
            Invulnerable.Remove(target);
            foreach (Pawn p in new[] { raider, target }) if (!p.Destroyed) p.Destroy(DestroyMode.Vanish);
            Discard(squad);
        }
    }

    private static readonly System.Reflection.MethodInfo CellPreference = AccessTools.Method(typeof(CastPositionFinder), "CastPositionPreference");

    // Reads the patched cell score from inside a real search, where the search state and doctrine context are set.
    private (float, float) Preferences(Pawn caster, Pawn target, IntVec3 a, IntVec3 b)
    {
        float pa = -1f, pb = -1f;
        bool read = false;
        Verb verb = caster.equipment.PrimaryEq.PrimaryVerb;
        var req = new CastPositionRequest { caster = caster, target = target, verb = verb, maxRangeFromTarget = verb.verbProps.range,
            // The search validates the caster's own cell first, so this runs on every search.
            validator = c =>
            {
                if (!read)
                {
                    read = true;
                    pa = (float)CellPreference.Invoke(null, new object[] { a });
                    pb = (float)CellPreference.Invoke(null, new object[] { b });
                }
                return true;
            } };
        CastPositionFinder.TryFindCastPosition(req, out IntVec3 dest);
        Check(read && pa > 0f && pb > 0f, $"Cell scores read inside the search ({pa:0.000}, {pb:0.000}; chose {dest})");
        return (pa, pb);
    }

    // ---- Step 3: SuppressionService, built-in suppression and the CE adapter boundary ----

    private const int SupX = 60, SupZ = 160;

    // Stands in for the CE adapter: higher priority, its own reaction running.
    private sealed class MockCEProvider : ISuppressionProvider
    {
        public string Id => "Helodrace.Tests.MockCE";
        public int Priority => 100;
        public bool ExternalBehavior => true;
        public bool IsAvailable() => true;
        public float Level(Pawn pawn) => 1f;
        public SuppressionState State(Pawn pawn) => SuppressionState.Pinned;
        public bool IsReacting(Pawn pawn) => true;
    }

    private static bool HasSuppressionHediff(Pawn p) => p.health.hediffSet.GetFirstHediffOfDef(RaidSuppressionDefOf.HD_RaidSuppression) != null;

    private static Job Give(ThinkNode_JobGiver giver, Pawn p) => giver.TryIssueJobPackage(p, default(JobIssueParams)).Job;

    // Before the final curve: near its top a good shot's penalty all but disappears.
    private static float Accuracy(Pawn p) => StatDefOf.ShootingAccuracyPawn.Worker.GetValueUnfinalized(StatRequest.For(p));

    // Jobs are pooled and reused, so a Job is identified by its load ID, not its reference.
    private static int Moving(Pawn p, IntVec3 to)
    {
        Job job = JobMaker.MakeJob(JobDefOf.Goto, to);
        p.jobs.StartJob(job, JobCondition.InterruptForced);
        return job.loadID;
    }

    // Synchronous: events are raised and decay steps driven within one tick.
    private void CheckSuppression(int tick)
    {
        var component = GameComponent_RaidSuppression.Instance;
        Check(component != null && !SuppressionService.IsCEActive && SuppressionService.ActiveProvider is BuiltInSuppressionProvider
                && !SuppressionService.HasExternalBehavior,
            "Without CE the built-in suppression provider is active under the doctrine engine");
        var nearMiss = Harmony.GetPatchInfo(AccessTools.Method(typeof(Pawn), nameof(Pawn.Notify_BulletImpactNearby)))?.Postfixes.Select(x => x.PatchMethod.DeclaringType.Name).ToList();
        Check(nearMiss != null && nearMiss.Contains("Patch_RaidAI_NearMiss"), "Near misses are hooked on Pawn.Notify_BulletImpactNearby");
        // Leftovers of the earlier contact checks decay away first.
        for (int i = 0; i < 40 && component.ActiveCount > 0; i++) component.Decay();

        Clear(CellRect.FromLimits(SupX - 15, SupZ - 10, SupX + 25, SupZ + 10));
        for (int x = SupX + 9; x <= SupX + 11; x++) Wall(x, SupZ + 1);
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        List<Pawn> squad = Generate(high, 2000, out RaidForce _);
        List<Pawn> riflemen = squad.Where(Rifle).Take(2).ToList();
        Pawn raider = riflemen[0], covered = riflemen[1];
        Body(raider); Body(covered);
        GenSpawn.Spawn(raider, new IntVec3(SupX, 0, SupZ), map);
        GenSpawn.Spawn(covered, new IntVec3(SupX + 10, 0, SupZ), map);
        Pawn colonist = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, mustBeCapableOfViolence: true));
        Body(colonist);
        GenSpawn.Spawn(colonist, new IntVec3(SupX, 0, SupZ - 6), map);
        Pawn enemy = Shooter(new IntVec3(SupX + 20, 0, SupZ - 6));
        try
        {
            float baseAccuracy = Accuracy(raider);
            Check(SuppressionService.State(raider) == SuppressionState.Normal && component.LevelOf(raider) == 0f && !HasSuppressionHediff(raider),
                "An untouched raider is not suppressed");
            // Symmetric: the same near miss and hit on a raider and a colonist in the open.
            foreach (Pawn p in new[] { raider, colonist })
            {
                Patch_RaidAI_NearMiss.Postfix(p);
                p.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 2f, 0f, -1f, p == raider ? colonist : enemy));
            }
            float expected = GameComponent_RaidSuppression.NearMissAmount + GameComponent_RaidSuppression.HitAmount(2f);
            Check(Math.Abs(component.LevelOf(raider) - expected) < 0.001f && Math.Abs(component.LevelOf(colonist) - expected) < 0.001f
                    && SuppressionService.State(raider) == SuppressionState.Normal && !HasSuppressionHediff(raider) && !HasSuppressionHediff(colonist),
                $"A near miss and a hit suppress a raider and a colonist alike ({component.LevelOf(raider):0.000} / {component.LevelOf(colonist):0.000}, expected {expected:0.000}), still Normal");
            Patch_RaidAI_NearMiss.Postfix(covered);
            Check(Math.Abs(component.LevelOf(covered) - GameComponent_RaidSuppression.NearMissAmount * 0.5f) < 0.001f,
                $"A pawn behind cover takes half the suppression ({component.LevelOf(covered):0.000})");

            Patch_RaidAI_NearMiss.Postfix(raider); Patch_RaidAI_NearMiss.Postfix(colonist);
            Hediff hediff = raider.health.hediffSet.GetFirstHediffOfDef(RaidSuppressionDefOf.HD_RaidSuppression);
            Check(SuppressionService.State(raider) == SuppressionState.Pressed && SuppressionService.State(colonist) == SuppressionState.Pressed
                    && hediff != null && Math.Abs(hediff.Severity - component.LevelOf(raider)) < 0.001f && hediff.CurStageIndex == 1 && HasSuppressionHediff(colonist),
                $"At {component.LevelOf(raider):0.00} both are Pressed and carry the suppression hediff (stage {hediff?.CurStageIndex}, {hediff?.LabelCap})");
            for (int i = 0; i < 4; i++) Patch_RaidAI_NearMiss.Postfix(raider);
            hediff = raider.health.hediffSet.GetFirstHediffOfDef(RaidSuppressionDefOf.HD_RaidSuppression);
            float pinnedAccuracy = Accuracy(raider);
            Check(SuppressionService.State(raider) == SuppressionState.Pinned && hediff.CurStageIndex == 2 && baseAccuracy > 0f && pinnedAccuracy < baseAccuracy * 0.7f,
                $"Four more near misses pin the raider ({component.LevelOf(raider):0.00}, stage {hediff.CurStageIndex}, accuracy {baseAccuracy:0.000}->{pinnedAccuracy:0.000})");

            // Pinned in cover: the move node gives nothing, except under withdrawal (sandbags placed
            // only now, so the suppression above was taken in the open).
            IntVec3 far = new IntVec3(SupX - 12, 0, SupZ);
            ThingDef sandbags = DefDatabase<ThingDef>.GetNamed("Sandbags");
            var bags = new List<Thing>();
            foreach (IntVec3 side in new[] { IntVec3.East, IntVec3.North, IntVec3.South })
                bags.Add(GenSpawn.Spawn(ThingMaker.MakeThing(sandbags, GenStuff.DefaultStuffFor(sandbags)), raider.Position + side, map));
            float coverScore = CoverUtility.TotalSurroundingCoverScore(raider.Position, map);
            raider.mindState.duty = new PawnDuty(RaidDutyDefOf.HD_RaidAdvance, far, 2f);
            var gotoFocus = new JobGiver_RaidGotoFocus();
            var hold = new JobGiver_RaidHoldPosition();
            Check(coverScore >= RaidDuties.PinnedCoverScore && Give(gotoFocus, raider) == null && Give(hold, raider)?.def == JobDefOf.Wait_Combat,
                $"A raider pinned in cover ({coverScore:0.00}) refuses to walk to its Advance focus and waits where it is");
            raider.mindState.duty = new PawnDuty(RaidDutyDefOf.HD_RaidWithdraw, far, 2f);
            Check(Give(gotoFocus, raider)?.def == JobDefOf.Goto, "A pinned raider still withdraws (HD_RaidWithdraw gives a Goto)");
            // Step 13: pinned in the open, it keeps moving toward its focus instead of freezing there.
            foreach (Thing bag in bags) if (!bag.Destroyed) bag.Destroy(DestroyMode.Vanish);
            float openScore = CoverUtility.TotalSurroundingCoverScore(raider.Position, map);
            raider.mindState.duty = new PawnDuty(RaidDutyDefOf.HD_RaidAdvance, far, 2f);
            Job openGoto = Give(gotoFocus, raider);
            raider.mindState.duty = new PawnDuty(RaidDutyDefOf.HD_RaidHold, far, 2f);
            Job openHold = Give(hold, raider);
            Check(SuppressionService.State(raider) == SuppressionState.Pinned && openScore < RaidDuties.PinnedCoverScore
                    && openGoto?.def == JobDefOf.Goto && openHold?.def == JobDefOf.Goto,
                $"Step 13: a raider pinned in the open ({openScore:0.00} cover) still walks to its Advance and Hold focus ({openGoto?.def.defName}, {openHold?.def.defName})");

            // Decay back to Normal, the hediff removed.
            int steps = 0;
            while (component.LevelOf(raider) > 0f && steps < 100) { component.Decay(); steps++; }
            Check(component.LevelOf(raider) == 0f && !HasSuppressionHediff(raider) && SuppressionService.State(raider) == SuppressionState.Normal
                    && !HasSuppressionHediff(colonist) && steps >= 15 && steps <= 30,
                $"Suppression decays back to Normal in {steps} steps of {GameComponent_RaidSuppression.DecayIntervalTicks} ticks and the hediff is removed");
            Check(component.ActiveCount == 0, $"Nobody suppressed: the decay list is empty ({component.ActiveCount})");

            // Engine off: leftover hediffs are removed when the map loads.
            for (int i = 0; i < 4; i++) Patch_RaidAI_NearMiss.Postfix(raider);
            Check(HasSuppressionHediff(raider) && MapComponent_RaidSuppressionCleanup.RemoveLeftovers(map) >= 1 && !HasSuppressionHediff(raider),
                "The engine-off cleanup removes leftover suppression hediffs");
            Check(map.GetComponent<MapComponent_RaidSuppressionCleanup>() != null, "The cleanup map component is installed regardless of engine");
            while (component.ActiveCount > 0) component.Decay();

            // A higher-priority provider (CE stand-in) takes over and owns the reaction.
            var mock = new MockCEProvider();
            SuppressionService.Register(mock);
            try
            {
                Check(SuppressionService.ActiveProvider == mock && SuppressionService.HasExternalBehavior && SuppressionService.IsReacting(raider),
                    "A registered CE-style provider (priority 100) overrides the built-in one");
                Patch_RaidAI_NearMiss.Postfix(colonist);
                Check(component.LevelOf(colonist) == 0f && !HasSuppressionHediff(colonist), "With an external provider active the built-in suppression adds nothing");
                raider.mindState.duty = new PawnDuty(RaidDutyDefOf.HD_RaidWithdraw, far, 2f);
                bool gotoNull = Give(gotoFocus, raider) == null;
                raider.mindState.duty = new PawnDuty(RaidDutyDefOf.HD_RaidHold, far, 2f);
                Check(gotoNull && Give(hold, raider) == null, "While the external reaction runs, GotoFocus and HoldPosition give no Job");
                int walking = Moving(raider, new IntVec3(SupX - 5, 0, SupZ));
                RaidDuties.Interrupt(raider, urgent: false);
                Check(raider.CurJob?.loadID == walking, $"A non-urgent interrupt leaves the external reaction alone ({raider.CurJobDef?.defName})");
                RaidDuties.Interrupt(raider, urgent: true);
                Check(raider.CurJob?.loadID != walking, $"Withdrawal (urgent) still interrupts ({raider.CurJobDef?.defName})");
            }
            finally
            {
                SuppressionService.ClearOverrideForTests();
            }
            Check(SuppressionService.ActiveProvider is BuiltInSuppressionProvider && !SuppressionService.IsReacting(raider), "Removing the CE stand-in restores the built-in provider");
            int walk2 = Moving(raider, new IntVec3(SupX - 5, 0, SupZ));
            RaidDuties.Interrupt(raider, urgent: false);
            Check(raider.CurJob?.loadID != walk2, "With the built-in provider a non-urgent interrupt replaces a walking Job again");
        }
        finally
        {
            SuppressionService.ClearOverrideForTests();
            Invulnerable.Remove(enemy);
            foreach (Pawn p in new[] { raider, covered, colonist, enemy }) if (!p.Destroyed) p.Destroy(DestroyMode.Vanish);
            Discard(squad);
            component?.Decay();
        }
    }

    // ---- Step 4: TacticalTerrain (N5) and squad maneuver (N6) ----

    private const int ManX0 = 96, ManZ0 = 140, ManX1 = 168, ManZ1 = 198;

    private void Place(Pawn p, IntVec3 at) { Body(p); GenSpawn.Spawn(p, at, map); }

    // Synchronous: one 1945 squad in contact, reviewed twice by hand.
    private void Check1945Maneuver(int tick)
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single();
            Pawn leader = squad.leader;
            Check(leader != null && squad.state == CommandState.Normal && squad.members.Count == 12, "1945 maneuver check: a 12-man squad under its own leader");
            RaidMember far = squad.members.First(m => m.Role.defName == "HD_RaidRole_Rifleman");
            IntVec3 leaderCell = new IntVec3(115, 0, 183), farCell = leaderCell + new IntVec3(15, 0, 0), threat = new IntVec3(140, 0, 183);
            int slot = 0;
            foreach (RaidMember m in squad.members)
            {
                if (m.pawn == leader) Place(m.pawn, leaderCell);
                else if (m == far) Place(m.pawn, farCell);
                else { Place(m.pawn, new IntVec3(110 + slot % 4, 0, 180 + slot / 4)); slot++; }
            }
            // The contact halt was given earlier; the squad leader now reviews in contact.
            foreach (RaidMember m in squad.members) RaidDuties.Order(m, RaidOrder.Hold, m.pawn.Position, RaidSquadBrain.HoldRadius, tick - 300);
            // Contact began 600 ticks ago; the leader halted the squad 300 ticks ago.
            squad.ReportContact(tick - 600);
            squad.ReportContact(tick);
            squad.threatCell = threat;
            squad.lastDecisionTick = tick - 300;
            // While his decision on a new event is still pending, nobody is given a maneuver order.
            squad.decisionDueTick = tick + 50;
            RaidSquadBrain.Review(squad, tick - 1);
            Check(squad.members.All(m => m.order == RaidOrder.Hold && m.orderTick == tick - 300),
                "1945: no maneuver order while the squad leader's contact decision is pending");
            squad.decisionDueTick = -1;
            Check(!RaidSquadBrain.InVoiceRange(squad, far, true) && !RaidSquadBrain.InVoiceRange(squad, far, false)
                    && squad.members.Where(m => m != far).All(m => RaidSquadBrain.InVoiceRange(squad, m, true)),
                $"Voice range: the member {farCell.DistanceTo(leaderCell):0} cells out does not hear the leader; everyone within {RaidSquadBrain.VoiceRangeCombat} does");
            var results = new List<string>();
            int total = 0;
            for (int review = 0; review < 2; review++)
            {
                int at = tick + review;
                RaidSquadBrain.Review(squad, at);
                var changed = squad.members.Where(m => m.orderTick == at).ToList();
                total += changed.Count;
                results.Add(string.Join(",", changed.Select(m => m.Role.defName.Replace("HD_RaidRole_", "") + ":" + m.order)));
                Check(changed.Count >= 1 && changed.Count <= RaidSquadBrain.CommandCapacity1945
                        && changed.All(m => m.order == RaidOrder.Support || m.order == RaidOrder.Move),
                    $"1945 review {review + 1}: the squad leader gives {changed.Count} individual maneuver orders (capacity {RaidSquadBrain.CommandCapacity1945}): {results[review]}");
            }
            Check(far.order == RaidOrder.Hold && far.orderFocus == farCell && far.orderTick == tick - 300,
                $"The member out of voice range keeps its last order ({far.order} at {far.orderFocus})");
            RaidMember support = squad.members.FirstOrDefault(m => m.order == RaidOrder.Support && m.Role.defName == "HD_RaidRole_AutomaticRifleman"),
                flank = squad.members.FirstOrDefault(m => m.order == RaidOrder.Move);
            // Design 5.1: the B team is the BAR team with the assistant squad leader.
            Check(support != null && support.pawn.mindState.duty.def == RaidDutyDefOf.HD_RaidSupport && support.orderFocus.DistanceTo(threat) <= 28f
                    && squad.members.Where(m => m.order == RaidOrder.Support).All(m => m.Role.combatFunction != CombatFunction.Rifle
                        || m.Role.defName == "HD_RaidRole_AssistantSquadLeader"),
                $"The BAR group gets a support position in range of the threat ({support?.Role.defName} at {support?.orderFocus}, {support?.orderFocus.DistanceTo(threat):0.0} cells)");
            Check(flank == null || flank.Role.defName == "HD_RaidRole_Rifleman" || flank.Role.defName == "HD_RaidRole_Grenadier",
                $"Riflemen are the ones sent to the flank ({flank?.Role.defName} to {flank?.orderFocus})");
            Write($"1945 maneuver: {total} orders over two reviews; {string.Join(" | ", results)}");
        }
        finally { Discard(pawns); }
    }

    // Synchronous: a modern squad with a support team, a flank team in place and an idle team.
    private void CheckModernManeuver(int tick)
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single(), alpha = squad.children[0], bravo = squad.children[1], charlie = squad.children[2];
            IntVec3 threat = new IntVec3(145, 0, 170), flankFocus = new IntVec3(127, 0, 178);
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(108 + i, 0, 160));
            for (int i = 0; i < 3; i++)
            {
                Place(alpha.members[i].pawn, new IntVec3(122 + i, 0, 168));
                Place(bravo.members[i].pawn, flankFocus + new IntVec3(i - 1, 0, -1));
                Place(charlie.members[i].pawn, new IntVec3(108 + i, 0, 172));
            }
            Check(new[] { alpha, bravo, charlie }.All(t => t.leader != null && t.leader.Spawned && t.state == CommandState.Normal),
                "Modern maneuver check: three fireteams under their own leaders");
            // Alpha is the fire base in contact; Bravo has reached its flank; Charlie has no order.
            foreach (RaidMember m in alpha.members) RaidDuties.Order(m, RaidOrder.Support, new IntVec3(123, 0, 168), RaidSquadBrain.SupportRadius, tick - 300);
            foreach (RaidMember m in bravo.members) RaidDuties.Order(m, RaidOrder.Move, flankFocus, RaidSquadBrain.MoveRadius, tick - 300);
            alpha.ReportContact(tick - 600);
            alpha.ReportContact(tick);
            alpha.threatCell = threat;
            alpha.lastDecisionTick = tick - 300;
            int charlieFrom = charlie.leader.Position.DistanceToSquared(threat);
            RaidSquadBrain.Review(squad, tick);
            Check(bravo.members.All(m => m.order == RaidOrder.Advance && m.orderFocus == threat && m.orderRadius == RaidSquadBrain.AssaultRadius
                    && m.pawn.mindState.duty.def == RaidDutyDefOf.HD_RaidAdvance),
                "The fireteam that reached its flank position turns to HD_RaidAdvance on the threat: " + string.Join(",", bravo.members.Select(m => m.order + "@" + m.orderFocus)));
            Check(alpha.members.All(m => m.order == RaidOrder.Support), "The fire base keeps supporting while the flank team assaults");
            IntVec3 bound = charlie.members[0].orderFocus;
            Check(charlie.members.All(m => m.order == RaidOrder.Move && m.orderFocus == bound) && bound.Standable(map)
                    && bound.DistanceToSquared(threat) < charlieFrom && bound.DistanceTo(threat) >= MapComponent_RaidTerrain.BoundMinFromThreat - 2f,
                $"The idle rear team bounds forward under the fire base's cover ({charlie.leader.Position} -> {bound}, {bound.DistanceTo(threat):0.0} cells from the threat)");
        }
        finally { Discard(pawns); }
    }

    private const int TerSX = 17, TerSZ = 26;

    // Synchronous: sectors are computed on demand or by ticking the component by hand.
    private void CheckTerrain(int tick)
    {
        var terrain = MapComponent_RaidTerrain.For(map);
        Check(terrain != null && terrain.FullScanQueued, "The terrain map component is installed and the squad reviews queued its sector scan");
        int computed = 0;
        for (int sz = 0; sz < terrain.sectorsZ; sz++)
            for (int sx = 0; sx < terrain.sectorsX; sx++)
                if (terrain.IsComputed(sx, sz)) computed++;
        Check(computed >= terrain.SectorCount - terrain.PendingSectors && computed > terrain.SectorCount / 2,
            $"The time-sliced scan covered the map during the run ({computed}/{terrain.SectorCount} sectors computed, {terrain.PendingSectors} pending)");
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        while (terrain.PendingSectors > 0) terrain.MapComponentTick();
        // At most 24 sectors per tick.
        for (int k = 0; k < 40; k++) terrain.GetSector(k % 10, 34 + k / 10);
        for (int k = 0; k < 40; k++) terrain.MarkDirty(new IntVec3(k % 10 * MapComponent_RaidTerrain.SectorSize, 0, (34 + k / 10) * MapComponent_RaidTerrain.SectorSize));
        int queued = terrain.PendingSectors;
        terrain.MapComponentTick();
        Check(queued == 40 && terrain.PendingSectors == 40 - MapComponent_RaidTerrain.SectorsPerTick,
            $"One tick computes at most {MapComponent_RaidTerrain.SectorsPerTick} dirty sectors ({queued} -> {terrain.PendingSectors})");
        while (terrain.PendingSectors > 0) terrain.MapComponentTick();

        int x0 = TerSX * MapComponent_RaidTerrain.SectorSize, z0 = TerSZ * MapComponent_RaidTerrain.SectorSize;
        MapComponent_RaidTerrain.TerrainSector open = terrain.GetSector(TerSX, TerSZ);
        Check(open.computed && open.walkableCount == 36 && open.coverCount == 0 && open.roofedCount == 0 && open.doorCount == 0 && open.bestCoverCell.IsValid,
            $"A cleared 6x6 sector: 36 walkable, no cover, roof or door (walkable {open.walkableCount}, cover {open.coverCount})");
        // A wall line, a door and one roofed cell.
        map.roofGrid.SetRoof(new IntVec3(x0 + 5, 0, z0 + 4), RoofDefOf.RoofConstructed);
        for (int x = x0; x <= x0 + 3; x++) Wall(x, z0 + 2);
        IntVec3 doorCell = new IntVec3(x0 + 4, 0, z0 + 2);
        Thing door = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.WoodLog), doorCell, map);
        Check(!terrain.IsComputed(TerSX, TerSZ) && terrain.PendingSectors > 0, "Building walls marks the sector dirty and queues it");
        MapComponent_RaidTerrain.TerrainSector built = terrain.GetSector(TerSX, TerSZ);
        int expectWalkable = 36 - 4 - (doorCell.Standable(map) ? 0 : 1);
        IntVec3 best = built.bestCoverCell;
        Check(built.walkableCount == expectWalkable && built.coverCount >= 1 && built.roofedCount == 1 && built.doorCount == 1
                && best.IsValid && best.Standable(map) && best != doorCell && Math.Abs(best.z - (z0 + 2)) == 1
                && built.bestCoverScore >= MapComponent_RaidTerrain.CoverScoreThreshold,
            $"The built sector counts walls, cover, roof and door, and its best cell is beside the wall (walkable {built.walkableCount}/{expectWalkable}, cover {built.coverCount}, roof {built.roofedCount}, door {built.doorCount}, best {best} {built.bestCoverScore:0.00})");
        foreach (Thing t in map.listerThings.ThingsOfDef(ThingDefOf.Wall).Where(w => w.Position.z == z0 + 2 && w.Position.x >= x0 && w.Position.x <= x0 + 3).ToList())
            t.Destroy(DestroyMode.Vanish);
        door.Destroy(DestroyMode.Vanish);
        Check(!terrain.IsComputed(TerSX, TerSZ), "Removing the walls marks the sector dirty again");
        while (terrain.PendingSectors > 0) terrain.MapComponentTick();
        MapComponent_RaidTerrain.TerrainSector cleared = terrain.GetSector(TerSX, TerSZ);
        Check(cleared.walkableCount == 36 && cleared.coverCount == 0 && cleared.doorCount == 0 && cleared.roofedCount == 1,
            $"After the queue runs the sector has no cover again (walkable {cleared.walkableCount}, cover {cleared.coverCount}, roof {cleared.roofedCount})");

        // Tactical queries: an open field with a sandbag line, the threat to the east.
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        ThingDef sandbags = DefDatabase<ThingDef>.GetNamed("Sandbags");
        for (int z = 164; z <= 176; z++) GenSpawn.Spawn(ThingMaker.MakeThing(sandbags, GenStuff.DefaultStuffFor(sandbags)), new IntVec3(120, 0, z), map);
        IntVec3 from = new IntVec3(108, 0, 170), threat = new IntVec3(136, 0, 170);
        IntVec3 support = terrain.FindSupportPosition(from, threat, high);
        Check(support.IsValid && support.Standable(map) && !Danger.InFunnel(high, support) && !Danger.IsChoke(support)
                && support.DistanceTo(threat) >= 10f && support.DistanceTo(threat) <= 28f && GenSight.LineOfSight(support, threat, map),
            $"FindSupportPosition: a standable cell in sight of the threat 10-28 cells out ({support}, {support.DistanceTo(threat):0.0} cells, cover {CoverUtility.TotalSurroundingCoverScore(support, map):0.00})");
        IntVec3 flank = terrain.FindFlankPosition(from, threat, support, high, 1);
        IntVec3 other = terrain.FindFlankPosition(from, threat, support, high, -1);
        Check(flank.IsValid && flank.Standable(map) && !Danger.InFunnel(high, flank) && flank.DistanceTo(threat) >= 12f && flank.DistanceTo(threat) <= 28f
                && flank.DistanceTo(support) >= MapComponent_RaidTerrain.FlankMinFromSupport && other.IsValid && (flank.z - threat.z) * (other.z - threat.z) < 0,
            $"FindFlankPosition: standable flank cells on either side of the threat line ({flank} / {other}, {flank.DistanceTo(threat):0.0} cells from the threat, {flank.DistanceTo(support):0.0} from support)");
        IntVec3 bound = terrain.FindBoundPosition(from, threat, threat, high);
        Check(bound.IsValid && bound.Standable(map) && bound.DistanceToSquared(threat) < from.DistanceToSquared(threat) && bound.DistanceTo(threat) >= 12f
                && bound.DistanceTo(from) <= 26f,
            $"FindBoundPosition: a standable cell one bound toward the threat, not too close ({from} -> {bound}, {bound.DistanceTo(threat):0.0} cells left)");

        // A fatal funnel on the chosen support position: the next search avoids it.
        Danger.Record(high, DangerKind.Hit, support, 900401, 10f, IntVec3.Invalid, tick);
        Danger.Record(high, DangerKind.Hit, support + new IntVec3(0, 0, 1), 900402, 10f, IntVec3.Invalid, tick);
        Check(Danger.InFunnel(high, support), $"Two casualties make a fatal funnel at the support position {support}");
        IntVec3 support2 = terrain.FindSupportPosition(from, threat, high);
        IntVec3 flank2 = terrain.FindFlankPosition(from, threat, support2, high, 1);
        IntVec3 bound2 = terrain.FindBoundPosition(from, threat, threat, high);
        Check(support2.IsValid && support2 != support && !Danger.InFunnel(high, support2)
                && (!flank2.IsValid || !Danger.InFunnel(high, flank2)) && (!bound2.IsValid || !Danger.InFunnel(high, bound2)),
            $"With the funnel remembered every query avoids it (support {support2}, flank {flank2}, bound {bound2})");
    }

    // ---- Step 5: platoon brain (N7) and autonomous withdrawal (N10) ----

    private const int PltX = 110, PltZ = 170, PltWallX = 120, PltEnemyX = 126;

    private static float Approx(float v) => (float)Math.Round(v, 3);

    private static string PlanText(RaidForce f)
    {
        OperationPlan p = f.Plan;
        return $"coa={p.currentCoa} alts={p.alternativesTried} side={p.flankSide} withdrawing={p.withdrawing} rally={p.rallyPoint} obj={p.objectiveCell} sbf={p.sbfCell}"
            + $" aslt={p.assaultPos} initialRatio={p.initialPowerRatio:0.00} progress={p.lastProgressTick} task={f.roots[0].task} initialMembers={f.initialMemberCount}";
    }

    private void SetPlanForSave(int tick)
    {
        RaidForce f = n1Ids.Select(Force).First(x => x != null && x.roots[0].def.defName == "HD_RaidUnit_Marine_RifleSquad");
        OperationPlan p = f.Plan;
        SetDroneForSave(f, tick);
        p.currentCoa = CoaKind.SingleEnvelopmentLeft;
        p.alternativesTried = 1;
        p.flankSide = -1;
        p.withdrawing = true;
        p.rallyPoint = new IntVec3(0, 0, map.Center.z);
        p.objectiveCell = map.Center + new IntVec3(10, 0, 0);
        p.sbfCell = map.Center + new IntVec3(-5, 0, 3);
        p.assaultPos = map.Center + new IntVec3(4, 0, -12);
        p.initialPowerRatio = 2.5f;
        p.lastProgressTick = tick - 100;
        f.roots[0].task = SquadTask.Flank;
        planForceId = f.id;
        planSnapshot = PlanText(f);
        Write("Plan before save: " + planSnapshot);
    }

    private void CheckPlanAfterLoad()
    {
        RaidForce f = Force(planForceId);
        string now = f == null ? "<missing>" : PlanText(f);
        Check(now == planSnapshot, $"Save/load keeps the operation plan, squad task and initial strength ({now})");
        SquadDroneState drones = f.roots[0].drones;
        string droneNow = drones == null ? "<missing>" : DroneText(drones);
        Check(droneNow == droneSnapshot && drones.activeDrone != null && drones.activeDrone.Spawned && drones.activeDrone.Map == map,
            $"Save/load keeps the squad's drone state and the flying drone reference ({droneNow})");
        drones.strikeApproved = false;
        // The test plan is withdrawn so the rest of the run is unaffected.
        f.Plan.withdrawing = false;
        f.roots[0].task = SquadTask.None;
        foreach (RaidMember m in f.AllMembers.Where(m => m.order == RaidOrder.Withdraw).ToList()) RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, GenTicks.TicksGame);
    }

    private void PlaceSquad(List<Pawn> pawns)
    {
        for (int i = 0; i < pawns.Count; i++) Place(pawns[i], new IntVec3(PltX + i % 3, 0, PltZ - 2 + i / 3));
    }

    // Synchronous: an enemy behind a wall counts nothing; once seen it counts once however many units know it.
    private void CheckCombatPower(int tick)
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        for (int z = PltZ - 10; z <= PltZ + 10; z++) Wall(PltWallX, z);
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        Pawn enemy = Shooter(new IntVec3(PltEnemyX, 0, PltZ));
        try
        {
            PlaceSquad(pawns);
            List<RaidMember> present = Present(force).ToList();
            Check(force.initialMemberCount == 12 && present.Count == 12, $"Registration records the strength the force was raised with ({force.initialMemberCount})");
            RaidSquadBrain.ScanSight(present, map, tick);
            float hidden = RaidPlatoonBrain.ComputeCombatPower(force, tick, out float friendly, out float enemyHidden);
            Check(!TracksOf(force, enemy.thingIDNumber).Any() && enemyHidden == 0f && friendly > 0f
                    && Math.Abs(hidden - friendly / RaidPlatoonBrain.MinEnemyPower) < 0.001f,
                $"An unseen enemy behind a wall adds no enemy power (friendly {friendly:0.00}, enemy {enemyHidden:0.00}, ratio {hidden:0.0})");
            float expectFriendly = present.Sum(m => RaidPlatoonBrain.WeaponWeight(m.pawn) * RaidPlatoonBrain.ShooterFactor(m.pawn));
            Check(Math.Abs(friendly - expectFriendly) < 0.001f && present.Any(m => RaidPlatoonBrain.WeaponWeight(m.pawn) == 2.5f),
                $"Friendly power sums weapon weight x shooter state over present members; automatic weapons weigh 2.5 ({string.Join(",", present.Select(m => RaidPlatoonBrain.WeaponWeight(m.pawn).ToString("0.0")))})");
            Clear(CellRect.FromLimits(PltWallX, PltZ - 10, PltWallX, PltZ + 10));
            RaidSquadBrain.ScanSight(present, map, tick);
            // Whoever else of the colony is in sight is not part of the sum.
            foreach (RaidUnit u in force.AllUnits)
                foreach (ContactTrack other in u.Situation.contacts.Where(c => c.targetId != enemy.thingIDNumber).ToList())
                {
                    Write($"Combat power: another contact left out: {other.kind} at {other.estimatedCell} (id {other.targetId})");
                    u.Situation.contacts.Remove(other);
                }
            // A second unit hears of the same enemy: it is still one enemy.
            force.roots[0].Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Automatic, ContactSource.Report, 30, tick);
            int holders = force.AllUnits.Count(u => u.Situation.Find(enemy.thingIDNumber, IntVec3.Invalid) != null);
            float seen = RaidPlatoonBrain.ComputeCombatPower(force, tick, out _, out float enemySeen);
            float expect = RaidPlatoonBrain.ContactPowerWeight(ContactKind.Automatic) * RaidPlatoonBrain.DefenderCoverFactor;
            Check(holders >= 2 && Math.Abs(enemySeen - expect) < 0.001f && seen < hidden,
                $"Once observed the enemy counts once ({holders} units know it, enemy power {enemySeen:0.00} = {expect:0.00}, ratio {seen:0.00})");
            float faded = RaidPlatoonBrain.ObservedEnemyPower(force, tick + UnitSituation.ContactFadeTicks);
            Check(faded == 0f, "A contact older than the fade time no longer counts");
            float cohesion = RaidPlatoonBrain.ComputeCohesion(force);
            Check(Math.Abs(cohesion - 1f) < 0.001f && Math.Abs(RaidPlatoonBrain.Cohesion(0.5f, true, 0.4f) - (1f - 0.225f - 0.2f - 0.1f)) < 0.001f,
                $"Cohesion: a whole squad under its leader is 1; half lost, leaderless and 0.4 suppressed is {RaidPlatoonBrain.Cohesion(0.5f, true, 0.4f):0.000}");
        }
        finally
        {
            Discard(pawns);
            Invulnerable.Remove(enemy);
            if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish);
        }
    }

    // Evaluations 3600 ticks apart under the same losses, the enemy reported again each time; returns the decisions.
    private List<WithdrawalDecision> Pressure(RaidForce force, Pawn enemy, int tick, int casualties, List<RaidMember> spared, List<string> log,
        List<RaidMember> afterAlternative, out bool healthyFights)
    {
        OperationPlan plan = force.Plan;
        void Seen(int at) => force.roots[0].Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Automatic, ContactSource.DirectSight, 30, at);
        RaidPlatoonBrain.InitRallyPoint(force, map);
        plan.objectiveCell = enemy.Position;
        Seen(tick);
        plan.initialPowerRatio = RaidPlatoonBrain.ComputeCombatPower(force, tick, out _, out _);
        plan.lastProgressTick = tick;
        var decisions = new List<WithdrawalDecision> { RaidPlatoonBrain.EvaluateWithdrawal(force, map, tick) };
        healthyFights = decisions[0] == WithdrawalDecision.Continue && !plan.withdrawing && plan.alternativesTried == 0
            && plan.lastPressure < plan.lastWill * RaidPlatoonBrain.AlternativeThreshold;
        log.Add($"healthy {decisions[0]} P={plan.lastPressure:0.00} W={plan.lastWill:0.00}");
        foreach (RaidMember m in force.AllMembers.Where(m => !m.Billet.commander && m.pawn.Spawned && !spared.Contains(m)).Take(casualties).ToList()) Down(m.pawn);
        for (int n = 1; n <= 4 && !plan.withdrawing; n++)
        {
            int at = tick + n * (int)RaidPlatoonBrain.StallTicks;
            Seen(at);
            int sideBefore = plan.flankSide;
            WithdrawalDecision d = RaidPlatoonBrain.EvaluateWithdrawal(force, map, at);
            decisions.Add(d);
            if (d == WithdrawalDecision.AlternativeCoa && afterAlternative.Count == 0)
                afterAlternative.AddRange(spared.Select(m => new RaidMember { order = m.order, orderFocus = m.orderFocus }));
            log.Add($"eval{n} {d} P={plan.lastPressure:0.00} W={plan.lastWill:0.00} ratio={plan.lastRatio:0.00}/{plan.initialPowerRatio:0.00} cohesion={plan.lastCohesion:0.00} side {sideBefore}->{plan.flankSide} alts={plan.alternativesTried}");
        }
        return decisions;
    }

    // Synchronous: the same losses on a Marine and a 1945 squad; alternatives come first, then withdrawal.
    private void CheckWithdrawal(int tick)
    {
        Check(RaidPlatoonBrain.Will(false, 0) < RaidPlatoonBrain.Will(true, 0) && RaidPlatoonBrain.Will(false, 1) < RaidPlatoonBrain.Will(true, 2)
                && RaidPlatoonBrain.Judge(0.9f, RaidPlatoonBrain.Will(false, 0), 0, 0.3f, 0.7f) == WithdrawalDecision.Withdraw
                && RaidPlatoonBrain.Judge(0.9f, RaidPlatoonBrain.Will(true, 0), 0, 0.3f, 0.7f) == WithdrawalDecision.Continue
                && RaidPlatoonBrain.Judge(0.9f, RaidPlatoonBrain.Will(true, 1), 1, 0.3f, 0.7f) == WithdrawalDecision.AlternativeCoa
                && RaidPlatoonBrain.Judge(0.2f, RaidPlatoonBrain.Will(false, 0), 0, 0.8f, 0.7f) == WithdrawalDecision.Withdraw,
            $"Will: 1945 {RaidPlatoonBrain.Will(false, 1):0.000}/{RaidPlatoonBrain.Will(false, 0):0.000}, Marine {RaidPlatoonBrain.Will(true, 2):0.000}/{RaidPlatoonBrain.Will(true, 1):0.000}/{RaidPlatoonBrain.Will(true, 0):0.000}; pressure 0.9 withdraws 1945 but not Marine; 75% casualties withdraw at once");
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        var results = new Dictionary<string, int>();
        foreach (bool marine in new[] { true, false })
        {
            Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
            List<Pawn> pawns = Generate(marine ? high : low, marine ? 2000 : 1500, out RaidForce force);
            Pawn enemy = Shooter(new IntVec3(PltEnemyX, 0, PltZ));
            string name = marine ? "Marine" : "1945";
            try
            {
                PlaceSquad(pawns);
                OperationPlan plan = force.Plan;
                // The flank team is on its way to the first axis when the course of action changes.
                MapComponent_RaidTerrain terrain = MapComponent_RaidTerrain.For(map);
                RaidUnit mover = marine ? force.roots[0].children[1] : force.roots[0];
                List<RaidMember> moving = mover.members.Where(m => !m.Billet.commander).Take(2).ToList();
                IntVec3 firstFlank = terrain.FindFlankPosition(moving[0].pawn.Position, enemy.Position, IntVec3.Invalid, force.faction, plan.flankSide);
                foreach (RaidMember m in moving) RaidDuties.Order(m, RaidOrder.Move, firstFlank, RaidSquadBrain.MoveRadius, tick);
                var log = new List<string>();
                var reoriented = new List<RaidMember>();
                List<WithdrawalDecision> decisions = Pressure(force, enemy, tick, 6, moving, log, reoriented, out bool healthyFights);
                Write($"{name} withdrawal: " + string.Join(" | ", log));
                Check(healthyFights,
                    $"{name}: a whole squad keeps fighting ({log[0]})");
                int alternatives = RaidPlatoonBrain.MaxAlternatives(force);
                int withdrawAt = decisions.IndexOf(WithdrawalDecision.Withdraw);
                Check(withdrawAt == alternatives + 1 && decisions.Skip(1).Take(alternatives).All(d => d == WithdrawalDecision.AlternativeCoa)
                        && plan.alternativesTried == alternatives && plan.withdrawing,
                    $"{name}: under 50% losses and a stall it tries {alternatives} other course(s) of action before withdrawing (decisions {string.Join(",", decisions)})");
                results[name] = withdrawAt;
                // After the first alternative the flank side flipped: members moving on the old axis go to the new one, or halt.
                Check(firstFlank.IsValid && reoriented.Count == moving.Count
                        && reoriented.All(r => r.order == RaidOrder.Move && (r.orderFocus.z - PltZ) * (firstFlank.z - PltZ) < 0 || r.order == RaidOrder.Hold),
                    $"{name}: the alternative course of action sends the flanking members to the other side ({firstFlank} -> {string.Join(",", reoriented.Select(r => r.order + "@" + r.orderFocus))})");
                Check(moving.All(m => m.order == RaidOrder.Withdraw),
                    $"{name}: the withdrawal reaches the members who were flanking ({string.Join(",", moving.Select(m => m.order.ToString()))})");
                IntVec3 rally = plan.rallyPoint;
                List<RaidMember> present = Present(force).ToList();
                Check(rally.IsValid && rally.OnEdge(map) && rally.Standable(map) && force.roots[0].task == SquadTask.Withdraw
                        && present.Count > 0 && present.All(m => m.order == RaidOrder.Withdraw && m.orderFocus == rally && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidWithdraw),
                    $"{name}: every member still standing withdraws to the rally point {rally} on the map edge ({present.Count} members; {string.Join(",", present.Select(m => m.order + "@" + m.orderFocus + "/" + m.pawn.mindState.duty?.def.defName))})");
                Job exit = Give(new JobGiver_RaidGotoFocus(), present[0].pawn);
                Check(exit != null && exit.def == JobDefOf.Goto && exit.exitMapOnArrival,
                    $"{name}: the withdrawal Goto leaves the map on arrival at the edge ({exit?.def.defName}, exit={exit?.exitMapOnArrival})");
                // The squad brain does not override the withdrawal.
                int at = tick + 5 * (int)RaidPlatoonBrain.StallTicks;
                RaidUnit drill = RaidSquadBrain.DrillUnit(present[0]);
                drill.ReportContact(at);
                drill.threatCell = enemy.Position;
                RaidSquadBrain.Decide(drill, at);
                RaidSquadBrain.Review(force.roots[0], at);
                Check(Present(force).All(m => m.order == RaidOrder.Withdraw && m.orderFocus == rally),
                    $"{name}: the squad's contact drill and review keep the withdrawal order");
            }
            finally
            {
                Discard(pawns);
                Invulnerable.Remove(enemy);
                if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish);
            }
        }
        Check(results["1945"] < results["Marine"], $"Under the same losses the 1945 squad withdraws earlier (evaluation {results["1945"]}) than the Marine squad ({results["Marine"]})");
    }

    // Synchronous: a 1945 platoon facing an observed position; control measures, tasks, the flank side and the 600-tick stagger.
    private void CheckPlatoonPlan(int tick)
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        List<Pawn> pawns = Generate(low, 3400, out RaidForce force);
        try
        {
            for (int i = 0; i < pawns.Count; i++) Place(pawns[i], new IntVec3(100 + i % 8, 0, 166 + i / 8));
            force.UpdateCommand(tick);
            RaidUnit platoon = force.roots.Single();
            OperationPlan plan = force.Plan;
            // A strongpoint: a machine gun and three riflemen, as the squads reported them.
            IntVec3 obj = new IntVec3(130, 0, 168);
            RaidUnit first = platoon.children[0];
            first.Situation.Observe(900501, obj, ContactKind.Turret, ContactSource.DirectSight, 30, tick);
            first.Situation.Observe(900502, obj + new IntVec3(0, 0, 2), ContactKind.Automatic, ContactSource.DirectSight, 30, tick);
            platoon.children[1].Situation.Observe(900503, obj + new IntVec3(1, 0, -2), ContactKind.Automatic, ContactSource.Report, 30, tick);
            platoon.children[1].Situation.Observe(900501, obj, ContactKind.Turret, ContactSource.Report, 30, tick);
            first.ReportContact(tick);
            first.threatCell = obj;
            int due = tick;
            while ((due + force.id * 97) % RaidPlatoonBrain.PlatoonIntervalTicks != 0) due++;
            int notDue = due + 1;
            RaidPlatoonBrain.Tick(force, notDue);
            Check(plan.lastDecisionTick != notDue && plan.rallyPoint.IsValid && plan.rallyPoint.OnEdge(map),
                $"Off its 600-tick slot the platoon only fixes its rally point on arrival ({plan.rallyPoint})");
            RaidPlatoonBrain.Tick(force, due);
            float ratio = RaidPlatoonBrain.ComputeCombatPower(force, due, out float friendly, out float enemy);
            Check(plan.lastDecisionTick == due && plan.objectiveCell.IsValid && plan.objectiveCell.InHorDistOf(obj, 3f) && plan.initialPowerRatio > 0f
                    && Math.Abs(enemy - (5f + 3f + 3f) * RaidPlatoonBrain.DefenderCoverFactor) < 0.001f,
                $"On its slot the platoon places the objective on the observed enemy ({plan.objectiveCell}, enemy power {enemy:0.00} from 3 contacts, ratio {ratio:0.00})");
            Check(plan.sbfCell.IsValid && plan.sbfCell.DistanceTo(obj) <= 30f && GenSight.LineOfSight(plan.sbfCell, plan.objectiveCell, map)
                    && plan.assaultPos.IsValid && plan.assaultPos.DistanceTo(plan.sbfCell) >= MapComponent_RaidTerrain.FlankMinFromSupport,
                $"Control measures: support-by-fire {plan.sbfCell} ({plan.sbfCell.DistanceTo(obj):0.0} cells, in sight) and assault position {plan.assaultPos}");
            string tasks = string.Join(",", platoon.children.Select(c => c.task));
            Check(platoon.task == SquadTask.None && platoon.children[0].task == SquadTask.Support
                    && (plan.currentCoa == CoaKind.DirectAttack ? platoon.children[1].task == SquadTask.MainEffort : platoon.children[1].task == SquadTask.Flank)
                    && platoon.children[2].task != SquadTask.None,
                $"Squad tasks follow the course of action {plan.currentCoa} (ratio {ratio:0.00}): {tasks}");
            IntVec3 before = plan.assaultPos;
            RaidPlatoonBrain.TryAlternativeCoa(force, map, due + 1);
            Check(plan.flankSide == -1 && plan.alternativesTried == 1 && plan.currentCoa == CoaKind.SingleEnvelopmentLeft
                    && plan.assaultPos.IsValid && (before.z - obj.z) * (plan.assaultPos.z - obj.z) < 0,
                $"The alternative course of action moves the assault position to the other side of the objective ({before} -> {plan.assaultPos})");
            Write($"Platoon plan: {PlanText(force)} tasks={tasks}");
        }
        finally { Discard(pawns); }
    }

    // ---- Step 6: fire control (N8) and room clearing (N11) ----

    private static void Shots(RaidUnit unit, int fired, int received, int tick)
    {
        unit.fireWindowStartTick = tick; unit.shotsFiredWindow = 0; unit.shotsReceivedWindow = 0;
        for (int i = 0; i < fired; i++) RaidFireControl.RecordShotFired(unit, tick);
        for (int i = 0; i < received; i++) RaidFireControl.RecordShotReceived(unit, tick);
    }

    // Synchronous: a Marine squad; alpha supports, bravo moves on the assault position.
    private void CheckFireControl(int tick)
    {
        var shotPatch = Harmony.GetPatchInfo(AccessTools.Method(typeof(Verb_LaunchProjectile), "TryCastShot"))?.Postfixes.Select(x => x.PatchMethod.DeclaringType.Name).ToList();
        Check(shotPatch != null && shotPatch.Contains("Patch_RaidAI_ShotFired"), "Shots fired are counted from Verb_LaunchProjectile.TryCastShot");
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        IntVec3 objective = new IntVec3(150, 0, 170);
        Pawn enemy = Shooter(objective + new IntVec3(4, 0, 0));
        try
        {
            RaidUnit squad = force.roots.Single(), alpha = squad.children[0], bravo = squad.children[1], charlie = squad.children[2];
            OperationPlan plan = force.Plan;
            RaidCommNet net = force.CommNet;
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(110 + i, 0, 160));
            IntVec3 assaultFocus = new IntVec3(136, 0, 182);
            for (int i = 0; i < 3; i++)
            {
                Place(alpha.members[i].pawn, new IntVec3(118 + i, 0, 168));
                Place(bravo.members[i].pawn, new IntVec3(112 + i, 0, 180));
                Place(charlie.members[i].pawn, new IntVec3(110 + i, 0, 174));
            }
            force.UpdateCommand(tick);
            Check(new[] { alpha, bravo }.All(t => t.leader != null && t.leader.Spawned), "Fire control check: a Marine squad with alpha and bravo team leaders");

            // Fire superiority: shot counts first.
            Shots(alpha, 5, 0, tick);
            bool fewShots = RaidFireControl.HasFireSuperiority(alpha, tick);
            Shots(alpha, 6, 4, tick);
            bool outshot = RaidFireControl.HasFireSuperiority(alpha, tick);
            Shots(alpha, 6, 3, tick);
            bool superior = RaidFireControl.HasFireSuperiority(alpha, tick);
            bool expired = RaidFireControl.HasFireSuperiority(alpha, tick + RaidFireControl.FireWindowTicks);
            Check(!fewShots && !outshot && superior && !expired,
                $"Fire superiority needs >= {RaidFireControl.MinShotsForSuperiority} shots and twice those received in the {RaidFireControl.FireWindowTicks}-tick window (5/0 {fewShots}, 6/4 {outshot}, 6/3 {superior}, window over {expired})");
            // An observed enemy still firing on the team denies it; once it is seen pressed, it counts as suppressed.
            Shots(alpha, 8, 2, tick);
            alpha.Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Automatic, ContactSource.IncomingFire, 30, tick);
            bool firing = RaidFireControl.HasFireSuperiority(alpha, tick);
            int later = tick + RaidFireControl.QuietTicks;
            Shots(alpha, 8, 2, later);
            bool quiet = RaidFireControl.HasFireSuperiority(alpha, later);
            Shots(alpha, 8, 2, tick);
            alpha.Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Automatic, ContactSource.DirectSight, 30, tick);
            bool seenFiring = RaidFireControl.HasFireSuperiority(alpha, tick);
            GameComponent_RaidSuppression.Instance.AddSuppression(enemy, 0.6f);
            bool pressed = RaidFireControl.HasFireSuperiority(alpha, tick);
            Check(!firing && quiet && !seenFiring && SuppressionService.State(enemy) >= SuppressionState.Pressed && pressed,
                $"Observed enemy fire: firing denies superiority ({firing}), quiet for {RaidFireControl.QuietTicks} ticks allows it ({quiet}), in sight and unsuppressed denies ({seenFiring}), in sight and {SuppressionService.State(enemy)} allows ({pressed})");
            alpha.Situation.contacts.Clear();

            // Assault signal: fire superiority + the assault team at its position + a comm link.
            foreach (RaidMember m in alpha.members) RaidDuties.Order(m, RaidOrder.Support, new IntVec3(119, 0, 168), RaidSquadBrain.SupportRadius, tick);
            foreach (RaidMember m in bravo.members) RaidDuties.Order(m, RaidOrder.Move, assaultFocus, RaidSquadBrain.MoveRadius, tick);
            plan.assaultSignaled = false;
            Shots(alpha, 0, 0, tick);
            bool noFire = RaidFireControl.EvaluateAssaultSignal(force, alpha, bravo, map, tick);
            Shots(alpha, 8, 2, tick);
            bool notArrived = RaidFireControl.EvaluateAssaultSignal(force, alpha, bravo, map, tick);
            for (int i = 0; i < 3; i++) Teleport(bravo.members[i].pawn, assaultFocus + new IntVec3(i - 1, 0, 0));
            // Jammed radio and out of voice and hand-signal range: the signal cannot be passed.
            net.radioJammed = true;
            bool jammed = RaidFireControl.EvaluateAssaultSignal(force, alpha, bravo, map, tick);
            net.radioJammed = false;
            bool signaled = RaidFireControl.EvaluateAssaultSignal(force, alpha, bravo, map, tick);
            Check(!noFire && !notArrived && !jammed && signaled && plan.assaultSignaled && plan.assaultSignalTick == tick,
                $"Assault signal: not without fire superiority ({noFire}), not before the assault team arrives ({notArrived}), not without a comm link ({jammed}, {alpha.leader.Position.DistanceTo(bravo.leader.Position):0} cells apart), given with all three ({signaled} at {plan.assaultSignalTick})");

            // Restrictive fire line: 7 cells with comms, 11 when the assault cannot reach the support leader.
            void AssaultAt(int d) { for (int i = 0; i < 3; i++) Teleport(bravo.members[i].pawn, objective + new IntVec3(-d - i, 0, 0)); }
            AssaultAt(9);
            bool commsAt9 = RaidFireControl.ShouldLiftSupportFire(force, alpha, bravo, objective, map, tick);
            AssaultAt(6);
            bool commsAt6 = RaidFireControl.ShouldLiftSupportFire(force, alpha, bravo, objective, map, tick);
            AssaultAt(9);
            net.radioJammed = true;
            bool cutAt9 = RaidFireControl.ShouldLiftSupportFire(force, alpha, bravo, objective, map, tick);
            AssaultAt(12);
            bool cutAt12 = RaidFireControl.ShouldLiftSupportFire(force, alpha, bravo, objective, map, tick);
            net.radioJammed = false;
            Check(!commsAt9 && commsAt6 && cutAt9 && !cutAt12,
                $"Lift fire: with comms at 6 cells ({commsAt6}) not 9 ({commsAt9}); comms cut, already at 9 cells ({cutAt9}) not 12 ({cutAt12})");

            // In the review: support stops firing into the objective and holds; the fire line reopens when the assault pulls back.
            AssaultAt(5);
            alpha.ReportContact(tick);
            alpha.threatCell = objective;
            // Step 16: the fire line is drawn around the platoon's objective.
            plan.objectiveCell = objective;
            RaidFireControl.Review(squad, map, objective, tick);
            Check(plan.rflActive && alpha.members.All(m => m.order == RaidOrder.Hold && m.orderFocus == m.pawn.Position && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold),
                "With the assault inside the fire line the support team lifts its fire and holds where it is (HD_RaidHold)");
            AssaultAt(16);
            RaidFireControl.Review(squad, map, objective, tick + 1);
            Check(!plan.rflActive, "The restrictive fire line clears once the assault moves away");
            plan.objectiveCell = IntVec3.Invalid;
            Write($"Fire control: signal at {plan.assaultSignalTick}, alpha {alpha.leader.Position}, bravo {bravo.leader.Position}, objective {objective}");
        }
        finally
        {
            force.CommNet.radioJammed = false;
            Discard(pawns);
            Invulnerable.Remove(enemy);
            if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish);
        }
    }

    private static readonly IntVec3 RoomWestDoor = new IntVec3(140, 0, 184), RoomSouthDoor = new IntVec3(144, 0, 180);

    // A roofed 7x7 room (walls 140..148 x 180..188) with an unowned wooden door west and south.
    private void BuildClearRoom()
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        const int RX0 = 140, RZ0 = 180, RX1 = 148, RZ1 = 188;
        for (int x = RX0; x <= RX1; x++)
            for (int z = RZ0; z <= RZ1; z++)
            {
                var c = new IntVec3(x, 0, z);
                bool edge = x == RX0 || x == RX1 || z == RZ0 || z == RZ1;
                if (!edge) { map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed); continue; }
                if (c == RoomWestDoor || c == RoomSouthDoor) GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.WoodLog), c, map);
                else Wall(x, z);
            }
    }

    // Synchronous: a roofed 7x7 room with a west and a south door; the west door is a fatal funnel.
    private void CheckRoomClear(int tick)
    {
        BuildClearRoom();
        IntVec3 westDoor = RoomWestDoor, southDoor = RoomSouthDoor;
        var rooms = MapComponent_RaidRoomClear.For(map);
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        IntVec3 inside = new IntVec3(145, 0, 185);
        Room room = inside.GetRoom(map);
        Check(rooms != null && room != null && !room.PsychologicallyOutdoors && room.CellCount == 49 && !rooms.IsCleared(high, room, tick),
            $"The room-clear map component is installed and the 7x7 test room is indoors ({room?.CellCount} cells)");
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        Pawn hostile = null;
        try
        {
            IntVec3 from = new IntVec3(130, 0, 172);
            IntVec3 before = rooms.FindEntryDoor(from, room, map, Danger, high);
            Check(before == westDoor, $"Without a funnel the nearest door is the entry ({before})");
            Danger.Record(high, DangerKind.Hit, westDoor, 900601, 10f, IntVec3.Invalid, tick);
            Danger.Record(high, DangerKind.Hit, westDoor + IntVec3.West, 900602, 10f, IntVec3.Invalid, tick);
            IntVec3 door = rooms.FindEntryDoor(from, room, map, Danger, high);
            IntVec3 interior = rooms.FindInteriorCell(room, door, map, Danger, high);
            Check(Danger.InFunnel(high, westDoor) && door == southDoor,
                $"A door inside a fatal funnel is skipped for the other door ({door})");
            Check(interior.IsValid && interior.GetRoom(map) == room && interior.Standable(map) && !Danger.InFunnel(high, interior) && !Danger.IsChoke(interior)
                    && interior.DistanceTo(door) >= 2f && interior.DistanceTo(door) <= 5f,
                $"The interior cell is inside the room 2-5 cells from the door, out of funnels and passages ({interior}, {interior.DistanceTo(door):0.0} cells)");

            // The squad in contact with an enemy inside: one fireteam stacks up at the south door (Step 14), a sibling supports outside.
            RaidUnit squad = force.roots.Single();
            for (int i = 0; i < pawns.Count; i++) Place(pawns[i], new IntVec3(126 + i % 4, 0, 168 + i / 4));
            force.UpdateCommand(tick);
            RaidUnit alpha = squad.children[0];
            alpha.ReportContact(tick - 600);
            alpha.ReportContact(tick);
            alpha.threatCell = inside;
            alpha.lastDecisionTick = tick - 300;
            RaidSquadBrain.Review(squad, tick);
            StackUpState stack = squad.StackUp;
            RaidUnit entry = squad.children.FirstOrDefault(t => t.members.All(m => m.order == RaidOrder.Advance && stack.slots.Contains(m.orderFocus)
                && m.orderRadius == RaidStackUp.HoldRadius(stack.slots.Count, stack.entryTeam.Count) && stack.entryTeam.Contains(m)));
            List<RaidMember> outside = squad.children.Where(t => t != entry).SelectMany(t => t.members).Where(m => m.order == RaidOrder.Support).ToList();
            Check(squad.HasActiveStackUp && stack.stage == StackUpStage.Forming && stack.breachCell == door && stack.interiorCell == interior
                    && entry != null && entry.members.All(m => m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance)
                    && outside.Count > 0 && outside.All(m => m.orderFocus.GetRoom(map) != room && !Danger.InFunnel(high, m.orderFocus)
                        && !RaidStackUp.IsInExposureCone(m.orderFocus, door, stack.entryDir)),
                $"Marine entry: one fireteam stacks up on the south door's wall for {interior}, a sibling supports outside the door's cone at {outside.FirstOrDefault()?.orderFocus} ({RaidForceDebug.DescribeOrders(force)})");
            stack.Clear();

            // Clearing: a hostile in sight inside keeps the room uncleared; once it is gone, the raider inside clears it.
            Pawn raider = entry.members[0].pawn;
            Teleport(raider, interior);
            hostile = Shooter(new IntVec3(146, 0, 186));
            force.Plan.lastProgressTick = tick - 1000;
            bool withHostile = rooms.CheckAndMarkCleared(squad, room, map, tick);
            Invulnerable.Remove(hostile);
            hostile.Destroy(DestroyMode.Vanish);
            bool cleared = rooms.CheckAndMarkCleared(squad, room, map, tick);
            Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
            Check(!withHostile && cleared && rooms.IsCleared(high, room, tick) && force.Plan.lastProgressTick == tick
                    && !rooms.IsCleared(high, room, tick + MapComponent_RaidRoomClear.ClearedLifetimeTicks) && !rooms.IsCleared(low, room, tick),
                $"Room clearing: not with a hostile in sight ({withHostile}); empty, it is cleared for the faction for {MapComponent_RaidRoomClear.ClearedLifetimeTicks} ticks and counts as progress ({cleared}, progress {force.Plan.lastProgressTick})");
            Check(!squad.SelfAndDescendants.SelectMany(u => u.Situation.contacts).Any(t => t.estimatedCell.GetRoom(map) == room),
                "Contacts the squad had placed in the cleared room are dropped");
        }
        finally
        {
            Discard(pawns);
            if (hostile != null) { Invulnerable.Remove(hostile); if (!hostile.Destroyed) hostile.Destroy(DestroyMode.Vanish); }
        }
    }

    // ---- Step 7: Marine FPV drone operations (N9) ----

    private static int Carried(Pawn p, string defName) => DroneCarry.CountCarried(p, DefDatabase<ThingDef>.GetNamed(defName));
    private static void GiveItem(Pawn p, string defName) => p.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(defName)));
    private static void GivePackedDrone(Pawn p) =>
        p.inventory.innerContainer.TryAdd(MinifyUtility.MakeMinified(ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("HD_FPVDrone"))));
    private static int PackedDrones(Pawn p) => p.inventory.innerContainer.OfType<MinifiedThing>().Count(m => m.InnerThing is Building_FpvDrone);
    private static void Ground(SquadDroneState state, int tick)
    {
        if (state.activeDrone != null && !state.activeDrone.Destroyed) state.activeDrone.Destroy(DestroyMode.Vanish);
        state.lastLaunchTick = tick - RaidDrones.LaunchCooldownTicks;
    }

    // Synchronous: a Marine squad's operator beside his assistant squad leader; one hostile in the open, one under a roof.
    private void CheckDrones(int tick)
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        for (int x = 113; x <= 119; x++)
            for (int z = 153; z <= 159; z++) map.roofGrid.SetRoof(new IntVec3(x, 0, z), RoofDefOf.RoofConstructed);
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        var field = MapComponent_RaidSpatialField.For(map);
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        Pawn outdoor = Shooter(new IntVec3(118, 0, 150)), indoor = Shooter(new IntVec3(116, 0, 156));
        Thing turret = null;
        RaidUnit squad = force.roots.Single();
        SquadDroneState state = squad.Drones;
        try
        {
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(104 + i, 0, 150));
            for (int t = 0; t < squad.children.Count; t++)
                for (int i = 0; i < squad.children[t].members.Count; i++) Place(squad.children[t].members[i].pawn, new IntVec3(102 + i, 0, 146 - t));
            force.UpdateCommand(tick);
            force.Plan.objectiveCell = new IntVec3(118, 0, 152);
            RaidCommNet net = force.CommNet;
            RaidMember op = RaidDrones.FindOperator(squad);
            Pawn opPawn = op?.pawn;
            Check(op != null && op.Role.defName == "HD_RaidRole_SquadSystemsOperator" && RaidDrones.CanApproveStrike(squad) && indoor.Position.Roofed(map) && !outdoor.Position.Roofed(map),
                $"Drone check: the squad systems operator is the drone operator, the assistant squad leader can approve, one hostile is roofed ({op?.pawn.LabelShort})");

            // Recon launch: target acquisition, wireless while the radio is clear; the module comes out of the pack.
            RaidDrones.Run(squad, map, tick);
            FpvDrone drone = state.activeDrone;
            Check(drone != null && drone.Spawned && drone.Module == FpvModule.TargetAcquisition && !drone.HasFiber && !state.strikeApproved
                    && state.reconPoint == force.Plan.objectiveCell && state.lastLaunchTick == tick
                    && Carried(opPawn, "HD_FPVModule_TargetAcquisition") == 0 && PackedDrones(opPawn) == 1 && Carried(opPawn, "HD_FPVFiberSpool") == 1,
                $"Recon: the operator launches a wireless target-acquisition drone to the objective ({drone?.Module}, fiber {drone?.HasFiber}, packed left {PackedDrones(opPawn)})");
            Check(RaidDrones.IsOperatorPost(op) && op.orderFocus == opPawn.Position && opPawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold,
                "The operator holds at the launch spot beside the headquarters while the drone flies (HD_RaidHold)");

            // Honest aerial observation: the open hostile is seen, the roofed one inside the radius is not.
            int pendingBefore = field.PendingThreatCasts;
            int seen = RaidDrones.PollRecon(squad, drone, op, map, tick);
            ContactTrack outTrack = squad.Situation.Find(outdoor.thingIDNumber, outdoor.Position);
            Check(seen == 1 && outTrack != null && outTrack.source == ContactSource.Drone && outTrack.estimatedCell == outdoor.Position
                    && squad.Situation.Find(indoor.thingIDNumber, indoor.Position) == null && drone.Position.InHorDistOf(indoor.Position, RaidDrones.DroneReconRadius),
                $"The drone records the hostile in the open as a Drone contact and not the roofed one {indoor.Position.DistanceTo(drone.Position):0.0} cells away ({seen} recorded)");
            Check(field.PendingThreatCasts == pendingBefore + 1 && net.inFlight.Count(msg => msg.targetId == outdoor.thingIDNumber && squad.children.Contains(msg.toUnit)) == squad.children.Count,
                $"The drone contact is queued for the threat grid and reported to every fireteam ({net.inFlight.Count} reports in flight)");
            while (field.PendingThreatCasts > 0) field.MapComponentTick();
            IntVec3 between = outdoor.Position + new IntVec3(-4, 0, 0);
            Check(field.ThreatPenalty(high, between, tick) > 0.2f, $"The threat grid is stamped from the drone contact ({field.ThreatPenalty(high, between, tick):0.00})");
            RaidSquadBrain.Review(squad, tick);
            Check(RaidDrones.IsOperatorPost(op), "The squad review out of contact leaves the operator's post in place");
            // The review's own sight scan saw the shooter; the drone checks below start from an empty picture.
            foreach (RaidUnit u in squad.SelfAndDescendants) u.Situation.contacts.Clear();
            net.inFlight.Clear();

            // Jamming: the wireless drone loses its link and feeds no intel.
            squad.Situation.contacts.Clear();
            net.radioJammed = true;
            bool wirelessLink = RaidDrones.HasControlLink(force, drone, op);
            RaidDrones.Run(squad, map, tick);
            Check(!wirelessLink && squad.Situation.contacts.Count == 0 && state.activeDrone == drone,
                $"Jammed: the wireless drone has no control link and records nothing ({squad.Situation.contacts.Count} contacts)");

            // Fiber: under jamming only a fiber-optic drone goes up, and it keeps its link.
            Ground(state, tick);
            GiveItem(opPawn, "HD_FPVModule_TargetAcquisition");
            RaidDrones.Run(squad, map, tick);
            FpvDrone fiber = state.activeDrone;
            Check(fiber != null && fiber != drone && fiber.HasFiber && fiber.Module == FpvModule.TargetAcquisition && Carried(opPawn, "HD_FPVFiberSpool") == 0
                    && RaidDrones.HasControlLink(force, fiber, op),
                $"Jammed: the operator launches a fiber-optic drone, uses the spool and keeps the link (fiber {fiber?.HasFiber})");
            RaidDrones.Run(squad, map, tick);
            ContactTrack fiberTrack = squad.Situation.Find(outdoor.thingIDNumber, outdoor.Position);
            Check(fiberTrack != null && fiberTrack.source == ContactSource.Drone, "The fiber-optic drone keeps observing under jamming");

            // Smoke: the camera in smoke records nothing.
            squad.Situation.contacts.Clear();
            for (int i = 0; i < 9; i++) map.gasGrid.AddGas(fiber.Position + GenRadial.RadialPattern[i], GasType.BlindSmoke, 255, true);
            int inSmoke = RaidDrones.PollRecon(squad, fiber, op, map, tick);
            Check(inSmoke == 0 && squad.Situation.contacts.Count == 0 && RaidSmokeUtility.CoveringSmokeAt(map, fiber.Position, RaidDrones.SmokeDensity),
                $"A drone in smoke records no contacts ({inSmoke})");

            // Jammed with no spool left: no wireless drone goes up.
            Ground(state, tick);
            GiveItem(opPawn, "HD_FPVModule_TargetAcquisition");
            RaidDrones.Run(squad, map, tick);
            Check(state.activeDrone == null || state.activeDrone.Destroyed, "Jammed with no fiber spool left, no drone is launched");
            net.radioJammed = false;

            // Approved strike on an observed outdoor turret: HEAT; not while the squad is confused.
            turret = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Turret_MiniTurret"));
            turret.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(turret, new IntVec3(121, 0, 144), map);
            GivePackedDrone(opPawn);
            squad.Situation.contacts.Clear();
            ContactTrack.Classify(turret, out ContactKind turretKind, out int turretRange);
            squad.Situation.Observe(turret.thingIDNumber, turret.Position, turretKind, ContactSource.DirectSight, turretRange, tick);
            CommandState before = squad.state;
            squad.state = CommandState.Confused;
            Ground(state, tick);
            RaidDrones.Run(squad, map, tick);
            FpvDrone unapproved = state.activeDrone;
            bool struckConfused = unapproved != null && FpvModules.IsWarhead(unapproved.Module);
            int heatBefore = Carried(opPawn, "HD_FPVModule_HEAT");
            Check(!RaidDrones.CanApproveStrike(squad) && !struckConfused && heatBefore == 1,
                $"Confused squad: nobody approves, no strike drone goes up ({unapproved?.Module.ToString() ?? "none"} launched instead)");
            if (unapproved != null) { Ground(state, tick); GivePackedDrone(opPawn); }
            squad.state = before;
            state.lastLaunchTick = tick - RaidDrones.LaunchCooldownTicks;
            RaidDrones.Run(squad, map, tick);
            FpvDrone striker = state.activeDrone;
            Check(turretKind == ContactKind.Turret && striker != null && striker.Module == FpvModule.Heat && striker.IsStriking && state.strikeApproved
                    && Carried(opPawn, "HD_FPVModule_HEAT") == 0 && Carried(opPawn, "HD_FPVModule_HE") == 1,
                $"Approved: the operator launches a HEAT strike at the observed turret ({striker?.Module}, striking {striker?.IsStriking})");
            Ground(state, tick);

            // A roofed hardpoint is never struck.
            squad.Situation.contacts.Clear();
            squad.Situation.Observe(indoor.thingIDNumber, indoor.Position, ContactKind.Automatic, ContactSource.DirectSight, 30, tick);
            Check(RaidDrones.FindStrikeTarget(squad, op, map, tick, out Thing roofed) == null && roofed == null,
                "An observed automatic weapon under a roof is not a strike target");

            // Operator elimination: the link is gone with him.
            GivePackedDrone(opPawn);
            GiveItem(opPawn, "HD_FPVModule_TargetAcquisition");
            squad.Situation.contacts.Clear();
            RaidDrones.Run(squad, map, tick);
            FpvDrone last = state.activeDrone;
            Check(last != null && last.Module == FpvModule.TargetAcquisition && RaidDrones.HasControlLink(force, last, op), "A recon drone is up before the operator is hit");
            Down(opPawn);
            RaidDrones.Run(squad, map, tick + 1);
            Check((opPawn.Downed || opPawn.Dead) && RaidDrones.FindOperator(squad) == null && !RaidDrones.HasControlLink(force, last, op) && !RaidDrones.HasControlLink(force, last, null)
                    && squad.Situation.Find(outdoor.thingIDNumber, outdoor.Position) == null,
                "With the operator down the drone has no control link and reports nothing");
            Write($"Drones: recon {drone.Position}, fiber {fiber.HasFiber}, strike {FpvModule.Heat} at {turret.Position}");
        }
        finally
        {
            force.CommNet.radioJammed = false;
            Ground(state, tick);
            Discard(pawns);
            foreach (Pawn p in new[] { outdoor, indoor }) { Invulnerable.Remove(p); if (!p.Destroyed) p.Destroy(DestroyMode.Vanish); }
            if (turret != null && !turret.Destroyed) turret.Destroy(DestroyMode.Vanish);
        }
    }

    // ---- Step 8: drone fog, drone state across save/load, debug overlay ----

    private static string DroneText(SquadDroneState s) =>
        $"drone={s.activeDrone?.ThingID ?? "-"} module={s.activeDrone?.Module} recon={s.reconPoint} approved={s.strikeApproved} lastLaunch={s.lastLaunchTick}";

    // The plan-check Marine squad flies a recon drone over the save with a strike approval on record.
    private void SetDroneForSave(RaidForce f, int tick)
    {
        RaidUnit squad = f.roots[0];
        SquadDroneState state = squad.Drones;
        if (state.activeDrone == null || state.activeDrone.Destroyed || !state.activeDrone.Spawned)
        {
            Pawn op = RaidDrones.FindOperator(squad)?.pawn;
            if (op != null && PackedDrones(op) == 0) GivePackedDrone(op);
            if (op != null && Carried(op, "HD_FPVModule_TargetAcquisition") == 0) GiveItem(op, "HD_FPVModule_TargetAcquisition");
            f.Plan.withdrawing = false;
            state.lastLaunchTick = tick - RaidDrones.LaunchCooldownTicks;
            RaidDrones.Run(squad, map, tick);
            // What is saved matters here, not whether he may fly right now (away from his post, no recon anchor).
            if (state.activeDrone == null && op != null) { state.activeDrone = LaunchTestDrone(op); state.lastLaunchTick = tick; }
        }
        state.reconPoint = map.Center + new IntVec3(7, 0, -3);
        state.strikeApproved = true;
        droneSnapshot = DroneText(state);
        Write("Drone state before save: " + droneSnapshot);
    }

    private static readonly MethodInfo RevealBelow = AccessTools.Method(typeof(FpvDrone), "RevealBelow");

    private FpvDrone LaunchTestDrone(Pawn wearer)
    {
        GivePackedDrone(wearer);
        GiveItem(wearer, "HD_FPVModule_TargetAcquisition");
        MinifiedThing item = wearer.inventory.innerContainer.OfType<MinifiedThing>().First(m => m.InnerThing is Building_FpvDrone);
        return FpvDrone.LaunchFromItem(wearer, item, FpvModule.TargetAcquisition, false, null, wearer.Position);
    }

    // Synchronous: a hostile and a player target-acquisition drone over fogged open ground.
    private void CheckDroneFog()
    {
        CellRect area = CellRect.FromLimits(124, 170, 146, 192);
        Clear(area);
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        Pawn hostile = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, mustBeCapableOfViolence: true));
        hostile.SetFaction(high);
        Place(hostile, new IntVec3(129, 0, 181));
        Invulnerable.Add(hostile);
        Pawn colonist = Shooter(new IntVec3(141, 0, 181));
        FpvDrone enemy = null, own = null;
        try
        {
            enemy = LaunchTestDrone(hostile);
            own = LaunchTestDrone(colonist);
            Check(enemy != null && own != null && enemy.OwnerFaction == high && own.OwnerFaction == Faction.OfPlayer && RevealBelow != null,
                $"Fog check: a hostile and a player target-acquisition drone are up ({enemy?.OwnerFaction?.Name}, {own?.OwnerFaction?.Name})");
            IntVec3 enemyCell = enemy.Position, ownCell = own.Position;
            map.fogGrid.Refog(CellRect.CenteredOn(enemyCell, 2));
            map.fogGrid.Refog(CellRect.CenteredOn(ownCell, 2));
            Check(map.fogGrid.IsFogged(enemyCell + IntVec3.North) && map.fogGrid.IsFogged(ownCell + IntVec3.North), "Fog check: the ground under both drones is fogged");
            RevealBelow.Invoke(enemy, null);
            Check(map.fogGrid.IsFogged(enemyCell + IntVec3.North) && map.fogGrid.IsFogged(enemyCell + IntVec3.West),
                "A hostile drone's camera does not unfog the player's map");
            RevealBelow.Invoke(own, null);
            Check(!map.fogGrid.IsFogged(ownCell + IntVec3.North) && !map.fogGrid.IsFogged(ownCell + IntVec3.East),
                "A player drone's camera still unfogs the open ground below it");
        }
        finally
        {
            foreach (FpvDrone d in new[] { enemy, own }) if (d != null && !d.Destroyed) d.Destroy(DestroyMode.Vanish);
            foreach (IntVec3 c in area) if (c.InBounds(map) && map.fogGrid.IsFogged(c)) map.fogGrid.Unfog(c);
            foreach (Pawn p in new[] { hostile, colonist }) { Invulnerable.Remove(p); if (!p.Destroyed) p.Destroy(DestroyMode.Vanish); }
        }
    }

    // One overlay draw pass over a force with every control measure, a contact, orders, a drone and a funnel.
    private void CheckOverlay()
    {
        var overlay = map.GetComponent<MapComponent_RaidDebugOverlay>();
        RaidForce force = Force(planForceId);
        Check(overlay != null && force != null && Danger.Funnels.Count > 0, "The raid debug overlay is installed with the doctrine engine");
        OperationPlan plan = force.Plan;
        bool dev = Prefs.DevMode, nodes = TacticalPlanOverlaySettings.drawTacticalPlanNodes, rfl = plan.rflActive;
        IntVec3 sbf = plan.sbfCell, assault = plan.assaultPos;
        RaidUnit squad = force.roots[0];
        int contacts = squad.Situation.contacts.Count;
        Exception error = null;
        try
        {
            Prefs.DevMode = true;
            TacticalPlanOverlaySettings.drawTacticalPlanNodes = true;
            plan.rflActive = true;
            if (!plan.sbfCell.IsValid) plan.sbfCell = map.Center + new IntVec3(-5, 0, 3);
            if (!plan.assaultPos.IsValid) plan.assaultPos = map.Center + new IntVec3(4, 0, -12);
            squad.Situation.Observe(-1, map.Center + new IntVec3(12, 0, 0), ContactKind.Rifle, ContactSource.DirectSight, 30, GenTicks.TicksGame);
            if (!force.AllMembers.Any(m => m.order != RaidOrder.None && m.orderFocus.IsValid && m.pawn != null && m.pawn.Spawned))
                // The withdrawing squad may have left the map by now; the corridor squad is still on it.
                RaidDuties.Order(Present(force).Concat(Present(Force(corridorId))).First(), RaidOrder.Advance, map.Center, 3f, GenTicks.TicksGame);
            Check(MapComponent_RaidDebugOverlay.Enabled && Find.CurrentMap == map, "The shared developer View toggle enables the raid overlay");
            try { overlay.MapComponentUpdate(); overlay.Draw(); }
            catch (Exception e) { error = e; }
            Check(error == null, $"The raid debug overlay draws control measures, contacts, order lines, the drone ring and funnels with no exception ({error?.GetType().Name}: {error?.Message})");
        }
        finally
        {
            Prefs.DevMode = dev;
            TacticalPlanOverlaySettings.drawTacticalPlanNodes = nodes;
            plan.rflActive = rfl; plan.sbfCell = sbf; plan.assaultPos = assault;
            if (squad.Situation.contacts.Count > contacts) squad.Situation.contacts.RemoveAt(squad.Situation.contacts.Count - 1);
        }
    }

    // ---- Step 9: squad-directed smoke and frag ordnance ----

    private const int OrdX = 100, OrdZ = 148;
    private static readonly IntVec3 OrdEnemy = new IntVec3(114, 0, 150);

    // A player-forced wait: the order's interrupt leaves it alone, so the pending order stays for the node to read.
    private static void Busy(Pawn p)
    {
        Job wait = JobMaker.MakeJob(JobDefOf.Wait_Combat, 5000);
        wait.playerForced = true;
        p.jobs.StartJob(wait, JobCondition.InterruptForced);
    }

    private List<RaidMember> PlaceOrdnanceSquad(RaidForce force)
    {
        List<RaidMember> members = force.AllMembers.Where(m => m.pawn != null).ToList();
        for (int i = 0; i < members.Count; i++) { Place(members[i].pawn, new IntVec3(OrdX + i % 3, 0, OrdZ + i / 3)); Busy(members[i].pawn); }
        force.UpdateCommand(GenTicks.TicksGame);
        return members;
    }

    private static List<RaidMember> Pending(IEnumerable<RaidMember> members, OrdnanceKind kind) => members.Where(m => m.pendingOrdnance == kind).ToList();

    private string ThrowText(Job job) => job == null ? "none" : $"{job.def.defName} at {job.targetA.Cell} with {job.targetB.Thing?.def.defName}";

    // Synchronous: a 1945 squad and then a Marine squad in the open, 12-14 cells west of a hostile.
    private void CheckOrdnance(int tick)
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        Pawn enemy = Shooter(OrdEnemy);
        var giver = new JobGiver_RaidUseOrdnance();
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        Thing wall = null;
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> members = PlaceOrdnanceSquad(force);
            Check(RaidOrdnance.ThrowJob != null && RaidOrdnance.IsSmoke(DefDatabase<ThingDef>.GetNamed("HD_Grenade_M8_Item"))
                    && RaidOrdnance.IsFrag(DefDatabase<ThingDef>.GetNamed("HD_Grenade_MKII")) && RaidOrdnance.IsFrag(DefDatabase<ThingDef>.GetNamed("HD_Grenade_M67_Item"))
                    && !RaidOrdnance.IsSmoke(DefDatabase<ThingDef>.GetNamed("HD_Grenade_M15_Item")) && !RaidOrdnance.IsFrag(DefDatabase<ThingDef>.GetNamed("HD_Grenade_M8_Item")),
                "Ordnance: the inventory throw job exists; M8 HC is smoke (not WP), MK II and M67 are frags");
            Check(DefDatabase<DutyDef>.AllDefs.Where(RaidDuties.IsDoctrineDuty).All(d => d.thinkNode.subNodes.Any(n => n is JobGiver_RaidUseOrdnance)
                    && d.thinkNode.subNodes.FindIndex(n => n is JobGiver_RaidUseOrdnance) < d.thinkNode.subNodes.FindIndex(n => n is JobGiver_AIFightEnemies || n is JobGiver_AIDefendPoint)),
                "Every doctrine Duty has the ordnance node above vanilla fighting");

            // Fast path: no order, no Job; an external suppression reaction goes first even with an order.
            RaidMember sl = members.First(m => m.Billet.commander);
            Check(sl.pendingOrdnance == OrdnanceKind.None && Give(giver, sl.pawn) == null, "Ordnance node: a member without an order gets no Job");
            sl.pendingOrdnance = OrdnanceKind.Smoke; sl.pendingOrdnanceTarget = sl.pawn.Position + new IntVec3(6, 0, 0); sl.pendingOrdnanceExpireTick = GenTicks.TicksGame + 100;
            var mock = new MockCEProvider();
            SuppressionService.Register(mock);
            Job reacting;
            try { reacting = Give(giver, sl.pawn); }
            finally { SuppressionService.ClearOverrideForTests(); }
            Check(reacting == null && sl.pendingOrdnance == OrdnanceKind.Smoke, "Ordnance node: a pawn in an external suppression reaction gets no Job and the order waits");
            sl.pendingOrdnanceExpireTick = GenTicks.TicksGame - 1;
            Check(Give(giver, sl.pawn) == null && sl.pendingOrdnance == OrdnanceKind.None, "Ordnance node: an expired order is dropped");

            // Smoke on withdrawal: the platoon's decision screens the break from contact.
            squad.threatCell = enemy.Position;
            squad.ReportContact(tick);
            RaidPlatoonBrain.BeginWithdrawal(force, map, tick);
            List<RaidMember> smokers = Pending(members, OrdnanceKind.Smoke);
            RaidMember smoker = smokers.FirstOrDefault();
            IntVec3 screen = smoker?.pendingOrdnanceTarget ?? IntVec3.Invalid;
            Check(force.Plan.withdrawing && smokers.Count == 1 && squad.lastSmokeOrderTick == tick && RaidOrdnance.CarriedGrenade(smoker.pawn, OrdnanceKind.Smoke) != null
                    && RaidOrdnance.InThrowRange(smoker.pawn.Position, screen) && screen.DistanceTo(enemy.Position) < members.Average(m => m.pawn.Position.DistanceTo(enemy.Position)),
                $"Withdrawal: one M8 carrier is told to screen toward the enemy ({smokers.Count} orders, {smoker?.Role.defName} -> {screen})");
            Check(RaidOrdnance.TryAssignSmoke(squad, members, map, tick + 1) == null && RaidOrdnance.TryAssignSmoke(squad, members, map, tick + RaidOrdnance.SmokeCooldownTicks - 1) == null
                    && Pending(members, OrdnanceKind.Smoke).Count == 1,
                "Smoke: no second screen inside the 900-tick cooldown although another M8 carrier is ready");
            Job smokeJob = Give(giver, smoker.pawn);
            Check(smokeJob != null && smokeJob.def == RaidOrdnance.ThrowJob && smokeJob.targetA.Cell == screen && RaidOrdnance.IsSmoke(smokeJob.targetB.Thing?.def)
                    && smoker.pawn.inventory.Contains(smokeJob.targetB.Thing) && smoker.pendingOrdnance == OrdnanceKind.None && Give(giver, smoker.pawn) == null,
                $"Ordnance node: the carrier gets the inventory throw Job and the order is cleared ({ThrowText(smokeJob)})");
            // The squad review keeps screening the withdrawal after the cooldown.
            RaidSquadBrain.Review(squad, tick + RaidOrdnance.SmokeCooldownTicks);
            Check(squad.lastSmokeOrderTick == tick + RaidOrdnance.SmokeCooldownTicks && Pending(members, OrdnanceKind.Smoke).Count == 1
                    && Pending(members, OrdnanceKind.Frag).Count == 0,
                "Withdrawing: the squad review orders the next screen after the cooldown and no frag");
            foreach (RaidMember m in members) RaidOrdnance.Clear(m);

            // Smoke at a fatal funnel: members held outside it screen toward the enemy.
            force.Plan.withdrawing = false;
            squad.lastSmokeOrderTick = -99999;
            foreach (RaidMember m in members) RaidDuties.Order(m, RaidOrder.Hold, m.pawn.Position, RaidSquadBrain.FunnelHoldRadius, tick, funnelHold: true);
            RaidMember funnelSmoker = RaidOrdnance.TryAssignSmoke(squad, members, map, tick);
            Check(funnelSmoker != null && Pending(members, OrdnanceKind.Smoke).Count == 1 && funnelSmoker.pendingOrdnanceExpireTick == tick + RaidOrdnance.OrdnanceOrderLifetimeTicks,
                $"Funnel hold: one carrier is told to screen toward the enemy ({funnelSmoker?.pendingOrdnanceTarget})");
            foreach (RaidMember m in members) { RaidOrdnance.Clear(m); RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, tick); }
            // Step 23: a squadmate walking toward the target vetoes a frag; on the bare Lord duty they would walk at the enemy.
            foreach (RaidMember m in members) { m.pawn.pather.StopDead(); Busy(m.pawn); }

            // Frag: an observed rifleman in the open 12-14 cells away; a friendly beside him vetoes it.
            squad.Situation.contacts.Clear();
            squad.Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Rifle, ContactSource.DirectSight, 30, tick);
            RaidMember friend = members.Last();
            IntVec3 friendHome = friend.pawn.Position;
            Teleport(friend.pawn, enemy.Position + new IntVec3(-2, 0, 1));
            RaidMember vetoed = RaidOrdnance.TryAssignFrag(squad, members, map, tick);
            Check(vetoed == null && Pending(members, OrdnanceKind.Frag).Count == 0 && squad.lastFragOrderTick < 0,
                $"Frag: a friendly {friend.pawn.Position.DistanceTo(enemy.Position):0.0} cells from the enemy vetoes the throw");
            Teleport(friend.pawn, friendHome); Busy(friend.pawn);
            float openCover = CoverUtility.TotalSurroundingCoverScore(enemy.Position, map);
            RaidMember thrower = RaidOrdnance.TryAssignFrag(squad, members, map, tick);
            Check(thrower != null && Pending(members, OrdnanceKind.Frag).Count == 1 && thrower.pendingOrdnanceTarget == enemy.Position
                    && RaidOrdnance.InThrowRange(thrower.pawn.Position, enemy.Position, OrdnanceKind.Frag) && GenSight.LineOfSight(thrower.pawn.Position, enemy.Position, map, true)
                    && squad.lastFragOrderTick == tick && openCover < RaidOrdnance.MarineCoverHurdle,
                $"1945 frag: a lone rifleman in the open (cover {openCover:0.00}) is enough; one carrier in range with sight is told to throw ({thrower?.pawn.Position.DistanceTo(enemy.Position):0.0} cells; friendly near {RaidOrdnance.FriendlyNear(map, low, enemy.Position)}, moving {members.Count(m => m.pawn.pather.Moving)})");
            Check(RaidOrdnance.TryAssignFrag(squad, members, map, tick + RaidOrdnance.FragCooldownTicks1945 - 1) == null && Pending(members, OrdnanceKind.Frag).Count == 1,
                $"1945 frag: no second frag inside the {RaidOrdnance.FragCooldownTicks1945}-tick cooldown");
            // The friendly walks in during the order: the node drops it.
            Teleport(friend.pawn, enemy.Position + new IntVec3(-2, 0, 1));
            Check(Give(giver, thrower.pawn) == null && thrower.pendingOrdnance == OrdnanceKind.None, "Ordnance node: a friendly near the target cancels the frag order");
            Teleport(friend.pawn, friendHome); Busy(friend.pawn);
            // A contact older than two reviews is stale; the squad sees the rifleman again after the cooldown.
            // Step 23: the 1945 cooldown (300) is shorter than a contact stays fresh; staleness is checked past both.
            int stale = tick + Math.Max(RaidOrdnance.FragCooldownTicks1945, RaidOrdnance.FragContactFreshTicks + 1);
            Check(RaidOrdnance.TryAssignFrag(squad, members, map, stale) == null,
                $"1945 frag: a contact not observed for {stale - tick} ticks is no longer a frag target");
            squad.Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Rifle, ContactSource.DirectSight, 30, stale);
            thrower = RaidOrdnance.TryAssignFrag(squad, members, map, stale);
            Job fragJob = thrower == null ? null : Give(giver, thrower.pawn);
            Check(fragJob != null && fragJob.def == RaidOrdnance.ThrowJob && fragJob.targetA.Cell == enemy.Position && RaidOrdnance.IsFrag(fragJob.targetB.Thing?.def)
                    && thrower.pendingOrdnance == OrdnanceKind.None,
                $"Ordnance node: the frag carrier gets the inventory throw Job ({ThrowText(fragJob)})");
            thrower.pawn.jobs.StartJob(fragJob, JobCondition.InterruptForced);
            Check(thrower.pawn.CurJobDef == RaidOrdnance.ThrowJob && thrower.pawn.jobs.curDriver is JobDriver_ThrowInventoryGrenade,
                "The frag Job starts the mod's inventory grenade driver");
            thrower.pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Discard(pawns);

            // Marine: no frag at a lone rifleman in the open; yes behind cover; turrets and automatic weapons always qualify.
            pawns = Generate(high, 2000, out force);
            squad = force.roots.Single();
            members = PlaceOrdnanceSquad(force);
            squad.Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Rifle, ContactSource.DirectSight, 30, tick);
            int marineCarriers = members.Count(m => RaidOrdnance.CarriedGrenade(m.pawn, OrdnanceKind.Frag) != null && RaidOrdnance.InThrowRange(m.pawn.Position, enemy.Position, OrdnanceKind.Frag));
            Check(marineCarriers > 0 && RaidOrdnance.TryAssignFrag(squad, members, map, tick) == null && Pending(members, OrdnanceKind.Frag).Count == 0,
                $"Marine frag: no throw at a lone rifleman in the open although {marineCarriers} M67 carriers are in range");
            Check(RaidOrdnance.PassesHurdle(force, ContactKind.Automatic, enemy.Position, map) && RaidOrdnance.PassesHurdle(force, ContactKind.Turret, enemy.Position, map),
                "Marine frag: an automatic weapon or a turret passes the hurdle in the open");
            wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog);
            GenSpawn.Spawn(wall, enemy.Position + IntVec3.East, map);
            float covered = CoverUtility.TotalSurroundingCoverScore(enemy.Position, map);
            RaidMember marineThrower = RaidOrdnance.TryAssignFrag(squad, members, map, tick);
            Check(covered >= RaidOrdnance.MarineCoverHurdle && marineThrower != null && RaidOrdnance.IsFrag(RaidOrdnance.CarriedGrenade(marineThrower.pawn, OrdnanceKind.Frag).def)
                    && marineThrower.pendingOrdnanceTarget == enemy.Position,
                $"Marine frag: the same rifleman behind cover ({covered:0.00}) draws a frag from one carrier ({marineThrower?.Role.defName})");
            Job marineJob = Give(giver, marineThrower.pawn);
            Check(marineJob != null && marineJob.def == RaidOrdnance.ThrowJob && marineJob.targetB.Thing?.def.defName == "HD_Grenade_M67_Item",
                $"Ordnance node: the Marine carrier throws an M67 ({ThrowText(marineJob)})");
            Write($"Ordnance: smoke {screen}, 1945 frag at {OrdEnemy} cover {openCover:0.00}, Marine frag behind cover {covered:0.00}");
        }
        finally
        {
            Discard(pawns);
            if (wall != null && !wall.Destroyed) wall.Destroy(DestroyMode.Vanish);
            Invulnerable.Remove(enemy);
            if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish);
        }
    }

    // ---- Step 10: mission playbooks (N12) and support fire (design 11) ----

    private static int DueTick(RaidForce force, int from)
    {
        int due = from;
        while ((due + force.id * 97) % RaidPlatoonBrain.PlatoonIntervalTicks != 0) due++;
        return due;
    }

    private static string OrdersText(IEnumerable<RaidMember> members) =>
        string.Join(",", members.GroupBy(m => m.order + "@" + m.orderFocus + " r=" + m.orderRadius).Select(g => g.Key + " x" + g.Count()));

    // Synchronous: doctrine eligibility, mission will, and each playbook's standing orders and end.
    private void CheckPlaybooks(int tick)
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        RaidDoctrineDef old = DefDatabase<RaidDoctrineDef>.AllDefs.First(d => d.contactDrill == ContactDrill.AwaitOrders);
        RaidDoctrineDef marine = DefDatabase<RaidDoctrineDef>.AllDefs.First(d => d.contactDrill == ContactDrill.LeaderInitiative);
        Check(!RaidPlaybooks.IsAllowed(old, RaidMissionKind.Ambush) && !RaidPlaybooks.IsAllowed(old, RaidMissionKind.Sabotage)
                && RaidPlaybooks.IsAllowed(old, RaidMissionKind.Patrol) && RaidPlaybooks.IsAllowed(old, RaidMissionKind.Outpost)
                && RaidPlaybooks.IsAllowed(old, RaidMissionKind.DeliberateAttack) && RaidPlaybooks.IsAllowed(old, RaidMissionKind.HastyAttack)
                && RaidPlaybooks.IsAllowed(marine, RaidMissionKind.Ambush) && RaidPlaybooks.IsAllowed(marine, RaidMissionKind.Sabotage),
            $"Missions: 1945 ({old.defName}) rejects ambush and sabotage, allows patrol and outpost; Marine ({marine.defName}) allows ambush and sabotage");
        Check(RaidPlaybooks.MissionWillMultiplier(RaidMissionKind.DeliberateAttack) == 1f && RaidPlaybooks.MissionWillMultiplier(RaidMissionKind.HastyAttack) == 1f
                && RaidPlaybooks.MissionWillMultiplier(RaidMissionKind.Ambush) == 0.90f && RaidPlaybooks.MissionWillMultiplier(RaidMissionKind.Sabotage) == 0.85f
                && RaidPlaybooks.MissionWillMultiplier(RaidMissionKind.Patrol) == 0.70f && RaidPlaybooks.MissionWillMultiplier(RaidMissionKind.Outpost) == 0.70f,
            "Mission will: deliberate and hasty 1.0, ambush 0.90, sabotage 0.85, patrol and outpost 0.70");

        // 1945 squad: forbidden missions change nothing; patrol lowers the will and cycles its waypoints.
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        try
        {
            List<RaidMember> members = PlaceOrdnanceSquad(force);
            OperationPlan plan = force.Plan;
            Check(plan.mission == RaidMissionKind.DeliberateAttack && !RaidPlaybooks.TrySetMission(force, RaidMissionKind.Ambush)
                    && !RaidPlaybooks.TrySetMission(force, RaidMissionKind.Sabotage) && plan.mission == RaidMissionKind.DeliberateAttack && !plan.stealthActive,
                "A 1945 force defaults to a deliberate attack and cannot be given an ambush or sabotage");
            Pawn enemy = Shooter(OrdEnemy);
            try
            {
                RaidPlatoonBrain.InitRallyPoint(force, map);
                plan.objectiveCell = enemy.Position;
                force.roots[0].Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Rifle, ContactSource.DirectSight, 30, tick);
                plan.initialPowerRatio = RaidPlatoonBrain.ComputeCombatPower(force, tick, out _, out _);
                plan.lastProgressTick = tick;
                RaidPlatoonBrain.EvaluateWithdrawal(force, map, tick);
                float deliberate = plan.lastWill;
                int remaining = RaidPlatoonBrain.MaxAlternatives(force) - plan.alternativesTried;
                Check(RaidPlaybooks.TrySetMission(force, RaidMissionKind.Patrol), "A 1945 force can be given a patrol");
                RaidPlatoonBrain.EvaluateWithdrawal(force, map, tick);
                float patrol = plan.lastWill;
                Check(deliberate == RaidPlatoonBrain.Will(false, remaining) && Math.Abs(patrol - deliberate * 0.70f) < 0.0001f && !plan.withdrawing,
                    $"Mission will: the deliberate attack keeps the unchanged will {deliberate:0.000}; a patrol accepts {patrol:0.000}");
            }
            finally
            {
                Invulnerable.Remove(enemy);
                if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish);
                force.roots[0].Situation.contacts.Clear();
                plan.objectiveCell = IntVec3.Invalid;
            }

            // Patrol: reachable waypoints around the colony, the squad goes round them, time ends it.
            int due = DueTick(force, tick);
            RaidPlatoonBrain.Tick(force, due);
            // The round starts on the squad's side; a waypoint already within reach is passed at once.
            IntVec3 first = plan.patrolWaypoints.Count > 0 ? plan.patrolWaypoints[plan.patrolIndex] : IntVec3.Invalid;
            Check(plan.patrolWaypoints.Count >= 3 && plan.patrolWaypoints.Count <= 4 && plan.missionStartTick == due
                    && plan.patrolWaypoints.All(w => w.Standable(map) && map.reachability.CanReach(members[0].pawn.Position, w, PathEndMode.OnCell, TraverseMode.PassDoors, Verse.Danger.Deadly))
                    && Present(force).All(m => m.order == RaidOrder.Advance && m.orderFocus == first && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance),
                $"Patrol: {plan.patrolWaypoints.Count} reachable waypoints around the colony ({string.Join(" ", plan.patrolWaypoints)}), the squad advances to waypoint {plan.patrolIndex} ({OrdersText(members)})");
            // Out of contact the squad review keeps the patrol order instead of returning to the Lord's duty.
            RaidDuties.Order(members[1], RaidOrder.None, IntVec3.Invalid, 0f, due);
            RaidSquadBrain.Review(force.roots[0], due + 1);
            Check(members[1].order == RaidOrder.Advance && members[1].orderFocus == first,
                $"Patrol: the squad review gives a member without orders the patrol order back ({members[1].order}@{members[1].orderFocus})");
            foreach (RaidMember m in members) Teleport(m.pawn, CellFinder.StandableCellNear(first, map, 3));
            int firstIndex = plan.patrolIndex;
            RaidPlatoonBrain.Tick(force, due + RaidPlatoonBrain.PlatoonIntervalTicks);
            IntVec3 second = plan.patrolWaypoints[plan.patrolIndex];
            Check(plan.patrolIndex == (firstIndex + 1) % plan.patrolWaypoints.Count && second != first && Present(force).All(m => m.order == RaidOrder.Advance && m.orderFocus == second),
                $"Patrol: arrived within {RaidPlaybooks.WaypointArrivalRadius} cells, the squad goes on to the next waypoint {second}");
            int timeUp = DueTick(force, due + plan.missionTimeLimitTicks);
            RaidPlatoonBrain.Tick(force, timeUp - RaidPlatoonBrain.PlatoonIntervalTicks);
            bool early = plan.withdrawing;
            RaidPlatoonBrain.Tick(force, timeUp);
            Check(!early && plan.missionComplete && plan.withdrawing && Present(force).All(m => m.order == RaidOrder.Withdraw && m.orderFocus == plan.rallyPoint),
                $"Patrol: after {plan.missionTimeLimitTicks} ticks a planned withdrawal to the rally point {plan.rallyPoint}, without pressure");
            Discard(pawns);

            // Outpost: a covered position short of the colony, held; no offensive maneuver; time ends it.
            pawns = Generate(low, 1500, out force);
            members = PlaceOrdnanceSquad(force);
            plan = force.Plan;
            Check(RaidPlaybooks.TrySetMission(force, RaidMissionKind.Outpost), "A 1945 force can be given an outpost");
            due = DueTick(force, tick);
            RaidPlatoonBrain.Tick(force, due);
            IntVec3 colony = RaidPlaybooks.ColonyCenter(map);
            Check(plan.outpostCell.IsValid && RaidPlaybooks.HoldsGround(force)
                    && Present(force).All(m => m.order == RaidOrder.Hold && m.orderFocus == plan.outpostCell && m.orderRadius == RaidPlaybooks.OutpostHoldRadius),
                $"Outpost: the squad holds {plan.outpostCell} ({plan.outpostCell.DistanceTo(colony):0} cells from the colony center {colony}) on HD_RaidHold ({OrdersText(members)})");
            RaidPlatoonBrain.Tick(force, DueTick(force, due + plan.missionTimeLimitTicks));
            Check(plan.missionComplete && plan.withdrawing && !RaidPlaybooks.HoldsGround(force) && Present(force).All(m => m.order == RaidOrder.Withdraw),
                "Outpost: the time limit ends it in a planned withdrawal");
            Discard(pawns);

            // Marine sabotage: the target is the objective; destroying it is a planned withdrawal on the next cycle.
            pawns = Generate(high, 2000, out force);
            members = PlaceOrdnanceSquad(force);
            plan = force.Plan;
            Building battery = (Building)ThingMaker.MakeThing(ThingDefOf.Battery);
            battery.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(battery, new IntVec3(140, 0, 160), map);
            Thing found = RaidPlaybooks.FindSabotageTarget(force, map);
            Check(found is Building b && RaidPlaybooks.IsSabotageTarget(b) && found.Faction == Faction.OfPlayer,
                $"Sabotage: a player power, turret or comms building is found as a target ({found?.def.defName})");
            Check(RaidPlaybooks.TrySetMission(force, RaidMissionKind.Sabotage, battery) && plan.sabotageAssigned, "A Marine force can be given a sabotage target");
            due = DueTick(force, tick);
            RaidPlatoonBrain.Tick(force, due);
            Check(!plan.withdrawing && plan.objectiveCell == battery.Position
                    && Present(force).Where(m => !RaidDrones.IsOperatorPost(m)).All(m => m.order == RaidOrder.Advance && m.orderFocus == battery.Position),
                $"Sabotage: the target is the objective and the squad advances on it ({OrdersText(members)})");
            battery.Destroy(DestroyMode.Vanish);
            RaidPlatoonBrain.Tick(force, due + 1);
            bool before = plan.withdrawing;
            RaidPlatoonBrain.Tick(force, due + RaidPlatoonBrain.PlatoonIntervalTicks);
            Check(!before && plan.missionComplete && plan.withdrawing && Present(force).All(m => m.order == RaidOrder.Withdraw && m.orderFocus == plan.rallyPoint),
                $"Sabotage: the target destroyed, the next platoon cycle begins a planned withdrawal to {plan.rallyPoint} ({plan.lastPressure:0.00} pressure)");
            Discard(pawns);

            // Marine ambush: stealth until the first shot or casualty, then a deliberate attack.
            pawns = Generate(high, 2000, out force);
            members = PlaceOrdnanceSquad(force);
            plan = force.Plan;
            Check(RaidPlaybooks.TrySetMission(force, RaidMissionKind.Ambush) && plan.stealthActive, "Ambush: the mission starts in stealth");
            due = DueTick(force, tick);
            RaidPlatoonBrain.Tick(force, due);
            Check(plan.stealthActive && plan.assaultPos.IsValid
                    && Present(force).Where(m => !RaidDrones.IsOperatorPost(m)).All(m => m.order == RaidOrder.Move && m.orderFocus == plan.assaultPos && m.orderRadius == RaidPlaybooks.AmbushMoveRadius
                        && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidMove),
                $"Ambush: the squad infiltrates dispersed to the assault position {plan.assaultPos} on HD_RaidMove ({OrdersText(members)})");
            RaidFireControl.RecordMemberShot(members[2], true, due + 5);
            Check(!plan.stealthActive && plan.mission == RaidMissionKind.DeliberateAttack, "Ambush: the first shot breaks stealth and the raid becomes a deliberate attack");
            Check(RaidPlaybooks.TrySetMission(force, RaidMissionKind.Ambush) && plan.stealthActive, "Ambush: stealth again for the casualty case");
            RaidSquadBrain.OnCasualty(members[3], DangerKind.Hit, null, 5f, due + 10);
            Check(!plan.stealthActive && plan.mission == RaidMissionKind.DeliberateAttack, "Ambush: the first casualty breaks stealth too");
            Write($"Playbooks: patrol {first}->{second}, outpost, sabotage, ambush at {plan.assaultPos}");
        }
        finally { Discard(pawns); }
    }

    // Synchronous: a 1945 squad with 500 support points and no radio billet, so its leader calls.
    private void CheckSupportFire(int tick)
    {
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        Pawn enemy = Shooter(OrdEnemy);
        RaidSettings options = HelodraceBase.Instance.RaidOptions;
        bool heSetting = options.raidSupportHeEnabled;
        try
        {
            List<RaidMember> members = PlaceOrdnanceSquad(force);
            RaidUnit squad = force.roots.Single();
            squad.Situation.contacts.Clear();
            Check(force.supportPoints == 500f && force.pendingSupport == null && RaidSupportFire.HasRequester(force)
                    && !force.AllMembers.Any(m => m.Role.combatFunction == CombatFunction.Radio),
                "Support fire: a 1945 squad has 500 support points and, without a radio billet, its leader can call");
            Check(!RaidSupportFire.CanRequest(force, SupportFireKind.SmokeBarrage, enemy.Position, map, tick),
                "Support fire: no request onto an enemy nobody observed");
            squad.Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Automatic, ContactSource.DirectSight, 30, tick);
            IntVec3 unseen = enemy.Position + new IntVec3(20, 0, 10);
            Check(!RaidSupportFire.CanRequest(force, SupportFireKind.SmokeBarrage, unseen, map, tick) && !RaidSupportFire.IsObservedTarget(force, unseen, map, tick),
                $"Support fire: a cell {unseen.DistanceTo(enemy.Position):0} cells from the observed contact is refused");
            Check(!options.raidSupportHeEnabled && !RaidSupportFire.CanRequest(force, SupportFireKind.HeBarrage, enemy.Position, map, tick),
                "Support fire: high explosive is refused while the setting is off (the default)");
            float points = force.supportPoints;
            options.raidSupportHeEnabled = true;
            force.supportPoints = 1000f;
            bool heAllowed = RaidSupportFire.CanRequest(force, SupportFireKind.HeBarrage, enemy.Position, map, tick);
            options.raidSupportHeEnabled = heSetting;
            force.supportPoints = points;
            Check(heAllowed, "Support fire: with the setting on, high explosive on the observed contact is allowed");
            IntVec3 target = enemy.Position + new IntVec3(-3, 0, 0);
            Check(RaidSupportFire.TryRequest(force, SupportFireKind.SmokeBarrage, target, map, tick) && force.supportPoints == 250f
                    && force.pendingSupport != null && force.pendingSupport.deliverTick == tick + RaidSupportFire.SupportDelayTicks && force.lastSupportTick == tick,
                "Support fire: smoke near the observed contact is approved, costs 250 points and lands 180 ticks later");
            Check(!RaidSupportFire.TryRequest(force, SupportFireKind.FlareIllumination, enemy.Position, map, tick + 1) && force.supportPoints == 250f,
                "Support fire: no second request while one is on its way or inside the cooldown");
            RaidSupportFire.Tick(force, map, tick + RaidSupportFire.SupportDelayTicks - 1);
            Check(force.pendingSupport != null && map.gasGrid.DensityAt(target, GasType.BlindSmoke) == 0,
                "Support fire: nothing lands before the delay");
            RaidSupportFire.Tick(force, map, tick + RaidSupportFire.SupportDelayTicks);
            int smoked = GenRadial.RadialCellsAround(target, RaidSupportFire.SmokeRadius, true).Count(c => c.InBounds(map) && map.gasGrid.DensityAt(c, GasType.BlindSmoke) > 0);
            Check(force.pendingSupport == null && map.gasGrid.DensityAt(target, GasType.BlindSmoke) > 0 && smoked >= 20,
                $"Support fire: after 180 ticks blind smoke covers the target ({map.gasGrid.DensityAt(target, GasType.BlindSmoke)} density, {smoked} cells)");

            // A fatal funnel of the faction is an honest target; the platoon screens a squad held at it.
            squad.Situation.contacts.Clear();
            IntVec3 funnelAt = new IntVec3(OrdX - 8, 0, OrdZ);
            Clear(CellRect.CenteredOn(funnelAt, 4));
            MapComponent_RaidDanger danger = Danger;
            danger.Record(force.faction, DangerKind.Hit, funnelAt, 900801, 10f, IntVec3.Invalid, tick);
            FatalFunnel funnel = danger.Record(force.faction, DangerKind.Hit, funnelAt + IntVec3.North, 900802, 10f, IntVec3.Invalid, tick);
            Check(funnel != null && RaidSupportFire.IsObservedTarget(force, funnel.cells[0], map, tick) && !RaidSupportFire.IsObservedTarget(force, enemy.Position, map, tick),
                $"Support fire: a fatal funnel of the faction ({funnel?.cells.Count} cells) is an honest target; the faded-out contact is not");
            RaidDuties.Order(members[4], RaidOrder.Hold, members[4].pawn.Position, RaidSquadBrain.FunnelHoldRadius, tick, funnelHold: true);
            force.supportPoints = 500f;
            int later = tick + RaidSupportFire.SupportCooldownTicks;
            RaidSupportFire.Review(force, map, later);
            Check(force.pendingSupport != null && force.pendingSupport.kind == SupportFireKind.SmokeBarrage && funnel.cells.Contains(force.pendingSupport.targetCell)
                    && force.supportPoints == 250f,
                $"Support fire: a squad held at the funnel draws a smoke barrage onto it ({force.pendingSupport?.targetCell})");
            force.pendingSupport = null;
            // Without anyone able to call, nothing is requested.
            foreach (RaidUnit u in force.Units) u.leader = null;
            Check(!RaidSupportFire.HasRequester(force) && !RaidSupportFire.CanRequest(force, SupportFireKind.SmokeBarrage, funnel.cells[0], map, later + RaidSupportFire.SupportCooldownTicks),
                "Support fire: with no leader standing, no request");
            Write($"Support fire: smoke at {target} ({smoked} cells), funnel screen at {funnel.cells[0]}");
        }
        finally
        {
            options.raidSupportHeEnabled = heSetting;
            Discard(pawns);
            Invulnerable.Remove(enemy);
            if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish);
        }
    }

    // ---- Step 12: mission auto-selection and opposing radio jamming ----

    // Synchronous: PickMission over 40 seeds and on generation; a hostile Marine force's jamming support.
    private void CheckStep12(int tick)
    {
        RaidDoctrineDef old = DefDatabase<RaidDoctrineDef>.AllDefs.First(d => d.contactDrill == ContactDrill.AwaitOrders);
        RaidDoctrineDef marine = DefDatabase<RaidDoctrineDef>.AllDefs.First(d => d.contactDrill == ContactDrill.LeaderInitiative);
        var oldPicks = Enumerable.Range(0, 40).Select(s => RaidPlaybooks.PickMission(old, s)).ToList();
        var marinePicks = Enumerable.Range(0, 40).Select(s => RaidPlaybooks.PickMission(marine, s)).ToList();
        string Counts(List<RaidMissionKind> picks) => string.Join(" ", picks.GroupBy(k => k).OrderBy(g => g.Key).Select(g => g.Key + "=" + g.Count()));
        var oldAllowed = new[] { RaidMissionKind.DeliberateAttack, RaidMissionKind.HastyAttack, RaidMissionKind.Patrol, RaidMissionKind.Outpost };
        var marineAllowed = new[] { RaidMissionKind.DeliberateAttack, RaidMissionKind.HastyAttack, RaidMissionKind.Sabotage, RaidMissionKind.Ambush };
        Check(oldPicks.All(k => oldAllowed.Contains(k)) && oldAllowed.All(k => oldPicks.Contains(k)),
            $"PickMission: over 40 seeds 1945 never picks ambush or sabotage and picks all four of its missions ({Counts(oldPicks)})");
        Check(marinePicks.All(k => marineAllowed.Contains(k)) && marineAllowed.All(k => marinePicks.Contains(k)),
            $"PickMission: over 40 seeds the Marine doctrine picks deliberate, hasty, sabotage and ambush ({Counts(marinePicks)})");
        Check(Enumerable.Range(0, 40).All(s => RaidPlaybooks.PickMission(old, s) == oldPicks[s] && RaidPlaybooks.PickMission(marine, s) == marinePicks[s]),
            "PickMission: the same seed always gives the same mission");

        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        RaidPlaybooks.EnableAutoMissionSelection = true;
        var picked = new List<string>();
        try
        {
            foreach (Faction faction in new[] { low, high, high })
            {
                List<Pawn> generated = Generate(faction, faction == low ? 1500 : 2000, out RaidForce auto);
                RaidMissionKind expectedMission = RaidPlaybooks.PickMission(auto.doctrine, RaidForceGenerator.MissionSeed(auto.id, null));
                picked.Add($"F{auto.id}:{auto.Plan.mission}");
                Discard(generated);
                Check(auto.Plan.mission == expectedMission && RaidPlaybooks.IsAllowed(auto.doctrine, auto.Plan.mission)
                        && auto.Plan.stealthActive == (expectedMission == RaidMissionKind.Ambush),
                    $"Auto selection: a generated {auto.doctrine.defName} force starts on its picked mission {auto.Plan.mission}");
            }
        }
        finally { RaidPlaybooks.EnableAutoMissionSelection = false; }

        // Opposing EW: a second Marine faction, hostile to the first, jams with its support fire.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction rival = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(high.def));
        Find.FactionManager.Add(rival);
        // Goodwill first, as Hostile() does for the player: the direct relation alone did not take for a new faction.
        rival.TryAffectGoodwillWith(high, -200, false, false);
        rival.SetRelationDirect(high, FactionRelationKind.Hostile, false);
        Write($"EW rival {rival.GetUniqueLoadID()}: relation {rival.RelationKindWith(high)}, goodwill {rival.GoodwillWith(high)}, hostile {rival.HostileTo(high)}");
        // If the game keeps a new faction of the same def friendly, the 1945 faction jams instead (made hostile for the check).
        bool fallback = !rival.HostileTo(high);
        Faction jamFaction = fallback ? low : rival;
        if (fallback) low.SetRelationDirect(high, FactionRelationKind.Hostile, false);
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        List<Pawn> rivalPawns = Generate(jamFaction, fallback ? 1500 : 2000, out RaidForce jammer);
        Pawn outdoor = Shooter(new IntVec3(118, 0, 150));
        RaidUnit squad = force.roots.Single();
        SquadDroneState state = squad.Drones;
        try
        {
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(104 + i, 0, 150));
            // Alpha's team 30 cells off: beyond voice and hand signals, only the radio reaches.
            for (int t = 0; t < squad.children.Count; t++)
                for (int i = 0; i < squad.children[t].members.Count; i++)
                    Place(squad.children[t].members[i].pawn, new IntVec3(102 + i, 0, (t == 0 ? 180 : 146 - t)));
            force.UpdateCommand(tick);
            force.Plan.objectiveCell = new IntVec3(118, 0, 152);
            RaidUnit alpha = squad.children[0];
            RaidCommNet net = force.CommNet;
            net.radioJammed = false;
            bool hostile = jamFaction.HostileTo(high), jammedBefore = RaidSupportFire.IsRadioJammed(force, tick);
            bool reached = net.TryResolveMedium(force, squad, alpha, map, tick, out CommMedium clear, out _);
            Check((fallback || jammer.doctrine.contactDrill == ContactDrill.LeaderInitiative) && hostile && !jammedBefore && reached && clear == CommMedium.Radio,
                $"EW: before jamming the Marine squad reaches its team {squad.leader?.Position.DistanceTo(alpha.leader?.Position ?? IntVec3.Invalid):0} cells away by radio"
                + $" (hostile {hostile}, jammed {jammedBefore}, medium {clear}, states {squad.state}/{alpha.state}, leaders {squad.leader?.LabelShort}/{alpha.leader?.LabelShort})");
            RaidMember op = RaidDrones.FindOperator(squad);
            RaidDrones.Run(squad, map, tick);
            FpvDrone wireless = state.activeDrone;
            Check(wireless != null && !wireless.HasFiber && RaidDrones.HasControlLink(force, wireless, op, tick),
                "EW: a wireless recon drone is up with its control link");

            jammer.Plan.jammingUntilTick = tick + RaidSupportFire.JammingDurationTicks;
            ContactTrack track = squad.Situation.Observe(outdoor.thingIDNumber, outdoor.Position, ContactKind.Rifle, ContactSource.DirectSight, 30, tick);
            alpha.Situation.contacts.Clear();
            net.inFlight.Clear();
            int dropped = net.droppedCount;
            bool sent = net.SendContactReport(force, squad, alpha, track, map, tick);
            Check(RaidSupportFire.IsRadioJammed(force, tick) && !net.radioJammed && !RaidSupportFire.IsRadioJammed(jammer, tick)
                    && !net.TryResolveMedium(force, squad, alpha, map, tick, out _, out _) && !sent && net.droppedCount == dropped + 1,
                "EW: the hostile force's radio jamming jams the Marine squad (not itself); the radio report to the distant team drops");
            Check(!RaidDrones.HasControlLink(force, wireless, op, tick), "EW: under hostile jamming the wireless drone loses its control link");
            Ground(state, tick);
            GiveItem(op.pawn, "HD_FPVModule_TargetAcquisition");
            RaidDrones.Run(squad, map, tick);
            FpvDrone fiber = state.activeDrone;
            Check(fiber != null && fiber.HasFiber && RaidDrones.HasControlLink(force, fiber, op, tick),
                $"EW: under hostile jamming the operator launches a fiber-optic drone that keeps its link (fiber {fiber?.HasFiber})");
            Check(!RaidSupportFire.IsRadioJammed(force, jammer.Plan.jammingUntilTick) && net.TryResolveMedium(force, squad, alpha, map, jammer.Plan.jammingUntilTick, out CommMedium after, out _)
                    && after == CommMedium.Radio,
                "EW: when the jamming runs out the radio reaches again");
            Write($"Step 12: picked {string.Join(" ", picked)}; jammer {jammer.doctrine.defName} ({(fallback ? "1945 fallback" : "rival Marine faction")}) until {jammer.Plan.jammingUntilTick}");
        }
        finally
        {
            jammer.Plan.jammingUntilTick = -1;
            if (fallback) low.SetRelationDirect(high, FactionRelationKind.Neutral, false);
            Ground(state, tick);
            Discard(pawns);
            Discard(rivalPawns);
            Invulnerable.Remove(outdoor);
            if (!outdoor.Destroyed) outdoor.Destroy(DestroyMode.Vanish);
        }
    }

    // ---- Step 13: decision visibility and the stalling fixes ----

    private bool guiChecking, guiSavedSetting, guiSavedDev, guiSavedNodes;
    private int guiPasses, guiLabelsDrawn;
    private Exception guiError;

    private void BeginOverlayGuiCheck()
    {
        RaidSettings options = HelodraceBase.Instance.RaidOptions;
        guiSavedSetting = options.raidDebugOverlay; guiSavedDev = Prefs.DevMode; guiSavedNodes = TacticalPlanOverlaySettings.drawTacticalPlanNodes;
        options.raidDebugOverlay = true;
        Prefs.DevMode = false;
        TacticalPlanOverlaySettings.drawTacticalPlanNodes = false;
        guiPasses = 0; guiLabelsDrawn = 0; guiError = null;
        guiChecking = true;
    }

    private void EndOverlayGuiCheck()
    {
        if (!guiChecking) return;
        guiChecking = false;
        HelodraceBase.Instance.RaidOptions.raidDebugOverlay = guiSavedSetting;
        Prefs.DevMode = guiSavedDev;
        TacticalPlanOverlaySettings.drawTacticalPlanNodes = guiSavedNodes;
    }

    // The real GUI pass: the overlay's own OnGUI entry, then its label pass counted.
    public override void GameComponentOnGUI()
    {
        if (!guiChecking || guiError != null || map == null || Find.CurrentMap != map) return;
        UnityEngine.Event e = UnityEngine.Event.current;
        if (e == null || e.type != UnityEngine.EventType.Repaint) return;
        try
        {
            var overlay = map.GetComponent<MapComponent_RaidDebugOverlay>();
            overlay.MapComponentOnGUI();
            guiLabelsDrawn += overlay.DrawLabels();
            guiPasses++;
        }
        catch (Exception ex) { guiError = ex; }
    }

    // Synchronous: the overlay setting and decision tags, the 1945 flank arrival, the patrol
    // waypoint on the squad review, and a stale arrived Move order.
    private void CheckStep13(int tick)
    {
        RaidSettings options = HelodraceBase.Instance.RaidOptions;
        bool setting = options.raidDebugOverlay, dev = Prefs.DevMode, nodes = TacticalPlanOverlaySettings.drawTacticalPlanNodes;
        try
        {
            options.raidDebugOverlay = false; Prefs.DevMode = false; TacticalPlanOverlaySettings.drawTacticalPlanNodes = false;
            bool off = MapComponent_RaidDebugOverlay.Enabled;
            Prefs.DevMode = true; TacticalPlanOverlaySettings.drawTacticalPlanNodes = true;
            bool devOn = MapComponent_RaidDebugOverlay.Enabled;
            Prefs.DevMode = false; TacticalPlanOverlaySettings.drawTacticalPlanNodes = false;
            options.raidDebugOverlay = true;
            bool settingOn = MapComponent_RaidDebugOverlay.Enabled;
            Check(!off && devOn && settingOn,
                "Step 13: the raid overlay is off with both switches off, and on with either the mod setting or developer mode with the View toggle");
        }
        finally { options.raidDebugOverlay = setting; Prefs.DevMode = dev; TacticalPlanOverlaySettings.drawTacticalPlanNodes = nodes; }

        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));

        // 1945: the contact halt is recorded; riflemen at their flank assault instead of standing on Move.
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single();
            Pawn leader = squad.leader;
            var riflemen = squad.members.Where(m => m.Role.defName == "HD_RaidRole_Rifleman").ToList();
            RaidMember near = riflemen[0], far = riflemen[1];
            IntVec3 leaderCell = new IntVec3(115, 0, 183), threat = new IntVec3(140, 0, 183);
            IntVec3 nearFlank = leaderCell + new IntVec3(4, 0, 3), farFlank = leaderCell + new IntVec3(15, 0, -6);
            int slot = 0;
            foreach (RaidMember m in squad.members)
            {
                if (m.pawn == leader) Place(m.pawn, leaderCell);
                else if (m == near) Place(m.pawn, nearFlank + new IntVec3(1, 0, 0));
                else if (m == far) Place(m.pawn, farFlank + new IntVec3(1, 0, 0));
                else { Place(m.pawn, new IntVec3(110 + slot % 4, 0, 180 + slot / 4)); slot++; }
            }
            force.UpdateCommand(tick);
            squad.ReportContact(tick - 600);
            squad.ReportContact(tick);
            squad.threatCell = threat;
            RaidSquadBrain.Decide(squad, tick - 300);
            Check(squad.lastDecision == "Decide: halt" && squad.lastDecisionReasonTick == tick - 300
                    && RaidForceDebug.DescribeOrders(force).Contains("lastDecision=Decide: halt@" + (tick - 300)),
                $"Step 13: the 1945 contact halt is recorded as the squad's decision and logged ({squad.lastDecision}@{squad.lastDecisionReasonTick})");
            RaidDuties.Order(near, RaidOrder.Move, nearFlank, RaidSquadBrain.MoveRadius, tick - 200);
            RaidDuties.Order(far, RaidOrder.Move, farFlank, RaidSquadBrain.MoveRadius, tick - 200);
            Check(RaidSquadBrain.InVoiceRange(squad, near, true) && !RaidSquadBrain.InVoiceRange(squad, far, true),
                "Step 13: one rifleman reached his flank within the squad leader's voice, the other beyond it");
            RaidSquadBrain.Review(squad, tick);
            Check(near.order == RaidOrder.Advance && near.orderFocus == threat && near.orderRadius == RaidSquadBrain.AssaultRadius
                    && near.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance && squad.lastDecision.StartsWith("Maneuver1945"),
                $"Step 13: the rifleman at his flank in voice range turns to HD_RaidAdvance on the threat ({near.order}@{near.orderFocus}; {squad.lastDecision})");
            Check(far.order == RaidOrder.Move && far.arrivedTick == tick,
                $"Step 13: the rifleman beyond voice range first keeps his Move order at the flank ({far.order}, arrived {far.arrivedTick})");
            squad.ReportContact(tick + RaidSquadBrain.ReviewIntervalTicks);
            RaidSquadBrain.Review(squad, tick + RaidSquadBrain.ReviewIntervalTicks);
            Check(far.order == RaidOrder.Advance && far.orderFocus == threat,
                $"Step 13: a review later he assaults on his own instead of standing on Move until the contact fades ({far.order}@{far.orderFocus})");
            var overlay = map.GetComponent<MapComponent_RaidDebugOverlay>();
            Check(overlay != null, "Step 13: the overlay is installed for the label pass");
        }
        finally { Discard(pawns); }

        // Patrol: the squad review moves on from a reached waypoint without the platoon's 600-tick cycle.
        pawns = Generate(low, 1500, out force);
        try
        {
            List<RaidMember> members = PlaceOrdnanceSquad(force);
            RaidUnit squad = force.roots.Single();
            OperationPlan plan = force.Plan;
            Check(RaidPlaybooks.TrySetMission(force, RaidMissionKind.Patrol), "Step 13: a 1945 force is given a patrol");
            RaidPlaybooks.BuildPatrolWaypoints(force, map);
            plan.missionStartTick = tick;
            plan.patrolIndex = 0;
            Check(plan.patrolWaypoints.Count >= 2, $"Step 13: the patrol has {plan.patrolWaypoints.Count} waypoints");
            IntVec3 first = plan.patrolWaypoints[0], second = plan.patrolWaypoints[1];
            foreach (RaidMember m in members) Teleport(m.pawn, CellFinder.StandableCellNear(first, map, 3));
            RaidSquadBrain.Review(squad, tick + 1);
            Check(plan.patrolIndex == 1 && Present(force).Where(m => !RaidDrones.IsOperatorPost(m)).All(m => m.order == RaidOrder.Advance && m.orderFocus == second)
                    && squad.lastDecision == "NoContact: patrol",
                $"Step 13: at waypoint {first} the squad review sends the patrol on to {second} at once ({OrdersText(members)}; {squad.lastDecision})");
        }
        finally { Discard(pawns); }

        // A stale arrived Move: the team stands at its focus with its leader's decision pending.
        pawns = Generate(high, 2000, out force);
        try
        {
            RaidUnit squad = force.roots.Single(), alpha = squad.children[0];
            IntVec3 threat = new IntVec3(145, 0, 170), focus = new IntVec3(124, 0, 168);
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(108 + i, 0, 160));
            for (int t = 0; t < squad.children.Count; t++)
                for (int i = 0; i < squad.children[t].members.Count; i++)
                    Place(squad.children[t].members[i].pawn, t == 0 ? focus + new IntVec3(i - 1, 0, 0) : new IntVec3(108 + i, 0, 172 + t * 3));
            force.UpdateCommand(tick);
            List<RaidMember> team = alpha.members.Where(m => m.pawn != null && !RaidDrones.IsOperatorPost(m)).ToList();
            foreach (RaidMember m in team) RaidDuties.Order(m, RaidOrder.Move, focus, RaidSquadBrain.MoveRadius, tick - 300);
            alpha.ReportContact(tick - 600);
            alpha.ReportContact(tick);
            alpha.threatCell = threat;
            // The team leader's decision stays pending: the fireteam maneuver gives no Advance.
            alpha.decisionDueTick = tick + 100000;
            RaidSquadBrain.Review(squad, tick);
            Check(team.All(m => m.order == RaidOrder.Move && m.arrivedTick == tick),
                $"Step 13: a team at its Move focus first keeps the order ({OrdersText(team)})");
            int later = tick + RaidSquadBrain.StaleMoveTicks;
            alpha.ReportContact(later);
            RaidSquadBrain.Review(squad, later);
            Check(team.All(m => m.order == RaidOrder.Advance && m.orderFocus == threat) && squad.lastDecision == "StaleMove: advance",
                $"Step 13: after {RaidSquadBrain.StaleMoveTicks} ticks at a finished Move the team assaults the threat ({OrdersText(team)}; {squad.lastDecision})");
            // Without a threat to assault, the stale Move order is released to the Lord's duty.
            foreach (RaidMember m in team) RaidDuties.Order(m, RaidOrder.Move, focus, RaidSquadBrain.MoveRadius, later);
            alpha.threatCell = IntVec3.Invalid;
            RaidSquadBrain.Review(squad, later + 1);
            alpha.ReportContact(later + 1 + RaidSquadBrain.StaleMoveTicks);
            RaidSquadBrain.Review(squad, later + 1 + RaidSquadBrain.StaleMoveTicks);
            Check(team.All(m => m.order == RaidOrder.None) && squad.lastDecision == "StaleMove: release",
                $"Step 13: with no threat a stale arrived Move order is released to the Lord's duty ({OrdersText(team)}; {squad.lastDecision})");
            alpha.decisionDueTick = -1;
        }
        finally { Discard(pawns); }
        Write("Step 13: decision tags, flank arrival, patrol review and stale Move recovery checked");
    }

    // ---- Step 14: pre-breach stack-up ----

    private static IntVec3 Times(IntVec3 v, int k) => new IntVec3(v.x * k, 0, v.z * k);

    // Step 21: on Execute each entry member advances on his own fan-out cell inside.
    private static bool FannedIn(StackUpState stack, RaidMember m)
    {
        int i = stack.entryTeam.IndexOf(m);
        return i >= 0 && i < stack.fanCells.Count && m.orderFocus == stack.fanCells[i] && m.orderRadius == RaidStackUp.FanRadius;
    }

    private static string StackText(RaidUnit squad) =>
        $"{squad.StackUp.stage} breach {squad.StackUp.breachCell} slots [{string.Join(" ", squad.StackUp.slots)}] decision {squad.lastDecision}";

    // Synchronous: the exposure cone, stack slots at the 7x7 room's south door, and a Marine fireteam's
    // Forming -> Prep (peek, pre-breach frag) -> Execute, with the withdrawal and timeout aborts.
    private void CheckStep14(int tick)
    {
        // The cone: the cells straight out from the opening are exposed, the wall shoulders are not.
        foreach (IntVec3 dir in new[] { IntVec3.North, IntVec3.East })
        {
            IntVec3 b = new IntVec3(50, 0, 50), perp = new IntVec3(-dir.z, 0, dir.x);
            bool front = RaidStackUp.IsInExposureCone(b - dir, b, dir) && RaidStackUp.IsInExposureCone(b - Times(dir, 2), b, dir)
                && RaidStackUp.IsInExposureCone(b - Times(dir, 2) + perp, b, dir) && RaidStackUp.IsInExposureCone(b, b, dir);
            // Step 23: the diagonal next to the opening is kept clear (in the cone) and only the fallback cone lets a slot there.
            bool shoulders = !RaidStackUp.IsInExposureCone(b - dir + Times(perp, 2), b, dir) && !RaidStackUp.IsInExposureCone(b - dir - Times(perp, 2), b, dir)
                && !RaidStackUp.IsInExposureCone(b - dir + Times(perp, 3), b, dir) && !RaidStackUp.IsInExposureCone(b - Times(dir, 2) - Times(perp, 4), b, dir);
            bool diagonal = RaidStackUp.IsInExposureCone(b - dir + perp, b, dir) && RaidStackUp.IsInExposureCone(b - Times(dir, 2) - Times(perp, 2), b, dir)
                && !RaidStackUp.IsInExposureCone(b - dir + perp, b, dir, RaidStackUp.FallbackExposureConeCos);
            Check(front && shoulders && diagonal,
                $"Step 14: facing {dir}, the cells in front of the breach and its diagonals are in its exposure cone ({front}, {diagonal}) and the wall shoulders are not ({shoulders})");
        }

        BuildClearRoom();
        IntVec3 door = RoomSouthDoor;
        Room room = new IntVec3(145, 0, 185).GetRoom(map);
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        IntVec3 entryDir = RaidStackUp.ResolveEntryDir(door, room, map);
        Check(entryDir == IntVec3.North && RaidStackUp.ResolveEntryDir(RoomWestDoor, room, map) == IntVec3.East,
            $"Step 14: entry directions run from outside into the room (south door {entryDir}, west door {RaidStackUp.ResolveEntryDir(RoomWestDoor, room, map)})");

        // Slots: on the exterior shoulders, out of the cone; a fatal funnel east of the door pushes them west.
        IntVec3 from = new IntVec3(130, 0, 172);
        var slots = new List<IntVec3>();
        bool open = RaidStackUp.ComputeStackSlots(door, entryDir, from, map, Danger, low, slots);
        bool SlotOk(IntVec3 c, Faction f) => c.Standable(map) && c.GetRoom(map) != room && !RaidStackUp.IsInExposureCone(c, door, entryDir)
            && !Danger.InFunnel(f, c) && !Danger.IsChoke(c) && (c.z == door.z - 1 || c.z == door.z - 2) && Math.Abs(c.x - door.x) <= RaidStackUp.MaxWideShoulderOffset;
        Check(open && slots.Count == RaidStackUp.MaxSlots && slots.All(c => SlotOk(c, low)) && slots.Take(2).All(c => c.z == door.z - 1 && Math.Abs(c.x - door.x) == 2),
            $"Step 14: {slots.Count} stack slots on the south door's exterior shoulders, the two flat on the wall first, the opening's diagonals left clear ({string.Join(" ", slots)})");
        Danger.Record(low, DangerKind.Hit, new IntVec3(146, 0, 177), 901401, 10f, IntVec3.Invalid, tick);
        Danger.Record(low, DangerKind.Hit, new IntVec3(147, 0, 177), 901402, 10f, IntVec3.Invalid, tick);
        bool funnelOk = RaidStackUp.ComputeStackSlots(door, entryDir, from, map, Danger, low, slots);
        Check(Danger.InFunnel(low, new IntVec3(146, 0, 179)) && funnelOk && slots.Count >= 2 && slots.All(c => SlotOk(c, low)),
            $"Step 14: with a fatal funnel on the east shoulder the slots stay out of it ({string.Join(" ", slots)})");

        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        Pawn hostile = null;
        var giver = new JobGiver_RaidUseOrdnance();
        try
        {
            RaidUnit squad = force.roots.Single(), alpha = squad.children[0];
            for (int i = 0; i < pawns.Count; i++) { Place(pawns[i], new IntVec3(126 + i % 4, 0, 168 + i / 4)); Busy(pawns[i]); }
            force.UpdateCommand(tick);
            // Step 23: at the far wall, 7.5+ cells from every stack slot (the frag safe radius).
            hostile = Shooter(new IntVec3(146, 0, 187));
            var rooms = MapComponent_RaidRoomClear.For(map);
            // The west door is a fatal funnel, as in the Step 6 check: the entry is the south door.
            Danger.Record(high, DangerKind.Hit, RoomWestDoor, 901403, 10f, IntVec3.Invalid, tick);
            Danger.Record(high, DangerKind.Hit, RoomWestDoor + IntVec3.West, 901404, 10f, IntVec3.Invalid, tick);
            Check(!rooms.IsCleared(high, room, tick) && rooms.FindEntryDoor(new IntVec3(127, 0, 169), room, map, Danger, high) == door,
                "Step 14: the rebuilt room is not cleared yet and its entry is the south door");
            IntVec3 interior = rooms.FindInteriorCell(room, door, map, Danger, high);
            void Contact(int at) { alpha.ReportContact(at); alpha.threatCell = hostile.Position; }
            alpha.ReportContact(tick - 600);
            Contact(tick);
            alpha.lastDecisionTick = tick - 300;

            // Forming: the review starts the stack-up instead of sending the team straight in.
            RaidSquadBrain.Review(squad, tick);
            StackUpState stack = squad.StackUp;
            List<RaidMember> team = stack.entryTeam.ToList();
            Check(squad.HasActiveStackUp && stack.stage == StackUpStage.Forming && stack.breachCell == door && stack.entryDir == IntVec3.North
                    && team.Count > 0 && team.All(m => m.order == RaidOrder.Advance && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance && stack.slots.Contains(m.orderFocus))
                    && stack.slots.All(c => SlotOk(c, high)) && squad.lastDecision == "StackUp:Forming",
                $"Step 14: in contact with an enemy inside, the entry team moves to its stack slots ({StackText(squad)}; {OrdersText(team)})");

            // The withdrawal ends the stack at once.
            force.Plan.withdrawing = true;
            RaidStackUp.TickUnit(squad, map, tick + 30);
            force.Plan.withdrawing = false;
            Check(!squad.HasActiveStackUp && stack.slots.Count == 0 && stack.entryTeam.Count == 0 && !stack.breachCell.IsValid && squad.lastDecision == "StackUp:Abort(withdraw)",
                $"Step 14: withdrawing clears the stack-up immediately ({StackText(squad)})");

            // Nobody reaches the wall: Forming times out and the next review sends the team straight in.
            int t = tick + 60;
            foreach (RaidMember m in team) RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, t);
            Contact(t);
            RaidSquadBrain.Review(squad, t);
            Check(squad.HasActiveStackUp && stack.stage == StackUpStage.Forming, $"Step 14: the next review stacks up again ({StackText(squad)})");
            int t0 = t;
            for (t = t0 + RaidStackUp.StackTickInterval; t < t0 + RaidStackUp.FormingTimeoutTicks; t += RaidStackUp.StackTickInterval) RaidStackUp.TickUnit(squad, map, t);
            bool waiting = squad.HasActiveStackUp && stack.stage == StackUpStage.Forming;
            RaidStackUp.TickUnit(squad, map, t0 + RaidStackUp.FormingTimeoutTicks);
            Check(waiting && !squad.HasActiveStackUp && squad.lastDecision == "StackUp:Timeout" && stack.directEntryUntilTick > t0 + RaidStackUp.FormingTimeoutTicks,
                $"Step 14: with nobody at the wall Forming waits, then times out after {RaidStackUp.FormingTimeoutTicks} ticks ({StackText(squad)})");
            t = t0 + RaidStackUp.FormingTimeoutTicks + 1;
            Contact(t);
            RaidSquadBrain.Review(squad, t);
            RaidUnit direct = squad.children.FirstOrDefault(c => c.members.Count > 0 && c.members.All(m => m.order == RaidOrder.Advance && m.orderFocus == interior));
            Check(!squad.HasActiveStackUp && direct != null && direct.members.All(m => m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance),
                $"Step 14: after the timeout the review sends an entry team straight to {interior} instead of stalling ({OrdersText(squad.AllMembers)})");

            // Forming -> Prep: the team reaches its slots and holds on the wall.
            stack.Clear();
            foreach (RaidMember m in squad.AllMembers) RaidDuties.Order(m, RaidOrder.None, IntVec3.Invalid, 0f, t);
            t += 1;
            Contact(t);
            RaidSquadBrain.Review(squad, t);
            team = stack.entryTeam.ToList();
            Check(stack.stage == StackUpStage.Forming && team.Count > 0, $"Step 14: a fresh stack-up forms ({StackText(squad)})");
            // Everyone carries one: whether a throw line exists depends on the slot, and gear decides who takes which.
            foreach (RaidMember m in team)
                if (RaidOrdnance.CarriedGrenade(m.pawn, OrdnanceKind.Frag) == null) GiveItem(m.pawn, "HD_Grenade_M67_Item");
            // Teleporting ends the Job; the wait keeps the frag order for the node to read below.
            for (int i = 0; i < team.Count; i++) { Teleport(team[i].pawn, stack.slots[i % stack.slots.Count]); Busy(team[i].pawn); }
            t += RaidStackUp.StackTickInterval;
            Contact(t);
            RaidStackUp.TickUnit(squad, map, t);
            Check(stack.stage == StackUpStage.Prep && squad.lastDecision == "StackUp:Prep"
                    && team.All(m => m.order == RaidOrder.Hold && m.orderFocus == m.pawn.Position && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold),
                $"Step 14: at the slots the team holds on the wall and moves to Prep ({StackText(squad)}; {OrdersText(team)})");

            // Prep: the pointman cracks the door and peeks; one carrier is told to frag the enemy inside.
            squad.lastFragOrderTick = -99999;
            squad.Situation.contacts.Clear();
            t += RaidStackUp.StackTickInterval;
            Contact(t);
            RaidStackUp.TickUnit(squad, map, t);
            int prepTick = t;
            List<RaidMember> frags = Pending(team, OrdnanceKind.Frag);
            RaidMember thrower = frags.FirstOrDefault();
            bool peeked = squad.Situation.contacts.Any(c => c.targetId == hostile.thingIDNumber && c.source == ContactSource.DirectSight && c.lastObservedTick == prepTick);
            float nearest = squad.AllMembers.Where(m => m.pawn.Spawned).Min(m => m.pawn.Position.DistanceTo(hostile.Position));
            Check(peeked && door.GetDoor(map).Open && frags.Count == 1 && thrower.pendingOrdnanceTarget == hostile.Position && stack.prepOrdnanceIssued
                    && stack.stage == StackUpStage.Prep && squad.lastDecision == "StackUp:Prep(Ordnance)" && nearest > RaidOrdnance.FragFriendlySafeRadius
                    && !RaidOrdnance.FriendlyNear(map, high, hostile.Position),
                $"Step 14: Prep peeks the enemy inside ({peeked}) and orders one frag at {hostile.Position} with every friendly {nearest:0.0}+ cells away ({OrdersText(team)}; {StackText(squad)}; friendly near {RaidOrdnance.FriendlyNear(map, high, hostile.Position)}; "
                + string.Join(", ", team.Select(m => $"{m.pawn.Position} usable {InventoryGrenadeUtility.CanUseGrenades(m.pawn)} reacting {SuppressionService.IsReacting(m.pawn)} pending {m.pendingOrdnance} job {m.pawn.CurJobDef?.defName}"))
                + "; bound for the target: " + string.Join(", ", map.mapPawns.SpawnedPawnsInFaction(high).Where(p => p.pather.Moving && p.pather.Destination.Cell.InHorDistOf(hostile.Position, RaidOrdnance.FragFriendlySafeRadius))
                    .Select(p => $"{p.LabelShort}@{p.Position}->{p.pather.Destination.Cell} force {Registry.MemberOf(p)?.unit.force.id}")) + ")");
            t += RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            bool heldForThrow = stack.stage == StackUpStage.Prep;
            // Step 23: off the opening's diagonal, the carrier first steps onto the breach shoulder (one cell) to throw round the frame.
            IntVec3 hook = thrower.pendingOrdnanceFrom;
            Job step = null;
            if (hook.IsValid)
            {
                step = Give(giver, thrower.pawn);
                Check(step != null && step.def == JobDefOf.Goto && step.targetA.Cell == hook && thrower.pawn.Position.InHorDistOf(hook, RaidOrdnance.ButtonHookReach)
                        && thrower.pendingOrdnance == OrdnanceKind.Frag && RaidStackUp.IsInExposureCone(hook, door, stack.entryDir),
                    $"Step 23: the frag carrier at {thrower.pawn.Position} steps along the wall onto the breach shoulder {hook} first, keeping the order ({step?.def.defName} {step?.targetA.Cell})");
                Teleport(thrower.pawn, hook);
                Busy(thrower.pawn);
            }
            Job fragJob = Give(giver, thrower.pawn);
            Check(heldForThrow && fragJob != null && fragJob.def == RaidOrdnance.ThrowJob && fragJob.targetA.Cell == hostile.Position && thrower.pendingOrdnance == OrdnanceKind.None,
                $"Step 14: the team waits while the frag is pending; the carrier gets the throw Job round the door frame from {thrower.pawn.Position} ({ThrowText(fragJob)})");

            // Execute: everyone goes through on the same tick.
            t = prepTick + RaidStackUp.PrepReadyTicks;
            Contact(t);
            RaidStackUp.TickUnit(squad, map, t);
            int executeTick = t;
            Check(stack.stage == StackUpStage.Execute && squad.lastDecision == "StackUp:Execute"
                    && team.All(m => m.order == RaidOrder.Advance && FannedIn(stack, m) && m.orderTick == executeTick
                        && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance),
                $"Step 14: {RaidStackUp.PrepReadyTicks} ticks after the frag the whole entry team gets HD_RaidAdvance together ({OrdersText(team)})");
            // The review leaves the running stack-up alone.
            Contact(t + 1);
            RaidSquadBrain.Review(squad, t + 1);
            Check(stack.stage == StackUpStage.Execute && team.All(m => m.order == RaidOrder.Advance && m.orderTick == executeTick),
                $"Step 14: a review during the stack-up does not overwrite its orders ({OrdersText(team)})");

            // Inside and the enemy gone: the room is cleared and the stack-up ends.
            Teleport(team[0].pawn, stack.interiorCell);
            Invulnerable.Remove(hostile);
            hostile.Destroy(DestroyMode.Vanish);
            t = executeTick + RaidSquadBrain.ReviewIntervalTicks + RaidStackUp.StackTickInterval;
            Contact(t);
            alpha.threatCell = stack.interiorCell;
            RaidStackUp.TickUnit(squad, map, t);
            Check(!squad.HasActiveStackUp && squad.lastDecision == "StackUp:Cleared" && rooms.IsCleared(high, room, t),
                $"Step 14: with the team inside and no enemy left the room is cleared and the stack-up ends ({StackText(squad)})");
            Write($"Step 14: stack-up at {door}, frag {ThrowText(fragJob)}, execute at {executeTick}");
        }
        finally
        {
            Discard(pawns);
            if (hostile != null) { Invulnerable.Remove(hostile); if (!hostile.Destroyed) hostile.Destroy(DestroyMode.Vanish); }
        }
    }

    // ---- Step 15: no freeze when the player shoots first, the breacher's leash, the Marine sledgehammer ----

    private static bool Wears(Pawn p) => CompSledgehammerBreach.WornBy(p) != null;

    // Synchronous: contact decisions with the shooter out of range or behind a wall, blind holds
    // recovered on review, the Marine fireteam's sledgehammer, the solo breacher leash and stack priority.
    private void CheckStep15(int tick)
    {
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));

        // 1945: shot at from 47 cells, the squad closes in instead of halting where it stands.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single();
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(110 + i % 4, 0, 180 + i / 4));
            force.UpdateCommand(tick);
            IntVec3 threat = new IntVec3(160, 0, 183);
            squad.ReportContact(tick - 200);
            squad.ReportContact(tick);
            squad.threatCell = threat;
            RaidSquadBrain.Decide(squad, tick);
            Check(squad.members.All(m => m.order == RaidOrder.Advance && m.orderFocus == threat && m.orderRadius == RaidSquadBrain.AssaultRadius
                    && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance) && squad.lastDecision == "Decide1945: close in (no LOS/range)",
                $"Step 15: a 1945 squad shot at from {squad.leader.Position.DistanceTo(threat):0} cells closes in with HD_RaidAdvance instead of halting ({OrdersText(squad.members)}; {squad.lastDecision})");

            // A review later: members on a blind Hold close in; one with sight of the enemy in range keeps holding.
            RaidMember seer = squad.members.First(m => m.Role.defName == "HD_RaidRole_Rifleman");
            Teleport(seer.pawn, new IntVec3(140, 0, 183));
            foreach (RaidMember m in squad.members) RaidDuties.Order(m, RaidOrder.Hold, m.pawn.Position, RaidSquadBrain.HoldRadius, tick - RaidSquadBrain.BlindHoldTicks - 40);
            int at = tick + 1;
            squad.ReportContact(at);
            RaidSquadBrain.Review(squad, at);
            var blind = squad.members.Where(m => m != seer).ToList();
            Check(blind.All(m => m.order == RaidOrder.Advance && m.orderFocus == threat && m.orderTick == at && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance)
                    && seer.order == RaidOrder.Hold && seer.orderFocus == seer.pawn.Position,
                $"Step 15: on review, 1945 members holding out of range for {RaidSquadBrain.BlindHoldTicks}+ ticks without firing close in; the one {seer.pawn.Position.DistanceTo(threat):0} cells out in sight keeps holding ({OrdersText(blind)}; seer {seer.order})");
        }
        finally { Discard(pawns); }

        // Marine: shot at from behind a wall 16 cells off, the hit team closes in and a sibling still flanks.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        pawns = Generate(high, 2000, out force);
        try
        {
            RaidUnit squad = force.roots.Single(), alpha = squad.children[0];
            Check(squad.children.All(t => t.members.Count(m => Wears(m.pawn)) == 1 && Wears(Billet(t, "HD_RaidRole_Grenadier").pawn))
                    && squad.members.All(m => !Wears(m.pawn)),
                "Step 15: each Marine fireteam's grenadier spawns wearing HD_Apparel_GW_Sledgehammer (one per fireteam, as in the modern organization)");
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(108 + i, 0, 158));
            for (int t = 0; t < squad.children.Count; t++)
                for (int i = 0; i < squad.children[t].members.Count; i++)
                    Place(squad.children[t].members[i].pawn, new IntVec3(110 + i, 0, 165 + (t == 0 ? 0 : t == 1 ? 6 : -11)));
            for (int z = ManZ0 + 5; z <= ManZ1 - 5; z++) Wall(118, z);
            force.UpdateCommand(tick);
            IntVec3 threat = new IntVec3(128, 0, 165);
            Check(!GenSight.LineOfSight(alpha.members[0].pawn.Position, threat, map, true), "Step 15: the wall hides the shooter from the hit team");
            alpha.ReportContact(tick - 200);
            alpha.ReportContact(tick);
            alpha.threatCell = threat;
            RaidSquadBrain.Decide(alpha, tick);
            var flankers = squad.children.Skip(1).Where(t => t.members.All(m => m.order == RaidOrder.Move && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidMove)).ToList();
            Check(alpha.members.All(m => m.order == RaidOrder.Advance && m.orderFocus == threat && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance)
                    && flankers.Count >= 1 && alpha.lastDecision == "DecideModern: close in + flank",
                $"Step 15: a Marine fireteam shot at from behind a wall closes in (HD_RaidAdvance) while {flankers.Count} sibling team(s) flank ({OrdersText(alpha.members)}; {alpha.lastDecision})");

            // A fire base standing blind behind the wall for a while moves up on review.
            IntVec3 baseCell = new IntVec3(111, 0, 165);
            foreach (RaidMember m in alpha.members) RaidDuties.Order(m, RaidOrder.Support, baseCell, RaidSquadBrain.SupportRadius, tick - RaidSquadBrain.BlindHoldTicks - 40);
            int at = tick + 1;
            alpha.ReportContact(at);
            RaidSquadBrain.Review(squad, at);
            Check(alpha.members.All(m => m.order == RaidOrder.Advance && m.orderFocus == threat && m.orderTick == at),
                $"Step 15: on review, a Marine fire base on HD_RaidSupport with no sight of the shooter closes in instead of freezing ({OrdersText(alpha.members)})");
        }
        finally { Discard(pawns); Clear(CellRect.FromLimits(118, ManZ0, 118, ManZ1)); }

        // The breacher who ran 18 cells ahead waits for the squad, and goes on once two squadmates are near.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        pawns = Generate(high, 2000, out force);
        try
        {
            RaidUnit squad = force.roots.Single(), alpha = squad.children[0];
            RaidMember breacher = Billet(alpha, "HD_RaidRole_Grenadier");
            List<RaidMember> all = squad.AllMembers.ToList();
            for (int i = 0; i < all.Count; i++)
                Place(all[i].pawn, all[i] == breacher ? new IntVec3(128, 0, 161) : new IntVec3(108 + i % 4, 0, 160 + i / 4));
            force.UpdateCommand(tick);
            // The squad heads east; the breacher is ahead of it. A straggler west of the squad is not held.
            force.Plan.objectiveCell = new IntVec3(160, 0, 161);
            RaidMember straggler = Billet(squad.children[1], "HD_RaidRole_Grenadier");
            Teleport(straggler.pawn, new IntVec3(ManX0 + 1, 0, 161));
            RaidSquadBrain.Review(squad, tick);
            Check(!straggler.breacherHold && straggler.order == RaidOrder.None,
                $"Step 15: a breacher {straggler.pawn.Position.DistanceTo(new IntVec3(109, 0, 161)):0} cells behind the squad is not held back ({straggler.order})");
            Check(breacher.breacherHold && breacher.order == RaidOrder.Hold && breacher.orderFocus == breacher.pawn.Position
                    && breacher.orderRadius == RaidSquadBrain.BreacherHoldRadius && breacher.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold
                    && all.Count(m => m.breacherHold) == 1 && squad.lastDecision == "Breacher: wait for squad",
                $"Step 15: a breacher {breacher.pawn.Position.DistanceTo(new IntVec3(109, 0, 161)):0} cells ahead of the squad holds for it ({breacher.order}@{breacher.orderFocus}; {squad.lastDecision})");
            RaidSquadBrain.Review(squad, tick + 30);
            RaidSquadBrain.HoldSoloBreachers(squad, tick + 60);
            Check(breacher.breacherHold && breacher.order == RaidOrder.Hold,
                "Step 15: the leash holds through an out-of-contact review while the squad is still far");
            RaidMember[] mates = all.Where(m => m != breacher && !Wears(m.pawn)).Take(2).ToArray();
            Teleport(mates[0].pawn, new IntVec3(124, 0, 161));
            Teleport(mates[1].pawn, new IntVec3(125, 0, 163));
            RaidSquadBrain.HoldSoloBreachers(squad, tick + 120);
            Check(!breacher.breacherHold && breacher.order == RaidOrder.None && !Ours(breacher.pawn) && squad.lastDecision == "Breacher: squad caught up",
                $"Step 15: with two squadmates within {RaidSquadBrain.BreacherRejoin} cells the breacher is released ({breacher.order}; {squad.lastDecision})");

            // Stack-up: the breacher joins the entry team right behind the pointman.
            RaidMember point = alpha.Commander, ar = Billet(alpha, "HD_RaidRole_AutomaticRifleman");
            List<RaidMember> stack = RaidStackUp.WithBreacher(squad, new List<RaidMember> { point, ar }, Danger);
            List<RaidMember> reordered = RaidStackUp.WithBreacher(squad, new List<RaidMember> { breacher, point, ar }, Danger);
            Check(stack.Count == 3 && stack[0] == point && stack[1] == breacher && stack[2] == ar
                    && reordered.Count == 3 && reordered[0] == point && reordered[1] == breacher,
                $"Step 15: the stack-up entry team takes the squad's breacher in slot 1 behind the pointman ({string.Join(",", stack.Select(m => m.Role.defName.Replace("HD_RaidRole_", "")))})");
        }
        finally { Discard(pawns); }
        Write("Step 15: player-first-shot close-in, blind hold recovery, Marine sledgehammer, breacher leash and stack priority checked");
    }

    // ---- Step 16: orders over the Lord's wall bashing, the walled-colony stack-up, the drone operator, the fire line ----

    private static bool OnBarrier(Pawn p, Thing barrier) => p.CurJob != null && p.CurJob.targetA.Thing == barrier
        && (p.CurJob.def == JobDefOf.AttackMelee || p.CurJob.def.defName == CompSledgehammerBreach.JobDefName);

    private Thing PlayerWall(int x, int z)
    {
        Thing wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog);
        wall.SetFaction(Faction.OfPlayer);
        return GenSpawn.Spawn(wall, new IntVec3(x, 0, z), map);
    }

    // Synchronous: what IsMoveOrWait lets an order replace, orders replacing a walk to a wall, the
    // walled-colony stack-up and breach without contact, the drone operator following, and no fire line without an objective.
    private void CheckStep16(int tick)
    {
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        JobDef breachDef = DefDatabase<JobDef>.GetNamed(CompSledgehammerBreach.JobDefName);

        // IsMoveOrWait and order interrupts against a far player wall.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        Pawn enemy = null;
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> all = squad.AllMembers.ToList();
            for (int i = 0; i < all.Count; i++) Place(all[i].pawn, new IntVec3(104 + i % 6, 0, 150 + i / 6));
            force.UpdateCommand(tick);
            Thing far = PlayerWall(160, 190), far2 = PlayerWall(162, 190);
            RaidMember basher = Billet(squad.children[0], "HD_RaidRole_AutomaticRifleman");
            RaidMember breacher = Billet(squad.children[1], "HD_RaidRole_Grenadier");
            RaidMember fighter = Billet(squad.children[2], "HD_RaidRole_AutomaticRifleman");
            basher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, far), JobCondition.InterruptForced);
            breacher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, far2), JobCondition.InterruptForced);
            Job bash = basher.pawn.CurJob, hammer = breacher.pawn.CurJob;
            Check(bash.def == JobDefOf.AttackMelee && RaidDuties.IsMoveOrWait(basher.pawn, bash)
                    && hammer.def == breachDef && breacher.pawn.pather.Moving && RaidDuties.IsMoveOrWait(breacher.pawn, hammer),
                $"Step 16: AttackMelee on a wall {basher.pawn.Position.DistanceTo(far.Position):0} cells off and a walking {hammer.def.defName} are move jobs");
            // A breach on the spot is kept, unless a funnel or breacher hold is on the breacher.
            Job still = JobMaker.MakeJob(breachDef, far2, far2.Position + IntVec3.South, CompSledgehammerBreach.WornBy(breacher.pawn).parent);
            bool kept = !RaidDuties.IsMoveOrWait(fighter.pawn, still);
            Check(kept, "Step 16: a sledgehammer breach on the spot is not replaced by an ordinary order");

            // The order replaces the walk at once: Hold for the basher, a funnel hold for the walking breacher.
            RaidDuties.Order(basher, RaidOrder.Hold, basher.pawn.Position, RaidSquadBrain.HoldRadius, tick);
            RaidDuties.Order(breacher, RaidOrder.Hold, breacher.pawn.Position, RaidSquadBrain.FunnelHoldRadius, tick, funnelHold: true);
            Check(basher.pawn.CurJob != bash && basher.pawn.CurJobDef != JobDefOf.AttackMelee && basher.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold
                    && breacher.pawn.CurJob != hammer && breacher.pawn.CurJobDef != breachDef && breacher.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold,
                $"Step 16: HD_RaidHold and a funnel hold replace the walk to the wall on the tick they are given ({basher.pawn.CurJobDef?.defName}, {breacher.pawn.CurJobDef?.defName})");

            // Melee against an adjacent pawn stays a fight; walking toward one does not.
            enemy = Shooter(fighter.pawn.Position + IntVec3.East);
            Job melee = JobMaker.MakeJob(JobDefOf.AttackMelee, enemy);
            bool adjacentFight = RaidDuties.IsMoveOrWait(fighter.pawn, melee);
            fighter.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, new IntVec3(150, 0, 170)), JobCondition.InterruptForced);
            bool walkingFight = fighter.pawn.pather.Moving && RaidDuties.IsMoveOrWait(fighter.pawn, melee);
            Check(!adjacentFight && walkingFight, $"Step 16: melee on an adjacent pawn is kept ({adjacentFight}); still walking to it, it gives way ({walkingFight})");

            // The fire line: nothing without an objective on the map.
            OperationPlan plan = force.Plan;
            plan.objectiveCell = IntVec3.Invalid;
            plan.rflActive = true;
            bool lift = RaidFireControl.ShouldLiftSupportFire(force, squad.children[0], squad.children[1], IntVec3.Invalid, map, tick);
            bool clearedInvalid = !plan.rflActive;
            plan.rflActive = true;
            bool liftOut = RaidFireControl.ShouldLiftSupportFire(force, squad.children[0], squad.children[1], new IntVec3(-5, 0, -5), map, tick);
            bool clearedOut = !plan.rflActive;
            plan.rflActive = true;
            RaidSquadBrain.Review(squad, tick);
            Check(!lift && clearedInvalid && !liftOut && clearedOut && !plan.rflActive,
                "Step 16: with the objective Invalid or off the map no fire line is lifted, and a review clears one left standing");
        }
        finally
        {
            Discard(pawns);
            if (enemy != null) { Invulnerable.Remove(enemy); if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish); }
        }

        // The drone operator left at the launch spot far behind his squad. Step 24: he keeps that post while his
        // drone flies (he no longer trails the squad in the air); Step24_DroneOperatorHoldsPostWhileFlying covers the release.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        pawns = Generate(high, 2000, out force);
        FpvDrone flying = null;
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> all = squad.AllMembers.ToList();
            RaidMember op = all.First(m => m.Role.combatFunction == CombatFunction.DroneOperator);
            for (int i = 0; i < all.Count; i++) Place(all[i].pawn, all[i] == op ? new IntVec3(ManX0 + 2, 0, 170) : new IntVec3(140 + i % 4, 0, 168 + i / 4));
            force.UpdateCommand(tick);
            SquadDroneState state = squad.Drones;
            IntVec3 launch = op.pawn.Position;
            flying = LaunchTestDrone(op.pawn);
            state.activeDrone = flying;
            state.launchPost = launch;
            state.lastLaunchTick = tick;
            RaidDuties.Order(op, RaidOrder.Hold, launch, RaidDrones.OperatorHoldRadius, tick - 600);
            RaidDrones.Run(squad, map, tick);
            RaidDrones.Run(squad, map, tick + 60);
            float away = launch.DistanceTo(new IntVec3(141, 0, 169));
            Check(flying != null && flying.Spawned && state.activeDrone == flying && RaidDrones.IsOperatorPost(op) && op.orderFocus == launch && op.orderTick == tick - 600
                    && op.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold,
                $"Step 16/24: an operator {away:0} cells behind his squad keeps his launch post {launch} while his drone flies ({op.order}@{op.orderFocus}, ordered {op.orderTick})");
        }
        finally
        {
            if (flying != null && !flying.Destroyed) flying.Destroy(DestroyMode.Vanish);
            Discard(pawns);
        }

        // A walled colony with nobody shooting: two raiders bashing a wall start a stack-up on the room behind it.
        BuildClearRoom();
        foreach (IntVec3 c in CellRect.FromLimits(140, 180, 148, 188).EdgeCells)
            c.GetEdifice(map)?.SetFaction(Faction.OfPlayer);
        Room room = new IntVec3(145, 0, 185).GetRoom(map);
        Building_Door door = RoomSouthDoor.GetDoor(map);
        Thing wall = new IntVec3(147, 0, 180).GetEdifice(map);
        pawns = Generate(high, 2000, out force);
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> all = squad.AllMembers.ToList();
            for (int i = 0; i < all.Count; i++) Place(all[i].pawn, new IntVec3(126 + i % 4, 0, 168 + i / 4));
            force.UpdateCommand(tick);
            // The west door is a fatal funnel, as in the Step 14 check: the entry is the south door.
            Danger.Record(high, DangerKind.Hit, RoomWestDoor, 901601, 10f, IntVec3.Invalid, tick);
            Danger.Record(high, DangerKind.Hit, RoomWestDoor + IntVec3.West, 901602, 10f, IntVec3.Invalid, tick);
            Check(room != null && !room.PsychologicallyOutdoors && door != null && door.Faction == Faction.OfPlayer && wall?.Faction == Faction.OfPlayer
                    && !squad.SelfAndDescendants.Any(u => u.InContact(tick)),
                "Step 16: the player-owned room stands and the squad has no contact");
            // Open ground: nobody bashes, nothing starts.
            Check(!RaidSquadBrain.AssaultBuilding(squad, all, map, tick) && !squad.HasActiveStackUp, "Step 16: with nobody at a colony building no assault starts");
            RaidMember[] bashers = squad.children[2].members.Where(m => !Wears(m.pawn)).Take(2).ToArray();
            Teleport(bashers[0].pawn, new IntVec3(147, 0, 179));
            Teleport(bashers[1].pawn, new IntVec3(148, 0, 177));
            foreach (RaidMember m in bashers) m.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, wall), JobCondition.InterruptForced);
            Check(RaidSquadBrain.BashedBarrier(all, high) == wall, "Step 16: two raiders bashing the wall within 6 cells are seen at it");
            RaidSquadBrain.Review(squad, tick);
            StackUpState stack = squad.StackUp;
            List<RaidMember> team = stack.entryTeam.ToList();
            Check(squad.HasActiveStackUp && stack.assault && stack.stage == StackUpStage.Forming && stack.targetRoomId == room.ID && team.Count > 0
                    && team.All(m => m.order == RaidOrder.Advance && stack.slots.Contains(m.orderFocus)) && squad.lastDecision == "Assault: breach wall",
                $"Step 16: without contact the review stacks the entry team up on the room behind the bashed wall ({StackText(squad)}; {OrdersText(team)})");
            int t = tick + RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            int orderTick = team[0].orderTick;
            RaidSquadBrain.Review(squad, t + 1);
            Check(squad.HasActiveStackUp && stack.stage == StackUpStage.Forming && team.All(m => m.order == RaidOrder.Advance && m.orderTick == orderTick),
                $"Step 16: the building assault is not aborted for want of contact, and a review leaves its orders alone ({StackText(squad)})");

            // At the slots: Prep finds the door locked and the breacher (or pointman) breaks it.
            for (int i = 0; i < team.Count; i++) Teleport(team[i].pawn, stack.slots[i % stack.slots.Count]);
            t += RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            t += RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            RaidMember worker = team.FirstOrDefault(m => OnBarrier(m.pawn, stack.barrier));
            Check(stack.stage == StackUpStage.Prep && stack.barrier == door && stack.breachCell == RoomSouthDoor && worker != null
                    && (!Wears(worker.pawn) || worker.pawn.CurJobDef == breachDef) && squad.lastDecision == "StackUp:Prep(Breach)",
                $"Step 16: the locked player door is the barrier and {worker?.Role.defName} breaks it ({worker?.pawn.CurJobDef?.defName}; {StackText(squad)})");
            t += RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            Check(stack.stage == StackUpStage.Prep, "Step 16: the team waits on the wall while the door stands");

            // The door gives: the whole team goes in together.
            door.Destroy(DestroyMode.KillFinalize);
            t += RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            Check(stack.stage == StackUpStage.Execute && team.All(m => m.order == RaidOrder.Advance && FannedIn(stack, m) && m.orderTick == t),
                $"Step 16: once the door is broken the entry team advances in together ({OrdersText(team)}; {StackText(squad)})");
            stack.Clear();
        }
        finally { Discard(pawns); Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1)); }
        Write("Step 16: orders over wall bashing, walled-colony stack-up and breach, drone operator follow and fire line guard checked");
    }

    // ---- Step 17: reflexes under fire, cover-first orders, the 1945 sledgehammer and the perimeter wall breach ----

    private static readonly IntVec3 S17Shooter = new IntVec3(140, 0, 170);

    private void Sandbags(int x, int z0, int z1)
    {
        ThingDef sandbags = DefDatabase<ThingDef>.GetNamed("Sandbags");
        for (int z = z0; z <= z1; z++) GenSpawn.Spawn(ThingMaker.MakeThing(sandbags, GenStuff.DefaultStuffFor(sandbags)), new IntVec3(x, 0, z), map);
    }

    private bool Covered(IntVec3 c, IntVec3 threat) => CoverUtility.CalculateOverallBlockChance(c, threat, map) >= RaidSquadBrain.ReflexOpenBlock
        || CoverUtility.TotalSurroundingCoverScore(c, map) >= RaidSquadBrain.ReflexGoodCover;

    private string CoverText(IntVec3 c, IntVec3 threat) =>
        $"{c} block {CoverUtility.CalculateOverallBlockChance(c, threat, map):0.00} around {CoverUtility.TotalSurroundingCoverScore(c, map):0.00}";

    // The 1945 breacher whose interrupted walk must not lock him out; checked again after StartGuard ticks (step 25).
    private Pawn lockBreacher;
    private Thing lockWall, lockOther;
    private int lockDue;
    private List<Pawn> lockPawns;

    // Synchronous: the hit pawn's duck to cover, buddies and emergency smoke, no halt on a trap, cover-first
    // hold and fire base points, the 1945 sledgehammer and the perimeter wall stack-up with a direct sledgehammer breach.
    private void CheckStep17(int tick)
    {
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        JobDef breachDef = DefDatabase<JobDef>.GetNamed(CompSledgehammerBreach.JobDefName);

        // Hit in the open with sandbags 5 cells to the side: the pawn sprints there before the leader decides.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Sandbags(121, 173, 177);
        Pawn shooterPawn = Shooter(S17Shooter);
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single();
            RaidMember hit = squad.members.First(m => m.Role.defName == "HD_RaidRole_Rifleman");
            for (int i = 0; i < squad.members.Count; i++)
                Place(squad.members[i].pawn, squad.members[i] == hit ? new IntVec3(120, 0, 170) : new IntVec3(ManX0 + 2 + i % 3, 0, 145 + i));
            force.UpdateCommand(tick);
            IntVec3 from = hit.pawn.Position;
            Check(CoverUtility.TotalSurroundingCoverScore(from, map) < RaidSquadBrain.ReflexOpenCover && squad.decisionDueTick < 0,
                $"Step 17: the rifleman stands in the open ({CoverText(from, S17Shooter)})");
            RaidSquadBrain.OnCasualty(hit, DangerKind.Hit, shooterPawn, 5f, tick);
            Job job = hit.pawn.CurJob;
            IntVec3 cover = job?.targetA.Cell ?? IntVec3.Invalid;
            Check(job != null && job.def == JobDefOf.Goto && job.locomotionUrgency == LocomotionUrgency.Sprint && job.expiryInterval == RaidSquadBrain.ReflexSprintTicks
                    && cover != from && cover.InHorDistOf(from, RaidSquadBrain.ReflexCoverRadius) && Covered(cover, S17Shooter)
                    && cover.DistanceToSquared(S17Shooter) >= from.DistanceToSquared(S17Shooter) - 4
                    && squad.decisionDueTick == tick + force.doctrine.contactReactionTicks && hit.order == RaidOrder.None && squad.lastDecision == "Reflex: take cover",
                $"Step 17: hit in the open, the rifleman sprints to cover at once, {force.doctrine.contactReactionTicks} ticks before the leader decides ({job?.def.defName}/{job?.locomotionUrgency} to {CoverText(cover, S17Shooter)}; due {squad.decisionDueTick}; {squad.lastDecision})");

            // A trap: danger is remembered, nobody halts for it.
            RaidMember trapped = squad.members.First(m => m != hit && m.Role.defName == "HD_RaidRole_Rifleman");
            squad.decisionDueTick = -1;
            squad.lastDecisionTick = -99999;
            int marks = Danger.Marks.Count(m => m.kind == DangerKind.Trap && m.victimId == trapped.pawn.thingIDNumber);
            RaidSquadBrain.OnCasualty(trapped, DangerKind.Trap, null, 0f, tick);
            bool trapHalt = squad.decisionDueTick >= 0;
            int marksAfter = Danger.Marks.Count(m => m.kind == DangerKind.Trap && m.victimId == trapped.pawn.thingIDNumber);
            RaidSquadBrain.OnCasualty(trapped, DangerKind.Down, null, 0f, tick);
            Check(!trapHalt && marksAfter == marks + 1 && squad.InContact(tick) && squad.decisionDueTick == tick + force.doctrine.contactReactionTicks,
                $"Step 17: a trap is remembered as danger and reported, but schedules no halt (pending after trap: {trapHalt}); a casualty still does ({squad.decisionDueTick})");
        }
        finally { Discard(pawns); }

        // A buddy hit in the open: the nearest squadmates stop walking and bashing, the nearest M8 carrier screens him.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        pawns = Generate(low, 1500, out force);
        try
        {
            RaidUnit squad = force.roots.Single();
            Thing far = PlayerWall(ManX0 + 2, 190);
            IntVec3 victimCell = new IntVec3(120, 0, 160), shooterCell = new IntVec3(140, 0, 160);
            RaidMember victim = squad.members.First(m => m.Role.defName == "HD_RaidRole_Rifleman");
            RaidMember walker = squad.members.Where(m => m != victim && m.Role.defName == "HD_RaidRole_Rifleman").First();
            RaidMember basher = squad.members.First(m => m.Role.defName == "HD_RaidRole_Scout");
            RaidMember sl = squad.members.First(m => m.Billet.commander);
            var placed = new Dictionary<RaidMember, IntVec3>
            {
                [victim] = victimCell, [walker] = new IntVec3(116, 0, 160), [basher] = new IntVec3(117, 0, 163), [sl] = new IntVec3(113, 0, 162)
            };
            int slot = 0;
            foreach (RaidMember m in squad.members)
                Place(m.pawn, placed.TryGetValue(m, out IntVec3 at) ? at : new IntVec3(ManX0 + 2 + slot % 3, 0, 145 + slot++));
            force.UpdateCommand(tick);
            Check(!Wears(basher.pawn) && RaidOrdnance.CarriedGrenade(sl.pawn, OrdnanceKind.Smoke) != null
                    && squad.AllMembers.Where(m => m != sl && RaidOrdnance.CarriedGrenade(m.pawn, OrdnanceKind.Smoke) != null).All(m => m.pawn.Position.DistanceTo(victimCell) > RaidOrdnance.EmergencySmokeCarrierRange),
                "Step 17: the squad leader is the only M8 carrier within 14 cells of the rifleman about to be hit");
            walker.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, new IntVec3(ManX0 + 4, 0, 160)), JobCondition.InterruptForced);
            basher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, far), JobCondition.InterruptForced);
            int walkId = walker.pawn.CurJob.loadID, bashId = basher.pawn.CurJob.loadID;
            Check(walker.pawn.pather.Moving && basher.pawn.CurJobDef == JobDefOf.AttackMelee, "Step 17: one buddy walks west, another walks to bash a colony wall");
            Pawn enemy = Shooter(shooterCell);
            try
            {
                RaidSquadBrain.OnCasualty(victim, DangerKind.Hit, enemy, 5f, tick);
                bool walkerStopped = walker.pawn.CurJob == null || walker.pawn.CurJob.loadID != walkId;
                bool basherStopped = basher.pawn.CurJob == null || basher.pawn.CurJob.loadID != bashId;
                List<RaidMember> smokes = Pending(squad.AllMembers, OrdnanceKind.Smoke);
                IntVec3 screen = sl.pendingOrdnanceTarget;
                float off = screen.DistanceTo(victimCell);
                Check(walkerStopped && basherStopped && walker.order == RaidOrder.None && basher.order == RaidOrder.None,
                    $"Step 17: the buddies within {RaidSquadBrain.BuddyRadius} cells stop walking and bashing at once ({walker.pawn.CurJobDef?.defName}, {basher.pawn.CurJobDef?.defName})");
                Check(smokes.Count == 1 && smokes[0] == sl && off >= RaidOrdnance.EmergencyScreenNear - 0.5f && off <= RaidOrdnance.EmergencyScreenFar + 0.5f
                        && screen.DistanceToSquared(shooterCell) < victimCell.DistanceToSquared(shooterCell) && RaidOrdnance.InThrowRange(sl.pawn.Position, screen)
                        && squad.lastSmokeOrderTick == tick && squad.lastDecision == "Reflex: emergency smoke",
                    $"Step 17: the squad leader is told at once to screen the hit rifleman {off:0.0} cells toward the shooter ({screen}; {squad.lastDecision})");
                // Within the cooldown no second screen is laid for the next hit.
                RaidOrdnance.Clear(sl);
                squad.lastBuddyReflexTick = -99999;
                RaidSquadBrain.OnCasualty(victim, DangerKind.Hit, enemy, 5f, tick + 1);
                Check(Pending(squad.AllMembers, OrdnanceKind.Smoke).Count == 0, "Step 17: no second emergency smoke inside the 900-tick smoke cooldown");
            }
            finally { Invulnerable.Remove(enemy); if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish); }
        }
        finally { Discard(pawns); }

        // Cover first: a hold or fire base in the open moves into the cover within 8 cells; a safe covered cell is kept.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        Sandbags(121, 153, 157);
        IntVec3 threatCell = new IntVec3(140, 0, 150);
        pawns = Generate(low, 1500, out force);
        try
        {
            IntVec3 open = new IntVec3(118, 0, 150), covered = new IntVec3(120, 0, 155);
            Danger.Record(low, DangerKind.Hit, open, 901701, 10f, IntVec3.Invalid, tick);
            map.avoidGrid.Regenerate();
            IntVec3 moved = RaidSquadBrain.SafeCoverPoint(open, map, Danger, low, threatCell, tick);
            var field = MapComponent_RaidSpatialField.For(map);
            bool safe = Danger.DangerAt(covered) / 255f < RaidSquadBrain.SafeDangerLimit && field.ThreatPenalty(high, covered, tick) < RaidSquadBrain.SafeThreatLimit;
            IntVec3 kept = RaidSquadBrain.SafeCoverPoint(covered, map, Danger, high, threatCell, tick);
            Check(Danger.DangerAt(open) > 0 && !Danger.InFunnel(low, open) && moved != open && moved.InHorDistOf(open, RaidSquadBrain.SafeCoverRadius) && Covered(moved, threatCell)
                    && !Danger.InFunnel(low, moved) && !Danger.IsChoke(moved) && (!safe || kept == covered),
                $"Step 17: SafeCoverPoint moves a hold off the open danger cell into cover ({CoverText(moved, threatCell)}) and keeps a safe covered cell ({kept}, safe {safe})");

            // The 1945 halt and the Marine fire base use it.
            RaidUnit squad = force.roots.Single();
            RaidMember exposed = squad.members.First(m => m.Role.defName == "HD_RaidRole_Rifleman");
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, squad.members[i] == exposed ? open : new IntVec3(108 + i % 4, 0, 142 + i / 4));
            force.UpdateCommand(tick);
            squad.ReportContact(tick);
            squad.threatCell = threatCell;
            RaidSquadBrain.Decide(squad, tick);
            Check(squad.lastDecision == "Decide: halt" && exposed.order == RaidOrder.Hold && exposed.orderFocus != open && Covered(exposed.orderFocus, threatCell)
                    && exposed.orderFocus.InHorDistOf(open, RaidSquadBrain.SafeCoverRadius) && squad.members.All(m => m.order == RaidOrder.Hold),
                $"Step 17: the 1945 halt puts the rifleman in the open on a covered hold point ({CoverText(exposed.orderFocus, threatCell)}; {squad.lastDecision})");
        }
        finally { Discard(pawns); }
        pawns = Generate(high, 2000, out force);
        try
        {
            RaidUnit squad = force.roots.Single(), alpha = squad.children[0];
            List<RaidMember> all = squad.AllMembers.ToList();
            for (int i = 0; i < all.Count; i++) Place(all[i].pawn, new IntVec3(100 + i % 4, 0, 160 + i / 4));
            for (int i = 0; i < alpha.members.Count; i++) Teleport(alpha.members[i].pawn, new IntVec3(116 + i, 0, 151));
            force.UpdateCommand(tick);
            alpha.ReportContact(tick);
            alpha.threatCell = threatCell;
            RaidSquadBrain.Decide(alpha, tick);
            IntVec3 fireBase = alpha.members[0].orderFocus;
            Check(alpha.members.All(m => m.order == RaidOrder.Support && m.orderFocus == fireBase) && Covered(fireBase, threatCell)
                    && fireBase.InHorDistOf(new IntVec3(117, 0, 151), RaidSquadBrain.SafeCoverRadius),
                $"Step 17: a Marine team hit in the open sets its fire base in the cover nearby ({CoverText(fireBase, threatCell)}; {alpha.lastDecision})");
        }
        finally { Discard(pawns); }
        Invulnerable.Remove(shooterPawn);
        if (!shooterPawn.Destroyed) shooterPawn.Destroy(DestroyMode.Vanish);

        // The 1945 squad's sledgehammer; its walk to a wall interrupted is no lockout, a failed breach is.
        Clear(CellRect.FromLimits(ManX0, ManZ0, ManX1, ManZ1));
        pawns = Generate(low, 1500, out force);
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> wearers = squad.members.Where(m => Wears(m.pawn)).ToList();
            // Step 22: the grenadier carries the squad's second sledgehammer.
            Check(wearers.Count == 2 && wearers.Any(m => m.Role.defName == "HD_RaidRole_AssistantSquadLeader")
                    && wearers.Any(m => m.Role.defName == "HD_RaidRole_Grenadier"),
                $"Step 17/22: the 1945 assistant squad leader and grenadier spawn wearing HD_Apparel_GW_Sledgehammer ({string.Join(",", wearers.Select(m => m.Role.defName))})");
            RaidMember breacher = wearers.First(m => m.Role.defName == "HD_RaidRole_AssistantSquadLeader");
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(100 + i % 4, 0, 142 + i / 4));
            force.UpdateCommand(tick);
            Thing wall = PlayerWall(130, 143), other = PlayerWall(130, 149);
            breacher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, wall), JobCondition.InterruptForced);
            bool converted = breacher.pawn.CurJobDef == breachDef && breacher.pawn.pather.Moving;
            RaidDuties.Order(breacher, RaidOrder.Hold, breacher.pawn.Position, RaidSquadBrain.HoldRadius, tick);
            bool interrupted = breacher.pawn.CurJobDef != breachDef;
            // In the same tick the start guard keeps a breach that ends at once from restarting...
            breacher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, wall), JobCondition.InterruptForced);
            bool guarded = breacher.pawn.CurJobDef == JobDefOf.AttackMelee;
            // ...and a failed breach locks only that barrier out.
            BasicRaidAI.MarkBreachFailed(breacher.pawn, other);
            breacher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, other), JobCondition.InterruptForced);
            bool failedLocked = breacher.pawn.CurJobDef == JobDefOf.AttackMelee && BasicRaidAI.BreachFailedRecently(breacher.pawn, other)
                && !BasicRaidAI.BreachFailedRecently(breacher.pawn, wall);
            breacher.pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
            Check(converted && interrupted && guarded && failedLocked,
                $"Step 17: the 1945 breacher's AttackMelee becomes {breachDef.defName}; an order ends the walk ({interrupted}); same tick it is not restarted ({guarded}); a failed breach locks that wall out ({failedLocked})");
            // Checked again after the start guard (step 25).
            lockBreacher = breacher.pawn;
            lockWall = wall;
            lockOther = other;
            lockPawns = pawns;
            lockDue = tick + 35;
        }

        // A walled courtyard with nobody shooting: one man at its wall with the squad behind him starts a stack-up on it.
        CheckPerimeterBreach(tick, low, breachDef);
        Write("Step 17: duck to cover, buddy reflex and emergency smoke, no trap halt, cover-first orders, 1945 sledgehammer and perimeter breach checked");
    }

    private void CheckPerimeterBreach(int tick, Faction low, JobDef breachDef)
    {
        // Courtyard walls 130..151 x 172..193 owned by the player, no roof, no door: 400 open cells, outdoors.
        const int CX0 = 130, CZ0 = 172, CX1 = 151, CZ1 = 193, WX = 140;
        CellRect area = CellRect.FromLimits(CX0 - 10, CZ0 - 15, CX1 + 3, CZ1 + 3);
        Clear(area);
        foreach (IntVec3 c in CellRect.FromLimits(CX0, CZ0, CX1, CZ1).EdgeCells) PlayerWall(c.x, c.z);
        Thing wall = new IntVec3(WX, 0, CZ0).GetEdifice(map);
        Room yard = new IntVec3(WX, 0, CZ0 + 5).GetRoom(map);
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> all = squad.members.ToList();
            RaidMember breacher = all.First(m => Wears(m.pawn));
            RaidMember basher = all.First(m => m.Role.defName == "HD_RaidRole_Scout");
            int slot = 0;
            foreach (RaidMember m in all)
                Place(m.pawn, m == basher ? new IntVec3(WX, 0, CZ0 - 1) : m == breacher ? new IntVec3(WX - 2, 0, CZ0 - 9) : new IntVec3(WX - 6 + slot % 6, 0, CZ0 - 8 + slot++ / 6));
            force.UpdateCommand(tick);
            Check(wall != null && wall.Faction == Faction.OfPlayer && yard != null && yard.PsychologicallyOutdoors && yard != new IntVec3(WX, 0, CZ0 - 2).GetRoom(map)
                    && !squad.SelfAndDescendants.Any(u => u.InContact(tick)) && squad.leader != null,
                $"Step 17: an unroofed walled courtyard ({yard?.OpenRoofCount} open cells), outdoors on both sides of its player wall, and a 1945 squad out of contact");
            // The breacher started on a wall and was interrupted on the way: the start guard stands this tick.
            breacher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, wall), JobCondition.InterruptForced);
            bool started = breacher.pawn.CurJobDef == breachDef;
            basher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, wall), JobCondition.InterruptForced);
            List<RaidMember> present = all.Where(m => m.pawn.Spawned).ToList();
            Check(started && basher.pawn.CurJobDef == JobDefOf.AttackMelee && RaidSquadBrain.BashedBarrier(present, low) == wall,
                "Step 17: one scout bashing the courtyard wall with the squad within 12 cells is the squad at the wall");
            RaidSquadBrain.Review(squad, tick);
            StackUpState stack = squad.StackUp;
            List<RaidMember> team = stack.entryTeam.ToList();
            Check(squad.HasActiveStackUp && stack.assault && stack.targetRoomId < 0 && stack.barrier == wall && stack.stage == StackUpStage.Forming
                    && stack.entryDir == IntVec3.North && stack.interiorCell.GetRoom(map) == yard && team.Count >= 2 && Wears(team[1].pawn)
                    && team.All(m => m.order == RaidOrder.Advance && stack.slots.Contains(m.orderFocus)) && squad.lastDecision == "Assault: breach perimeter wall",
                $"Step 17: the review stacks the entry team (a sledgehammer bearer, {(team.Count > 1 ? team[1].Role.defName : "-")}, in slot 1) on the perimeter wall ({StackText(squad)}; {OrdersText(team)})");
            // Step 22: with two sledgehammers in the squad, the one in the team breaks the wall.
            if (team.Count >= 2 && Wears(team[1].pawn)) breacher = team[1];
            // At the slots: Prep breaks the wall with the sledgehammer directly, past the start guard.
            for (int i = 0; i < team.Count; i++) Teleport(team[i].pawn, stack.slots[i % stack.slots.Count]);
            int t = tick + RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            t += RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            breacher = team.FirstOrDefault(m => m.pawn.CurJobDef == breachDef) ?? breacher;
            Job breach = breacher.pawn.CurJob;
            Check(stack.stage == StackUpStage.Prep && breach != null && breach.def == breachDef && breach.targetA.Thing == wall && squad.lastDecision == "StackUp:Prep(Breach)",
                $"Step 17: in Prep the breacher takes {breachDef.defName} on the wall directly ({breacher.pawn.CurJobDef?.defName}; {StackText(squad)})");
            // His step to the work spot is not cut short by an order or a buddy's reflex.
            bool keep = !RaidDuties.IsMoveOrWait(breacher.pawn, breach);
            RaidDuties.Interrupt(breacher.pawn, urgent: false);
            Check(keep && breacher.pawn.CurJob == breach, $"Step 17: the Prep breach is not a move job, also while walking to the wall (moving {breacher.pawn.pather.Moving})");
            // The wall falls: through, and the stack-up ends after the surge.
            wall.Destroy(DestroyMode.KillFinalize);
            t += RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            int executeTick = t;
            Check(stack.stage == StackUpStage.Execute && team.All(m => m.order == RaidOrder.Advance && FannedIn(stack, m) && m.orderTick == executeTick),
                $"Step 17: once the wall is broken the entry team goes through together ({OrdersText(team)}; {StackText(squad)})");
            RaidStackUp.TickUnit(squad, map, executeTick + RaidStackUp.PerimeterExecuteTicks);
            Check(!squad.HasActiveStackUp && squad.lastDecision == "StackUp:Breached", $"Step 17: the perimeter breach ends after the surge ({squad.lastDecision})");
        }
        finally { Discard(pawns); Clear(area); }
    }

    // Synchronous, in the courtyard area only (the Step 17 lockout walls and pawns stand until step 25):
    // trap damage is no hit, a corner wall shifts the perimeter breach, and a hold never falls through to wander.
    private void CheckStep18(int tick)
    {
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        const int CX0 = 130, CZ0 = 172, CX1 = 151, CZ1 = 193;
        CellRect area = CellRect.FromLimits(CX0 - 10, CZ0 - 15, CX1 + 3, CZ1 + 3);

        // Trap damage through Notify_DamageTaken: no decision, threat or reflex; a shooter's hit still is one.
        Clear(area);
        ThingDef spikeDef = DefDatabase<ThingDef>.GetNamed("TrapSpike");
        Thing trap = ThingMaker.MakeThing(spikeDef, GenStuff.DefaultStuffFor(spikeDef));
        trap.SetFaction(Faction.OfPlayer);
        trap = GenSpawn.Spawn(trap, new IntVec3(125, 0, 165), map);
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        Pawn enemy = null;
        try
        {
            RaidUnit squad = force.roots.Single();
            RaidMember hit = squad.members.First(m => m.Role.defName == "HD_RaidRole_Rifleman");
            for (int i = 0; i < squad.members.Count; i++)
                Place(squad.members[i].pawn, squad.members[i] == hit ? new IntVec3(125, 0, 166) : new IntVec3(CX0 - 8 + i % 4, 0, CZ0 - 12 + i / 4));
            force.UpdateCommand(tick);
            RaidUnit drill = RaidSquadBrain.DrillUnit(hit);
            drill.decisionDueTick = -1;
            drill.lastDecisionTick = -99999;
            drill.threatCell = IntVec3.Invalid;
            hit.lastReflexTick = -99999;
            string decision = drill.lastDecision;
            hit.pawn.mindState.Notify_DamageTaken(new DamageInfo(DamageDefOf.Stab, 5f, instigator: trap));
            Check(trap is Building_Trap && trap.HostileTo(hit.pawn) && drill.decisionDueTick < 0 && !drill.threatCell.IsValid
                    && hit.lastReflexTick == -99999 && drill.lastDecision == decision,
                $"Step 18: damage from a hostile {trap.def.defName} schedules no decision, sets no threat cell and fires no reflex (due {drill.decisionDueTick}; threat {drill.threatCell}; reflex {hit.lastReflexTick}; {drill.lastDecision})");
            enemy = Shooter(new IntVec3(CX1, 0, 166));
            hit.pawn.mindState.Notify_DamageTaken(new DamageInfo(DamageDefOf.Bullet, 5f, instigator: enemy));
            Check(drill.decisionDueTick >= 0 && drill.threatCell == enemy.Position,
                $"Step 18: the same patch still reports a shooter's hit (due {drill.decisionDueTick}; threat {drill.threatCell})");
        }
        finally
        {
            Discard(pawns);
            if (enemy != null) { Invulnerable.Remove(enemy); if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish); }
            if (!trap.Destroyed) trap.Destroy(DestroyMode.Vanish);
        }

        // A scout bashing the courtyard's south-west corner, which has no through side: the stack-up
        // shifts to a breachable segment of the same wall within PerimeterShiftRadius cells.
        Clear(area);
        foreach (IntVec3 c in CellRect.FromLimits(CX0, CZ0, CX1, CZ1).EdgeCells) PlayerWall(c.x, c.z);
        IntVec3 cornerCell = new IntVec3(CX0, 0, CZ0);
        Thing corner = cornerCell.GetEdifice(map);
        Room yard = new IntVec3(CX0 + 5, 0, CZ0 + 5).GetRoom(map);
        pawns = Generate(low, 1500, out force);
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> all = squad.members.ToList();
            RaidMember basher = all.First(m => m.Role.defName == "HD_RaidRole_Scout");
            int slot = 0;
            foreach (RaidMember m in all)
                Place(m.pawn, m == basher ? new IntVec3(CX0 - 1, 0, CZ0) : new IntVec3(CX0 - 7 + slot % 6, 0, CZ0 - 8 + slot++ / 6));
            force.UpdateCommand(tick);
            basher.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, corner), JobCondition.InterruptForced);
            List<RaidMember> present = all.Where(m => m.pawn.Spawned).ToList();
            Check(corner != null && RaidStackUp.Barrier(cornerCell, map) == corner && RaidSquadBrain.BashedBarrier(present, low) == corner
                    && !squad.SelfAndDescendants.Any(u => u.InContact(tick)),
                "Step 18: one scout bashing the courtyard corner with the squad behind him is the squad at the wall");
            RaidSquadBrain.Review(squad, tick);
            StackUpState stack = squad.StackUp;
            Check(squad.HasActiveStackUp && stack.assault && stack.barrier != null && stack.barrier != corner && stack.barrier.Faction == Faction.OfPlayer
                    && stack.barrier.Position.InHorDistOf(cornerCell, RaidSquadBrain.PerimeterShiftRadius) && stack.interiorCell.GetRoom(map) == yard
                    && squad.lastDecision == "Assault: breach perimeter wall",
                $"Step 18: the corner has no through side, so the stack-up shifts to the wall at {stack.barrier?.Position} {stack.barrier?.Position.DistanceTo(cornerCell):0.0} cells away ({StackText(squad)}; {squad.lastDecision})");
        }
        finally { Discard(pawns); Clear(area); }

        // A hold focus boxed in by walls: HD_RaidHold waits in combat stance instead of giving no job (vanilla wander).
        IntVec3 boxed = new IntVec3(145, 0, 165);
        foreach (IntVec3 c in GenAdj.CellsAdjacent8Way(new TargetInfo(boxed, map))) PlayerWall(c.x, c.z);
        pawns = Generate(low, 1500, out force);
        try
        {
            RaidMember raider = force.roots.Single().members.First(m => m.Role.defName == "HD_RaidRole_Rifleman");
            Place(raider.pawn, new IntVec3(130, 0, 165));
            raider.pawn.mindState.duty = new PawnDuty(RaidDutyDefOf.HD_RaidHold, boxed, 2f);
            Job job = Give(new JobGiver_RaidHoldPosition(), raider.pawn);
            Check(!raider.pawn.CanReach(boxed, PathEndMode.OnCell, Verse.Danger.Deadly) && job != null && job.def == JobDefOf.Wait_Combat
                    && job.expiryInterval >= 60 && job.expiryInterval <= 90,
                $"Step 18: with its hold focus out of reach the raider waits in combat stance ({job?.def.defName} {job?.expiryInterval}t)");
        }
        finally { Discard(pawns); Clear(area); }
        Write("Step 18: trap damage is no hit, corner wall breach shift and hold without wander checked");
    }

    // Synchronous, east of the Step 17 lockout walls (x 130) and south through the courtyard: more fire in the
    // same fight halts nobody again, the capped flank, and one squad marching to one wall and stacking up there.
    private void CheckStep19(int tick)
    {
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        const int CX0 = 134, CZ0 = 172, CX1 = 151, CZ1 = 190, WallZ = CZ0;
        CellRect area = CellRect.FromLimits(CX0 - 2, 134, CX1 + 3, CZ1 + 2);

        // Ongoing contact: the first hit calls for a decision, more fire from the same shooter does not halt the maneuver.
        Clear(area);
        List<Pawn> pawns = Generate(low, 1500, out RaidForce force);
        Pawn enemy = null, other = null;
        try
        {
            RaidUnit squad = force.roots.Single();
            for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(138 + i % 4, 0, 140 + i / 4));
            force.UpdateCommand(tick);
            enemy = Shooter(new IntVec3(140, 0, 165));
            RaidMember hit = squad.members.First(m => m.Role.defName == "HD_RaidRole_Rifleman");
            RaidSquadBrain.OnCasualty(hit, DangerKind.Hit, enemy, 5f, tick);
            bool first = squad.decisionDueTick >= 0 && squad.threatCell == enemy.Position;
            RaidSquadBrain.Decide(squad, tick);
            // The leader's maneuver after the halt: a rifleman on his way to the flank.
            squad.lastDecisionTick = tick - 2 * RaidSquadBrain.ReviewIntervalTicks;
            RaidMember flanker = squad.members.First(m => m.Role.defName == "HD_RaidRole_Rifleman" && m != hit);
            IntVec3 flank = new IntVec3(148, 0, 150);
            RaidDuties.Order(flanker, RaidOrder.Move, flank, RaidSquadBrain.MoveRadius, tick);
            squad.RecordDecision("Maneuver1945: support+flank", tick);
            RaidSquadBrain.OnCasualty(hit, DangerKind.Hit, enemy, 5f, tick);
            Check(first && squad.decisionDueTick < 0 && flanker.order == RaidOrder.Move && flanker.orderFocus == flank,
                $"Step 19: the first hit schedules the contact decision ({first}); another hit from the same shooter during the fight schedules none (due {squad.decisionDueTick}) and the flanker keeps his Move ({flanker.order} {flanker.orderFocus})");
            // Control: fire from a shooter more than ThreatShiftDistance cells off the known threat is a new threat.
            other = Shooter(new IntVec3(CX1 + 2, 0, 140));
            RaidSquadBrain.OnCasualty(hit, DangerKind.Hit, other, 5f, tick);
            Check(squad.decisionDueTick >= 0 && squad.threatCell == other.Position,
                $"Step 19: fire from {other.Position.DistanceTo(enemy.Position):0} cells off the known threat calls for a new decision (due {squad.decisionDueTick})");

            // The squad's own flank stays near its start and its fire base.
            MapComponent_RaidTerrain terrain = MapComponent_RaidTerrain.For(map);
            IntVec3 from = new IntVec3(138, 0, 140), support = new IntVec3(139, 0, 142), threat = new IntVec3(150, 0, 162);
            IntVec3 capped = terrain.FindFlankPosition(from, threat, support, low, 1, RaidSquadBrain.FlankMaxFromOrigin, RaidSquadBrain.FlankMaxFromBase);
            if (!capped.IsValid) capped = terrain.FindFlankPosition(from, threat, support, low, -1, RaidSquadBrain.FlankMaxFromOrigin, RaidSquadBrain.FlankMaxFromBase);
            Check(capped.IsValid && capped.DistanceTo(from) <= RaidSquadBrain.FlankMaxFromOrigin && capped.DistanceTo(support) <= RaidSquadBrain.FlankMaxFromBase
                    && capped.DistanceTo(support) >= MapComponent_RaidTerrain.FlankMinFromSupport,
                $"Step 19: the capped flank {capped} lies {capped.DistanceTo(from):0.0} cells from the squad and {capped.DistanceTo(support):0.0} from its fire base");
        }
        finally
        {
            Discard(pawns);
            foreach (Pawn s in new[] { enemy, other })
                if (s != null) { Invulnerable.Remove(s); if (!s.Destroyed) s.Destroy(DestroyMode.Vanish); }
            Clear(area);
        }

        // A walled compound with no door, the squad 30 cells south under the Lord's colony assault, nobody shooting.
        foreach (IntVec3 c in CellRect.FromLimits(CX0, CZ0, CX1, CZ1).EdgeCells) PlayerWall(c.x, c.z);
        pawns = Generate(low, 1500, out force);
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> all = squad.members.ToList();
            RaidMember vanguard = all.First(m => m.Role.defName == "HD_RaidRole_Scout");
            for (int i = 0; i < all.Count; i++)
                Place(all[i].pawn, all[i] == vanguard ? new IntVec3(142, 0, 160) : new IntVec3(139 + i % 4, 0, 138 + i / 4));
            force.UpdateCommand(tick);
            force.Plan.objectiveCell = new IntVec3((CX0 + CX1) / 2, 0, (CZ0 + CZ1) / 2);
            LordMaker.MakeNewLord(low, new LordJob_AssaultColony(low, false, false, false, false, false), map, pawns);
            List<RaidMember> present = all.Where(m => m.pawn.Spawned).ToList();
            bool assaultLord = present[0].pawn.GetLord()?.CurLordToil is LordToil_AssaultColony;
            RaidSquadBrain.Review(squad, tick);
            IntVec3 barrierCell = squad.approachBarrier, target = squad.approachTarget, leg = squad.marchPoint;
            var marching = present.Where(m => m != vanguard).ToList();
            var foci = marching.Select(m => m.orderFocus).Distinct().ToList();
            Check(assaultLord && barrierCell.IsValid && barrierCell.z == WallZ && RaidStackUp.Barrier(barrierCell, map) != null
                    && target.IsValid && target.z < WallZ && target.InHorDistOf(barrierCell, RaidSquadBrain.ApproachStaging + 0.5f)
                    && squad.lastDecision == "Approach: cohesive march",
                $"Step 19: out of contact the squad picks one wall {barrierCell} of the walled compound and its staging cell {target} ({squad.lastDecision}; lord {assaultLord})");
            Check(marching.All(m => m.order == RaidOrder.Advance && m.marchOrder && m.orderRadius == RaidSquadBrain.MarchRadius) && foci.Count == 1 && foci[0] == leg
                    && leg.IsValid && leg.DistanceTo(target) < new IntVec3(140, 0, 139).DistanceTo(target) && leg.DistanceTo(new IntVec3(140, 0, 139)) <= RaidSquadBrain.MarchLeg + 5f,
                $"Step 19: the body of the squad advances together on one march leg {leg} toward it ({string.Join(",", marching.Select(m => m.order + "@" + m.orderFocus).Distinct())})");
            Check(vanguard.order == RaidOrder.Hold && vanguard.marchOrder && vanguard.orderFocus.InHorDistOf(new IntVec3(142, 0, 160), RaidSquadBrain.MarchWaitRadius),
                $"Step 19: the scout {vanguard.pawn.Position.DistanceTo(new IntVec3(140, 0, 139)):0} cells ahead waits in cover for the squad ({vanguard.order}@{vanguard.orderFocus})");
            // A second review keeps the same approach: no flip-flop to another wall.
            RaidSquadBrain.Review(squad, tick + 1);
            Check(squad.approachBarrier == barrierCell && squad.approachTarget == target && squad.marchPoint == leg,
                $"Step 19: the next review keeps the approach ({squad.approachBarrier} {squad.approachTarget} {squad.marchPoint})");

            // The squad reaches the staging cell: the whole squad stacks up on that one wall.
            int slot = 0;
            foreach (RaidMember m in all)
                Teleport(m.pawn, new IntVec3(137 + slot % 6, 0, WallZ - 5 - slot++ / 6));
            RaidSquadBrain.Review(squad, tick + 2);
            StackUpState stack = squad.StackUp;
            var supporters = present.Where(m => !stack.entryTeam.Contains(m) && m.order == RaidOrder.Support).ToList();
            Check(squad.HasActiveStackUp && stack.assault && stack.barrier != null && stack.barrier.Position.InHorDistOf(barrierCell, RaidSquadBrain.PerimeterShiftRadius)
                    && squad.lastDecision == "Approach: stack up on wall" && supporters.Count > 0 && supporters.All(m => m.orderFocus.InHorDistOf(barrierCell, 10f)),
                $"Step 19: at the staging cell the squad stacks up on that wall ({StackText(squad)}; {squad.lastDecision}; {supporters.Count} supporting)");
            // Contact ends the march: members still on it go back to the drill.
            squad.ReportContact(tick + 2);
            RaidMember straggler = present.First(m => !stack.entryTeam.Contains(m) && m.pawn != squad.leader);
            RaidDuties.Order(straggler, RaidOrder.Advance, leg, RaidSquadBrain.MarchRadius, tick + 2);
            straggler.marchOrder = true;
            squad.StackUp.Clear();
            RaidSquadBrain.Review(squad, tick + 3);
            Check(!straggler.marchOrder && straggler.order != RaidOrder.Advance,
                $"Step 19: once in contact no member keeps the march order ({straggler.order} march {straggler.marchOrder})");
        }
        finally { Discard(pawns); Clear(area); }
        Write("Step 19: no re-halt in an ongoing fight, capped flank, cohesive approach and stack-up on one wall checked");
    }

    // Step 20, in the Step 19 area: a walled compound whose only opening lies on the far side is broken into on the
    // squad's own side, and at that wall the squad stacks up instead of going back to the Lord; with the opening on its
    // own side the squad walks straight in. Each compound is built on one tick and reviewed on the next.
    private const int S20X0 = 134, S20Z0 = 172, S20X1 = 151, S20Z1 = 190, S20GapX = 142;
    private static readonly IntVec3 S20Objective = new IntVec3(S20GapX, 0, S20Z1 - 9);
    private static readonly CellRect S20Area = CellRect.FromLimits(S20X0 - 2, 134, S20X1 + 3, S20Z1 + 2);
    private List<Pawn> s20Pawns;
    private RaidForce s20Force;

    private static Faction S20Faction => Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));

    private void BuildStep20Compound(int tick, bool farOpening)
    {
        Clear(S20Area);
        int gapZ = farOpening ? S20Z1 : S20Z0;
        foreach (IntVec3 c in CellRect.FromLimits(S20X0, S20Z0, S20X1, S20Z1).EdgeCells)
            if (c.z != gapZ || c.x < S20GapX - 1 || c.x > S20GapX + 1) PlayerWall(c.x, c.z);
        Faction low = S20Faction;
        s20Pawns = Generate(low, 1500, out s20Force);
        List<RaidMember> all = s20Force.roots.Single().members.ToList();
        for (int i = 0; i < all.Count; i++) Place(all[i].pawn, new IntVec3(139 + i % 4, 0, 154 + i / 4));
        s20Force.UpdateCommand(tick);
        s20Force.Plan.objectiveCell = S20Objective;
        LordMaker.MakeNewLord(low, new LordJob_AssaultColony(low, false, false, false, false, false), map, s20Pawns);
    }

    // The walker's full path to the objective, for the check messages.
    private string S20Path(Pawn walker)
    {
        bool reach = walker.CanReach(S20Objective, PathEndMode.Touch, Verse.Danger.Deadly);
        HashSet<IntVec3> funnel = Danger.FunnelCells(S20Faction);
        int nodes = -1, crossings = 0;
        using (PawnPath path = map.pathFinder.FindPathNow(walker.Position, S20Objective, walker, null, PathEndMode.Touch))
            if (path != null && path.Found) { nodes = path.NodesReversed.Count; crossings = funnel == null ? 0 : path.NodesReversed.Count(funnel.Contains); }
        return $"walker {walker.Position} reach {reach}, path {nodes} nodes for {walker.Position.DistanceTo(S20Objective):0.0} cells, {crossings} funnel cells";
    }

    private void CheckStep20FarOpening(int tick)
    {
        try
        {
            RaidUnit squad = s20Force.roots.Single();
            List<RaidMember> all = squad.members.ToList();
            List<RaidMember> present = all.Where(m => m.pawn.Spawned).ToList();
            string path = S20Path(squad.leader ?? present[0].pawn);
            squad.ClearApproach();
            RaidSquadBrain.Review(squad, tick);
            IntVec3 barrierCell = squad.approachBarrier, target = squad.approachTarget;
            Check(barrierCell.IsValid && barrierCell.z == S20Z0 && RaidStackUp.Barrier(barrierCell, map) != null
                    && target.IsValid && target.z < S20Z0 && squad.lastDecision == "Approach: cohesive march",
                $"Step 20: with the only opening on the far side the squad picks the near wall {barrierCell} and its staging cell {target} ({squad.lastDecision}; {path})");

            // At the staging cell, the whole squad stacks up on that one wall; nobody goes back to the Lord.
            int slot = 0;
            foreach (RaidMember m in all)
                Teleport(m.pawn, new IntVec3(137 + slot % 6, 0, S20Z0 - 5 - slot++ / 6));
            RaidSquadBrain.Review(squad, tick + 1);
            StackUpState stack = squad.StackUp;
            var idle = present.Where(m => m.pawn != squad.leader && m.order == RaidOrder.None).ToList();
            Check(squad.HasActiveStackUp && stack.assault && stack.barrier != null && stack.barrier.Position.InHorDistOf(barrierCell, RaidSquadBrain.PerimeterShiftRadius)
                    && squad.lastDecision == "Approach: stack up on wall" && idle.Count == 0 && squad.approachIdleUntilTick < tick,
                $"Step 20: at the wall the squad stacks up on it without a release to the Lord ({StackText(squad)}; {squad.lastDecision}; {idle.Count} on the Lord's duty)");
        }
        finally { Discard(s20Pawns); Clear(S20Area); }
    }

    private void CheckStep20NearOpening(int tick)
    {
        try
        {
            RaidUnit squad = s20Force.roots.Single();
            string path = S20Path(squad.leader ?? squad.members.First(m => m.pawn.Spawned).pawn);
            squad.ClearApproach();
            RaidSquadBrain.Review(squad, tick);
            Check(!squad.approachBarrier.IsValid && squad.approachTarget == S20Objective && squad.lastDecision == "Approach: cohesive march",
                $"Step 20: with the opening on the squad's side it marches straight to the objective ({squad.approachBarrier} {squad.approachTarget}; {squad.lastDecision}; {path})");
        }
        finally { Discard(s20Pawns); Clear(S20Area); }
        Write("Step 20: breach on the squad's side of a compound open only on the far side, stack-up at the wall and the direct way in checked");
    }

    // ---- Step 21: no two pawns on one tile ----

    // Synchronous, in the cleared Step 20 area (east of the Step 17 lockout walls at x 130).
    private void CheckStep21(int tick)
    {
        Step21_SharedOrderSpreadsAcrossDistinctTiles(tick);
        Step21_SameTileHoldUnstacksDeterministically(tick);
        Step21_StackUpExecuteFansOutInsideRoom(tick);
        Write("Step 21: shared focus spread, same-tile unstacking and Execute fan-out checked");
    }

    // Four members sent to one Support or Advance focus each reserve their own cell, and standing there stop.
    private void Step21_SharedOrderSpreadsAcrossDistinctTiles(int tick)
    {
        Clear(S20Area);
        List<Pawn> pawns = Generate(S20Faction, 1500, out RaidForce force);
        try
        {
            List<RaidMember> all = force.roots.Single().members.ToList();
            for (int i = 0; i < all.Count; i++) Place(all[i].pawn, new IntVec3(136 + i % 6, 0, 136 + i / 6));
            force.UpdateCommand(tick);
            List<Pawn> four = all.Take(4).Select(m => m.pawn).ToList();
            var cases = new[]
            {
                (def: RaidDutyDefOf.HD_RaidSupport, giver: (ThinkNode_JobGiver)new JobGiver_RaidHoldPosition(), focus: new IntVec3(140, 0, 152), radius: 2f),
                (def: RaidDutyDefOf.HD_RaidAdvance, giver: (ThinkNode_JobGiver)new JobGiver_RaidGotoFocus(), focus: new IntVec3(146, 0, 160), radius: 3f),
                // Against a free-standing wall (z 170): the cells behind it are reachable only round its ends.
                (def: RaidDutyDefOf.HD_RaidSupport, giver: (ThinkNode_JobGiver)new JobGiver_RaidHoldPosition(), focus: new IntVec3(144, 0, 169), radius: 2f),
            };
            for (int x = 139; x <= 149; x++) Wall(x, 170);
            foreach (var c in cases)
            {
                var dests = new List<IntVec3>();
                foreach (Pawn p in four)
                {
                    p.mindState.duty = new PawnDuty(c.def, c.focus, c.radius);
                    Job job = Give(c.giver, p);
                    dests.Add(job != null && job.def == JobDefOf.Goto ? job.targetA.Cell : IntVec3.Invalid);
                }
                bool distinct = dests.All(d => d.IsValid) && dests.Distinct().Count() == four.Count
                    && dests.All(d => d.InHorDistOf(c.focus, RaidDuties.SpreadRadius(c.radius, 2f) + 0.01f) && d.Standable(map) && d.z < 170 == c.focus.z < 170);
                // Standing on the reserved cells, nobody shares a tile and nobody walks on.
                for (int i = 0; i < four.Count; i++) if (dests[i].IsValid) Teleport(four[i], dests[i]);
                int pairs = 0;
                for (int i = 0; i < four.Count; i++)
                    for (int j = i + 1; j < four.Count; j++)
                        if (four[i].Position == four[j].Position) pairs++;
                var again = four.Select(p => Give(new JobGiver_RaidHoldPosition(), p)).ToList();
                bool stopped = again.All(j => j != null && j.def == JobDefOf.Wait_Combat);
                Check(distinct && pairs == 0 && stopped,
                    $"Step 21: four members given one {c.def.defName} focus {c.focus} reserve {dests.Distinct().Count()} distinct cells ({string.Join(" ", dests)}), {pairs} pairs share a tile and they stop there ({string.Join(",", again.Select(j => j?.def.defName ?? "null"))})");
            }
        }
        finally { Discard(pawns); Clear(S20Area); }
    }

    // Two members on one cell under Hold: the higher thingIDNumber steps to a free cell next to it, the lower stays.
    private void Step21_SameTileHoldUnstacksDeterministically(int tick)
    {
        Clear(S20Area);
        List<Pawn> pawns = Generate(S20Faction, 1500, out RaidForce force);
        try
        {
            List<RaidMember> all = force.roots.Single().members.ToList();
            IntVec3 cell = new IntVec3(146, 0, 146);
            // The rest stand well away; the pair under test spawns on the same cell.
            for (int i = 2; i < all.Count; i++) Place(all[i].pawn, new IntVec3(136 + i % 6, 0, 136 + i / 6));
            Place(all[0].pawn, cell);
            Place(all[1].pawn, cell);
            force.UpdateCommand(tick);
            Pawn low = all[0].pawn.thingIDNumber < all[1].pawn.thingIDNumber ? all[0].pawn : all[1].pawn;
            Pawn high = low == all[0].pawn ? all[1].pawn : all[0].pawn;
            foreach (Pawn p in new[] { low, high }) p.mindState.duty = new PawnDuty(RaidDutyDefOf.HD_RaidHold, cell, 2f);
            bool shared = low.Position == cell && high.Position == cell && RaidDuties.HasOtherLivePawn(map, cell, low);
            // In a fight both stand in vanilla's long combat wait: the periodic nudge ends only the higher id's.
            Job lowWait = JobMaker.MakeJob(JobDefOf.Wait_Combat, 500, true), highWait = JobMaker.MakeJob(JobDefOf.Wait_Combat, 500, true);
            low.jobs.StartJob(lowWait, JobCondition.InterruptForced);
            high.jobs.StartJob(highWait, JobCondition.InterruptForced);
            bool waiting = low.CurJob == lowWait && high.CurJob == highWait;
            // Ended Jobs go back to JobMaker's pool and come out again as the next one: compare load ids.
            int lowWaitId = lowWait.loadID, highWaitId = highWait.loadID;
            string pairText = string.Join(" / ", new[] { low, high }.Select(p => $"{p.LabelShort}@{p.Position} {p.CurJobDef?.defName} {p.stances.curStance.GetType().Name} target {(p.stances.curStance as Stance_Busy)?.focusTarg} mental {p.InMentalState} downed {p.Downed} moving {p.pather.Moving} unstack {RaidDuties.ShouldUnstack(p)}"));
            RaidDuties.NudgeStacked(force);
            Check(waiting && low.CurJob?.loadID == lowWaitId && high.CurJob?.loadID != highWaitId,
                $"Step 21: the nudge ends the higher id's combat wait on the shared tile ({high.CurJobDef?.defName}) and keeps the lower's ({low.CurJobDef?.defName})"
                    + $" (waiting {waiting}, same job low {low.CurJob?.loadID == lowWaitId} high {high.CurJob?.loadID == highWaitId}, {pairText}; now low {low.stances.curStance.GetType().Name} high {high.stances.curStance.GetType().Name})");
            // Back to the bare pile for the think-node checks below.
            high.jobs.StopAll();
            Teleport(high, cell);
            // The unstack node runs before the fight and hold nodes; with nothing to do it gives way to them.
            Job Think(Pawn p) => Give(new JobGiver_RaidUnstack(), p) ?? Give(new JobGiver_RaidHoldPosition(), p);
            Job lowJob = Think(low), highJob = Think(high);
            IntVec3 to = highJob != null && highJob.def == JobDefOf.Goto ? highJob.targetA.Cell : IntVec3.Invalid;
            Check(shared && lowJob?.def == JobDefOf.Wait_Combat && to.IsValid && to != cell && to.InHorDistOf(cell, 1.5f) && !RaidDuties.HasOtherLivePawn(map, to, high),
                $"Step 21: on one tile under Hold the lower id #{low.thingIDNumber} stays ({lowJob?.def.defName}) and the higher #{high.thingIDNumber} steps to {to} ({highJob?.def.defName})");
            // Once apart, neither moves again: no ping-pong.
            if (to.IsValid) Teleport(high, to);
            Job lowAfter = Think(low), highAfter = Think(high);
            Check(low.Position != high.Position && lowAfter?.def == JobDefOf.Wait_Combat && highAfter?.def == JobDefOf.Wait_Combat,
                $"Step 21: once apart both hold their tiles ({low.Position} {lowAfter?.def.defName}, {high.Position} {highAfter?.def.defName})");
        }
        finally { Discard(pawns); Clear(S20Area); }
    }

    // A roofed 7x7 room (walls 140..148 x 176..184) with a south door at (144,176); the Marine entry team
    // stacks up on it and on Execute each member advances on his own cell inside.
    private void Step21_StackUpExecuteFansOutInsideRoom(int tick)
    {
        Clear(S20Area);
        IntVec3 door = new IntVec3(144, 0, 176);
        for (int x = 140; x <= 148; x++)
            for (int z = 176; z <= 184; z++)
            {
                var c = new IntVec3(x, 0, z);
                if (x != 140 && x != 148 && z != 176 && z != 184) { map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed); continue; }
                if (c == door) GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.WoodLog), c, map);
                else Wall(x, z);
            }
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single();
            for (int i = 0; i < pawns.Count; i++) Place(pawns[i], new IntVec3(138 + i % 6, 0, 162 + i / 6));
            force.UpdateCommand(tick);
            Room room = new IntVec3(144, 0, 180).GetRoom(map);
            var rooms = MapComponent_RaidRoomClear.For(map);
            IntVec3 interior = rooms.FindInteriorCell(room, door, map, Danger, high);
            List<RaidMember> team = squad.children[0].members.Where(m => m.pawn.Spawned).Take(RaidStackUp.MaxSlots).ToList();
            bool begun = RaidStackUp.TryBegin(squad, team, door, room, interior, map, Danger, tick, assault: true);
            StackUpState stack = squad.StackUp;
            var slotFoci = team.Select(m => m.orderFocus).ToList();
            Check(begun && team.Count >= 2 && stack.slots.Count >= team.Count && slotFoci.Distinct().Count() == team.Count
                    && team.All(m => m.order == RaidOrder.Advance && m.orderRadius == RaidStackUp.SlotHoldRadius),
                $"Step 21: each of the {team.Count} entry members gets his own wall-shoulder slot with a {RaidStackUp.SlotHoldRadius} hold radius ({StackText(squad)}; {OrdersText(team)})");

            // Prep done, nothing pending: the next step goes in.
            int t = tick + RaidStackUp.StackTickInterval;
            stack.stage = StackUpStage.Prep;
            stack.prepPeekDone = true;
            stack.stageStartTick = t - RaidStackUp.PrepTimeoutTicks;
            RaidStackUp.TickUnit(squad, map, t);
            var foci = team.Select(m => m.orderFocus).ToList();
            Check(stack.stage == StackUpStage.Execute && stack.fanCells.Count == team.Count && foci.Distinct().Count() == team.Count
                    && team.All(m => m.order == RaidOrder.Advance && FannedIn(stack, m)) && foci.Contains(interior)
                    && foci.All(c => c.GetRoom(map) == room && c.Standable(map) && c.GetDoor(map) == null),
                $"Step 21: on Execute the entry team advances on {foci.Distinct().Count()} distinct cells inside the room, not all on {interior} ({string.Join(" ", foci)}; {StackText(squad)})");
        }
        finally
        {
            Discard(pawns);
            Clear(S20Area);
        }
    }

    // ---- Step 22: sappers and breachers ----

    // Synchronous, in the cleared Step 20 area: digging (vanilla sappers' Mine) is not a fight and gives way to an order.
    private void Step22_MineIsInterruptibleByOrders(int tick)
    {
        Clear(S20Area);
        ThingDef rock = DefDatabase<ThingDef>.GetNamed("Granite");
        List<Pawn> pawns = Generate(S20Faction, 1500, out RaidForce force);
        try
        {
            List<RaidMember> all = force.roots.Single().members.ToList();
            for (int i = 0; i < all.Count; i++) Place(all[i].pawn, new IntVec3(136 + i % 6, 0, 136 + i / 6));
            force.UpdateCommand(tick);
            Thing rockA = GenSpawn.Spawn(ThingMaker.MakeThing(rock), new IntVec3(146, 0, 156), map);
            Thing rockB = GenSpawn.Spawn(ThingMaker.MakeThing(rock), new IntVec3(150, 0, 156), map);
            RaidMember holder = all.First(m => m.Role.defName == "HD_RaidRole_Rifleman" && !Wears(m.pawn));
            RaidMember mover = all.First(m => m.Role.defName == "HD_RaidRole_Scout" && !Wears(m.pawn));
            Job Dig(Thing target)
            {
                Job job = JobMaker.MakeJob(JobDefOf.Mine, target);
                job.ignoreDesignations = true;
                return job;
            }
            holder.pawn.jobs.StartJob(Dig(rockA), JobCondition.InterruptForced);
            mover.pawn.jobs.StartJob(Dig(rockB), JobCondition.InterruptForced);
            bool digging = holder.pawn.CurJobDef == JobDefOf.Mine && mover.pawn.CurJobDef == JobDefOf.Mine;
            int holdId = holder.pawn.CurJob?.loadID ?? -1, moveId = mover.pawn.CurJob?.loadID ?? -1;
            // On the way to the rock and right at it alike.
            bool walking = RaidDuties.IsMoveOrWait(holder.pawn, holder.pawn.CurJob) && RaidDuties.IsMoveOrWait(mover.pawn, mover.pawn.CurJob);
            Teleport(all[0].pawn, rockA.Position + IntVec3.South);
            bool atRock = RaidDuties.IsMoveOrWait(all[0].pawn, Dig(rockA));
            Check(digging && walking && atRock,
                $"Step 22: a raider's Mine on rock is a move job, walking ({walking}) and at the rock ({atRock}) ({holder.pawn.CurJobDef?.defName}, {mover.pawn.CurJobDef?.defName})");
            RaidDuties.Order(holder, RaidOrder.Hold, holder.pawn.Position, RaidSquadBrain.HoldRadius, tick);
            RaidDuties.Order(mover, RaidOrder.Move, new IntVec3(140, 0, 150), RaidSquadBrain.MoveRadius, tick);
            Check(holder.pawn.CurJob?.loadID != holdId && holder.pawn.CurJobDef != JobDefOf.Mine && holder.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold
                    && mover.pawn.CurJob?.loadID != moveId && mover.pawn.CurJobDef != JobDefOf.Mine,
                $"Step 22: Hold and Move replace the Mine on the tick they are given ({holder.pawn.CurJobDef?.defName}, {mover.pawn.CurJobDef?.defName})");
        }
        finally { Discard(pawns); Clear(S20Area); }
    }

    // The Step 20 compound closed on all sides, the 1945 squad 18 cells south under the Lord's sappers or breachers assault.
    // Built on one tick and reviewed on the next, as in Step 20.
    private void BuildStep22Compound(int tick, bool breachers)
    {
        Clear(S20Area);
        foreach (IntVec3 c in CellRect.FromLimits(S20X0, S20Z0, S20X1, S20Z1).EdgeCells) PlayerWall(c.x, c.z);
        Faction low = S20Faction;
        s20Pawns = Generate(low, 1500, out s20Force);
        List<RaidMember> all = s20Force.roots.Single().members.ToList();
        for (int i = 0; i < all.Count; i++) Place(all[i].pawn, new IntVec3(139 + i % 4, 0, 154 + i / 4));
        s20Force.UpdateCommand(tick);
        s20Force.Plan.objectiveCell = S20Objective;
        LordMaker.MakeNewLord(low, new LordJob_AssaultColony(low, false, false, !breachers, false, false, breachers, false), map, s20Pawns);
    }

    private void CheckStep22Approach(int tick, bool breachers, JobDef breachDef)
    {
        string kind = breachers ? "breaching" : "sappers";
        try
        {
            RaidUnit squad = s20Force.roots.Single();
            List<RaidMember> all = squad.members.ToList();
            List<RaidMember> present = all.Where(m => m.pawn.Spawned).ToList();
            LordToil toil = present[0].pawn.GetLord()?.CurLordToil;
            bool toilOk = breachers ? toil is LordToil_AssaultColonyBreaching : toil is LordToil_AssaultColonySappers;
            squad.ClearApproach();
            RaidSquadBrain.Review(squad, tick);
            IntVec3 barrierCell = squad.approachBarrier, target = squad.approachTarget;
            Check(toilOk && RaidSquadBrain.IsColonyAssaultToil(toil) && barrierCell.IsValid && barrierCell.z == S20Z0 && RaidStackUp.Barrier(barrierCell, map) != null
                    && target.IsValid && target.z < S20Z0 && squad.lastDecision == "Approach: cohesive march"
                    && present.All(m => m.pawn.CurJobDef != JobDefOf.Mine),
                $"Step 22: under the Lord's {kind} assault ({toil?.GetType().Name}) the squad marches on wall {barrierCell} via {target} instead of digging ({squad.lastDecision}; jobs {string.Join(",", present.Select(m => m.pawn.CurJobDef?.defName).Distinct())})");

            // At the staging cell, the squad stacks up on that wall.
            int slot = 0;
            foreach (RaidMember m in all)
                Teleport(m.pawn, new IntVec3(137 + slot % 6, 0, S20Z0 - 5 - slot++ / 6));
            RaidSquadBrain.Review(squad, tick + 1);
            StackUpState stack = squad.StackUp;
            Check(squad.HasActiveStackUp && stack.assault && stack.barrier != null && stack.barrier.Position.InHorDistOf(barrierCell, RaidSquadBrain.PerimeterShiftRadius)
                    && squad.lastDecision == "Approach: stack up on wall",
                $"Step 22: under the Lord's {kind} assault the squad stacks up on the wall ({StackText(squad)}; {squad.lastDecision})");
            if (!squad.HasActiveStackUp) return;

            // At the slots, Prep breaks the wall with a sledgehammer; nobody digs.
            List<RaidMember> team = stack.entryTeam.ToList();
            for (int i = 0; i < team.Count; i++) Teleport(team[i].pawn, stack.slots[i % stack.slots.Count]);
            int t = tick + 1 + RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            t += RaidStackUp.StackTickInterval;
            RaidStackUp.TickUnit(squad, map, t);
            RaidMember hammer = team.FirstOrDefault(m => m.pawn.CurJobDef == breachDef && m.pawn.CurJob.targetA.Thing == stack.barrier);
            Check(stack.stage == StackUpStage.Prep && hammer != null && Wears(hammer.pawn) && present.All(m => m.pawn.CurJobDef != JobDefOf.Mine),
                $"Step 22: in Prep under the {kind} assault {hammer?.Role.defName} takes {breachDef.defName} to the wall, nobody on Mine ({OrdersText(team)}; {StackText(squad)})");
        }
        finally { Discard(s20Pawns); Clear(S20Area); }
    }

    // ---- Step 23: stack geometry, full sight on the way to the wall, frag safety and no re-breach ----

    private void BeginStep23Overlay(int tick)
    {
        // The labels are drawn in a real GUI repaint pass, with only the mod setting on.
        BeginOverlayGuiCheck();
        step = 24; deadline = tick + 6000;
    }

    // A roofed room (walls 140..148 x 176..184) with a door at (144,176) entered northward, an interior partition at
    // z 180 from x 141 to 146 (a gap at x 147) and an exterior wall running south from the room at x 146 (z 172..175).
    private static readonly IntVec3 S23Door = new IntVec3(144, 0, 176), S23Interior = new IntVec3(144, 0, 178);

    private void BuildStep23Room(bool westWall)
    {
        Clear(S20Area);
        for (int x = 140; x <= 148; x++)
            for (int z = 176; z <= 184; z++)
            {
                var c = new IntVec3(x, 0, z);
                if (x != 140 && x != 148 && z != 176 && z != 184) { map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed); continue; }
                if (c == S23Door) GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, ThingDefOf.WoodLog), c, map);
                else Wall(x, z);
            }
        for (int x = 141; x <= 146; x++) Wall(x, 180);
        for (int z = 172; z <= 175; z++) Wall(146, z);
        if (westWall) for (int z = 172; z <= 175; z++) Wall(141, z);
    }

    // Synchronous: no stack slot behind the exterior wall beside the breach, the opening's diagonals clear while
    // there is room, still no slot behind a wall in the fallback pass, and no fan-out cell behind the partition.
    private void Step23_BreachSlotAndFanOutNeverCrossWalls(int tick)
    {
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        List<Pawn> pawns = null;
        try
        {
            BuildStep23Room(westWall: false);
            Room room = new IntVec3(144, 0, 182).GetRoom(map);
            IntVec3 dir = RaidStackUp.ResolveEntryDir(S23Door, room, map), front = S23Door - dir;
            IntVec3 from = new IntVec3(141, 0, 165);
            var slots = new List<IntVec3>();
            bool open = RaidStackUp.ComputeStackSlots(S23Door, dir, from, map, Danger, high, slots);
            bool sameSide = slots.All(c => c.x < 146 && GenSight.LineOfSight(front, c, map, true));
            bool clear = slots.All(c => !RaidStackUp.IsInExposureCone(c, S23Door, dir) && !GenSight.LineOfSight(S23Door + Times(dir, 2), c, map, true));
            Check(dir == IntVec3.North && open && slots.Count == RaidStackUp.MaxSlots && sameSide && clear,
                $"Step 23: with a wall beside the breach the {slots.Count} stack slots stay on its near side ({sameSide}) and leave the opening clear ({clear}) ({string.Join(" ", slots)})");

            // Hemmed in by walls on both sides: the fallback pass fills the team's slots, still never behind a wall.
            BuildStep23Room(westWall: true);
            bool fallback = RaidStackUp.ComputeStackSlots(S23Door, dir, from, map, Danger, high, slots);
            bool between = slots.All(c => c.x > 141 && c.x < 146 && GenSight.LineOfSight(front, c, map, true)
                && !RaidStackUp.IsInExposureCone(c, S23Door, dir, RaidStackUp.FallbackExposureConeCos));
            Check(fallback && slots.Count >= 2 && between,
                $"Step 23: between two walls the fallback slots stay between them ({string.Join(" ", slots)})");

            // Fan-out: four cells inside, none behind the partition (reachable round its end but out of sight).
            room = new IntVec3(144, 0, 182).GetRoom(map);
            pawns = Generate(high, 2000, out RaidForce force);
            for (int i = 0; i < pawns.Count; i++) Place(pawns[i], new IntVec3(136 + i % 6, 0, 140 + i / 6));
            force.UpdateCommand(tick);
            var state = new StackUpState { breachCell = S23Door, interiorCell = S23Interior, entryDir = dir, targetRoomId = room.ID };
            state.entryTeam.AddRange(force.AllMembers.Where(m => m.pawn.Spawned).Take(RaidStackUp.MaxSlots));
            var fan = new List<IntVec3>();
            RaidStackUp.ComputeInteriorFanOut(state, map, Danger, high, fan);
            bool behind = new IntVec3(144, 0, 182).GetRoom(map) == room && map.reachability.CanReach(S23Interior, new IntVec3(144, 0, 182), PathEndMode.OnCell,
                TraverseMode.NoPassClosedDoors, Verse.Danger.Deadly);
            Check(state.entryTeam.Count == RaidStackUp.MaxSlots && behind && fan.Count == state.entryTeam.Count && fan.Distinct().Count() == fan.Count
                    && fan.All(c => c.z < 181 && c.GetRoom(map) == room && GenSight.LineOfSight(S23Interior, c, map, true)),
                $"Step 23: the fan-out cells stay in sight of {S23Interior}, none behind the partition reachable round its end ({string.Join(" ", fan)})");
        }
        finally
        {
            if (pawns != null) Discard(pawns);
            Clear(S20Area);
        }
    }

    // Synchronous: the entry team goes to its slots on Advance (the duty that sees and fires 65 cells out), then holds there.
    private static float Acquire(DutyDef duty) => duty.thinkNode.subNodes.OfType<JobGiver_AIFightEnemies>()
        .Select(n => HarmonyLib.Traverse.Create(n).Field("targetAcquireRadius").GetValue<float>()).DefaultIfEmpty(0f).Max();

    private void Step23_FormingUsesAdvanceForFullSight(int tick)
    {
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        BuildStep23Room(westWall: false);
        List<Pawn> pawns = Generate(high, 2000, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single();
            for (int i = 0; i < pawns.Count; i++) Place(pawns[i], new IntVec3(138 + i % 6, 0, 160 + i / 6));
            force.UpdateCommand(tick);
            Room room = new IntVec3(144, 0, 182).GetRoom(map);
            List<RaidMember> team = squad.children[0].members.Where(m => m.pawn.Spawned).Take(RaidStackUp.MaxSlots).ToList();
            bool begun = RaidStackUp.TryBegin(squad, team, S23Door, room, S23Interior, map, Danger, tick, assault: true);
            StackUpState stack = squad.StackUp;
            Check(begun && stack.stage == StackUpStage.Forming && squad.lastDecision == "StackUp:Forming"
                    && team.All(m => m.order == RaidOrder.Advance && m.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidAdvance && stack.slots.Contains(m.orderFocus))
                    && Acquire(RaidDutyDefOf.HD_RaidAdvance) > Acquire(RaidDutyDefOf.HD_RaidMove)
                    && stack.slots.All(c => c.x < 146),
                $"Step 23: Forming sends the entry team to its slots on Advance (acquire {Acquire(RaidDutyDefOf.HD_RaidAdvance)}), not a blind Move ({Acquire(RaidDutyDefOf.HD_RaidMove)}) ({OrdersText(team)}; {StackText(squad)})");
            for (int i = 0; i < team.Count; i++) Teleport(team[i].pawn, stack.slots[i % stack.slots.Count]);
            RaidStackUp.TickUnit(squad, map, tick + RaidStackUp.StackTickInterval);
            Check(stack.stage == StackUpStage.Prep && team.All(m => m.order == RaidOrder.Hold),
                $"Step 23: at the slots the team switches to Hold ({OrdersText(team)}; {StackText(squad)})");
            stack.Clear();
        }
        finally { Discard(pawns); Clear(S20Area); }
    }

    // Synchronous: a 1945 squad 10-12 cells west of a rifleman in the open. A frag is refused (and a pending one cancelled)
    // while a friendly stands within 7.5 cells of the target or walks to a cell that near; a thrower nearer than that never throws.
    private void Step23_FragRespectsStrictFriendlySafeRadius(int tick)
    {
        Clear(S20Area);
        Pawn enemy = Shooter(new IntVec3(150, 0, 150));
        var giver = new JobGiver_RaidUseOrdnance();
        List<Pawn> pawns = Generate(S20Faction, 1500, out RaidForce force);
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> members = force.AllMembers.Where(m => m.pawn != null).ToList();
            for (int i = 0; i < members.Count; i++) { Place(members[i].pawn, new IntVec3(136 + i % 3, 0, 148 + i / 3)); Busy(members[i].pawn); }
            force.UpdateCommand(tick);
            foreach (RaidMember m in members.Take(3))
                if (RaidOrdnance.CarriedGrenade(m.pawn, OrdnanceKind.Frag) == null) GiveItem(m.pawn, "HD_Grenade_MKII");
            void See(int at) { squad.Situation.contacts.Clear(); squad.Situation.Observe(enemy.thingIDNumber, enemy.Position, ContactKind.Rifle, ContactSource.DirectSight, 30, at); }
            RaidMember Try(int at) { squad.lastFragOrderTick = -99999; See(at); return RaidOrdnance.TryAssignFrag(squad, members, map, at); }
            RaidMember friend = members.Last();
            IntVec3 home = friend.pawn.Position;

            // Standing 6 cells from the target: inside the new 7.5 radius, outside the old 4.5.
            Teleport(friend.pawn, enemy.Position + new IntVec3(-6, 0, 0));
            Busy(friend.pawn);
            Check(Try(tick) == null && RaidOrdnance.FriendlyNear(map, S20Faction, enemy.Position) && Pending(members, OrdnanceKind.Frag).Count == 0,
                $"Step 23: a friendly standing {friend.pawn.Position.DistanceTo(enemy.Position):0.0} cells from the target vetoes the frag");

            // Walking toward a cell 3 cells from the target, while still far from it.
            Teleport(friend.pawn, home);
            friend.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, enemy.Position + new IntVec3(-3, 0, 1)), JobCondition.InterruptForced);
            bool walking = friend.pawn.pather.Moving && !friend.pawn.Position.InHorDistOf(enemy.Position, RaidOrdnance.FragFriendlySafeRadius);
            Check(walking && Try(tick) == null && RaidOrdnance.FriendlyNear(map, S20Faction, enemy.Position),
                $"Step 23: a squadmate walking to {friend.pawn.pather.Destination.Cell} near the target vetoes the frag (moving {friend.pawn.pather.Moving})");

            // Nobody near: one carrier 7.5+ cells away is told to throw; the order is cancelled once the friendly walks in again.
            friend.pawn.pather.StopDead();
            Busy(friend.pawn);
            RaidMember thrower = Try(tick);
            Check(thrower != null && !thrower.pawn.Position.InHorDistOf(enemy.Position, RaidOrdnance.FragFriendlySafeRadius)
                    && RaidOrdnance.InThrowRange(thrower.pawn.Position, enemy.Position, OrdnanceKind.Frag),
                $"Step 23: with nobody near the target one carrier {thrower?.pawn.Position.DistanceTo(enemy.Position):0.0} cells away is told to throw");
            if (thrower != null)
            {
                RaidMember walker = members.First(m => m != thrower && m != friend);
                walker.pawn.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Goto, enemy.Position + new IntVec3(-2, 0, -1)), JobCondition.InterruptForced);
                Check(Give(giver, thrower.pawn) == null && thrower.pendingOrdnance == OrdnanceKind.None,
                    "Step 23: the ordnance node cancels the frag when a squadmate starts walking to the target");
                walker.pawn.pather.StopDead();
                Busy(walker.pawn);
            }

            // The thrower 6 cells from the target: a smoke may go there, a frag never.
            RaidMember near = members.First(m => m != friend && RaidOrdnance.CarriedGrenade(m.pawn, OrdnanceKind.Frag) != null);
            Teleport(near.pawn, enemy.Position + new IntVec3(-6, 0, 0));
            Busy(near.pawn);
            near.pendingOrdnance = OrdnanceKind.Frag;
            near.pendingOrdnanceTarget = enemy.Position;
            near.pendingOrdnanceExpireTick = GenTicks.TicksGame + 100;
            Check(RaidOrdnance.InThrowRange(near.pawn.Position, enemy.Position) && !RaidOrdnance.InThrowRange(near.pawn.Position, enemy.Position, OrdnanceKind.Frag)
                    && Give(giver, near.pawn) == null && near.pendingOrdnance == OrdnanceKind.None,
                "Step 23: a frag order for a thrower 6 cells from the target is dropped (smoke range 4-15, frag 7.5-15)");
        }
        finally
        {
            Discard(pawns);
            Invulnerable.Remove(enemy);
            if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish);
            Clear(S20Area);
        }
    }

    // The Step 20 compound closed on all sides, the 1945 squad 18 cells south under the Lord's plain colony assault.
    private void BuildStep23Compound(int tick)
    {
        Clear(S20Area);
        foreach (IntVec3 c in CellRect.FromLimits(S20X0, S20Z0, S20X1, S20Z1).EdgeCells) PlayerWall(c.x, c.z);
        Faction low = S20Faction;
        s20Pawns = Generate(low, 1500, out s20Force);
        List<RaidMember> all = s20Force.roots.Single().members.ToList();
        for (int i = 0; i < all.Count; i++) Place(all[i].pawn, new IntVec3(139 + i % 4, 0, 154 + i / 4));
        s20Force.UpdateCommand(tick);
        s20Force.Plan.objectiveCell = S20Objective;
        LordMaker.MakeNewLord(low, new LordJob_AssaultColony(low, false, false, false, false, false), map, s20Pawns);
    }

    private IntVec3 s23Hole = IntVec3.Invalid;

    // The squad stacks up on the compound's south wall; the wall falls and the pointman dies at once. The team still
    // goes through the hole (no abort), and the hole is remembered. Returns whether the scene got that far.
    private bool Step23_PostBreachCasualtyGoesThrough(int tick)
    {
        s23Hole = IntVec3.Invalid;
        RaidUnit squad = s20Force.roots.Single();
        List<RaidMember> all = squad.members.ToList();
        squad.ClearApproach();
        RaidSquadBrain.Review(squad, tick);
        IntVec3 barrierCell = squad.approachBarrier;
        int slot = 0;
        foreach (RaidMember m in all)
            Teleport(m.pawn, new IntVec3(137 + slot % 6, 0, S20Z0 - 5 - slot++ / 6));
        RaidSquadBrain.Review(squad, tick + 1);
        StackUpState stack = squad.StackUp;
        Check(barrierCell.IsValid && squad.HasActiveStackUp && stack.barrier != null && squad.lastDecision == "Approach: stack up on wall",
            $"Step 23: the squad stacks up on the compound's south wall ({StackText(squad)}; {squad.lastDecision})");
        if (!squad.HasActiveStackUp || stack.barrier == null) return false;
        List<RaidMember> team = stack.entryTeam.ToList();
        for (int i = 0; i < team.Count; i++) Teleport(team[i].pawn, stack.slots[i % stack.slots.Count]);
        int t = tick + 1 + RaidStackUp.StackTickInterval;
        RaidStackUp.TickUnit(squad, map, t);
        t += RaidStackUp.StackTickInterval;
        RaidStackUp.TickUnit(squad, map, t);
        Thing wall = stack.barrier;
        IntVec3 hole = wall.Position;
        bool prep = stack.stage == StackUpStage.Prep;

        // The wall falls and the pointman is killed at once; nobody is in contact.
        wall.Destroy(DestroyMode.KillFinalize);
        RaidMember casualty = team.First(m => m.pawn != squad.leader);
        casualty.pawn.Kill(null);
        // A death counts as contact; the lull is forced so the check covers the no-contact case.
        foreach (RaidUnit u in squad.SelfAndDescendants) u.lastContactTick = -99999;
        bool contact = squad.SelfAndDescendants.Any(u => u.InContact(t));
        t += RaidStackUp.StackTickInterval;
        RaidStackUp.TickUnit(squad, map, t);
        List<RaidMember> alive = team.Where(m => !m.pawn.Dead).ToList();
        Check(prep && !contact && squad.HasActiveStackUp && stack.stage == StackUpStage.Execute && stack.postBreachPrepDone
                && squad.lastBreachedCell == hole && squad.lastBreachedTick == t && alive.Count > 0 && alive.All(m => m.order == RaidOrder.Advance && FannedIn(stack, m)),
            $"Step 23: with the wall down and a team member dead the rest go through the hole together, no abort (prep {prep}, contact {contact}, post-breach {stack.postBreachPrepDone}, hole {squad.lastBreachedCell}/{hole} at {squad.lastBreachedTick}/{t}; {OrdersText(alive)}; {StackText(squad)})");
        // The surge ends; a dead man at the hole marks it a fatal funnel as in a real fight.
        RaidStackUp.TickUnit(squad, map, t + RaidStackUp.PerimeterExecuteTicks);
        Danger.Record(S20Faction, DangerKind.Death, hole, 902301, 10f, IntVec3.Invalid, t);
        Danger.Record(S20Faction, DangerKind.Hit, hole + IntVec3.North, 902302, 10f, IntVec3.Invalid, t);
        s23Hole = hole;
        return true;
    }

    // Reviewed on the next tick: the squad marches on through the hole, not onto the wall beside it.
    private void Step23_PostBreachCasualtyDoesNotReBreachWall(int tick)
    {
        try
        {
            RaidUnit squad = s20Force.roots.Single();
            IntVec3 hole = s23Hole;
            Pawn walker = squad.leader != null && squad.leader.Spawned ? squad.leader : squad.members.First(m => m.pawn.Spawned && !m.pawn.Dead).pawn;
            bool reach = walker.CanReach(S20Objective, PathEndMode.Touch, Verse.Danger.Deadly);
            RaidSquadBrain.Review(squad, tick);
            StackUpState stack = squad.StackUp;
            bool rebreach = squad.approachBarrier.IsValid && squad.approachBarrier.InHorDistOf(hole, RaidSquadBrain.BreachHoleRadius)
                || squad.HasActiveStackUp && stack.barrier != null && stack.barrier.Position.InHorDistOf(hole, RaidSquadBrain.BreachHoleRadius);
            Check(reach && hole.IsValid && RaidSquadBrain.OpenHole(squad, walker, map, tick) && !rebreach
                    && (squad.approachTarget == S20Objective || squad.approachTarget == hole) && squad.lastDecision == "Approach: cohesive march",
                $"Step 23: after the breach and a casualty the squad marches through the hole {hole} to {squad.approachTarget}, no wall beside it is broken ({squad.approachBarrier}; {StackText(squad)}; {S20Path(walker)})");
        }
        finally { DiscardWithCorpses(s20Pawns); Clear(S20Area); }
    }

    // ---- Step 25: no halt at the hole just broken ----

    // The building round the objective, closed on all sides, inside the closed compound.
    private static readonly CellRect S25Inner = CellRect.FromLimits(S20GapX - 4, S20Z0 + 6, S20GapX + 4, S20Z1 - 5);
    private IntVec3 s25Hole = IntVec3.Invalid;
    private RaidMember s25Last;

    // The squad breaks the compound's south wall and goes in. With one man still outside the entry goes on.
    // Returns whether the scene got that far.
    private bool Step25_EntryEndsOnceAllAreThrough(int tick)
    {
        RaidUnit squad = s20Force.roots.Single();
        squad.ClearApproach();
        RaidSquadBrain.Review(squad, tick);
        int slot = 0;
        foreach (RaidMember m in squad.members.ToList())
            Teleport(m.pawn, new IntVec3(137 + slot % 6, 0, S20Z0 - 5 - slot++ / 6));
        RaidSquadBrain.Review(squad, tick + 1);
        StackUpState stack = squad.StackUp;
        if (!squad.HasActiveStackUp || stack.barrier == null || stack.barrier.Position.z != S20Z0)
        {
            Check(false, $"Step 25: the squad stacks up on the compound's south wall ({StackText(squad)})");
            return false;
        }
        List<RaidMember> team = stack.entryTeam.ToList();
        for (int i = 0; i < team.Count; i++) Teleport(team[i].pawn, stack.slots[i % stack.slots.Count]);
        int t = tick + 1 + RaidStackUp.StackTickInterval;
        RaidStackUp.TickUnit(squad, map, t);
        t += RaidStackUp.StackTickInterval;
        RaidStackUp.TickUnit(squad, map, t);
        s25Hole = stack.barrier.Position;
        Step26_SupportGoesOutAndComesBack(squad, stack, ref t);
        stack.barrier.Destroy(DestroyMode.KillFinalize);
        t += RaidStackUp.StackTickInterval;
        RaidStackUp.TickUnit(squad, map, t);
        s25Last = team[team.Count - 1];
        foreach (RaidMember m in team)
            if (m != s25Last) Teleport(m.pawn, m.orderFocus);
        bool executing = stack.stage == StackUpStage.Execute;
        RaidStackUp.TickUnit(squad, map, t + RaidStackUp.StackTickInterval);
        Check(executing && squad.HasActiveStackUp && stack.stage == StackUpStage.Execute,
            $"Step 25: with one of {team.Count} still outside the entry through the wall goes on ({StackText(squad)})");
        return executing && squad.HasActiveStackUp;
    }

    // Step 26: while the wall still stands for long, part of the support goes out along the wall and to the rear; the
    // leader and the automatic weapon keep covering the breach; with the wall nearly down all are called back.
    private void Step26_SupportGoesOutAndComesBack(RaidUnit squad, StackUpState stack, ref int t)
    {
        List<RaidMember> support = squad.members.Where(m => !stack.entryTeam.Contains(m) && m.order == RaidOrder.Support).ToList();
        List<IntVec3> before = support.Select(m => m.orderFocus).ToList();
        stack.barrier.HitPoints = stack.barrier.MaxHitPoints;
        int left = RaidStackUp.BreachTicksLeft(stack);
        foreach (RaidUnit u in squad.SelfAndDescendants) u.lastContactTick = -99999;
        // Taken from the start, whatever the steps above already did.
        RaidSquadBrain.RecallSecurity(squad, stack, t);
        stack.securityStage = 0;
        before = support.Select(m => m.orderFocus).ToList();
        t += RaidStackUp.StackTickInterval;
        RaidStackUp.TickUnit(squad, map, t);
        var moved = support.Where((m, i) => m.orderFocus != before[i]).ToList();
        var stay = support.Where(m => m.pawn == squad.leader || m.Role.combatFunction == CombatFunction.AutomaticRifle).ToList();
        bool apart = moved.All(m => m.order == RaidOrder.Support && !m.orderFocus.InHorDistOf(s25Hole, RaidSquadBrain.SecurityLateralMin - 1));
        Check(left >= RaidSquadBrain.SecurityMinTicks && moved.Count >= 4 && moved.Select(m => m.orderFocus).Distinct().Count() >= 2 && apart
                && moved.GroupBy(m => m.orderFocus).All(g => g.Count() <= 2) && !stay.Any(moved.Contains),
            $"Step 26: with {left} ticks of hammering left {moved.Count} of {support.Count} supporters go out on security in pairs, the leader and the automatic rifle stay on the breach {s25Hole} ({OrdersText(support)})");
        stack.barrier.HitPoints = 60;
        t += RaidStackUp.StackTickInterval;
        RaidStackUp.TickUnit(squad, map, t);
        Check(support.Select(m => m.orderFocus).SequenceEqual(before) && stack.stage == StackUpStage.Prep,
            $"Step 26: with the wall nearly down they are called back to the support cell ({OrdersText(support)})");
    }

    // The last man is in: the entry ends on that step, and in the same step the squad takes on the wall of the
    // building behind the hole. Before, it was sent to the hole it stood on until the hole was forgotten.
    private void Step25_NextBarrierPickedAtOnce(int tick)
    {
        try
        {
            RaidUnit squad = s20Force.roots.Single();
            Pawn walker = squad.leader != null && squad.leader.Spawned ? squad.leader : squad.members.First(m => m.pawn.Spawned && !m.pawn.Dead).pawn;
            bool reach = walker.CanReach(S20Objective, PathEndMode.Touch, Verse.Danger.Deadly);
            Teleport(s25Last.pawn, s25Last.orderFocus);
            // The next stack-up step that is no regular review.
            int index = s20Force.Units.IndexOf(squad), t = tick;
            while ((t + s20Force.id * 37 + index * 61) % RaidStackUp.StackTickInterval != 0
                || (t + s20Force.id * 37 + index * 61) % RaidSquadBrain.ReviewIntervalTicks == 0) t++;
            bool open = RaidSquadBrain.OpenHole(squad, walker, map, t);
            RaidSquadBrain.Tick(s20Force, t);
            IntVec3 next = squad.HasActiveStackUp && squad.StackUp.barrier != null ? squad.StackUp.barrier.Position : squad.approachBarrier;
            List<RaidMember> idle = squad.members.Where(m => m.pawn.Spawned && !m.pawn.Dead
                && (m.order == RaidOrder.None || m.orderFocus == s25Hole)).ToList();
            Check(!reach && open && next.IsValid && S25Inner.EdgeCells.Contains(next) && squad.approachTarget != s25Hole && idle.Count == 0,
                $"Step 25: once all are through the hole {s25Hole} the squad takes on the inner wall {next} at once, nobody is left at the hole ({idle.Count} idle, objective in reach {reach}, hole open {open}, target {squad.approachTarget}; {StackText(squad)}; {OrdersText(squad.members)})");
            Step26_CutOffTeamIsFreed(squad, t + 1);
            Step26_WonContactEnds(squad, t + 200);
        }
        finally { Discard(s20Pawns); Clear(S20Area); }
    }

    // Step 26: the slots lie behind walls nobody can pass (a door shut again): the stack-up is given up long before its
    // timeout, and nobody of the team is left standing on a slot order.
    private void Step26_CutOffTeamIsFreed(RaidUnit squad, int t)
    {
        StackUpState stack = squad.StackUp;
        stack.Clear();
        IntVec3 slot = S25Inner.ContractedBy(1).Cells.First(c => c.Standable(map));
        List<RaidMember> team = squad.members.Where(m => m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed && !m.funnelHold && !m.breacherHold).Take(4).ToList();
        stack.stage = StackUpStage.Forming;
        stack.stageStartTick = t;
        stack.assault = true;
        stack.barrier = S25Inner.EdgeCells.Select(c => RaidStackUp.Barrier(c, map)).First(b => b != null);
        stack.breachCell = stack.barrier.Position;
        stack.slots.Add(slot);
        stack.entryTeam.AddRange(team);
        foreach (RaidMember m in team) RaidDuties.Order(m, RaidOrder.Advance, slot, 1f, t);
        bool reach = team.Any(m => m.pawn.CanReach(slot, PathEndMode.OnCell, Verse.Danger.Deadly));
        RaidStackUp.TickUnit(squad, map, t + RaidStackUp.StackTickInterval);
        bool waited = squad.HasActiveStackUp;
        RaidStackUp.TickUnit(squad, map, t + RaidStackUp.FormingReachTicks);
        Check(!reach && waited && !squad.HasActiveStackUp && squad.lastDecision == "StackUp:Abort(cut off)" && team.Count == 4 && team.All(m => m.order == RaidOrder.None),
            $"Step 26: with the slots out of reach the stack-up is given up after {RaidStackUp.FormingReachTicks} ticks and its men are free for the next order ({StackText(squad)}; {OrdersText(team)})");
    }

    // Step 26: the contact lasts while the enemy it was with lives, and ends once he is down and nobody else is in sight.
    private void Step26_WonContactEnds(RaidUnit squad, int t)
    {
        List<RaidMember> able = squad.members.Where(m => m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed).ToList();
        IntVec3 at = GenRadial.RadialCellsAround(able[0].pawn.Position, 6f, false)
            .First(c => c.InBounds(map) && c.Standable(map) && c.GetFirstPawn(map) == null && GenSight.LineOfSight(able[0].pawn.Position, c, map, true));
        Pawn enemy = Shooter(at);
        try
        {
            foreach (RaidUnit u in squad.SelfAndDescendants) { u.EndContact(); u.Situation.contacts.Clear(); }
            squad.ReportContact(t);
            squad.threatCell = at;
            squad.Situation.Observe(enemy.thingIDNumber, at, ContactKind.Automatic, ContactSource.DirectSight, 30, t);
            int quiet = t + RaidSquadBrain.WonQuietTicks;
            bool alive = RaidSquadBrain.EndWonContact(squad, able, map, quiet);
            Invulnerable.Remove(enemy);
            Down(enemy);
            bool early = RaidSquadBrain.EndWonContact(squad, able, map, quiet - 1);
            bool won = RaidSquadBrain.EndWonContact(squad, able, map, quiet);
            Check(!alive && !early && won && !squad.InContact(quiet),
                $"Step 26: the contact ends once its last known enemy is down and {RaidSquadBrain.WonQuietTicks} quiet ticks have passed (alive {alive}, early {early}, down {won})");
        }
        finally { Invulnerable.Remove(enemy); if (!enemy.Destroyed) enemy.Destroy(DestroyMode.Vanish); }
    }

    // With nothing broken yet, a closed building behind a perimeter open only on the far side is no reason to walk
    // round to it: the squad still breaks the perimeter on its own side.
    private void Step25_NearWallBeforeTheWalkRound(int tick)
    {
        try
        {
            RaidUnit squad = s20Force.roots.Single();
            Pawn walker = squad.leader ?? squad.members.First(m => m.pawn.Spawned).pawn;
            var inside = new IntVec3(S20GapX, 0, S20Z0 + 3);
            bool round = walker.CanReach(inside, PathEndMode.OnCell, Verse.Danger.Deadly);
            squad.ClearApproach();
            RaidSquadBrain.Review(squad, tick);
            Check(round && squad.approachBarrier.IsValid && squad.approachBarrier.z == S20Z0,
                $"Step 25: before any breach the squad takes the near perimeter wall, not the walk round to the inner building ({squad.approachBarrier}, target {squad.approachTarget}, way round {round}; {squad.lastDecision})");
        }
        finally { Discard(s20Pawns); Clear(S20Area); }
    }

    // ---- Step 24: Marine fireteams by role, the drone operator at his launch post ----

    private static Faction HighFaction => Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));

    // Synchronous, in the cleared Step 20 area: the operator launches at the south edge; his squad stands 10 cells north.
    // While the drone flies, another order and the squad moving 30+ cells off never move his post; once the drone is
    // down the post is released and the squad's march takes him with the headquarters.
    private void Step24_DroneOperatorHoldsPostWhileFlying(int tick)
    {
        Clear(S20Area);
        List<Pawn> pawns = Generate(HighFaction, 2000, out RaidForce force);
        FpvDrone flying = null;
        try
        {
            RaidUnit squad = force.roots.Single();
            List<RaidMember> all = squad.AllMembers.ToList();
            RaidMember op = all.First(m => m.Role.combatFunction == CombatFunction.DroneOperator);
            var launch = new IntVec3(136, 0, 138);
            for (int i = 0; i < all.Count; i++) Place(all[i].pawn, all[i] == op ? launch : new IntVec3(139 + i % 4, 0, 148 + i / 4));
            force.UpdateCommand(tick);
            SquadDroneState state = squad.Drones;
            flying = LaunchTestDrone(op.pawn);
            state.activeDrone = flying;
            state.launchPost = launch;
            state.lastLaunchTick = tick;
            RaidDuties.Order(op, RaidOrder.Hold, launch, RaidDrones.OperatorHoldRadius, tick);

            // Another order while he flies gives way to the launch post.
            RaidDuties.Order(op, RaidOrder.Support, new IntVec3(142, 0, 160), RaidSquadBrain.SupportRadius, tick + 1);
            RaidDrones.Run(squad, map, tick + 60);
            Check(flying != null && flying.Spawned && state.activeDrone == flying && RaidDrones.IsOperatorPost(op) && op.orderFocus == launch
                    && op.pawn.mindState.duty?.def == RaidDutyDefOf.HD_RaidHold,
                $"Step 24: with his drone in the air the operator given another order goes back to his launch post {launch} ({op.order}@{op.orderFocus})");

            // The squad moves on 30+ cells: the operator's post does not follow.
            foreach (RaidMember m in all)
                if (m != op) Teleport(m.pawn, m.pawn.Position + new IntVec3(0, 0, 32));
            int ordered = op.orderTick;
            RaidDrones.Run(squad, map, tick + 120);
            RaidDrones.Run(squad, map, tick + 180);
            float away = launch.DistanceTo(squad.leader?.Position ?? all.First(m => m != op).pawn.Position);
            Check(away > 30f && RaidDrones.IsOperatorPost(op) && op.orderFocus == launch && op.orderTick == ordered && op.pawn.Position.InHorDistOf(launch, RaidDrones.OperatorHoldRadius),
                $"Step 24: the squad {away:0} cells off, the operator still holds his launch post {launch} while the drone flies ({op.order}@{op.orderFocus}, ordered {op.orderTick})");

            // The drone is down: the post is released (inside the launch cooldown, so no new flight).
            flying.Destroy(DestroyMode.Vanish);
            RaidDrones.Run(squad, map, tick + 240);
            Check(state.activeDrone == null && !state.launchPost.IsValid && !RaidDrones.IsOperatorPost(op) && op.order == RaidOrder.None,
                $"Step 24: with the drone down the launch post is released ({op.order}@{op.orderFocus}; launch post {state.launchPost})");
        }
        finally
        {
            if (flying != null && !flying.Destroyed) flying.Destroy(DestroyMode.Vanish);
            Discard(pawns);
            Clear(S20Area);
        }
    }

    private List<Pawn> s24Pawns;
    private RaidForce s24Force;

    // The Step 20 compound closed on all sides, the Marine squad 30 cells south under the Lord's plain colony assault:
    // the headquarters on the rear row, each fireteam on its own row, the third nearest the compound.
    private void BuildStep24Compound(int tick)
    {
        Clear(S20Area);
        foreach (IntVec3 c in CellRect.FromLimits(S20X0, S20Z0, S20X1, S20Z1).EdgeCells) PlayerWall(c.x, c.z);
        Faction high = HighFaction;
        s24Pawns = Generate(high, 2000, out s24Force);
        RaidUnit squad = s24Force.roots.Single();
        for (int i = 0; i < squad.members.Count; i++) Place(squad.members[i].pawn, new IntVec3(139 + i, 0, 139));
        for (int t = 0; t < squad.children.Count; t++)
            for (int i = 0; i < squad.children[t].members.Count; i++) Place(squad.children[t].members[i].pawn, new IntVec3(139 + i, 0, 140 + t));
        s24Force.UpdateCommand(tick);
        s24Force.Plan.objectiveCell = S20Objective;
        LordMaker.MakeNewLord(high, new LordJob_AssaultColony(high, false, false, false, false, false), map, s24Pawns);
    }

    private void Step24_MarineFireteamsOperateByRole(int tick)
    {
        try
        {
            RaidUnit squad = s24Force.roots.Single();
            List<RaidMember> present = squad.AllMembers.Where(m => m.pawn.Spawned).ToList();
            squad.ClearApproach();
            RaidSquadBrain.Review(squad, tick);
            IntVec3 lead = squad.marchPoint, target = squad.approachTarget;
            List<RaidMember> Team(int t) => squad.children[t].members.Where(m => m.pawn.Spawned).ToList();
            // Rows from the rear: the third fireteam is nearest the compound and leads, the second takes overwatch, the first the flank.
            List<RaidMember> leadTeam = Team(2), overwatchTeam = Team(1), flankTeam = Team(0);
            List<RaidMember> hq = squad.members.Where(m => m.pawn.Spawned).ToList();
            IntVec3 overwatch = overwatchTeam[0].orderFocus, flank = flankTeam[0].orderFocus;
            float back = overwatch.DistanceTo(lead);
            // Lateral offset of the flank from the line of march (centre of the squad to its target).
            var from = new IntVec3(140, 0, 140);
            float mdx = target.x - from.x, mdz = target.z - from.z, mlen = (float)Math.Sqrt(mdx * mdx + mdz * mdz);
            float lateral = mlen < 1f ? 0f : ((flank.x - lead.x) * mdz - (flank.z - lead.z) * mdx) / mlen * (s24Force.Plan.flankSide < 0 ? -1 : 1);
            Check(squad.lastDecision == "Approach: fireteam march" && squad.approachBarrier.IsValid && lead.IsValid
                    && leadTeam.All(m => m.order == RaidOrder.Advance && m.orderFocus == lead && m.orderRadius == RaidSquadBrain.FireteamRadius && m.marchOrder),
                $"Step 24: the fireteam nearest the compound leads onto the march point {lead} toward {target} ({squad.lastDecision}; lead {OrdersText(leadTeam)})");
            Check(overwatchTeam.All(m => m.orderFocus == overwatch && m.marchOrder && (m.order == RaidOrder.Advance || m.order == RaidOrder.Support))
                    && overwatch != lead && back >= RaidSquadBrain.FireteamOverwatchBack - RaidSquadBrain.FireteamPointSearch - 1f
                    && back <= RaidSquadBrain.FireteamOverwatchBack + RaidSquadBrain.FireteamPointSearch + 1f && overwatch.DistanceTo(target) > lead.DistanceTo(target),
                $"Step 24: the second fireteam takes overwatch {overwatch}, {back:0.0} cells behind the lead ({OrdersText(overwatchTeam)})");
            Check(flankTeam.All(m => m.orderFocus == flank && m.order == RaidOrder.Advance && m.marchOrder) && flank != overwatch && flank != lead
                    && flank.InHorDistOf(lead, RaidSquadBrain.FireteamFlankMaxFromLead) && lateral >= 3f,
                $"Step 24: the third fireteam secures the flank {flank}, {lateral:0.0} cells out to the called side ({OrdersText(flankTeam)})");
            Check(hq.Count > 0 && hq.All(m => m.orderFocus == overwatch && m.order == overwatchTeam[0].order && m.marchOrder)
                    && hq.Any(m => m.Role.combatFunction == CombatFunction.DroneOperator),
                $"Step 24: the headquarters with the drone operator moves with the overwatch, not onto the lead's cell ({OrdersText(hq)})");

            // At the staging cell: the lead fireteam stacks up, the other two cover the breach from both sides with the headquarters.
            int slot = 0;
            foreach (RaidMember m in present)
                Teleport(m.pawn, new IntVec3(137 + slot % 6, 0, S20Z0 - 5 - slot++ / 6));
            RaidSquadBrain.Review(squad, tick + 1);
            StackUpState stack = squad.StackUp;
            List<RaidMember> entry = stack.entryTeam.ToList();
            Check(squad.HasActiveStackUp && squad.lastDecision == "Approach: stack up on wall" && entry.Count > 0
                    && entry.All(m => squad.children.Contains(m.unit) && m.unit == entry[0].unit) && entry.All(m => m.Role.combatFunction != CombatFunction.DroneOperator),
                $"Step 24: one fireteam (no drone operator) stacks up on the wall ({StackText(squad)}; {squad.lastDecision}; entry {string.Join(",", entry.Select(m => m.Role.defName))})");
            IntVec3 at = stack.barrier?.Position ?? squad.approachBarrier;
            // The wall runs east-west; the sides of the breach are west and east of it.
            int Side(RaidMember m) => Math.Sign(m.orderFocus.x - at.x);
            List<RaidMember> covering = present.Where(m => !entry.Contains(m) && m.order == RaidOrder.Support).ToList();
            var teamSides = squad.children.Where(t => t != entry[0].unit)
                .Select(t => t.members.Where(m => covering.Contains(m)).Select(Side).Distinct().ToList()).ToList();
            List<int> hqSides = hq.Where(covering.Contains).Select(Side).Distinct().ToList();
            Check(teamSides.Count == 2 && teamSides.All(s => s.Count == 1 && s[0] != 0) && teamSides[0][0] != teamSides[1][0]
                    && hqSides.Count == 1 && teamSides.Any(s => s[0] == hqSides[0])
                    && covering.All(m => m.orderFocus.InHorDistOf(at, 10f)),
                $"Step 24: the other two fireteams cover the breach from either side and the headquarters with the overwatch ({OrdersText(covering)}; breach {at})");
            stack.Clear();
        }
        finally { Discard(s24Pawns); Clear(S20Area); }
    }

    // The dead go with their corpses, so nothing is destroyed twice.
    private static void DiscardWithCorpses(List<Pawn> pawns)
    {
        foreach (Pawn p in pawns)
            if (p.Dead && p.Corpse != null && !p.Corpse.Destroyed) p.Corpse.Destroy(DestroyMode.Vanish);
        Discard(pawns.Where(p => !p.Dead));
    }

    // Step 25: the breacher interrupted on his way to a wall takes the sledgehammer to it again after the start guard.
    private void CheckStep17Lockout()
    {
        JobDef breachDef = DefDatabase<JobDef>.GetNamed(CompSledgehammerBreach.JobDefName);
        try
        {
            lockBreacher.jobs.StartJob(JobMaker.MakeJob(JobDefOf.AttackMelee, lockWall), JobCondition.InterruptForced);
            Check(lockBreacher.CurJobDef == breachDef && lockBreacher.CurJob.targetA.Thing == lockWall,
                $"Step 17: {GenTicks.TicksGame - lockDue + 35} ticks after his walk was interrupted the breacher takes {breachDef.defName} to the same wall again, not locked out for 900 ticks ({lockBreacher.CurJobDef?.defName})");
        }
        finally
        {
            Discard(lockPawns);
            foreach (Thing w in new[] { lockWall, lockOther }) if (w != null && !w.Destroyed) w.Destroy(DestroyMode.Vanish);
        }
    }

    private void AfterLoad()
    {
        RaidPlaybooks.EnableAutoMissionSelection = false;
        Reseed("after load");
        Check(TacticalEngineSelection.Kind == TacticalEngineKind.Doctrine && Registry != null, "Registry restored after load");
        // RimWorld's XML writer stores "\n" as "\r\n"; compare the text, not line endings.
        snapshot = snapshot.Replace("\r", "");
        string now = string.Join("\n", n1Ids.Select(Force).Where(f => f != null).Select(RaidForceDebug.Describe));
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
        // The downed squad leader may be back on his feet by now; the snapshot above already compares the state itself.
        bool led = squad.state == CommandState.Acting || squad.state == CommandState.Normal && squad.leader == Billet(squad, "HD_RaidRole_SquadLeader").pawn;
        Check(led && squad.children.All(c => c.parent == squad && c.force == force)
            && Registry.MemberOf(squad.leader)?.unit == squad, "Loaded tree links parents, force and the pawn index");
        CheckPlanAfterLoad();
        // N2R: contact and danger continue after the load.
        PatchOnce();
        foreach (Pawn p in new[] { shooter, roomShooter }) if (p != null) Invulnerable.Add(p);
        FixCorridorWalls();
        Check(shooter != null && shooter.Spawned && roomShooter != null && roomShooter.Spawned
            && Force(lowId) != null && Force(highId) != null && Force(corridorId) != null && outsideAtFunnel.Count > 0,
            "Contact squads, the corridor squad and the shooters survive the load");
        loadTick = GenTicks.TicksGame;
        step = 20; deadline = loadTick + 900;
        Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
    }

    private void Finish()
    {
        Write(Patch_Checks_Ordnance.Describe());
        Check(Patch_Checks_JobLoops.Count == 0, $"No job loops during the run ({Patch_Checks_JobLoops.Count} \"jobs in one tick\" errors since the patch was installed)");
        complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0); }
    private void Fail(Exception e) { complete = true; Write(Patch_Checks_Ordnance.Describe()); Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }
}

// Counts vanilla's job-loop error ("started 10 jobs in one tick"); the checks require none.
[HarmonyPatch(typeof(Log), nameof(Log.Error), typeof(string))]
public static class Patch_Checks_JobLoops
{
    public static int Count;
    public static void Prefix(string text) { if (text != null && text.Contains("jobs in one tick")) Count++; }
}

// Evidence of the live phase: every grenade Job the ordnance node issued, by tick, pawn and target.
[HarmonyPatch(typeof(JobGiver_RaidUseOrdnance), "TryGiveJob")]
public static class Patch_Checks_Ordnance
{
    public static readonly List<string> Issued = new List<string>();
    public static void Postfix(Pawn pawn, Job __result)
    {
        if (__result != null) Issued.Add($"{GenTicks.TicksGame}:{pawn.LabelShort}@{pawn.Position}->{__result.targetA.Cell} {__result.targetB.Thing?.def.defName}");
    }
    public static string Describe() => $"Ordnance node issued {Issued.Count} throw Job(s): " + string.Join("; ", Issued);
}

// Keeps the test shooters unhurt so contact lasts across save/load.
[HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
public static class Patch_Checks_Invulnerable
{
    public static void Postfix(Pawn __instance, ref bool absorbed)
    {
        if (Checks.Invulnerable.Contains(__instance)) absorbed = true;
    }
}

// The corridor scene's walls.
[HarmonyPatch(typeof(ThingWithComps), nameof(ThingWithComps.PreApplyDamage))]
public static class Patch_Checks_FixedWalls
{
    public static void Postfix(ThingWithComps __instance, ref bool absorbed)
    {
        if (Checks.FixedWalls.Contains(__instance)) absorbed = true;
    }
}

// World, map and scenes come from one seed (-hdRaidAISeed), so a failure can be run again.
[StaticConstructorOnStartup]
public static class CheckSeed
{
    public static readonly string Value = GenCommandLine.TryGetCommandLineArg("hdRaidAISeed", out string seed) ? seed : "raidai";

    static CheckSeed()
    {
        if (!GenCommandLine.TryGetCommandLineArg("hdRaidAIChecks", out _)) return;
        var harmony = new Harmony("helodrace.tests.raidai.seed");
        var enter = new HarmonyMethod(typeof(CheckSeed), nameof(Enter));
        var leave = new HarmonyMethod(typeof(CheckSeed), nameof(Leave));
        harmony.Patch(AccessTools.Method(typeof(Root_Play), nameof(Root_Play.SetupForQuickTestPlay)), prefix: enter, finalizer: leave);
        harmony.Patch(AccessTools.Method(typeof(MapGenerator), nameof(MapGenerator.GenerateMap)), prefix: enter, finalizer: leave);
        harmony.Patch(AccessTools.Method(typeof(RimWorld.Planet.WorldGenerator), nameof(RimWorld.Planet.WorldGenerator.GenerateWorld)),
            prefix: new HarmonyMethod(typeof(CheckSeed), nameof(World)));
    }

    private static void Enter() => Rand.PushState(GenText.StableStringHash(Value));
    private static Exception Leave(Exception __exception) { Rand.PopState(); return __exception; }
    private static void World(ref string seedString) => seedString = Value;
}
