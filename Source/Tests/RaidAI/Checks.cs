using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Helodrace;
using Helodrace.ModernWar;
using Helodrace.RaidAI;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Tests.RaidAI;

// Actual-game audit of the doctrine raid AI on RimWorld 1.7.
// N1: complete-unit generation, billet gear, command succession and save/load.
// N2: soldier brain and contact drill: squads fired on take cover and return fire,
// members out of contact follow the Lord duty, save/load mid-contact leaves no stuck pawn.
public sealed class Checks : GameComponent
{
    private bool started, complete, load;
    private int phase, step, deadline, contactTick, loadTick, lowContactId, highContactId;
    private string output, snapshot;
    private Map map;
    private RaidForce lowSquad, highSquad, lowPlatoon;
    private Pawn expected, shooter;
    private List<int> n1Ids = new List<int>();
    // Grenadiers whose underbarrel launcher starts empty, and those seen loaded since.
    private readonly List<Pawn> reloadWatch = new List<Pawn>();
    private readonly HashSet<Pawn> reloaded = new HashSet<Pawn>();

    // The test shooter takes no damage, so the contact lasts across save/load.
    internal static Pawn Invulnerable;
    private static bool patched;

    public Checks(Game game) { }

    public override void ExposeData()
    {
        Scribe_Values.Look(ref phase, "raidAIChecksPhase");
        Scribe_Values.Look(ref snapshot, "raidAIChecksSnapshot");
        Scribe_Collections.Look(ref n1Ids, "raidAIChecksN1", LookMode.Value);
        Scribe_Values.Look(ref lowContactId, "raidAIChecksLowContact");
        Scribe_Values.Look(ref highContactId, "raidAIChecksHighContact");
        Scribe_References.Look(ref shooter, "raidAIChecksShooter");
        n1Ids ??= new List<int>();
    }

    private static void PatchOnce()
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
        File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 doctrine raid AI audit (N1, N2)\n");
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
        if (tick > deadline) throw new InvalidOperationException($"Step {step} timed out:\n" + string.Join("\n", Registry.Forces.Select(RaidForceDebug.Describe))
            + "\n" + string.Join("\n", Registry.Forces.Select(RaidForceDebug.DescribeBrains)));
        if (step >= 10) { AdvanceBrain(tick); return; }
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
                SetupBrain();
                return;
        }
    }

    // ---- N2: soldier brain and contact drill ----

    private const int ArenaShooterX = 30, CoverX = 48, LowZ = 48, HighZ = 72;
    private RaidForce Force(int id) => Registry.Forces.FirstOrDefault(f => f.id == id);
    private static IEnumerable<RaidMember> Alive(RaidForce force) =>
        force.AllMembers.Where(m => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && !m.pawn.Downed);
    private static bool InCover(Pawn p, IntVec3 from) => CoverUtility.CalculateOverallBlockChance(p.Position, from, p.Map) >= 0.3f;
    private bool ReturnedFire(Pawn p) => p.mindState.lastAttackTargetTick >= contactTick && p.mindState.lastAttackedTarget.Thing == shooter;

    private void Clear(CellRect rect)
    {
        foreach (IntVec3 c in rect)
        {
            if (!c.InBounds(map)) continue;
            foreach (Thing t in c.GetThingList(map).ToList())
                if (!(t is Pawn) && !t.Destroyed && t.def.destroyable) t.Destroy(DestroyMode.Vanish);
            if (!c.Standable(map) || c.GetTerrain(map).IsWater) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
            map.roofGrid.SetRoof(c, null);
        }
    }

    private List<Pawn> SpawnContactSquad(Faction faction, float points, int z, out RaidForce force)
    {
        List<Pawn> pawns = Generate(faction, points, out force);
        // Two ranks three to four cells behind a sandbag line, facing the shooter's side.
        for (int i = 0; i < pawns.Count; i++)
        {
            Body(pawns[i]);
            GenSpawn.Spawn(pawns[i], new IntVec3(51 + i % 2, 0, z - 3 + i / 2), map);
        }
        ThingDef sandbags = ThingDefOf.Sandbags;
        for (int dz = -8; dz <= 8; dz++)
            GenSpawn.Spawn(ThingMaker.MakeThing(sandbags, GenStuff.DefaultStuffFor(sandbags)), new IntVec3(CoverX, 0, z + dz), map);
        LordMaker.MakeNewLord(faction, new LordJob_DefendPoint(new IntVec3(52, 0, z), 3f, null, false, false), map, pawns);
        return pawns;
    }

    private void SetupBrain()
    {
        PatchOnce();
        // The soldier brain is the Humanlike tree's one node above the Lord's high-priority duty.
        List<ThinkNode> root = DefDatabase<ThinkTreeDef>.GetNamed("Humanlike").thinkRoot.subNodes;
        int node = root.FindIndex(n => n is JobGiver_DoctrineSoldier);
        int lord = root.FindIndex(n => n is ThinkNode_JoinVoluntarilyJoinableLord);
        Check(node >= 0 && node + 1 == lord && root.Count(n => n is JobGiver_DoctrineSoldier) == 1,
            $"One soldier brain node sits right above the Lord duty in the Humanlike tree (node={node} lord={lord})");
        Check(root.FindIndex(n => n is ThinkNode_QueuedJob) < node && root.FindIndex(n => n is ThinkNode_Subtree s && Traverse.Create(s).Field("treeDef").GetValue<ThinkTreeDef>()?.defName == "MentalStateCritical") < node,
            "Mental states and queued (player-forced) jobs stay above the soldier brain");

        Clear(CellRect.FromLimits(ArenaShooterX - 5, LowZ - 15, 60, HighZ + 15));
        Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilLowFaction"));
        Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed("HD_HelodCivilHighFaction"));
        SpawnContactSquad(low, 1500, LowZ, out RaidForce lowForce);
        SpawnContactSquad(high, 2000, HighZ, out RaidForce highForce);
        lowContactId = lowForce.id; highContactId = highForce.id;
        foreach (RaidMember m in Alive(highForce))
        {
            CompModularUnderbarrelLauncher launcher = ModularUnderbarrelLauncherUtility.Installed(m.pawn.equipment?.Primary);
            if (launcher != null && !launcher.Loaded && launcher.HasAmmo(m.pawn)) reloadWatch.Add(m.pawn);
        }
        Write($"N2 contact squads: 1945 force #{lowContactId}, modern force #{highContactId}");
        step = 10; deadline = GenTicks.TicksGame + 400; contactTick = GenTicks.TicksGame + 150;
    }

    private void AdvanceBrain(int tick)
    {
        RaidForce lowForce = Force(lowContactId), highForce = Force(highContactId);
        switch (step)
        {
            case 10:
            {
                // Empty underbarrel launchers are reloaded through the brain's own Job node.
                foreach (Pawn p in reloadWatch)
                    if (ModularUnderbarrelLauncherUtility.Installed(p.equipment?.Primary)?.Loaded == true) reloaded.Add(p);
                // Out of contact the brain gives nothing and the Lord's duty runs.
                if (tick < contactTick) return;
                Check(reloadWatch.Count > 0 && reloaded.Count == reloadWatch.Count,
                    $"Modern grenadiers' empty underbarrel launchers are reloaded through the soldier brain ({reloaded.Count}/{reloadWatch.Count})");
                foreach (RaidForce force in new[] { lowForce, highForce })
                {
                    var members = Alive(force).ToList();
                    Check(members.Count == 12 && members.All(m => m.HasBrain && m.Brain.LastDecisionTick > 0
                            && m.Brain.Current.kind == SoldierActionKind.FollowDuty && !SoldierBrainDriver.FromBrain(m.pawn.CurJob)
                            && m.pawn.mindState.duty != null && m.pawn.CurJob != null)
                        && force.AllUnits.All(u => u.contactState == UnitContactState.None),
                        $"{force.doctrine.defName}: out of contact, all 12 brains choose the Lord duty and run its jobs");
                }
                // A player rifleman 21 cells west opens fire on both squads.
                shooter = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, mustBeCapableOfViolence: true));
                Body(shooter);
                shooter.equipment.DestroyAllEquipment();
                shooter.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Gun_AssaultRifle")));
                GenSpawn.Spawn(shooter, new IntVec3(ArenaShooterX, 0, (LowZ + HighZ) / 2), map);
                shooter.drafter.Drafted = true;
                Invulnerable = shooter;
                contactTick = tick;
                // One hit on each squad so the fired-on event path runs whatever the shooter's aim does.
                foreach (RaidForce force in new[] { lowForce, highForce })
                    Alive(force).First(m => m.Role.defName == "HD_RaidRole_Rifleman" || m.Role.defName == "HD_RaidRole_AutomaticRifleman")
                        .pawn.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 1f, 0f, -1f, shooter));
                step = 11; deadline = tick + 1500; return;
            }
            case 11:
            {
                // Contact drill: cover first, then return fire from there.
                foreach (RaidForce force in new[] { lowForce, highForce })
                {
                    var members = Alive(force).ToList();
                    if (members.Count(m => InCover(m.pawn, shooter.Position)) < Math.Min(6, members.Count / 2)
                        || members.Count(m => ReturnedFire(m.pawn)) < 4) return;
                }
                foreach (RaidForce force in new[] { lowForce, highForce })
                {
                    var members = Alive(force).ToList();
                    int cover = members.Count(m => InCover(m.pawn, shooter.Position)), fired = members.Count(m => ReturnedFire(m.pawn));
                    int brainJobs = members.Count(m => SoldierBrainDriver.FromBrain(m.pawn.CurJob));
                    Check(brainJobs >= members.Count - 2 && members.All(m => m.Brain.Current.kind != SoldierActionKind.FollowDuty),
                        $"{force.doctrine.defName}: in contact the soldier brain supplies the jobs ({brainJobs}/{members.Count})");
                    Check(cover >= 6 && fired >= 4, $"{force.doctrine.defName}: fired-on squad takes cover ({cover}/{members.Count}) and returns fire ({fired}/{members.Count}) by tick +{tick - contactTick}");
                }
                Check(lowForce.roots[0].contactState == UnitContactState.AwaitingOrders,
                    "1945 squad holds after the first reaction, awaiting the squad leader's orders");
                var teams = highForce.roots[0].children;
                Check(teams.Any(t => t.contactState == UnitContactState.LeaderDecides)
                    && highForce.AllUnits.All(u => u.contactState != UnitContactState.AwaitingOrders),
                    "Modern fireteams in contact hand the next move to their team leaders: " + string.Join(",", teams.Select(t => t.contactState)));
                Write(RaidForceDebug.DescribeBrains(lowForce) + RaidForceDebug.DescribeBrains(highForce));
                // Save mid-contact.
                snapshot = string.Join("\n", n1Ids.Select(Force).Where(f => f != null).Select(RaidForceDebug.Describe));
                Write("Snapshot before save:\n" + snapshot);
                phase = 1; GameDataSaveLoader.SaveGame("HelodRaidAIChecks");
                load = true; complete = true; return;
            }
            case 20:
            {
                if (tick < loadTick + 300) return;
                foreach (RaidForce force in new[] { lowForce, highForce })
                {
                    var members = Alive(force).ToList();
                    // A continued Wait_Combat keeps its pre-load start tick in vanilla, so "stuck"
                    // means a job that disagrees with the rebuilt brain's latest decision.
                    var stale = members.Where(m => m.pawn.CurJob == null || !m.HasBrain || m.Brain.LastDecisionTick < loadTick
                        || SoldierBrainDriver.CanCommand(m.pawn) && (m.Brain.Current.kind == SoldierActionKind.FollowDuty
                            ? SoldierBrainDriver.FromBrain(m.pawn.CurJob)
                            : !SoldierBrainDriver.FromBrain(m.pawn.CurJob) || !m.Brain.JobMatches(m.pawn.CurJob)))
                        .Select(m => $"{m.pawn.LabelShort}({m.Brain.Current}/{m.pawn.CurJobDef?.defName})").ToList();
                    Check(members.Count > 0 && stale.Count == 0, $"{force.doctrine.defName}: after load every member has a rebuilt brain and runs the job it chose; stuck: " + string.Join(",", stale));
                    int fired = members.Count(m => m.pawn.mindState.lastAttackTargetTick >= loadTick);
                    Check(fired >= 3, $"{force.doctrine.defName}: members fire again after the load ({fired}/{members.Count})");
                    Check(force.AllUnits.Any(u => u.InContact(tick)) && members.Count(m => m.Brain.Contacts.Count > 0) >= members.Count / 2,
                        $"{force.doctrine.defName}: the contact is rebuilt from sight after load");
                }
                Write(RaidForceDebug.DescribeBrains(lowForce) + RaidForceDebug.DescribeBrains(highForce));
                // The enemy leaves; once the contact is forgotten the Lord's duty takes over again.
                Invulnerable = null;
                shooter.Destroy(DestroyMode.Vanish);
                contactTick = tick;
                step = 21; deadline = tick + SoldierBrain.ContactMemoryTicks + 900; return;
            }
            case 21:
            {
                foreach (RaidForce force in new[] { lowForce, highForce })
                    if (force.AllUnits.Any(u => u.contactState != UnitContactState.None)
                        || Alive(force).Any(m => m.Brain.Current.kind != SoldierActionKind.FollowDuty || SoldierBrainDriver.FromBrain(m.pawn.CurJob)))
                        return;
                foreach (RaidForce force in new[] { lowForce, highForce })
                    Check(Alive(force).All(m => m.pawn.mindState.duty != null && m.pawn.CurJob != null),
                        $"{force.doctrine.defName}: after the contact is forgotten (tick +{tick - contactTick}) every member is back on the Lord duty");
                Finish();
                return;
            }
        }
    }

    private void AfterLoad()
    {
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
        Check(squad.state == CommandState.Acting && squad.children.All(c => c.parent == squad && c.force == force)
            && Registry.MemberOf(squad.leader)?.unit == squad, "Loaded tree links parents, force and the pawn index");

        // N2: the contact goes on after the load; brains are not saved and must rebuild.
        PatchOnce();
        Invulnerable = shooter;
        Check(shooter != null && shooter.Spawned && Force(lowContactId) != null && Force(highContactId) != null
            && Force(lowContactId).roots[0].contactState == UnitContactState.AwaitingOrders,
            "Contact squads, the shooter and the 1945 squad's drill state survive the load");
        loadTick = GenTicks.TicksGame;
        step = 20; deadline = loadTick + 900;
        Find.TickManager.CurTimeSpeed = TimeSpeed.Ultrafast;
    }

    private void Finish() { complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0); }
    private void Fail(Exception e) { complete = true; Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }
}

// Keeps the N2 test shooter unhurt so the contact lasts across save/load.
[HarmonyPatch(typeof(Pawn), nameof(Pawn.PreApplyDamage))]
public static class Patch_Checks_Invulnerable
{
    public static void Postfix(Pawn __instance, ref bool absorbed)
    {
        if (__instance == Checks.Invulnerable) absorbed = true;
    }
}
