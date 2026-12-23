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
        var hotchkiss=Def<ThingDef>("HD_Building_M1914Hotchkiss");var gras=Def<ThingDef>("HD_11x59mmRMixedRound");
        Check(!hotchkiss.BuildableByPlayer&&hotchkiss.blueprintDef==null&&hotchkiss.Minifiable,"M1914 11 mm cannot be built but can be installed");
        Check(!DefDatabase<RecipeDef>.AllDefs.Any(r=>r.products!=null&&r.products.Any(p=>p.thingDef==gras||p.thingDef==hotchkiss))&&!gras.tradeability.TraderCanSell()&&!hotchkiss.tradeability.TraderCanSell(),"No recipe or trader provides the M1914 11 mm or its rounds");
        var shipment=Def<IncidentDef>("HD_M1914HotchkissShipment");
        Func<int> guns=()=>playMap.listerThings.ThingsInGroup(ThingRequestGroup.MinifiedThing).Count(t=>t.GetInnerIfMinified().def==hotchkiss);
        Func<int> grasCount=()=>playMap.listerThings.ThingsOfDef(gras).Sum(t=>t.stackCount);
        Check(shipment.Worker.TryExecute(new IncidentParms{target=playMap,forced=true}),"First M1914 shipment arrives");
        yield return 800;
        int firstRounds=grasCount();
        Check(guns()==1&&firstRounds>=480&&firstRounds<=720,"First shipment lands one packed gun and its rounds; guns="+guns()+", rounds="+firstRounds);
        Check(shipment.Worker.TryExecute(new IncidentParms{target=playMap,forced=true}),"Second M1914 shipment arrives");
        yield return 800;
        int secondRounds=grasCount()-firstRounds;
        Check(guns()==1&&secondRounds>=480&&secondRounds<=720,"Later shipment lands rounds only; guns="+guns()+", rounds="+secondRounds);
        var m1914=(Building_TurretGun)ItemBuilding("HD_Building_M1914Hotchkiss",15,15);
        var m1914Fuel=m1914.GetComp<CompRefuelable>();var feed=m1914.GetComp<CompFeedStripTurret>();
        Check(m1914Fuel.Fuel==0&&m1914Fuel.Props.fuelFilter.AllowedThingDefs.SequenceEqual(new[]{gras}),"M1914 11 mm loads only 11x59mmR rounds and arrives empty");
        yield return 2;
        Check(feed.RoundsOnStrip==0,"No strip in an empty M1914 11 mm");
        var grasStack=ThingMaker.MakeThing(gras);grasStack.stackCount=300;GenSpawn.Spawn(grasStack,m1914.Position+new IntVec3(2,0,0),playMap);
        m1914Fuel.Refuel(new List<Thing>{grasStack});
        Check(m1914Fuel.Fuel==240&&grasStack.stackCount==60,"Loading uses one round item per shot; fuel="+m1914Fuel.Fuel+", left="+grasStack.stackCount);
        yield return 2;
        Check(feed.RoundsOnStrip==24,"A full strip goes in after loading");
        var strip=m1914.GetComp<CompMixedBelt>();
        Check(strip.Style==MixedAmmoStyle.FeedStrip&&strip.Options.Count==2&&strip.Options.All(o=>o.Texture!=null),"M1914 11 mm feed strip lists two 11x59mmR rounds with textures");
        var stripOrder=new[]{"HD_Bullet_11x59RBall_Proj","HD_Bullet_11x59RBall_Proj","HD_Bullet_11x59RBall_Proj","HD_Bullet_11x59RIncendiary_Proj"};
        MixedBurst(m1914,Repeat(stripOrder,0,8),"M1914 11 mm factory strip");
        var allFire=new[]{"HD_Bullet_11x59RIncendiary_Proj"};
        strip.ApplySequence(Defs(allFire));
        MixedBurst(m1914,Repeat(allFire,0,8),"M1914 11 mm incendiary strip");
        float pitch=((CompProperties_FeedStripTurret)feed.props).stripPitch;
        Check(m1914Fuel.Fuel==224&&feed.RoundsOnStrip==8&&Math.Abs(feed.StripTravel-15*pitch)<1e-4f,"Strip starts the step of its last shot; travel="+feed.StripTravel/pitch);
        yield return 6;
        Check(Math.Abs(feed.StripTravel-16*pitch)<1e-4f,"Strip has moved one place per shot; travel="+feed.StripTravel/pitch);
        MixedBurst(m1914,Repeat(allFire,0,8),"M1914 11 mm last rounds of the strip");
        Check(feed.RoundsOnStrip==0,"The strip runs out after 24 rounds");
        yield return 10;
        Check(feed.ChangingStrip&&feed.RoundsOnStrip==24,"The spent strip leaves and the next one follows");
        yield return 60;
        Check(!feed.ChangingStrip&&feed.StripTravel==0f,"The new strip is seated");
        m1914Fuel.ConsumeFuel(m1914Fuel.Fuel-10);yield return 2;
        Check(feed.RoundsOnStrip==10,"The strip never shows more rounds than are loaded");
        var gunProps=(CompProperties_FeedStripTurret)feed.props;
        Check(new[]{gunProps.lowerTexPath,gunProps.upperTexPath}.Concat(Enumerable.Range(0,25).Select(gunProps.StripTexture)).All(t=>ContentFinder<UnityEngine.Texture2D>.Get(t,false)!=null),"All layers and strip pictures load");
        Check(Def<ThingDef>("HD_Bullet_11x59RBall_Proj").projectile.GetDamageAmount(null)==22&&Def<ThingDef>("HD_Bullet_11x59RIncendiary_Proj").projectile.GetDamageAmount(null)==21,"11x59mmR ball 22 and incendiary 21 damage");
        var stripFire=m1914.GunCompEq.parent.def.GetModExtension<Helodrace.ModernWar.ModularGraph.ProceduralGunfireExtension>();
        Check(stripFire!=null&&stripFire.casingMoteDef==Def<ThingDef>("HD_Mote_Shell11x59R_Mote")&&!stripFire.ConfigErrors().Any(),"M1914 11 mm has its own procedural gunfire and case");
        Check(new[]{m1914.def.graphicData.texPath,m1914.def.uiIconPath}.All(t=>ContentFinder<UnityEngine.Texture2D>.Get(t,false)!=null),"M1914 11 mm tripod and icon textures load");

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
        Check(graph.MagazineRounds==m4Mag.Capacity-5&&graph.ChamberLoaded&&m4Mag.Rounds==m4Mag.Capacity-4,"See-through magazine count follows the shots, one round in the chamber");
        Check(m4Mag.ProjectileAt(0).defName==mix[0],"Next round shown at the feed lips is the next to fire");

        // ---- Chambered round: a reload with one in the chamber ends one over the magazine ----
        PersonalReload.RequestReload(shooter,m4);yield return m4Mag.ReloadSeconds.SecondsToTicks()+10;
        Check(m4Mag.Rounds==m4Mag.Capacity+1&&graph.MagazineRounds==m4Mag.Capacity&&m4Mag.Full,"A tactical reload keeps the chambered round; rounds="+m4Mag.Rounds);
        int keptStart=itemShots.Count;for(int i=0;i<3;i++)PawnShot(shooter,target);
        var kept=MixedShots(shooter,keptStart);
        Check(kept.SequenceEqual(new[]{mix[0],mix[0],mix[1]}),"The kept round fires first, then the new magazine from its first round; actual="+string.Join(",",kept));
        // ---- Starting a reload ends the aim or burst and empties the magazine; a cancelled one leaves the chambered round ----
        shooter.drafter.Drafted=true;
        var m4Verb=shooter.equipment.PrimaryEq.PrimaryVerb;m4Verb.Reset();shooter.stances.CancelBusyStanceHard();
        Check(m4Verb.TryStartCastOn(target)&&shooter.stances.curStance is Stance_Warmup,"The rifle starts aiming; stance="+shooter.stances.curStance);
        int held=m4Mag.Rounds;PersonalReload.RequestReload(shooter,m4,interruptible:true);
        Check(m4Mag.Reloading&&!(shooter.stances.curStance is Stance_Warmup),"A reload cuts the aim; stance="+shooter.stances.curStance);
        Check(m4Mag.Rounds==1&&m4Mag.RoundsInMagazine==0&&m4Mag.ChamberLoaded&&graph.MagazineRounds==0&&m4Mag.RemovedMagazineRounds==held-1,"The magazine is empty at once, the chamber is not; removed="+m4Mag.RemovedMagazineRounds);
        int cutStart=itemShots.Count;yield return 30;
        Check(m4Mag.Reloading&&itemShots.Count==cutStart&&!m4Verb.TryStartCastOn(target),"No shot leaves the rifle during the reload");
        m4Mag.CancelReload();
        Check(m4Mag.Rounds==1&&m4Mag.RoundsInMagazine==0&&m4Mag.ChamberLoaded,"A cancelled reload leaves the chambered round only; rounds="+m4Mag.Rounds);
        PersonalReload.RequestReload(shooter,m4,interruptible:true);yield return m4Mag.ReloadSeconds.SecondsToTicks()+10;
        Check(m4Mag.Rounds==m4Mag.Capacity+1,"The next reload fills it; rounds="+m4Mag.Rounds);
        m4Verb.Reset();shooter.stances.CancelBusyStanceHard();
        Traverse.Create(m4Verb).Field("burstShotsLeft").SetValue(2);Traverse.Create(m4Verb).Field("state").SetValue(VerbState.Bursting);
        PawnShot(shooter,target);PersonalReload.RequestReload(shooter,m4,interruptible:true);cutStart=itemShots.Count;
        yield return 30;
        Check(!m4Verb.Bursting&&m4Mag.Reloading&&m4Mag.Rounds==1&&itemShots.Count==cutStart,"A reload ends the burst");
        m4Mag.CancelReload();
        foreach(var kind in new[]{("HD_Gun_M1Garand_Weapon",0),("HD_Gun_M3A1_Weapon",0),("HD_Gun_SprMThree_Weapon",-1),("HD_Gun_M1941_Weapon",-1),("HD_Gun_M870_Weapon",-1),("HD_Gun_ColtSAA_Weapon",-1)})
        {
            shooter.equipment.DestroyAllEquipment();var other=(ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>(kind.Item1));shooter.equipment.AddEquipment(other);
            var otherMag=other.GetComp<CompPersonalMagazine>();PawnShot(shooter,target);int before=otherMag.Rounds;
            PersonalReload.RequestReload(shooter,other,interruptible:true);otherMag.CancelReload();
            Check(otherMag.Rounds==(kind.Item2<0?before:kind.Item2),"Cancelled reload: "+kind.Item1+" before="+before+" after="+otherMag.Rounds);
        }
        // Round-by-round loading: shooting at will does not stop it, a new attack order does.
        shooter.equipment.DestroyAllEquipment();var pump=(ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M870_Weapon"));shooter.equipment.AddEquipment(pump);
        var pumpMag=pump.GetComp<CompPersonalMagazine>();PawnShot(shooter,target);PawnShot(shooter,target);
        PersonalReload.RequestReload(shooter,pump,interruptible:true);
        Check(pumpMag.Reloading&&pumpMag.BlocksFiring,"Loading a tube goes on without a new order");
        var attack=JobMaker.MakeJob(JobDefOf.AttackStatic,target);attack.playerForced=true;shooter.jobs.StartJob(attack,JobCondition.InterruptForced);
        Check(!pumpMag.BlocksFiring,"A new attack order may cut the loading short; job="+shooter.CurJobDef);
        pumpMag.CancelReload();shooter.jobs.StopAll();shooter.drafter.Drafted=false;
        Check(!garand.GetComp<CompPersonalMagazine>().SeparateChamber,"An en-bloc clip rifle has no extra chambered round");
        foreach(string n in new[]{"HD_Gun_ColtSAA_Weapon","HD_Gun_M3A1_Weapon","HD_Gun_M1918A2HAR_Weapon","HD_Gun_M700_Weapon","HD_Gun_WinM1887_Weapon","HD_Gun_M249_Weapon","HD_Gun_Nailgun_Weapon"})
        {var d=DefDatabase<ThingDef>.GetNamedSilentFail(n);if(d!=null)Check(!((ThingWithComps)ThingMaker.MakeThing(d)).GetComp<CompPersonalMagazine>().SeparateChamber,"No extra chambered round: "+n);else Check(false,"Missing gun "+n);}

        // ---- Shotguns: no mixed tube, a secondary shell put into the chamber by hand ----
        var post=shooter.Position;shooter.drafter.Drafted=true;
        var buck="HD_Bullet_12Gauge00Buck_Proj";var slug="HD_Bullet_12gaSlug_Proj";var slugAmmo=Def<ThingDef>("HD_Ammunition_12gaSlug_Ammo");
        foreach(string n in new[]{"HD_Gun_M870_Weapon","HD_Gun_M500_Weapon","HD_Gun_M1014_Weapon"})
        {
            settings.personalReload=true;shooter.equipment.DestroyAllEquipment();shooter.Position=post;shooter.Notify_Teleported();shooter.drafter.Drafted=true;
            var gun=(ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>(n));shooter.equipment.AddEquipment(gun);
            var mag=gun.GetComp<CompPersonalMagazine>();var g=gun.GetComp<Helodrace.ModernWar.ModularGraph.CompGraphModularWeapon>();int cap=mag.Capacity;
            Check(mag.IsShotgun&&!mag.MixedAvailable&&mag.SecondaryAvailable&&mag.SeparateChamber&&mag.MagazineStyle==PersonalMagazineStyle.Tube,"Shotgun offers a secondary shell and no mixed order: "+n);
            mag.StartSecondaryLoad();Check(!mag.Reloading,"Nothing is loaded until a secondary shell is picked: "+n);
            g.SetSecondaryAmmo(g.Ammo);Check(g.SecondaryAmmo==null,"The loaded shell is not its own secondary: "+n);
            g.SetSecondaryAmmo(slugAmmo);Check(g.SecondaryAmmo==slugAmmo,"Slug picked: "+n);
            Check(Helodrace.ModernWar.ModularGraph.GraphWeaponAnimPlayer.Choose(g,Helodrace.ModernWar.ModularGraph.GraphAnimKind.ChamberLoad,Helodrace.ModernWar.ModularGraph.GraphAnimVariant.Any,Helodrace.ModernWar.ModularGraph.GraphStoppage.None)!=null,"A chamber loading clip exists: "+n);
            int ticks=mag.SecondaryLoadSeconds.SecondsToTicks()+5;
            mag.StartSecondaryLoad();Check(mag.LoadingSecondary&&mag.BlocksFiring,"Loading the shell keeps the gun from firing: "+n);
            yield return ticks/2;
            Check(!mag.ChamberLoaded&&mag.Rounds==cap-1,"The chamber is cleared part way: "+n+" rounds="+mag.Rounds);
            yield return ticks;
            Check(mag.SecondaryChambered&&mag.Rounds==cap&&mag.RoundsInMagazine==cap-1,"The slug is chambered and the tube is untouched: "+n+" "+mag.RoundsText);
            PersonalReload.RequestReload(shooter,gun);yield return mag.HolderReloadSeconds.SecondsToTicks()+20;
            Check(mag.Rounds==cap+1&&mag.SecondaryChambered,"Topping up the tube leaves the slug chambered: "+n+" "+mag.RoundsText);
            string save=System.IO.Path.Combine(output,"secondary-"+n+".xml");Thing copy=gun;
            Scribe.saver.InitSaving(save,"check");Scribe_Deep.Look(ref copy,"gun");Scribe.saver.FinalizeSaving();
            copy=null;Scribe.loader.InitLoading(save);Scribe_Deep.Look(ref copy,"gun");Scribe.loader.FinalizeLoading();
            var copyMag=((ThingWithComps)copy).GetComp<CompPersonalMagazine>();
            Check(copyMag.Rounds==cap+1&&copyMag.SecondaryChambered&&copy.TryGetComp<Helodrace.ModernWar.ModularGraph.CompGraphModularWeapon>().SecondaryAmmo==slugAmmo,"The picked shell and the chambered slug survive saving: "+n+" "+copyMag.RoundsText);
            int s=itemShots.Count;PawnShot(shooter,target);var first=MixedShots(shooter,s);
            Check(first.Length==1&&first[0]==slug&&mag.FiredProjectile.defName==slug,"The slug fires first: "+n+" actual="+string.Join(",",first));
            s=itemShots.Count;PawnShot(shooter,target);var second=MixedShots(shooter,s);
            Check(second.Length>1&&second.All(p=>p==buck),"Buckshot follows from the tube: "+n+" actual="+string.Join(",",second));
            while(!mag.Empty)PawnShot(shooter,target);
            mag.StartSecondaryLoad();yield return ticks+2;
            Check(mag.Rounds==1&&mag.RoundsInMagazine==0&&mag.SecondaryChambered,"An empty gun takes a single slug: "+n+" "+mag.RoundsText);
            PawnShot(shooter,target);Check(mag.Empty,"Empty after it: "+n);
            PersonalReload.RequestReload(shooter,gun);yield return mag.HolderReloadSeconds.SecondsToTicks()+20;
            Check(mag.Rounds==cap,"A reload from empty fills the tube only: "+n+" "+mag.RoundsText);
            settings.personalReload=false;
            mag.StartSecondaryLoad();yield return ticks+2;s=itemShots.Count;PawnShot(shooter,target);PawnShot(shooter,target);
            var free=MixedShots(shooter,s);
            Check(free[0]==slug&&free.Length>1&&free.Skip(1).All(p=>p==buck),"Works for one shot with reloading turned off: "+n);
            settings.personalReload=true;
            if(GenCommandLine.TryGetCommandLineArg("hdKMixedAmmoShots",out _))
            {
                Find.Selector.ClearSelection();Find.Selector.Select(shooter);Find.CameraDriver.config.sizeRange.min=2f;Find.CameraDriver.SetRootPosAndSize(shooter.Position.ToVector3Shifted(),2.5f);
                yield return 60;mag.StartSecondaryLoad();
                for(int k=0;k<8;k++)
                {
                    for(int i=0;i<ticks/9;i++){shooter.Rotation=Rot4.East;yield return 1;}shooter.Rotation=Rot4.East;
                    UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,"secondary-"+n+"-"+k+".png"));yield return 1;
                }
                yield return ticks;
                UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,"secondary-"+n+"-loaded.png"));yield return 2;
                var bench=new Helodrace.ModernWar.ModularGraph.Dialog_GraphModularWeapon(g);
                bench.SelectSlot(Helodrace.ModernWar.ModularGraph.Dialog_GraphModularWeapon.SecondaryAmmoSlot);Find.WindowStack.Add(bench);
                for(int i=0;i<20;i++)yield return 1;
                Check(bench.VisibleSlots.Contains(Helodrace.ModernWar.ModularGraph.Dialog_GraphModularWeapon.SecondaryAmmoSlot)&&bench.CatalogTiles.Count>=9,"The modding window lists secondary shells: "+n);
                UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,"bench-"+n+".png"));
                for(int i=0;i<10;i++)yield return 1;
                Check(bench.ClickTile(bench.CatalogTiles[0])&&g.SecondaryAmmo==null&&bench.Undo()&&g.SecondaryAmmo==slugAmmo,"None clears the secondary shell and undo brings it back: "+n);
                bench.Close();yield return 1;
            }
        }
        shooter.drafter.Drafted=false;
        shooter.equipment.DestroyAllEquipment();shooter.equipment.AddEquipment(m4=(ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon")));m4Mag=m4.GetComp<CompPersonalMagazine>();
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
            // Feed strip: full, half fired, spent strip leaving, next strip arriving; and the ammunition item.
            var feeding=(Building_TurretGun)playMap.thingGrid.ThingsListAt(playMap.Center+new IntVec3(0,0,-8)).First(t=>t.def==hotchkiss);
            feeding.GetComp<CompRefuelable>().Refuel(240);
            foreach(int stack in new[]{24,200,500}){var item=ThingMaker.MakeThing(gras);item.stackCount=stack;GenSpawn.Spawn(item,playMap.Center+new IntVec3(stack==24?-1:stack==200?0:1,0,-10),playMap);}
            Find.CameraDriver.SetRootPosAndSize((playMap.Center+new IntVec3(0,0,-8)).ToVector3Shifted(),4f);
            for(int i=0;i<60;i++)yield return 1;
            foreach(var shot in new[]{("full",0,2),("half",12,8),("leaving",12,11),("arriving",0,14),("seated",0,40)})
            {
                for(int i=0;i<shot.Item2;i++){feeding.GetComp<CompRefuelable>().ConsumeFuel(1);feeding.GetComp<CompFeedStripTurret>().NotifyShotFired();}
                for(int i=0;i<shot.Item3;i++)yield return 1;
                UnityEngine.ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output,"strip-"+shot.Item1+".png"));
                yield return 1;
            }
            for(int i=0;i<20;i++)yield return 1;
        }
        settings.personalReload=wasReload;
        h.UnpatchAll("helodrace.tests.mixed-ammo");itemChecks=null;
        Finish();
    }
}
