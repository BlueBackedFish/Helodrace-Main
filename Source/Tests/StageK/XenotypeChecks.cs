using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace.Tests.StageK;
public sealed partial class Checks
{
    private static readonly string[] Lineages={"HD_MackenzieValleyHelod","HD_TexasHelod","HD_ArcticHelod","HD_EasternHelod","HD_MexicanHelod"};
    private static Pawn temperaturePawn;
    private static float lineageTemperature;
    private static bool LineageTemperature(Thing __instance,ref float __result)
    {if(__instance!=temperaturePawn)return true;__result=lineageTemperature;return false;}
    private Pawn LineagePawn(string name,Gender gender)
        =>PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("HD_WW_HelodColonist"),Faction.OfPlayer,
            forceGenerateNewPawn:true,canGeneratePawnRelations:false,allowAddictions:false,
            fixedBiologicalAge:25,fixedChronologicalAge:25,fixedGender:gender,forcedXenotype:Def<XenotypeDef>(name),
            forceNoIdeo:true,forceNoBackstory:true,forceNoGear:true));
    private static float Stat(Pawn pawn,StatDef stat)=>stat.Worker.GetValue(StatRequest.For(pawn));
    private IEnumerable<int> XenotypeLifeChecks()
    {
        GeneAudit();playMap=Find.CurrentMap;DebugSettings.enableStoryteller=false;
        foreach(var other in playMap.mapPawns.AllPawnsSpawned.ToList())other.DeSpawn();
        foreach(var cell in CellRect.CenteredOn(playMap.Center,28))
        {
            foreach(var thing in cell.GetThingList(playMap).ToList())if(thing.Spawned&&thing.def.destroyable)thing.Destroy();
            playMap.terrainGrid.SetTerrain(cell,TerrainDefOf.Concrete);playMap.roofGrid.SetRoof(cell,null);playMap.fogGrid.Unfog(cell);
        }
        var males=new List<Pawn>();var females=new List<Pawn>();var summaries=new List<object>();
        var positions=new[]{new IntVec3(-15,0,-15),new IntVec3(15,0,-15),new IntVec3(-15,0,15),new IntVec3(15,0,15),IntVec3.Zero};
        var expectedMetabolism=new[]{-3,0,-1,2,-2};
        for(int i=0;i<Lineages.Length;i++)
        {
            string name=Lineages[i];var xeno=Def<XenotypeDef>(name);var pawn=LineagePawn(name,Gender.Male);var mother=LineagePawn(name,Gender.Female);
            males.Add(pawn);females.Add(mother);GenSpawn.Spawn(pawn,playMap.Center+positions[i],playMap);fixtures.Add(pawn);
            Check(HelodRace.IsHelod(pawn)&&pawn.genes.Xenotype==xeno&&xeno.inheritable,"Explicit lineage creates the intended heritable Helod: "+name);
            File.WriteAllText(Path.Combine(output,name+"-generated.json"),JsonSerializer.Serialize(new{expected=xeno.genes.Select(g=>g.defName),endogenes=pawn.genes.Endogenes.Select(g=>g.def.defName),xenogenes=pawn.genes.Xenogenes.Select(g=>g.def.defName)},new JsonSerializerOptions{WriteIndented=true}));
            Check(pawn.genes.Xenogenes.Count==0&&pawn.genes.Endogenes.Count==xeno.genes.Count+1&&pawn.genes.Endogenes.Count(g=>HelodSkin.IsSkinGene(g.def))==1,"Lineage genes plus one lineage skin gene are endogenes without accidental extra genes: "+name+" endogenes="+string.Join(",",pawn.genes.Endogenes.Select(g=>g.def.defName))+" xenogenes="+string.Join(",",pawn.genes.Xenogenes.Select(g=>g.def.defName)));
            Check(pawn.genes.HasActiveGene(Def<GeneDef>("HD_Gene_BTXDependency"))&&pawn.genes.HasActiveGene(Def<GeneDef>("HD_Gene_Sharpshooter")),"Shared BTX and sharpshooter genes remain active: "+name);
            Check(xeno.genes.Distinct().Count()==xeno.genes.Count&&!xeno.genes.Any(a=>xeno.genes.Any(b=>a!=b&&a.ConflictsWith(b))),"Lineage has no duplicate or conflicting genes: "+name);
            int metabolism=xeno.genes.Sum(g=>g.biostatMet);
            Check(metabolism==expectedMetabolism[i]&&metabolism>=-5&&metabolism<=5,"Loaded native metabolic budget is valid: "+name+" = "+metabolism);
            summaries.Add(new{name,metabolism,foodFactorFromMetabolism=GeneTuning.MetabolismToFoodConsumptionFactorCurve.Evaluate(metabolism),
                genes=xeno.genes.Select(g=>g.defName),aptitudes=pawn.skills.skills.ToDictionary(s=>s.def.defName,s=>s.Aptitude)});
        }
        File.WriteAllText(Path.Combine(output,"lineages.json"),JsonSerializer.Serialize(summaries,new JsonSerializerOptions{WriteIndented=true}));
        LineageSkins(males,females);
        LineageFrames(males);
        Check(males[0].skills.GetSkill(SkillDefOf.Medicine).Aptitude==4&&males[0].skills.GetSkill(SkillDefOf.Social).Aptitude==8,"Mackenzie supplies strong medicine and remarkable leadership");
        Check(males[1].skills.GetSkill(SkillDefOf.Plants).Aptitude==4&&males[1].skills.GetSkill(SkillDefOf.Animals).Aptitude==4,"Texas supplies farming and animal handling");
        Check(males[2].skills.GetSkill(SkillDefOf.Shooting).Aptitude==8,"Arctic specializes in shooting aptitude");
        Check(males[3].skills.GetSkill(SkillDefOf.Intellectual).Aptitude==4&&males[3].skills.GetSkill(SkillDefOf.Crafting).Aptitude==4,"Eastern supplies research and crafting");
        Check(males[4].skills.GetSkill(SkillDefOf.Shooting).Aptitude==4&&males[4].skills.GetSkill(SkillDefOf.Melee).Aptitude==4,"Mexican mercenary specializes in ranged and melee combat");
        Check(males[4].genes.HasActiveGene(Def<GeneDef>("HD_Gene_AmphetamineDependency"))&&males.Take(4).All(p=>!p.genes.HasActiveGene(Def<GeneDef>("HD_Gene_AmphetamineDependency"))),"Only the mercenary lineage needs the additional stimulant supply");
        var shared=Def<GeneDef>("HD_Gene_Sharpshooter");
        Check(shared.biostatArc==1&&shared.statOffsets.Single(s=>s.stat==StatDefOf.ShootingAccuracyPawn).value==1.5f&&shared.statFactors.Single().value==.9f,"Common sharpshooter combat values are unchanged and the archite gene stays inheritable");
        var scenario=Def<ScenarioDef>("HD_Scenario_WWTech").scenario;
        var config=scenario.AllParts.OfType<ScenPart_ConfigPage_ConfigureStartingPawns_Xenotypes>().Single();
        var configField=AccessTools.Field(config.GetType(),"xenotypeCounts");
        var counts=(System.Collections.IEnumerable)configField.GetValue(config);var starters=new List<string>();
        foreach(var item in counts){var type=item.GetType();var x=(XenotypeDef)AccessTools.Field(type,"xenotype").GetValue(item);starters.Add(x.defName);Check((int)AccessTools.Field(type,"count").GetValue(item)==1&&(bool)AccessTools.Field(type,"requiredAtStart").GetValue(item),"Native starting lineup requires one "+x.defName);}
        Check(starters.OrderBy(x=>x).SequenceEqual(Lineages.Take(4).OrderBy(x=>x)),"Native scenario retains the four complementary starting lineages");
        yield return 1;
        foreach(int ticks in LineageConditions(males))yield return ticks;
        LineageWeights();
        for(int father=0;father<5;father++)for(int mother=0;mother<5;mother++)
        {
            var inherited=PregnancyUtility.GetInheritedGenes(males[father],females[mother],out bool success);
            Check(success&&inherited.Contains(Def<GeneDef>("HD_Gene_BTXDependency"))&&inherited.Contains(shared),"Native inheritance retains shared identity for "+father+"/"+mother+" success="+success+" genes="+string.Join(",",inherited.Select(g=>g.defName)));
        }
        var babyGenes=PregnancyUtility.GetInheritedGenes(males[1],females[3]);
        var newborn=PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("HD_WW_HelodColonist"),Faction.OfPlayer,
            forceGenerateNewPawn:true,allowDowned:true,canGeneratePawnRelations:false,fixedBiologicalAge:0,fixedChronologicalAge:0,
            fixedGender:Gender.Female,forcedEndogenes:babyGenes,developmentalStages:DevelopmentalStage.Newborn,
            forceNoGear:true,forceNoBackstory:true,forceNoIdeo:true));
        var actualGenes=newborn.genes.Endogenes.Select(g=>g.def).ToHashSet();
        File.WriteAllText(Path.Combine(output,"newborn-genes.json"),JsonSerializer.Serialize(new{inherited=babyGenes.Select(g=>g.defName),actual=actualGenes.Select(g=>g.defName),xenotype=newborn.genes.Xenotype.defName},new JsonSerializerOptions{WriteIndented=true}));
        Check(babyGenes.Count(HelodSkin.IsSkinGene)==1&&actualGenes.Count(HelodSkin.IsSkinGene)==1,"Mixed-parent newborn inherits exactly one parent skin gene: "+string.Join(",",babyGenes.Where(HelodSkin.IsSkinGene).Select(g=>g.defName)));
        Check(babyGenes.All(actualGenes.Contains)&&actualGenes.Except(babyGenes).All(g=>g==newborn.genes.GetHairColorGene())&&newborn.genes.Xenotype==XenotypeDefOf.Baseliner,"Actual mixed-parent newborn preserves inherited genes without receiving an unrelated adult lineage; native hair completion is allowed");
        newborn.Destroy();foreach(var p in males.Concat(females))p.Destroy();
    }
    private IEnumerable<int> LineageConditions(List<Pawn> pawns)
    {
        var arctic=pawns[2];temperaturePawn=arctic;var h=new Harmony("helodrace.tests.stagek.lineage-temperature");
        h.Patch(AccessTools.PropertyGetter(typeof(Thing),nameof(Thing.AmbientTemperature)),prefix:new HarmonyMethod(typeof(Checks),nameof(LineageTemperature)));
        lineageTemperature=11;float ordinary=Stat(arctic,StatDefOf.AimingDelayFactor);
        lineageTemperature=10;Check(Math.Abs(Stat(arctic,StatDefOf.AimingDelayFactor)/ordinary-.85f)<.001f,"Arctic cold-field aiming activates at ten degrees");
        playMap.roofGrid.SetRoof(arctic.Position,RoofDefOf.RoofConstructed);Check(Math.Abs(Stat(arctic,StatDefOf.AimingDelayFactor)-ordinary)<.001f,"Arctic cold-field aiming does not apply under a roof");
        playMap.roofGrid.SetRoof(arctic.Position,null);lineageTemperature=10.01f;Check(Math.Abs(Stat(arctic,StatDefOf.AimingDelayFactor)-ordinary)<.001f,"Arctic aiming bonus stops above ten degrees");
        h.UnpatchAll(h.Id);temperaturePawn=null;
        var mercenary=pawns[4];var friend=pawns[1];var far=friend.Position;
        float dodge=Stat(mercenary,StatDefOf.MeleeDodgeChance),shock=Stat(mercenary,StatDefOf.PainShockThreshold);
        float rawDodge=StatDefOf.MeleeDodgeChance.Worker.GetValue(StatRequest.For(mercenary),false);
        friend.Position=mercenary.Position+new IntVec3(8,0,0);
        Check(new ConditionalStatAffecter_HelodComrades().Applies(StatRequest.For(mercenary))&&Math.Abs(StatDefOf.MeleeDodgeChance.Worker.GetValue(StatRequest.For(mercenary),false)-rawDodge-5)<.001f&&Math.Abs(Stat(mercenary,StatDefOf.PainShockThreshold)-shock-.1f)<.001f,"Mercenary cohesion adds five native dodge points and ten percent pain-shock threshold at eight cells");
        friend.Position+=new IntVec3(0,0,1);Check(Math.Abs(Stat(mercenary,StatDefOf.MeleeDodgeChance)-dodge)<.001f,"Mercenary cohesion stops outside its eight-cell radius");
        friend.Position=mercenary.Position+IntVec3.East;friend.SetFaction(Faction.OfAncientsHostile);
        Check(Math.Abs(Stat(mercenary,StatDefOf.MeleeDodgeChance)-dodge)<.001f,"A hostile Helod does not grant mercenary cohesion");
        friend.SetFaction(Faction.OfPlayer);var anesthesia=friend.health.AddHediff(HediffDefOf.Anesthetic);
        Check(friend.Downed&&Math.Abs(Stat(mercenary,StatDefOf.MeleeDodgeChance)-dodge)<.001f,"A downed allied Helod does not grant mercenary cohesion");
        friend.health.RemoveHediff(anesthesia);friend.Position=far;
        var human=Player(mercenary.Position+IntVec3.West);Check(!HelodRace.IsHelod(human)&&Math.Abs(Stat(mercenary,StatDefOf.MeleeDodgeChance)-dodge)<.001f,"A human ally does not accidentally grant Helod-only cohesion");human.Destroy();
        yield return 1;
    }
    // Colder lineages are larger with smaller ears and tails (Bergmann, Allen); scarce food keeps the Arctic body small.
    private void LineageFrames(List<Pawn> pawns)
    {
        var expected=new[]{(1.2f,1.1f,.92f),(.92f,.96f,1.08f),(.9f,.95f,.85f),(1f,1f,1f),(.86f,.93f,1.15f)};
        for(int i=0;i<pawns.Count;i++)
        {
            var pawn=pawns[i];var (body,draw,appendage)=expected[i];
            Check(Math.Abs(pawn.BodySize-body)<.001f&&Math.Abs(HelodBodyScale.DrawScaleFactor(pawn)-draw)<.001f&&Math.Abs(HelodBodyScale.AppendageScaleFactor(pawn)-appendage)<.001f,
                "Lineage frame "+Lineages[i]+" body="+pawn.BodySize+" draw="+HelodBodyScale.DrawScaleFactor(pawn)+" appendage="+HelodBodyScale.AppendageScaleFactor(pawn));
            Check(Math.Abs(MathF.Sqrt(body)-draw)<.01f,"Drawn size follows body size: "+Lineages[i]);
            var tree=pawn.Drawer.renderer.renderTree;tree.EnsureInitialized(PawnRenderFlags.None);
            var parms=new PawnDrawParms{pawn=pawn,facing=Rot4.South,matrix=UnityEngine.Matrix4x4.identity};
            int parts=0;
            void Visit(PawnRenderNode node)
            {
                if(node==null)return;
                if(node.Props is PawnRenderNodeProperties_HelodAppendage props)
                {
                    parts++;float width=props.appendage==HelodAppendage.Tail?HumanlikeMeshPoolUtility.HumanlikeBodyWidthForPawn(pawn):HumanlikeMeshPoolUtility.HumanlikeHeadWidthForPawn(pawn);
                    float scale=node.Worker.ScaleFor(node,parms).x;
                    Check(Math.Abs(scale/(width*HelodRace.DrawScale)-draw*appendage)<.001f,"Rendered "+props.appendage+" scale "+Lineages[i]+" = "+scale);
                }
                if(node.children!=null)foreach(var child in node.children)Visit(child);
            }
            Visit(tree.rootNode);Check(parts==3,"Both ears and the tail are in the render tree: "+Lineages[i]);
        }
        Check(Math.Abs(Stat(pawns[2],StatDefOf.MaxNutrition)/Stat(pawns[3],StatDefOf.MaxNutrition)-.9f)<.01f,"Stomach capacity follows the polar body size");
        // A mixed child may carry two frames; only one may act.
        var mixed=pawns[4];mixed.genes.AddGene(Def<GeneDef>("HD_Gene_PolarBuild"),false);
        Check(mixed.genes.GenesListForReading.Count(g=>g is Gene_HelodBodyScale&&g.Active)==1&&(Math.Abs(mixed.BodySize-.86f)<.001f||Math.Abs(mixed.BodySize-.9f)<.001f),"Two inherited frames leave one active: "+mixed.BodySize);
        mixed.genes.RemoveGene(mixed.genes.GenesListForReading.Last(g=>g.def.defName=="HD_Gene_PolarBuild"));
        Check(Math.Abs(mixed.BodySize-.86f)<.001f,"Removing the second frame restores the first");
    }
    private void LineageSkins(List<Pawn> males,List<Pawn> females)
    {
        var skins=new[]{"HD_Gene_Skin_Fair","HD_Gene_Skin_Freckled","HD_Gene_Skin_Tanned","HD_Gene_Skin_Ebony"};
        var expected=new[]{new[]{45,30,20,5},new[]{10,20,55,15},new[]{70,20,7,3},new[]{35,30,15,20},new[]{10,5,45,40}};
        var report=new List<object>();
        for(int i=0;i<Lineages.Length;i++)
        {
            var xeno=Def<XenotypeDef>(Lineages[i]);var counts=skins.ToDictionary(s=>s,s=>0);
            for(int n=0;n<20000;n++)counts[HelodSkin.Choose(xeno).defName]++;
            report.Add(new{lineage=Lineages[i],counts});
            for(int k=0;k<skins.Length;k++)
                Check(Math.Abs(counts[skins[k]]/200f-expected[i][k])<2f,"Lineage skin weight "+Lineages[i]+" "+skins[k]+" = "+counts[skins[k]]/200f+"% (expected "+expected[i][k]+"%)");
        }
        File.WriteAllText(Path.Combine(output,"skin-weights.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
        bool saved=HelodraceBase.Instance.RaidOptions.bodyVariants;
        try
        {
            var pawn=females[0];
            foreach(string skin in skins)
            {
                foreach(var g in pawn.genes.GenesListForReading.Where(g=>HelodSkin.IsSkinGene(g.def)).ToList())pawn.genes.RemoveGene(g);
                pawn.genes.AddGene(Def<GeneDef>(skin),false);
                Check(HelodSkin.ActiveGene(pawn)?.defName==skin,"Skin gene is active after replacement: "+skin);
                HelodraceBase.Instance.RaidOptions.bodyVariants=true;
                string body=HelodSkin.BodyPath(pawn,HelodRendering.DefaultBodyPath(pawn));
                string head=HelodSkin.HeadPath(pawn,pawn.story.headType.graphicPath,false);
                bool fair=skin=="HD_Gene_Skin_Fair";
                Check(fair?body==HelodRendering.DefaultBodyPath(pawn)&&head==null:body.StartsWith(HelodSkin.Root)&&head!=null&&head.StartsWith(HelodSkin.Root),"Variant frame resolves skin body and head: "+skin+" body="+body+" head="+head);
                foreach(var rot in new[]{"_south","_north","_east"})
                {
                    Check(ContentFinder<UnityEngine.Texture2D>.Get(body+rot,false)!=null,"Skin body texture exists: "+body+rot);
                    if(head!=null)Check(ContentFinder<UnityEngine.Texture2D>.Get(head+rot,false)!=null,"Skin head texture exists: "+head+rot);
                }
                HelodraceBase.Instance.RaidOptions.bodyVariants=false;
                string legacyBody=HelodSkin.BodyPath(pawn,HelodRendering.DefaultBodyPath(pawn));
                string legacyHead=HelodSkin.HeadPath(pawn,pawn.story.headType.graphicPath,false);
                Check(fair?legacyBody=="Helod/Bodies/Naked_Female"&&legacyHead==null
                    :legacyBody==HelodSkin.Root+HelodSkin.SkinFolder(pawn)+"/Bodies/"+HelodSkin.LegacyAdultSkinFrame&&legacyHead!=null&&ContentFinder<UnityEngine.Texture2D>.Get(legacyBody+"_south",false)!=null,
                    "Skins also apply with body variants off (legacy adult uses the Big skin frame): "+skin+" body="+legacyBody+" head="+legacyHead);
            }
        }
        finally{HelodraceBase.Instance.RaidOptions.bodyVariants=saved;}
    }
    private void LineageWeights()
    {
        var profiles=new[]{("HD_WW_HelodColonist",new[]{.30f,.30f,.10f,.25f,.05f}),
            ("HD_MW_HelodRifleman",new[]{.25f,.10f,.20f,.05f,.40f}),
            ("HD_WW_HelodUpperClass",new[]{.20f,.15f,.05f,.55f,.05f}),
            ("HD_GW_HelodSniper",new[]{.15f,.15f,.55f,.05f,.10f})};
        foreach(var (name,expected) in profiles)
        {
            var kind=Def<PawnKindDef>(name);var choices=PawnGenerator.XenotypesAvailableFor(kind,Faction.OfPlayer.def,Faction.OfPlayer);
            for(int i=0;i<5;i++)Check(choices.TryGetValue(Def<XenotypeDef>(Lineages[i]),out float weight)&&Math.Abs(weight-expected[i])<.001,"Native role weight is correct: "+name+"/"+Lineages[i]);
            var sampled=new int[5];Rand.PushState(270113);
            try{for(int i=0;i<10000;i++)sampled[Array.IndexOf(Lineages,HelodXenotypeSelection.Choose(kind,Faction.OfPlayer).defName)]++;}finally{Rand.PopState();}
            for(int i=0;i<5;i++)Check(Math.Abs(sampled[i]/10000f-expected[i])<.02,"Seeded native selector follows role weight: "+name+"/"+Lineages[i]);
            var generated=PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind,Faction.OfPlayer,forceGenerateNewPawn:true,forceNoGear:true,canGeneratePawnRelations:false));
            Check(HelodRace.IsHelod(generated)&&Lineages.Contains(generated.genes.Xenotype.defName),"Actual unforced role generation stays within Helod lineages: "+name);generated.Destroy();
        }
    }
    private void GeneAudit()
    {
        var genes=DefDatabase<GeneDef>.AllDefsListForReading.Select(g=>new{
            name=g.defName,complexity=g.biostatCpx,metabolism=g.biostatMet,archites=g.biostatArc,
            exclusions=g.exclusionTags,
            offsets=g.statOffsets?.Select(s=>new{name=s.stat.defName,value=s.value}),
            factors=g.statFactors?.Select(s=>new{name=s.stat.defName,value=s.value})});
        File.WriteAllText(Path.Combine(output,"genes.json"),JsonSerializer.Serialize(genes,new JsonSerializerOptions{WriteIndented=true}));
        Check(true,"Exported actual loaded native genes and biostats for redesign budgeting");
    }
}
