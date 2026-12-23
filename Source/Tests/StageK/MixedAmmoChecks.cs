using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.StageK;
// Mixed belts on the four turrets, personal mixed magazines and the experimental reload, through native firing.
public sealed partial class Checks
{
    // Stand-in holder that draws a gun's belt options in a chosen feed style (screenshots only).
    private sealed class PreviewHolder:IMixedAmmoHolder
    {
        private readonly MixedBeltExtension e;private List<ThingDef> seq;
        public PreviewHolder(string gun,MixedAmmoStyle style,int slots){e=Def<ThingDef>(gun).GetModExtension<MixedBeltExtension>();Style=style;MaxSlots=slots;
            seq=Enumerable.Range(0,Math.Min(slots,5)).Select(i=>e.Options[i%Math.Min(3,e.Options.Count)].projectile).ToList();}
        public string EditorTitle=>"Preview: "+Style;public MixedAmmoStyle Style{get;}public int MaxSlots{get;}
        public IReadOnlyList<MixedRoundOption> Options=>e.Options;public List<ThingDef> CurrentSequence=>seq;
        public List<ThingDef> DefaultSequence=>e.defaultSequence;public int NextIndex=>0;public void ApplySequence(List<ThingDef> s)=>seq=s;
    }
    private IEnumerable<int> MixedScreenshot(IMixedAmmoHolder holder,string name)
    {
        var dialog=new Dialog_MixedAmmunition(holder);Find.WindowStack.Add(dialog);
        for(int i=0;i<20;i++)yield return 1;
        UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,name+".png"));
        for(int i=0;i<20;i++)yield return 1;
        Check(Find.WindowStack.IsOpen<Dialog_MixedAmmunition>(),"Editor opened and drew without closing on error: "+name);
        dialog.Close();yield return 1;
    }
    private string[] MixedShots(Thing launcher,int start)=>itemShots.Skip(start).Where(s=>s.launcher==launcher).Select(s=>s.projectile.defName).ToArray();
    private static string[] Repeat(string[] pattern,int offset,int count)=>Enumerable.Range(offset,count).Select(i=>pattern[i%pattern.Length]).ToArray();
    private static List<ThingDef> Defs(params string[] names)=>names.Select(n=>Def<ThingDef>(n)).ToList();

    private void MixedBurst(Building_TurretGun turret,string[] expected,string label)
    {
        var verb=turret.AttackVerb;int start=itemShots.Count;
        Check(verb.TryStartCastOn(turret.Position+new IntVec3(0,0,18),canHitNonTargetPawns:false,preventFriendlyFire:true),"Native firing starts: "+label);
        for(int i=0;i<400&&verb.Bursting;i++)verb.VerbTick();
        var shots=MixedShots(turret,start);
        Check(shots.SequenceEqual(expected),"Native launched order: "+label+"; actual="+string.Join(",",shots));
        verb.Reset();
    }

    private bool PawnShot(Pawn pawn,IntVec3 target)
    {
        var verb=pawn.equipment.PrimaryEq.PrimaryVerb;
        Traverse.Create(verb).Field("currentTarget").SetValue(new LocalTargetInfo(target));
        return (bool)AccessTools.Method(verb.GetType(),"TryCastShot").Invoke(verb,null);
    }

    private IEnumerable<int> MixedAmmoChecks()
    {
        playMap=Find.CurrentMap;DebugSettings.enableStoryteller=false;DebugSettings.enableRandomMentalStates=false;DebugSettings.noAnimals=true;
        foreach(var pawn in playMap.mapPawns.AllPawnsSpawned.ToList())pawn.DeSpawn();
        foreach(var cell in CellRect.CenteredOn(playMap.Center,35))
        {
            foreach(var t in cell.GetThingList(playMap).ToList())if(t.Spawned&&t.def.destroyable)t.Destroy();
            playMap.terrainGrid.SetTerrain(cell,TerrainDefOf.Concrete);playMap.roofGrid.SetRoof(cell,null);playMap.fogGrid.Unfog(cell);
        }
        var h=new Harmony("helodrace.tests.mixed-ammo");
        h.Patch(AccessTools.PropertyGetter(typeof(MapTemperature),nameof(MapTemperature.OutdoorTemp)),prefix:new HarmonyMethod(typeof(Checks),nameof(Climate)));
        h.Patch(AccessTools.GetDeclaredMethods(typeof(Projectile)).Single(m=>m.Name==nameof(Projectile.Launch)&&m.GetParameters().Length==8),postfix:new HarmonyMethod(typeof(Checks),nameof(ItemLaunch)));itemChecks=this;
        playMap.weatherManager.curWeather=playMap.weatherManager.lastWeather=WeatherDefOf.Clear;playMap.skyManager.ForceSetCurSkyGlow(1);

        // ---- M2HB: factory belt, a custom belt, and the belt position carried across bursts ----
        var m2=(Building_TurretGun)ItemBuilding("HD_Building_M2HB",-15,15);m2.GetComp<CompRefuelable>().Refuel(100);
        var m2Belt=m2.GetComp<CompMixedBelt>();
        Check(m2Belt!=null&&m2Belt.Style==MixedAmmoStyle.AmmoCan&&m2Belt.Options.Count>=3,"M2HB has an ammunition-can belt of three .50 rounds");
        var factory=new[]{"HD_Bullet_12799M8_Proj","HD_Bullet_12799M8_Proj","HD_Bullet_12799M8_Proj","HD_Bullet_12799M8_Proj","HD_Bullet_12799M20_Proj"};
        MixedBurst(m2,Repeat(factory,0,10),"M2HB factory belt");
        var custom=new[]{"HD_Bullet_12799M20_Proj","HD_Bullet_12799M8_Proj","HD_Bullet_12799M8_Proj","HD_Bullet_12799M2Ball_Proj"};
        m2Belt.ApplySequence(Defs(custom));
        Check(m2Belt.CurrentSequence.Select(d=>d.defName).SequenceEqual(custom)&&m2Belt.NextIndex==0,"Loaded belt starts at its first round");
        MixedBurst(m2,Repeat(custom,0,10),"M2HB custom belt, first burst");
        MixedBurst(m2,Repeat(custom,10,10),"M2HB custom belt continues where the last burst stopped");
        Check(m2Belt.CompInspectStringExtra().Contains("M20 API-T / M8 API / M8 API / M2 Ball"),"Inspect string lists the loaded order");
        m2Belt.ApplySequence(Defs(factory));
        Check(m2Belt.CurrentSequence==m2Belt.DefaultSequence,"Loading the factory order stores no custom belt");

        // ---- M167: drum, HEI-T/HEI/HEI/HEI/API ----
        var m167=(Building_TurretGun)ItemBuilding("HD_Building_M167VADS",15,-15);m167.GetComp<CompRefuelable>().Refuel(500);
        var drum=m167.GetComp<CompMixedBelt>();
        Check(drum.Style==MixedAmmoStyle.CannonBelt&&drum.Options.All(o=>o.Texture!=null),"M167 linked belt lists 20 mm rounds with their textures");
        var heit=new[]{"HD_Projectile_20mmHEIT","HD_Projectile_20mmHEI","HD_Projectile_20mmHEI","HD_Projectile_20mmHEI","HD_Projectile_20mmAPI"};
        drum.ApplySequence(Defs(heit));
        MixedBurst(m167,Repeat(heit,0,m167.AttackVerb.verbProps.burstShotCount),"M167 HEI-T/HEI/HEI/HEI/API");

        // ---- M1917: cloth belt with the new .30-06 AP and tracer ----
        var m1917=(Building_TurretGun)ItemBuilding("HD_Building_M1917HMG",-15,-15);m1917.GetComp<CompRefuelable>().Refuel(250);
        var cloth=m1917.GetComp<CompMixedBelt>();
        Check(cloth.Style==MixedAmmoStyle.ClothBelt&&cloth.Options.Count==4&&cloth.Options.All(o=>o.Texture!=null),"M1917 cloth belt lists four .30-06 rounds with textures");
        MixedBurst(m1917,Repeat(new[]{"HD_Bullet_3006M1Ball_Proj"},0,10),"M1917 factory belt stays M1 ball");
        var ap=new[]{"HD_Bullet_3006M1Tracer_Proj","HD_Bullet_3006M2AP_Proj","HD_Bullet_3006M2AP_Proj","HD_Bullet_3006M2AP_Proj"};
        cloth.ApplySequence(Defs(ap));
        MixedBurst(m1917,Repeat(ap,0,10),"M1917 tracer and AP belt");

        // ---- M1914 11 mm: rigid feed strip with ball and incendiary ----
        var m1914=(Building_TurretGun)ItemBuilding("HD_Building_M1914Hotchkiss",15,15);m1914.GetComp<CompRefuelable>().Refuel(240);
        var strip=m1914.GetComp<CompMixedBelt>();
        Check(strip.Style==MixedAmmoStyle.FeedStrip&&strip.Options.Count==2&&strip.Options.All(o=>o.Texture!=null),"M1914 11 mm feed strip lists two 11x59mmR rounds with textures");
        var stripOrder=new[]{"HD_Bullet_11x59RBall_Proj","HD_Bullet_11x59RBall_Proj","HD_Bullet_11x59RBall_Proj","HD_Bullet_11x59RIncendiary_Proj"};
        MixedBurst(m1914,Repeat(stripOrder,0,8),"M1914 11 mm factory strip");
        var allFire=new[]{"HD_Bullet_11x59RIncendiary_Proj"};
        strip.ApplySequence(Defs(allFire));
        MixedBurst(m1914,Repeat(allFire,0,8),"M1914 11 mm incendiary strip");
        var stripFire=m1914.GunCompEq.parent.def.GetModExtension<Helodrace.ModernWar.ModularGraph.ProceduralGunfireExtension>();
        Check(stripFire!=null&&stripFire.casingMoteDef==Def<ThingDef>("HD_Mote_Shell11x59R_Mote")&&!stripFire.ConfigErrors().Any(),"M1914 11 mm has its own procedural gunfire and case");
        Check(new[]{m1914.def.graphicData.texPath,m1914.def.uiIconPath,m1914.def.building.turretGunDef.graphicData.texPath}.All(t=>ContentFinder<UnityEngine.Texture2D>.Get(t,false)!=null),"M1914 11 mm tripod, gun and icon textures load");

        // ---- CROWS: belt kept per mounted gun ----
        foreach(string n in new[]{"HD_Gun_CrowsII","HD_Gun_CrowsII_M240B","HD_Gun_CrowsII_M249Weapon"})
        {var e=Def<ThingDef>(n).GetModExtension<MixedBeltExtension>();Check(e.style==MixedAmmoStyle.RemoteBox&&e.Options.Count>=3&&e.Options.All(o=>o.Texture!=null),"CROWS gun has a remote-box belt with textures: "+n);}
        Check(Def<ThingDef>("HD_Gun_CrowsII_M249Weapon").GetModExtension<MixedBeltExtension>().Options.Any(o=>o.MissingResearch!=null)
            ==!Def<ResearchProjectDef>("HelodAdvancedAmmunition").IsFinished,"CROWS M249 rounds follow their ammunition research");

        // ---- Personal reload (experimental) ----
        var settings=HelodraceBase.Instance.RaidOptions;bool wasReload=settings.personalReload;settings.personalReload=true;
        var shooter=PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist,Faction.OfPlayer,forceGenerateNewPawn:true,mustBeCapableOfViolence:true,canGeneratePawnRelations:false));
        shooter.equipment.DestroyAllEquipment();GenSpawn.Spawn(shooter,playMap.Center,playMap);fixtures.Add(shooter);
        var wait=JobMaker.MakeJob(JobDefOf.Wait);wait.expiryInterval=999999;shooter.jobs.StartJob(wait,JobCondition.InterruptForced);
        var garand=(ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M1Garand_Weapon"));shooter.equipment.AddEquipment(garand);
        var magazine=garand.GetComp<CompPersonalMagazine>();
        Check(magazine!=null&&magazine.UsesReload&&magazine.Capacity==8&&magazine.Rounds==8,"M1 Hartwell holds an eight-round clip");
        var target=playMap.Center+new IntVec3(0,0,12);
        for(int i=0;i<8;i++)Check(PawnShot(shooter,target),"Native rifle shot "+(i+1));
        Check(magazine.Empty&&!shooter.equipment.PrimaryEq.PrimaryVerb.TryStartCastOn(target),"Empty clip refuses a new burst");
        yield return 2;
        Check(magazine.Reloading&&shooter.CurJobDef==JobDefOf.Wait,"Shooter starts reloading without leaving the current job; job="+shooter.CurJobDef);
        int reloadTicks=magazine.ReloadSeconds.SecondsToTicks();yield return reloadTicks+10;
        Check(magazine.Rounds==8&&!magazine.Reloading,"Reload refills the clip after "+reloadTicks+" ticks with no ammunition item");
        settings.personalReload=false;
        Check(!magazine.UsesReload&&!magazine.Empty,"Turning the setting off frees the weapon");
        settings.personalReload=true;

        // ---- Graph AR15: mixed magazine and see-through magazine count ----
        foreach(var p in new[]{"HelodLowAutomaticRifle","HelodMidAutomaticRifle","HelodAdvancedAmmunition"})Find.ResearchManager.FinishProject(Def<ResearchProjectDef>(p),doCompletionDialog:false);
        shooter.equipment.DestroyAllEquipment();
        var m4=(ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"));shooter.equipment.AddEquipment(m4);
        var m4Mag=m4.GetComp<CompPersonalMagazine>();var graph=m4.GetComp<Helodrace.ModernWar.ModularGraph.CompGraphModularWeapon>();
        Check(m4Mag!=null&&m4Mag.Capacity>=20&&m4Mag.MixedAvailable&&m4Mag.Style==MixedAmmoStyle.BoxMagazine,"M4A1 magazine is tracked and offers mixed loading; capacity="+m4Mag?.Capacity);
        var mix=new[]{"HD_Bullet_556M855_Proj","HD_Bullet_556M995_Proj"};
        m4Mag.ApplySequence(Defs(mix));
        yield return 2;
        Check(m4Mag.Reloading,"Loading a new order reloads the rifle");
        yield return m4Mag.ReloadSeconds.SecondsToTicks()+10;
        int m4Start=itemShots.Count;
        for(int i=0;i<4;i++)Check(PawnShot(shooter,target),"Native M4A1 shot "+(i+1));
        var m4Shots=MixedShots(shooter,m4Start);
        Check(m4Shots.SequenceEqual(Repeat(mix,0,4)),"M4A1 fires the mixed order; actual="+string.Join(",",m4Shots));
        Check(graph.MagazineRounds==m4Mag.Capacity-4&&m4Mag.Rounds==m4Mag.Capacity-4,"See-through magazine count follows the shots");
        Check(m4Mag.ProjectileAt(0).defName==mix[0],"Next round shown at the feed lips is the next to fire");
        if(GenCommandLine.TryGetCommandLineArg("hdKMixedAmmoShots",out _))
        {
            Find.CameraDriver.JumpToCurrentMapLoc(playMap.Center);
            foreach(var step in MixedScreenshot(m2Belt,"editor-m2hb"))yield return step;
            foreach(var step in MixedScreenshot(drum,"editor-m167"))yield return step;
            foreach(var step in MixedScreenshot(cloth,"editor-m1917"))yield return step;
            strip.ApplySequence(strip.DefaultSequence.ToList());
            foreach(var step in MixedScreenshot(strip,"editor-m1914"))yield return step;
            foreach(var step in MixedScreenshot(new PreviewHolder("HD_Gun_CrowsII_M240B",MixedAmmoStyle.RemoteBox,10),"editor-crows"))yield return step;
            foreach(var step in MixedScreenshot(m4Mag,"editor-m4a1"))yield return step;
            foreach(var step in MixedScreenshot(new PreviewHolder("HD_Gun_CrowsII_M249Weapon",MixedAmmoStyle.BeltBox,10),"editor-beltbox"))yield return step;
            foreach(var step in MixedScreenshot(new PreviewHolder("HD_Gun_CrowsII_M249Weapon",MixedAmmoStyle.PistolMagazine,7),"editor-pistol"))yield return step;
            m2Belt.ApplySequence(Defs(custom));
            shooter.drafter.Drafted=true;Find.Selector.ClearSelection();Find.Selector.Select(shooter);
            for(int i=0;i<20;i++)yield return 1;
            UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,"gizmos-m4a1.png"));
            for(int i=0;i<20;i++)yield return 1;
            Find.Selector.ClearSelection();Find.Selector.Select(m2);
            for(int i=0;i<20;i++)yield return 1;
            UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,"gizmos-m2hb.png"));
            for(int i=0;i<20;i++)yield return 1;
            // Heavy machine guns side by side on the map.
            Find.Selector.ClearSelection();
            var row=new[]{"HD_Building_M1917HMG","HD_Building_M1914Hotchkiss","HD_Building_M2HB"};
            for(int i=0;i<row.Length;i++)ItemBuilding(row[i],-4+i*4,-8);
            Find.CameraDriver.SetRootPosAndSize((playMap.Center+new IntVec3(0,0,-8)).ToVector3Shifted(),8f);
            for(int i=0;i<30;i++)yield return 1;
            UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,"map-heavy-machine-guns.png"));
            for(int i=0;i<20;i++)yield return 1;
        }
        settings.personalReload=wasReload;
        h.UnpatchAll("helodrace.tests.mixed-ammo");itemChecks=null;
        Finish();
    }
}
