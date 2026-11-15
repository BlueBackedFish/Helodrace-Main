using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Tests.BodyVariants;

public sealed class Checks : GameComponent
{
    private int phase;
    private Pawn pawn, worldPawn, tinyMale;
    private Apparel armor, cap, originalShirt;
    private string savedSize;
    private bool started, load;
    private string output;
    public Checks(Game game) { }
    public override void ExposeData()
    {
        Scribe_Values.Look(ref phase, "bodyVariantTestPhase");
        Scribe_Values.Look(ref savedSize, "bodyVariantTestSize");
        Scribe_References.Look(ref pawn, "bodyVariantTestPawn");
        Scribe_References.Look(ref worldPawn, "bodyVariantTestWorldPawn");
        Scribe_References.Look(ref tinyMale, "bodyVariantTestTinyMale");
        Scribe_References.Look(ref armor, "bodyVariantTestArmor");
        Scribe_References.Look(ref cap, "bodyVariantTestCap");
        Scribe_References.Look(ref originalShirt, "bodyVariantTestShirt");
    }
    private void Check(bool value, string text)
    {
        if (!value) throw new InvalidOperationException(text);
        File.AppendAllText(Path.Combine(output, "checks.txt"), "PASS: " + text + "\n");
    }
    private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);
    private static Apparel Wear(Pawn p, string name)
    {
        var apparel = (Apparel)ThingMaker.MakeThing(Def(name), GenStuff.DefaultStuffFor(Def(name)));
        p.apparel.Wear(apparel, false);
        return apparel;
    }
    private void Graphic(Apparel apparel, string label)
    {
        Check(ApparelGraphicRecordGetter.TryGetGraphicApparel(apparel, pawn.story.bodyType, false, out var record), label + " graphic record");
        foreach (Rot4 facing in new[] { Rot4.South, Rot4.North, Rot4.East, Rot4.West })
            Check(record.graphic.MatAt(facing).mainTexture != BaseContent.BadTex, label + " " + facing + " texture");
    }
    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdBodyVariants", out output)) return;
        started = true;
        try
        {
            Directory.CreateDirectory(output);
            if (phase == 0) Run();
            else if (phase == 1)
            {
                Check(!RaidSettings.BodyVariants && !HelodBodyVariants.Active(pawn), "Reload honors changed global setting");
                Check(pawn.apparel.WornApparel.Any(a => a.def.defName == "HD_Apparel_Hoodie")
                    && pawn.apparel.WornApparel.Any(a => a.def.defName == "Apparel_Pants"), "Existing save changes back to original-body hoodie and pants");
                Check(pawn.apparel.WornApparel.Contains(armor) && pawn.apparel.WornApparel.Contains(cap), "Armor and headgear survive save/load and setting change");
                Check(HelodBodyVariants.SizeFor(pawn) == savedSize, "Saved body variant does not reroll while disabled");
                Check(HelodBodyVariants.SizeFor(tinyMale) == "None", "Male with a stored variant still draws None after save/load");
                Check(originalShirt.Spawned && !originalShirt.Destroyed, "Removed original garment survives save/load");
                Check(worldPawn.apparel.WornApparel.Any(a => a.def.defName == "Apparel_Pants"), "World pawn migrates on loading with changed setting");
                Graphic(pawn.apparel.WornApparel.First(a => a.def.defName == "HD_Apparel_Hoodie"), "Original-body hoodie");
                Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(PawnRenderNodeWorker_Apparel_Body), "ScaleFor"))
                    ?.Postfixes.Any(p => p.PatchMethod.DeclaringType == typeof(Patch_HelodHoodieFit)) == true,
                    "Original-body hoodie fit patch is installed on actual 1.7 renderer");
                HelodraceBase.Instance.RaidOptions.bodyVariants = true;
                HelodBodyVariants.ApplyToLoadedPawns();
                Check(HelodBodyVariants.SizeFor(pawn) == savedSize, "Re-enabling restores saved variant");
                Check(HelodBodyVariants.SizeFor(tinyMale) == "None", "Re-enabling keeps males on None");
                var hoodie = pawn.apparel.WornApparel.First(a => a.def.defName == "HD_Apparel_Hoodie");
                HelodBodyVariants.ApplyToLoadedPawns();
                Check(pawn.apparel.WornApparel.Contains(hoodie), "Repeated synchronization does not replace garments");
                File.AppendAllText(Path.Combine(output, "checks.txt"), "COMPLETE\n");
                Waylith.EngineApplication.Instance.Quit(0);
            }
        }
        catch (Exception ex)
        {
            File.AppendAllText(Path.Combine(output, "checks.txt"), "FAIL: " + ex + "\n");
            Log.Error(ex.ToString()); Waylith.EngineApplication.Instance.Quit(1);
        }
    }
    public override void GameComponentUpdate()
    {
        if (!load) return;
        load = false;
        GameDataSaveLoader.LoadGame("HelodBodyVariants");
    }
    // Child clothes fitted to the None frame: hoodie and kid pants need that frame, the cap does not.
    private void ChildApparel(Pawn child)
    {
        string[] kidClothes = { "HD_Apparel_Hoodie", "Apparel_KidPants", "HD_Apparel_BaseballCap" };
        Check(HelodRendering.DefaultBodyPath(child) == HelodBodyVariants.ChildBodyPath, "Child draws the None frame with body variants on");
        foreach (string name in kidClothes)
        {
            Check(HelodRace.CanWear(child, Def(name)) && Def(name).apparel.PawnCanWear(child, true), name + " is wearable by a None-frame child");
            var apparel = Wear(child, name);
            Check(child.apparel.WornApparel.Contains(apparel), name + " is actually worn by the child");
            Check(ApparelGraphicRecordGetter.TryGetGraphicApparel(apparel, child.story.bodyType, false, out var record), name + " child graphic record");
            foreach (Rot4 facing in new[] { Rot4.South, Rot4.North, Rot4.East, Rot4.West })
                Check(record.graphic.MatAt(facing).mainTexture != BaseContent.BadTex, name + " child " + facing + " texture " + record.graphic.path);
        }
        Check(!Def("Apparel_BasicShirt").apparel.PawnCanWear(child, true) && !Def("HD_Apparel_CarvalyUniform").apparel.PawnCanWear(child, true),
            "Adult shirts and uniforms stay unavailable to children");
        child.apparel.DestroyAll();
        bool saved = HelodraceBase.Instance.RaidOptions.bodyVariants;
        HelodraceBase.Instance.RaidOptions.bodyVariants = false;
        foreach (Gene gene in child.genes.GenesListForReading.Where(g => HelodSkin.IsSkinGene(g.def)).ToList()) child.genes.RemoveGene(gene);
        Check(HelodRendering.DefaultBodyPath(child) == HelodBodyVariants.ChildBodyPath && HelodRace.ChildScale(child) > 1f
            && HelodRace.CanWear(child, Def("HD_Apparel_Hoodie")) && HelodRace.CanWear(child, Def("Apparel_KidPants"))
            && HelodRace.CanWear(child, Def("HD_Apparel_BaseballCap")),
            "A fair child with body variants off also draws the scaled None frame and wears the child clothes");
        var bodyNode = new PawnRenderNode_HelodBody(child, new PawnRenderNodeProperties(), child.Drawer.renderer.renderTree);
        Check(bodyNode.GraphicFor(child).path == HelodBodyVariants.ChildBodyPath, "Fair child body graphic is the None frame with variants off");
        HelodraceBase.Instance.RaidOptions.bodyVariants = saved;
        var human = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
            fixedBiologicalAge: 6, fixedChronologicalAge: 6, developmentalStages: DevelopmentalStage.Child));
        Check(HelodRace.CanWear(human, Def("Apparel_KidPants")) && !HelodRace.CanWear(human, Def("HD_Apparel_Hoodie")), "Human children keep vanilla kid pants and no Helod hoodie");
        Find.WorldPawns.PassToWorld(human, PawnDiscardDecideMode.KeepForever);
    }

    private static readonly System.Collections.Generic.List<string> facialPaths = new System.Collections.Generic.List<string>();
    public static void FacialProbe(string __result)
    {
        if (__result != null && __result.Contains("Heads_Blank")) facialPaths.Add(__result);
    }

    // With Facial Animation loaded, the blank head follows the skin gene, baby stage and ghoul state.
    private void FacialSkin()
    {
        Type headComp = AccessTools.TypeByName("FacialAnimation.HeadControllerComp");
        if (headComp == null) { File.AppendAllText(Path.Combine(output, "checks.txt"), "SKIP: Facial Animation not loaded\n"); return; }
        var probe = new Harmony("helodrace.tests.bodyvariants.facial");
        probe.Patch(AccessTools.Method(AccessTools.TypeByName("FacialAnimation.GraphicHelper"), "GetTexPathPrefix"),
            postfix: new HarmonyMethod(typeof(Checks), nameof(FacialProbe)) { priority = Priority.Last });
        string HeadPath(Pawn p)
        {
            facialPaths.Clear();
            ThingComp comp = p.AllComps.First(c => headComp.IsInstanceOfType(c));
            AccessTools.Method(headComp, "InitializeIfNeed").Invoke(comp, null);
            AccessTools.Method(headComp, "SetDirty").Invoke(comp, null);
            AccessTools.Method(headComp, "ReloadIfNeed").Invoke(comp, null);
            return facialPaths.LastOrDefault();
        }
        void SetSkin(Pawn p, string gene)
        {
            foreach (Gene g in p.genes.GenesListForReading.Where(g => HelodSkin.IsSkinGene(g.def)).ToList()) p.genes.RemoveGene(g);
            p.genes.AddGene(DefDatabase<GeneDef>.GetNamed(gene), false);
        }
        var adult = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer, fixedGender: Gender.Female));
        var baby = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer,
            fixedBiologicalAge: 0.5f, fixedChronologicalAge: 0.5f, developmentalStages: DevelopmentalStage.Baby, allowDowned: true));
        foreach (var (gene, suffix) in new[] { ("HD_Gene_Skin_Fair", ""), ("HD_Gene_Skin_Tanned", "_Tanned"), ("HD_Gene_Skin_Freckled", "_Freckles"), ("HD_Gene_Skin_Ebony", "_Ebony") })
        {
            foreach (var (p, stage) in new[] { (adult, ""), (baby, "_Baby") })
            {
                SetSkin(p, gene);
                string path = HeadPath(p);
                string expected = "Things/Pawn/Helod/Heads_Blank/Helod" + stage + suffix;
                Check(path != null && path.StartsWith(expected) && (path.Length == expected.Length || path[expected.Length] == '/'),
                    "Facial blank head for " + gene + (stage == "" ? " adult" : " baby") + ": " + path);
                Check(ContentFinder<UnityEngine.Texture2D>.Get(expected + "/Unisex/normal_south", false) != null, "Facial head texture exists: " + expected);
            }
        }
        if (ModsConfig.AnomalyActive)
        {
            MutantUtility.SetPawnAsMutantInstantly(adult, MutantDefOf.Ghoul);
            string path = HeadPath(adult);
            Check(adult.IsGhoul && path != null && path.StartsWith("Things/Pawn/Helod/Heads_Blank/Helod_Ghoul"), "Ghoul Helod uses the ghoul facial head: " + path);
        }
        probe.UnpatchAll(probe.Id);
        Find.WorldPawns.PassToWorld(adult, PawnDiscardDecideMode.KeepForever);
        Find.WorldPawns.PassToWorld(baby, PawnDiscardDecideMode.KeepForever);
    }

    // Underwear is drawn only for the variant frames, sits under every other layer and has male trunks.
    private void Underwear()
    {
        ThingDef def = Def("HD_Apparel_SportUnderwear");
        var female = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer, fixedGender: Gender.Female));
        var male = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer, fixedGender: Gender.Male));
        female.apparel.DestroyAll(); male.apparel.DestroyAll();
        var comp = female.TryGetComp<CompHelodBodyVariant>();
        foreach (int size in Enumerable.Range(0, 6))
        {
            AccessTools.Field(typeof(CompHelodBodyVariant), "variant").SetValue(comp, size);
            string label = HelodBodyVariants.Sizes[size] + " underwear";
            Check(HelodRace.CanWear(female, def) && def.apparel.PawnCanWear(female, true), label + " permission");
            var underwear = Wear(female, "HD_Apparel_SportUnderwear");
            var hoodie = Wear(female, "HD_Apparel_Hoodie");
            var pants = Wear(female, "HD_Apparel_UCPPants");
            Check(female.apparel.WornApparel.Contains(underwear) && female.apparel.WornApparel.Contains(hoodie) && female.apparel.WornApparel.Contains(pants),
                label + " is worn together with hoodie and pants");
            Check(female.apparel.WornApparel.First() == underwear, label + " draws beneath the other clothes");
            Check(HelodBodyVariants.ApparelPath(underwear).Contains("/" + HelodBodyVariants.Sizes[size] + "/"), label + " uses its frame art");
            Check(ApparelGraphicRecordGetter.TryGetGraphicApparel(underwear, female.story.bodyType, false, out var record), label + " graphic record");
            foreach (Rot4 facing in new[] { Rot4.South, Rot4.North, Rot4.East, Rot4.West })
                Check(record.graphic.MatAt(facing).mainTexture != BaseContent.BadTex, label + " " + facing + " texture");
            female.apparel.DestroyAll();
        }
        var trunks = Wear(male, "HD_Apparel_SportUnderwear");
        Check(HelodBodyVariants.ApparelPath(trunks).Contains("/Male/"), "Male Helods wear the trunks art");
        Check(ApparelGraphicRecordGetter.TryGetGraphicApparel(trunks, male.story.bodyType, false, out var maleRecord)
            && new[] { Rot4.South, Rot4.North, Rot4.East, Rot4.West }.All(f => maleRecord.graphic.MatAt(f).mainTexture != BaseContent.BadTex), "Male trunks textures exist");
        var human = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer));
        Check(!HelodRace.CanWear(human, def), "Humans cannot wear Helod underwear");
        HelodraceBase.Instance.RaidOptions.bodyVariants = false;
        Check(!HelodRace.CanWear(female, def), "Underwear is unavailable on the legacy single body");
        male.TryGetComp<CompHelodBodyVariant>().Synchronize();
        Check(!male.apparel.WornApparel.Contains(trunks), "Turning body variants off takes the underwear off");
        HelodraceBase.Instance.RaidOptions.bodyVariants = true;
        male.TryGetComp<CompHelodBodyVariant>().Synchronize();
        var again = Wear(male, "HD_Apparel_SportUnderwear");
        Check(male.apparel.WornApparel.Contains(again), "Underwear can be worn again with variants on");
        foreach (var p in new[] { female, male, human }) Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.KeepForever);
    }

    private void Run()
    {
        File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 body variant integration checks\n");
        HelodraceBase.Instance.RaidOptions.bodyVariants = false;
        pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer, fixedGender: Gender.Female));
        pawn.apparel.DestroyAll();
        GenSpawn.Spawn(pawn, Find.CurrentMap.Center, Find.CurrentMap);
        originalShirt = Wear(pawn, "Apparel_BasicShirt");
        originalShirt.HitPoints /= 2;
        Wear(pawn, "Apparel_Pants");
        armor = Wear(pawn, "Apparel_FlakVest");
        cap = Wear(pawn, "HD_Apparel_BaseballCap");
        Check(pawn.apparel.WornApparel.Contains(originalShirt), "Original-body clothing starts wearable");
        worldPawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer));
        Find.WorldPawns.PassToWorld(worldPawn, PawnDiscardDecideMode.KeepForever);
        HelodraceBase.Instance.RaidOptions.bodyVariants = true;
        HelodBodyVariants.ApplyToLoadedPawns();
        Check(pawn.apparel.WornApparel.Any(a => a.def.defName == "HD_Apparel_Hoodie")
            && pawn.apparel.WornApparel.Any(a => a.def.defName == "HD_Apparel_UCPPants"), "Live enabling outfits existing adult with hoodie and fitted pants");
        Check(pawn.apparel.WornApparel.Contains(armor) && pawn.apparel.WornApparel.Contains(cap), "Body-independent armor and headgear stay worn");
        Check(originalShirt.Spawned && originalShirt.HitPoints < originalShirt.MaxHitPoints, "Removed garments keep their damage and are placed on the map");
        Check(worldPawn.apparel.WornApparel.Any(a => a.def.defName == "HD_Apparel_Hoodie"), "Off-map world pawn migrates");
        foreach (string blocked in new[] { "Apparel_BasicShirt", "Apparel_Duster", "Apparel_Robe", "Apparel_TribalA", "HD_Apparel_WildWestFormalShirt" })
            Check(!HelodRace.CanWear(pawn, Def(blocked)), blocked + " is restricted without fitted variant art");
        foreach (string allowed in new[] { "Apparel_FlakVest", "HD_Apparel_IBTVAssault", "HD_Apparel_M1952AFlakJacket", "HD_WildWestMetalVest", "HD_Apparel_FASTMT", "HD_Apparel_UCPPants", "HD_Apparel_MOLLEBattleBelt", "HD_Apparel_GreatWarMedibag", "HD_Apparel_GreatWarCBRNPouch" })
            Check(HelodRace.CanWear(pawn, Def(allowed)), allowed + " remains wearable");
        var male = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer, fixedGender: Gender.Male));
        Check(HelodBodyVariants.SizeFor(male) == "None", "Male Helod uses None");
        Find.WorldPawns.PassToWorld(male, PawnDiscardDecideMode.KeepForever);
        var choose = (Func<Pawn, int>)AccessTools.Method(typeof(HelodBodyVariants), "DefaultVariant")
            .CreateDelegate(typeof(Func<Pawn, int>));
        var probe = new Pawn { gender = Gender.Male };
        bool onlyNone = true;
        for (int id = 1; id <= 20000; id++)
        {
            probe.thingIDNumber = id;
            onlyNone &= choose(probe) == 0;
        }
        Check(onlyNone, "Male default assignment is always None across 20000 IDs");
        var teen = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer,
            fixedGender: Gender.Female, fixedBiologicalAge: 15, fixedChronologicalAge: 15));
        AccessTools.Field(typeof(CompHelodBodyVariant), "variant").SetValue(teen.TryGetComp<CompHelodBodyVariant>(), 5);
        Check(HelodBodyVariants.SizeFor(teen) == "None", "Teenagers draw None regardless of the stored variant");
        Find.WorldPawns.PassToWorld(teen, PawnDiscardDecideMode.KeepForever);
        tinyMale = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer, fixedGender: Gender.Male));
        AccessTools.Field(typeof(CompHelodBodyVariant), "variant").SetValue(tinyMale.TryGetComp<CompHelodBodyVariant>(), 1);
        Find.WorldPawns.PassToWorld(tinyMale, PawnDiscardDecideMode.KeepForever);
        var child = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer,
            fixedBiologicalAge: 6, fixedChronologicalAge: 6, developmentalStages: DevelopmentalStage.Child));
        Check(child.DevelopmentalStage.Child() && !HelodBodyVariants.Active(child), "Children keep child clothing rules");
        Check(HelodRace.ChildScale(child) > 1f && HelodRace.ChildScale(child) < 1.15f, "Six-year-old child frame scale lies between ages 3 and 13: " + HelodRace.ChildScale(child));
        ChildApparel(child);
        Find.WorldPawns.PassToWorld(child, PawnDiscardDecideMode.KeepForever);
        var human = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer));
        Check(!HelodBodyVariants.Active(human) && HelodRace.CanWear(human, Def("Apparel_BasicShirt"))
            && !HelodRace.CanWear(human, Def("HD_Apparel_Hoodie")), "Human apparel permissions remain unchanged");
        Find.WorldPawns.PassToWorld(human, PawnDiscardDecideMode.KeepForever);
        Underwear();
        FacialSkin();
        var comp = pawn.TryGetComp<CompHelodBodyVariant>();
        foreach (int size in Enumerable.Range(0, 6))
        {
            AccessTools.Field(typeof(CompHelodBodyVariant), "variant").SetValue(comp, size);
            var bodyNode = new PawnRenderNode_HelodBody(pawn, new PawnRenderNodeProperties(), pawn.Drawer.renderer.renderTree);
            foreach (Rot4 facing in new[] { Rot4.South, Rot4.North, Rot4.East, Rot4.West })
                Check(bodyNode.GraphicFor(pawn).MatAt(facing).mainTexture != BaseContent.BadTex,
                    HelodBodyVariants.Sizes[size] + " body graphic " + facing);
            foreach (string name in new[] { "Apparel_Pants", "Apparel_FlakPants" })
            {
                Check(HelodRace.CanWear(pawn, Def(name)) && Def(name).apparel.PawnCanWear(pawn, true),
                    HelodBodyVariants.Sizes[size] + " " + name + " permission without fitted variant art");
                var trousers = Wear(pawn, name);
                Check(pawn.apparel.WornApparel.Contains(trousers), name + " can actually be worn");
                Check(HelodBodyVariants.ApparelPath(trousers) == null
                    && HelodRace.ApparelPath(trousers) != null, name + " uses existing Helod graphics");
                Graphic(trousers, HelodBodyVariants.Sizes[size] + " " + name);
                pawn.apparel.Remove(trousers); trousers.Destroy();
            }
            foreach (string name in new[] { "HD_Apparel_Hoodie", "HD_Apparel_CarvalyUniform", "HD_Apparel_GreatWarTrenchArmyInner", "HD_Apparel_GreatWarTrenchArmyOuter", "HD_Apparel_GreatWarStormFrontInner", "HD_Apparel_GreatWarStormFrontOuter", "HD_Apparel_GreatWarStormFrontChestRig", "HD_Apparel_ACSUpper", "HD_Apparel_UCPBlouse", "HD_Apparel_UCPPants" })
            {
                var apparel = Wear(pawn, name);
                Check(HelodRace.CanWear(pawn, apparel.def), name + " fitted permission");
                Graphic(apparel, HelodBodyVariants.Sizes[size] + " " + name);
                pawn.apparel.Remove(apparel); apparel.Destroy();
            }
        }
        pawn.apparel.DestroyAll();
        Wear(pawn, "HD_Apparel_Hoodie"); Wear(pawn, "HD_Apparel_UCPPants");
        armor = Wear(pawn, "Apparel_FlakVest"); cap = Wear(pawn, "HD_Apparel_BaseballCap");
        savedSize = HelodBodyVariants.SizeFor(pawn);
        var fresh = PawnGenerator.GeneratePawn(new PawnGenerationRequest(HelodRace.ColonistKind, Faction.OfPlayer));
        var freshOutfit = fresh.apparel.WornApparel.ToArray();
        fresh.TryGetComp<CompHelodBodyVariant>().Synchronize();
        Check(freshOutfit.SequenceEqual(fresh.apparel.WornApparel), "Newly generated outfits are not replaced by migration");
        Find.WorldPawns.PassToWorld(fresh, PawnDiscardDecideMode.KeepForever);
        phase = 1;
        GameDataSaveLoader.SaveGame("HelodBodyVariants");
        HelodraceBase.Instance.RaidOptions.bodyVariants = false;
        load = true;
    }
}
