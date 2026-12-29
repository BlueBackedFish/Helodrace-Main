using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Helodrace;
using Helodrace.ModernWar;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace Helodrace.Tests.ModularGraph;

// Actual 1.7 check of the experimental graph modding: Defs and textures load, every rifle
// resolves its factory parts with two-parent links, swaps cascade and reposition, the gas
// model reacts, translations inject, the part list survives save/load, and the modding
// window draws (screenshots of the factory, mid-cycle and swapped states).
public sealed partial class Checks : GameComponent
{
    bool started, complete, load;
    int stage, remaining;
    string output;
    Thing saved;
    string savedRole;
    IEnumerator<int> steps;

    public Checks(Game game) { }

    void Write(string line) => File.AppendAllText(Path.Combine(output, "checks.txt"), line + "\n");
    void Check(bool ok, string message)
    {
        if (!ok && !GenCommandLine.TryGetCommandLineArg("hdModularGraphKeepGoing", out _)) throw new Exception(message);
        Write((ok ? "PASS: " : "FAIL: ") + message);
    }
    static T Def<T>(string name) where T : Verse.Def => DefDatabase<T>.GetNamed(name);
    static GraphWeaponPartDef Part(string name) => Def<GraphWeaponPartDef>(name);
    static bool HasHangul(string text) => text != null && text.Any(c => c >= '가' && c <= '힣');
    static float PartMinX(GraphPartNode node) => node.def.layers.Min(l => l.offset.x) + node.shift.X;
    static float PartMaxX(GraphPartNode node) => node.def.layers.Max(l => l.offset.x + l.size.x) + node.shift.X;

    public override void ExposeData()
    {
        Scribe_Values.Look(ref stage, "graphCheckStage");
        Scribe_References.Look(ref saved, "graphCheckRifle");
        Scribe_Values.Look(ref savedRole, "graphCheckRole");
    }

    public override void GameComponentTick()
    {
        if (started || Find.CurrentMap == null || !GenCommandLine.TryGetCommandLineArg("hdModularGraph", out output)) return;
        started = true;
        try
        {
            Find.TickManager.Pause();
            if (stage > 0) { steps = Resume().GetEnumerator(); return; }
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "checks.txt"), "Actual 1.7 experimental graph modding checks\n");
            steps = (GenCommandLine.TryGetCommandLineArg("hdModularGraphOnly", out string only) && only == "carry"
                ? CarryChecks(Find.CurrentMap, Find.CurrentMap.Center)
                : only == "support" ? SupportChecks(Find.CurrentMap, Find.CurrentMap.Center)
                : only == "belt" ? BeltGunChecks(Find.CurrentMap, Find.CurrentMap.Center) : Run()).GetEnumerator();
        }
        catch (Exception e) { Fail(e); }
    }

    public override void GameComponentUpdate()
    {
        if (complete || steps == null) return;
        try
        {
            if (remaining > 0) { remaining--; return; }
            if (!steps.MoveNext()) { complete = true; Write("COMPLETE"); Waylith.EngineApplication.Instance.Quit(0); return; }
            if (load) { steps = null; GameDataSaveLoader.LoadGame("ModularGraphChecks"); return; }
            remaining = steps.Current;
        }
        catch (Exception e) { Fail(e); }
    }

    void Fail(Exception e) { complete = true; Write("FAIL: " + e); Log.Error(e.ToString()); Waylith.EngineApplication.Instance.Quit(1); }

    // The weapon bench lists a colonist carrying a graph rifle, walks them to it and opens the graph window,
    // which closes again once the rifle leaves their hands.
    IEnumerable<int> BenchChecks(Map map, IntVec3 at)
    {
        const System.Reflection.BindingFlags Internal = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        Thing bench = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_GunSmithTable"), ThingDefOf.Steel), at, map, Rot4.North);
        var benchComp = bench.TryGetComp<CompModularWeaponWorkbench>();
        Check(benchComp.TryInstallPartsBox(ThingMaker.MakeThing(Def<ThingDef>("HD_ModularWeaponPartsBox"))), "A parts box goes into the weapon bench");
        var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false, mustBeCapableOfViolence: true,
            fixedBiologicalAge: 25, fixedChronologicalAge: 25);
        Pawn smith = PawnGenerator.GeneratePawn(request);
        smith.equipment.DestroyAllEquipment();
        smith.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon")));
        Thing rifle = smith.equipment.Primary;
        GenSpawn.Spawn(smith, bench.InteractionCell + new IntVec3(0, 0, -3), map);
        var owners = (List<Pawn>)typeof(CompModularWeaponWorkbench).GetMethod("AvailableWeaponOwners", Internal).Invoke(benchComp, null);
        Check(owners.Contains(smith), "The weapon bench lists the colonist carrying the graph rifle"
            + (owners.Contains(smith) ? "" : $" (at {smith.Position}, standable {smith.Position.Standable(map)}, {string.Join("/", smith.Position.GetThingList(map).Select(t => t.def.defName))}; spot {bench.InteractionCell} {string.Join("/", bench.InteractionCell.GetThingList(map).Select(t => t.def.defName))}; "
            + $"downed {smith.Downed}, moving {smith.health.capacities.CapableOf(PawnCapacityDefOf.Moving)}, hands {smith.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)}, weapon {smith.equipment.Primary?.def.defName}, forbidden {bench.IsForbidden(smith)}, "
            + $"reach {smith.CanReach(bench, PathEndMode.InteractionCell, Danger.Deadly)}/{smith.CanReach(bench, PathEndMode.InteractionCell, Danger.Some)}, reserve {smith.CanReserve(bench)}, hediffs {string.Join("/", smith.health.hediffSet.hediffs.Select(h => h.def.defName))})"));
        Command_Action benchCommand = benchComp.CompGetGizmosExtra().OfType<Command_Action>().First();
        Check(!benchCommand.Disabled, "The bench's modify-weapon command is available");
        Check((bool)typeof(CompModularWeaponWorkbench).GetMethod("QueueModificationJob", Internal).Invoke(benchComp, new object[] { smith }),
            "The bench queues the modification job for the graph rifle");
        Find.TickManager.CurTimeSpeed = TimeSpeed.Superfast;
        for (int frame = 0; frame < 900 && !Find.WindowStack.IsOpen<Dialog_GraphModularWeapon>(); frame++) yield return 0;
        Find.TickManager.Pause();
        Check(Find.WindowStack.IsOpen<Dialog_GraphModularWeapon>() && smith.Position == bench.InteractionCell,
            "The colonist walks to the bench and the graph modding window opens there");
        yield return 30;
        Shot("bench-window.png");
        smith.equipment.TryDropEquipment(smith.equipment.Primary, out ThingWithComps dropped, smith.Position);
        yield return 5;
        Check(!Find.WindowStack.IsOpen<Dialog_GraphModularWeapon>(), "The bench window closes once the rifle leaves the colonist's hands");
        dropped?.Destroy();
        smith.Destroy();
        bench.Destroy();
        yield return 2;
    }

    /// <summary>Part pictures hold one pixel per pixel drawn on a 1024 px map cell, not per canvas pixel (ArtSource/LegacyGraph/publish_textures.py).</summary>
    static bool AtGameScale(Texture2D texture, GraphPoint size)
    {
        const float scale = GraphWeaponWorldRenderer.CellsPerPixel * 1024f;
        return texture.width == Math.Max(1, (int)(size.x * scale + 0.5f)) && texture.height == Math.Max(1, (int)(size.y * scale + 0.5f));
    }

    IEnumerable<int> Run()
    {
        Map map = Find.CurrentMap;
        var parts = DefDatabase<GraphWeaponPartDef>.AllDefsListForReading;
        var frames = DefDatabase<GraphWeaponFrameDef>.AllDefsListForReading;
        Check(parts.Count >= 84 && frames.Count >= 9, $"Graph Defs load ({parts.Count} parts, {frames.Count} rifles)");
        Check(parts.All(p => !p.ConfigErrors().Any()) && frames.All(f => !f.ConfigErrors().Any()), "Graph Defs have no config errors " + string.Join(", ", parts.Where(p => p.ConfigErrors().Any()).Select(p => p.defName).Concat(frames.Where(f => f.ConfigErrors().Any()).Select(f => f.defName))));

        int layers = 0;
        foreach (GraphWeaponPartDef part in parts)
            foreach (GraphPartLayer layer in part.layers)
            {
                Texture2D texture = ContentFinder<Texture2D>.Get(layer.texPath, false);
                Check(texture != null, "Texture loads: " + layer.texPath);
                if (layer.sourceRect != null)
                {
                    if (layer.sourceRect.x < 0 || layer.sourceRect.y < 0
                        || layer.sourceRect.x + layer.sourceRect.w > texture.width
                        || layer.sourceRect.y + layer.sourceRect.h > texture.height)
                        Check(false, $"{layer.texPath} sourceRect ({layer.sourceRect.x},{layer.sourceRect.y},{layer.sourceRect.w},{layer.sourceRect.h}) exceeds {texture.width}x{texture.height}");
                }
                else if (!AtGameScale(texture, layer.size))
                    Check(false, $"{layer.texPath} is {texture.width}x{texture.height}, not the Def's {layer.size.x}x{layer.size.y} at the game's scale");
                layers++;
            }
        Write($"PASS: All {layers} part layers load at the game's scale of their Def size");
        foreach (int wait in ImageChecks(map)) yield return wait;

        foreach (GraphWeaponFrameDef frame in frames)
        {
            Thing rifle = ThingMaker.MakeThing(frame.weapon);
            var comp = rifle.TryGetComp<CompGraphModularWeapon>();
            Check(comp != null && comp.Parts.Count == frame.defaultParts.Count, frame.defName + " spawns with its factory parts");
            GraphWeaponAssembly assembly = comp.Assembly;
            Check(assembly.nodes.All(n => n.supported), frame.defName + " resolves every factory part");
            List<string> twoParents = assembly.nodes.Where(n => n.links.Count > 1).Select(n => n.def.slot).OrderBy(s => s).ToList();
            if (frame.defName == "HDG_Frame_AR15_M27IAR")
            {
                // Short-stroke piston: the piston hangs from the gas block and the quad rail floats on the barrel nut.
                Check(twoParents.SequenceEqual(new[] { "bolt_carrier" }),
                    frame.defName + " carries only the piston carrier on two parents; the piston and free-float rail hang from the gas block and barrel nut");
            }
            else if (frame.family == "AR15")
            {
                Check(twoParents.Except(new[] { "carry_handle", "handguard_lower" }).SequenceEqual(new[] { "bolt_carrier", "gas_tube", "handguard" }),
                    frame.defName + " carries the bolt carrier, gas tube and handguard on two parents" + (twoParents.Contains("carry_handle") ? " (and the carrying handle on both rail positions)" : ""));
            }
            else if (frame.defName == "HDG_Frame_M14_MK14EBR")
            {
                Check(twoParents.Contains("top_rail"), frame.defName + " carries the EBR cantilever top rail on two parents");
            }
            GraphWeaponPerformance stats = comp.Performance;
            if (stats.Blowback)
                Check(stats.CanFire && !stats.HasGas && stats.SelfLoading && stats.RoundsPerMinute == frame.roundsPerMinute && stats.factors.Count == 0,
                    $"{frame.defName} cycles by blowback at {stats.RoundsPerMinute:0} rpm without a gas system");
            else if (!stats.SelfLoading)
                Check(stats.CanFire && !stats.HasGas && stats.factors.Count == 0 && comp.Stats.BurstShots == 1,
                    $"{frame.defName} is worked by hand: no gas system, single shots");
            else
                Check(stats.CanFire && stats.HasGas && stats.GasState == GraphGasState.Nominal && stats.factors.Count == 0,
                    $"{frame.defName} fires with nominal gas {stats.GasBalance:0.00}, {stats.RoundsPerMinute:0} rpm, stoppage every {stats.RoundsPerStoppage:0}");
            Check(HasHangul(rifle.def.description), frame.defName + " is translated: " + rifle.LabelCap);
        }
        Check(Def<GraphWeaponFrameDef>("HDG_Frame_AR15_M16A2").defaultParts.First(p => p.slot == "trigger_group").burst == 3
              && Def<GraphWeaponFrameDef>("HDG_Frame_AR15_M16A3").defaultParts.First(p => p.slot == "trigger_group").burst == 0,
            "M16A2 bursts and M16A3 is automatic");
        Check(parts.All(p => HasHangul(p.label) && HasHangul(p.description)), "All part labels and descriptions are translated " + string.Join(", ", parts.Where(p => !HasHangul(p.label) || !HasHangul(p.description)).Select(p => p.defName)));

        // Swaps: a rifle barrel on the carbine moves the front sight and muzzle and drops the
        // carbine-length gas tube and handguard, which the rifle-length ones then replace.
        Thing m4 = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"));
        var m4Comp = m4.TryGetComp<CompGraphModularWeapon>();
        List<GraphWeaponPartDef> next = GraphWeaponAssembly.Install(m4Comp.Parts.ToList(), Part("HDG_AR15_Barrel_20A2"), out var dropped, out bool loose);
        Check(next != null && loose && dropped.Select(p => p.defName).OrderBy(n => n).SequenceEqual(new[] { "HDG_AR15_Barrel_145", "HDG_AR15_GasTube_Carbine", "HDG_AR15_Handguard_M4", "HDG_AR15_HandguardLower_M4" }),
            "Rifle barrel on the M4 upper fits loosely and drops the carbine gas tube and both handguard halves");
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_GasTube_Rifle"), out dropped, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Handguard_A2"), out dropped, out _);
        m4Comp.SetParts(next);
        GraphPartNode sight = m4Comp.Assembly.NodeFor(Part("HDG_AR15_FrontSightBlock"));
        GraphPartNode muzzle = m4Comp.Assembly.NodeFor(Part("HDG_AR15_Muzzle_A2"));
        Check(m4Comp.Assembly.nodes.All(n => n.supported) && Math.Abs(sight.shift.X - 327f) < 0.5f && Math.Abs(muzzle.shift.X - 349f) < 0.5f,
            $"Front sight and muzzle follow the long barrel (+{sight.shift.X}, +{muzzle.shift.X} px)");
        Check(m4Comp.Performance.factors.Count == 1 && m4Comp.Performance.CycleChance < Def<GraphWeaponFrameDef>("HDG_Frame_AR15_M4A1").baseReliability,
            "Loose barrel fit costs reliability: " + m4Comp.Performance.factors[0].label);

        // Removing the buffer tube drops the stock and the bolt carrier (one of its two parents).
        m4Comp.ResetToFactory();
        next = GraphWeaponAssembly.Remove(m4Comp.Parts.ToList(), Part("HDG_AR15_Buffer_Carbine"), out dropped);
        Check(dropped.Any(p => p.slot == "bolt_carrier") && dropped.Any(p => p.slot == "bolt") && dropped.Any(p => p.slot == "stock"),
            "Removing the buffer tube drops the stock, the two-parent bolt carrier and the bolt in it");
        m4Comp.SetParts(next);
        Check(!m4Comp.Performance.CanFire && m4Comp.Performance.missingSlots.Contains("bolt_carrier"), "Without a bolt carrier the rifle cannot fire");
        m4Comp.ResetToFactory();

        // Buffer and action spring: their own part between the buffer tube and the bolt carrier.
        GraphPartNode bcg = m4Comp.Assembly.InSlot("bolt_carrier");
        Check(bcg.links.Select(l => l.provider.def.slot).OrderBy(x => x).SequenceEqual(new[] { "buffer", "upper_receiver" }),
            "The bolt carrier rides on the upper receiver and the buffer");
        GraphWeaponPartDef carbineBuffer = Part("HDG_AR15_ActionBuffer_Carbine");
        Check(carbineBuffer.layers.Any(l => l.motion == GraphPartMotion.Spring) && carbineBuffer.layers.Any(l => l.motion == GraphPartMotion.BoltCarrier)
              && !Part("HDG_AR15_Carrier_M4A1").layers.Any(l => l.texPath.EndsWith("BoltBuffer")),
            "The buffer is cut out of the bolt image and moves with the carrier while its spring compresses");
        next = GraphWeaponAssembly.Remove(m4Comp.Parts.ToList(), carbineBuffer, out dropped);
        Check(dropped.Select(p => p.slot).OrderBy(x => x).SequenceEqual(new[] { "bolt", "bolt_carrier", "buffer" }), "Removing the buffer drops the bolt carrier and the bolt");
        Check(GraphWeaponAssembly.Install(m4Comp.Parts.ToList(), Part("HDG_AR15_ActionBuffer_Rifle"), out _, out _) == null,
            "A rifle buffer and spring do not fit a carbine buffer tube");
        Check(m4Comp.Performance.GasBalance > 1.2f && m4Comp.Performance.GasBalance < 1.3f, $"Buffer weight now comes from the buffer part (M4A1 balance {m4Comp.Performance.GasBalance:0.00})");

        // Rails: the carrying handle's base takes the whole receiver rail; without a top handguard rail an optic pushes it off.
        next = GraphWeaponAssembly.Install(m4Comp.Parts.ToList(), Part("HDG_AR15_Optic_EXPS3"), out dropped, out _);
        Check(next != null && dropped.Select(p => p.defName).SequenceEqual(new[] { "HDG_AR15_CarryHandle" }),
            "A holographic sight on the front rail displaces the carrying handle");
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Magnifier_G33"), out dropped, out _);
        Check(next != null && dropped.Count == 0, "The magnifier takes the rear rail behind the sight");
        Check(GraphWeaponAssembly.Install(m4Comp.Parts.ToList(), Part("HDG_AR15_Handguard_RIS2"), out _, out _) == null,
            "The free-floating rail needs a low-profile gas block, not the front sight block");

        // Ammunition: the tree-modding 5.56 cartridges, their bullets in combat and their report.
        GraphWeaponFrameDef m4Frame = m4Comp.Frame;
        var ar15Frames = DefDatabase<GraphWeaponFrameDef>.AllDefs.Where(f => f.family == "AR15").ToList();
        var m14Frames = DefDatabase<GraphWeaponFrameDef>.AllDefs.Where(f => f.family == "M14").ToList();
        Check(m4Frame.ammunition.Count >= 9 && m4Frame.defaultAmmo == Def<ThingDef>("HD_Ammunition_556M855_Ammo")
              && m4Frame.ammunition.All(o => ContentFinder<Texture2D>.Get(o.roundTexPath, false) != null)
              && ar15Frames.All(f => f.ammunition.Count == m4Frame.ammunition.Count),
            "Every AR-15 frame lists its cartridges with round images");
        Check(m14Frames.Count == 2 && m14Frames.All(f => f.ammunition.Count == 11
              && f.defaultAmmo == Def<ThingDef>("HD_ModularPart_Ammunition_762M80_Part")
              && f.ammunition.All(o => ContentFinder<Texture2D>.Get(o.roundTexPath, false) != null)),
            "Every M14 frame lists all eleven 7.62x51mm cartridges with round images and defaults to M80");
        // Only guns with a choice of cartridges draw the rounds in their magazine.
        bool ListsAmmo(GraphWeaponPartDef p) => frames.Any(f => f.family == p.family && !f.ammunition.NullOrEmpty());
        Check(DefDatabase<GraphWeaponPartDef>.AllDefs.Where(p => p.slot == "upper_receiver" || p.slot == "receiver").All(p => p.chamberRound != null)
              && DefDatabase<GraphWeaponPartDef>.AllDefs.Where(p => p.slot == "magazine" && ListsAmmo(p)).All(p => p.magazineRound != null),
            "Receivers know where a chambered round sits and magazines where their top round sits " + string.Join(", ", DefDatabase<GraphWeaponPartDef>.AllDefs.Where(p => (p.slot == "upper_receiver" || p.slot == "receiver") && p.chamberRound == null || p.slot == "magazine" && ListsAmmo(p) && p.magazineRound == null).Select(p => p.defName)));
        var m4Verb = (Verb_LaunchProjectile)m4.TryGetComp<CompEquippable>().PrimaryVerb;
        Check(m4Comp.Ammo == m4Frame.defaultAmmo && m4Verb.Projectile == Def<ThingDef>("HD_Bullet_556M855_Proj"),
            "A new M4A1 fires M855");
        Check(DefDatabase<GraphWeaponFrameDef>.GetNamed("HDG_Frame_AR15_M16A1").defaultAmmo == Def<ThingDef>("HD_Ammunition_556M193_Ammo")
              && ar15Frames.Where(f => f.defName != "HDG_Frame_AR15_M16A1" && f.defName != "HDG_Frame_AR15_M27IAR").All(f => f.defaultAmmo == Def<ThingDef>("HD_Ammunition_556M855_Ammo")),
            "The M16A1 is loaded with M193 and every later standard AR-15 with M855");
        GraphGunshotSettings ballShot = m4Comp.GunshotSettings;
        m4Comp.SetAmmo(Def<ThingDef>("HD_Ammunition_556MK262_Ammo"));
        GraphGunshotSettings heavyShot = m4Comp.GunshotSettings;
        Check(m4Verb.Projectile == Def<ThingDef>("HD_Bullet_556MK262_Proj")
              && heavyShot.MuzzleVelocity < ballShot.MuzzleVelocity - 50f && heavyShot.cartridge.bulletLengthMm > ballShot.cartridge.bulletLengthMm
              && heavyShot.Key != ballShot.Key,
            $"Loading Mk262 fires its bullet and slows the report's bullet ({ballShot.MuzzleVelocity:0} -> {heavyShot.MuzzleVelocity:0} m/s)");
        m4Comp.SetAmmo(Def<ThingDef>("HD_Ammunition_919M882_Ammo"));
        Check(m4Comp.Ammo == Def<ThingDef>("HD_Ammunition_556MK262_Ammo"), "A cartridge the frame does not list cannot be loaded");
        m4Comp.SetAmmo(m4Frame.defaultAmmo);

        // MK18: short barrel, suppressor stacked on the four-prong flash hider, gas from the barrel's own port.
        Thing mk18 = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_MK18_Weapon"));
        var mk18Comp = mk18.TryGetComp<CompGraphModularWeapon>();
        GraphPartNode can = mk18Comp.Assembly.NodeFor(Part("HDG_AR15_Suppressor_RC2"));
        GraphPartNode hider = mk18Comp.Assembly.NodeFor(Part("HDG_AR15_Muzzle_SF4F"));
        Check(can.supported && Math.Abs(can.shift.X) < 0.5f && Math.Abs(hider.shift.X) < 0.5f,
            $"The suppressor sits on the flash hider at the short barrel's muzzle (hider {hider.shift.X:0} px)");
        Check(mk18Comp.GunshotSettings.device.baffled && mk18Comp.Assembly.MuzzlePoint.Value.X > 2100f,
            "The MK18's report and flash come from the suppressor, the foremost muzzle part");
        var reversed = mk18Comp.Parts.ToList();
        reversed.Reverse();
        Check(GraphWeaponAssembly.Solve(reversed).MuzzleDevice?.baffled == true, "The muzzle device does not depend on part order");
        mk18Comp.SetParts(GraphWeaponAssembly.Remove(mk18Comp.Parts.ToList(), Part("HDG_AR15_Suppressor_RC2"), out _));
        Check(!mk18Comp.GunshotSettings.device.baffled && mk18Comp.GunshotSettings.barrelInches < 11f,
            "Without the suppressor the short barrel uses the flash hider");
        // The A4 parts: flat-top rifle upper, sentry gas block, rail system halves, launcher, scope, magazines.
        Thing a4rifle = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M16A2_Weapon"));
        var a4Comp = a4rifle.TryGetComp<CompGraphModularWeapon>();
        next = GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Upper_M16A4"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Handguard_M5RAS"), out dropped, out loose);
        Check(next != null && dropped.Any(p => p.defName == "HDG_AR15_HandguardLower_A2") && next.All(p => p.slot != "handguard_lower"),
            "A new upper handguard half takes its own lower half with it when the lower half does not fit");
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_HandguardLower_A2"), out _, out _);
        Check(next == null, "An A2 lower half does not fit a rail system upper half");
        next = GraphWeaponAssembly.Install(GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Upper_M16A4"), out _, out _),
            Part("HDG_AR15_Handguard_M5RAS"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_HandguardLower_M5RAS"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_GasBlock_SLRSentry"), out _, out _);
        a4Comp.SetParts(next);
        Check(next != null && !loose && a4Comp.Assembly.nodes.All(n => n.supported) && a4Comp.Performance.CanFire
              && a4Comp.Parts.Any(p => p.defName == "HDG_AR15_Upper_M16A4") && a4Comp.Parts.Any(p => p.defName == "HDG_AR15_HandguardLower_M5RAS"),
            "A flat-top upper, rail system halves and sentry gas block make a working rifle (no low-profile gas block needed for the rail system)");
        Check(GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_GasBlock_SLRSentry"), out _, out _) != null
              && GraphWeaponAssembly.Install(GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_FrontSightBlock"), out _, out _),
                  Part("HDG_AR15_Handguard_M5RAS"), out _, out _) != null,
            "The rail system closes over the front sight block as well");
        GraphPartNode sentry = a4Comp.Assembly.NodeFor(Part("HDG_AR15_GasBlock_SLRSentry"));
        Check(sentry != null && Math.Abs(sentry.shift.X) < 0.5f, "The sentry gas block sits where it is drawn on the rifle-length barrel");
        Check(GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Foregrip_TDVG"), out _, out _) != null,
            "A foregrip hangs from the lower half of the rail system");
        List<GraphWeaponPartDef> gripped = GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Foregrip_TDVG"), out _, out _);
        next = GraphWeaponAssembly.Install(gripped, Part("HDG_AR15_Underbarrel_M203"), out dropped, out _);
        Check(next != null && next.Any(p => p.slot == "underbarrel") && next.All(p => p.slot != "handguard_lower" && p != Part("HDG_AR15_Foregrip_TDVG"))
              && dropped.Any(p => p.slot == "handguard_lower") && dropped.Contains(Part("HDG_AR15_Foregrip_TDVG")),
            "The launcher takes the place of the lower half and the foregrip that hung from it");
        a4Comp.SetParts(GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Underbarrel_M203"), out _, out _));
        GraphPartNode launcher = a4Comp.Assembly.NodeFor(Part("HDG_AR15_Underbarrel_M203"));
        Check(launcher != null && launcher.supported && Math.Abs(launcher.shift.X) < 0.5f && Math.Abs(launcher.shift.Y) < 0.5f
              && GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Foregrip_TDVG"), out _, out _) == null,
            "The launcher hangs where the lower half sat, and no rail is left for a foregrip");
        Check(launcher != null && launcher.links.Any(l => l.provider.def.slot == "barrel" && l.socket.type == "ar15_ubgl_mount" && l.link.positions)
              && launcher.links.All(l => l.provider.def != Part("HDG_AR15_Foregrip_TDVG") && l.socket.type != "picatinny_handguard_bottom"),
            "The launcher is positioned by the barrel it clamps under, not by a rail");

        // Rails: parts clamp on by their screws and share a rail; their clamps and bodies keep clear of each other.
        bool RailsClear(GraphWeaponAssembly solved)
        {
            List<GraphPartNode> clamped = solved.Supported.Where(n => n.def.RailMounted).ToList();
            foreach (GraphPartNode x in clamped)
                foreach (GraphPartNode y in clamped)
                {
                    if (x == y || !x.CurrentTrackRange(out string xTrack, out int xStart, out int xEnd)
                        || !y.CurrentTrackRange(out string yTrack, out int yStart, out int yEnd)
                        || GraphWeaponAssembly.RailFace(xTrack) != GraphWeaponAssembly.RailFace(yTrack)) continue;
                    if (xTrack == yTrack && xStart <= yEnd && yStart <= xEnd) return false;
                    if (x.CurrentBodyRange(out float xFrom, out float xTo) && y.CurrentBodyRange(out float yFrom, out float yTo)
                        && xFrom < yTo - 0.5f && yFrom < xTo - 0.5f) return false;
                }
            return true;
        }
        string RailText(GraphWeaponAssembly solved) => string.Join(", ", solved.Supported.Where(n => n.def.RailMounted)
            .Select(n => n.CurrentTrackRange(out string track, out int start, out int end) ? $"{n.def.defName} {track} {start}..{end}" : n.def.defName));
        Part("HDG_AR15_Foregrip_TDVG").PositionLink.Footprint(24f, out int gripMin, out int gripMax);
        Part("HDG_AR15_Laser_ANPEQ15").PositionLink.Footprint(24f, out int peqMin, out int peqMax);
        Part("HDG_AR15_RailPanel_Bottom_6Rib").PositionLink.Footprint(24f, out int panelMin, out int panelMax);
        Check(gripMin == -2 && gripMax == 2 && Part("HDG_AR15_Foregrip_TDVG").PositionLink.ScrewSlots(24f).SequenceEqual(new[] { 0 })
              && peqMin == -1 && peqMax == 1 && panelMin == -8 && panelMax == 0
              && DefDatabase<GraphWeaponPartDef>.AllDefs.Where(d => d.RailMounted).All(d => d.SharesRail ? d.NodeKey == d.defName : d.NodeKey == d.slot)
              && new[] { "HDG_AR15_CarryHandle", "HDG_AR15_Optic_EXPS3", "HDG_AR15_Magnifier_G33", "HDG_AR15_ScopeMount_30Low", "HDG_AR15_OpticMount_TA51" }.All(n => Part(n).RailMounted && !Part(n).SharesRail),
            $"Rail clamps take the slots under their screws and bases (foregrip {gripMin}..{gripMax}, AN/PEQ-15 {peqMin}..{peqMax}, short panel {panelMin}..{panelMax}); parts on a rail's own slot are keyed by part, and optics, the magnifier and the carrying handle stay one to a rifle");
        var railComp = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_MK18_Weapon")).TryGetComp<CompGraphModularWeapon>();
        next = GraphWeaponAssembly.Install(railComp.Parts.ToList(), Part("HDG_AR15_Light_M600_Bottom"), railComp.PartSteps,
            out dropped, out _, out _, out Dictionary<string, int> railSteps);
        GraphWeaponAssembly railed = next == null ? null : GraphWeaponAssembly.Solve(next, railSteps);
        Check(next != null && dropped.Count == 0 && railed.NodeFor(Part("HDG_AR15_Foregrip_TDVG"))?.supported == true
              && railed.NodeFor(Part("HDG_AR15_Light_M600_Bottom"))?.supported == true && RailsClear(railed),
            "A weapon light clamps to the bottom rail ahead of the foregrip, both on one rail (" + (railed == null ? "" : RailText(railed)) + ")");
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_RailPanel_Bottom_6Rib"), railSteps, out dropped, out _, out _, out railSteps);
        railed = next == null ? null : GraphWeaponAssembly.Solve(next, railSteps);
        Check(next != null && dropped.Count == 0 && railed.OnRail("rail_handguard_bottom").Count == 3 && RailsClear(railed),
            "A short panel joins the foregrip and light on the bottom rail; they slide forward along it to make room (" + (railed == null ? "" : RailText(railed)) + ")");
        railComp.SetParts(next, railSteps);
        GraphPartNode railGrip = railComp.Assembly.InSlot("HDG_AR15_Foregrip_TDVG");
        GraphPartNode railLight = railComp.Assembly.InSlot("HDG_AR15_Light_M600_Bottom");
        Check(railComp.Assembly.OnRail("rail_handguard_bottom").Count == 3 && RailsClear(railComp.Assembly) && railGrip != null && railLight != null
              && railComp.Assembly.InSlot("rail_handguard_bottom") == null,
            "The rifle keeps all three on the rail where the solver put them (" + RailText(railComp.Assembly) + ")");
        GraphPartNode railPanel = railComp.Assembly.InSlot("HDG_AR15_RailPanel_Bottom_6Rib");
        Check(railGrip != null && !railComp.Assembly.CanMoveToStep(railGrip, railGrip.step + 1, out GraphPartNode railBlocker) && railBlocker == railLight
              && !railComp.Assembly.CanMoveToStep(railGrip, railGrip.step - 1, out railBlocker) && railBlocker == railPanel,
            "The foregrip cannot slide into the light's tail ahead of it, nor over the panel behind it");
        next = GraphWeaponAssembly.Install(railComp.Parts.ToList(), Part("HDG_AR15_RailPanel_Bottom_11Rib"), railComp.PartSteps,
            out dropped, out _, out _, out railSteps);
        railed = next == null ? null : GraphWeaponAssembly.Solve(next, railSteps);
        Check(next != null && railed.NodeFor(Part("HDG_AR15_RailPanel_Bottom_11Rib"))?.supported == true
              && dropped.Contains(Part("HDG_AR15_RailPanel_Bottom_6Rib")) && RailsClear(railed),
            "A full-length panel takes the rail, and what no longer fits comes off (" + (dropped == null ? "" : string.Join(", ", dropped.Select(p => p.defName))) + ")");
        next = GraphWeaponAssembly.Install(railComp.Parts.ToList(), Part("HDG_AR15_Light_M600"), railComp.PartSteps, out dropped, out _, out _, out railSteps);
        next = next == null ? null : GraphWeaponAssembly.Install(next, Part("HDG_AR15_RailPanel_Side_6Rib"), railSteps, out dropped, out _, out _, out railSteps);
        railed = next == null ? null : GraphWeaponAssembly.Solve(next, railSteps);
        Check(next != null && dropped.Count == 0 && railed.OnRail("rail_handguard_side").Count == 2 && railed.OnRail("rail_handguard_bottom").Count == 3 && RailsClear(railed),
            "A side light and a short side panel share the side rail as well (" + (railed == null ? "" : RailText(railed)) + ")");

        // A light, a laser or a panel is one device drawn for each rail: it moves between rails as the version drawn for the rail.
        List<List<GraphWeaponPartDef>> railGroups = DefDatabase<GraphWeaponPartDef>.AllDefs.Where(d => d.railVariantOf == null)
            .Select(d => d.RailGroup).Where(g => g.Count > 1).ToList();
        Check(railGroups.Count >= 4 && railGroups.All(g => g.Select(v => v.PositionLink.type).Distinct().Count() == g.Count && g.All(v => v.SharesRail))
              && Part("HDG_AR15_Laser_ANPEQ15").RailGroup.Select(v => v.PositionLink.type)
                  .SequenceEqual(new[] { "picatinny_handguard_top", "picatinny_handguard_side", "picatinny_handguard_bottom" })
              && Part("HDG_AR15_Light_M600").RailGroup.Count == 3 && Part("HDG_AR15_RailPanel_Side_11Rib").RailGroup.Count == 3
              && Part("HDG_AR15_RailPanel_Side_6Rib").RailGroup.Count == 3,
            "Lights, lasers and rail panels come in one version for each handguard rail: "
            + string.Join("; ", railGroups.Select(g => string.Join("/", g.Select(v => v.defName)))));
        var moveComp = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_MK18_Weapon")).TryGetComp<CompGraphModularWeapon>();
        moveComp.SetParts(GraphWeaponAssembly.Install(moveComp.Parts.ToList(), Part("HDG_AR15_Light_M600"), moveComp.PartSteps,
            out _, out _, out _, out Dictionary<string, int> moveSteps), moveSteps);
        List<GraphRailOption> lightRails = moveComp.RailOptions("HDG_AR15_Light_M600");
        Check(lightRails.Select(o => o.Track).SequenceEqual(new[] { "hg_top", "hg_side", "hg_bottom" })
              && lightRails.Select(o => o.def.defName).SequenceEqual(new[] { "HDG_AR15_Light_M600_Top", "HDG_AR15_Light_M600", "HDG_AR15_Light_M600_Bottom" }),
            "The side light offers all three handguard rails, top first: " + string.Join(", ", lightRails.Select(o => o.Track + " " + o.def.defName)));
        Check(moveComp.TryMoveToRail("HDG_AR15_Light_M600", lightRails[2]) && !moveComp.Parts.Contains(Part("HDG_AR15_Light_M600"))
              && moveComp.Assembly.InSlot("HDG_AR15_Light_M600_Bottom")?.PositionLink.socket.railTrack == "hg_bottom"
              && moveComp.Assembly.InSlot("HDG_AR15_Foregrip_TDVG") != null && RailsClear(moveComp.Assembly),
            "Moved to the bottom rail it becomes the light hung under it, beside the foregrip (" + RailText(moveComp.Assembly) + ")");
        GraphRailOption topLight = RailOn(moveComp, "HDG_AR15_Light_M600_Bottom", "hg_top");
        GraphPartNode peqNow = moveComp.Assembly.InSlot("HDG_AR15_Laser_ANPEQ15");
        int lightStep = -1;
        if (topLight != null)
        {
            topLight.state.StepBounds(out int lightMin, out int lightMax);
            for (int s = lightMin; s <= lightMax && lightStep < 0; s++)
                if (moveComp.PlanRailMove("HDG_AR15_Light_M600_Bottom", topLight, s, out _, out _) && s != Part("HDG_AR15_Light_M600_Top").PositionLink.defaultStep) lightStep = s;
        }
        Check(topLight != null && lightStep >= 0 && moveComp.TryMoveToRail("HDG_AR15_Light_M600_Bottom", topLight, lightStep)
              && moveComp.Assembly.InSlot("HDG_AR15_Light_M600_Top")?.step == lightStep
              && moveComp.PartSteps.TryGetValue("HDG_AR15_Light_M600_Top", out int keptStep) && keptStep == lightStep
              && !moveComp.PartSteps.Keys.Any(k => GraphWeaponPartDef.StepOwner(k) == "HDG_AR15_Light_M600_Bottom") && RailsClear(moveComp.Assembly),
            "Dropped on the top rail at a chosen slot, it clamps there and remembers the slot under its top version (step " + lightStep + ", " + RailText(moveComp.Assembly) + ")");
        Check(peqNow == null || moveComp.RailOptions("HDG_AR15_Laser_ANPEQ15").All(o => o.def != Part("HDG_AR15_Laser_ANPEQ15_Bottom") || !moveComp.Parts.Contains(o.def)),
            "A version already fitted elsewhere is not offered again");
        GraphRailMap moveMap = GraphRailMap.Build(moveComp.Assembly);
        GraphRailTrack mapReceiver = moveMap.tracks.FirstOrDefault(t => t.track == "receiver_top");
        GraphRailTrack mapHgTop = moveMap.tracks.FirstOrDefault(t => t.track == "hg_top");
        Check(moveMap.faces.SequenceEqual(new[] { "top", "side", "bottom" }) && mapReceiver != null && mapHgTop != null
              && mapReceiver.ToX <= mapHgTop.FromX + 0.5f && moveMap.TracksOn("top").Count() == 2
              && moveComp.Assembly.Supported.Where(n => n.def.RailMounted).All(n => moveMap.MountOf(n) != null)
              && moveMap.mounts.All(m => m.fromX < m.toX && m.track.face == GraphWeaponAssembly.RailFace(m.track.track)),
            "The rail map lays the rails out by face along the rifle, the receiver rail behind the handguard's top rail, with every clamped part on it: "
            + string.Join(", ", moveMap.mounts.Select(m => m.node.def.defName + " " + m.track.track + " " + m.start + ".." + m.end)));
        var ebrComp = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M14_Weapon")).TryGetComp<CompGraphModularWeapon>();
        List<GraphWeaponPartDef> ebrParts = ebrComp.Parts.ToList();
        Dictionary<string, int> ebrSteps = new Dictionary<string, int>(ebrComp.PartSteps);
        foreach (string ebrPart in new[] { "HDG_M14_Chassis_EBR", "HDG_M14_EBR_TopRail", "HDG_M14_OpticMount_RM33", "HDG_M14_Optic_RMR" })
            if (ebrParts != null && !ebrParts.Contains(Part(ebrPart)))
                ebrParts = GraphWeaponAssembly.Install(ebrParts, Part(ebrPart), ebrSteps, out _, out _, out _, out ebrSteps);
        if (ebrParts != null) ebrComp.SetParts(ebrParts, ebrSteps);
        Check(ebrParts != null && ebrComp.Assembly.InSlot("optic_mount") != null
              && ebrComp.RailOptions("optic_mount").Select(o => o.Track).SequenceEqual(new[] { "receiver_top", "hg_top" })
              && ebrComp.TryMoveToRail("optic_mount", RailOn(ebrComp, "optic_mount", "hg_top"))
              && ebrComp.Assembly.InSlot("optic_mount")?.PositionLink.socket.railTrack == "hg_top"
              && ebrComp.Assembly.InSlot("optic")?.def == Part("HDG_M14_Optic_RMR") && RailsClear(ebrComp.Assembly),
            "The M14's low reflex mount clamps onto the chassis's top handguard rail too, its sight riding along (" + RailText(ebrComp.Assembly) + ")");
        // The EBR chassis's top rail runs its whole length; the cantilever top rail clamps onto its rear and sits in the receiver.
        GraphPartNode ebrTopRail = ebrComp.Assembly.InSlot("top_rail");
        GraphRailTrack ebrHgTop = GraphRailMap.Build(ebrComp.Assembly).tracks.FirstOrDefault(t => t.track == "hg_top");
        bool topRailClamped = ebrTopRail != null && ebrTopRail.CurrentTrackRange(out string topRailTrack, out int topRailStart, out _)
            && topRailTrack == "hg_top" && topRailStart <= ebrHgTop?.first + 1;
        Check(ebrHgTop != null && ebrHgTop.last - ebrHgTop.first + 1 == 28 && topRailClamped && !ebrTopRail.IsAdjustable
              && ebrTopRail.links.Any(l => l.socket.type == "m14_stripper_clip") && Math.Abs(ebrTopRail.shift.X) < 0.5f && Math.Abs(ebrTopRail.shift.Y) < 0.5f
              && RailsClear(ebrComp.Assembly),
            "The EBR chassis's top rail runs 28 slots, and the cantilever rail clamps fixed onto its rear while seated in the receiver ("
            + RailText(ebrComp.Assembly) + $", shift {ebrTopRail?.shift}, rail {ebrHgTop?.first}..{ebrHgTop?.last})");
        List<GraphWeaponPartDef> bareRail = GraphWeaponAssembly.Remove(ebrComp.Parts.ToList(), Part("HDG_M14_EBR_TopRail"), out List<GraphWeaponPartDef> bareDropped, ebrComp.PartSteps);
        bareRail = GraphWeaponAssembly.Install(bareRail.Where(p => p.slot != "optic" && p.slot != "optic_mount").ToList(), Part("HDG_AR15_Optic_EXPS3"),
            out List<GraphWeaponPartDef> bareOut, out _);
        GraphWeaponAssembly bareSolved = bareRail == null ? null : GraphWeaponAssembly.Solve(bareRail);
        GraphPartNode bareSight = bareSolved?.InSlot("optic");
        Check(bareSight != null && bareSight.CurrentTrackRange(out string bareTrack, out int bareStart, out _) && bareTrack == "hg_top" && RailsClear(bareSolved),
            "Without the cantilever rail, a sight clamps onto the chassis's own top rail ("
            + (bareSolved == null ? "none" : RailText(bareSolved)) + ")");

        // Optics clamp onto the receiver rail, or ahead onto the top handguard rail when the carrying handle fills the receiver.
        var topComp = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M16A4_Weapon")).TryGetComp<CompGraphModularWeapon>();
        next = GraphWeaponAssembly.Install(topComp.Parts.ToList(), Part("HDG_AR15_Optic_EXPS3"), topComp.PartSteps,
            out dropped, out _, out _, out Dictionary<string, int> topSteps);
        GraphWeaponAssembly topped = next == null ? null : GraphWeaponAssembly.Solve(next, topSteps);
        GraphPartNode topSight = topped?.InSlot("optic");
        Check(next != null && dropped.Count == 0 && topped.InSlot("carry_handle") != null && topSight?.PositionLink.socket.railTrack == "hg_top"
              && topSight.railIndex == 1 && topSteps.ContainsKey(GraphWeaponPartDef.RailChoiceKey("optic")) && RailsClear(topped),
            "With the carrying handle on the receiver, the holographic sight clamps onto the top handguard rail (" + (topped == null ? "" : RailText(topped)) + ")");
        next = next == null ? null : GraphWeaponAssembly.Install(next, Part("HDG_AR15_Magnifier_G33"), topSteps, out dropped, out _, out _, out topSteps);
        topped = next == null ? null : GraphWeaponAssembly.Solve(next, topSteps);
        GraphPartNode topMagnifier = topped?.InSlot("magnifier");
        topSight = topped?.InSlot("optic");
        Check(next != null && dropped.Count == 0 && topMagnifier?.PositionLink.socket.railTrack == "hg_top" && topMagnifier.Center.X < topSight.Center.X
              && GraphWeaponAssembly.MagnifierBehindSight(topped.Supported) && RailsClear(topped),
            "The magnifier joins it on the handguard, behind the sight it looks through (" + (topped == null ? "" : RailText(topped)) + ")");
        topComp.SetParts(next, topSteps);
        Check(topComp.Assembly.InSlot("optic")?.railIndex == 1 && topComp.Assembly.InSlot("magnifier")?.railIndex == 1
              && topComp.Assembly.InSlot("carry_handle") != null && topComp.RoleScores.optic == GraphOpticClass.DotMagnifier,
            "The rifle keeps both on the handguard rail as saved, and its setup reads a magnified dot sight (" + topComp.RoleScores.optic + ")");
        GraphRailOption RailOn(CompGraphModularWeapon owner, string key, string track) => owner.RailOptions(key).FirstOrDefault(o => o.Track == track);
        Check(topComp.RailOptions("optic").Count == 2 && !topComp.TryMoveToRail("optic", RailOn(topComp, "optic", "receiver_top"))
              && topComp.Assembly.InSlot("optic").railIndex == 1,
            "The sight cannot move back onto the receiver while the carrying handle fills it");
        topComp.SetParts(GraphWeaponAssembly.Remove(topComp.Parts.ToList(), Part("HDG_AR15_CarryHandle"), out dropped, topComp.PartSteps));
        Check(dropped.Count == 1 && topComp.Assembly.InSlot("optic")?.railIndex == 1,
            "Taking the carrying handle off leaves the sight where it was on the handguard");
        Check(topComp.TryMoveToRail("optic", RailOn(topComp, "optic", "receiver_top")) && topComp.Assembly.InSlot("optic")?.PositionLink.socket.railTrack == "receiver_top"
              && !topComp.PartSteps.ContainsKey(GraphWeaponPartDef.RailChoiceKey("optic")) && RailsClear(topComp.Assembly),
            "Moved to the receiver rail, it clamps there with nothing left to remember (" + RailText(topComp.Assembly) + ")");
        Check(topComp.TryMoveToRail("optic", RailOn(topComp, "optic", "hg_top")) && topComp.Assembly.InSlot("optic")?.railIndex == 1,
            "and it moves back onto the handguard rail");
        next = GraphWeaponAssembly.Install(topComp.Parts.ToList(), Part("HDG_AR15_ScopeMount_30Low"), topComp.PartSteps, out _, out _, out _, out topSteps);
        next = next == null ? null : GraphWeaponAssembly.Install(next, Part("HDG_AR15_Optic_Vudu"), topSteps, out dropped, out _, out _, out topSteps);
        topped = next == null ? null : GraphWeaponAssembly.Solve(next, topSteps);
        Check(next != null && dropped.Contains(Part("HDG_AR15_Optic_EXPS3")) && topped.InSlot("optic")?.def == Part("HDG_AR15_Optic_Vudu")
              && topped.InSlot("optic_mount")?.PositionLink.socket.railTrack == "receiver_top",
            "A rifle takes one sight: the variable scope replaces the holographic sight, and its rings clamp to the receiver only");
        Check(GraphWeaponAssembly.Install(topComp.Parts.ToList(), Part("HDG_AR15_Magnifier_G33"), topComp.PartSteps, out _, out _, out _, out _) != null
              && Part("HDG_AR15_Magnifier_G33").PositionLink.Accepts("picatinny_handguard_top", out bool topLoose) && !topLoose,
            "The magnifier fits either top rail without a loose fit");

        // Free-floating handguards end behind the muzzle, or behind a suppressor's tip when one runs out through them.
        Check(DefDatabase<GraphWeaponFrameDef>.AllDefs.All(f => GraphWeaponAssembly.Solve(f.defaultParts).MuzzleConflict() == null),
            "No rifle as built reaches past its muzzle with a free-floating handguard");
        List<GraphWeaponPartDef> banshee = railComp.Parts.ToList();
        foreach (string name in new[] { "HDG_AR15_Upper_9mm", "HDG_AR15_Barrel_9mm_8", "HDG_AR15_Handguard_EML7" })
            banshee = banshee == null ? null : GraphWeaponAssembly.Install(banshee, Part(name), out _, out _);
        GraphWeaponAssembly bansheeBuilt = banshee == null ? null : GraphWeaponAssembly.Solve(banshee);
        Check(bansheeBuilt != null && bansheeBuilt.NodeFor(Part("HDG_AR15_Handguard_EML7"))?.supported == true && bansheeBuilt.MuzzleConflict() == null,
            "The 7-inch tube fits the 8-inch 9mm barrel");
        GraphConflictResult pastMuzzle = null;
        List<GraphWeaponPartDef> shortBare = banshee == null ? null : GraphWeaponAssembly.Install(banshee, Part("HDG_AR15_Barrel_9mm_5"), null,
            out _, out _, out pastMuzzle, out _);
        Check(banshee != null && shortBare == null && pastMuzzle?.reasonKey == "HDG_Conflict_PastMuzzle" && pastMuzzle.DescribeFor(Part("HDG_AR15_Barrel_9mm_5")).Length > 0,
            "A bare 5-inch barrel stops short of the 7-inch tube: " + pastMuzzle?.DescribeFor(Part("HDG_AR15_Barrel_9mm_5")));
        List<GraphWeaponPartDef> canned = banshee;
        foreach (string name in new[] { "HDG_AR15_Muzzle_9mm_3Lug", "HDG_AR15_Suppressor_9mm", "HDG_AR15_Barrel_9mm_5" })
            canned = canned == null ? null : GraphWeaponAssembly.Install(canned, Part(name), out _, out _);
        GraphWeaponAssembly cannedBuilt = canned == null ? null : GraphWeaponAssembly.Solve(canned);
        Check(cannedBuilt != null && cannedBuilt.NodeFor(Part("HDG_AR15_Handguard_EML7"))?.supported == true
              && cannedBuilt.NodeFor(Part("HDG_AR15_Suppressor_9mm"))?.supported == true && cannedBuilt.MuzzleConflict() == null,
            "With the suppressor running out past the tube, the 5-inch barrel takes the 7-inch handguard");
        List<GraphWeaponPartDef> uncannedDrops = new List<GraphWeaponPartDef>();
        List<GraphWeaponPartDef> uncanned = canned == null ? null : GraphWeaponAssembly.Remove(canned, Part("HDG_AR15_Suppressor_9mm"), out uncannedDrops);
        Check(uncanned != null && !uncanned.Contains(Part("HDG_AR15_Handguard_EML7")) && uncannedDrops.Contains(Part("HDG_AR15_Handguard_EML7"))
              && GraphWeaponAssembly.Solve(uncanned).MuzzleConflict() == null,
            "Taking the suppressor off the 5-inch barrel takes the 7-inch tube with it");
        List<GraphWeaponPartDef> shortTube = uncanned == null ? null : GraphWeaponAssembly.Install(uncanned, Part("HDG_AR15_Handguard_EML4"), out _, out _);
        Check(shortTube != null && GraphWeaponAssembly.Solve(shortTube).MuzzleConflict() == null,
            "The 4.25-inch tube fits the bare 5-inch barrel");

        // Setup: how the support hand holds each build and what the build is for.
        CompGraphModularWeapon Rifle(string frame) => ThingMaker.MakeThing(Def<GraphWeaponFrameDef>(frame).weapon).TryGetComp<CompGraphModularWeapon>();
        bool Fit(CompGraphModularWeapon rifle, string name)
        {
            List<GraphWeaponPartDef> fitted = GraphWeaponAssembly.Install(rifle.Parts.ToList(), Part(name), rifle.PartSteps,
                out _, out _, out _, out Dictionary<string, int> fittedSteps);
            if (fitted == null) return false;
            rifle.SetParts(fitted, fittedSteps);
            return rifle.Assembly.NodeFor(Part(name))?.supported == true;
        }
        bool Drop(CompGraphModularWeapon rifle, string name)
        {
            if (!rifle.Parts.Contains(Part(name))) return false;
            rifle.SetParts(GraphWeaponAssembly.Remove(rifle.Parts.ToList(), Part(name), out _, rifle.PartSteps));
            return !rifle.Parts.Contains(Part(name));
        }
        bool SlideToEnd(CompGraphModularWeapon rifle, string name, bool forward)
        {
            GraphPartNode node = rifle.Assembly.InSlot(name);
            if (node == null) return false;
            node.StepBounds(out int min, out int max);
            for (int target = forward ? max : min; forward ? target >= node.step : target <= node.step; target += forward ? -1 : 1)
                if (rifle.TrySetPartStep(name, target, out _)) return true;
            return false;
        }
        string Setup(CompGraphModularWeapon rifle)
        {
            GraphGripResult g = rifle.Grip;
            GraphRoleResult r = rifle.RoleScores;
            return $"{g.style?.defName}{(g.stationaryStyle != null ? "/" + g.stationaryStyle.defName : "")}"
                + $"{(g.bareRail ? " bare" : "")}{(g.thumbSwitch != null ? " thumb " + g.thumbSwitch.defName : "")} room {g.handRoom:0}"
                + $" hand {(g.supportHand.HasValue ? $"{g.supportHand.Value.X:0},{g.supportHand.Value.Y:0}" : "-")}"
                + $"; {rifle.Role?.defName} [" + string.Join(", ", r.scores.Select(kv => $"{kv.Key.defName} {kv.Value:0.00}")) + "]"
                + " candidates " + string.Join("/", r.candidates.Select(c => c.defName));
        }
        GraphGripStyleDef GripStyle(string name) => Def<GraphGripStyleDef>(name);
        GraphWeaponRoleDef RoleDef(string name) => Def<GraphWeaponRoleDef>(name);
        foreach (GraphWeaponFrameDef frame in DefDatabase<GraphWeaponFrameDef>.AllDefs)
            Write("  setup " + frame.defName + ": " + Setup(Rifle(frame.defName)));
        Check(DefDatabase<GraphGripStyleDef>.AllDefs.Count() == 9 && DefDatabase<GraphWeaponRoleDef>.AllDefs.Count() == 4
              && DefDatabase<GraphGripStyleDef>.AllDefs.All(d => !d.ConfigErrors().Any()) && DefDatabase<GraphWeaponRoleDef>.AllDefs.All(d => !d.ConfigErrors().Any())
              && DefDatabase<GraphWeaponPartDef>.AllDefs.Where(d => d.slot == "handguard" && d.family == "AR15").All(d => d.supportHand != null),
            "Nine grip styles and four roles load cleanly, and every AR-15 handguard says where the hand can sit");

        var setupM4 = Rifle("HDG_Frame_AR15_M4A1");
        Check(setupM4.Grip.style == GripStyle("HDG_Grip_Underhand") && !setupM4.Grip.bareRail && setupM4.Role == RoleDef("HDG_Role_Carbine"),
            "The M4A1 is a carbine held under its handguard: " + Setup(setupM4));
        var setupA4 = Rifle("HDG_Frame_AR15_M16A4");
        Check(setupA4.Grip.style == GripStyle("HDG_Grip_Underhand") && setupA4.Grip.bareRail,
            "The M16A4 is held under its bare rails, teeth and all: " + Setup(setupA4));
        var setupMk18 = Rifle("HDG_Frame_AR15_MK18");
        Check(setupMk18.Grip.style == GripStyle("HDG_Grip_Vertical") && setupMk18.Grip.heldPart == Part("HDG_AR15_Foregrip_TDVG")
              && setupMk18.Grip.supportHand.HasValue && setupMk18.Grip.stationaryStyle == null,
            "The MK18 is held by its vertical grip: " + Setup(setupMk18));
        Check(setupMk18.Role == RoleDef("HDG_Role_Carbine") || setupMk18.Role == RoleDef("HDG_Role_CloseQuarters"),
            "The MK18 is a carbine or a close-quarters build: " + Setup(setupMk18));

        // The vertical grip at the front of the rail with a panel behind it becomes a stop.
        var stopRifle = Rifle("HDG_Frame_AR15_MK18");
        // The panel goes on first and slides forward; the grip then clamps on ahead of it.
        bool setupSlid = Drop(stopRifle, "HDG_AR15_Foregrip_TDVG") && Fit(stopRifle, "HDG_AR15_RailPanel_Bottom_6Rib")
            && stopRifle.TrySetPartStep("HDG_AR15_RailPanel_Bottom_6Rib", 4, out _) && Fit(stopRifle, "HDG_AR15_Foregrip_TDVG");
        stopRifle.TrySetPartStep("HDG_AR15_Foregrip_TDVG", 7, out _);
        Check(setupSlid && stopRifle.Grip.style == GripStyle("HDG_Grip_ForwardVertical") && stopRifle.Grip.heldPart == Part("HDG_AR15_Foregrip_TDVG"),
            "A vertical grip slid to the front with a panel behind it is used as a stop: " + Setup(stopRifle) + " (" + RailText(stopRifle.Assembly) + ")");
        // The same rifle with the grip read as other setupKinds of grip part, for parts not drawn yet.
        GraphGripKind tdvgKind = Part("HDG_AR15_Foregrip_TDVG").gripKind;
        var setupKinds = new Dictionary<GraphGripKind, GraphGripResult>();
        foreach (GraphGripKind kind in new[] { GraphGripKind.Handstop, GraphGripKind.Angled, GraphGripKind.Bipod })
        {
            Part("HDG_AR15_Foregrip_TDVG").gripKind = kind;
            setupKinds[kind] = GraphWeaponSetup.EvaluateGrip(stopRifle.Assembly);
        }
        Part("HDG_AR15_Foregrip_TDVG").gripKind = tdvgKind;
        Check(setupKinds[GraphGripKind.Handstop].style == GripStyle("HDG_Grip_Handstop") && setupKinds[GraphGripKind.Angled].style == GripStyle("HDG_Grip_Angled")
              && setupKinds[GraphGripKind.Bipod].stationaryStyle == GripStyle("HDG_Grip_Bipod") && setupKinds[GraphGripKind.Bipod].style != GripStyle("HDG_Grip_Bipod")
              && setupKinds[GraphGripKind.Bipod].stationaryHand.HasValue,
            "A handstop, an angled grip and a bipod each give their own hold; the bipod hold only when set down ("
            + string.Join(", ", setupKinds.Select(kv => kv.Key + " " + kv.Value.style?.defName + "/" + kv.Value.stationaryStyle?.defName)) + ")");

        // No grip, panels at the front of the rails: a C-clamp; a light under the thumb adds the switch.
        var setupClamp = Rifle("HDG_Frame_AR15_MK18");
        bool clampBuilt = Drop(setupClamp, "HDG_AR15_Foregrip_TDVG");
        Check(clampBuilt && setupClamp.Grip.style == GripStyle("HDG_Grip_Underhand") && setupClamp.Grip.bareRail,
            "Without its grip the MK18 is held under bare rails: " + Setup(setupClamp));
        clampBuilt = Fit(setupClamp, "HDG_AR15_RailPanel_Bottom_6Rib") && Fit(setupClamp, "HDG_AR15_RailPanel_Side_6Rib")
            && SlideToEnd(setupClamp, "HDG_AR15_RailPanel_Bottom_6Rib", true) && SlideToEnd(setupClamp, "HDG_AR15_RailPanel_Side_6Rib", true);
        Check(clampBuilt && setupClamp.Grip.style == GripStyle("HDG_Grip_CClamp") && setupClamp.Grip.thumbSwitch == null,
            "Panels over the front of the rails make a C-clamp, with or without a light: " + Setup(setupClamp) + " (" + RailText(setupClamp.Assembly) + ")");
        Check(Fit(setupClamp, "HDG_AR15_Light_M600_Top") && SlideToEnd(setupClamp, "HDG_AR15_Light_M600_Top", true)
              && setupClamp.Grip.style == GripStyle("HDG_Grip_CClamp") && setupClamp.Grip.thumbSwitch == Part("HDG_AR15_Light_M600_Top"),
            "A light at the front of the top rail falls under the C-clamp thumb: " + Setup(setupClamp));

        // Short builds: no room on the handguard.
        var setupShort = Rifle("HDG_Frame_AR15_MK18");
        bool shortBuilt = new[] { "HDG_AR15_Upper_9mm", "HDG_AR15_Barrel_9mm_5", "HDG_AR15_Handguard_EML4" }.All(name => Fit(setupShort, name));
        Check(shortBuilt && setupShort.Grip.style == GripStyle("HDG_Grip_Magwell") && setupShort.Grip.heldPart?.slot == "lower_receiver",
            "A 5-inch 9mm build with the short tube is held by the magazine well: " + Setup(setupShort));
        GraphWeaponPartDef shortLower = setupShort.Assembly.Supported.First(n => n.def.slot == "lower_receiver").def;
        GraphPoint setupMagwell = shortLower.magwellGrip;
        shortLower.magwellGrip = null;
        GraphGripResult noWell = GraphWeaponSetup.EvaluateGrip(setupShort.Assembly);
        shortLower.magwellGrip = setupMagwell;
        Check(noWell.style == GripStyle("HDG_Grip_Magazine") && noWell.heldPart?.slot == "magazine",
            "Without a magazine well to cup, the hand holds the magazine: " + noWell.style?.defName);

        // Roles.
        var setupA2 = Rifle("HDG_Frame_AR15_M16A2");
        Check(setupA2.RoleScores.candidates.Count >= 2 && setupA2.RoleScores.candidates.Contains(RoleDef("HDG_Role_Carbine")),
            "The M16A2 sits between roles, so the player may choose: " + Setup(setupA2));
        Check(!setupA2.SetRoleChoice(RoleDef("HDG_Role_CloseQuarters")) && setupA2.SetRoleChoice(RoleDef("HDG_Role_Carbine")) && setupA2.Role == RoleDef("HDG_Role_Carbine"),
            "Only a candidate role can be picked, and the pick holds: " + setupA2.Role?.defName);
        Check(Fit(setupA2, "HDG_AR15_Upper_M16A4") && Fit(setupA2, "HDG_AR15_OpticMount_TA51") && Fit(setupA2, "HDG_AR15_Optic_TA11")
              && setupA2.Role == RoleDef("HDG_Role_Marksman") && setupA2.RoleChoice == null,
            "A scope makes the rifle a marksman build and drops the carbine pick it no longer offers: " + Setup(setupA2));
        var setupHeavy = Rifle("HDG_Frame_AR15_M4A1");
        Check(Fit(setupHeavy, "HDG_AR15_Magazine_Surefire60") && setupHeavy.Role == RoleDef("HDG_Role_SquadSupport"),
            "Sixty rounds on automatic make a squad support build: " + Setup(setupHeavy));

        // Grip stats: the hold counts like a part in the stat converter.
        ModularWeaponConvertedStats Held(CompGraphModularWeapon rifle, string style, string stationary = null, bool thumb = false)
            => GraphWeaponStats.Evaluate(rifle.Frame, rifle.Assembly, rifle.Ammo, rifle.Performance, new GraphGripResult
            {
                style = GripStyle(style), stationaryStyle = stationary == null ? null : GripStyle(stationary),
                thumbSwitch = thumb ? Part("HDG_AR15_Light_M600_Top") : null,
            }, stationary != null).Converted;
        var holds = new[] { "HDG_Grip_Magazine", "HDG_Grip_Magwell", "HDG_Grip_Underhand", "HDG_Grip_Vertical", "HDG_Grip_ForwardVertical" }
            .ToDictionary(name => name, name => Held(setupMk18, name));
        ModularWeaponConvertedStats bipodHeld = Held(setupMk18, "HDG_Grip_Underhand", "HDG_Grip_Bipod");
        string HoldText(ModularWeaponConvertedStats s) => $"stability {s.AimStability:0.000} recoil {s.RecoilControl:0.000} speed {s.AimSpeed:0.000}";
        Check(holds["HDG_Grip_Magazine"].AimStability < holds["HDG_Grip_Magwell"].AimStability
              && holds["HDG_Grip_Magwell"].AimStability < holds["HDG_Grip_Underhand"].AimStability
              && holds["HDG_Grip_Underhand"].AimStability < holds["HDG_Grip_Vertical"].AimStability
              && holds["HDG_Grip_Vertical"].AimStability <= holds["HDG_Grip_ForwardVertical"].AimStability
              && holds["HDG_Grip_ForwardVertical"].AimStability < bipodHeld.AimStability
              && holds["HDG_Grip_ForwardVertical"].RecoilControl > holds["HDG_Grip_Underhand"].RecoilControl
              && holds["HDG_Grip_Magazine"].RecoilControl < holds["HDG_Grip_Underhand"].RecoilControl
              && holds["HDG_Grip_Magwell"].AimSpeed > holds["HDG_Grip_Underhand"].AimSpeed,
            "Holds steady the rifle in order: magazine < magwell < underhand < VFG <= forward-grip C-clamp < bipod ("
            + string.Join("; ", holds.Select(kv => GripStyle(kv.Key).label + " " + HoldText(kv.Value))) + "; bipod " + HoldText(bipodHeld) + ")");
        Check(Held(setupMk18, "HDG_Grip_CClamp", thumb: true).AimSpeed > Held(setupMk18, "HDG_Grip_CClamp").AimSpeed,
            "A thumb on the light switch quickens a C-clamp");
        GraphWeaponPartDef tdvg = Part("HDG_AR15_Foregrip_TDVG");
        Check(tdvg.internalStats.aimStability == 0f && tdvg.internalStats.aimSpeed == 0f && tdvg.internalStats.muzzleRise == 0f
              && Math.Abs(setupMk18.Stats.Converted.AimStability - holds["HDG_Grip_Vertical"].AimStability) < 0.0001f,
            "The vertical grip's handling comes from the VFG hold, not twice from the part");
        GraphWeaponPartDef wellLower = setupShort.Assembly.Supported.First(n => n.def.slot == "lower_receiver").def;
        GraphPoint wellPoint = wellLower.magwellGrip;
        wellLower.magwellGrip = null;
        GraphWeaponPerformance magHeld = GraphWeaponPerformance.Evaluate(setupShort.Frame, setupShort.Assembly, setupShort.GasSetting);
        wellLower.magwellGrip = wellPoint;
        GraphWeaponPerformance wellHeld = GraphWeaponPerformance.Evaluate(setupShort.Frame, setupShort.Assembly, setupShort.GasSetting);
        string magLabel = GripStyle("HDG_Grip_Magazine").LabelCap;
        GraphReliabilityFactor magFactor = magHeld.factors.FirstOrDefault(f => f.label.Contains(magLabel));
        Check(magFactor != null && magFactor.multiplier < 1f && !wellHeld.factors.Any(f => f.label.Contains(magLabel)),
            $"Holding the magazine makes stoppages likelier (x{magFactor?.multiplier:0.000}; cycle chance {magHeld.CycleChance:0.0000} against {wellHeld.CycleChance:0.0000}; "
            + string.Join(", ", magHeld.factors.Select(f => f.label + " x" + f.multiplier.ToString("0.000"))) + ")");

        // The role's fire mode drives the inherited sharpshooter mode.
        var shooterRequest = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25);
        Pawn modeShooter = PawnGenerator.GeneratePawn(shooterRequest);
        modeShooter.equipment.DestroyAllEquipment();
        GenSpawn.Spawn(modeShooter, map.Center + new IntVec3(8, 0, 8), map);
        modeShooter.drafter.Drafted = true;
        GeneDef sharpGene = DefDatabase<GeneDef>.GetNamedSilentFail("HD_Gene_Sharpshooter");
        (ThingWithComps gun, CompSharpshooterWeapon mode, CompGraphModularWeapon graph, Verb verb) Arm(string weapon, params string[] fit)
        {
            modeShooter.equipment.DestroyAllEquipment();
            var gun = (ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>(weapon));
            modeShooter.equipment.AddEquipment(gun);
            var graph = gun.TryGetComp<CompGraphModularWeapon>();
            foreach (string name in fit) Check(Fit(graph, name), "Fits " + name + " on " + weapon);
            var mode = gun.TryGetComp<CompSharpshooterWeapon>();
            if (!mode.CanUseSharpshooterMode && sharpGene != null && modeShooter.genes != null && !modeShooter.genes.HasActiveGene(sharpGene))
                modeShooter.genes.AddGene(sharpGene, true);
            return (gun, mode, graph, modeShooter.equipment.PrimaryEq.PrimaryVerb);
        }
        GraphFireModeDef FireModeDef(string name) => Def<GraphFireModeDef>(name);
        var tap = Arm("HD_Gun_MK18_Weapon");
        int offBurst = tap.verb.BurstShotCount, offInterval = tap.verb.TicksBetweenBurstShots;
        Check(tap.mode.Source == tap.graph && tap.mode.AltVerb == null && tap.mode.HasAlternateMode && tap.mode.CanUseSharpshooterMode
              && tap.gun.TryGetComp<CompEquippable>().AllVerbs.Count(v => !v.IsMeleeAttack && !(v is Verb_ShootModularUnderbarrel)) == 1,
            "A graph rifle's sharpshooter mode comes from its role, on its one firing verb");
        Check(tap.mode.TrySetMode(true) && tap.mode.CurrentModeLabel == FireModeDef("HDG_FireMode_DoubleTap").LabelCap.ToString()
              && tap.verb.BurstShotCount == 2 && tap.verb.TicksBetweenBurstShots == Math.Max(1, (int)Math.Round(offInterval * 0.8)),
            $"The carbine's mode is a double tap: {tap.verb.BurstShotCount} shots every {tap.verb.TicksBetweenBurstShots} ticks (off: {offBurst} every {offInterval}); label {tap.mode.CurrentModeLabel}");
        float WarmupRatio((ThingWithComps gun, CompSharpshooterWeapon mode, CompGraphModularWeapon graph, Verb verb) w, StatDef stat)
        {
            float on = w.gun.GetStatValue(stat);
            w.mode.TrySetMode(false);
            float off = w.gun.GetStatValue(stat);
            w.mode.TrySetMode(true);
            return on / off;
        }
        // Rebuilt for close quarters while the mode stays on: the label and the profile follow the role.
        bool shortened = new[] { "HDG_AR15_Upper_9mm", "HDG_AR15_Barrel_9mm_5", "HDG_AR15_Handguard_EML4" }.All(name => Fit(tap.graph, name));
        float pointWarmup = WarmupRatio(tap, StatDefOf.RangedWeapon_WarmupMultiplier), pointRange = WarmupRatio(tap, StatDefOf.RangedWeapon_RangeMultiplier);
        Check(shortened && tap.mode.altModeActive && tap.graph.Role == RoleDef("HDG_Role_CloseQuarters")
              && tap.mode.CurrentModeLabel == FireModeDef("HDG_FireMode_PointShooting").LabelCap.ToString()
              && Math.Abs(pointWarmup - 0.45f) < 0.01f && Math.Abs(pointRange - 0.7f) < 0.01f,
            $"Rebuilt short, the same rifle point-shoots: aiming x{pointWarmup:0.00}, range x{pointRange:0.00}; label {tap.mode.CurrentModeLabel}");

        var dmr = Arm("HD_Gun_M16A2_Weapon", "HDG_AR15_Upper_M16A4", "HDG_AR15_OpticMount_TA51", "HDG_AR15_Optic_TA11");
        dmr.mode.TrySetMode(true);
        bool waiting = !dmr.mode.ReadyToFire;
        for (int i = 0; i < 125; i++) Find.TickManager.DoSingleTick();
        float dmrRange = WarmupRatio(dmr, StatDefOf.RangedWeapon_RangeMultiplier);
        for (int i = 0; i < 400 && !dmr.mode.ReadyToFire; i++) Find.TickManager.DoSingleTick();
        float dmrCooldown = WarmupRatio(dmr, StatDefOf.RangedWeapon_Cooldown);
        for (int i = 0; i < 125; i++) Find.TickManager.DoSingleTick();
        Check(dmr.graph.Role == RoleDef("HDG_Role_Marksman") && waiting && dmr.mode.ReadyToFire && dmr.verb.BurstShotCount == 1
              && Math.Abs(dmrRange - 1.15f) < 0.01f && Math.Abs(dmrCooldown - 1.3f) < 0.01f
              && Math.Abs(dmr.mode.AccuracyMultiplier - 1.25f) < 0.001f && dmr.mode.DefensiveAI,
            $"A scoped rifle fires aimed single shots after settling for two seconds: range x{dmrRange:0.00}, recovery x{dmrCooldown:0.00}, hit chance x{dmr.mode.AccuracyMultiplier:0.00}");

        var saw = Arm("HD_Gun_MK18_Weapon", "HDG_AR15_Magazine_Surefire60");
        if (saw.graph.Role != RoleDef("HDG_Role_SquadSupport")) saw.graph.SetRoleChoice(RoleDef("HDG_Role_SquadSupport"));
        int sawBase = saw.graph.Stats.BurstShots;
        saw.mode.TrySetMode(true);
        Check(saw.graph.Role == RoleDef("HDG_Role_SquadSupport") && saw.mode.ReadyToFire && saw.verb.BurstShotCount == Math.Max(5, (int)Math.Round(sawBase * 1.6))
              && Math.Abs(saw.mode.AccuracyMultiplier - 0.7f) < 0.001f && saw.mode.PreparationTicks == 0,
            $"Sixty rounds fire suppressive bursts of {saw.verb.BurstShotCount} (trigger group {sawBase}) at once, less accurately (x{saw.mode.AccuracyMultiplier:0.00})");
        // The same rifle with its grip read as a bipod: the bursts wait for it to be set down, and stay on target.
        tdvg.gripKind = GraphGripKind.Bipod;
        saw.graph.SetParts(saw.graph.Parts.ToList(), saw.graph.PartSteps.ToDictionary(kv => kv.Key, kv => kv.Value));
        if (saw.graph.Role != RoleDef("HDG_Role_SquadSupport")) saw.graph.SetRoleChoice(RoleDef("HDG_Role_SquadSupport"));
        saw.mode.TrySetMode(false);
        saw.mode.TrySetMode(true);
        bool settling = !saw.mode.ReadyToFire && saw.graph.ActiveGrip == saw.graph.Grip.style;
        for (int i = 0; i < 65; i++) Find.TickManager.DoSingleTick();
        bool braced = saw.mode.ReadyToFire && saw.graph.Braced && saw.graph.ActiveGrip == GripStyle("HDG_Grip_Bipod")
                      && saw.graph.ActiveSupportHand == saw.graph.Grip.stationaryHand && saw.graph.ActiveSupportHand.HasValue;
        float bracedAccuracy = saw.mode.AccuracyMultiplier;
        tdvg.gripKind = GraphGripKind.Vertical;
        saw.graph.SetParts(saw.graph.Parts.ToList(), saw.graph.PartSteps.ToDictionary(kv => kv.Key, kv => kv.Value));
        Check(settling && braced && saw.mode.PreparationTicks == 0 && bracedAccuracy > 0.9f,
            $"With a bipod the bursts wait a second for it to be set down, then the bipod hold keeps them on target (hit chance x{bracedAccuracy:0.00})");
        saw.mode.TrySetMode(false);
        modeShooter.Destroy();
        railComp.SetParts(GraphWeaponAssembly.Remove(railComp.Parts.ToList(), Part("HDG_AR15_RailPanel_Bottom_6Rib"), out _, railComp.PartSteps));
        railGrip = railComp.Assembly.InSlot("HDG_AR15_Foregrip_TDVG");
        int gripStep = railGrip?.step ?? 0;
        Check(railGrip != null && railComp.TrySetPartStep(railGrip.Key, gripStep - 1, out _) && railComp.Assembly.InSlot("HDG_AR15_Foregrip_TDVG").step == gripStep - 1
              && railComp.PartSteps.ContainsKey("HDG_AR15_Foregrip_TDVG"),
            "With the panel off the foregrip slides one rail slot back, and the rifle keeps its place by the part's name");
        CompModularUnderbarrelLauncher chamber = ModularUnderbarrelLauncherUtility.Installed(a4rifle);
        Check(chamber != null && chamber.Props.allowedAmmoDefs.Count > 0 && !chamber.Loaded
              && a4rifle.TryGetComp<CompEquippable>().AllVerbs.Any(v => v is Verb_ShootModularUnderbarrel),
            "The installed launcher uses the tree-modding launcher chamber, ammunition choice and fire command");
        a4Comp.SetParts(GraphWeaponAssembly.Remove(a4Comp.Parts.ToList(), Part("HDG_AR15_Underbarrel_M203"), out _));
        Check(ModularUnderbarrelLauncherUtility.Installed(a4rifle) == null, "Without the launcher part there is no launcher chamber");
        next = GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Magazine_PMAG30"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Magazine_EPM30"), out _, out _);
        Check(next != null && next.Any(p => p.slot == "magazine" && p.capacity == 30 && p.defName == "HDG_AR15_Magazine_EPM30"), "The polymer and enhanced performance magazines swap in the same slot");
        next = GraphWeaponAssembly.Install(GraphWeaponAssembly.Install(mk18Comp.Parts.ToList(), Part("HDG_AR15_ScopeMount_30Low"), out _, out _),
            Part("HDG_AR15_Optic_Vudu"), out dropped, out _);
        Check(next != null && next.Any(p => p.defName == "HDG_AR15_Optic_Vudu") && next.All(p => p.defName != "HDG_AR15_Optic_EXPS3" && p.defName != "HDG_AR15_Magnifier_G33"),
            "The scope takes both rail positions from the holographic sight and the magnifier");
        ScopeChecks();
        next = GraphWeaponAssembly.Install(GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_CarryHandle"), out _, out _),
            Part("HDG_AR15_Optic_TA11"), out dropped, out _);
        GraphWeaponAssembly handleRifle = next == null ? null : GraphWeaponAssembly.Solve(next);
        GraphPartNode ta11 = handleRifle?.NodeFor(Part("HDG_AR15_Optic_TA11"));
        Check(next != null && dropped.Count == 0 && next.Any(p => p.defName == "HDG_AR15_CarryHandle") && ta11 != null && ta11.supported
              && ta11.shift.Y < 0f && ta11.links.Any(l => l.provider.def.defName == "HDG_AR15_CarryHandle"),
            "The TA11 scope sits on top of the carrying handle without removing it");
        Check(GraphWeaponAssembly.Install(mk18Comp.Parts.ToList(), Part("HDG_AR15_Optic_TA11"), out _, out _) == null,
            "The TA11 scope needs a TA51 mount or a carrying handle to sit on");
        next = GraphWeaponAssembly.Install(mk18Comp.Parts.ToList(), Part("HDG_AR15_OpticMount_TA51"), out dropped, out _);
        GraphWeaponAssembly ta51Built = next == null ? null : GraphWeaponAssembly.Solve(next);
        Check(next != null && dropped.Count == 0 && ta51Built.InSlot("optic_mount")?.PositionLink.socket.railTrack == "receiver_top"
              && ta51Built.InSlot("optic")?.PositionLink.socket.railTrack == "hg_top" && ta51Built.InSlot("magnifier")?.PositionLink.socket.railTrack == "hg_top",
            "The TA51 mount takes the receiver rail; the holographic sight and magnifier move ahead onto the handguard rail");
        Check(GraphWeaponAssembly.Install(GraphWeaponAssembly.Remove(mk18Comp.Parts.ToList(), Part("HDG_AR15_Optic_EXPS3"), out dropped),
                  Part("HDG_AR15_Magnifier_G33"), null, out _, out _, out GraphConflictResult blind, out _) == null
              && dropped.Contains(Part("HDG_AR15_Magnifier_G33")) && blind?.reasonKey == "HDG_Conflict_MagnifierNoSight",
            "A magnifier comes off with the sight it looked through and cannot go on alone: " + blind?.DescribeFor(Part("HDG_AR15_Magnifier_G33")));
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Optic_TA11"), out _, out _);
        Check(next != null && next.Any(p => p.defName == "HDG_AR15_Optic_TA11") && next.Any(p => p.defName == "HDG_AR15_OpticMount_TA51"),
            "The TA11 scope rides on the TA51 mount");
        // The suppressor locks onto the four-prong hider only; the M4 barrel fits a rifle upper without a loose fit, the reverse does.
        Check(GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Suppressor_RC2"), out _, out _) == null,
            "The suppressor does not fit the A2 flash hider");
        next = GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), Part("HDG_AR15_Barrel_145"), out _, out loose);
        Check(next != null && !loose, "An M4 barrel fits a rifle upper receiver without a loose fit");
        foreach (string slot in new[] { "bolt_carrier", "bolt", "charging_handle" })
            Check(m4Comp.Assembly.InSlot(slot) != null && m4Comp.Assembly.InSlot(slot).def.layers.All(l => l.motion != GraphPartMotion.None),
                "The " + slot + " is a part of its own that moves when the rifle cycles");
        Check(Part("HDG_AR15_Buffer_Rifle").layers.Max(l => l.layer) < Part("HDG_AR15_Lower_M16A2").layers.Min(l => l.layer)
              && Part("HDG_AR15_Buffer_Carbine").layers.Min(l => l.layer) > Part("HDG_AR15_Lower_M4A1").layers.Max(l => l.layer),
            "The rifle buffer tube is drawn behind the lower receiver and the carbine tube in front of it");
        Check(Math.Abs(GraphWeaponAnimator.HammerDrawAngle(0f) + 90f) < 0.001f && Math.Abs(GraphWeaponAnimator.HammerDrawAngle(38f)) < 0.001f
              && GraphWeaponAnimator.HammerDrawAngle(19f) < 0f && GraphWeaponAnimator.HammerDrawAngle(19f) > -90f,
            "The hammer image is the decocked one: a cocked hammer is turned 90 degrees counterclockwise and falls onto the drawn position");
        // Firing: the carrier is blown back fast and the hammer is pushed back by it, turning with the carrier's travel.
        float recoilPeak = 0f;
        for (float t = 0f; t <= 1f; t += 0.01f) recoilPeak = Math.Max(recoilPeak, GraphWeaponAnimator.CarrierAt(t));
        bool hammerFollows = true, hammerNeverLeads = true;
        float lastFall = GraphWeaponAnimator.HammerFall(0.07f);
        for (float t = 0.08f; t <= 0.4f; t += 0.01f)
        {
            float fall = GraphWeaponAnimator.HammerFall(t);
            hammerFollows &= fall <= lastFall + 0.001f;
            // The hammer is never cocked further than the carrier has travelled: it is pushed, not pulled.
            hammerNeverLeads &= 1f - fall / GraphWeaponAnimator.HammerFallen <= Math.Min(1f, Math.Max(0f, (GraphWeaponAnimator.RearStroke(t) - 0.05f) / 0.4f)) + 0.001f;
            lastFall = fall;
        }
        Check(recoilPeak > 0.99f && GraphWeaponAnimator.CarrierAt(GraphWeaponAnimator.BufferBottom) > 0.999f
              && GraphWeaponAnimator.HammerFall(0.05f) > 30f && GraphWeaponAnimator.HammerFall(0.3f) < 0.001f && hammerFollows && hammerNeverLeads,
            "The gas blows the carrier back into the buffer, and the hammer falls first and is then pushed back with the carrier's travel");
        // Direct-impingement order: gas delay, unlock, rearward stroke slowing into the buffer, ejection on the way back,
        // a rest against the buffer, a spring-driven return, and the bolt turned shut in the last millimetres.
        bool rearSlows = true, rearMonotonic = true, returnMonotonic = true;
        float lastRear = 0f, lastStep = float.MaxValue;
        for (float t = GraphWeaponAnimator.UnlockEnd + 0.01f; t <= GraphWeaponAnimator.BufferBottom; t += 0.01f)
        {
            float travel = GraphWeaponAnimator.CarrierAt(t), step = travel - lastRear;
            rearMonotonic &= travel >= lastRear - 1e-5f;
            if (lastRear > 0f) rearSlows &= step <= lastStep + 1e-4f;
            lastStep = step;
            lastRear = travel;
        }
        float lastReturn = 1f;
        for (float t = GraphWeaponAnimator.ReturnStart; t <= 1f; t += 0.01f)
        {
            float travel = GraphWeaponAnimator.CarrierAt(t);
            returnMonotonic &= travel <= lastReturn + 1e-5f;
            lastReturn = travel;
        }
        Check(GraphWeaponAnimator.CarrierAt(GraphWeaponAnimator.GasDelay) < 1e-4f
              && Math.Abs(GraphWeaponAnimator.CarrierAt(GraphWeaponAnimator.UnlockEnd) - GraphWeaponAnimator.UnlockTravel) < 1e-4f
              && rearMonotonic && rearSlows && returnMonotonic
              && GraphWeaponAnimator.CarrierAt((GraphWeaponAnimator.BufferBottom + GraphWeaponAnimator.ReturnStart) * 0.5f) > 0.999f
              && Math.Abs(GraphWeaponAnimator.CarrierAt(GraphWeaponAnimator.ChamberAt) - GraphWeaponAnimator.UnlockTravel) < 1e-4f
              && GraphWeaponAnimator.CarrierAt(GraphWeaponAnimator.LockAt) < 1e-4f && GraphWeaponAnimator.CarrierAt(0.99f) < 1e-4f,
            "The carrier waits for the gas, unlocks, slows into the buffer, rests, returns and turns the bolt shut before the next shot");
        Check(GraphWeaponAnimator.EjectFraction > GraphWeaponAnimator.UnlockEnd && GraphWeaponAnimator.EjectFraction < GraphWeaponAnimator.BufferBottom
              && Math.Abs(GraphWeaponAnimator.CarrierAt(GraphWeaponAnimator.EjectFraction) - GraphWeaponAnimator.EjectTravel) < 0.01f,
            "The case is thrown out during the rearward stroke, once the carrier has drawn it clear of the port: " + GraphWeaponAnimator.EjectFraction);
        Check(GraphWeaponAnimator.HandleAt(0.5f) > 0.999f && GraphWeaponAnimator.HandleAt(0.6f) > 0.999f
              && GraphWeaponAnimator.HandleAt(0.7f) > GraphWeaponAnimator.UnlockTravel && GraphWeaponAnimator.HandleAt(0.8f) < 1e-4f
              && GraphWeaponAnimator.HandleAt(0.66f) - GraphWeaponAnimator.HandleAt(0.7f) < GraphWeaponAnimator.HandleAt(0.7f) - GraphWeaponAnimator.HandleAt(0.74f)
              && GraphWeaponAnimator.HandleEjectFraction > 0f && GraphWeaponAnimator.HandleEjectFraction < 0.5f,
            "The charging handle is pulled, held, and snapped forward by the spring, gathering speed until the bolt closes");
        // PMAG: all thirty rounds sit in the curved stack behind the body; the window shows them, the left column darker.
        GraphWeaponPartDef pmag = Part("HDG_AR15_Magazine_PMAG30");
        string m855 = m4Frame.AmmoOption(m4Comp.Ammo).roundTexPath;
        var full = new List<GraphPartLayer>();
        var fired = new List<GraphPartLayer>();
        GraphMagazineStackUtility.AddLayers(pmag, m855, 30, 1, full);
        GraphMagazineStackUtility.AddLayers(pmag, m855, 29, 1, fired);
        List<GraphRoundPose> poses = pmag.magazineStack.rounds;
        bool spaced = true, bends = true, columns = true, flips = true, behind = true;
        for (int i = 0; i < full.Count; i++)
        {
            if (i > 0)
            {
                float step = (float)Math.Sqrt(Math.Pow(poses[i].x - poses[i - 1].x, 2) + Math.Pow(poses[i].y - poses[i - 1].y, 2));
                spaced &= step > 9f && step < 16f;
                bends &= poses[i].angle <= poses[i - 1].angle + 0.05f && poses[i].angle <= 0f;
                columns &= full[i].shade != full[i - 1].shade;
            }
            if (i < fired.Count) flips &= fired[i].shade != full[i].shade && fired[i].offset.y == full[i].offset.y;
            behind &= full[i].layer < pmag.layers.Min(l => l.layer) && full[i].texPath == m855;
        }
        Check(poses.Count == 30 && full.Count == 30 && Math.Abs(poses[0].x - (pmag.magazineRound.x + pmag.magazineStack.roundSize.x * 0.5f)) < 0.5f
              && spaced && bends && poses[29].angle < -10f && columns && flips && behind
              && full[29].shade == 1f && full[28].shade == GraphMagazineStackUtility.FarShade,
            "The PMAG holds thirty rounds along its curve behind the body, square to the bend, in alternating columns that swap with each round fired: last round at "
            + poses[29].angle + " degrees");
        Check(m4Comp.MagazineRoundsShown(pmag) == 30 && Part("HDG_AR15_Magazine_20").magazineStack == null,
            "Without an ammunition integration the stack shows a full magazine");
        m4Comp.MagazineRounds = 12;
        var twelve = new List<GraphPartLayer>();
        GraphMagazineStackUtility.AddLayers(pmag, m855, m4Comp.MagazineRoundsShown(pmag), 1, twelve);
        Check(m4Comp.MagazineRoundsShown(pmag) == 12 && twelve.Count == 12 && twelve[11].offset.y < full[16].offset.y,
            "An integration's magazine count drives the stack, which empties from the bottom (out of the window's view)");
        m4Comp.MagazineRounds = null;
        // Magazines, clips and belts whose rounds were once painted on: as many as are left, none when empty, each belt round with its link.
        foreach ((string magazine, string frame, int stacked, bool linked) in new[]
        {
            ("HDG_M1911_Magazine_7", "HDG_Frame_M1911", 7, false), ("HDG_M1911_Magazine_8", "HDG_Frame_M1911", 8, false),
            ("HDG_M1911_Magazine_11", "HDG_Frame_M1911", 11, false), ("HDG_M1Rifle_Magazine", "HDG_Frame_M1Rifle", 8, false),
            ("HDG_M1Rifle_Magazine", "HDG_Frame_M1D", 8, false), ("HDG_M1A1Carbine_Magazine", "HDG_Frame_M1A1Carbine", 15, false),
            ("HDG_M2Carbine_Magazine", "HDG_Frame_M2Carbine", 30, false), ("HDG_M1918A2HAR_Magazine", "HDG_Frame_M1918A2HAR", 20, false),
            ("HDG_M60E3_Magazine_100", "HDG_Frame_M60E3", 2, true), ("HDG_M1919A6LMG_Magazine", "HDG_Frame_M1919A6LMG", 4, true),
        })
        {
            GraphWeaponPartDef box = Part(magazine);
            GraphWeaponFrameDef gun = Def<GraphWeaponFrameDef>(frame);
            string art = gun.ammunition.Count > 0 ? gun.AmmoOption(gun.defaultAmmo).roundTexPath : gun.RoundTexPath(gun.weapon.Verbs[0].defaultProjectile);
            int per = linked ? 2 : 1;
            bool follows = box.magazineStack != null && box.magazineStack.rounds.Count == stacked && ContentFinder<Texture2D>.Get(art ?? "", false) != null
                && (!linked || ContentFinder<Texture2D>.Get(box.magazineStack.linkTexPath, false) != null);
            foreach (int left in new[] { 0, 1, stacked - 1, stacked, box.capacity })
            {
                var drawn = new List<GraphPartLayer>();
                GraphMagazineStackUtility.AddLayers(box, art, left, 1, drawn);
                follows &= drawn.Count == Math.Min(left, stacked) * per;
            }
            Check(follows, $"{magazine} on {frame} draws the rounds that are left, up to {stacked}, and none when empty");
        }
        GraphWeaponPartDef handle = Part("HDG_AR15_ChargingHandle_M4A1");
        Check(handle.layers.Count == 2 && handle.layers.Max(l => l.layer) > Part("HDG_AR15_Upper_M4A1").layers.Max(l => l.layer),
            "A charging handle has a layer drawn over the upper receiver");

        next = GraphWeaponAssembly.Remove(m4Comp.Parts.ToList(), Part("HDG_AR15_GasTube_Carbine"), out _);
        m4Comp.SetParts(next);
        Check(m4Comp.Performance.CanFire && !m4Comp.Performance.HasGas, "Without a gas tube the rifle is a manual repeater");

        // Gas extremes.
        Thing m16 = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M16A2_Weapon"));
        var m16Comp = m16.TryGetComp<CompGraphModularWeapon>();
        FitAdjustableGasBlock(m16Comp);
        m16Comp.GasSetting = 0.6f;
        Check(m16Comp.Performance.GasState == GraphGasState.ShortStroke && m16Comp.Performance.RoundsPerStoppage < 10f,
            $"Gas at 60% short-strokes: stoppage every {m16Comp.Performance.RoundsPerStoppage:0.0} rounds");
        m16Comp.GasSetting = 1.6f;
        Check(m16Comp.Performance.GasState == GraphGasState.OverGassed && m16Comp.Performance.RoundsPerMinute > 800f && m16Comp.Performance.RoundsPerStoppage < 100f,
            $"Gas at 160% over-gasses at {m16Comp.Performance.RoundsPerMinute:0} rpm, stoppage every {m16Comp.Performance.RoundsPerStoppage:0}");
        m16Comp.GasSetting = 1f;

        StatChecks();
        ResearchPartChecks();

        // Procedural muzzle effects: settings order the flash, generation is timed, frames are saved for review.
        GraphMuzzleDevice a2 = Part("HDG_AR15_Muzzle_A2").muzzleDevice, a1 = Part("HDG_AR15_Muzzle_A1").muzzleDevice;
        var cases = new (string name, GraphMuzzleSettings settings)[]
        {
            ("14.5in bare", new GraphMuzzleSettings { barrelInches = 14.5f }),
            ("14.5in A2 (M4A1)", new GraphMuzzleSettings { barrelInches = 14.5f, device = a2 }),
            ("14.5in A2 gas 160%", new GraphMuzzleSettings { barrelInches = 14.5f, device = a2, gasSetting = 1.6f }),
            ("20in bare", new GraphMuzzleSettings { barrelInches = 20f }),
            ("20in A1 (M16A1)", new GraphMuzzleSettings { barrelInches = 20f, device = a1 }),
            ("20in A2 (M16A2)", new GraphMuzzleSettings { barrelInches = 20f, device = a2 }),
        };
        foreach (var c in cases)
            Write($"  muzzle {c.name}: flash {c.settings.Intensity:0.00}, fireball {c.settings.Fireball:0.00}, smoke {c.settings.Smoke:0.00}, flash {c.settings.FlashCells:0.00} cells");
        Check(cases[0].settings.Intensity > cases[3].settings.Intensity && cases[3].settings.Intensity > cases[5].settings.Intensity
              && cases[1].settings.Intensity > cases[5].settings.Intensity && cases[2].settings.Intensity < cases[1].settings.Intensity
              && cases[0].settings.Fireball > 0f && cases[5].settings.Fireball == 0f,
            "Flash grows with a shorter barrel, shrinks with a flash hider and slightly with more gas; only strong bare flashes make a fireball");
        GraphMuzzleFx.Set generated = GraphMuzzleFx.For(cases[1].settings);
        double slowest = 0, total = 0; string slowestAt = ""; int retimed = 0;
        // A frame over budget is rendered again: a collection or OS pause during one frame is not its cost.
        double Timed(Action render)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            render();
            return watch.Elapsed.TotalMilliseconds;
        }
        GC.Collect();
        for (int v = 0; v < GraphMuzzleFx.Variants; v++)
        {
            for (int f = 0; f < GraphMuzzleFx.FlashFrames; f++)
            {
                double ms = Timed(() => Check2(generated.Flash(v, f) != null));
                total += ms;
                if (ms >= 30) { retimed++; ms = Math.Min(ms, Timed(() => GraphMuzzleFx.RenderFlash(generated.settings, v, f))); }
                if (ms > slowest) { slowest = ms; slowestAt = $"flash {v}/{f}"; }
            }
            for (int f = 0; f < GraphMuzzleFx.SmokeFrames; f++)
            {
                double ms = Timed(() => Check2(generated.Smoke(v, f) != null));
                total += ms;
                if (ms >= 30) { retimed++; ms = Math.Min(ms, Timed(() => GraphMuzzleFx.RenderSmoke(generated.settings, v, f))); }
                if (ms > slowest) { slowest = ms; slowestAt = $"smoke {v}/{f}"; }
            }
        }
        Check(slowest < 30,
            $"Frames generate lazily: {GraphMuzzleFx.Variants}x{GraphMuzzleFx.FlashFrames} flash + {GraphMuzzleFx.Variants}x{GraphMuzzleFx.SmokeFrames} smoke frames in {total:0} ms, slowest frame {slowest:0.0} ms ({slowestAt}, {retimed} re-timed after a pause)");
        Check(ReferenceEquals(generated, GraphMuzzleFx.For(cases[1].settings)), "Generated frames are cached per setting");
        SaveSheets(cases);

        // Synthesized reports: today's rifles and the settings conversions will need.
        var suppressor = new GraphMuzzleDevice { flashSuppression = 0.95f, baffled = true, blastGainDb = -26f };
        var brake = new GraphMuzzleDevice { flashSuppression = 0.2f, brake = true, blastGainDb = 3f };
        var reports = new (string name, GraphGunshotSettings settings)[]
        {
            ("M4A1 14.5in A2", new GraphGunshotSettings { barrelInches = 14.5f, device = a2, gasBalance = 1.25f, roundsPerMinute = 800f }),
            ("M16A2 20in A2", new GraphGunshotSettings { barrelInches = 20f, device = a2, gasBalance = 1f, roundsPerMinute = 800f }),
            ("10.5in bare SBR", new GraphGunshotSettings { barrelInches = 10.5f, gasBalance = 1.3f, roundsPerMinute = 900f }),
            ("14.5in brake", new GraphGunshotSettings { barrelInches = 14.5f, device = brake, gasBalance = 1.25f, roundsPerMinute = 800f }),
            ("14.5in suppressed", new GraphGunshotSettings { barrelInches = 14.5f, device = suppressor, gasBalance = 1.45f, roundsPerMinute = 880f }),
            (".300 BLK subsonic 9in suppressed", new GraphGunshotSettings { barrelInches = 9f, device = suppressor, gasBalance = 1.1f, roundsPerMinute = 820f,
                cartridge = new GraphCartridge { boreMm = 7.82f, energy = 0.4f, velocityMs = 320f, bulletLengthMm = 36f } }),
            ("12.7mm conversion 16in", new GraphGunshotSettings { barrelInches = 16f, gasBalance = 1.2f, roundsPerMinute = 650f,
                cartridge = new GraphCartridge { boreMm = 12.7f, energy = 2.3f, velocityMs = 560f, bulletLengthMm = 28f } }),
            (".22 LR conversion 14.5in", new GraphGunshotSettings { barrelInches = 14.5f, device = a2, gasBalance = 0.95f, roundsPerMinute = 750f,
                cartridge = new GraphCartridge { boreMm = 5.6f, energy = 0.09f, velocityMs = 330f, bulletLengthMm = 11f } }),
            ("M16A2 gas 160%", new GraphGunshotSettings { barrelInches = 20f, device = a2, gasBalance = 1.6f, roundsPerMinute = 1012f }),
            ("M16A2 no gas (manual)", new GraphGunshotSettings { barrelInches = 20f, device = a2, gasBalance = 0f, roundsPerMinute = 800f }),
        };
        var measures = new Dictionary<string, GunshotReview.Measure>();
        var sheetRows = new List<(string, float[])>();
        foreach (var r in reports)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            float[] pcm = GraphGunshotSynth.Render(r.settings, 0);
            watch.Stop();
            var m = GunshotReview.Analyze(r.name, pcm, (float)watch.Elapsed.TotalMilliseconds, 60f / r.settings.roundsPerMinute * 0.85f);
            measures[r.name] = m;
            sheetRows.Add((r.name, pcm));
            GunshotReview.WriteWav(Path.Combine(output, "gunshot-" + string.Concat(r.name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')) + ".wav"), pcm);
            Write($"  report {r.name}: peak {m.peakDb:0.0} dBFS, first 50 ms {m.earlyRmsDb:0.0} dB, crack {m.crackRatio:0.00}, centroid {m.centroidHz:0} Hz, lock click {m.actionRatio:0.0}x, tonality {m.tonality:0.0}, above 3 kHz {m.highShare:0.00}, {m.renderMs:0} ms");
        }
        GunshotReview.WriteSheet(Path.Combine(output, "gunshot-spectrograms.png"), sheetRows);
        // Loudness against the vanilla assault rifle shot, played at the same def volume.
        var vanillaClips = DefDatabase<SoundDef>.GetNamed("Shot_AssaultRifle").subSounds[0].grains
            .SelectMany(g => g.GetResolvedGrains()).OfType<ResolvedGrain_Clip>().Select(g => g.clip).Where(c => c != null).ToList();
        var vanillaLevels = new List<(float early, float peak)>();
        foreach (UnityEngine.AudioClip clip in vanillaClips)
        {
            var raw = new float[clip.samples * clip.channels];
            if (!clip.GetData(raw, 0)) continue;
            var mono = new float[clip.samples];
            for (int i = 0; i < clip.samples; i++) { float sum = 0; for (int c = 0; c < clip.channels; c++) sum += raw[i * clip.channels + c]; mono[i] = sum / clip.channels; }
            var vm = GunshotReview.Analyze("vanilla", mono, 0f, 0.06f, clip.frequency);
            vanillaLevels.Add((vm.earlyRmsDb, vm.peakDb));
            Write($"  vanilla {clip.name}: {clip.channels} ch {clip.frequency} Hz, peak {vm.peakDb:0.0} dBFS, first 50 ms {vm.earlyRmsDb:0.0} dB, above 3 kHz {vm.highShare:0.00}");
        }
        float vanillaEarly = vanillaLevels.Average(v => v.early);
        Write($"  master gain x{GraphGunshotSynth.MasterGain:0.00} ({20 * Math.Log10(GraphGunshotSynth.MasterGain):0.0} dB), vanilla mean {vanillaEarly:0.0} dB, reference {GraphGunshotSynth.ReferenceLoudnessDb:0.0} dB");
        Check(Math.Abs(M(0).earlyRmsDb - vanillaEarly) < 1.5f,
            $"The M4A1 report is as loud as the vanilla assault rifle shot (first 50 ms {M(0).earlyRmsDb:0.0} dB vs vanilla {vanillaEarly:0.0} dB)");
        Write("SHEET: gunshot-spectrograms.png (rows: " + string.Join(", ", reports.Select(r => r.name)) + ")");
        GunshotReview.Measure M(int i) => measures[reports[i].name];
        // The bullet's crack passes the suppressor, so a supersonic round keeps part of its loudness;
        // a subsonic round has no crack and loses the full blast.
        Check(M(4).earlyRmsDb < M(0).earlyRmsDb - 8f && M(5).earlyRmsDb < M(4).earlyRmsDb && M(5).earlyRmsDb < M(0).earlyRmsDb - 12f,
            $"A suppressor cuts the report ({M(0).earlyRmsDb - M(4).earlyRmsDb:0.0} dB with the crack kept) and subsonic .300 BLK is quieter still ({M(0).earlyRmsDb - M(5).earlyRmsDb:0.0} dB)");
        Check(M(2).earlyRmsDb > M(0).earlyRmsDb && M(0).earlyRmsDb > M(1).earlyRmsDb && M(3).earlyRmsDb > M(0).earlyRmsDb,
            "Shorter barrels and a muzzle brake are louder");
        // Crack contribution: the same setting rendered with a subsonic bullet, compared in the crack window.
        float CrackGain(GraphGunshotSettings settings)
        {
            var subsonic = new GraphGunshotSettings { barrelInches = settings.barrelInches, device = settings.device, gasBalance = settings.gasBalance,
                roundsPerMinute = settings.roundsPerMinute, cartridge = new GraphCartridge { boreMm = settings.cartridge.boreMm, energy = settings.cartridge.energy,
                    bulletLengthMm = settings.cartridge.bulletLengthMm, velocityMs = 300f } };
            float[] with = GraphGunshotSynth.Render(settings, 0), without = GraphGunshotSynth.Render(subsonic, 0);
            int c0 = (int)(0.0014f * GraphGunshotSynth.SampleRate), c1 = (int)(0.0024f * GraphGunshotSynth.SampleRate);
            double a = 0, b = 0;
            for (int i = c0 + 1; i < c1; i++) { a += Math.Abs(with[i] - with[i - 1]); b += Math.Abs(without[i] - without[i - 1]); }
            return (float)(a / Math.Max(1e-9, b));
        }
        float suppressedGain = CrackGain(reports[4].settings), openGain = CrackGain(reports[0].settings);
        // Unsuppressed, the blast masks the crack at the shooter; it is heard along the trajectory instead.
        Check(suppressedGain > 2f && !reports[5].settings.Supersonic && !reports[7].settings.Supersonic,
            $"Supersonic rounds keep their crack through a suppressor (x{suppressedGain:0.0} over a subsonic round; unsuppressed the blast masks it at the shooter, x{openGain:0.00}); subsonic rounds have none");
        // Mastering to the vanilla level compresses loud reports, so the .22 gap (about 20 dB raw) shrinks.
        Check(M(6).centroidHz < M(0).centroidHz && M(7).earlyRmsDb < M(1).earlyRmsDb - 8f,
            $"A 12.7mm conversion is deeper ({M(6).centroidHz:0} vs {M(0).centroidHz:0} Hz) and a .22 conversion much quieter");
        Check(M(4).actionRatio > M(0).actionRatio && M(9).actionRatio < 1.5f,
            "The action is heard over a suppressed report; a manual rifle has no cycling clicks");
        Check(reports.All(r => measures[r.name].peakDb < -0.5f), "No report clips");
        Check(M(0).highShare >= 0.45f && M(1).highShare >= 0.45f,
            $"Reports are sharp: {M(0).highShare:0.00} of the M4A1's first 20 ms is above 3 kHz (0.32 before sharpening)");
        Check(reports[0].settings.Supersonic && !reports[5].settings.Supersonic && reports[6].settings.Supersonic && !reports[7].settings.Supersonic,
            $"Supersonic is worked out from velocity and barrel: M855 {reports[0].settings.MuzzleVelocity:0} m/s, .300 BLK {reports[5].settings.MuzzleVelocity:0}, 12.7mm {reports[6].settings.MuzzleVelocity:0}, .22 {reports[7].settings.MuzzleVelocity:0}");

        // Sonic crack: Whitham N-wave length and pressure, sharp fronts, ground reflection.
        float t556 = GraphBulletCrack.Duration(5.7f, 23f, 880f, 3f), t127 = GraphBulletCrack.Duration(12.7f, 28f, 543f, 3f);
        Check(t556 > 0.0001f && t556 < 0.0003f && t127 > t556 * 1.8f,
            $"Crack length follows Whitham: 5.56mm {t556 * 1000f:0.000} ms, 12.7mm {t127 * 1000f:0.000} ms at 3 m");
        Check(GraphBulletCrack.Duration(5.7f, 23f, 880f, 24f) > t556 * 1.5f && GraphBulletCrack.Overpressure(5.7f, 23f, 880f, 24f) < GraphBulletCrack.Overpressure(5.7f, 23f, 880f, 3f) / 4f,
            "Farther from the path the crack stretches and weakens");
        var cracks = new List<(string, float[])>();
        foreach ((string name, float d, float l, float v, float r) in new[] {
            ("5.56mm at 1.5 m", 5.7f, 23f, 880f, 1.5f), ("5.56mm at 6 m", 5.7f, 23f, 880f, 6f),
            ("5.56mm at 24 m", 5.7f, 23f, 880f, 24f), ("12.7mm at 6 m", 12.7f, 28f, 543f, 6f) })
        {
            float[] crack = GraphBulletCrack.Render(d, l, v, r, 0);
            float peak = crack.Max(Math.Abs);
            int front = Array.FindIndex(crack, x => Math.Abs(x) > peak * 0.5f);
            float steepest = 0f;
            for (int i = 1; i < crack.Length; i++) steepest = Math.Max(steepest, Math.Abs(crack[i] - crack[i - 1]));
            // The reflected front: the next rise past half the front one, after the direct wave ends.
            int after = front + (int)(GraphBulletCrack.Duration(d, l, v, r) * GraphGunshotSynth.SampleRate) + 6;
            int second = -1;
            // The reflected front is the steepest rise after the direct wave (the wake sizzle is far weaker).
            float best = steepest * 0.3f;
            for (int i = after + 1; i < crack.Length; i++)
                if (crack[i] - crack[i - 1] > best) { best = crack[i] - crack[i - 1]; second = i; }
            float gapMs = second < 0 ? -1f : (second - front) * 1000f / GraphGunshotSynth.SampleRate;
            Write($"  crack {name}: peak {20 * Math.Log10(peak):0.0} dBFS, steepest step {steepest / peak:0.00} of peak, reflection after {gapMs:0.00} ms");
            GunshotReview.WriteWav(Path.Combine(output, "crack-" + string.Concat(name.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')) + ".wav"), crack);
            cracks.Add((name, crack));
            Check(steepest / peak > 0.25f && second > 0, $"{name}: near-instant shock front and a ground reflection {gapMs:0.00} ms later");
        }
        GunshotReview.WriteSheet(Path.Combine(output, "crack-spectrograms.png"), cracks);
        Check(GraphBulletCrack.Render(7.82f, 36f, 300f, 3f, 0) == null && GraphBulletCrack.Clip(reports[5].settings, 3f, 0) == null,
            "Subsonic bullets make no crack");
        float tonal = reports.Max(r => measures[r.name].tonality);
        Check(tonal < 8f, $"No bell-like ringing after the shot: action impacts are noise, not tones (worst tonality {tonal:0.0})");

        // Cache: the same setting reuses its clip; a changed setting gets a new one.
        Thing cached = ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"));
        var cachedComp = cached.TryGetComp<CompGraphModularWeapon>();
        FitAdjustableGasBlock(cachedComp);
        string key = cachedComp.GunshotKey;
        int before = GraphGunshotAudio.Generated;
        UnityEngine.AudioClip first = GraphGunshotAudio.Clip(cachedComp.GunshotSettings, cachedComp.GunshotKey, 0);
        UnityEngine.AudioClip again = GraphGunshotAudio.Clip(cachedComp.GunshotSettings, cachedComp.GunshotKey, 0);
        Check(ReferenceEquals(first, again) && GraphGunshotAudio.Generated == before + 1 && cachedComp.GunshotKey == key,
            "An unchanged rifle reuses its cached report");
        float[] readback = new float[first.samples];
        Check(first.GetData(readback, 0) && Math.Abs(readback[200] - GraphGunshotSynth.Render(cachedComp.GunshotSettings, 0)[200]) < 0.001f,
            $"The synthesized report is a game audio clip ({first.samples} samples at {first.frequency} Hz)");
        cachedComp.GasSetting = 1.3f;
        Check(cachedComp.GunshotKey != key, "Changing the gas setting gives the rifle a new report setting");
        cachedComp.GasSetting = 1f;
        next = GraphWeaponAssembly.Install(cachedComp.Parts.ToList(), Part("HDG_AR15_Muzzle_A1"), out _, out _);
        cachedComp.SetParts(next);
        Check(cachedComp.GunshotKey == key, "A part swap that does not change the sound (A2 to A1 flash hider) keeps the cached report");
        next = GraphWeaponAssembly.Install(cachedComp.Parts.ToList(), Part("HDG_AR15_Barrel_20A2"), out _, out _);
        cachedComp.SetParts(next);
        Check(cachedComp.GunshotKey != key, "A longer barrel gives the rifle a new report setting");

        // Map: rifles on the ground and held by drafted pawns, drawn from parts with a generated outline.
        var drawInfo = Harmony.GetPatchInfo(AccessTools.Method(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming)));
        Check(drawInfo != null && drawInfo.Prefixes.Any(p => p.PatchMethod.DeclaringType == typeof(Patch_DrawEquipmentAiming_GraphModularWeapon)),
            "Equipped drawing patch is installed");
        Check(Def<ThingDef>("HD_Gun_M4A1_Weapon").graphicData.graphicClass == typeof(Graphic_GraphModularWeapon),
            "Graph rifles use the part-layer ground graphic");
        IntVec3 spot = map.Center;
        foreach (IntVec3 c in CellRect.CenteredOn(spot, 6))
        {
            foreach (Thing t in c.GetThingList(map).ToList()) if (t.def.destroyable && t is not Pawn) t.Destroy();
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.roofGrid.SetRoof(c, null); map.fogGrid.Unfog(c);
        }
        string[] rifles = { "HD_Gun_M4A1_Weapon", "HD_Gun_M16A1_Weapon", "HD_Gun_M16A2_Weapon" };
        var ground = new List<Thing>();
        for (int i = 0; i < rifles.Length; i++)
            ground.Add(GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>(rifles[i])), spot + new IntVec3(-2, 0, 2 - i * 2), map));
        // Swap parts on a spawned rifle: its map mesh must be reprinted.
        var groundComp = ground[0].TryGetComp<CompGraphModularWeapon>();
        next = GraphWeaponAssembly.Install(groundComp.Parts.ToList(), Part("HDG_AR15_Barrel_20A2"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_GasTube_Rifle"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Handguard_A2"), out _, out _);
        groundComp.SetParts(next);
        var holders = new List<Pawn>();
        foreach ((string rifle, Rot4 facing, int dz) in new[] { ("HD_Gun_M4A1_Weapon", Rot4.East, 1), ("HD_Gun_M16A2_Weapon", Rot4.West, -1) })
        {
            // Helod colonists: their painted skin is what the hands have to match.
            var request = new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamedSilentFail("HD_WW_HelodColonist") ?? PawnKindDefOf.Colonist,
                Faction.OfPlayer, canGeneratePawnRelations: false, mustBeCapableOfViolence: true,
                fixedBiologicalAge: 25, fixedChronologicalAge: 25);
            Pawn pawn = PawnGenerator.GeneratePawn(request);
            pawn.equipment.DestroyAllEquipment();
            pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>(rifle)));
            GenSpawn.Spawn(pawn, spot + new IntVec3(1, 0, dz), map, facing);
            pawn.drafter.Drafted = true;
            // Aim along the facing so the rifle is drawn level and, facing west, mirrored.
            pawn.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(pawn.Position + facing.FacingCell * 6), pawn.equipment.PrimaryEq.PrimaryVerb));
            holders.Add(pawn);
        }
        GraphWeaponOutline.Silhouette silhouette = GraphWeaponOutline.For(holders[0].equipment.Primary.TryGetComp<CompGraphModularWeapon>().Assembly);
        Check(silhouette?.material != null && silhouette.sizeCells.X > 0.75f && silhouette.sizeCells.X < 0.85f,
            $"Outline silhouette is generated in game ({silhouette?.sizeCells.X:0.000} x {silhouette?.sizeCells.Y:0.000} cells)");
        // Swinging sling swivels are left out of the rifle outline and get their own, drawn at the swivel's angle.
        var swivels = DefDatabase<GraphWeaponPartDef>.AllDefs.SelectMany(p => p.layers).Where(l => l.motion == GraphPartMotion.SlingSwivel).ToList();
        Check(swivels.Count >= 24 && swivels.All(l =>
            {
                GraphWeaponOutline.Silhouette own = GraphWeaponOutline.ForSwivel(l);
                return own?.material != null && Math.Abs(own.center.X - (l.offset.x + l.size.x * 0.5f)) < 0.01f
                    && own.sizeCells.Y * 1024f > l.size.y * GraphWeaponOutline.Scale;
            }),
            $"Each of the {swivels.Count} sling swivel loops has its own outline centred on it");
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 7f);
        Find.Selector.ClearSelection();
        yield return 90;
        Shot("map-ground-and-held.png");
        yield return 20;
        // The M1A1 Harrington (blowback, swinging sling loops) held and on the ground.
        {
            var request = new PawnGenerationRequest(DefDatabase<PawnKindDef>.GetNamedSilentFail("HD_WW_HelodColonist") ?? PawnKindDefOf.Colonist,
                Faction.OfPlayer, canGeneratePawnRelations: false, mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25);
            Pawn smgPawn = PawnGenerator.GeneratePawn(request);
            smgPawn.equipment.DestroyAllEquipment();
            smgPawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M1A1Harrington_Weapon")));
            GenSpawn.Spawn(smgPawn, spot + new IntVec3(3, 0, -3), map, Rot4.East);
            smgPawn.drafter.Drafted = true;
            smgPawn.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(smgPawn.Position + IntVec3.East * 6), smgPawn.equipment.PrimaryEq.PrimaryVerb));
            Thing smgGround = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M1A1Harrington_Weapon")), spot + new IntVec3(3, 0, -5), map);
            var smgComp = smgPawn.equipment.Primary.TryGetComp<CompGraphModularWeapon>();
            Check(smgComp.Performance.Blowback && smgComp.Performance.SelfLoading && smgComp.Performance.Capacity == 30,
                $"M1A1 Harrington is a self-loading blowback gun with a {smgComp.Performance.Capacity}-round magazine at {smgComp.Performance.RoundsPerMinute:0} rpm");
            // Animation-only legacy guns: one body part that stands in for every slot, plus the magazine; a manual
            // action is worked by a Cycle clip after each shot.
            var legacyFrames = DefDatabase<GraphWeaponFrameDef>.AllDefs.Where(f => !f.moddable).Select(f => f.defName).OrderBy(n => n).ToList();
            string[] manualFrames = { "HDG_Frame_Henry", "HDG_Frame_KragJorgensen", "HDG_Frame_M1897", "HDG_Frame_WinM1887",
                "HDG_Frame_SprMThree", "HDG_Frame_M1903A4", "HDG_Frame_WinMNinetyFive", "HDG_Frame_SprMOne", "HDG_Frame_SprMThreeHigh",
                "HDG_Frame_WinM1873", "HDG_Frame_M1874", "HDG_Frame_M79" };
            // Single shots load after every shot and have nothing to work between shots.
            string[] singleShots = { "HDG_Frame_SprMOne", "HDG_Frame_SprMThreeHigh", "HDG_Frame_M1874", "HDG_Frame_M79" };
            Check(legacyFrames.SequenceEqual(new[] { "HDG_Frame_M1918A2HAR", "HDG_Frame_M1919A6LMG", "HDG_Frame_M1A1Carbine", "HDG_Frame_M1A1SMG",
                    "HDG_Frame_M2Carbine", "HDG_Frame_M3A1SMG", "HDG_Frame_M1903Pedersen", "HDG_Frame_M1Rifle", "HDG_Frame_M1D",
                    "HDG_Frame_M1941", "HDG_Frame_Auto5", "HDG_Frame_M32", "HDG_Frame_M60E3" }.Concat(manualFrames).OrderBy(n => n)),
                "Animation-only legacy guns: " + string.Join(", ", legacyFrames));
            foreach (string legacy in legacyFrames)
            {
                GraphWeaponFrameDef legacyFrame = Def<GraphWeaponFrameDef>(legacy);
                var legacyComp = ThingMaker.MakeThing(legacyFrame.weapon).TryGetComp<CompGraphModularWeapon>();
                bool automatic = legacyFrame.automaticBurstShots > 1;
                bool manual = manualFrames.Contains(legacy);
                // The M32 also has its turning cylinder, swinging rear and sight, and one clip that loads round by round.
                bool revolving = legacy == "HDG_Frame_M32";
                Check(!legacyFrame.moddable && legacyFrame.defaultParts.Count == (revolving ? 7 : 2) && legacyComp.Assembly.nodes.All(n => n.supported)
                      && legacyComp.Performance.SelfLoading != manual && legacyComp.Assembly.MuzzlePoint != null && legacyComp.FiringHand != null
                      && (automatic ? legacyComp.Stats.BurstShots == legacyFrame.automaticBurstShots && legacyComp.Stats.BurstIntervalTicks > 0
                                    : legacyComp.Stats.BurstShots == 1),
                    $"{legacy} is animation-only (body and magazine, not moddable), {(manual ? "worked by hand" : "self-loading")}, and fires "
                    + (automatic ? $"{legacyComp.Stats.BurstShots}-round automatic bursts every {legacyComp.Stats.BurstIntervalTicks} ticks" : "single shots"));
                if (manual)
                {
                    GraphWeaponAnimDef cycleClip = GraphWeaponAnimPlayer.Choose(legacyFrame, GraphAnimKind.Cycle, GraphAnimVariant.Any, GraphStoppage.None);
                    GraphWeaponAnimDef loadClip = GraphWeaponAnimPlayer.Choose(legacyFrame, GraphAnimKind.Reload, GraphAnimVariant.Any, GraphStoppage.None);
                    bool single = singleShots.Contains(legacy);
                    Check(single ? cycleClip == null && legacyComp.Performance.Capacity == 1
                                 : cycleClip?.events.Any(e => e.name == "Eject") == true,
                        single ? $"{legacy} is a single shot: loaded after every shot, nothing worked between shots"
                               : $"{legacy} works its action after each shot, throwing out the case");
                    GraphLoadRound handRound = legacyFrame.LoadRound(legacyComp.ProjectileOverride ?? legacyFrame.weapon.Verbs[0].defaultProjectile);
                    Check(loadClip != null && loadClip.tracks.Any(t => t.target == "hand:round") && handRound != null
                          && ContentFinder<Texture2D>.Get(handRound.texPath, false) != null,
                        $"{legacy} loads with the round in the hand: {handRound?.texPath}");
                }
                else
                    Check(DefDatabase<GraphWeaponAnimDef>.AllDefs.Count(a => a.family == legacyFrame.family && a.kind == GraphAnimKind.Reload) >= (revolving ? 1 : 2),
                        revolving ? $"{legacy} has its round-by-round loading animation" : $"{legacy} has tactical and empty reload animations");
            }
            // A turnbolt traced open: its lifted image stands in for the closed bolt once a Cycle clip lifts past half.
            foreach (string turnbolt in new[] { "HDG_Frame_SprMThree", "HDG_Frame_M1903A4", "HDG_Frame_M700" })
            {
                GraphWeaponFrameDef boltFrame = Def<GraphWeaponFrameDef>(turnbolt);
                GraphWeaponPartDef boltBody = boltFrame.defaultParts.First(p => p.liftedLayers.Count > 0);
                GraphWeaponAnimDef boltCycle = GraphWeaponAnimPlayer.Choose(boltFrame, GraphAnimKind.Cycle, GraphAnimVariant.Any, GraphStoppage.None);
                float liftPeak = boltCycle?.tracks.Where(t => t.target == "pose" && t.channel == "lift").SelectMany(t => t.keys).Select(k => k.v)
                    .DefaultIfEmpty(0f).Max() ?? 0f;
                Check(boltBody.liftedLayers.Count == 1 && boltBody.liftedLayers.All(l => l.motion == GraphPartMotion.BoltCarrier
                          && ContentFinder<Texture2D>.Get(l.texPath, false) != null)
                      && !boltBody.layers.Any(l => l.motion == GraphPartMotion.BoltHandle) && liftPeak >= GraphWeaponPartDef.LiftedFrom,
                    $"{turnbolt} shows its bolt traced turned open once the cycle lifts it (peak lift {liftPeak:0.##}): "
                    + string.Join(", ", boltBody.liftedLayers.Select(l => l.texPath)));
            }
            // A box magazine on the M700 changes whole; its factory magazine is loaded round by round.
            {
                Thing boxRifle = ThingMaker.MakeThing(Def<GraphWeaponFrameDef>("HDG_Frame_M700").weapon);
                CompGraphModularWeapon boxComp = boxRifle.TryGetComp<CompGraphModularWeapon>();
                CompPersonalMagazine boxMag = boxRifle.TryGetComp<CompPersonalMagazine>();
                bool singly = boxMag.LoadsOneAtATime;
                foreach (string box in new[] { "HDG_M700_BottomMetal_Box", "HDG_M700_Magazine_PMAG10" })
                    boxComp.SetParts(GraphWeaponAssembly.Install(boxComp.Parts.ToList(), Def<GraphWeaponPartDef>(box), out _, out _));
                string boxClip = GraphWeaponAnimPlayer.Choose(boxComp, GraphAnimKind.Reload, GraphAnimVariant.Tactical, GraphStoppage.None)?.defName;
                Check(singly && !boxMag.LoadsOneAtATime && boxMag.Capacity == 10 && boxMag.MaxRounds == 11 && boxClip == "HDGA_M700_ReloadBoxTactical",
                    $"The M700 with a box magazine holds {boxMag.Capacity} and reloads with {boxClip}");
                boxRifle.Destroy();
            }
            Check(smgComp.FiringHand != null, "The Harrington's firing hand closes on the grip in its body: " + smgComp.FiringHand);
            Find.CameraDriver.SetRootPosAndSize((spot + new IntVec3(3, 0, -4)).ToVector3Shifted(), 3f);
            yield return 60;
            Shot("map-m1a1smg-held.png");
            smgPawn.Destroy();
            smgGround.Destroy();
            yield return 10;
        }
        // A gun loaded a round at a time shows the round in the hand while it loads (Graylock M1892).
        {
            var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false,
                mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25);
            Pawn loader = PawnGenerator.GeneratePawn(request);
            loader.equipment.DestroyAllEquipment();
            loader.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_KragJorgensen_Weapon")));
            GenSpawn.Spawn(loader, spot + new IntVec3(3, 0, -3), map, Rot4.East);
            loader.drafter.Drafted = true;
            loader.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(loader.Position + IntVec3.East * 6), loader.equipment.PrimaryEq.PrimaryVerb));
            var kragComp = loader.equipment.Primary.TryGetComp<CompGraphModularWeapon>();
            GraphWeaponAnimDef loading = GraphWeaponAnimPlayer.Choose(kragComp.Frame, GraphAnimKind.Reload, GraphAnimVariant.Any, GraphStoppage.None);
            Find.CameraDriver.SetRootPosAndSize((spot + new IntVec3(3, 0, -3)).ToVector3Shifted(), 2.5f);
            yield return 10;
            GraphWeaponAnimPlayer.Play(kragComp, loading, 8f);
            bool roundSeen = false;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
            for (int frame = 0; frame < 300 && !roundSeen; frame++)
            {
                yield return 0;
                roundSeen = kragComp.DrawnAnimSample?.round.visible == true;
            }
            Find.TickManager.Pause();
            yield return 2;
            Shot("map-krag-loading.png");
            Check(roundSeen, "The Graylock M1892 shows a .30 Army round in the hand while it is loaded");
            loader.Destroy();
            yield return 10;
        }
        Find.CameraDriver.SetRootPosAndSize((spot + new IntVec3(1, 0, 0)).ToVector3Shifted(), 3.5f);
        CompGraphModularWeapon heldComp = holders[0].equipment.Primary.TryGetComp<CompGraphModularWeapon>();
        heldComp.NotifyShot(holders[0].equipment.PrimaryEq.PrimaryVerb);
        Find.TickManager.DoSingleTick();
        Find.TickManager.DoSingleTick();
        GraphWeaponPose pose = heldComp.CurrentPose();
        Check(pose.carrierTravel > 0.5f, $"A shot cycles the held rifle's carrier ({pose.carrierTravel:0.00} of full travel two ticks later)");
        yield return 30;
        Shot("map-held-closeup.png");
        yield return 20;
        // With Show Me Your Hands: the hands it drew sit on the rifle's pistol grip and where its hold puts the support hand.
        if (ModsConfig.IsActive("Mlie.ShowMeYourHands"))
        {
            // A fresh profile shows hands on no race until its settings list it.
            Type smyhMod = GenTypes.GetTypeInAnyAssembly("ShowMeYourHands.ShowMeYourHandsMod");
            object smyhSettings = AccessTools.Field(smyhMod, "Settings").GetValue(AccessTools.Field(smyhMod, "instance").GetValue(null));
            var showOnRace = (Dictionary<string, bool>)AccessTools.Field(smyhSettings.GetType(), "ShowOnRace").GetValue(smyhSettings);
            if (showOnRace != null) showOnRace[holders[0].def.defName] = true;
            yield return 30;
            const System.Reflection.BindingFlags Fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            Type drawerType = GenTypes.GetTypeInAnyAssembly("ShowMeYourHands.HandDrawer");
            ThingComp drawer = holders[0].AllComps.FirstOrDefault(c => drawerType != null && drawerType.IsInstanceOfType(c));
            bool known = heldComp.TryGetHands(out System.Numerics.Vector2 firing, out System.Numerics.Vector2? support);
            int lastDrawn = drawer == null ? -1 : (int)drawerType.GetField("LastDrawn", Fields).GetValue(drawer);
            Write($"INFO: Show Me Your Hands last drew hands on {holders[0].LabelShort} at tick {lastDrawn} (now {GenTicks.TicksAbs})");
            // Show Me Your Hands places a hand at its offset times the weapon's draw size.
            var size = drawerType == null ? UnityEngine.Vector2.one
                : (UnityEngine.Vector2)AccessTools.Method(drawerType, "getWeaponDrawSize").Invoke(null, new object[] { holders[0].equipment.Primary });
            var drawnMain = drawer == null ? default : (UnityEngine.Vector3)drawerType.GetField("MainHand", Fields).GetValue(drawer);
            var drawnOff = drawer == null ? default : (UnityEngine.Vector3)drawerType.GetField("OffHand", Fields).GetValue(drawer);
            drawnMain = new UnityEngine.Vector3(drawnMain.x * size.x, drawnMain.y, drawnMain.z * size.y);
            drawnOff = new UnityEngine.Vector3(drawnOff.x * size.x, drawnOff.y, drawnOff.z * size.y);
            Check(drawer != null && lastDrawn > 0 && known && support.HasValue
                  && Math.Abs(drawnMain.x - firing.X) < 0.001f && Math.Abs(drawnMain.z - firing.Y) < 0.001f
                  && Math.Abs(drawnOff.x - support.Value.X) < 0.001f && Math.Abs(drawnOff.z - support.Value.Y) < 0.001f,
                $"Show Me Your Hands draws the hands on the graph rifle: firing ({drawnMain.x:0.000}, {drawnMain.z:0.000}) for ({firing.X:0.000}, {firing.Y:0.000}), "
                + $"support ({drawnOff.x:0.000}, {drawnOff.z:0.000}) for {support}");
            // Bare Helod hands take the tone of the skin gene, not the white the painted skin is held at.
            foreach (Pawn holder in holders)
            {
                ThingComp handDrawer = holder.AllComps.FirstOrDefault(c => drawerType != null && drawerType.IsInstanceOfType(c));
                var handColor = handDrawer == null ? default : (UnityEngine.Color)AccessTools.Property(drawerType, "HandColor").GetValue(handDrawer);
                UnityEngine.Color tone = HelodSkin.Tone(holder);
                Check(!HelodRace.IsHelod(holder) || Math.Abs(handColor.r - tone.r) < 0.01f && Math.Abs(handColor.g - tone.g) < 0.01f && Math.Abs(handColor.b - tone.b) < 0.01f
                      && handColor.b < 0.95f,
                    $"{holder.LabelShort}'s hands take the tone of {HelodSkin.ActiveGene(holder)?.defName ?? "the default skin"} ({handColor}, skin color held at {holder.story.SkinColor})");
            }
            // The hands lie over the rifle: they are reported at its topmost part's height.
            var locations = AccessTools.Field(GenTypes.GetTypeInAnyAssembly("ShowMeYourHands.ShowMeYourHandsMain"), "weaponLocations")?.GetValue(null) as System.Collections.IDictionary;
            var probe = new System.Numerics.Vector3(holders[0].DrawPos.x, holders[0].DrawPos.y + 0.02f, holders[0].DrawPos.z);
            GraphWeaponWorldRenderer.DrawAiming(heldComp, holders[0].equipment.Primary, probe, 90f);
            object saved = locations?[holders[0].equipment.Primary];
            // Show Me Your Hands keeps the location relative to the holder's draw position.
            float savedY = saved == null ? float.NaN : ((Tuple<UnityEngine.Vector3, float>)saved).Item1.y + holders[0].DrawPos.y;
            float rifleTop = GraphWeaponWorldRenderer.TopAltitude(heldComp);
            Check(saved != null && rifleTop > 0.008f && Math.Abs(savedY - probe.Y - rifleTop) < 0.0005f,
                $"The hands are reported at the rifle's top part ({savedY - probe.Y:0.0000} over its draw position, top part at {rifleTop:0.0000})");
            var handMesh = (UnityEngine.Mesh)AccessTools.Method(GenTypes.GetTypeInAnyAssembly("ShowMeYourHands.ShowMeYourHandsMain"), "GetMeshFromPawn")
                .Invoke(null, new object[] { holders[0], false });
            float smyhSize = Convert.ToSingle(AccessTools.Field(smyhSettings.GetType(), "BaseHandSize").GetValue(smyhSettings));
            var bodySizes = (System.Collections.IDictionary)AccessTools.Field(GenTypes.GetTypeInAnyAssembly("ShowMeYourHands.ShowMeYourHandsMain"), "pawnBodySizes").GetValue(null);
            float smyhHand = Convert.ToSingle(bodySizes[holders[0]]) * smyhSize;
            Check(handMesh != null && Math.Abs(handMesh.bounds.size.x - smyhHand * 0.6f) < 0.01f
                  && GripStyle("HDG_Grip_CClamp").handScale > 1f && GripStyle("HDG_Grip_CClamp").handScale <= 1.25f
                  && GripStyle("HDG_Grip_ForwardVertical").handScale > 1f && GripStyle("HDG_Grip_Underhand").handScale == 1f,
                $"Helod hands are drawn at 0.6 of Show Me Your Hands' size ({handMesh?.bounds.size.x:0.000} for {smyhHand:0.000}); C-clamp holds draw the support hand {GripStyle("HDG_Grip_CClamp").handScale}x");
            Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log), false);
            Find.CameraDriver.SetRootPosAndSize((spot + new IntVec3(1, 0, 0)).ToVector3Shifted(), 2.2f);
            yield return 30;
            Shot("map-held-hands.png");
            yield return 10;
            // The C-clamp MK18 in the second colonist's hands: its support hand is drawn larger, over the handguard.
            if (setupClamp.Grip.style == GripStyle("HDG_Grip_CClamp"))
            {
                holders[1].equipment.DestroyAllEquipment();
                holders[1].equipment.AddEquipment((ThingWithComps)setupClamp.parent);
                holders[1].stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(holders[1].Position + Rot4.West.FacingCell * 6),
                    holders[1].equipment.PrimaryEq.PrimaryVerb));
                yield return 30;
                Shot("map-held-hands-cclamp.png");
                yield return 10;
            }
        }

        // A reload clip moves the hands: the support hand follows the clip's hand, and leaves the rifle while the clip has
        // it off at the pouch; the firing hand rides the rifle as the clip tilts it.
        {
            GraphWeaponAnimDef clip = DefDatabase<GraphWeaponAnimDef>.AllDefs.FirstOrDefault(d => d.MovesHand(false) && d.Fits(heldComp.Frame));
            heldComp.TryGetHands(out System.Numerics.Vector2 restFiring, out System.Numerics.Vector2? restSupport);
            var sample = new GraphAnimSample { def = clip };
            sample.left = new GraphAnimSample.Hand { visible = true, position = new System.Numerics.Vector2(900f, 700f) };
            sample.weapon = new GraphAnimSample.Move { offset = new System.Numerics.Vector2(0f, -40f) };
            heldComp.RecordAnimSample(sample);
            heldComp.TryGetHands(out System.Numerics.Vector2 clipFiring, out System.Numerics.Vector2? clipSupport);
            System.Numerics.Vector2 expected = GraphWeaponWorldRenderer.CanvasToLocal(heldComp, GraphWeaponAnimPose.HandCanvas(sample, heldComp, sample.left));
            sample.left.visible = false;
            heldComp.TryGetHands(out _, out System.Numerics.Vector2? awaySupport);
            heldComp.RecordAnimSample(null);
            heldComp.TryGetHands(out System.Numerics.Vector2 afterFiring, out _);
            Check(clip != null && clipSupport.HasValue && System.Numerics.Vector2.Distance(clipSupport.Value, expected) < 0.001f
                  && clipFiring.Y > restFiring.Y + 0.01f && !awaySupport.HasValue && System.Numerics.Vector2.Distance(afterFiring, restFiring) < 0.0001f,
                $"During {clip?.defName} the support hand follows the clip ({clipSupport} for {expected}), is off the rifle while hidden, and the firing hand rises with the rifle ({restFiring.Y:0.000} -> {clipFiring.Y:0.000})");
        }
        // Bolt hold-open: the last round leaves the carrier on the bolt catch until an empty reload releases it.
        Check(Math.Abs(GraphWeaponAnimator.HoldOpenAt(0.2f) - GraphWeaponAnimator.RearStroke(0.2f)) < 1e-5f
              && Math.Abs(GraphWeaponAnimator.HoldOpenAt(0.95f) - GraphWeaponAnimator.HoldOpenTravel) < 1e-5f
              && Math.Abs(GraphWeaponAnimator.ReleaseAt(0f) - GraphWeaponAnimator.HoldOpenTravel) < 1e-5f && GraphWeaponAnimator.ReleaseAt(1f) < 1e-5f
              && GraphWeaponAnimator.ReleaseAt(0.3f) - GraphWeaponAnimator.ReleaseAt(0.4f) < GraphWeaponAnimator.ReleaseAt(0.6f) - GraphWeaponAnimator.ReleaseAt(0.7f),
            "The last cycle runs back fully and returns only to the bolt catch; a release accelerates home");
        heldComp.MagazineRounds = 0;
        heldComp.NotifyShot(holders[0].equipment.PrimaryEq.PrimaryVerb);
        for (int i = 0; i < 12; i++) Find.TickManager.DoSingleTick();
        GraphWeaponPose held = heldComp.CurrentPose();
        Check(heldComp.BoltHold.HeldOpen && Math.Abs(held.carrierTravel - GraphWeaponAnimator.HoldOpenTravel) < 1e-4f && held.hammerAngle < 1e-4f,
            $"Firing the last round locks the carrier back ({held.carrierTravel:0.00}, hammer {held.hammerAngle:0.0})");
        yield return 30;
        Shot("map-held-bolt-locked.png");
        yield return 10;
        GraphWeaponAnimDef emptyReload = GraphWeaponAnimPlayer.Choose(heldComp.Frame, GraphAnimKind.Reload, GraphAnimVariant.Empty, GraphStoppage.None);
        GraphWeaponAnimDef tacticalReload = GraphWeaponAnimPlayer.Choose(heldComp.Frame, GraphAnimKind.Reload, GraphAnimVariant.Tactical, GraphStoppage.None);
        GraphWeaponAnimDef idle = GraphWeaponAnimPlayer.Choose(heldComp.Frame, GraphAnimKind.Idle, GraphAnimVariant.Any, GraphStoppage.None);
        Check(emptyReload?.variant == GraphAnimVariant.Empty && tacticalReload?.variant == GraphAnimVariant.Tactical && idle != null
              && emptyReload.events.Any(e => e.name == "BoltRelease") && !tacticalReload.tracks.Any(t => t.channel == "handle"),
            $"An empty rifle gets an empty reload ({emptyReload?.defName}), a loaded one a tactical reload ({tacticalReload?.defName}) without charging, idles exist ({idle?.defName})");
        GraphWeaponAnimDef boltCatchReload = DefDatabase<GraphWeaponAnimDef>.GetNamed("HDGA_M4A1_ReloadEmptyRetention");
        GraphWeaponAnimPlayer.Play(heldComp, boltCatchReload);
        GraphAnimSample lockedSample = GraphWeaponAnimPlayer.Sample(heldComp, holders[0].equipment.Primary);
        Check(lockedSample?.carrier != null && Math.Abs(lockedSample.carrier.Value - GraphWeaponAnimator.HoldOpenTravel) < 1e-4f,
            "The empty reload starts with the carrier on the bolt catch");
        float releaseAt = boltCatchReload.events.First(e => e.name == "BoltRelease").t;
        heldComp.MagazineRounds = 30;
        int clipStart = Find.TickManager.TicksGame;
        int releaseTick = clipStart + (int)((releaseAt + 0.2f) * 60f) + 1;
        bool stillHeldBeforeRelease = true;
        while (Find.TickManager.TicksGame < releaseTick)
        {
            Find.TickManager.DoSingleTick();
            GraphAnimSample s = GraphWeaponAnimPlayer.Sample(heldComp, holders[0].equipment.Primary);
            if (Find.TickManager.TicksGame - clipStart < releaseAt * 60f - 1f && (s?.def != boltCatchReload || !heldComp.BoltHold.HeldOpen)) stillHeldBeforeRelease = false;
        }
        GraphAnimSample released = GraphWeaponAnimPlayer.Sample(heldComp, holders[0].equipment.Primary);
        Check(stillHeldBeforeRelease && !heldComp.BoltHold.HeldOpen && (released?.carrier ?? 0f) < 1e-4f,
            "Pressing the bolt catch in the clip releases the hold and the carrier closes");
        GraphWeaponAnimPlayer.Stop(heldComp);
        heldComp.MagazineRounds = null;
        // Retention reload: two magazines in the hand, each outlined on its own; the old one keeps its count.
        GraphWeaponAnimDef retention = DefDatabase<GraphWeaponAnimDef>.GetNamed("HDGA_M4A1_ReloadTacticalHold");
        heldComp.MagazineRounds = 7;
        GraphWeaponAnimPlayer.Play(heldComp, retention);
        float bothInHand = retention.events.First(e => e.name == "MagOut").t + 0.2f;
        int retentionStart = Find.TickManager.TicksGame;
        while (Find.TickManager.TicksGame < retentionStart + (int)(bothInHand * 60f)) Find.TickManager.DoSingleTick();
        GraphAnimSample twoMags = GraphWeaponAnimPlayer.Sample(heldComp, holders[0].equipment.Primary);
        GraphWeaponOutline.ClipOutline split = GraphWeaponOutline.ForClip(heldComp.Assembly, retention);
        Check(twoMags != null && twoMags.spares.TryGetValue("magazine", out GraphAnimSample.Move spareMag) && !spareMag.hidden
              && twoMags.slots.TryGetValue("magazine", out GraphAnimSample.Move oldMag) && !oldMag.hidden && oldMag.offset.Y > 0f
              && !twoMags.magazineFull && twoMags.MovesParts
              && split.still != null && split.parts.Any(part => part.kind == GraphWeaponOutline.ClipPartKind.Spare)
              && split.parts.Any(part => part.kind == GraphWeaponOutline.ClipPartKind.Slot && part.node.def.slot == "magazine"),
            $"The retention reload holds the old magazine (down {twoMags?.slots["magazine"].offset.Y:0} px) and the new one at once, each with its own outline");
        yield return 20;
        Shot("map-held-retention-reload.png");
        GraphWeaponAnimPlayer.Stop(heldComp);
        heldComp.MagazineRounds = null;
        // Idle checks start on their own once the holder stands drafted and waiting.
        Pawn idler = holders[0];
        idler.stances.SetStance(new Stance_Mobile());
        GraphWeaponAnimDef idlePlayed = null;
        for (int i = 0; i < 60 * 15 && idlePlayed == null; i++)
        {
            Find.TickManager.DoSingleTick();
            GraphWeaponAnimPlayer.Sample(heldComp, idler.equipment.Primary);
            if (GraphWeaponAnimPlayer.Playing(heldComp)?.kind == GraphAnimKind.Idle) idlePlayed = GraphWeaponAnimPlayer.Playing(heldComp);
        }
        Check(idlePlayed != null, $"A drafted, waiting holder plays an idle check within 15 s ({idlePlayed?.defName}, job {idler.CurJobDef?.defName})");
        GraphWeaponAnimPlayer.Stop(heldComp);
        // Live fire: a drafted pawn shoots a burst at a wall; flash, smoke and casings appear on the map.
        Pawn shooter = holders[0];
        Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog), shooter.Position + new IntVec3(6, 0, 0), map);
        var effects = map.GetComponent<MapComponent_GraphWeaponEffects>();
        Check(effects != null, "Map effect component exists");
        Verb verb = shooter.equipment.PrimaryEq.PrimaryVerb;
        shooter.stances.SetStance(new Stance_Mobile());
        Check(verb.TryStartCastOn(new LocalTargetInfo(wall)), "Shooter starts a burst at the wall");
        Find.TickManager.CurTimeSpeed = TimeSpeed.Normal;
        bool flashShot = false, smokeShot = false;
        int maxFlashes = 0, maxCasings = 0, quietFrames = 0;
        bool reportHeard = false;
        for (int frame = 0; frame < 900 && !(flashShot && smokeShot); frame++)
        {
            yield return 0;
            maxFlashes = Math.Max(maxFlashes, effects.ActiveFlashes);
            maxCasings = Math.Max(maxCasings, effects.ActiveCasings);
            if (Find.SoundRoot.oneShotManager.PlayingOneShots.Any(o => o.subDef?.parentDef?.defName == "HDG_GraphGunshot")) reportHeard = true;
            if (!flashShot && effects.ActiveFlashes > 0) { Shot("map-firing-flash.png"); flashShot = true; }
            else if (flashShot && effects.ActiveFlashes == 0 && ++quietFrames == 20)
            { Shot("map-firing-smoke.png"); smokeShot = true; }
        }
        Find.TickManager.Pause();
        Check(reportHeard, "Shots play the synthesized report through the game's one-shot sound pipeline");
        Check(GraphBulletCrack.Played > 0, $"Supersonic shots play the crack along the trajectory ({GraphBulletCrack.Played} cracks)");
        Check(maxFlashes > 0 && effects.ActiveSmoke > 0 && maxCasings > 0,
            $"Firing on the map plays generated flash and smoke and ejects casings (peak {maxFlashes} flashes, {maxCasings} casings)");
        yield return 10;
        wall.Destroy();
        foreach (Pawn pawn in holders) pawn.Destroy();
        foreach (Thing thing in ground) thing.Destroy();

        // Ordinary guns and turret guns with real-world settings.
        foreach (int wait in GunfireChecks(map, spot)) yield return wait;
        // The LANCE LRA-7, a future weapon with its own lore-based shot.
        foreach (int wait in LauncherChecks(map, spot)) yield return wait;
        foreach (int wait in BipodChecks(map, spot)) yield return wait;
        foreach (int wait in SupportChecks(map, spot)) yield return wait;
        foreach (int wait in PumpChecks(map, spot)) yield return wait;
        foreach (int wait in AccessoryChecks(map, spot)) yield return wait;
        foreach (int wait in BeltGunChecks(map, spot)) yield return wait;
        foreach (int wait in LanceChecks(map, spot)) yield return wait;
        // Slings, sleepers' guns, rain and shimmer.
        foreach (int wait in CarryChecks(map, spot)) yield return wait;

        // Window: factory M4A1, mid-cycle in slow motion, and the swapped long-barrel carbine.
        Thing shown = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon")), map.Center, map);
        var shownComp = shown.TryGetComp<CompGraphModularWeapon>();
        Check(shownComp.CompGetGizmosExtra().OfType<Command_Action>().Any(), "Development mode offers the bench-free modding shortcut");
        Prefs.DevMode = false;
        Check(!shownComp.CompGetGizmosExtra().OfType<Command_Action>().Any(), "Outside development mode the rifle is modified only at the weapon bench");
        Prefs.DevMode = true;
        foreach (int wait in BenchChecks(map, map.Center + new IntVec3(0, 0, -8))) yield return wait;
        var dialog = new Dialog_GraphModularWeapon(shownComp);
        Find.WindowStack.Add(dialog);
        yield return 60;
        Shot("window-factory.png");
        yield return 20;
        dialog.SlowMotion = true;
        dialog.Fire();
        yield return 30;
        Shot("window-firing.png");
        yield return 20;
        Check(dialog.Animator.ShotsFired > 0, "Firing in the window cycles the rifle (" + dialog.Animator.ShotsFired + " shots so far)");
        dialog.Close();
        yield return 2;
        // An M16A4 keeping its carrying handle, with the sight and magnifier ahead on the handguard rail.
        Thing shownTop = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M16A4_Weapon")), map.Center + IntVec3.West, map);
        var shownTopComp = shownTop.TryGetComp<CompGraphModularWeapon>();
        List<GraphWeaponPartDef> forward = GraphWeaponAssembly.Install(shownTopComp.Parts.ToList(), Part("HDG_AR15_Optic_EXPS3"), shownTopComp.PartSteps,
            out _, out _, out _, out Dictionary<string, int> forwardSteps);
        forward = GraphWeaponAssembly.Install(forward, Part("HDG_AR15_Magnifier_G33"), forwardSteps, out _, out _, out _, out forwardSteps);
        shownTopComp.SetParts(forward, forwardSteps);
        dialog = new Dialog_GraphModularWeapon(shownTopComp);
        Find.WindowStack.Add(dialog);
        yield return 60;
        dialog.SelectSlot("optic");
        yield return 20;
        Shot("window-optic-handguard.png");
        yield return 20;
        dialog.Close();
        yield return 2;
        shownTop.Destroy();
        Thing shownMk18 = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_MK18_Weapon")), map.Center + IntVec3.East, map);
        dialog = new Dialog_GraphModularWeapon(shownMk18.TryGetComp<CompGraphModularWeapon>());
        Find.WindowStack.Add(dialog);
        yield return 60;
        Shot("window-mk18.png");
        yield return 20;
        dialog.SlowMotion = true;
        dialog.Fire();
        yield return 34;
        Shot("window-mk18-firing.png");
        yield return 20;
        dialog.SlowMotion = false;
        // The window animates in real time, so wait on its state rather than a frame count.
        for (int i = 0; i < 3000 && dialog.Working; i++) yield return 1;

        // Inspection poses: selecting a slot moves or fades the parts covering it.
        var mk18Shown = shownMk18.TryGetComp<CompGraphModularWeapon>();
        // The parts tree lists each rail with the parts clamped to it beneath; its catalog adds to the rail.
        List<string> treeRows = dialog.VisibleSlots.ToList();
        int bottomRow = treeRows.IndexOf("rail_handguard_bottom");
        Check(bottomRow >= 0 && bottomRow + 1 < treeRows.Count && treeRows[bottomRow + 1] == "HDG_AR15_Foregrip_TDVG"
              && !treeRows.Contains("foregrip"),
            "The tree shows the bottom rail with the foregrip under it: " + string.Join(", ", treeRows));
        // Tile states here are about the rail, not research.
        bool godMode = DebugSettings.godMode;
        DebugSettings.godMode = true;
        dialog.SelectSlot("rail_handguard_bottom");
        var railTiles = dialog.CatalogTiles;
        GraphCatalogTile lightTile = railTiles.FirstOrDefault(t => t.part == Part("HDG_AR15_Light_M600_Bottom"));
        Check(railTiles[0].status == GraphTileStatus.NothingToRemove && railTiles.Any(t => t.part == Part("HDG_AR15_Foregrip_TDVG") && t.status == GraphTileStatus.Installed)
              && lightTile != null && lightTile.status == GraphTileStatus.Fits && lightTile.next.Contains(Part("HDG_AR15_Foregrip_TDVG")),
            "The bottom rail's catalog adds a light beside the installed foregrip: " + string.Join(", ", railTiles.Select(t => (t.part?.defName ?? "remove") + " " + t.status)));
        Check(dialog.ClickTile(lightTile) && dialog.SelectedSlot == "HDG_AR15_Light_M600_Bottom" && mk18Shown.Assembly.OnRail("rail_handguard_bottom").Count == 2,
            "Adding the light keeps the foregrip and selects the light to slide it along the rail");
        yield return 30;
        Shot("window-mk18-bottom-rail.png");
        yield return 10;
        Check(dialog.RailMapVisible && dialog.RailMap.faces.Count == 3 && dialog.RailMap.MountOf(mk18Shown.Assembly.InSlot("HDG_AR15_Light_M600_Bottom")) != null,
            "Selecting the light opens the rail map with the rifle's three rail faces");
        GraphRailOption shownTopRail = mk18Shown.RailOptions("HDG_AR15_Light_M600_Bottom").FirstOrDefault(o => o.Track == "hg_top");
        Check(shownTopRail != null && dialog.MovePartToRail("HDG_AR15_Light_M600_Bottom", shownTopRail, null)
              && dialog.SelectedSlot == "HDG_AR15_Light_M600_Top" && mk18Shown.Assembly.InSlot("HDG_AR15_Light_M600_Top")?.PositionLink.socket.railTrack == "hg_top",
            "Moving the light to the top rail from the window swaps in its top version and keeps it selected");
        yield return 30;
        Shot("window-rail-map.png");
        yield return 10;
        Check(dialog.Undo() && mk18Shown.Assembly.InSlot("HDG_AR15_Light_M600_Bottom") != null && mk18Shown.Parts.All(p => p != Part("HDG_AR15_Light_M600_Top")),
            "Undo puts the light back under the bottom rail");
        dialog.SelectSlot("HDG_AR15_Light_M600_Bottom");
        yield return 2;
        Check(dialog.ClickTile(dialog.CatalogTiles[0]) && dialog.SelectedSlot == "rail_handguard_bottom"
              && mk18Shown.Assembly.OnRail("rail_handguard_bottom").Select(n => n.def).SequenceEqual(new[] { Part("HDG_AR15_Foregrip_TDVG") }),
            "Removing the light leaves the foregrip and goes back to the rail");
        DebugSettings.godMode = godMode;
        dialog.SelectSlot("muzzle");
        for (int i = 0; i < 3000 && dialog.PoseProgress("muzzle") < 1f; i++) yield return 1;
        yield return 2;
        Shot("window-inspect-muzzle.png");
        yield return 20;
        float canFront = PartMinX(mk18Shown.Assembly.InSlot("suppressor")) + dialog.InspectOffset("suppressor").X;
        float hiderEnd = PartMaxX(mk18Shown.Assembly.InSlot("muzzle"));
        Check(canFront >= hiderEnd + 20f && Math.Abs(dialog.InspectOffset("muzzle").X) < 0.5f,
            $"Inspecting the flash hider slides the suppressor forward clear of it (gap {canFront - hiderEnd:0} px)");
        dialog.SelectSlot("buffer");
        for (int i = 0; i < 3000 && (dialog.PoseProgress("buffer") < 1f || dialog.PoseProgress("muzzle") > 0f); i++) yield return 1;
        yield return 2;
        Shot("window-inspect-buffer.png");
        yield return 20;
        float bufferFront = PartMaxX(mk18Shown.Assembly.InSlot("buffer")) + dialog.InspectOffset("buffer").X;
        float bufferRear = PartMinX(mk18Shown.Assembly.InSlot("buffer")) + dialog.InspectOffset("buffer").X;
        float receiverRear = Math.Min(PartMinX(mk18Shown.Assembly.InSlot("lower_receiver")), PartMinX(mk18Shown.Assembly.InSlot("upper_receiver")));
        float tubeFront = PartMaxX(mk18Shown.Assembly.InSlot("buffer_tube")) + dialog.InspectOffset("buffer_tube").X;
        Check(bufferFront <= receiverRear - 10f && tubeFront <= bufferRear - 20f
              && dialog.InspectOpacity("buffer_tube") > 0.99f
              && Math.Abs(dialog.InspectOffset("stock").X - dialog.InspectOffset("buffer_tube").X) < 0.5f
              && Math.Abs(dialog.InspectOffset("bolt_carrier").X) < 0.5f
              && Math.Abs(dialog.InspectOffset("suppressor").X) < 0.5f,
            $"Inspecting the buffer eases it out of the receiver and slides the tube and stock back off it " +
            $"(buffer {dialog.InspectOffset("buffer").X:0} px, tube {dialog.InspectOffset("buffer_tube").X:0} px, carrier stays)");
        dialog.SelectSlot("buffer_tube");
        for (int i = 0; i < 3000 && (dialog.PoseProgress("buffer_tube") < 1f || dialog.PoseProgress("buffer") > 0f); i++) yield return 1;
        float stockFront = PartMaxX(mk18Shown.Assembly.InSlot("stock")) + dialog.InspectOffset("stock").X;
        Check(stockFront <= PartMinX(mk18Shown.Assembly.InSlot("buffer_tube")) - 20f && Math.Abs(dialog.InspectOffset("buffer_tube").X) < 0.5f,
            "Inspecting the buffer tube slides the stock back off it");
        dialog.SelectSlot("bolt_carrier");
        for (int i = 0; i < 3000 && (dialog.PoseProgress("bolt_carrier") < 1f || dialog.PoseProgress("buffer_tube") > 0f); i++) yield return 1;
        float demoTravel = 0f;
        for (int i = 0; i < 3000 && dialog.CurrentCarrierTravel < 0.45f; i++) yield return 1;
        demoTravel = dialog.CurrentCarrierTravel;
        Shot("window-inspect-bolt.png");
        yield return 20;
        Check(dialog.InspectOpacity("upper_receiver") < 0.25f && demoTravel >= 0.45f && dialog.Animator.ShotsFired > 0,
            $"Inspecting the bolt carrier fades the upper receiver and holds the carrier part way back (travel {demoTravel:0.00})");
        Check(Math.Abs(dialog.CurrentCarrierTravel - demoTravel) < 0.02f, "The carrier stays back while the bolt part stays selected");
        dialog.SelectSlot("barrel");
        for (int i = 0; i < 3000 && dialog.CurrentCarrierTravel > 0.001f; i++) yield return 1;
        Check(dialog.CurrentCarrierTravel < 0.001f, "The carrier runs forward again when the bolt part is let go");
        for (int i = 0; i < 3000 && dialog.PoseProgress("barrel") < 1f; i++) yield return 1;
        Check(dialog.InspectOpacity("handguard") < 0.25f && dialog.InspectOpacity("upper_receiver") > 0.99f,
            "Inspecting the barrel fades the rail");
        dialog.SelectSlot("magazine");
        for (int i = 0; i < 3000 && dialog.PoseProgress("magazine") < 1f; i++) yield return 1;
        GraphPartNode magazineNode = mk18Shown.Assembly.InSlot("magazine");
        float magazineHeight = magazineNode.def.layers.Max(l => l.offset.y + l.size.y) - magazineNode.def.layers.Min(l => l.offset.y);
        Check(Math.Abs(dialog.InspectOffset("magazine").Y - magazineHeight * 0.7f) < 1f && Math.Abs(dialog.InspectOffset("magazine").X) < 0.5f,
            $"Inspecting the magazine drops it well clear of the well ({dialog.InspectOffset("magazine").Y:0} px)");
        dialog.SelectSlot("stock");
        dialog.PreviewCandidate(Part("HDG_AR15_Stock_M4"));
        yield return 10;
        Shot("window-inspect-candidate.png");
        yield return 20;
        Check(dialog.ShownCandidate == Part("HDG_AR15_Stock_M4"), "A hovered catalog part is drawn see-through where it would be installed");
        dialog.PreviewCandidate(null);
        yield return 4;
        Check(dialog.ShownCandidate == null, "The see-through part goes when the mouse leaves the row");
        dialog.SelectSlot("trigger_group");
        for (int i = 0; i < 3000 && (dialog.PoseProgress("trigger_group") < 1f || dialog.PoseProgress("magazine") > 0f); i++) yield return 1;
        float demoTrigger = 0f;
        for (int i = 0; i < 3000 && demoTrigger < 10f; i++) { demoTrigger = Math.Max(demoTrigger, dialog.CurrentTriggerAngle); yield return 1; }
        Shot("window-inspect-trigger.png");
        yield return 20;
        Check(dialog.InspectOpacity("lower_receiver") < 0.25f && Math.Abs(dialog.InspectOffset("magazine").Y) < 0.5f && demoTrigger >= 10f,
            $"Inspecting the trigger group fades the lower receiver, puts the magazine back and pulls the trigger once ({demoTrigger:0}°)");
        for (int i = 0; i < 3000 && dialog.CurrentTriggerAngle > 0f; i++) yield return 1;
        yield return 30;
        int shotsBefore = dialog.Animator.ShotsFired;
        dialog.Fire();
        for (int i = 0; i < 3000 && dialog.Animator.ShotsFired == shotsBefore; i++) yield return 1;
        Check(dialog.Animator.ShotsFired > shotsBefore && dialog.InspectOpacity("lower_receiver") < 0.25f,
            "The trigger pose stays while the rifle fires");
        for (int i = 0; i < 3000 && dialog.Working; i++) yield return 1;
        dialog.SelectSlot("muzzle");
        for (int i = 0; i < 3000 && dialog.PoseProgress("muzzle") < 1f; i++) yield return 1;
        shotsBefore = dialog.Animator.ShotsFired;
        dialog.Fire();
        yield return 1;
        Check(dialog.Animator.ShotsFired == shotsBefore && dialog.InspectOffset("suppressor").X > 1f,
            "With the suppressor slid off, firing waits for the rifle to reassemble");
        for (int i = 0; i < 3000 && dialog.Animator.ShotsFired == shotsBefore; i++) yield return 1;
        Check(dialog.Animator.ShotsFired > shotsBefore && dialog.PoseProgress("muzzle") == 0f,
            $"The held shot fires once the suppressor is back on (shots {shotsBefore} -> {dialog.Animator.ShotsFired}, muzzle pose {dialog.PoseProgress("muzzle"):0.00}, rounds {dialog.Animator.RoundsLoaded}, stoppage {dialog.Animator.Stoppage}, working {dialog.Working}, exploded {dialog.ExplodeProgress:0.00})");
        for (int i = 0; i < 3000 && dialog.Working; i++) yield return 1;
        dialog.Close();
        shownMk18.Destroy();
        yield return 2;
        // Window layout: parts tree grouped by Def data, image-tile catalog, stat deltas, undo, zoom.
        Thing catalogRifle = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon")), map.Center + IntVec3.North, map);
        var catalogComp = catalogRifle.TryGetComp<CompGraphModularWeapon>();
        dialog = new Dialog_GraphModularWeapon(catalogComp);
        Find.WindowStack.Add(dialog);
        yield return 30;
        Check(dialog.GroupKeys.SequenceEqual(new[] { "lower", "upper", "barrel", "rail", "ammo" })
              && dialog.SlotsIn("ammo").SequenceEqual(new[] { Dialog_GraphModularWeapon.AmmoSlot })
              && dialog.SlotsIn("lower").First() == "lower_receiver" && dialog.SelectedSlot == "lower_receiver",
            "The parts tree groups slots by the frame's slotGroups: " + string.Join(", ", dialog.GroupKeys));
        dialog.Search = "HDG_Slot_stock".Translate();
        Check(dialog.VisibleSlots.SequenceEqual(new[] { "stock" }), "Searching the tree for '" + dialog.Search + "' leaves only the stock");
        dialog.Search = "";
        dialog.SetGroupCollapsed("rail", true);
        Check(!dialog.VisibleSlots.Contains("carry_handle") && dialog.VisibleSlots.Contains("barrel"), "Folding a group hides its slots");
        dialog.SetGroupCollapsed("rail", false);

        dialog.SelectSlot("buffer_tube");
        var tubeTiles = dialog.CatalogTiles;
        GraphWeaponPartDef tube = catalogComp.Assembly.InSlot("buffer_tube").def;
        GraphWeaponAssembly.Remove(catalogComp.Parts.ToList(), tube, out var tubeDrops);
        Check(tubeTiles[0].status == GraphTileStatus.Remove && tubeTiles[0].removes == tube && tubeTiles[0].dropCount == tubeDrops.Count && tubeDrops.Count >= 3
              && tubeTiles.Skip(1).All(t => t.part != null && t.part.slot == "buffer_tube") && tubeTiles.Any(t => t.status == GraphTileStatus.Installed),
            $"The first catalog tile removes the buffer tube and counts the {tubeTiles[0].dropCount} parts that come off; the rest are buffer tubes");
        // Fit, not research, decides these tiles.
        bool catalogGod = DebugSettings.godMode;
        DebugSettings.godMode = true;
        dialog.SelectSlot("barrel");
        var barrelTile = dialog.CatalogTiles.First(t => t.part == Part("HDG_AR15_Barrel_20A2"));
        Check(barrelTile.status == GraphTileStatus.Loose && barrelTile.next != null, $"The rifle barrel's tile says it fits loosely ({barrelTile.status})");
        dialog.SelectSlot("handguard");
        Check(dialog.CatalogTiles.All(t => t.part != Part("HDG_AR15_Handguard_RIS2")),
            "The free-floating RIS II rail is not offered on the front sight block carbine: it needs a low-profile gas block");
        dialog.SelectSlot("stock");
        Check(dialog.CatalogTiles.Where(t => t.part != null).All(t => t.part != Part("HDG_AR15_Stock_A1") && t.part != Part("HDG_AR15_Stock_A2")),
            "Fixed rifle stocks without a matching socket are hidden from the carbine stock catalog");
        Check(dialog.SetSelectedPartStep(-3) && catalogComp.Assembly.InSlot("stock").step == -3 && Math.Abs(catalogComp.Assembly.InSlot("stock").shift.X + 108f) < 0.5f,
            $"Carbine stock snaps to discrete buffer-tube positions (-3 = {catalogComp.Assembly.InSlot("stock").shift.X:0} px, 36 px a detent)");
        Check(!dialog.SetSelectedPartStep(-6) && catalogComp.Assembly.InSlot("stock").step == -3,
            "Carbine stock cannot move past the 6th buffer-tube detent");
        dialog.SetSelectedPartStep(0);
        // Moving the stock is undoable, one detent change at a time.
        Check(dialog.UndoCount == 2 && dialog.Undo() && catalogComp.Assembly.InSlot("stock").step == -3
              && dialog.Undo() && catalogComp.Assembly.InSlot("stock").step == 0 && dialog.UndoCount == 0,
            "Undo slides the stock back along the buffer tube one move at a time");
        dialog.SelectSlot(Dialog_GraphModularWeapon.AmmoSlot);
        // The 5.56 cartridges fit the carbine's bore; the other calibres show as needing a conversion.
        var ammoTiles = dialog.CatalogTiles;
        var boreTiles = ammoTiles.Where(t => t.status != GraphTileStatus.NoMount).ToList();
        Check(ammoTiles.All(t => t.ammo != null) && boreTiles.Count == 9 && boreTiles.All(t => t.ammo.defName.StartsWith("HD_Ammunition_556"))
              && boreTiles.Count(t => t.status == GraphTileStatus.AmmoLoaded) == 1 && ammoTiles.Count > boreTiles.Count,
            $"The ammunition slot's catalog shows the nine 5.56 cartridges, one loaded, and {ammoTiles.Count - boreTiles.Count} other calibres that need a conversion");
        DebugSettings.godMode = catalogGod;
        yield return 20;
        Shot("window-catalog-ammo.png");
        yield return 20;

        // Hovering a tile: see-through part on the rifle and deltas beside the stats.
        dialog.SelectSlot("barrel");
        dialog.PreviewCandidate(Part("HDG_AR15_Barrel_20A2"));
        for (int i = 0; i < 3000 && dialog.ShownDeltas.Count < 5; i++) yield return 1;
        yield return 4;
        Shot("window-catalog-hover.png");
        yield return 20;
        var deltas = dialog.ShownDeltas;
        Check(new[] { "mass", "rpm", "flash", "smoke", "reliability" }.All(deltas.ContainsKey) && dialog.ShownCandidate == Part("HDG_AR15_Barrel_20A2")
              && deltas["mass"] > 0f && Math.Abs(deltas["mass"] - (dialog.PreviewStats.MassKg - catalogComp.Performance.MassKg)) < 0.001f
              && deltas["flash"] < 0f && deltas["reliability"] < 0f,
            $"Hovering the rifle barrel draws it see-through and shows the stat changes (mass {deltas["mass"]:+0.00}, rpm {deltas["rpm"]:+0}, flash {deltas["flash"]:+0.00}, smoke {deltas["smoke"]:+0.00}, reliability {deltas["reliability"]:+0.00}%)");
        dialog.PreviewCandidate(null);
        for (int i = 0; i < 3000 && dialog.ShownDeltas.Count > 0; i++) yield return 1;
        Check(dialog.ShownDeltas.Count == 0 && dialog.PreviewStats == null, "The stat changes go when the mouse leaves the tile");
        // Setup lines: the hovered tile's change of hold and role, the role picker and the hand marker.
        dialog.SelectSlot("magazine");
        dialog.SelectSlot("magazine");
        GraphCatalogTile drumTile = dialog.CatalogTiles.FirstOrDefault(t => t.part == Part("HDG_AR15_Magazine_Surefire60"));
        if (drumTile?.status == GraphTileStatus.PartResearch)
        {
            // The drum waits on research; god mode lets the tile be worked out as for an unlocked part.
            bool god = DebugSettings.godMode;
            DebugSettings.godMode = true;
            dialog.SelectSlot("buffer_tube");
            _ = dialog.CatalogTiles;
            dialog.SelectSlot("magazine");
            drumTile = dialog.CatalogTiles.FirstOrDefault(t => t.part == Part("HDG_AR15_Magazine_Surefire60"));
            DebugSettings.godMode = god;
        }
        Check(drumTile?.setupChange != null && drumTile.setupChange.Contains(RoleDef("HDG_Role_SquadSupport").label),
            $"The 60-round magazine's tile says it turns the carbine into a squad support build ({drumTile?.status}):" + drumTile?.setupChange);
        dialog.PreviewCandidate(Part("HDG_AR15_Magazine_Surefire60"));
        for (int i = 0; i < 3000 && dialog.PreviewRole == null; i++) yield return 1;
        Check(dialog.PreviewRole == RoleDef("HDG_Role_SquadSupport") && dialog.PreviewGrip?.style == catalogComp.Grip.style,
            "Hovering the drum shows the role it would give beside the setup lines: " + dialog.PreviewRole?.defName);
        dialog.PreviewCandidate(null);
        for (int i = 0; i < 3000 && dialog.PreviewRole != null; i++) yield return 1;
        dialog.ShowSupportHand = true;
        yield return 6;
        Shot("window-setup-hand.png");
        yield return 10;
        dialog.ShowSupportHand = false;
        dialog.SelectSlot("buffer_tube");
        dialog.PreviewRemove(tube);
        for (int i = 0; i < 3000 && !dialog.ShownDeltas.ContainsKey("mass"); i++) yield return 1;
        yield return 4;
        Shot("window-catalog-remove.png");
        yield return 20;
        Check(dialog.ShownDeltas["mass"] < 0f && !dialog.PreviewStats.CanFire,
            $"Hovering the remove tile shows the mass it takes off ({dialog.ShownDeltas["mass"]:+0.00} kg) and that the rifle could not fire");
        dialog.PreviewRemove(null);

        // Undo: removing, gas and ammunition come back one step at a time.
        List<GraphWeaponPartDef> factoryParts = catalogComp.Parts.ToList();
        Check(dialog.UndoCount == 0 && dialog.ClickTile(dialog.CatalogTiles[0]) && catalogComp.Assembly.InSlot("buffer_tube") == null
              && catalogComp.Parts.Count == factoryParts.Count - tubeDrops.Count && dialog.UndoCount == 1,
            "Clicking the remove tile takes the buffer tube and its dependants off");
        yield return 20;
        Shot("window-removed.png");
        yield return 20;
        Check(dialog.Undo() && catalogComp.Parts.OrderBy(p => p.defName).SequenceEqual(factoryParts.OrderBy(p => p.defName)) && dialog.UndoCount == 0,
            "Undo puts the buffer tube and everything that came off with it back");
        FitAdjustableGasBlock(catalogComp);
        dialog.SetGasSetting(1.3f);
        dialog.SetGasSetting(1.35f);
        Check(dialog.UndoCount == 2 && dialog.Undo() && Math.Abs(catalogComp.GasSetting - 1.3f) < 0.001f && dialog.Undo() && Math.Abs(catalogComp.GasSetting - 1f) < 0.001f,
            "Undo steps the gas setting back");
        catalogComp.SetParts(factoryParts);
        for (int i = 0; i < 3000 && dialog.Working; i++) yield return 1;
        ThingDef factoryAmmo = catalogComp.Ammo;
        Check(dialog.ChangeAmmo(Def<ThingDef>("HD_Ammunition_556MK262_Ammo")), "Loading Mk262 for the undo check");
        for (int i = 0; i < 3000 && dialog.Working; i++) yield return 1;
        Check(dialog.Undo(), "Undo takes the cartridge change back");
        for (int i = 0; i < 3000 && (dialog.Working || catalogComp.Ammo != factoryAmmo); i++) yield return 1;
        Check(catalogComp.Ammo == factoryAmmo && !dialog.Undo(), "Undo loads the previous cartridge again, and nothing is left to undo");

        // Slot boxes: the selected part, the part it hangs from, and the parts mounted directly on it.
        dialog.SelectSlot("upper_receiver");
        for (int i = 0; i < 3000 && !dialog.SlotBoxes.Any(box => box.kind == GraphSlotBoxKind.Focus && box.slot == "upper_receiver"); i++) yield return 1;
        var boxes = dialog.SlotBoxes;
        GraphPartNode upper = catalogComp.Assembly.InSlot("upper_receiver");
        var directChildren = catalogComp.Assembly.Supported.Where(n => n.links.Any(l => l.provider == upper)).Select(n => n.def.slot).ToList();
        var childBoxes = boxes.Where(box => box.kind == GraphSlotBoxKind.Child).ToList();
        float previewWidth = dialog.PreviewArea.width, previewHeight = dialog.PreviewArea.height;
        bool overlap = false;
        for (int a = 0; a < boxes.Count; a++)
            for (int b = a + 1; b < boxes.Count; b++)
                if (boxes[a].rect.x < boxes[b].rect.xMax && boxes[b].rect.x < boxes[a].rect.xMax
                    && boxes[a].rect.y < boxes[b].rect.yMax && boxes[b].rect.y < boxes[a].rect.yMax) overlap = true;
        Check(boxes.Count(box => box.kind == GraphSlotBoxKind.Focus) == 1
              && boxes.Single(box => box.kind == GraphSlotBoxKind.Parent).slot == "lower_receiver"
              && directChildren.All(s => childBoxes.Any(box => box.slot == s && box.part != null))
              && childBoxes.All(box => box.part == null || directChildren.Contains(box.slot))
              && !boxes.Any(box => box.slot == "stock" || box.slot == "pistol_grip" || box.slot == "muzzle")
              && !overlap && boxes.All(box => box.rect.x >= 0f && box.rect.xMax <= previewWidth && box.rect.y >= 0f && box.rect.yMax <= previewHeight - 30f),
            $"With the upper receiver selected the boxes show it, the lower receiver above it and only what is mounted on it ({string.Join(", ", childBoxes.Select(box => box.slot + (box.part == null ? " (free)" : "")))})");
        yield return 10;
        Shot("window-slot-boxes.png");
        yield return 20;
        dialog.SelectSlot("magazine");
        for (int i = 0; i < 3000 && !dialog.SlotBoxes.Any(box => box.kind == GraphSlotBoxKind.Focus && box.slot == "magazine"); i++) yield return 1;
        Check(dialog.SlotBoxes.Any(box => box.kind == GraphSlotBoxKind.Child && box.slot == Dialog_GraphModularWeapon.AmmoSlot)
              && dialog.SlotBoxes.Count(box => box.kind == GraphSlotBoxKind.Child) == 1,
            "With the magazine selected its only child box is the ammunition");
        dialog.ClickSlotBox("stock");
        dialog.PreviewCandidate(Part("HDG_AR15_Stock_B5"));
        for (int i = 0; i < 3000 && dialog.ShownDeltas.Count < 5; i++) yield return 1;
        Check(dialog.OpenSlotMenu == "stock" && dialog.SelectedSlot == "stock" && dialog.ShownCandidate == Part("HDG_AR15_Stock_B5")
              && dialog.SlotBoxes.Any(box => box.kind == GraphSlotBoxKind.Focus && box.slot == "stock")
              && dialog.SlotBoxes.Any(box => box.kind == GraphSlotBoxKind.Parent && box.slot == "buffer_tube"),
            "Clicking the stock's box selects it (the boxes move to the stock and its buffer tube) and opens its list; hovering an entry shows it on the rifle");
        yield return 6;
        Shot("window-slot-menu.png");
        yield return 20;
        dialog.PreviewCandidate(null);
        dialog.ClickSlotBox("stock");
        Check(dialog.OpenSlotMenu == null, "Clicking the open box again closes its list");
        dialog.ShowSlotBoxes = false;
        Check(dialog.SlotBoxes.Count == 0, "The slot box toggle hides the boxes");
        dialog.ShowSlotBoxes = true;

        // Preview camera: zoom and pan, then the reset button fits the rifle again.
        for (int i = 0; i < 3; i++) dialog.ZoomView(1.15f);
        dialog.PanView(new System.Numerics.Vector2(120f, 30f));
        yield return 4;
        Check(dialog.ViewZoom > 1.5f && dialog.ViewScale > dialog.FitScale * 1.45f && dialog.ViewPan.X > 0f,
            $"Zooming and panning move the preview (zoom x{dialog.ViewZoom:0.00}, scale {dialog.ViewScale / dialog.FitScale:0.00} of the fit)");
        yield return 16;
        Shot("window-zoomed.png");
        yield return 20;
        dialog.ResetView();
        for (int i = 0; i < 3000 && Math.Abs(dialog.ViewScale / dialog.FitScale - 1f) > 0.005f; i++) yield return 1;
        Check(dialog.ViewZoom == 1f && dialog.ViewPan == System.Numerics.Vector2.Zero && Math.Abs(dialog.ViewScale / dialog.FitScale - 1f) <= 0.005f,
            "Reset view returns to the fitted rifle");

        // Exploded view: every part apart from the others, back together to fire, apart again.
        dialog.SelectSlot("upper_receiver");
        dialog.Exploded = true;
        for (int i = 0; i < 3000 && dialog.ExplodeProgress < 1f; i++) yield return 1;
        var spread = catalogComp.Assembly.Supported.Select(n => (slot: n.def.slot,
            min: new Vector2(n.def.layers.Min(l => l.offset.x) + n.shift.X + dialog.InspectOffset(n.def.slot).X, n.def.layers.Min(l => l.offset.y) + n.shift.Y + dialog.InspectOffset(n.def.slot).Y),
            max: new Vector2(n.def.layers.Max(l => l.offset.x + l.size.x) + n.shift.X + dialog.InspectOffset(n.def.slot).X, n.def.layers.Max(l => l.offset.y + l.size.y) + n.shift.Y + dialog.InspectOffset(n.def.slot).Y))).ToList();
        var touching = new List<string>();
        for (int a = 0; a < spread.Count; a++)
            for (int b = a + 1; b < spread.Count; b++)
                if (spread[a].min.x < spread[b].max.x && spread[b].min.x < spread[a].max.x && spread[a].min.y < spread[b].max.y && spread[b].min.y < spread[a].max.y)
                    touching.Add(spread[a].slot + "/" + spread[b].slot);
        Check(touching.Count == 0 && spread.Count == catalogComp.Assembly.Supported.Count(),
            $"The exploded view pulls all {spread.Count} parts apart so no two overlap" + (touching.Count > 0 ? ": " + string.Join(", ", touching) : ""));
        yield return 16;
        Shot("window-exploded.png");
        yield return 20;
        int explodedShots = dialog.Animator.ShotsFired;
        dialog.Fire();
        for (int i = 0; i < 3000 && dialog.Animator.ShotsFired == explodedShots; i++) yield return 1;
        Check(dialog.Animator.ShotsFired > explodedShots && dialog.ExplodeProgress < 0.01f, "Firing in the exploded view reassembles the rifle first");
        for (int i = 0; i < 3000 && (dialog.Working || dialog.ExplodeProgress < 1f); i++) yield return 1;
        Check(dialog.ExplodeProgress >= 1f, "After firing the parts come apart again");
        dialog.Exploded = false;
        for (int i = 0; i < 3000 && dialog.ExplodeProgress > 0f; i++) yield return 1;
        Check(dialog.ExplodeProgress == 0f && !dialog.Working,
            "Turning the exploded view off puts the rifle back together");
        dialog.Close();
        catalogRifle.Destroy();
        yield return 2;
        // Docking: panels move between zones by their title, share a zone as tabs, resize and fold,
        // and the layout is saved in the mod settings for every graph rifle.
        Thing dockRifle = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon")), map.Center + IntVec3.North, map);
        var dockComp = dockRifle.TryGetComp<CompGraphModularWeapon>();
        dialog = new Dialog_GraphModularWeapon(dockComp);
        Find.WindowStack.Add(dialog);
        yield return 10;
        GraphModdingLayout layout = dialog.Layout;
        Check(layout.IsDefault && layout.ZoneOf(GraphPanel.Tree) == GraphDockZone.Left && layout.ZoneOf(GraphPanel.Stats) == GraphDockZone.Right
              && layout.ZoneOf(GraphPanel.Catalog) == GraphDockZone.Bottom
              && Math.Abs(dialog.ZoneRect(GraphDockZone.Left).width - GraphModdingLayout.DefaultLeft) < 0.5f
              && Math.Abs(dialog.ZoneRect(GraphDockZone.Bottom).height - GraphModdingLayout.DefaultBottom) < 0.5f,
            $"The window opens in the fixed layout (left {dialog.ZoneRect(GraphDockZone.Left).width:0}, right {dialog.ZoneRect(GraphDockZone.Right).width:0}, bottom {dialog.ZoneRect(GraphDockZone.Bottom).height:0} px)");
        float centreWidth = dialog.CentreRect.width;
        dialog.SimulateDrag(GraphPanel.Tree, dialog.DropPoint(GraphDockZone.Right));
        for (int i = 0; i < 3000 && dialog.DropTarget != GraphDockZone.Right; i++) yield return 1;
        yield return 4;
        Shot("window-dock-drag.png");
        yield return 20;
        Check(dialog.DropTarget == GraphDockZone.Right, "Dragging the parts tree's title over the stats highlights the right zone");
        dialog.EndSimulatedDrag();
        yield return 4;
        Check(layout.Panels(GraphDockZone.Right).SequenceEqual(new[] { GraphPanel.Stats, GraphPanel.Tree }) && layout.Active(GraphDockZone.Right) == GraphPanel.Tree
              && layout.Panels(GraphDockZone.Left).Count == 0 && dialog.ZoneRect(GraphDockZone.Left).width == 0f && dialog.CentreRect.width > centreWidth + 250f,
            $"Dropped on the stats, the parts tree becomes a second tab there and the preview takes the empty left side ({centreWidth:0} -> {dialog.CentreRect.width:0} px)");
        yield return 16;
        Shot("window-dock-tabs.png");
        yield return 20;
        dialog.SetActiveTab(GraphDockZone.Right, 0);
        Check(layout.Active(GraphDockZone.Right) == GraphPanel.Stats, "Pressing the first tab shows the stats again");

        dialog.SimulateDrag(GraphPanel.Catalog, dialog.DropPoint(GraphDockZone.Left));
        for (int i = 0; i < 3000 && dialog.DropTarget != GraphDockZone.Left; i++) yield return 1;
        dialog.EndSimulatedDrag();
        yield return 4;
        Check(layout.ZoneOf(GraphPanel.Catalog) == GraphDockZone.Left && layout.Panels(GraphDockZone.Bottom).Count == 0
              && dialog.ZoneRect(GraphDockZone.Bottom).height == 0f && dialog.ZoneRect(GraphDockZone.Left).width > 0f,
            "The catalog dragged to the empty left edge docks there and the preview takes the bottom");
        dialog.ResizeZone(GraphDockZone.Left, 20f);
        yield return 2;
        float narrow = dialog.ZoneRect(GraphDockZone.Left).width;
        dialog.ResizeZone(GraphDockZone.Left, 5000f);
        yield return 2;
        float wide = dialog.ZoneRect(GraphDockZone.Left).width;
        Check(Math.Abs(narrow - GraphModdingLayout.MinSide) < 0.5f && dialog.CentreRect.width >= 379.5f && wide > 500f,
            $"The splitter keeps the left zone between its minimum and the preview's ({narrow:0} to {wide:0} px, preview {dialog.CentreRect.width:0} px)");
        dialog.ResizeZone(GraphDockZone.Left, 420f);
        dialog.SelectSlot("stock");
        dialog.PreviewCandidate(Part("HDG_AR15_Stock_B5"));
        for (int i = 0; i < 3000 && dialog.ShownDeltas.Count < 5; i++) yield return 1;
        yield return 4;
        Shot("window-dock-moved.png");
        yield return 20;
        Check(dialog.ShownCandidate == Part("HDG_AR15_Stock_B5") && dialog.ShownDeltas.ContainsKey("mass") && dialog.ShownDeltas.Count >= 5
              && dialog.CatalogTiles.Any(t => t.part == Part("HDG_AR15_Stock_B5")),
            $"With the catalog docked on the left the tiles, see-through hover and stat changes still work ({dialog.ShownDeltas.Count} stat changes)");
        dialog.PreviewCandidate(null);
        dialog.SetFolded(GraphDockZone.Right, true);
        yield return 4;
        Check(Math.Abs(dialog.ZoneRect(GraphDockZone.Right).width - 28f) < 0.5f, "The right zone folds down to its title strip");
        yield return 12;
        Shot("window-dock-folded.png");
        yield return 20;
        dialog.SetFolded(GraphDockZone.Right, false);

        // Saved: the settings file on disk has the layout, and a new window opens in it.
        var reread = LoadedModManager.ReadModSettings<RaidSettings>(HelodraceBase.Instance.Content.FolderName, nameof(HelodraceBase));
        Check(reread.graphModdingLayout.Equivalent(layout) && reread.graphModdingLayout.ZoneOf(GraphPanel.Catalog) == GraphDockZone.Left
              && Math.Abs(reread.graphModdingLayout.Size(GraphDockZone.Left) - 420f) < 0.5f,
            "The layout is written to the mod settings and reads back the same");
        dialog.Close();
        yield return 2;
        dialog = new Dialog_GraphModularWeapon(dockComp);
        Find.WindowStack.Add(dialog);
        yield return 10;
        Check(dialog.Layout.ZoneOf(GraphPanel.Tree) == GraphDockZone.Right && dialog.Layout.ZoneOf(GraphPanel.Catalog) == GraphDockZone.Left
              && Math.Abs(dialog.ZoneRect(GraphDockZone.Left).width - 420f) < 0.5f,
            "A newly opened window uses the saved layout");
        yield return 10;
        Shot("window-dock-reopened.png");
        yield return 20;
        dialog.ResetLayout();
        yield return 4;
        reread = LoadedModManager.ReadModSettings<RaidSettings>(HelodraceBase.Instance.Content.FolderName, nameof(HelodraceBase));
        Check(dialog.Layout.IsDefault && reread.graphModdingLayout.IsDefault
              && Math.Abs(dialog.ZoneRect(GraphDockZone.Left).width - GraphModdingLayout.DefaultLeft) < 0.5f
              && dialog.Layout.ZoneOf(GraphPanel.Catalog) == GraphDockZone.Bottom,
            "Reset layout restores and saves the fixed layout");
        yield return 12;
        Shot("window-dock-reset.png");
        yield return 20;
        dialog.Close();
        dockRifle.Destroy();
        yield return 2;
        next = GraphWeaponAssembly.Install(shownComp.Parts.ToList(), Part("HDG_AR15_Barrel_20A2"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_GasTube_Rifle"), out _, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Handguard_A2"), out _, out _);
        shownComp.SetParts(next);
        dialog = new Dialog_GraphModularWeapon(shownComp);
        dialog.SelectSlot("handguard");
        Find.WindowStack.Add(dialog);
        yield return 60;
        Shot("window-swapped.png");
        yield return 20;
        int roundsBefore = dialog.Animator.RoundsLoaded;
        int shotsBeforeChange = dialog.Animator.ShotsFired;
        ThingDef chamberedBefore = shownComp.Ammo;
        dialog.SelectSlot(Dialog_GraphModularWeapon.AmmoSlot);
        yield return 20;
        Shot("window-ammo.png");
        yield return 20;

        // The ammunition tab: the carrier goes back and the chambered round is thrown out; another cartridge
        // changes only the magazine's top round; leaving the tab lets the carrier run forward and feed it.
        bool roundFlew = false;
        for (int i = 0; i < 3000 && dialog.AmmoCarrierTravel < 0.999f; i++) { roundFlew |= dialog.EjectedRoundFlying; yield return 1; }
        Shot("window-ammo-pull.png");
        for (int i = 0; i < 3000 && dialog.EjectedRoundFlying; i++) yield return 1;
        Check(dialog.CurrentCarrierTravel > 0.99f && roundFlew && dialog.ChamberedAmmo == null && dialog.Animator.RoundsLoaded == roundsBefore - 1,
            $"Selecting the ammunition tab pulls the carrier back and throws the chambered round out (travel {dialog.CurrentCarrierTravel:0.00}, rounds {roundsBefore} -> {dialog.Animator.RoundsLoaded})");
        dialog.Fire();
        yield return 3;
        Check(dialog.Animator.ShotsFired == shotsBeforeChange, "The trigger does nothing while the carrier is held back");
        Check(dialog.ChangeAmmo(Def<ThingDef>("HD_Ammunition_556M193_Ammo")) && shownComp.Ammo == Def<ThingDef>("HD_Ammunition_556M193_Ammo"),
            "Choosing M193 loads it at once");
        for (int i = 0; i < 3000 && dialog.AmmoSwapTime < 0.5f; i++) yield return 1;
        Shot("window-ammo-magazine.png");
        Check(dialog.CurrentCarrierTravel > 0.99f && dialog.ChamberedAmmo == null && dialog.Animator.RoundsLoaded == roundsBefore - 1,
            "Changing the cartridge leaves the carrier back and the chamber empty; only the magazine's top round changes");
        dialog.SelectSlot("magazine");
        bool fed = false;
        for (int i = 0; i < 3000 && dialog.AmmoActive; i++)
        {
            fed |= dialog.CurrentCarrierTravel < 0.9f && dialog.CurrentCarrierTravel > 0.1f && dialog.ChamberedAmmo == null;
            if (fed && dialog.CurrentCarrierTravel < 0.5f) Shot("window-ammo-feed.png");
            yield return 1;
        }
        Check(fed && dialog.CurrentCarrierTravel < 0.001f && dialog.ChamberedAmmo == Def<ThingDef>("HD_Ammunition_556M193_Ammo")
              && dialog.Animator.RoundsLoaded == roundsBefore - 1 && chamberedBefore != shownComp.Ammo,
            "Selecting another tab lets the carrier run forward and chamber the cartridge from the magazine");
        Check(!dialog.ChangeAmmo(Def<ThingDef>("HD_Ammunition_556M193_Ammo")), "Choosing the loaded cartridge again does nothing");
        yield return 10;
        dialog.Close();
        Check(!Find.WindowStack.IsOpen<Dialog_GraphModularWeapon>(), "Modding window opens, draws and closes");

        // Loading the launcher by hand in the window: the barrel slides forward, a grenade goes in, the barrel locks.
        GraphWeaponPartDef launcherPart = Part("HDG_AR15_Underbarrel_M203");
        a4Comp.SetParts(GraphWeaponAssembly.Install(a4Comp.Parts.ToList(), launcherPart, out _, out _));
        foreach (GraphLauncherRound grenade in launcherPart.launcherRounds)
        {
            Texture2D grenadeTexture = ContentFinder<Texture2D>.Get(grenade.texPath, false);
            Check(grenadeTexture != null && AtGameScale(grenadeTexture, grenade.size),
                "The grenade picture loads at the game's scale of its Def size: " + grenade.texPath);
        }
        Check(launcherPart.launcherRounds.Select(r => r.ammo.defName).OrderBy(n => n).SequenceEqual(a4Comp.Launcher.Props.allowedAmmoDefs.Select(d => d.defName).OrderBy(n => n)),
            "Every grenade the launcher takes has a picture");
        var launcherDialog = new Dialog_GraphModularWeapon(a4Comp);
        Find.WindowStack.Add(launcherDialog);
        yield return 20;
        Check(launcherDialog.HasLauncher && !launcherDialog.LauncherLoaded && launcherDialog.LauncherBarrelShift < 0.001f, "The window knows the launcher and starts with it unloaded");
        Check(launcherDialog.StartLauncher() && !launcherDialog.StartLauncher(), "Loading starts once and cannot be started again while it runs");
        float barrelFar = 0f;
        bool shotTaken = false;
        for (int i = 0; i < 3000 && launcherDialog.LauncherBusy; i++)
        {
            barrelFar = Math.Max(barrelFar, launcherDialog.LauncherBarrelShift);
            if (!shotTaken && launcherDialog.LauncherBarrelShift > launcherPart.launcherTravel - 1f)
            {
                shotTaken = true;
                yield return 18;
                Shot("window-launcher-round.png");
                yield return 24;
                Shot("window-launcher-inserted.png");
            }
            yield return 1;
        }
        Check(barrelFar > launcherPart.launcherTravel - 1f && launcherDialog.LauncherLoaded && launcherDialog.LauncherBarrelShift < 0.001f,
            $"Loading slides the barrel all the way forward ({barrelFar:0} px), then locks it back with the grenade in");
        ThingDef grenadeBefore = a4Comp.Launcher.SelectedAmmoDef;
        Check(!launcherDialog.CycleLauncherAmmo(), "The grenade cannot be changed while the launcher is loaded");
        Check(launcherDialog.StartLauncher(), "A loaded launcher can be unloaded");
        for (int i = 0; i < 3000 && launcherDialog.LauncherBusy; i++) yield return 1;
        Check(!launcherDialog.LauncherLoaded && launcherDialog.LauncherBarrelShift < 0.001f, "Unloading lets the grenade out and locks the empty barrel");
        Check(launcherDialog.CycleLauncherAmmo() && a4Comp.Launcher.SelectedAmmoDef != grenadeBefore, "An empty launcher takes the next grenade");
        launcherDialog.Close();

        // Reload through the actual pawn job: the chamber stays empty while the M203 opens and accepts a round.
        chamber = a4Comp.Launcher;
        ThingDef reloadAmmo = chamber.SelectedAmmoDef;
        var reloaderRequest = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer,
            canGeneratePawnRelations: false, mustBeCapableOfViolence: true,
            fixedBiologicalAge: 25, fixedChronologicalAge: 25);
        Pawn reloader = PawnGenerator.GeneratePawn(reloaderRequest);
        reloader.equipment.DestroyAllEquipment();
        reloader.equipment.AddEquipment((ThingWithComps)a4rifle);
        Check(reloader.inventory.innerContainer.TryAdd(ThingMaker.MakeThing(reloadAmmo)),
            "A grenade can be carried for the in-game reload job");
        GenSpawn.Spawn(reloader, spot + new IntVec3(2, 0, 0), map, Rot4.East);
        // A fired chamber keeps its empty case until the reload opens the barrel.
        chamber.NotifyFired();
        Func<int> casingMotes = () => GunCasings.Thrown;
        int casingMotesBefore = casingMotes();
        Check(chamber.SpentCase && casingMotes() == casingMotesBefore, "A fired launcher holds its empty case instead of dropping it at the shot");
        reloader.jobs.TryTakeOrderedJob(JobMaker.MakeJob(Def<JobDef>("HD_ReloadModularUnderbarrel"), a4rifle), JobTag.Misc);
        for (int i = 0; i < 5 && !chamber.Reloading; i++) Find.TickManager.DoSingleTick();
        Check(chamber.Reloading && !chamber.Loaded, "The pawn's reload job starts the M203 animation without consuming its round");
        for (int i = 0; i < chamber.Props.reloadTicks / 2; i++) Find.TickManager.DoSingleTick();
        Check(chamber.ReloadProgress > 0.4f && chamber.ReloadProgress < 0.6f
              && !chamber.Loaded && InventoryAmmoUtility.Count(reloader, reloadAmmo) == 1,
            $"At half the reload job the barrel is moving and the carried grenade remains in inventory ({chamber.ReloadProgress:0.00})");
        Check(!chamber.SpentCase && casingMotes() == casingMotesBefore + 1,
            "Opening the barrel drops the empty 40mm case once, at the reload and not at the shot");
        Find.CameraDriver.SetRootPosAndSize(reloader.Position.ToVector3Shifted(), 3.5f);
        Find.Selector.ClearSelection();
        yield return 2;
        Shot("map-launcher-mid-reload.png");
        for (int i = 0; i < chamber.Props.reloadTicks / 2 + 10; i++) Find.TickManager.DoSingleTick();
        Check(chamber.Loaded && !chamber.Reloading && chamber.SelectedAmmoDef == reloadAmmo
              && InventoryAmmoUtility.Count(reloader, reloadAmmo) == 0,
            "The completed pawn job consumes one carried grenade and loads the M203 chamber");
        // A grenade shot has its own flash and smoke at the launcher muzzle: no rifle report, casing or bolt cycle.
        var launcherEffects = map.GetComponent<MapComponent_GraphWeaponEffects>();
        Verb launcherVerb = reloader.equipment.PrimaryEq.AllVerbs.First(v => v is Verb_ShootModularUnderbarrel);
        int smokeBefore = launcherEffects.ActiveSmoke, casingsBefore = launcherEffects.ActiveCasings;
        GraphWeaponShots.NotifyFired(launcherVerb);
        Check(launcherEffects.ActiveSmoke > smokeBefore && launcherEffects.ActiveCasings == casingsBefore
              && !Find.SoundRoot.oneShotManager.PlayingOneShots.Any(o => o.subDef?.parentDef?.defName == "HDG_GraphGunshot"),
            "A launcher shot puffs smoke at its own muzzle without the rifle's report or casing");
        reloader.Destroy();

        // The role picker of a rifle between roles.
        Thing pickRifle = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M16A2_Weapon")), map.Center + new IntVec3(3, 0, 3), map);
        var pickComp = pickRifle.TryGetComp<CompGraphModularWeapon>();
        var pickDialog = new Dialog_GraphModularWeapon(pickComp);
        Find.WindowStack.Add(pickDialog);
        yield return 30;
        List<GraphWeaponRoleDef> choices = pickDialog.RoleMenuChoices();
        GraphWeaponRoleDef other = choices.Skip(1).FirstOrDefault(r => r != pickComp.RoleScores.role);
        Check(choices.Count == pickComp.RoleScores.candidates.Count + 1 && choices[0] == null && other != null
              && pickDialog.ChooseRole(other) && pickComp.Role == other && pickComp.RoleChoice == other,
            "The role picker offers automatic and each candidate, and picking one sets the rifle's role: " + other?.defName);
        yield return 6;
        Shot("window-setup-role.png");
        yield return 10;
        Check(pickDialog.ChooseRole(null) && pickComp.RoleChoice == null && pickComp.Role == pickComp.RoleScores.role,
            "Picking automatic goes back to the top role");
        pickDialog.Close();
        pickRifle.Destroy();
        yield return 2;

        // The swapped part list, gas setting and ammunition survive save/load.
        FitAdjustableGasBlock(shownComp);
        shownComp.GasSetting = 1.2f;
        shownComp.SetAmmo(Def<ThingDef>("HD_Ammunition_556M995_Ammo"));
        GraphWeaponRoleDef savedPick = shownComp.RoleScores.candidates.FirstOrDefault(r => r != shownComp.RoleScores.role);
        if (savedPick != null) shownComp.SetRoleChoice(savedPick);
        savedRole = savedPick?.defName;
        saved = shown;
        stage = 1;
        GameDataSaveLoader.SaveGame("ModularGraphChecks");
        load = true;
        yield return 1;
    }

    IEnumerable<int> Resume()
    {
        var comp = saved?.TryGetComp<CompGraphModularWeapon>();
        Check(comp != null && comp.Parts.Any(p => p.defName == "HDG_AR15_Barrel_20A2") && comp.Parts.Any(p => p.defName == "HDG_AR15_Handguard_A2")
              && Math.Abs(comp.GasSetting - 1.2f) < 0.001f && comp.Assembly.nodes.All(n => n.supported)
              && comp.Ammo == Def<ThingDef>("HD_Ammunition_556M995_Ammo"),
            "Swapped parts, gas setting and ammunition survive save/load");
        Check(savedRole == null || comp.RoleChoice?.defName == savedRole && comp.Role?.defName == savedRole,
            "The picked role survives save/load: " + (savedRole ?? "the rifle had a single role") + " / " + comp.Role?.defName);
        yield break;
    }

    static void Check2(bool ok) { if (!ok) throw new Exception("Frame generation returned nothing"); }

    void SaveSheets((string name, GraphMuzzleSettings settings)[] cases)
    {
        // Flash over dark ground (additive), smoke over light ground (alpha), one row per setting.
        int fw = GraphMuzzleFx.FlashWidth, fh = GraphMuzzleFx.FlashHeight, ss = GraphMuzzleFx.SmokeSize;
        int smokeColumns = (GraphMuzzleFx.SmokeFrames + 1) / 2;
        int width = Math.Max(fw * GraphMuzzleFx.FlashFrames, ss * smokeColumns), height = cases.Length * (fh + ss);
        var sheet = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++) { sheet[i * 4] = 40; sheet[i * 4 + 1] = 36; sheet[i * 4 + 2] = 32; sheet[i * 4 + 3] = 255; }
        for (int row = 0; row < cases.Length; row++)
        {
            int top = row * (fh + ss);
            for (int f = 0; f < GraphMuzzleFx.FlashFrames; f++)
                Blit(sheet, width, GraphMuzzleFx.RenderFlash(cases[row].settings, 0, f), fw, fh, f * fw, top, true, 40);
            for (int c = 0; c < smokeColumns; c++)
                Blit(sheet, width, GraphMuzzleFx.RenderSmoke(cases[row].settings, 0, Math.Min(GraphMuzzleFx.SmokeFrames - 1, c * 2)), ss, ss, c * ss, top + fh, false, 150);
        }
        Png.Write(Path.Combine(output, "muzzle-frames.png"), sheet, width, height);
        Write("SHEET: muzzle-frames.png (rows: " + string.Join(", ", cases.Select(c => c.name)) + ")");
    }

    static void Blit(byte[] sheet, int width, Waylith.Math.Color32[] pixels, int w, int h, int x0, int y0, bool additive, byte ground)
    {
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // Frames are stored bottom-up.
                var p = pixels[(h - 1 - y) * w + x];
                int i = ((y0 + y) * width + x0 + x) * 4;
                float a = p.a / 255f;
                byte Mix(byte c) => additive ? (byte)Math.Min(255, ground + c) : (byte)(ground * (1f - a) + c * a);
                sheet[i] = Mix(p.r); sheet[i + 1] = Mix(p.g); sheet[i + 2] = Mix(p.b); sheet[i + 3] = 255;
            }
    }

    void Shot(string name)
    {
        ScreenCapture.CaptureScreenshot(Path.Combine(output, name));
        Write("SHOT: " + name);
    }
}
