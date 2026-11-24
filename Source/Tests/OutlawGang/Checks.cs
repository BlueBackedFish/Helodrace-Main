using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;
namespace Helodrace.Tests.OutlawGang;
// Exercises the native caravan ambush path with the replacement chance forced to 1 and 0,
// then fights a gang from the non-hostile LOW faction on the home map.
public sealed class Checks:GameComponent
{
    bool started;string output;int phase;int waitUntil;List<Pawn> fighters;Faction low;
    public Checks(Game game){}
    void Write(string line)=>File.AppendAllText(Path.Combine(output,"checks.txt"),line+"\n");
    void Check(bool ok,string message){if(!ok)throw new Exception(message);Write("PASS: "+message);}
    static readonly string[] Revolvers={"HD_Gun_ColtSAA_Weapon","HD_Gun_ColtArmyModel1860_Weapon","HD_Gun_SWModelThree_Weapon"};
    static readonly string[] Rifles={"HD_Gun_Henry_Weapon","HD_Gun_WinMNinetyFive_Weapon"};
    void CheckGang(List<Pawn> gang,Faction faction,string path)
    {
        var settings=HelodOutlawGangDef.Settings;
        Write(path+" kinds: "+string.Join(",",gang.Select(p=>p.kindDef.defName+"/"+p.Faction?.def.defName)));
        Check(gang.Count>=4&&gang.Count<=5,path+": gang has 4-5 pawns ("+gang.Count+")");
        Check(gang.Count(p=>p.kindDef==settings.leaderKind)==1,path+": exactly one outlaw boss");
        foreach(var p in gang)
        {
            Check(p.def.defName=="Helod"&&!p.Dead&&!p.Downed,path+": living Helod "+p.kindDef.defName);
            Check(p.Faction==faction,path+": belongs to "+faction.def.defName);
            string gun=p.equipment.Primary?.def.defName;
            bool rifleman=p.kindDef.defName=="HD_OutlawRifleman";
            Check(gun!=null&&(rifleman?Rifles:Revolvers).Contains(gun),path+": "+p.kindDef.defName+" carries "+gun);
            var worn=p.apparel.WornApparel.Select(a=>a.def.defName).ToList();
            Check(worn.Contains("HD_Apparel_CowboyHat")&&worn.Contains("Apparel_CollarShirt")&&worn.Contains("Apparel_Pants")&&worn.Contains(rifleman?"HD_WildWestLeatherVest":"Apparel_Duster"),path+": western outfit "+string.Join(",",worn));
        }
    }
    void SetGoodwill(Faction f,int value)=>f.TryAffectGoodwillWith(Faction.OfPlayer,value-f.PlayerGoodwill,false,false);
    DamageInfo Shot(Pawn by,float amount=4f)=>new DamageInfo(DamageDefOf.Bullet,amount,0.2f,-1f,by);
    public override void GameComponentTick()
    {
        if(Find.CurrentMap==null||!GenCommandLine.TryGetCommandLineArg("hdOutlawGang",out output))return;
        try
        {
            if(!started){started=true;Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"checks.txt"),"Actual 1.7 outlaw gang checks\n");Setup();}
            else if(phase==1&&Find.TickManager.TicksGame>=waitUntil)Finish();
        }
        catch(Exception e){Write("FAIL: "+e);Log.Error(e.ToString());Waylith.EngineApplication.Instance.Quit(1);}
    }
    void Setup()
    {
        Find.TickManager.Pause();var map=Find.CurrentMap;
        var settings=HelodOutlawGangDef.Settings;
        Check(settings!=null&&settings.countRange.min==4&&settings.countRange.max==5,"Tuning def loads with 4-5 pawns");
        low=OutlawGangReplacement.GangFaction();
        Check(low!=null&&low.def.defName=="HD_HelodCivilLowFaction","Gang faction is the existing LOW faction");
        SetGoodwill(low,80);
        Check(!low.HostileTo(Faction.OfPlayer)&&low.PlayerGoodwill==80,"LOW starts friendly (goodwill 80)");
        var def=DefDatabase<IncidentDef>.GetNamed("HD_OutlawCaravanAmbush");
        Check(def.Worker is IncidentWorker_OutlawCaravanAmbush&&def.targetTags.Any(t=>t.defName=="Caravan"),"Outlaw ambush is its own caravan incident");
        var native=DefDatabase<IncidentDef>.GetNamed("Ambush");
        Check(native.Worker.GetType()==typeof(IncidentWorker_Ambush_EnemyFaction),"Native bandit ambush keeps its own worker");
        var worker=(IncidentWorker_OutlawCaravanAmbush)def.Worker;
        var generate=AccessTools.Method(typeof(IncidentWorker_OutlawCaravanAmbush),"GeneratePawns");
        var text=AccessTools.Method(typeof(IncidentWorker_OutlawCaravanAmbush),"GetLetterText");
        Check(OutlawGangReplacement.CanAmbush(500)&&!OutlawGangReplacement.CanAmbush(150)&&!OutlawGangReplacement.CanAmbush(3000),"Gang ambushes only inside 200-1200 threat points");
        for(int i=0;i<4;i++)
        {
            var parms=new IncidentParms{target=map,points=500};
            var gang=(List<Pawn>)generate.Invoke(worker,new object[]{parms});
            Check(parms.faction==low,"Ambush parms carry the LOW faction");
            CheckGang(gang,low,"Outlaw ambush");
            if(i==0)
            {
                string letter=(string)text.Invoke(worker,new object[]{gang[0],parms});
                string expected=def.letterText.Formatted("yourCaravan".TranslateSimple(),low.NameColored).Resolve().CapitalizeFirst();
                Check(letter==expected,"Outlaw ambush letter uses the incident text");
                fighters=gang;
            }
            else foreach(var p in gang)Find.WorldPawns.PassToWorld(p,PawnDiscardDecideMode.Discard);
        }
        // The Helod refugee event is separate: vanilla refugee incidents stay vanilla.
        int HelodRefugees()=>PawnsFinder.All_AliveOrDead.Count(p=>p.kindDef?.defName=="HD_HelodRefugee");
        int before=HelodRefugees();
        var vanillaPod=DefDatabase<IncidentDef>.GetNamed("RefugeePodCrash");
        var vanillaParms=StorytellerUtility.DefaultParmsNow(vanillaPod.category,map);
        Check(vanillaPod.Worker.TryExecute(vanillaParms)&&HelodRefugees()==before,"Vanilla refugee pod crash keeps a vanilla refugee");
        var refugeeDef=DefDatabase<IncidentDef>.GetNamed("HD_HelodRefugees");
        var refugeeParms=StorytellerUtility.DefaultParmsNow(refugeeDef.category,map);
        Check(refugeeDef.Worker.CanFireNow(refugeeParms)&&refugeeDef.Worker.TryExecute(refugeeParms),"Helod refugee event fires");
        Check(HelodRefugees()>before,"Helod refugee event generates Helod refugees ("+(HelodRefugees()-before)+")");
        Write("Helod refugee quest: "+Find.QuestManager.QuestsListForReading.Last().root.defName);
        // The debug command starts every Helodrace quest that can run here.
        Find.ResearchManager.DebugSetAllProjectsFinished();
        var startQuest=AccessTools.Method(typeof(QuestDebugActions),"GenerateQuest");
        foreach(var quest in DefDatabase<QuestScriptDef>.AllDefs.Where(q=>q.defName.StartsWith("HD_")&&q.root!=null).ToList())
        {
            int count=Find.QuestManager.QuestsListForReading.Count;
            var slate=new RimWorld.QuestGen.Slate();slate.Set("points",StorytellerUtility.DefaultThreatPointsNow(map));
            bool canRun=quest.CanRun(slate,map);
            startQuest.Invoke(null,new object[]{quest});
            int added=Find.QuestManager.QuestsListForReading.Count-count;
            Write("Debug quest "+quest.defName+": canRun="+canRun+" added="+added);
            Check(!canRun||added==1,"Debug command starts "+quest.defName);
            if(quest.defName.StartsWith("HD_Recon_"))Check(canRun&&added==1,"Recon quest "+quest.defName+" can be started");
        }
        // An outlaw that leaves alive becomes an ordinary LOW member in the world.
        var leaver=OutlawGangReplacement.Generate(low,map.Tile)[0];
        Find.WorldPawns.PassToWorld(leaver,PawnDiscardDecideMode.KeepForever);
        Check(leaver.kindDef==low.def.basicMemberKind&&!OutlawGangReplacement.IsOutlaw(leaver),"Outlaw passed to the world becomes "+leaver.kindDef.defName);

        // Fight on the home map with the friendly LOW faction.
        var colonist=map.mapPawns.FreeColonistsSpawned.First();
        var ordinary=PawnGenerator.GeneratePawn(new PawnGenerationRequest(low.def.basicMemberKind,low));
        IntVec3 near=CellFinder.RandomClosewalkCellNear(colonist.Position,map,6);
        foreach(var p in fighters)GenSpawn.Spawn(p,CellFinder.RandomClosewalkCellNear(near,map,3),map);
        GenSpawn.Spawn(ordinary,CellFinder.RandomClosewalkCellNear(near,map,3),map);
        LordMaker.MakeNewLord(low,new LordJob_AssaultColony(low,false,false),map,fighters);
        var a=fighters[0];
        Check(a.HostileTo(colonist)&&colonist.HostileTo(a)&&a.HostileTo(Faction.OfPlayer),"Fighting outlaws and colonists are hostile to each other");
        Check(!ordinary.HostileTo(colonist)&&!low.HostileTo(Faction.OfPlayer),"Ordinary LOW members and the faction stay friendly");
        Check(!PawnNameColorUtility.PawnNameColorOf(a).Equals(PawnNameColorUtility.PawnNameColorOf(ordinary)),"Fighting outlaw name is drawn as hostile, unlike an ordinary LOW member");
        Check(map.attackTargetsCache.GetPotentialTargetsFor(a).Any(t=>t.Thing==colonist),"Outlaw target search finds the colonist");
        Check(map.attackTargetsCache.GetPotentialTargetsFor(colonist).Any(t=>t.Thing==a),"Colonist target search finds the outlaw");
        Check(!map.attackTargetsCache.GetPotentialTargetsFor(colonist).Any(t=>t.Thing==ordinary),"Colonist target search ignores ordinary LOW members");
        int goodwill=low.PlayerGoodwill;
        fighters[1].TakeDamage(Shot(colonist));
        Check(low.PlayerGoodwill==goodwill,"Shooting a fighting outlaw keeps goodwill at "+goodwill);
        fighters[1].Kill(Shot(colonist,500f));
        Check(fighters[1].Dead&&low.PlayerGoodwill==goodwill,"Killing a fighting outlaw keeps goodwill at "+goodwill);
        low.Notify_MemberCaptured(fighters[2],Faction.OfPlayer);
        Check(low.PlayerGoodwill==goodwill,"Capturing an outlaw keeps goodwill at "+goodwill);
        var runner=fighters[3];
        runner.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.PanicFlee,forced:true);
        Check(runner.MentalStateDef==MentalStateDefOf.PanicFlee&&!runner.HostileTo(colonist),"A fleeing outlaw is no longer hostile");
        Check(!Patch_OutlawGang_NameColor.HostileForName(low,Faction.OfPlayer,runner),"A fleeing outlaw's name is no longer drawn as hostile");
        runner.TakeDamage(Shot(colonist));
        int fleeingLoss=goodwill-low.PlayerGoodwill;
        goodwill=low.PlayerGoodwill;
        ordinary.TakeDamage(Shot(colonist));
        int ordinaryLoss=goodwill-low.PlayerGoodwill;
        Check(ordinaryLoss>0,"Shooting an ordinary LOW member still lowers goodwill by "+ordinaryLoss);
        Check(fleeingLoss>0&&fleeingLoss<ordinaryLoss,"Shooting a fleeing outlaw costs less goodwill ("+fleeingLoss+") than an ordinary member ("+ordinaryLoss+")");
        // Let the remaining fighters act on their own.
        fighters=fighters.Where(p=>p.Spawned&&!p.Dead&&p!=runner&&p!=fighters[2]).ToList();
        Check(fighters.Count>=1,"At least one outlaw is left to fight ("+fighters.Count+")");
        phase=1;waitUntil=Find.TickManager.TicksGame+900;
        Find.TickManager.CurTimeSpeed=TimeSpeed.Ultrafast;
    }
    void Finish()
    {
        Find.TickManager.Pause();
        var colonists=Find.CurrentMap.mapPawns.FreeColonistsSpawned.ToList();
        bool engaged=fighters.Any(p=>p.mindState.enemyTarget is Thing t&&t.Faction==Faction.OfPlayer
            ||p.mindState.lastAttackTargetTick>0&&p.mindState.lastAttackedTarget.Thing?.Faction==Faction.OfPlayer);
        Write("Fighters after 900 ticks: "+string.Join(",",fighters.Select(p=>p.LabelShort+" job="+p.CurJobDef?.defName+" target="+(p.mindState.enemyTarget as Thing)?.LabelShort)));
        Check(engaged,"Outlaws target or attack the player's pawns on their own");
        Check(!low.HostileTo(Faction.OfPlayer),"LOW is still not hostile after the fight");
        Write("COMPLETE");Waylith.EngineApplication.Instance.Quit(0);
    }
}
