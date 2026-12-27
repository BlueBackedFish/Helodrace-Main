using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Helodrace.Foundation;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.TargetDenialChecks;

// Actual 1.7 check: a worn target denial device blocks every player order that singles its wearer out, while automatic
// fire, ground fire and non-attack targeting keep working.
public sealed class Checks : GameComponent
{
    private static readonly List<string> Errors = new();
    private static IntVec3 mouse;
    private bool started, complete;
    private int remaining;
    private string output;
    private Map map;
    private IEnumerator<int> steps;

    public Checks(Game game) { }
    private void Write(string t) => File.AppendAllText(Path.Combine(output, "checks.txt"), t + "\n");
    private void Check(bool ok, string t) { if (!ok) throw new InvalidOperationException(t); Write("PASS: " + t); }

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdTargetDenial", out output)) return;
        started = true;
        try
        {
            map = Find.CurrentMap; Find.TickManager.Pause();
            DebugSettings.enableStoryteller = false; DebugSettings.enableRandomMentalStates = false;
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual RimWorld 1.7 target denial checks\n");
            var harmony = new Harmony("helodrace.tests.targetdenial");
            harmony.Patch(AccessTools.Method(typeof(Log), nameof(Log.Error), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(Checks), nameof(RecordError)));
            harmony.Patch(AccessTools.Method(typeof(UI), nameof(UI.MouseMapPosition)),
                prefix: new HarmonyMethod(typeof(Checks), nameof(MousePosition)));
            harmony.Patch(AccessTools.Method(typeof(UI), nameof(UI.MouseCell)),
                prefix: new HarmonyMethod(typeof(Checks), nameof(MouseCell)));
            steps = Run().GetEnumerator();
        }
        catch (Exception e) { Fail(e); }
    }

    public static void RecordError(string text) => Errors.Add(text);
    public static bool MousePosition(ref UnityEngine.Vector3 __result) { __result = mouse.ToVector3Shifted(); return false; }
    public static bool MouseCell(ref IntVec3 __result) { __result = mouse; return false; }

    public override void GameComponentUpdate()
    {
        if (complete || steps == null) return;
        Find.TickManager.Pause();
        try
        {
            if (remaining == 0)
            {
                if (!steps.MoveNext()) { complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0); return; }
                remaining = steps.Current;
            }
            int n = Math.Min(remaining, 200);
            for (int i = 0; i < n; i++) Find.TickManager.DoSingleTick();
            remaining -= n;
        }
        catch (Exception e) { Fail(e); }
    }

    private void Fail(Exception e) { complete = true; Write("FAIL: " + e); Log.Warning(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }

    private Pawn Shooter(IntVec3 cell)
    {
        Pawn pawn = null;
        for (int i = 0; i < 80 && (pawn == null || pawn.WorkTagIsDisabled(WorkTags.Violent)); i++)
            pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false));
        pawn.equipment.DestroyAllEquipment();
        pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Gun_BoltActionRifle")));
        GenSpawn.Spawn(pawn, cell, map);
        pawn.drafter.Drafted = true;
        return pawn;
    }

    private static LocalTargetInfo UnderMouse() => (LocalTargetInfo)AccessTools.Method(typeof(Targeter), "CurrentTargetUnderMouse")
        .Invoke(Find.Targeter, new object[] { false });

    private static LocalTargetInfo Pick(TargetingParameters parameters)
    {
        Find.Targeter.BeginTargeting(parameters, _ => { });
        LocalTargetInfo result = UnderMouse();
        Find.Targeter.StopTargeting();
        return result;
    }

    private static LocalTargetInfo Pick(ITargetingSource source)
    {
        Find.Targeter.BeginTargeting(source);
        LocalTargetInfo result = UnderMouse();
        Find.Targeter.StopTargeting();
        return result;
    }

    private static CompTargetDenial Wear(Pawn pawn)
    {
        var device = (Apparel)ThingMaker.MakeThing(ThingDef.Named("HD_Apparel_ACM_TargetDenial"));
        pawn.apparel.Wear(device, false);
        return device.GetComp<CompTargetDenial>();
    }

    private static void SwitchOff(CompTargetDenial comp, bool on = false) => AccessTools.Field(typeof(CompTargetDenial), "switchedOn").SetValue(comp, on);

    private List<FloatMenuOption> Menu(params Pawn[] pawns) =>
        FloatMenuMakerMap.GetOptions(pawns.ToList(), mouse.ToVector3Shifted(), out _);

    private static bool Attack(FloatMenuOption option, Pawn target) => option.Label.Contains(target.LabelShort)
        && (option.Label.StartsWith("FireAt".Translate(target.Label, target).ToString().Substring(0, 4))
            || option.Label.StartsWith("MeleeAttack".Translate(target.Label, target).ToString().Substring(0, 4)));

    private IEnumerable<int> Run()
    {
        (Type type, string method)[] patched =
        {
            (typeof(Targeter), "CurrentTargetUnderMouse"), (typeof(Targeter), "ProcessInputEvents"),
            (typeof(TargetingParameters), "CanTarget"), (typeof(TargetingParameters), "ForAttackAny"),
            (typeof(FloatMenuUtility), "GetRangedAttackAction"), (typeof(FloatMenuUtility), "GetMeleeAttackAction"),
            (typeof(Pawn_JobTracker), "TryTakeOrderedJob"), (typeof(Building_TurretGun), "OrderAttack")
        };
        foreach (var (type, method) in patched)
        {
            Patches info = Harmony.GetPatchInfo(AccessTools.Method(type, method));
            Check(info != null && info.Prefixes.Concat(info.Postfixes).Concat(info.Finalizers)
                .Any(p => p.PatchMethod.DeclaringType.Namespace == "Helodrace.Foundation"), "Patched: " + type.Name + "." + method);
        }

        IntVec3 origin = map.Center;
        foreach (Pawn other in map.mapPawns.AllPawnsSpawned.ToList()) other.Destroy();
        foreach (IntVec3 c in CellRect.CenteredOn(origin, 18).ClipInsideMap(map))
        {
            foreach (Thing t in c.GetThingList(map).ToList()) if (t.def.destroyable) t.Destroy();
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.fogGrid.Unfog(c); map.roofGrid.SetRoof(c, null);
        }
        Pawn shooter = Shooter(origin), second = Shooter(origin + new IntVec3(0, 0, 2));
        Faction hostile = Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: false);
        Pawn enemy = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Villager, hostile, canGeneratePawnRelations: false));
        enemy.equipment.DestroyAllEquipment();
        IntVec3 enemyCell = origin + new IntVec3(12, 0, 0);
        GenSpawn.Spawn(enemy, enemyCell, map);
        Job Hold() { Job j = JobMaker.MakeJob(JobDefOf.Wait_MaintainPosture); j.expiryInterval = 100000; return j; }
        enemy.jobs.StartJob(Hold(), JobCondition.InterruptForced);
        mouse = enemy.Position;
        Verb rifle = shooter.equipment.PrimaryEq.PrimaryVerb;
        Verb grenade = ((ThingWithComps)ThingMaker.MakeThing(ThingDef.Named("Weapon_GrenadeFrag"))).GetComp<CompEquippable>().PrimaryVerb;
        TargetingParameters callback() => new() { canTargetPawns = true, canTargetBuildings = false };
        Ability psycast = AbilityUtility.MakeAbility(DefDatabase<AbilityDef>.GetNamed("Stun"), shooter);

        // Without the device everything is available.
        Find.Selector.ClearSelection(); Find.Selector.Select(shooter, false, false);
        Check(Pick(rifle).Thing == enemy && Pick(psycast.verb).Thing == enemy && Pick(callback()).Thing == enemy
            && Pick(TargetingParameters.ForAttackAny()).Thing == enemy, "No device: rifle, psycast, callback and attack targeters pick the enemy");
        Check(FloatMenuUtility.GetRangedAttackAction(shooter, enemy, out _) != null
            && FloatMenuUtility.GetMeleeAttackAction(shooter, enemy, out _) != null, "No device: ranged and melee attack actions exist");
        List<FloatMenuOption> open = Menu(shooter);
        Check(open.Any(o => Attack(o, enemy) && !o.Disabled), "No device: right-click offers an attack");
        Action early = FloatMenuUtility.GetRangedAttackAction(second, enemy, out _);
        FloatMenuUtility.GetRangedAttackAction(shooter, enemy, out _)();
        Check(shooter.CurJobDef == JobDefOf.AttackStatic && shooter.CurJob.playerForced, "No device: the forced attack starts");
        shooter.jobs.jobQueue.EnqueueLast(ForcedMelee(enemy));

        // The device comes on: the order and the queued one are dropped, and automatic fire takes over.
        CompTargetDenial comp = Wear(enemy);
        Check(comp.Running && TargetDenial.IsProtected(enemy), "The device runs once worn");
        Check(!ApparelGraphicRecordGetter.TryGetGraphicApparel((Apparel)comp.parent, enemy.story.bodyType, false, out _), "The worn device draws nothing on the pawn");
        GenSpawn.Spawn(ThingMaker.MakeThing(comp.parent.def), enemyCell + new IntVec3(2, 0, 0), map);
        yield return 16;
        Check(shooter.CurJobDef != JobDefOf.AttackStatic && !shooter.jobs.jobQueue.Any(q => q.job.playerForced),
            "The forced attack and the queued melee order are released: now " + shooter.CurJobDef);
        bool automatic = false;
        for (int i = 0; i < 60 && !automatic; i++)
        {
            yield return 5;
            automatic = shooter.CurJobDef == JobDefOf.Wait_Combat && shooter.stances.curStance is Stance_Busy busy && busy.focusTarg.Thing == enemy;
        }
        Check(automatic, "The drafted shooter fires at the wearer by itself");

        // Player orders are blocked.
        mouse = enemy.Position;
        Check(!Pick(rifle).IsValid && !Pick(psycast.verb).IsValid && !Pick(callback()).IsValid && !Pick(TargetingParameters.ForAttackAny()).IsValid,
            "Device on: rifle, psycast, callback and attack targeters skip the wearer");
        // A real click: the message appears, the click is consumed and the targeter stays open.
        bool chosen = false;
        Find.Targeter.BeginTargeting(TargetingParameters.ForAttackAny(), _ => chosen = true);
        var click = new UnityEngine.Event { type = UnityEngine.EventType.MouseDown, button = 0 };
        UnityEngine.Event previous = UnityEngine.Event.current;
        UnityEngine.Event.current = click;
        try { Find.Targeter.ProcessInputEvents(); } finally { UnityEngine.Event.current = previous; }
        string blocked = "HD_TargetDenial_Blocked".Translate(enemy.LabelShort, enemy).ToString();
        var live = (System.Collections.IEnumerable)AccessTools.Field(typeof(Messages), "liveMessages").GetValue(null);
        Check(!chosen && Find.Targeter.IsTargeting && click.type == UnityEngine.EventType.Used
            && live.Cast<Message>().Any(m => m.text == blocked), "A click on the wearer is refused with a message: " + blocked);
        Find.Targeter.StopTargeting();
        var ground = callback(); ground.canTargetLocations = true;
        LocalTargetInfo cell = Pick(ground);
        Check(cell.IsValid && !cell.HasThing && cell.Cell == mouse, "Device on: targeters that accept the ground still pick the cell");
        grenade.caster = shooter;
        cell = Pick(grenade);
        Check(cell.IsValid && !cell.HasThing && cell.Cell == mouse, "Device on: a grenade can still be thrown at the wearer's cell");
        Check(FloatMenuUtility.GetRangedAttackAction(shooter, enemy, out string r1) == null && !r1.NullOrEmpty()
            && FloatMenuUtility.GetMeleeAttackAction(shooter, enemy, out string r2) == null && !r2.NullOrEmpty(), "Device on: attack actions give the reason: " + r1);
        List<FloatMenuOption> single = Menu(shooter), multi = Menu(shooter, second);
        Check(single.Any(o => Attack(o, enemy)) && single.Where(o => Attack(o, enemy)).All(o => o.Disabled), "Device on: the right-click attack is disabled: "
            + string.Join(" | ", single.Select(o => o.Label)));
        Check(multi.Any(o => o.Label.Contains(r1) && o.Disabled) && !multi.Any(o => Attack(o, enemy) && !o.Disabled), "Device on: the group attack is disabled: "
            + string.Join(" | ", multi.Select(o => o.Label)));
        early();
        Check(second.CurJobDef != JobDefOf.AttackStatic, "An attack option opened before the device came on is refused");
        Check(!shooter.jobs.TryTakeOrderedJob(psycast.GetJob(enemy, null)) && !shooter.jobs.TryTakeOrderedJob(ForcedMelee(enemy))
            && !shooter.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("HD_LaserDesignate"), enemy)),
            "Ordered psycast, melee and laser jobs are refused");
        Check(!TargetDenial.BlocksJob(shooter, JobMaker.MakeJob(JobDefOf.Goto, enemy)), "Other jobs with the wearer as target are not blocked");
        Check(!TargetDenial.Blocks(enemy, enemy), "The wearer can act on themself");

        // The broken picture of a refused attempt, from a click and from a right click, alone and over the ACM feed.
        Find.CameraDriver.SetRootPosAndSize(enemy.DrawPos, 14f);
        Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log));
        for (int i = 0; i < 30 || i < 600 && Glitching; i++) yield return 0;
        foreach (string name in new[] { "click", "feed" })
        {
            if (name == "feed") { AcmScreen.StartFeed(map); AcmScreen.JamAround(map, enemy, 7f); for (int i = 0; i < 5; i++) yield return 0; }
            Check(!Glitching, "Nothing plays before the attempt");
            UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(output, name + "-idle.png"));
            for (int i = 0; i < 3; i++) yield return 0;
            Click(name == "click" ? 0 : 1, () =>
            {
                if (name == "feed") { Menu(shooter, second); return; }
                Find.Targeter.BeginTargeting(TargetingParameters.ForAttackAny(), _ => { });
                Find.Targeter.ProcessInputEvents();
                Find.Targeter.StopTargeting();
            });
            Check(Glitching, "The picture breaks on the attempt: " + name);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (int at in new[] { 15, 90, 170 })
            {
                while (clock.ElapsedMilliseconds < at) yield return 0;
                UnityEngine.ScreenCapture.CaptureScreenshot(Path.Combine(output, name + "-" + at + ".png"));
                yield return 0;
            }
            while (clock.ElapsedMilliseconds < 700) yield return 0;
            Check(!Glitching, "The picture is whole again");
        }
        AcmScreen.StopAll();
        Menu(shooter);
        Check(!Glitching, "Asking for the menu without a click plays nothing");

        // Turrets.
        var turret = (Building_TurretGun)ThingMaker.MakeThing(ThingDef.Named("Turret_MiniTurret"), ThingDefOf.Steel);
        turret.SetFactionDirect(Faction.OfPlayer);
        GenSpawn.Spawn(turret, origin + new IntVec3(2, 0, -4), map);
        turret.OrderAttack(enemy);
        Check(!turret.ForcedTarget.IsValid, "A turret refuses the attack order");
        while (Find.TickManager.TicksGame % 15 != 0) yield return 1;
        AccessTools.Field(typeof(Building_Turret), "forcedTarget").SetValue(turret, (LocalTargetInfo)enemy);
        map.GetComponent<MapComponent_TargetDenial>().MapComponentTick();
        Check(!turret.ForcedTarget.IsValid, "A turret's earlier forced target is released");
        Check(turret.TryFindNewTarget().Thing == enemy, "The turret still acquires the wearer by itself");
        turret.Destroy();

        // The exemptions.
        SwitchOff(comp);
        Check(Pick(rifle).Thing == enemy, "Switched off: the wearer can be picked again");
        SwitchOff(comp, true);
        comp.Props.activeTicks = 20; comp.Props.rechargeTicks = 20;
        bool on = false, off = false;
        for (int i = 0; i < 40; i++) { yield return 1; if (comp.Running) on = true; else off = true; }
        comp.Props.activeTicks = comp.Props.rechargeTicks = 0;
        Check(on && off, "Duty cycle figures from XML switch the device on and off");
        HealthUtility.DamageUntilDowned(enemy, false);
        Check(enemy.Dead || !comp.Running, "The device stops when the wearer is downed or dead");

        // A player's own wearer.
        Wear(second);
        mouse = second.Position;
        Check(!Pick(TargetingParameters.ForAttackAny()).IsValid && !Pick(psycast.verb).IsValid, "A colonist wearer cannot be singled out for attacks or psycasts");
        Check(Pick(callback()).Thing == second && Menu(shooter).Count >= 0, "A colonist wearer can still be picked for non-attack commands");
        Check(second.GetGizmos().OfType<Command_Toggle>().Any(g => g.defaultLabel == "HD_TargetDenial_Toggle".Translate().ToString()),
            "A colonist wearer has the switch");

        mouse = origin + new IntVec3(-8, 0, 0);
        int before = map.mapPawns.AllPawnsSpawned.Count;
        AccessTools.Method(typeof(TargetDenialDebugActions), "SpawnEnemy").Invoke(null, null);
        Check(map.mapPawns.AllPawnsSpawned.Count == before + 1 && map.mapPawns.AllPawnsSpawned.Any(p => p.HostileTo(Faction.OfPlayer) && TargetDenial.IsProtected(p)),
            "The debug action spawns a hostile wearer");
        List<string> own = Errors.Where(e => e.Contains("TargetDenial") || e.Contains("Foundation")).ToList();
        Write("Errors logged in total: " + Errors.Count + (Errors.Count > 0 ? "; first: " + Errors[0].Split('\n')[0] : ""));
        Check(own.Count == 0, "No errors from the device: " + string.Join(" | ", own));
    }

    private static bool Glitching => (bool)AccessTools.Property(typeof(TargetDenialGlitch), "Running").GetValue(null);

    private static void Click(int button, Action action)
    {
        UnityEngine.Event previous = UnityEngine.Event.current;
        UnityEngine.Event.current = new UnityEngine.Event { type = UnityEngine.EventType.MouseDown, button = button };
        try { action(); } finally { UnityEngine.Event.current = previous; }
    }

    private static Job ForcedMelee(Pawn target) { Job job = JobMaker.MakeJob(JobDefOf.AttackMelee, target); job.playerForced = true; return job; }
}
