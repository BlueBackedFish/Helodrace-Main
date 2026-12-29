using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Helodrace.Economy;
using Helodrace.Questlines;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Tests.Questlines;

// Actual 1.7 check, run in Korean, of the Overseas Settlement Incentive Program and the Whitmore field trials: texts,
// each program step through the system it teaches, each trial's issue, counting, exclusions and reward, and a save and
// reload in the middle of both lines. Each check is recorded and the run goes on after a failure.
public sealed class Checks : GameComponent
{
    const string Save = "QuestlineChecks";
    // Static, so that it survives loading the save.
    static int phase, failures;
    bool started; string output;
    public Checks(Game game) { }
    void Write(string line) => File.AppendAllText(Path.Combine(output, "checks.txt"), line + "\n");
    bool Check(bool ok, string message) { Write((ok ? "PASS: " : "FAIL: ") + message); if (!ok) failures++; return ok; }
    static bool HasHangul(string text) => text != null && text.Any(c => c >= '가' && c <= '힣');
    static T Def<T>(string name) where T : Def => DefDatabase<T>.GetNamed(name);
    static ThingDef Thing(string name) => Def<ThingDef>(name);

    public override void GameComponentUpdate()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdQuestlines", out output)) return;
        if (Find.TickManager.TicksGame < 5) return;
        started = true;
        Directory.CreateDirectory(output);
        if (phase == 0) File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual 1.7 questline checks\n");
        bool reload = false;
        try
        {
            Find.TickManager.Pause();
            if (phase == 0) Level();
            // -hdQuestlinesOnly=projectiles runs the fired-round part alone, =force the debug completion.
            if (GenCommandLine.TryGetCommandLineArg("hdQuestlinesOnly", out string only)) { if (only == "force") Forced(); else RealProjectiles(); }
            else if (phase++ == 0) { StartingSite(); Starters(); Backstories(); Observer(); First(); LeaveVisitors(); reload = true; }
            else Second();
        }
        catch (Exception e) { failures++; Write("FAIL: aborted: " + e); Log.Error(e.ToString()); }
        if (reload)
        {
            GameDataSaveLoader.SaveGame(Save);
            GameDataSaveLoader.LoadGame(Save);
            return;
        }
        Write("FAILURES: " + failures);
        Write("COMPLETE");
        Waylith.EngineApplication.Instance.Quit(0);
    }

    static GameComponent_FrontierProgram Program => GameComponent_FrontierProgram.Current;
    static GameComponent_CompanyRelations Relations => GameComponent_CompanyRelations.Current;
    static Map Home => Find.Maps.First(m => m.IsPlayerHome);

    void First()
    {
        Check(LanguageDatabase.activeLanguage.folderName.StartsWith("Korean"), "Running in " + LanguageDatabase.activeLanguage.folderName);
        Texts();
        ProgramToFireMission();
        Trials(1, 6);
        // Left open across the reload: two of the five M67 targets, one of them through harm that adds up.
        Quest m67 = Accept("Pt6");
        for (int i = 0; i < 2; i++) Hurt(Enemy(), "HD_Grenade_M67_Item");
        Pawn partial = Enemy(); partialId = partial.thingIDNumber;
        Hurt(partial, "HD_Grenade_M67_Item", 0.3f);
        Check(Done(m67) == "2", "Two seriously harmed targets count before the save, a lightly harmed one does not (" + Done(m67) + ")");
    }
    static int partialId;

    /// <summary>Goods that wait and a collector on the way, for the reload.</summary>
    void LeaveVisitors()
    {
        foreach (Pawn p in Home.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList()) if (p.thingIDNumber != partialId) p.Destroy();
        Thing chew = ThingMaker.MakeThing(Thing("HD_PlainDogChew")); chew.stackCount = 3;
        Home.GetComponent<MapComponent_QuestVisitors>().Hold(new List<Thing> { chew });
        Stock("HD_PlainDogChew", 4);
        LordMaker.MakeNewLord(Low, new LordJob_QuestCollector(Thing("HD_PlainDogChew"), 4, "HDTaken", "HDFailed"), Home,
            new List<Pawn> { (Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(Def<PawnKindDef>("HD_WW_HelodSettler"), Low), Cells(Home, 8).Last(), Home) });
    }

    void FindVisitors()
    {
        Check(Home.GetComponent<MapComponent_QuestVisitors>().GetDirectlyHeldThings().Any(t => t.def.defName == "HD_PlainDogChew" && t.stackCount == 3), "Waiting goods survive the reload (" + string.Join(", ", Home.GetComponent<MapComponent_QuestVisitors>().GetDirectlyHeldThings().Select(t => t.LabelCap)) + ")");
        foreach (Pawn p in Home.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList()) if (p.thingIDNumber == partialId) p.stances.stunner.StunFor(5000, null, false);
        Pawn collector = Visitors.SingleOrDefault();
        Check(collector?.GetLord().CurLordToil is LordToil_QuestCollect or LordToil_ExitMap, "So does a collector on the way (" + collector?.GetLord()?.CurLordToil + ")");
        collector?.Destroy(); Home.GetComponent<MapComponent_QuestVisitors>().GetDirectlyHeldThings().ClearAndDestroyContents();
        foreach (Thing t in Home.listerThings.ThingsOfDef(Thing("HD_PlainDogChew")).ToList()) t.Destroy();
    }

    /// <summary>Nobody comes from Ground, and whoever would as an adult was a child there too.</summary>
    void Backstories()
    {
        Write("-- backstories");
        static bool Ground(BackstoryDef b) => Helodrace.Patch_HelodGroundChildhood.IsGround(b);
        int total = 0, ground = 0;
        foreach (PawnKindDef kind in DefDatabase<PawnKindDef>.AllDefs.Where(k => k.race == Helodrace.HelodRace.Def))
            for (int i = 0; i < 8; i++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, Low, forceGenerateNewPawn: true, canGeneratePawnRelations: false));
                total++; if (Ground(pawn.story.Childhood) || Ground(pawn.story.Adulthood)) ground++;
                pawn.Destroy();
            }
        Check(total > 100 && ground == 0, ground + " of " + total + " pawns of every kind come from Ground");
        Pawn adult = Colonist(Home, Home.Center); int paired = 0;
        var only = new List<BackstoryCategoryFilter> { new BackstoryCategoryFilter { categories = new List<string> { "HD_Helod_GroundCluster" }, commonality = 1f } };
        var seen = new SortedSet<string>();
        for (int i = 0; i < 100; i++)
        {
            adult.story.Childhood = Def<BackstoryDef>("HD_BS_Low_Child_RailDepotKid");
            PawnBioAndNameGenerator.FillBackstorySlotShuffled(adult, BackstorySlot.Adulthood, only, Low.def);
            seen.Add(adult.story.Adulthood.title);
            if (Ground(adult.story.Adulthood) && Ground(adult.story.Childhood)) paired++;
        }
        Check(paired == 100 && seen.Count == 6, paired + " of 100 Ground adults were Ground children: " + string.Join(", ", seen));
        adult.Destroy();
    }

    void Second()
    {
        Write("-- after save and reload");
        // Belongs to the game before the reload.
        shooter = null; spawned.Clear();
        FindVisitors();
        Check(Program.Stage == FrontierProgramStage.FireMission && Program.StepQuest?.State == QuestState.Ongoing, "The program is still on the fire mission (" + Program.Stage + ")");
        Quest m67 = Find.QuestManager.QuestsListForReading.First(q => q.root.defName == "HD_Quest_WeaponTrial_Pt6" && q.State == QuestState.Ongoing);
        Check(Done(m67) == "2", "The M67 trial keeps its count (" + Done(m67) + ")");
        Pawn partial = Home.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.thingIDNumber == partialId);
        if (Check(partial != null, "The lightly harmed target is still there"))
        {
            Hurt(partial, "HD_Grenade_M67_Item", 0.3f);
            Check(Done(m67) == "3", "Its harm adds up across the reload to 50% (" + Done(m67) + ")");
        }
        // Some random enemies take the blow without losing the arm, which rightly does not count.
        Pawn severed = null; BodyPartRecord arm = null;
        for (int i = 0; i < 10 && (severed == null || !severed.health.hediffSet.PartIsMissing(arm)); i++)
        {
            severed = Enemy();
            arm = severed.RaceProps.body.AllParts.First(p => p.def == BodyPartDefOf.Arm);
            severed.TakeDamage(new DamageInfo(DamageDefOf.Bomb, 60f, 999f, -1f, Shooter(), arm, Thing("HD_Grenade_M67_Item")));
        }
        Write("  arm lost " + severed.health.hediffSet.PartIsMissing(arm) + ", dead " + severed.Dead + ", health " + severed.health.summaryHealth.SummaryHealthPercent.ToString("P0"));
        Check(Done(m67) == "4", "A severed arm counts (" + Done(m67) + ")");
        Finish(m67, () => Hurt(Enemy(), "HD_Grenade_M67_Item"), "Pt6");
        Trials(6, 7);
        Check(Loans.ProgramDebt?.Account is { Owed: 10000, InterestFree: true }, "The debt survives the reload (" + Loans.ProgramDebt?.Account.Owed + ")");
        FireMissionStep();
        Debts();
        Contacts();
        Forced();
        RealProjectiles();
    }

    /// <summary>Both questlines and the trials from the start, by debug completion alone, without a telegraph or radio.</summary>
    void Forced()
    {
        Write("-- forced completion");
        var lines = GameComponent_Questlines.Current;
        QuestlineDef program = DefDatabase<QuestlineDef>.AllDefsListForReading.Single(d => d.IsFrontierProgram), trials = Def<QuestlineDef>("HD_Questline_WeaponTrials"), contacts = Def<QuestlineDef>("HD_Questline_Contacts");
        foreach (ThingDef comm in new[] { Thing(GameComponent_FrontierProgram.TelegraphDefName), Thing(GameComponent_FrontierProgram.RadioDefName) })
            foreach (Building b in Home.listerBuildings.AllBuildingsColonistOfDef(comm).ToList()) b.Destroy();
        foreach (Pawn p in Home.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList()) p.Destroy();
        foreach (Quest q in Find.QuestManager.QuestsListForReading.Where(q => !q.Historical).ToList()) q.End(QuestEndOutcome.Unknown, false);
        foreach (TelegraphCompany company in FrontierProgramStep.All.SelectMany(s => s.Unlocks)) Relations.Lock(company);
        ((System.Collections.IList)typeof(GameComponent_Questlines).GetField("records", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(lines)).Clear();
        Set(Program, "stage", FrontierProgramStage.PendingTrigger); Set(Program, "stepQuest", null); Set(Program, "variant", null);
        if (Loans.ProgramDebt == null) Def<ScenarioDef>("HD_Scenario_WWTech").scenario.AllParts.OfType<ScenPart_StartingLoan>().Single().PostGameStart();
        Check(!GameComponent_FrontierProgram.HasCommLink() && Loans.ProgramDebt != null, "Starts over with the debt and without a line");

        foreach (FrontierProgramStep step in FrontierProgramStep.All)
        {
            Land(); int silver = Count(Home, ThingDefOf.Silver); float trust = Relations.GetBaseTrust(TelegraphCompany.WhitmoreArms);
            Check(lines.CurrentStepId(program) == step.Key && HasHangul(lines.CurrentStepLabel(program)), step.Key + " is up: " + lines.CurrentStepLabel(program));
            if (step.Stage == FrontierProgramStage.CommLink)
            {
                // The game keeps one window of this kind open at a time.
                var options = new Action[] { QuestForceCompletion.PickStep, QuestForceCompletion.PickQuest }.Select(open => { open(); var m = Find.WindowStack.Windows.OfType<LudeonTK.Dialog_DebugOptionListLister>().Single(); m.Close(false); return m; }).Select(m => ((System.Collections.IEnumerable)typeof(LudeonTK.Dialog_DebugOptionListLister).GetField("options", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(m)).Cast<LudeonTK.DebugMenuOption>().Select(o => o.label).ToList()).ToList();
                Check(options.Count == 2 && options[0].Count == 3 && options[1].Any(o => o.Contains("거기 누구 있나")), "The menus list steps and quests: " + string.Join(" | ", options.Select(o => string.Join(", ", o))));
            }
            lines.ForceCompleteStep(program);
            Check(Program.Stage == step.Stage + 1 && step.Unlocks.All(Relations.IsUnlocked), "  completed, with its companies (" + Program.Stage + ", " + step.UnlockNames + ")");
            Land(); int paid = Count(Home, ThingDefOf.Silver) - silver;
            if (step.Stage == FrontierProgramStage.RefinedOrder) Write("  without a quest nothing is paid: " + paid);
            if (step.Stage == FrontierProgramStage.WeaponTrial) Check(lines.IsStepCompleted(trials, "Pt1") && paid == 300 && Relations.GetBaseTrust(TelegraphCompany.WhitmoreArms) - trust == 5f, "  the linked trial is completed and paid (" + paid + ")");
        }
        Check(Program.Stage == FrontierProgramStage.Completed && Loans.ProgramDebt == null && lines.CurrentStepId(program) == null, "The program is over and the debt gone");

        foreach (QuestlineDef line in new[] { trials, contacts })
        {
            for (int guard = 0; lines.CurrentStepId(line) is string id && guard < 20; guard++)
            {
                Land(); int silver = Count(Home, ThingDefOf.Silver);
                lines.ForceCompleteStep(line); Land();
                Check(lines.IsStepCompleted(line, id) && Count(Home, ThingDefOf.Silver) > silver, line.defName + " " + id + " is completed and paid (" + (Count(Home, ThingDefOf.Silver) - silver) + ")");
            }
            Check(lines.GetState(line) == QuestlineState.Completed, line.defName + " is completed");
        }

        // With their quests out: the order pays its bonus, and samples under inspection come back.
        foreach (FrontierProgramStage stage in new[] { FrontierProgramStage.RefinedOrder, FrontierProgramStage.OilInspection })
        {
            FrontierProgramStep step = FrontierProgramStep.All.First(s => s.Stage == stage);
            var slate = new RimWorld.QuestGen.Slate(); slate.Set(QuestNode_Root_FrontierProgram.AllowedFlag, true); slate.Set("map", Home);
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(step.Script, slate);
            Set(Program, "stage", stage); Set(Program, "stepQuest", quest); Land();
            var oil = quest.PartsListForReading.OfType<QuestPart_FrontierOilInspection>().FirstOrDefault(); if (oil != null) oil.taken = true;
            ThingDef pay = oil?.sample ?? ThingDefOf.Silver; int expected = oil?.count ?? quest.PartsListForReading.OfType<QuestPart_FrontierRefinedOrder>().Single().bonus, before = Count(Home, pay);
            QuestForceCompletion.Complete(quest); Land();
            Check(quest.State == QuestState.EndedSuccess && Program.Stage == stage + 1 && Count(Home, pay) - before == expected, stage + " by its quest: " + quest.State + ", " + (Count(Home, pay) - before) + " " + pay.label);
        }
        Set(Program, "stage", FrontierProgramStage.Completed); Set(Program, "stepQuest", null);

        // A quest from outside the questlines, still on offer.
        foreach (string name in new[] { "HD_Quest_WeaponTrial_Pt2", "HD_Quest_Contact_WhitmoreArms" })
        {
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(Def<QuestScriptDef>(name), 0f);
            QuestState offered = quest.State; QuestForceCompletion.Complete(quest); Land();
            Check(quest.State == QuestState.EndedSuccess, name + " on its own: " + offered + " to " + quest.State);
        }
        // Every other quest of the mod that can start here.
        var tried = new List<string>();
        foreach (QuestScriptDef script in DefDatabase<QuestScriptDef>.AllDefs.Where(d => d.defName.StartsWith("HD_") && d.root != null
            && !d.defName.Contains("WeaponTrial") && !d.defName.Contains("Contact_") && !d.defName.Contains("FrontierProgram")).ToList())
        {
            var slate = new RimWorld.QuestGen.Slate(); slate.Set("map", Home); slate.Set("points", 400f);
            foreach (Type root in typeof(GameComponent_Questlines).Assembly.GetTypes())
                if (root.GetField("AllowedFlag", BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetRawConstantValue() is string flag) slate.Set(flag, true);
            bool can; try { can = script.CanRun(slate, Home); } catch (Exception e) { Write("  " + script.defName + " cannot be asked: " + e.GetType().Name); continue; }
            if (!can) { Write("  cannot start here: " + script.defName); continue; }
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(script, slate);
            QuestState offered = quest.State; if (!quest.Historical) QuestForceCompletion.Complete(quest);
            Check(quest.State == QuestState.EndedSuccess, script.defName + ": " + offered + " to " + quest.State);
        }
        Land();
        foreach (Quest q in Find.QuestManager.QuestsListForReading.Where(q => !q.Historical).ToList()) q.End(QuestEndOutcome.Unknown, false);
        foreach (Site site in Find.WorldObjects.Sites.ToList()) site.Destroy();
    }

    /// <summary>The warning about the Association's settlements, as the site page asks for it.</summary>
    void StartingSite()
    {
        Write("-- starting site");
        var grid = Find.WorldGrid; var settlements = Find.WorldObjects.Settlements.Where(s => s.Faction == Low).ToList();
        if (!Check(settlements.Count > 0, "The Association has settlements (" + settlements.Count + ")")) return;
        MethodInfo ask = typeof(SettlementProximityGoodwillUtility).GetMethod("GetConfirmationDescriptions", BindingFlags.Static | BindingFlags.NonPublic);
        List<string> Asked(PlanetTile tile) => ((IEnumerable<TaggedString>)ask.Invoke(null, new object[] { tile, null })).Select(t => t.Resolve()).ToList();
        var tiles = Enumerable.Range(0, grid.TilesCount).Where(i => i % 29 == 0).Select(i => new PlanetTile(i, settlements[0].Tile.Layer)).Where(t => !Find.World.Impassable(t)).Take(600).ToList();
        int near = 0, far = 0, cut = 0, wrong = 0; PlanetTile farTile = PlanetTile.Invalid, nearTile = PlanetTile.Invalid, cutTile = PlanetTile.Invalid;
        var watch = System.Diagnostics.Stopwatch.StartNew(); long slowest = 0;
        foreach (PlanetTile tile in tiles)
        {
            watch.Restart(); string warning = StartingSiteWarning.For(tile); slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
            int distance = settlements.Min(s => grid.TraversalDistanceBetween(tile, s.Tile, false, StartingSiteWarning.FarTiles + 5));
            bool reach = settlements.Any(s => Find.WorldReachability.CanReach(tile, s.Tile));
            if (warning == null) { near++; nearTile = tile; } else if (reach) { far++; farTile = tile; } else { cut++; cutTile = tile; }
            if ((warning == null) != (distance <= StartingSiteWarning.FarTiles) || warning != null && !HasHangul(warning)) wrong++;
        }
        Check(wrong == 0, tiles.Count + " tiles: " + near + " near, " + far + " far, " + cut + " cut off, " + wrong + " judged wrongly; slowest " + slowest + " ms");
        var starts = Enumerable.Range(0, 200).Select(_ => TileFinder.RandomStartingTile()).Where(t => t.Valid)
            .Select(t => settlements.Min(s => grid.TraversalDistanceBetween(t, s.Tile, false, 100))).OrderBy(d => d).ToList();
        Write("  random starting tiles, distance at 10/25/50/75/90%: " + string.Join(", ", new[] { 10, 25, 50, 75, 90 }.Select(p => starts[starts.Count * p / 100]))
            + "; within 20/30/40/50: " + string.Join(", ", new[] { 20, 30, 40, 50 }.Select(n => starts.Count(d => d <= n) * 100 / starts.Count + "%")) + "; world " + grid.TilesCount + " tiles, " + settlements.Count + " settlements");
        if (farTile.Valid) Write("  " + StartingSiteWarning.For(farTile));
        if (cutTile.Valid) Write("  " + StartingSiteWarning.For(cutTile));
        PlanetTile bad = farTile.Valid ? farTile : cutTile;
        if (!Check(bad.Valid && nearTile.Valid, "There are tiles of both kinds to ask about")) return;
        FactionDef own = Faction.OfPlayer.def;
        try
        {
            Faction.OfPlayer.def = Def<FactionDef>("HD_HelodPlayerColony");
            string expected = StartingSiteWarning.For(bad);
            Check(!Asked(bad).Contains(expected), "During play nothing is said");
            Current.ProgramState = ProgramState.Entry;
            Check(Asked(bad).Contains(expected), "On the site page the confirmation includes it");
            Check(Asked(nearTile).All(t => !t.Contains("상업조합")), "Nothing is said about a near tile");
            Faction.OfPlayer.def = FactionDefOf.PlayerColony;
            Check(!Asked(bad).Contains(expected), "Nor in the scenarios of others");
        }
        finally { Current.ProgramState = ProgramState.Playing; Faction.OfPlayer.def = own; }
    }

    /// <summary>Generates each scenario's starting pawns and holds them against the program's physical.</summary>
    void Starters()
    {
        Write("-- starting pawns");
        // The harshest beliefs a player can start with: everybody blinded and scarred.
        Ideo ideo = Faction.OfPlayer.ideos?.PrimaryIdeo; List<Precept> added = new();
        if (ideo != null) foreach (string p in new[] { "Blindness_Sublime", "Scarification_Extreme" })
            if (DefDatabase<PreceptDef>.GetNamedSilentFail(p) is PreceptDef def && !ideo.HasPrecept(def)) { Precept precept = PreceptMaker.MakePrecept(def); ideo.AddPrecept(precept, init: true); added.Add(precept); }
        Write("  beliefs added: " + string.Join(", ", added.Select(p => p.def.defName)));
        foreach (string name in new[] { "HD_Scenario_WWTech", "HD_Scenario_GWTech" })
        {
            Scenario scenario = Def<ScenarioDef>(name).scenario;
            Check(!scenario.AllParts.SelectMany(p => p.ConfigErrors()).Any() && HasHangul(Def<ScenarioDef>(name).description), name + ": " + Def<ScenarioDef>(name).description);
            Check(scenario.AllParts.OfType<ScenPart_FrontierSettlementProgram>().Count() == 1 && scenario.AllParts.OfType<ScenPart_StartingLoan>().Single().program, "It starts in the program, with its debt");
            var page = scenario.AllParts.OfType<ScenPart_ConfigPage_ConfigureStartingPawns_Xenotypes>().Single();
            int fit = 0, total = 0; var seen = new SortedSet<string>(); var ages = new List<int>();
            foreach (var slot in page.overrideKinds) for (int i = 0; i < 30; i++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(slot.pawnKind, Faction.OfPlayer, PawnGenerationContext.PlayerStarter, forceGenerateNewPawn: true, canGeneratePawnRelations: false, forcedXenotype: slot.xenotype));
                var bad = pawn.health.hediffSet.hediffs.Where(h => h is Hediff_MissingPart || h.def.chronic || h.IsPermanent() || h is Hediff_AddedPart || h is Hediff_Addiction && h.def.defName != "HD_BTXAddiction").ToList();
                int age = pawn.ageTracker.AgeBiologicalYears;
                foreach (Hediff h in pawn.health.hediffSet.hediffs) seen.Add(h.def.defName);
                if (name == "HD_Scenario_WWTech" && bad.Count > 0) Write("  " + string.Join(", ", bad.Select(h => h.Label + " " + h.Part?.Label)));
                ages.Add(age); total++; if (age is >= 20 and <= 29 && bad.Count == 0) fit++;
                pawn.Destroy();
            }
            Write("  ages " + ages.Min() + "-" + ages.Max() + ", conditions " + string.Join(", ", seen));
            Check(fit == (name == "HD_Scenario_WWTech" ? total : 0), fit + " of " + total + " would pass the physical");
        }
        foreach (Precept p in added) ideo.RemovePrecept(p);
    }

    /// <summary>The observer's gear cannot be taken off it, and other colonists are not affected.</summary>
    void Observer()
    {
        Write("-- union observer");
        var protection = GameComponent_CommercialUnionProtection.Current;
        typeof(GameComponent_CommercialUnionProtection).GetMethod("SpawnLiaison", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(protection, new object[] { Home, Low });
        Pawn observer = Home.mapPawns.FreeColonistsSpawned.First(protection.IsServingLiaison), other = Colonist(Home, observer.Position);
        ThingWithComps gun = observer.equipment.Primary;
        if (!Check(gun != null && observer.apparel.WornApparel.Count > 0, "The observer comes armed: " + gun?.LabelCap)) return;
        Check(observer.apparel.AllApparelLocked && observer.apparel.WornApparel.Any(a => a.def.defName == GameComponent_CommercialUnionProtection.RadioDefName), "Its apparel is locked, the radio included (" + observer.apparel.WornApparel.Count + ")");
        other.equipment.DestroyAllEquipment(); other.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(gun.def));
        FloatMenuOption Drop(Pawn p) => (FloatMenuOption)typeof(FloatMenuOptionProvider_DropEquipment).GetMethod("GetSingleOptionFor", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(Pawn), typeof(FloatMenuContext) }, null)
            .Invoke(new FloatMenuOptionProvider_DropEquipment(), new object[] { p, new FloatMenuContext(new List<Pawn> { p }, p.DrawPos, Home) });
        Check(Drop(observer).Disabled && !Drop(other).Disabled, "Dropping its weapon is greyed out: " + Drop(observer).Label);
        observer.equipment.DropAllEquipment(observer.Position);
        Check(observer.equipment.Primary == gun, "Nothing makes it drop the weapon");
        Check(!observer.IsQuestLodger(), "It is otherwise an ordinary colonist");
        HealthUtility.DamageUntilDowned(observer, false);
        Check(!observer.Downed || observer.equipment.Primary == gun && !StrippableUtility.CanBeStrippedByColony(observer), "Downed, it keeps its gear and cannot be stripped (downed " + observer.Downed + ", dead " + observer.Dead + ")");
        other.equipment.DropAllEquipment(other.Position);
        Check(other.equipment.Primary == null, "Others still drop theirs");
        if (!observer.Dead) observer.Kill(null);
        Check(observer.equipment.Primary == null || !protection.IsServingLiaison(observer), "Its death releases the gear");
        observer.Corpse?.Destroy(); other.Destroy();
        foreach (Thing t in Home.listerThings.ThingsOfDef(gun.def).ToList()) t.Destroy();
    }

    // ---- Texts --------------------------------------------------------------------------------------------------

    void Texts()
    {
        foreach (QuestlineDef line in DefDatabase<QuestlineDef>.AllDefs.Where(l => l.defName is "HD_Questline_WeaponTrials" or "HD_Questline_FrontierProgram" or "HD_Questline_Contacts"))
        {
            Check(HasHangul(line.label) && HasHangul(line.description), line.defName + " is translated: " + line.label);
            foreach (var step in line.steps.Where(s => s.introText != null)) Check(HasHangul(step.introLabel) && HasHangul(step.introText), "  " + step.introLabel + " | " + step.introText);
            foreach (var step in line.steps) Check(HasHangul(step.label + step.description) && HasHangul(step.rewardSummary) && step.questScript != null, "  " + step.label + " / " + step.description + " / " + step.rewardSummary);
        }
        foreach (FrontierProgramStep step in FrontierProgramStep.All) Check(HasHangul(step.Label) && HasHangul(step.Description), step.Key + ": " + step.Label + " / " + step.UnlockNames);
        foreach (string key in LanguageDatabase.defaultLanguage.keyedReplacements.Keys.Where(k => k.StartsWith("HD_Questline_FP_") || k.StartsWith("HD_FrontierProgram_") || k.StartsWith("HD_WeaponTrial_") || k.StartsWith("HD_Contact") || k.StartsWith("HD_CompanyErrand_") || k.StartsWith("HD_Courier_") || k.StartsWith("HD_ProgramDebt_")))
            if (!LanguageDatabase.activeLanguage.HaveTextForKey(key)) Check(false, "Korean text for " + key);
    }

    void QuestText(Quest quest)
    {
        string text = quest.name + "\n" + quest.description.Resolve() + "\n" + string.Join("\n", quest.PartsListForReading.Select(p => p.DescriptionPart).Where(d => !d.NullOrEmpty()));
        Write("  | " + text.Replace("\n", "\n  | "));
        Check(HasHangul(quest.name) && HasHangul(quest.description.Resolve()) && !text.Contains('[') && !text.Contains("HD_") && !text.Contains("\\n"), "The text of " + quest.root.defName + " resolves in Korean");
        QuestBrief brief = QuestBrief.Of(quest);
        string words = quest.description.Resolve();
        Check(words.StartsWith("\"") && words.EndsWith("\"") && words.Count(c => c == '"') == 2, "Its words stand in quotes");
        Check(brief != null && !brief.Client.NullOrEmpty() && !brief.Goals.NullOrEmpty() && text.Contains(brief.Format())
            && brief.Format().Split('\n').All(l => l.Length == 0 || l.StartsWith("- ") || l is "의뢰인" or "목표" or "참고" or "보상") && !brief.Format().Contains("- - "), "Its contents are listed below");
    }

    // ---- Program ------------------------------------------------------------------------------------------------

    bool At(FrontierProgramStage stage)
    {
        if (!Check(Program.Stage == stage, "The program is at " + stage + " (" + Program.Stage + ")")) return false;
        if (!Check(Program.StepQuest != null, "Its quest is issued")) return false;
        QuestText(Program.StepQuest);
        return true;
    }

    void ProgramToFireMission()
    {
        // The quicktest scenario has no program part, so it is armed by hand and its companies are locked first.
        TelegraphCompany[] all = FrontierProgramStep.All.SelectMany(s => s.Unlocks).ToArray();
        foreach (TelegraphCompany company in all) Relations.Lock(company);
        Check(!Def<QuestlineDef>("HD_Questline_WeaponTrials").requiredUnlockedCompanies.All(Relations.IsUnlocked), "The trials wait for Whitmore");
        StartingDebt();
        Program.Arm(Find.TickManager.TicksGame);
        Check(Program.Stage == FrontierProgramStage.PendingTrigger, "The program waits after landing");
        Set(Program, "triggerTick", 0); CheckProgram();

        if (!At(FrontierProgramStage.Education)) return;
        VeteranTexts();
        Education();

        if (!At(FrontierProgramStage.CommLink)) return;
        CheckProgram();
        Check(Program.Stage == FrontierProgramStage.CommLink, "It waits for a telegraph or radio");
        IntVec3 spot = Cells(Home, 5).First();
        var telegraph = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(Thing(GameComponent_FrontierProgram.TelegraphDefName), GenStuff.DefaultStuffFor(Thing(GameComponent_FrontierProgram.TelegraphDefName))), spot, Home);
        telegraph.SetFaction(Faction.OfPlayer);
        CheckProgram();
        Check(Program.Stage == FrontierProgramStage.CommLink, "A telegraph without a line is not enough");
        var line = Home.GetComponent<MapComponent_TelegraphNetwork>();
        Set(line, "readyTick", Find.TickManager.TicksGame + 5000); CheckProgram();
        Check(Program.Stage == FrontierProgramStage.CommLink, "Nor is a line still being installed");
        Set(line, "readyTick", Find.TickManager.TicksGame); CheckProgram();
        Check(Relations.IsUnlocked(TelegraphCompany.PioneerOverseasService) && Relations.IsUnlocked(TelegraphCompany.ContinentalPetroleum), "An open line unlocks Pioneer and Continental Petroleum");

        // Without the line nothing further is given.
        QuestlineDef program = Def<QuestlineDef>("HD_Questline_FrontierProgram");
        Quest first = Program.StepQuest;
        Check(first?.root.defName == "HD_Quest_FrontierProgram_OilInspection", "The first assignment comes over the line");
        Set(line, "readyTick", -1); first.End(QuestEndOutcome.Fail, false); CheckProgram();
        Check(Program.StepQuest == null && Program.WaitsForCommLink, "While the line is gone, no assignment is given");
        string wait = GameComponent_Questlines.Current.GetSnapshot(program).Steps.First(s => s.State == QuestlineStepState.Active).StatusNote;
        Check(wait.Contains("연결 대기"), "The questline says why: " + wait);
        Set(line, "readyTick", Find.TickManager.TicksGame); CheckProgram();
        Check(Program.StepQuest != null && Program.StepQuest != first && !Program.WaitsForCommLink, "With the line back it is given");

        if (!At(FrontierProgramStage.OilInspection)) return;
        OilInspection();

        if (!At(FrontierProgramStage.RefinedOrder)) return;
        Set(line, "readyTick", -1);
        Order();

        if (!At(FrontierProgramStage.Gunsmith)) return;
        MethodInfo needs = typeof(FrontierProgramStep).Assembly.GetTypes().First(t => t.Name == "LinkedFacilityRecipes").GetMethod("RequiresFacility");
        bool Needs(RecipeDef r) => (bool)needs.Invoke(null, new object[] { r });
        var guns = DefDatabase<RecipeDef>.AllDefs.Where(r => r.ProducedThingDef?.IsRangedWeapon == true).ToList();
        Write("  gun recipes needing facilities: " + guns.Count(Needs) + " of " + guns.Count);
        RecipeDef plain = DefDatabase<RecipeDef>.AllDefs.First(r => r.ProducedThingDef != null && !Needs(r)), machined = guns.First(Needs);
        Make(plain);
        Check(Program.Stage == FrontierProgramStage.Gunsmith, "Making " + plain.defName + " does not count");
        Make(machined);
        Check(Relations.IsUnlocked(TelegraphCompany.WhitmoreArms) && Relations.IsUnlocked(TelegraphCompany.NationalIndustrialCredit), "Making " + machined.defName + " unlocks Whitmore and National Industrial Credit");
        LinkedTrial();
        At(FrontierProgramStage.FireMission);
    }

    /// <summary>The step played in the trials questline: its mark on both ends, and its completion through that questline.</summary>
    void LinkedTrial()
    {
        Check(Program.Stage == FrontierProgramStage.WeaponTrial, "The program is at the linked trial (" + Program.Stage + ")");
        QuestlineDef program = Def<QuestlineDef>("HD_Questline_FrontierProgram"), trials = Def<QuestlineDef>("HD_Questline_WeaponTrials");
        for (int i = 0; i < 260; i++) Find.TickManager.DoSingleTick();
        CheckProgram();
        Check(Program.StepQuest?.root.defName == "HD_Quest_WeaponTrial_Pt1" && Program.StepQuest.State == QuestState.NotYetAccepted, "It follows the offered Pt.1 (" + Program.StepQuest?.name + ")");
        QuestlineStepSnapshot here = GameComponent_Questlines.Current.GetSnapshot(program).Steps.First(s => s.Id == "WeaponTrial");
        QuestlineStepSnapshot there = GameComponent_Questlines.Current.GetSnapshot(trials).Steps.First(s => s.Id == "Pt1");
        Check(here.Links.Count == 1 && here.Links[0].Target == trials && !here.Links[0].Incoming && HasHangul(here.Links[0].Label), "The program's step is marked: " + here.Links.FirstOrDefault()?.Label);
        Check(there.Links.Count == 1 && there.Links[0].Target == program && there.Links[0].Incoming, "Pt.1 is marked: " + there.Links.FirstOrDefault()?.Label);
        Check(HasHangul(GameComponent_Questlines.Current.GetSnapshot(program).FinalRewardStep.StatusNote), "The questline shows the debt: " + GameComponent_Questlines.Current.GetSnapshot(program).FinalRewardStep.StatusNote);
        Check(here.LinkedQuest == Program.StepQuest && here.State == QuestlineStepState.Active, "The step opens that quest");
        Trials(0, 1);
        for (int i = 0; i < 260; i++) Find.TickManager.DoSingleTick();
        CheckProgram();
        Check(Relations.IsUnlocked(TelegraphCompany.HarringtonProtective), "Completing Pt.1 completes the step and unlocks Harrington");
        Check(GameComponent_Questlines.Current.GetState(trials) == QuestlineState.Active, "The trials go on by themselves");
    }

    static GameComponent_Loans Loans => GameComponent_Loans.Current;
    static Faction Low => Find.FactionManager.FirstFactionOfDef(Def<FactionDef>("HD_HelodCivilLowFaction"));

    /// <summary>The Wild West scenario's own part, run on this colony.</summary>
    void StartingDebt()
    {
        Scenario scenario = Def<ScenarioDef>("HD_Scenario_WWTech").scenario;
        Check(!scenario.ConfigErrors().Any(), "The scenario has no config errors " + string.Join("; ", scenario.ConfigErrors()));
        var part = scenario.AllParts.OfType<ScenPart_StartingLoan>().Single();
        Check(HasHangul(part.Summary(scenario)), "The scenario page tells it: " + part.Summary(scenario));
        int money = Count(Home, Thing("HD_Money"));
        part.PostGameStart();
        LoanAccount debt = Loans.ProgramDebt?.Account;
        if (!Check(debt != null, "The colony starts in debt")) return;
        LoanTermsDef terms = LoanRules.Terms;
        Check(debt.Owed == 10000 && debt.DueTick - Find.TickManager.TicksGame == 300 * GenDate.TicksPerDay && Count(Home, Thing("HD_Money")) == money, "It owes 10,000 for 300 days and no money arrives");
        Check(debt.OwedAt(debt.DueTick, terms) == 10000 && debt.OwedAt(debt.DueTick + GenDate.TicksPerDay, terms) == 10200, "It bears no interest until due, then the overdue rate (" + debt.OwedAt(debt.DueTick + GenDate.TicksPerDay, terms) + ")");
        Check(Loans.OpenContract(Low) == null, "It does not take the place of an ordinary loan");
        Check(LoanRules.InterestAtTerm(terms, 400, 15) == 30 && new LoanAccount { ApprovedAmount = 400, Disbursed = 400, DeliveryFinished = true, DurationDays = 15, FundedTick = 0, AccruedTick = 0 }.OwedAt(15 * GenDate.TicksPerDay, terms) == 430, "Ordinary loans still bear interest");
    }

    /// <summary>After the program: the cancelled debt, and one that has gone overdue.</summary>
    void Debts()
    {
        Check(Loans.ProgramDebt == null, "Completing the program cancels the debt");
        foreach (ChoiceLetter letter in Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Where(l => l.Text.Resolve().Contains("채무")))
            Write("  letter: " + letter.Label + "\n  | " + letter.Text.Resolve().Replace("\n", "\n  | "));
        var ledger = GameComponent_FinancialGoodwill.Current;
        ledger.Adjust(Low, 100f);
        Loans.AddFundedLoan(Low, Home, 10000, 300, "x", program: true);
        string failure = Loans.BorrowFailure(Low, 100, 10);
        Check(failure == null, "An ordinary loan can be taken next to the debt " + failure);
        LoanContract late = Loans.ProgramDebt;
        late.Account.DurationDays = 0;
        for (int i = 0; i < 260; i++) Find.TickManager.DoSingleTick();
        Check(late.OverdueNotified && late.Account.Owed > 10000, "Unpaid after its term, it goes overdue (" + late.Account.Owed + ")");
        Check(Loans.OpenContract(Low) == late && Loans.BorrowFailure(Low, 100, 10) != null, "It is then repaid through the loan agreement and blocks new loans");
        ChoiceLetter overdue = Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().LastOrDefault(l => l.Text.Resolve().Contains("연체"));
        Write("  letter: " + overdue?.Label.ToString() + "\n  | " + overdue?.Text.Resolve().Replace("\n", "\n  | "));
        Check(overdue != null && overdue.Text.Resolve().Contains("국외개척장려프로그램"), "The letter names the way out");
        float credit = ledger.Get(Low);
        Check(Loans.CancelProgramDebt() > 10000 && Loans.ProgramDebt == null && ledger.Get(Low) == credit, "Cancelling an overdue debt clears it and earns no credit");
    }

    /// <summary>Every step as the Great War veterans get it, each quest generated and withdrawn again.</summary>
    void VeteranTexts()
    {
        FrontierProgramStage stage = Program.Stage; Quest kept = Program.StepQuest;
        Set(Program, "variant", "Veterans");
        QuestlineDef line = DefDatabase<QuestlineDef>.AllDefsListForReading.Single(d => d.IsFrontierProgram);
        string title = line.Title;
        Check(HasHangul(title) && title != line.LabelCap.Resolve() && HasHangul(line.Summary) && line.Summary != line.description, "The veterans' questline is called " + title + ": " + line.Summary);
        Check(GameComponent_Questlines.Current.GetSnapshot(Def<QuestlineDef>("HD_Questline_WeaponTrials")).Steps[0].Links.Any(l => l.Label.Contains(title)), "The linked trial names it so");
        foreach (FrontierProgramStep step in FrontierProgramStep.All.Where(s => s.QuestDefName != null))
        {
            Check(step.Script.defName == step.QuestDefName + "_Veterans", step.Key + " has a quest for the veterans: " + step.Description);
            var slate = new RimWorld.QuestGen.Slate(); slate.Set(QuestNode_Root_FrontierProgram.AllowedFlag, true); slate.Set("map", Home);
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(step.Script, slate);
            Set(Program, "stage", step.Stage); Set(Program, "stepQuest", quest);
            QuestText(quest);
            if (step.Stage == FrontierProgramStage.Education) Check(quest.PartsListForReading.OfType<QuestPart_FrontierEducation>().Single() is { btxPerHead: 4 } e && e.desk != null, "It asks for four BTX each and the desk");
            if (step.Stage == FrontierProgramStage.OilInspection) Check(quest.PartsListForReading.OfType<QuestPart_FrontierOilInspection>().Single() is { count: 8 } o && o.sample != null, "It asks for eight chews");
            if (step.Stage == FrontierProgramStage.RefinedOrder) Check(quest.PartsListForReading.OfType<QuestPart_FrontierRefinedOrder>().Single() is { value: 900, bonus: 540 }, "The order is larger");
            quest.End(QuestEndOutcome.Unknown, false); quest.hidden = true;
        }
        Set(Program, "variant", null); Check(line.Title == line.LabelCap.Resolve() && line.Summary == line.description && Find.LetterStack.LettersListForReading.Any(l => l.Label.ToString() == line.Title), "The ordinary one keeps its name: " + line.Title); Set(Program, "stage", stage); Set(Program, "stepQuest", kept);
        Land();
        foreach (Site site in Find.WorldObjects.Sites.ToList()) site.Destroy();
        Check(Program.StepQuest == kept && kept.State == QuestState.Ongoing && FrontierProgramStep.All[0].Script.defName == FrontierProgramStep.All[0].QuestDefName, "The ordinary program goes on");
    }

    void Education()
    {
        Quest quest = Program.StepQuest;
        var part = quest.PartsListForReading.OfType<QuestPart_FrontierEducation>().First();
        string Lessons() { CheckProgram(); return part.btxDone + "/" + part.moneyDone + "/" + part.deskDone; }
        Pawn helod = Home.mapPawns.FreeColonistsSpawned.First(p => p.ageTracker.AgeBiologicalYears >= 18);
        Gene gene = helod.genes.AddGene(Def<GeneDef>(BTXUtility.BTXDependencyGeneDefName), true);
        int need = part.btxPerHead * Home.mapPawns.FreeColonistsSpawned.Count(BTXUtility.HasBTXDependency);
        Write("  BTX needed " + need);
        foreach (string def in new[] { "HD_Naphtha", "HD_PlainDogChew", "HD_AromaticBaseOil", "HD_Money" }) foreach (Thing t in Home.listerThings.ThingsOfDef(Thing(def)).ToList()) t.Destroy();
        Check(need > 0 && quest.State == QuestState.Ongoing && Lessons() == "False/False/False", "Nothing is met yet (" + Lessons() + ")");
        // The stockpile comes first, or it might be laid over the loose stack.
        Stock("HD_PlainDogChew", need - 1);
        Thing loose = ThingMaker.MakeThing(Thing("HD_Naphtha")); loose.stackCount = Math.Min(need, loose.def.stackLimit);
        GenSpawn.Spawn(loose, Cells(Home, 1).First(c => Home.zoneManager.ZoneAt(c) == null), Home);
        Check(Lessons() == "False/False/False", "BTX outside storage does not count (" + Lessons() + ")");
        QuestText(quest);
        Stock("HD_Naphtha", 1);
        Check(Lessons() == "True/False/False", "Naphtha and chews in storage count together (" + Lessons() + ")");
        foreach (string def in new[] { "HD_Naphtha", "HD_PlainDogChew" }) foreach (Thing t in Home.listerThings.ThingsOfDef(Thing(def)).ToList()) t.Destroy();
        Stock("HD_Money", 149);
        Check(Lessons() == "True/False/False", "149 STL are not enough, and BTX once stored stays counted (" + Lessons() + ")");
        Stock("HD_Money", 1);
        Check(Lessons() == "True/True/False", "150 STL are (" + Lessons() + ")");
        QuestText(quest);
        var desk = (Building)ThingMaker.MakeThing(part.desk, GenStuff.DefaultStuffFor(part.desk)); desk.SetFactionDirect(Faction.OfPlayer);
        GenSpawn.Spawn(desk, Cells(Home, 5).First(), Home);
        Lessons();
        Check(quest.State == QuestState.EndedSuccess && Program.Stage == FrontierProgramStage.CommLink, "The operations desk finishes the note's first item (" + Program.Stage + ")");
        QuestlineStepSnapshot done = GameComponent_Questlines.Current.GetSnapshot(Def<QuestlineDef>("HD_Questline_FrontierProgram")).Steps[0];
        Check(done.State == QuestlineStepState.Completed && done.Dialogue?.StartsWith("\"") == true && done.Brief != null, "A finished step keeps its words in the questline window");
        desk.Destroy(); helod.genes.RemoveGene(gene);
        foreach (Thing t in Home.listerThings.ThingsOfDef(Thing("HD_Money")).ToList()) t.Destroy();
    }

    void OilInspection()
    {
        Quest quest = Program.StepQuest;
        var part = quest.PartsListForReading.OfType<QuestPart_FrontierOilInspection>().First();
        ThingDef chew = part.sample;
        bool Announced() => Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_FrontierSamples>().Any();
        Check(quest.State == QuestState.Ongoing && part.CollectLabel == null, "Without chews there is no button");
        Stock(chew.defName, part.count - 1);
        CheckProgram();
        Check(part.CollectLabel == null && !Announced(), "Nor with one too few");
        Stock(chew.defName, 3);
        int before = Count(Home, chew);
        CheckProgram();
        Check(HasHangul(part.CollectLabel) && Announced(), "With enough of them there is a letter and a button: " + part.CollectLabel);

        // A raider about: nobody comes.
        foreach (Pawn p in Home.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList()) p.Destroy();
        Pawn raider = Enemy();
        part.Collect();
        Check(Visitors.Count == 0 && part.CollectLabel != null, "Nobody comes while there is an enemy on the map");
        raider.Destroy();

        // Guns that stay where they are, on three sides of the settlement; the western one covers the map edge.
        var guns = new List<Building>();
        foreach (IntVec3 side in new[] { new IntVec3(75, 0, 0), new IntVec3(0, 0, 75), new IntVec3(-100, 0, 0) })
        {
            var gun = (Building)ThingMaker.MakeThing(ThingDef.Named("Turret_AutoMiniTurret")); gun.SetFactionDirect(Faction.OfMechanoids);
            guns.Add((Building)GenSpawn.Spawn(gun, CellFinder.RandomClosewalkCellNear(Home.Center + side, Home, 6), Home));
        }
        QuestVisitorDanger danger = Home.GetComponent<MapComponent_QuestVisitors>().Danger;
        danger.Refresh(true);
        Check(guns.All(g => danger.At(g.Position + IntVec3.North)), "Hostile guns are marked (" + Home.AllCells.Count(danger.At) + " cells, range " + ((Building_Turret)guns[0]).AttackVerb.verbProps.range + ")");

        // First visit: chased off on the way in.
        part.Collect();
        Pawn first = Visitors.SingleOrDefault();
        if (!Check(first != null && first.Faction == Low && part.CollectLabel == null, "Somebody of the Association comes for them, and the button is gone")) return;
        QuestText(quest);
        for (int i = 0; i < 300; i++) Find.TickManager.DoSingleTick();
        raider = Enemy(); raider.Position = CellFinder.RandomClosewalkCellNear(first.Position, Home, 8); raider.Notify_Teleported(); raider.stances.stunner.StunFor(60000, null, false);
        for (int i = 0; i < 40; i++) Find.TickManager.DoSingleTick();
        Check(first.GetLord()?.CurLordToil is LordToil_ExitMap && first.CurJob?.locomotionUrgency == LocomotionUrgency.Sprint, "An enemy close by makes the collector run (" + first.CurJobDef + ", " + first.CurJob?.locomotionUrgency + ")");
        raider.Destroy();
        for (int i = 0; i < 12000 && first.Spawned; i++) Find.TickManager.DoSingleTick();
        Check(!first.Spawned && !part.taken && part.CollectLabel != null && Count(Home, chew) == before, "The collector is gone without the chews and can be called again");

        // Second visit: killed with the chews in hand.
        part.Collect();
        Pawn second = Visitors.Single();
        second.Position = Home.listerThings.ThingsOfDef(chew).First().Position; second.Notify_Teleported();
        for (int i = 0; i < 2000 && second.inventory.Count(chew) < part.count; i++) Find.TickManager.DoSingleTick();
        Check(second.inventory.Count(chew) == part.count, "The collector pockets " + second.inventory.Count(chew));
        second.Kill(null);
        Check(Count(Home, chew) == before && Home.listerThings.ThingsOfDef(chew).All(t => !t.IsForbidden(Faction.OfPlayer)) && part.CollectLabel != null, "Killed, the collector leaves them behind");
        second.Corpse?.Destroy();

        // Third visit: all the way, around the guns.
        part.Collect();
        Pawn third = Visitors.Single(); IntVec3 from = third.Position;
        // The game's own choice of a way out does not know the guns, so many choices are looked at, from the store and from where the nearest edge lies under a gun.
        IntVec3 store = Home.listerThings.ThingsOfDef(chew).First().Position;
        IntVec3 Edge(IntVec3 c) => new[] { new IntVec3(0, 0, c.z), new IntVec3(Home.Size.x - 1, 0, c.z), new IntVec3(c.x, 0, 0), new IntVec3(c.x, 0, Home.Size.z - 1) }.OrderBy(e => e.DistanceToSquared(c)).First();
        IntVec3 beside = Home.AllCells.Where(c => !danger.At(c) && danger.At(Edge(c)) && c.DistanceToEdge(Home) > 3 && c.Standable(Home) && Edge(c).Standable(Home)
            && Home.reachability.CanReachColony(c) && Home.reachability.CanReachColony(Edge(c))).DefaultIfEmpty(store).RandomElement();
        MethodInfo safeExit = typeof(LordJob_QuestVisitor).Assembly.GetType("Helodrace.Questlines.QuestCourier").GetMethod("TryFindSafeExit", BindingFlags.Static | BindingFlags.NonPublic);
        int suggestedBad = 0, chosenBad = 0, none = 0;
        foreach (IntVec3 start in new[] { store, beside })
        {
            third.Position = start; third.Notify_Teleported();
            for (int i = 0; i < 40; i++)
            {
                IntVec3 suggested = RCellFinder.TryFindBestExitSpot(third, out IntVec3 spot) ? spot : IntVec3.Invalid;
                if (suggested.IsValid && danger.At(suggested)) suggestedBad++;
                var asked = new object[] { third, suggested, null };
                bool ok = (bool)safeExit.Invoke(null, asked); var exit = (IntVec3)asked[2];
                if (!ok) none++;
                else if (danger.At(exit) || !exit.OnEdge(Home)) chosenBad++;
            }
        }
        third.Position = from; third.Notify_Teleported();
        Check(suggestedBad > 0 && chosenBad == 0 && none == 0, "The way out keeps clear of the guns: 80 choices, " + suggestedBad + " suggested under a gun, " + chosenBad + " taken, " + none + " without a way");
        int ticks = 0, exposed = 0; float nearest = 999f;
        while (third.Spawned && ticks++ < 40000)
        {
            Find.TickManager.DoSingleTick();
            if (!third.Spawned) break;
            if (danger.At(third.Position)) exposed++;
            nearest = Math.Min(nearest, guns.Min(g => g.Position.DistanceTo(third.Position)));
        }
        Check(!third.Spawned && exposed == 0, "One walks in from " + from + " and out again in " + ticks + " ticks, never in reach of the guns (closest " + nearest.ToString("0") + ", exposed " + exposed + ")");
        Check(part.taken && before - Count(Home, chew) == part.count, "The inspection starts once the chews have left the map (" + before + " to " + Count(Home, chew) + ")");
        foreach (Building g in guns) g.Destroy();
        QuestText(quest);
        var delay = quest.PartsListForReading.OfType<QuestPart_Delay>().First();
        Check(delay.State == QuestPartState.Enabled && Math.Abs(delay.TicksLeft - GenDate.TicksPerDay) < 5 && HasHangul(delay.ExpiryInfoPart), "The inspection takes a day: " + delay.ExpiryInfoPart);
        CheckProgram();
        Check(Program.Stage == FrontierProgramStage.OilInspection, "The step waits for the inspection");
        delay.delayTicks = 5;
        for (int i = 0; i < 10; i++) Find.TickManager.DoSingleTick();
        Check(quest.State == QuestState.EndedSuccess, "The inspection passes (" + quest.State + ")");
        // On the way back an enemy turns up: the chews are carried off and sent again when it is over.
        Pawn courier = Couriers.Single(p => p.inventory.Count(chew) == part.count);
        raider = Enemy(); raider.Position = CellFinder.RandomClosewalkCellNear(courier.Position, Home, 8); raider.Notify_Teleported(); raider.stances.stunner.StunFor(60000, null, false);
        for (int i = 0; i < 12000 && courier.Spawned; i++) Find.TickManager.DoSingleTick();
        var visits = Home.GetComponent<MapComponent_QuestVisitors>();
        Check(!courier.Spawned && visits.GetDirectlyHeldThings().Sum(t => t.stackCount) == part.count, "A courier who runs keeps the goods for another try");
        foreach (Pawn p in Couriers) p.Destroy();
        for (int i = 0; i < 9000; i++) Find.TickManager.DoSingleTick();
        Check(Couriers.Count == 0, "Nobody sets out while the enemy is there");
        raider.Destroy();
        for (int i = 0; i < 600 && Couriers.Count == 0; i++) Find.TickManager.DoSingleTick();
        Check(Couriers.Count == 1 && !visits.GetDirectlyHeldThings().Any, "Afterwards the goods are sent again");
        Land();
        Check(Count(Home, chew) == before, "The chews come back (" + Count(Home, chew) + ")");
        CheckProgram();
        foreach (ChoiceLetter letter in Find.LetterStack.LettersListForReading.OfType<ChoiceLetter>().Where(l => l.Label.ToString().Contains("씹을")))
            Write("  letter: " + letter.Label + "\n  | " + letter.Text.Resolve().Replace("\n", "\n  | "));
    }

    void FireMissionStep()
    {
        Site site = Find.WorldObjects.Sites.FirstOrDefault(s => Program.StepQuest.QuestLookTargets.Any(t => t.WorldObject == s)) ?? Find.WorldObjects.Sites.LastOrDefault();
        if (Check(site != null, "A camp is placed"))
        {
            Write("  " + site.Label + ", " + site.Faction?.Name + ", distance " + Find.WorldGrid.ApproxDistanceInTiles(Home.Tile, site.Tile).ToString("F0") + ", points " + site.ActualThreatPoints);
            var protection = GameComponent_CommercialUnionProtection.Current;
            Set(protection, "active", true); Set(protection, "initialCaravansEnabled", true);
            Set(protection, "startTick", Find.TickManager.TicksGame); Set(protection, "expiresTick", Find.TickManager.TicksGame + 60 * GenDate.TicksPerDay);
            Pawn radio = Colonist(Home, Cells(Home, 1).First());
            FireMission(protection, radio);
            Check(Program.Stage == FrontierProgramStage.FireMission, "Shelling the home map does not count");
            Map camp = GetOrGenerateMapUtility.GetOrGenerateMap(site.Tile, new IntVec3(150, 1, 150), null);
            Write("  camp garrison " + camp.mapPawns.AllPawnsSpawned.Count(p => p.HostileTo(Faction.OfPlayer)));
            Check(camp.mapPawns.AllPawnsSpawned.Any(p => p.HostileTo(Faction.OfPlayer)), "The camp is held");
            FireMission(protection, Colonist(camp, Cells(camp, 1).First()));
            Check(Program.Stage == FrontierProgramStage.Completed, "A fire mission at the camp completes the program (" + Program.Stage + ")");
            foreach (Pawn p in camp.mapPawns.FreeColonistsSpawned.ToList()) p.Destroy();
            Find.World.renderer.wantedMode = WorldRenderMode.None;
            Current.Game.CurrentMap = Home;
            Current.Game.DeinitAndRemoveMap(camp, false);
            if (!site.Destroyed) site.Destroy();
        }
    }

    // The whole order: a radio call without the needed goodwill, the caravan's arrival, and real trades with it.
    void Order()
    {
        Quest quest = Program.StepQuest;
        var order = quest.PartsListForReading.OfType<QuestPart_FrontierRefinedOrder>().First();
        Check(quest.State == QuestState.Ongoing, "The order is running (" + quest.State + ")");
        Relations.Unlock(TelegraphCompany.WhitmoreArms);
        GameComponent_FrontierProgram.NotifyCaravanCalled(TelegraphCompany.WhitmoreArms);
        Check(!order.called, "Another company's caravan does not count");
        Relations.Lock(TelegraphCompany.WhitmoreArms);
        Stock("HD_Asphalt", 100); Stock("HD_Naphtha", 200); Stock("Silver", 300);

        // With the free first call spent and no goodwill, the order still brings the caravan.
        var protection = GameComponent_CommercialUnionProtection.Current;
        var dispatch = Home.GetComponent<MapComponent_TelegraphCompanies>();
        ThingDef radioDef = Thing(GameComponent_FrontierProgram.RadioDefName);
        var radio = (Building)GenSpawn.Spawn(ThingMaker.MakeThing(radioDef, GenStuff.DefaultStuffFor(radioDef)), Cells(Home, 5).First(), Home);
        radio.SetFaction(Faction.OfPlayer);
        radio.GetComp<CompPowerTrader>().PowerOn = true;
        var comp = radio.GetComp<CompTelegraphTable>();
        protection.MarkInitialCaravanCallUsed(TelegraphCompany.ContinentalPetroleum);
        var ledger = GameComponent_FinancialGoodwill.Current;
        ledger.Adjust(comp.Provider, -ledger.Get(comp.Provider));
        var company = new[] { TelegraphCompany.ContinentalPetroleum };
        string failure = dispatch.CaravanRequestFailure(comp, company);
        Write("  provider " + comp.Provider?.Name + ", goodwill " + ledger.Get(comp.Provider) + ", radio: " + (failure ?? "ready") + " / " + (comp.TransmissionFailure(comp.Provider, true) ?? "ready"));
        Check(failure == null, "The call needs no goodwill while the order runs");
        Pawn negotiator = Colonist(Home, Cells(Home, 1).First());
        while (negotiator.skills.GetSkill(SkillDefOf.Social).TotallyDisabled) { negotiator.Destroy(); negotiator = Colonist(Home, Cells(Home, 1).First()); }
        negotiator.skills.GetSkill(SkillDefOf.Social).Level = 8;
        if (!Check(dispatch.TryRequestCaravans(negotiator, comp, company, out string reason), "The radio calls the caravan " + reason)) return;
        Check(order.called && Program.Stage == FrontierProgramStage.RefinedOrder, "The call is recorded and the step waits for the goods");
        QuestText(quest);

        dispatch.Schedule(TelegraphCompany.ContinentalPetroleum).ArrivalTick = Find.TickManager.TicksGame;
        Pawn merchant = null;
        for (int i = 0; i < 260 && merchant == null; i++)
        {
            Find.TickManager.DoSingleTick();
            merchant = Home.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.trader != null && p.TraderKind?.defName == TelegraphCompanies.PetroleumTrader);
        }
        if (!Check(merchant != null, "Continental Petroleum's caravan arrives")) return;
        int silver = Count(Home, ThingDefOf.Silver);
        Trade(merchant, negotiator, "HD_Asphalt", -40);
        Check(Math.Abs(order.sold - 140f) < 0.1f, "40 asphalt count for 140 (" + order.sold + ")");
        // What the sale brought in may be lying outside the storage a trade can draw on.
        Stock("Silver", 200);
        Trade(merchant, negotiator, "HD_Naphtha", 20);
        Check(Math.Abs(order.sold - 100f) < 0.1f, "Buying 20 naphtha takes 40 off (" + order.sold + ")");
        Check(Program.Stage == FrontierProgramStage.RefinedOrder, "A part of the order does not complete it");
        QuestText(quest);
        Trade(merchant, negotiator, "HD_Asphalt", -60);
        int before = Count(Home, ThingDefOf.Silver);
        Trade(merchant, negotiator, "HD_Naphtha", -145);
        Land();
        Check(quest.State == QuestState.EndedSuccess && Relations.IsUnlocked(TelegraphCompany.CentralHardwareSupply), "Filling the order completes it and unlocks Central Hardware (" + order.sold + ", " + quest.State + ")");
        Write("  silver before trading " + silver + ", before the last sale " + before + ", after it " + Count(Home, ThingDefOf.Silver));
        Check(Count(Home, ThingDefOf.Silver) - before >= order.bonus, "The bonus arrives");

        // Central Hardware is open now, so the Straw Boss introduces Continental's buyer, whose errand is a real sale.
        QuestlineDef contacts = Def<QuestlineDef>("HD_Questline_Contacts");
        Check(GameComponent_Questlines.Current.GetState(contacts) == QuestlineState.Available || GameComponent_Questlines.Current.StepQuest(contacts, "ContinentalPetroleum") != null, "The contacts have opened (" + GameComponent_Questlines.Current.GetState(contacts) + ")");
        for (int i = 0; i < 260; i++) Find.TickManager.DoSingleTick();
        Quest buyer = GameComponent_Questlines.Current.StepQuest(contacts, "ContinentalPetroleum");
        if (Check(buyer?.State == QuestState.Ongoing, "The buyer's errand is running"))
        {
            QuestText(buyer);
            var errand = buyer.PartsListForReading.OfType<QuestPart_CompanyErrand>().First();
            int kerosene = (int)Math.Ceiling(400f / Thing("HD_Kerosene").BaseMarketValue);
            Stock("HD_Kerosene", kerosene); Stock("HD_Naphtha", 10);
            Trade(merchant, negotiator, "HD_Naphtha", -10);
            Check(errand.done == 0f, "Naphtha does not count (" + errand.done + ")");
            Trade(merchant, negotiator, "HD_Kerosene", -kerosene); Land();
            Check(buyer.State == QuestState.EndedSuccess, kerosene + " kerosene finish it (" + errand.done + ")");
            for (int i = 0; i < 260; i++) Find.TickManager.DoSingleTick();
            var next = GameComponent_Questlines.Current.GetSnapshot(contacts).Steps[1];
            Check(GameComponent_Questlines.Current.GetState(contacts) == QuestlineState.Available && next.LinkedQuest == null && HasHangul(next.StatusNote), "The next contact waits for its company: " + next.StatusNote);
        }

        // The same LOW merchant installs the telegraph line for the price of the scenario's starting money.
        ThingDef money = Thing("HD_Money");
        foreach (Thing note in Home.listerThings.ThingsOfDef(money).ToList()) note.Destroy();
        var network = Home.GetComponent<MapComponent_TelegraphNetwork>();
        Stock("HD_Money", 149);
        Check(!network.TryRequestInstallation(merchant, negotiator, out string shortage), "149 STL do not install a line: " + shortage);
        Stock("HD_Money", 1);
        Check(network.TryRequestInstallation(merchant, negotiator, out string refusal) && network.InstallationRequested, "150 STL install a line " + refusal);
        Check(Home.listerThings.ThingsOfDef(money).Sum(t => t.stackCount) == 0, "The line costs exactly 150 STL");
    }

    void Trade(Pawn merchant, Pawn negotiator, string def, int count)
    {
        TradeSession.SetupWith(merchant, negotiator, false);
        Tradeable item = TradeSession.deal.AllTradeables.FirstOrDefault(t => t.ThingDef?.defName == def);
        if (!Check(item != null, "The caravan trades " + def)) { TradeSession.Close(); return; }
        item.ForceTo(count);
        TradeSession.deal.UpdateCurrencyCount();
        bool done = TradeSession.deal.TryExecute(out bool traded);
        Check(done && traded, "Trade of " + count + " " + def + " goes through");
        TradeSession.Close();
    }

    void FireMission(GameComponent_CommercialUnionProtection protection, Pawn pawn)
    {
        Set(protection, "nextFireSupportTick", 0);
        Check(protection.CanCallFireSupport(pawn, out string reason), "Fire support can be called " + reason);
        protection.GetType().GetMethod("ExecuteFireSupport", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(protection, new object[] { pawn, pawn.Position });
        var strikes = pawn.Map.components.First(c => c.GetType().Name == "MapComponent_HelodMortarSupport");
        ((System.Collections.IList)strikes.GetType().GetField("strikes", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(strikes)).Clear();
    }

    void Make(RecipeDef recipe)
    {
        Pawn smith = Colonist(Home, Cells(Home, 1).First());
        Job job = JobMaker.MakeJob(JobDefOf.DoBill);
        job.bill = new Bill_Production(recipe);
        smith.jobs.curJob = job;
        ThingDef made = recipe.ProducedThingDef;
        RecordsUtility.Notify_BillDone(smith, new List<Thing> { ThingMaker.MakeThing(made, made.MadeFromStuff ? GenStuff.DefaultStuffFor(made) : null) });
        smith.jobs.curJob = null;
        smith.Destroy();
    }

    void CheckProgram() { Set(Program, "nextCheckTick", 0); Find.TickManager.DoSingleTick(); }

    // ---- Trials -------------------------------------------------------------------------------------------------

    static readonly string[] Names = { "Pt1", "Pt2", "Pt3", "Pt4", "Pt5", "Pt6", "Pt7" };

    static QuestPart_WeaponTrial Part(Quest q) => q.PartsListForReading.OfType<QuestPart_WeaponTrial>().First();
    static string Done(Quest q) => string.Join("+", Part(q).objectives.Select(o => o.Done));

    Quest Accept(string name)
    {
        QuestScriptDef root = Def<QuestScriptDef>("HD_Quest_WeaponTrial_" + name);
        // The questline offers the next step by itself, on its next check; otherwise it is made here.
        Quest quest = Find.QuestManager.QuestsListForReading.FirstOrDefault(q => q.root == root && !q.Historical);
        Write("  " + name + (quest != null ? " offered by the questline" : " generated by the check"));
        quest ??= QuestUtility.GenerateQuestAndMakeAvailable(root, 0f);
        QuestText(quest);
        var script = (QuestNode_Root_WeaponTrial)root.root;
        var issue = script.equipment.Concat(script.ammunition).ToList();
        int[] before = issue.Select(i => Count(Home, i.thingDef)).ToArray();
        quest.Accept(null);
        if (name == "Pt1") Walk(); else Land();
        for (int i = 0; i < before.Length; i++)
            Check(Count(Home, issue[i].thingDef) - before[i] == issue[i].count, "  issues " + issue[i].count + " " + issue[i].thingDef.label + " (" + (Count(Home, issue[i].thingDef) - before[i]) + ")");
        return quest;
    }

    void Finish(Quest quest, Action last, string name)
    {
        int silver = Count(Home, ThingDefOf.Silver); float trust = Relations.GetBaseTrust(TelegraphCompany.WhitmoreArms);
        last();
        Check(quest.State == QuestState.EndedSuccess, name + " succeeds (" + Done(quest) + ", " + quest.State + ")");
        Land();
        int pay = ((QuestNode_Root_WeaponTrial)quest.root.root).rewardSilver;
        Check(Count(Home, ThingDefOf.Silver) - silver == pay, "It pays " + pay + " silver (" + (Count(Home, ThingDefOf.Silver) - silver) + ")");
        Check(Relations.GetBaseTrust(TelegraphCompany.WhitmoreArms) - trust > 0f, "It raises Whitmore's trust by " + (Relations.GetBaseTrust(TelegraphCompany.WhitmoreArms) - trust));
    }

    void Trials(int from, int to)
    {
        for (int i = from; i < to; i++)
        {
            string name = Names[i];
            if (name == "Pt6") continue; // split around the reload
            Quest quest = Accept(name);
            switch (name)
            {
                case "Pt1":
                    Kill(Enemy(), "HD_Gun_Auto5_Weapon");
                    Kill(Enemy(faction: false), "HD_Building_M1914Hotchkiss");
                    Pawn manhunter = Animal(); manhunter.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.ManhunterPermanent, forced: true);
                    Check(manhunter.InMentalState && manhunter.HostileTo(Faction.OfPlayer), "A manhunter is hostile");
                    Kill(manhunter, "HD_Building_M1914Hotchkiss");
                    Pawn scaria = Animal(); scaria.health.AddHediff(HediffDefOf.Scaria); Kill(scaria, "HD_Building_M1914Hotchkiss");
                    Kill(Enemy(), "HD_Building_M1914Hotchkiss", instigator: Enemy());
                    Check(Done(quest) == "0", "Another gun, a colonist, a manhunter, scaria and another shooter do not count (" + Done(quest) + ")");
                    for (int n = 0; n < 3; n++) Kill(Enemy(), "HD_Building_M1914Hotchkiss");
                    // Bleeding out after a hit.
                    Pawn bled = Enemy(); bled.TakeDamage(Blow("HD_Gun_M1914Hotchkiss_TurretGun", 3f)); if (!bled.Dead) bled.Kill(null);
                    Check(Done(quest) == "4", "Three kills and one death from wounds count (" + Done(quest) + ")");
                    Strip();
                    Resupply(quest);
                    Finish(quest, () => Kill(Enemy(), "HD_Gun_M1914Hotchkiss_TurretGun"), name);
                    break;
                case "Pt2":
                    for (int n = 0; n < 7; n++) Kill(Enemy(), "HD_Gun_Auto5_Weapon");
                    Check(Done(quest) == "7", "Seven kills count (" + Done(quest) + ")");
                    Finish(quest, () => Kill(Enemy(), "HD_Gun_Auto5_Weapon"), name);
                    break;
                case "Pt3":
                    Kill(Enemy(), "HD_Gun_M1941_Weapon");
                    for (int n = 0; n < 4; n++) Kill(Mech(), "HD_Gun_M1941_Weapon");
                    Check(Done(quest) == "4", "Four mechanoids count and a human does not (" + Done(quest) + ")");
                    Finish(quest, () => Kill(Mech(), "HD_Gun_M1941_Weapon"), name);
                    break;
                case "Pt4":
                    Kill(Enemy(distance: 25), "HD_Gun_M14_Weapon");
                    for (int n = 0; n < 2; n++) Kill(Enemy(distance: 34), "HD_Gun_M14_Weapon");
                    Check(Done(quest) == "2", "Only kills beyond 30 tiles count (" + Done(quest) + ")");
                    Finish(quest, () => Kill(Enemy(distance: 34), "HD_Gun_M14_Weapon"), name);
                    break;
                case "Pt5":
                    Kill(Enemy(distance: 12), "HD_Gun_P320_Weapon");
                    Kill(Enemy(distance: 5), "HD_Gun_M14_Weapon");
                    for (int n = 0; n < 2; n++) Kill(Enemy(distance: 5), "HD_Gun_MP5_Weapon");
                    Check(Done(quest) == "2", "Only 9mm kills within 8 tiles count (" + Done(quest) + ")");
                    Finish(quest, () => Kill(Enemy(distance: 5), "HD_Gun_P320_Weapon"), name);
                    break;
                case "Pt7":
                    for (int n = 0; n < 4; n++) Kill(Enemy(), "HD_Gun_M79_Weapon");
                    Kill(Mech(), "HD_Gun_M79_Weapon");
                    Check(Done(quest) == "3+1", "Each objective counts its own targets (" + Done(quest) + ")");
                    Finish(quest, () => Kill(Mech(), "HD_Gun_M79_Weapon"), name);
                    break;
            }
            Clean();
        }
    }

    static List<Pawn> Visitors => Home.mapPawns.AllPawnsSpawned.Where(p => p.GetLord()?.LordJob is LordJob_QuestCollector).ToList();
    static List<Pawn> Couriers => Home.mapPawns.AllPawnsSpawned.Where(p => p.GetLord()?.LordJob is LordJob_QuestCourier).ToList();

    /// <summary>One delivery on foot, all the way.</summary>
    void Walk()
    {
        Pawn[] couriers = Couriers.ToArray();
        if (!Check(couriers.Length == 2 && couriers.All(p => p.Faction == Low), "Two people of the Association bring the delivery (" + couriers.Length + ")")) return;
        IntVec3 from = couriers[0].Position; int ticks = 0;
        while (ticks < 30000 && couriers.Any(p => p.inventory.innerContainer.Any))
        {
            Find.TickManager.DoSingleTick();
            if (++ticks % 3000 == 0) Write("  " + ticks + ": " + string.Join("; ", couriers.Select(p => p.Position + " " + p.CurJobDef + " speed " + p.GetStatValue(StatDefOf.MoveSpeed).ToString("0.0") + (p.Downed ? " downed" : ""))) + " to " + ((couriers[0].GetLord()?.LordJob as LordJob_QuestCourier)?.Spot));
        }
        Check(couriers.All(p => !p.inventory.innerContainer.Any), "They walk in from " + from + " and set it down at " + couriers[0].Position + " after " + ticks + " ticks");
        Check(couriers.All(p => !p.Spawned || p.GetLord()?.CurLordToil is LordToil_ExitMap), "Then they leave");
        foreach (Pawn p in couriers) if (!p.Destroyed) p.Destroy();
    }

    /// <summary>The Hodgkiss holds one strip, and its gunner takes the next from a pile within reach.</summary>
    void Strip()
    {
        ThingDef def = Thing("HD_Building_M1914Hotchkiss"), round = Thing("HD_11x59mmRMixedRound");
        // Nobody to shoot at, so that only the feeding changes the count.
        foreach (Pawn p in Home.mapPawns.AllPawnsSpawned.Where(p => p.HostileTo(Faction.OfPlayer)).ToList()) p.Destroy();
        IntVec3 cell = Cells(Home, 3).Last();
        var gun = (Building_TurretGun)ThingMaker.MakeThing(def); gun.SetFactionDirect(Faction.OfPlayer); GenSpawn.Spawn(gun, cell, Home);
        var fuel = gun.GetComp<CompRefuelable>(); Pawn gunner = Colonist(Home, gun.InteractionCell);
        Thing far = ThingMaker.MakeThing(round); far.stackCount = 60; GenSpawn.Spawn(far, cell + new IntVec3(3, 0, 1), Home); far.SetForbidden(true);
        void Man(int ticks)
        {
            for (int i = 0; i < ticks; i++)
            {
                if (gunner.CurJobDef != JobDefOf.ManTurret) { var job = JobMaker.MakeJob(JobDefOf.ManTurret, gun); job.playerForced = true; gunner.jobs.StartJob(job, JobCondition.InterruptForced); }
                Find.TickManager.DoSingleTick();
            }
        }
        Man(200);
        Check(fuel.Props.fuelCapacity == 24 && fuel.Fuel == 0, "It holds 24 rounds and takes none from out of reach (" + fuel.Fuel + ")");
        Thing pile = ThingMaker.MakeThing(round); pile.stackCount = 60; GenSpawn.Spawn(pile, cell + new IntVec3(2, 0, 0), Home);
        Man(200);
        Check(fuel.Fuel == 24 && gun.GetComp<CompFeedStripTurret>().RoundsOnStrip == 24, "The gunner feeds one strip (" + fuel.Fuel + ", pile " + (pile.Destroyed ? 0 : pile.stackCount) + ")");
        fuel.ConsumeFuel(24); Man(200);
        Check(fuel.Fuel == 24, "And the next when it is empty (" + fuel.Fuel + ", job " + gunner.CurJobDef + ", pile " + (pile.Destroyed ? "gone" : pile.stackCount + " at " + pile.PositionHeld + (pile.Spawned ? "" : " held")) + ")");
        foreach (Thing t in new Thing[] { gun, gunner, far, pile }) if (!t.Destroyed) t.Destroy();
    }

    void Resupply(Quest quest)
    {
        ThingDef gun = Thing("HD_Building_M1914Hotchkiss"), round = Thing("HD_11x59mmRMixedRound"), money = Thing("HD_Money");
        var part = Part(quest); string done = Done(quest);
        void Remove(ThingDef def) { foreach (Thing t in All(Home).Where(t => t.def == def).ToList()) (t.ParentHolder is MinifiedThing box ? box : t).Destroy(); }
        void Wait() { for (int i = 0; i < 1300; i++) Find.TickManager.DoSingleTick(); }
        List<ChoiceLetter_WeaponTrial> Letters() => Find.LetterStack.LettersListForReading.OfType<ChoiceLetter_WeaponTrial>().Where(l => l.quest == quest).ToList();
        Wait();
        Check(!part.Stopped && Letters().Count == 0, "The trial goes on while gun and rounds are there");
        Remove(round); Wait();
        Check(part.AmmunitionGone && !part.WeaponLost && Letters().Count == 1, "It stops when the rounds are gone (" + part.AmmunitionGone + ", " + part.WeaponLost + ", " + Letters().Count + " letters)");
        foreach (var l in Letters()) Write("  letter: " + l.Label + "\n  | " + l.Text.Resolve().Replace("\n", "\n  | ") + "\n  options " + l.Choices.Count());
        QuestText(quest);
        foreach (Thing note in All(Home).Where(t => t.def == money).ToList()) note.Destroy();
        Check(!WeaponTrialResupply.TryBuy(part, false, out string refusal), "Without money nothing is sent: " + refusal);
        int ammoPrice = WeaponTrialResupply.Price(part.ammunition), gunPrice = WeaponTrialResupply.Price(part.equipment);
        Stock("HD_Money", ammoPrice);
        Check(WeaponTrialResupply.TryBuy(part, false, out _) && Count(Home, money) == 0, "The rounds cost " + ammoPrice + " STL");
        Check(!part.Stopped, "Rounds on their way count");
        Land();
        Check(Count(Home, round) == 240 && Count(Home, gun) == 1, "Only ten strips come (" + Count(Home, round) + ", guns " + Count(Home, gun) + ")");
        Remove(gun); Wait();
        Check(part.WeaponLost && !part.AmmunitionGone, "It stops when the gun is lost");
        Stock("HD_Money", gunPrice);
        Check(WeaponTrialResupply.TryBuy(part, true, out _), "The gun costs " + gunPrice + " STL");
        Land();
        Check(Count(Home, gun) == 1 && Count(Home, round) == 240, "Only the gun comes (" + Count(Home, gun) + ", rounds " + Count(Home, round) + ")");
        Wait();
        Check(!part.Stopped && Letters().Count(l => l.CanShowInLetterStack) == 0 && Done(quest) == done, "The trial resumes with its record (" + Done(quest) + ")");
    }

    // ---- Contacts -----------------------------------------------------------------------------------------------

    void Contacts()
    {
        Write("-- contacts");
        Check(GameComponent_FrontierProgram.HasCommLink(), "The settlement is connected for the contacts");
        QuestlineDef low = Def<QuestlineDef>("HD_Questline_Contacts");
        foreach (var step in low.steps)
        {
            for (int i = 0; i < 520; i++) Find.TickManager.DoSingleTick();
            if (GameComponent_Questlines.Current.IsStepCompleted(low, step.id)) { Write("  " + step.id + " was completed before"); continue; }
            Quest quest = GameComponent_Questlines.Current.StepQuest(low, step.id);
            if (!Check(quest?.State == QuestState.Ongoing, step.label + " is running")) return;
            Check(Find.LetterStack.LettersListForReading.Any(l => l.Label.ToString() == step.introLabel), "Its introduction arrives: " + step.introLabel);
            Errand(quest);
        }
        for (int i = 0; i < 260; i++) Find.TickManager.DoSingleTick();
        Check(GameComponent_Questlines.Current.GetState(low) == QuestlineState.Completed, "Everybody on the frontier has been met");
    }

    void Errand(Quest quest)
    {
        QuestText(quest);
        var errand = quest.PartsListForReading.OfType<QuestPart_CompanyErrand>().First();
        Check(GameComponent_FrontierProgram.SponsorsCaravan(errand.company), "Its company can be called meanwhile");
        float trust = Relations.GetBaseTrust(errand.company); int silver = Count(Home, ThingDefOf.Silver);
        if (errand.amount > 1)
        {
            Do(errand, errand.amount - 1);
            Check(quest.State == QuestState.Ongoing, "Not enough business does not finish it");
            Relations.RecordPaymentTrust(errand.company == TelegraphCompany.HarvestMart ? TelegraphCompany.Loomwing : TelegraphCompany.HarvestMart, 5000);
            Check(quest.State == QuestState.Ongoing, "Business with others does not count");
        }
        string Client() => errand.Brief.Client;
        string named = Client();
        // A later errand of the same contact goes by the alias.
        int id = quest.id; quest.id = int.MaxValue;
        var earlier = Quest.MakeRaw(); earlier.AddPart(new QuestPart_CompanyErrand { company = errand.company }); Find.QuestManager.Add(earlier);
        Check(named != Client() && HasHangul(Client()), "The contact is " + named + " first, " + Client() + " later");
        Find.QuestManager.Remove(earlier); quest.id = id;
        Do(errand, 1); Land();
        Check(quest.State == QuestState.EndedSuccess && Relations.GetBaseTrust(errand.company) - trust == errand.rewardTrust && Count(Home, ThingDefOf.Silver) - silver == errand.rewardSilver,
            errand.company + " is done: trust +" + (Relations.GetBaseTrust(errand.company) - trust) + ", silver " + (Count(Home, ThingDefOf.Silver) - silver));
    }

    void Do(QuestPart_CompanyErrand errand, int value)
    {
        if (errand.kind == CompanyErrandKind.Pay) Relations.RecordPaymentTrust(errand.company, value);
        else if (errand.kind == CompanyErrandKind.Trade) Relations.RecordTradeTrust(errand.company, value);
        else errand.Add(value);
    }

    /// <summary>What real fired rounds, a grenade and a 40mm round report as the weapon and projectile.</summary>
    void RealProjectiles()
    {
        Write("-- real projectiles");
        foreach ((string trial, string weapon, string projectile, int distance) in new[]
        {
            ("Pt2", "HD_Gun_Auto5_Weapon", null, 5), ("Pt3", "HD_Gun_M1941_Weapon", null, 8), ("Pt4", "HD_Gun_M14_Weapon", null, 33),
            ("Pt5", "HD_Gun_P320_Weapon", "HD_Bullet_919M882_Proj", 5), ("Pt5", "HD_Gun_MP5_Weapon", "HD_Bullet_919Tracer_Proj", 5),
            ("Pt6", "HD_Grenade_M67_Item", "HD_Projectile_M67_Round", 6), ("Pt7", "HD_Gun_M79_Weapon", null, 12),
            ("Pt1", "HD_Gun_M1914Hotchkiss_TurretGun", null, 8),
        })
        {
            Clean();
            Quest quest = QuestUtility.GenerateQuestAndMakeAvailable(Def<QuestScriptDef>("HD_Quest_WeaponTrial_" + trial), 0f);
            quest.Accept(null); Land();
            ThingDef gun = Thing(weapon);
            ThingDef shot = projectile != null ? Thing(projectile) : gun.Verbs.Select(v => v.defaultProjectile).FirstOrDefault(p => p != null);
            if (!Check(shot != null, weapon + " has a projectile")) continue;
            Pawn shooter = Shooter(); IntVec3 post = shooter.Position;
            // Armed bystanders would finish off the targets with weapons of their own.
            foreach (Pawn p in Home.mapPawns.AllPawnsSpawned.Where(p => p != shooter && p.equipment?.Primary != null).ToList())
                if (p.Faction == Faction.OfPlayer) p.equipment.DestroyAllEquipment(); else p.Destroy();
            int fired = 0; Pawn last = null;
            foreach (WeaponTrialObjective o in Part(quest).objectives) Write("  " + trial + " weapons " + string.Join(", ", o.weapons) + "; projectiles " + string.Join(", ", o.projectiles));
            while (Done(quest).All(c => c is '0' or '+') && fired < 150)
            {
                shooter.Position = post; shooter.Notify_Teleported();
                Pawn enemy = trial == "Pt3" ? Mech(distance) : Enemy(distance: distance);
                last = enemy;
                IntVec3 stand = enemy.Position;
                for (int n = 0; n < 75 && !enemy.Dead && enemy.Spawned && Done(quest).All(c => c is '0' or '+'); n++, fired++)
                {
                    // Both walk about; each round is fired at the set distance.
                    shooter.Position = post; shooter.Notify_Teleported();
                    enemy.Position = stand; enemy.Notify_Teleported();
                    var p = (Projectile)GenSpawn.Spawn(shot, shooter.Position, Home);
                    Thing equipment = ThingMaker.MakeThing(gun, gun.MadeFromStuff ? GenStuff.DefaultStuffFor(gun) : null);
                    p.Launch(shooter, shooter.DrawPos, enemy, enemy, ProjectileHitFlags.IntendedTarget, false, equipment);
                    for (int t = 0; t < 400 && (!p.Destroyed || Home.listerThings.ThingsOfDef(shot).Count > 0); t++) Find.TickManager.DoSingleTick();
                }
            }
            Check(Done(quest).Any(c => c is not '0' and not '+'), trial + ": " + weapon + " firing " + shot.defName + " (" + shot.thingClass.Name + ") counts (" + Done(quest) + " after " + fired + " shots; last target " + (last == null ? "none" : Seen(last)) + ", wounds by " + string.Join(", ", (last?.health.hediffSet.hediffs ?? new()).OfType<Hediff_Injury>().Select(h => h.sourceDef?.defName).Distinct()) + ")");
            quest.End(QuestEndOutcome.Unknown, false);
        }
    }

    static string Seen(Pawn pawn)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        object memory = ((System.Collections.IEnumerable)typeof(GameComponent_WeaponTrials).GetField("memories", any).GetValue(GameComponent_WeaponTrials.Current))
            .Cast<object>().FirstOrDefault(m => m.GetType().GetField("victim").GetValue(m) == pawn);
        return "dead " + pawn.Dead + ", counts " + WeaponTrials.Counts(pawn) + (memory == null ? ", no hit remembered"
            : ", " + string.Join(", ", new[] { "weapon", "projectile", "distance" }.Select(f => f + " " + memory.GetType().GetField(f).GetValue(memory))));
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------

    static void Set(object target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    /// <summary>The quicktest map is random; its middle is made open ground so that the checks always find room.</summary>
    static void Level()
    {
        foreach (IntVec3 c in GenRadial.RadialCellsAround(Home.Center, 45, true).Where(c => c.InBounds(Home)))
        {
            foreach (Thing t in c.GetThingList(Home).Where(t => t.def.destroyable && t.def.category is (ThingCategory.Building or ThingCategory.Plant)).ToList()) if (!t.Destroyed) t.Destroy();
            Home.roofGrid.SetRoof(c, null);
            if (!c.Standable(Home) || c.GetTerrain(Home).IsWater) Home.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
        }
        Home.fogGrid.ClearAllFog();
    }

    static IEnumerable<IntVec3> Cells(Map map, int margin) => GenRadial.RadialCellsAround(map.Center, 50, true)
        .Where(c => CellRect.CenteredOn(c, margin).InBounds(map) && CellRect.CenteredOn(c, margin).Cells.All(x => x.Standable(map) && x.GetFirstThing<Pawn>(map) == null));

    static Pawn shooter;
    static Pawn Shooter()
    {
        if (shooter == null || !shooter.Spawned || shooter.Map != Home) shooter = Colonist(Home, Cells(Home, 1).First());
        return shooter;
    }

    static Pawn Colonist(Map map, IntVec3 cell) => (Pawn)GenSpawn.Spawn(PawnGenerator.GeneratePawn(PawnKindDefOf.Colonist, Faction.OfPlayer), cell, map);

    static readonly List<Pawn> spawned = new();
    static Pawn Put(Pawn pawn, int distance)
    {
        Pawn from = Shooter();
        IntVec3 cell = GenRadial.RadialCellsAround(from.Position, distance + 1.5f, false)
            .First(c => c.InBounds(from.Map) && c.Standable(from.Map) && c.DistanceTo(from.Position) >= distance);
        spawned.Add(pawn);
        return (Pawn)GenSpawn.Spawn(pawn, cell, from.Map);
    }

    static Pawn Enemy(int distance = 10, bool faction = true) => Put(PawnGenerator.GeneratePawn(PawnKindDefOf.Pirate,
        faction ? Find.FactionManager.AllFactions.First(f => f.def.humanlikeFaction && !f.def.hidden && f.HostileTo(Faction.OfPlayer)) : Faction.OfPlayer), distance);
    static Pawn Mech(int distance = 10) => Put(PawnGenerator.GeneratePawn(Def<PawnKindDef>("Mech_Scyther"), Faction.OfMechanoids), distance);
    static Pawn Animal() => Put(PawnGenerator.GeneratePawn(Def<PawnKindDef>("Muffalo"), null), 10);

    static void Clean()
    {
        foreach (Pawn p in spawned) { if (p.Corpse is { Destroyed: false } corpse) corpse.Destroy(); else if (!p.Destroyed) p.Destroy(); }
        spawned.Clear();
    }

    static DamageInfo Blow(string weapon, float amount, Pawn instigator = null) =>
        new(DamageDefOf.Bullet, amount, 999f, -1f, instigator ?? Shooter(), null, Thing(weapon));

    void Kill(Pawn pawn, string weapon, Pawn instigator = null)
    {
        BodyPartRecord core = pawn.RaceProps.body.corePart;
        for (int i = 0; i < 40 && !pawn.Dead; i++)
        {
            DamageInfo blow = Blow(weapon, 60f, instigator); blow.SetHitPart(core); pawn.TakeDamage(blow);
        }
        if (!pawn.Dead) Check(false, "A test pawn died");
    }

    /// <summary>Takes about this share of a pawn's health, spread so that no part is lost.</summary>
    void Hurt(Pawn pawn, string weapon, float share = 0.55f)
    {
        float start = pawn.health.summaryHealth.SummaryHealthPercent;
        for (int i = 0; i < 200 && !pawn.Dead && start - pawn.health.summaryHealth.SummaryHealthPercent < share; i++)
        {
            BodyPartRecord part = pawn.health.hediffSet.GetNotMissingParts(depth: BodyPartDepth.Outside)
                .Where(p => p.depth == BodyPartDepth.Outside).OrderByDescending(p => pawn.health.hediffSet.GetPartHealth(p)).First();
            pawn.TakeDamage(new DamageInfo(DamageDefOf.Blunt, 2f, 999f, -1f, Shooter(), part, Thing(weapon)));
        }
        Write("  hurt to " + pawn.health.summaryHealth.SummaryHealthPercent.ToString("P0") + (pawn.Dead ? " (dead)" : ""));
    }

    static int Count(Map map, ThingDef def) => All(map).Where(t => t.def == def).Sum(t => t.stackCount);
    // Also what colonists carry or have hauled away, and unopened drop pods.
    static List<Thing> All(Map map)
    {
        var result = new List<Thing>();
        ThingOwnerUtility.GetAllThingsRecursively(map, ThingRequest.ForGroup(ThingRequestGroup.Everything), result, true, null, true);
        return result;
    }

    void Stock(string def, int count)
    {
        IntVec3 cell = Cells(Home, 4).Skip(40).First();
        var zone = Home.zoneManager.ZoneAt(cell) as Zone_Stockpile;
        if (zone == null)
        {
            zone = new Zone_Stockpile(StorageSettingsPreset.DefaultStockpile, Home.zoneManager);
            Home.zoneManager.RegisterZone(zone);
            foreach (IntVec3 c in CellRect.CenteredOn(cell, 3).Cells) zone.AddCell(c);
        }
        zone.settings.filter.SetAllow(Thing(def), true);
        for (int left = count; left > 0;)
        {
            Thing thing = ThingMaker.MakeThing(Thing(def)); thing.stackCount = Math.Min(left, thing.def.stackLimit); left -= thing.stackCount;
            GenSpawn.Spawn(thing, zone.Cells.First(c => c.GetFirstItem(Home) == null), Home);
        }
    }

    /// <summary>Runs until every drop pod is open and every courier, moved to the spot, has set down the goods and gone.</summary>
    static void Land()
    {
        foreach (Pawn p in Couriers) { p.Position = ((LordJob_QuestCourier)p.GetLord().LordJob).Spot; p.Notify_Teleported(); }
        for (int i = 0; i < 1500 && (i < 5 || Couriers.Any(p => p.inventory.innerContainer.Any) || Home.listerThings.AllThings.Any(t => t is Skyfaller or ActiveTransporter)); i++) Find.TickManager.DoSingleTick();
        foreach (Pawn p in Couriers) p.Destroy();
    }
}
