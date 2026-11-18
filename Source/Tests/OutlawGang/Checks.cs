using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
namespace Helodrace.Tests.OutlawGang;
// Exercises the native ambush paths with the replacement chance forced to 1 and 0.
public sealed class Checks:GameComponent
{
    bool started;string output;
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
            Check(p.Faction==faction,path+": keeps the bandit faction");
            string gun=p.equipment.Primary?.def.defName;
            bool rifleman=p.kindDef.defName=="HD_OutlawRifleman";
            Check(gun!=null&&(rifleman?Rifles:Revolvers).Contains(gun),path+": "+p.kindDef.defName+" carries "+gun);
            var worn=p.apparel.WornApparel.Select(a=>a.def.defName).ToList();
            Check(worn.Contains("HD_Apparel_CowboyHat")&&worn.Contains("Apparel_CollarShirt")&&worn.Contains("Apparel_Pants")&&worn.Contains(rifleman?"HD_WildWestLeatherVest":"Apparel_Duster"),path+": western outfit "+string.Join(",",worn));
        }
    }
    public override void GameComponentTick()
    {
        if(started||Find.CurrentMap==null||!GenCommandLine.TryGetCommandLineArg("hdOutlawGang",out output))return;started=true;
        Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"checks.txt"),"Actual 1.7 outlaw gang checks\n");
        try
        {
            Find.TickManager.Pause();var map=Find.CurrentMap;
            var settings=HelodOutlawGangDef.Settings;
            Check(settings!=null&&Math.Abs(settings.chance-.22f)<.001f&&settings.countRange.min==4&&settings.countRange.max==5,"Tuning def loads with 22% chance and 4-5 pawns");
            var pirateDef=DefDatabase<FactionDef>.GetNamed("Pirate");
            var pirate=Find.FactionManager.FirstFactionOfDef(pirateDef);
            if(pirate==null)
            {
                // The quicktest world may not roll a pirate band.
                pirate=FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(pirateDef));
                Find.FactionManager.Add(pirate);
                Write("NOTE: generated a Pirate faction for the quicktest world");
            }
            Check(pirate!=null&&pirate.HostileTo(Faction.OfPlayer),"Pirate faction exists and is hostile");
            float chance=settings.chance;
            var worker=(IncidentWorker_Ambush_EnemyFaction)DefDatabase<IncidentDef>.GetNamed("Ambush").Worker;
            var generate=AccessTools.Method(typeof(IncidentWorker_Ambush_EnemyFaction),"GeneratePawns");
            var text=AccessTools.Method(typeof(IncidentWorker_Ambush_EnemyFaction),"GetLetterText");
            var label=AccessTools.Method(typeof(IncidentWorker_Ambush),"GetLetterLabel");
            IncidentParms Parms(Faction f,float points)=>new IncidentParms{target=map,faction=f,points=points};
            settings.chance=1f;
            // Native GeneratePawns rolls the ambushing faction itself.
            int pirateHits=0;
            for(int attempt=0;attempt<80&&pirateHits<4;attempt++)
            {
                var parms=Parms(pirate,500);
                var gang=(List<Pawn>)generate.Invoke(worker,new object[]{parms});
                if(parms.faction!=pirate)
                {
                    Check(!gang.Any(OutlawGangReplacement.IsOutlaw),"Caravan ambush by "+parms.faction?.def.defName+" stays native");
                    foreach(var p in gang)Find.WorldPawns.PassToWorld(p,RimWorld.Planet.PawnDiscardDecideMode.Discard);
                    continue;
                }
                pirateHits++;
                CheckGang(gang,pirate,"Caravan ambush");
                string letter=(string)text.Invoke(worker,new object[]{gang[0],parms});
                string expected="HD_OutlawGang_CaravanLetterText".Translate("yourCaravan".TranslateSimple(),pirate.NameColored).Resolve().CapitalizeFirst();
                Check(letter==expected,"Caravan ambush letter uses the outlaw text: "+letter);
                Check((string)label.Invoke(worker,new object[]{gang[0],parms})=="HD_OutlawGang_LetterLabel".Translate(),"Caravan ambush letter label names the outlaw gang");
                foreach(var p in gang)Find.WorldPawns.PassToWorld(p,RimWorld.Planet.PawnDiscardDecideMode.Discard);
            }
            Check(pirateHits==4,"Caravan ambush reached the pirate faction four times");
            for(int i=0;i<10;i++)
            {
                var high=(List<Pawn>)generate.Invoke(worker,new object[]{Parms(pirate,3000)});
                Check(high.Count>0&&!high.Any(OutlawGangReplacement.IsOutlaw),"Points above the range keep the native group ("+high.Count+" pawns)");
            }
            settings.chance=0f;
            for(int i=0;i<10;i++)
            {
                var normal=(List<Pawn>)generate.Invoke(worker,new object[]{Parms(pirate,500)});
                Check(normal.Count>0&&!normal.Any(OutlawGangReplacement.IsOutlaw),"Chance 0 keeps ordinary bandits");
            }
            settings.chance=1f;
            // Quest-site ambush: the native signal action picks a random enemy faction on a player map.
            bool sitePirate=false;
            for(int attempt=0;attempt<40&&!sitePirate;attempt++)
            {
                var action=(SignalAction_Ambush)ThingMaker.MakeThing(ThingDefOf.SignalAction_Ambush);
                action.points=500;action.ambushType=SignalActionAmbushType.Normal;action.spawnNear=map.Center;action.spawnAround=CellRect.CenteredOn(map.Center,4);
                GenSpawn.Spawn(action,map.Center,map);
                int letters=Find.LetterStack.LettersListForReading.Count;
                var before=map.mapPawns.AllPawnsSpawned.ToHashSet();
                AccessTools.Method(typeof(SignalAction_Ambush),"DoAction").Invoke(action,new object[]{default(SignalArgs)});
                var spawned=map.mapPawns.AllPawnsSpawned.Where(p=>!before.Contains(p)).ToList();
                if(spawned.Count>0&&spawned[0].Faction==pirate)
                {
                    sitePirate=true;
                    CheckGang(spawned,pirate,"Site ambush");
                    var letter=Find.LetterStack.LettersListForReading.Skip(letters).FirstOrDefault(l=>l.Label=="HD_OutlawGang_LetterLabel".Translate());
                    Check(letter!=null,"Site ambush sends the outlaw gang letter");
                }
                else Check(!spawned.Any(OutlawGangReplacement.IsOutlaw),"Site ambush by "+(spawned.FirstOrDefault()?.Faction?.def.defName??"none")+" stays native");
                foreach(var p in spawned)p.Destroy(DestroyMode.Vanish);
                if(!action.Destroyed)action.Destroy();
            }
            Check(sitePirate,"Site ambush reached the pirate faction within 40 attempts");
            settings.chance=chance;
            Write("COMPLETE");Waylith.EngineApplication.Instance.Quit(0);
        }
        catch(Exception e){Write("FAIL: "+e);Log.Error(e.ToString());Waylith.EngineApplication.Instance.Quit(1);}
    }
}
