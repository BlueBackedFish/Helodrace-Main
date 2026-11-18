using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Helodrace.Economy;
using Helodrace.ModernWar;
using RimWorld;
using Verse;

namespace Helodrace.Tests.ScenarioCaravan;

// Applies the Helod Caravan scenario parts to a real 1.7 quicktest colony and checks
// relations, financial goodwill, the funded loan and the starting items.
public sealed class Checks : GameComponent
{
    private bool started, complete;
    private string output;
    public Checks(Game game) { }
    private void Write(string text) => File.AppendAllText(Path.Combine(output, "checks.txt"), text + "\n");
    private void Check(bool ok, string text) { if (!ok) throw new InvalidOperationException(text); Write("PASS: " + text); }

    private static IEnumerable<Thing> Tree(Thing thing)
    {
        yield return thing;
        CompModularWeaponNode node = thing.TryGetComp<CompModularWeaponNode>();
        if (node == null) yield break;
        for (int i = 0; i < node.ChildCount; i++)
            foreach (Thing child in Tree(node.ChildAt(i))) yield return child;
    }

    public override void GameComponentTick()
    {
        if (started || complete || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdScenarioCaravan", out output)) return;
        started = true;
        try
        {
            Find.TickManager.Pause();
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 Helod Caravan scenario audit\n");
            Scenario scen = DefDatabase<ScenarioDef>.GetNamed("HD_Scenario_Caravan").scenario;
            foreach (string error in scen.ConfigErrors()) Write("CONFIG ERROR: " + error);
            Check(!scen.ConfigErrors().Any(), "Scenario has no config errors");
            Check(!scen.AllParts.OfType<ScenPart_ResearchTechBaseline>().Any(), "No medieval research baseline");
            string[] research = scen.AllParts.OfType<ScenPart_StartingResearch>()
                .Select(r => ((ResearchProjectDef)HarmonyLib.AccessTools.Field(typeof(ScenPart_StartingResearch), "project").GetValue(r)).defName)
                .OrderBy(n => n).ToArray();
            Write("RESEARCH " + string.Join(", ", research));
            Check(research.SequenceEqual(new[] { "HelodColdWarTech", "HelodFirstAid", "HelodFlakJacket", "HelodNumericalControl" }),
                "Starts with Cold War tech, first flak jacket, numerical control and first aid research");
            Faction player = Faction.OfPlayer;
            Faction low = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(ScenPart_HelodStartingRelations.LowFaction));
            Faction high = Find.FactionManager.FirstFactionOfDef(DefDatabase<FactionDef>.GetNamed(ScenPart_HelodStartingRelations.HighFaction));
            var relations = scen.AllParts.OfType<ScenPart_HelodStartingRelations>().Single();
            relations.Apply(Find.FactionManager);
            Check(low.PlayerGoodwill == 40 && low.PlayerRelationKind == FactionRelationKind.Neutral, "LOW starts neutral at 40 goodwill");
            Check(high.PlayerGoodwill == 20 && high.PlayerRelationKind == FactionRelationKind.Neutral, "HIGH starts neutral at 20 goodwill");
            Check(low.RelationKindWith(high) == FactionRelationKind.Neutral, "LOW and HIGH stay neutral to each other");
            var ledger = GameComponent_FinancialGoodwill.Current;
            Check(ledger.Get(low) == 30f && ledger.Get(high) == 30f, "Both lenders start at 30 financial goodwill");

            List<Thing> things = scen.AllParts.SelectMany(p => p.PlayerStartingThings()).ToList();
            int Count(string def) => things.Where(t => t.def.defName == def).Sum(t => t.stackCount);
            Check(Count("HD_Money") == 450, "Starting cash is 450; the loan brings only debt");
            Check(Count("HD_SandwichPanel") == 50 && Count("HD_Gun_M1911_Weapon") == 1 && Count("HD_Gun_M1A1Carbine_Weapon") == 2,
                "50 sandwich panels, one M1911 and two M1A1 carbines");
            Check(Count("HD_FLAM") == 37 && Count("HD_Hardtack") == 0 && Count("HD_Grenade_M8_Item") == 2,
                "37 FLAM replace the hardtack at equal nutrition, plus two M8 smoke grenades");
            Check(Count("MealSimple") > 0 && Count("MedicineIndustrial") > 0 && Count("WoodLog") > 0,
                "Simple meals, medicine and wood are included");
            Check(Count("HD_PlainDogChew") == 16, "16 BTX dog chews cover the Helod BTX dependency");
            Thing rifle = things.Single(t => t.def.defName == "HD_Gun_M16A1_Weapon");
            List<string> parts = Tree(rifle).Select(t => t.def.defName).ToList();
            Write("M16A1 parts: " + string.Join(", ", parts));
            Check(parts.Contains("HD_ModularPart_Scope_LumiconTA11_Part"), "M16A1 carries the TA11 scope");
            Check(parts.Contains("HD_ModularPart_Magazine_STANAG") && !parts.Contains("HD_ModularPart_Magazine_STANAG20_Part"), "M16A1 has the 30-round STANAG magazine");

            int now = Find.TickManager.TicksGame;
            scen.AllParts.OfType<ScenPart_StartingLoan>().Single().PostGameStart();
            LoanContract contract = GameComponent_Loans.Current.OpenContract(low);
            Check(contract != null && contract.Account.Owed == 1200 && contract.Account.DeliveryFinished
                && contract.Account.DueTick == now + 60 * 60000, "A funded 1200 Sthaler LOW loan is due in 60 days");
            Check(contract.Account.OwedAt(contract.Account.DueTick, LoanRules.Terms) == 1560, "The starting loan owes 360 Sthaler of interest at its due date");
            Check(ledger.Get(low) == 30f && ledger.Get(high) == 30f, "The starting loan leaves both 30 financial goodwill balances intact");

            var outfits = new Dictionary<string, string[]>
            {
                ["HD_MackenzieValleyHelod"] = new[] { "HD_Apparel_WildWestFormalShirt", "HD_Apparel_WildWestFrockCoat", "HD_Apparel_WildWestTopHat" },
                ["HD_EasternHelod"] = new[] { "HD_Apparel_BaseballCap", "HD_Apparel_Hoodie", "Apparel_Pants" },
                ["HD_ArcticHelod"] = new[] { "HD_Apparel_CowboyHat", "HD_Apparel_GreatWarStormFrontInner", "HD_Apparel_GreatWarStormFrontOuter" },
                ["HD_MexicanHelod"] = new[] { "Apparel_SimpleHelmet", "HD_Apparel_M1952AFlakJacket", "Apparel_Pants", "Apparel_CollarShirt" },
            };
            var config = scen.AllParts.OfType<ScenPart_ConfigPage_ConfigureStartingPawns_Xenotypes>().Single();
            foreach (var kinds in config.overrideKinds)
            {
                for (int i = 0; i < 5; i++)
                {
                    var request = new PawnGenerationRequest(kinds.pawnKind, Faction.OfPlayer, forcedXenotype: kinds.xenotype, canGeneratePawnRelations: false);
                    Pawn pawn = PawnGenerator.GeneratePawn(request);
                    string[] worn = pawn.apparel.WornApparel.Select(a => a.def.defName).OrderBy(n => n).ToArray();
                    if (i == 0) Write("OUTFIT " + kinds.xenotype.defName + ": " + string.Join(", ", worn));
                    Check(worn.SequenceEqual(outfits[kinds.xenotype.defName].OrderBy(n => n)), kinds.xenotype.defName + " wears exactly its fixed outfit (sample " + (i + 1) + ")");
                    pawn.Destroy(DestroyMode.Vanish);
                }
            }
            // Real start-page path: the scenario part stores per-slot requests and the page's
            // reroll regenerates from them. Run with -ExtraModRoots for Humanoid Alien Races,
            // whose reroll option swaps in its default request.
            GameInitData savedInit = Current.Game.InitData;
            try
            {
                Current.Game.InitData = new GameInitData { startingPawnCount = 4 };
                HarmonyLib.AccessTools.Method(config.GetType(), "GenerateStartingPawns").Invoke(config, null);
                for (int slot = 0; slot < 4; slot++)
                {
                    for (int roll = 0; roll <= 3; roll++)
                    {
                        if (roll > 0) StartingPawnUtility.RandomizePawn(slot);
                        Pawn pawn = Find.GameInitData.startingAndOptionalPawns[slot];
                        string xenotype = pawn.genes?.Xenotype?.defName ?? "none";
                        string[] worn = pawn.apparel.WornApparel.Select(a => a.def.defName).OrderBy(n => n).ToArray();
                        Write("START slot " + slot + " roll " + roll + ": " + xenotype + " kind=" + pawn.kindDef.defName + " worn=" + string.Join(", ", worn));
                        Check(outfits.ContainsKey(xenotype) && worn.SequenceEqual(outfits[xenotype].OrderBy(n => n)),
                            "Start page slot " + slot + (roll == 0 ? " generates" : " reroll " + roll + " keeps") + " the fixed outfit: " + xenotype + " kind=" + pawn.kindDef.defName);
                    }
                }
            }
            finally
            {
                foreach (Pawn pawn in Find.GameInitData?.startingAndOptionalPawns ?? new List<Pawn>())
                    if (!pawn.Destroyed) pawn.Destroy(DestroyMode.Vanish);
                Current.Game.InitData = savedInit;
            }
            foreach (string name in new[] { "HD_Apparel_Hoodie", "HD_Apparel_BaseballCap" })
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamed(name);
                RecipeDef recipe = DefDatabase<RecipeDef>.AllDefs.Single(r => r.ProducedThingDef == def);
                Check(def.MadeFromStuff && def.stuffCategories.Contains(StuffCategoryDefOf.Fabric) && def.stuffCategories.Contains(StuffCategoryDefOf.Leathery)
                    && recipe.ingredients.Single().filter.Allows(ThingDefOf.Cloth) && recipe.ingredients.Single().filter.Allows(DefDatabase<ThingDef>.GetNamed("Leather_Plain")),
                    name + " is tailored from a chosen fabric or leather");
                Check(def.HasComp(typeof(CompColorable)) && def.graphicData.shaderType == ShaderTypeDefOf.CutoutComplex, name + " can be dyed");
                Thing cloth = ThingMaker.MakeThing(def, ThingDefOf.Cloth);
                Write("STATS " + name + " cloth: sharp=" + cloth.GetStatValue(StatDefOf.ArmorRating_Sharp) + " cold=" + cloth.GetStatValue(StatDefOf.Insulation_Cold) + " heat=" + cloth.GetStatValue(StatDefOf.Insulation_Heat));
            }
            var nicotine = scen.AllParts.OfType<ScenPart_XenotypeForcedHediff>().Single();
            HediffDef addiction = DefDatabase<HediffDef>.GetNamed("HD_NicotineAddiction");
            foreach (var kinds in config.overrideKinds)
            {
                int addicted = 0; const int samples = 200;
                for (int i = 0; i < samples; i++)
                {
                    var request = new PawnGenerationRequest(kinds.pawnKind, Faction.OfPlayer, forcedXenotype: kinds.xenotype, canGeneratePawnRelations: false);
                    Pawn pawn = PawnGenerator.GeneratePawn(request);
                    pawn.health.RemoveAllHediffs();
                    nicotine.Notify_PawnGenerated(pawn, PawnGenerationContext.PlayerStarter, false);
                    Hediff h = pawn.health.hediffSet.GetFirstHediffOfDef(addiction);
                    if (h != null) { addicted++; Check(h.Severity >= 0.2f && h.Severity <= 0.4f, "Nicotine dependence is mild"); }
                    pawn.Destroy(DestroyMode.Vanish);
                }
                bool eligible = kinds.xenotype.defName == "HD_MexicanHelod" || kinds.xenotype.defName == "HD_ArcticHelod";
                Write("NICOTINE " + kinds.xenotype.defName + ": " + addicted + "/" + samples);
                Check(eligible ? addicted >= 55 && addicted <= 105 : addicted == 0,
                    kinds.xenotype.defName + (eligible ? " has about a 40% nicotine chance" : " never starts with nicotine dependence"));
            }
            Check(relations.Summary(scen).Contains(high.def.fixedName) && high.def.fixedName != high.def.label, "Summary names HIGH by its own name, not its kind label");

            foreach (ScenPart part in scen.AllParts.Where(p => p is ScenPart_HelodStartingRelations || p is ScenPart_XenotypeForcedHediff || p is ScenPart_StartingLoan || p is ScenPart_StartingModularWeapon))
            {
                string summary = part.Summary(scen) + string.Join("", part.GetSummaryListEntries(ScenPart_StartingThing_Defined.PlayerStartWithTag));
                Write("SUMMARY " + part.GetType().Name + ": " + summary);
                Check(!summary.Contains("HD_"), part.GetType().Name + " summary is translated");
            }
            complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0);
        }
        catch (Exception e) { complete = true; Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }
    }
}
