using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using UnityEngine;
using Verse;

namespace Helodrace.Tests.ModularGraph;

// Actual 1.7 check of the experimental graph modding: Defs and textures load, every rifle
// resolves its factory parts with two-parent links, swaps cascade and reposition, the gas
// model reacts, translations inject, the part list survives save/load, and the modding
// window draws (screenshots of the factory, mid-cycle and swapped states).
public sealed class Checks : GameComponent
{
    bool started, complete, load;
    int stage, remaining;
    string output;
    Thing saved;
    IEnumerator<int> steps;

    public Checks(Game game) { }

    void Write(string line) => File.AppendAllText(Path.Combine(output, "checks.txt"), line + "\n");
    void Check(bool ok, string message) { if (!ok) throw new Exception(message); Write("PASS: " + message); }
    static T Def<T>(string name) where T : Verse.Def => DefDatabase<T>.GetNamed(name);
    static GraphWeaponPartDef Part(string name) => Def<GraphWeaponPartDef>(name);
    static bool HasHangul(string text) => text != null && text.Any(c => c >= '가' && c <= '힣');

    public override void ExposeData()
    {
        Scribe_Values.Look(ref stage, "graphCheckStage");
        Scribe_References.Look(ref saved, "graphCheckRifle");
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
            steps = Run().GetEnumerator();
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

    IEnumerable<int> Run()
    {
        Map map = Find.CurrentMap;
        var parts = DefDatabase<GraphWeaponPartDef>.AllDefsListForReading;
        var frames = DefDatabase<GraphWeaponFrameDef>.AllDefsListForReading;
        Check(parts.Count == 33 && frames.Count == 4, $"Graph Defs load ({parts.Count} parts, {frames.Count} rifles)");
        Check(parts.All(p => !p.ConfigErrors().Any()) && frames.All(f => !f.ConfigErrors().Any()), "Graph Defs have no config errors");

        int layers = 0;
        foreach (GraphWeaponPartDef part in parts)
            foreach (GraphPartLayer layer in part.layers)
            {
                Texture2D texture = ContentFinder<Texture2D>.Get(layer.texPath, false);
                Check(texture != null, "Texture loads: " + layer.texPath);
                if (texture.width != (int)layer.size.x || texture.height != (int)layer.size.y)
                    throw new Exception($"{layer.texPath} is {texture.width}x{texture.height}, Def says {layer.size.x}x{layer.size.y}");
                layers++;
            }
        Write($"PASS: All {layers} part layers load at their Def size");

        foreach (GraphWeaponFrameDef frame in frames)
        {
            Thing rifle = ThingMaker.MakeThing(frame.weapon);
            var comp = rifle.TryGetComp<CompGraphModularWeapon>();
            Check(comp != null && comp.Parts.Count == frame.defaultParts.Count, frame.defName + " spawns with its factory parts");
            GraphWeaponAssembly assembly = comp.Assembly;
            Check(assembly.nodes.All(n => n.supported), frame.defName + " resolves every factory part");
            List<string> twoParents = assembly.nodes.Where(n => n.links.Count > 1).Select(n => n.def.slot).OrderBy(s => s).ToList();
            Check(twoParents.SequenceEqual(new[] { "bolt_carrier_group", "gas_tube", "handguard" }),
                frame.defName + " carries the BCG, gas tube and handguard on two parents");
            GraphWeaponPerformance stats = comp.Performance;
            Check(stats.CanFire && stats.HasGas && stats.GasState == GraphGasState.Nominal && stats.factors.Count == 0,
                $"{frame.defName} fires with nominal gas {stats.GasBalance:0.00}, {stats.RoundsPerMinute:0} rpm, stoppage every {stats.RoundsPerStoppage:0}");
            Check(HasHangul(rifle.LabelCap), frame.defName + " is translated: " + rifle.LabelCap);
        }
        Check(Def<GraphWeaponFrameDef>("HDG_Frame_AR15_M16A2").defaultParts.First(p => p.slot == "trigger_group").burst == 3
              && Def<GraphWeaponFrameDef>("HDG_Frame_AR15_M16A3").defaultParts.First(p => p.slot == "trigger_group").burst == 0,
            "M16A2 bursts and M16A3 is automatic");
        Check(parts.All(p => HasHangul(p.label) && HasHangul(p.description)), "All part labels and descriptions are translated");

        // Swaps: a rifle barrel on the carbine moves the front sight and muzzle and drops the
        // carbine-length gas tube and handguard, which the rifle-length ones then replace.
        Thing m4 = ThingMaker.MakeThing(Def<ThingDef>("HDG_Gun_M4A1_GraphWeapon"));
        var m4Comp = m4.TryGetComp<CompGraphModularWeapon>();
        List<GraphWeaponPartDef> next = GraphWeaponAssembly.Install(m4Comp.Parts.ToList(), Part("HDG_AR15_Barrel_20A2"), out var dropped, out bool loose);
        Check(next != null && loose && dropped.Select(p => p.defName).OrderBy(n => n).SequenceEqual(new[] { "HDG_AR15_Barrel_145", "HDG_AR15_GasTube_Carbine", "HDG_AR15_Handguard_M4" }),
            "Rifle barrel on the M4 upper fits loosely and drops the carbine gas tube and handguard");
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_GasTube_Rifle"), out dropped, out _);
        next = GraphWeaponAssembly.Install(next, Part("HDG_AR15_Handguard_A2"), out dropped, out _);
        m4Comp.SetParts(next);
        GraphPartNode sight = m4Comp.Assembly.NodeFor(Part("HDG_AR15_FrontSightBlock"));
        GraphPartNode muzzle = m4Comp.Assembly.NodeFor(Part("HDG_AR15_Muzzle_A2"));
        Check(m4Comp.Assembly.nodes.All(n => n.supported) && Math.Abs(sight.shift.X - 327f) < 0.5f && Math.Abs(muzzle.shift.X - 349f) < 0.5f,
            $"Front sight and muzzle follow the long barrel (+{sight.shift.X}, +{muzzle.shift.X} px)");
        Check(m4Comp.Performance.factors.Count == 1 && m4Comp.Performance.CycleChance < Def<GraphWeaponFrameDef>("HDG_Frame_AR15_M4A1").baseReliability,
            "Loose barrel fit costs reliability: " + m4Comp.Performance.factors[0].label);

        // Removing the buffer tube drops the stock and the bolt carrier group (one of its two parents).
        m4Comp.ResetToFactory();
        next = GraphWeaponAssembly.Remove(m4Comp.Parts.ToList(), Part("HDG_AR15_Buffer_Carbine"), out dropped);
        Check(dropped.Any(p => p.slot == "bolt_carrier_group") && dropped.Any(p => p.slot == "stock"),
            "Removing the buffer tube drops the stock and the two-parent bolt carrier group");
        m4Comp.SetParts(next);
        Check(!m4Comp.Performance.CanFire && m4Comp.Performance.missingSlots.Contains("bolt_carrier_group"), "Without a bolt carrier group the rifle cannot fire");
        m4Comp.ResetToFactory();
        next = GraphWeaponAssembly.Remove(m4Comp.Parts.ToList(), Part("HDG_AR15_GasTube_Carbine"), out _);
        m4Comp.SetParts(next);
        Check(m4Comp.Performance.CanFire && !m4Comp.Performance.HasGas, "Without a gas tube the rifle is a manual repeater");

        // Gas extremes.
        Thing m16 = ThingMaker.MakeThing(Def<ThingDef>("HDG_Gun_M16A2_GraphWeapon"));
        var m16Comp = m16.TryGetComp<CompGraphModularWeapon>();
        m16Comp.GasSetting = 0.6f;
        Check(m16Comp.Performance.GasState == GraphGasState.ShortStroke && m16Comp.Performance.RoundsPerStoppage < 10f,
            $"Gas at 60% short-strokes: stoppage every {m16Comp.Performance.RoundsPerStoppage:0.0} rounds");
        m16Comp.GasSetting = 1.6f;
        Check(m16Comp.Performance.GasState == GraphGasState.OverGassed && m16Comp.Performance.RoundsPerMinute > 800f && m16Comp.Performance.RoundsPerStoppage < 100f,
            $"Gas at 160% over-gasses at {m16Comp.Performance.RoundsPerMinute:0} rpm, stoppage every {m16Comp.Performance.RoundsPerStoppage:0}");
        m16Comp.GasSetting = 1f;

        // Map: rifles on the ground and held by drafted pawns, drawn from parts with a generated outline.
        var drawInfo = Harmony.GetPatchInfo(AccessTools.Method(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming)));
        Check(drawInfo != null && drawInfo.Prefixes.Any(p => p.PatchMethod.DeclaringType == typeof(Patch_DrawEquipmentAiming_GraphModularWeapon)),
            "Equipped drawing patch is installed");
        Check(Def<ThingDef>("HDG_Gun_M4A1_GraphWeapon").graphicData.graphicClass == typeof(Graphic_GraphModularWeapon),
            "Graph rifles use the part-layer ground graphic");
        IntVec3 spot = map.Center;
        foreach (IntVec3 c in CellRect.CenteredOn(spot, 6))
        {
            foreach (Thing t in c.GetThingList(map).ToList()) if (t.def.destroyable && t is not Pawn) t.Destroy();
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.roofGrid.SetRoof(c, null); map.fogGrid.Unfog(c);
        }
        string[] rifles = { "HDG_Gun_M4A1_GraphWeapon", "HDG_Gun_M16A1_GraphWeapon", "HDG_Gun_M16A2_GraphWeapon" };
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
        foreach ((string rifle, Rot4 facing, int dz) in new[] { ("HDG_Gun_M4A1_GraphWeapon", Rot4.East, 1), ("HDG_Gun_M16A2_GraphWeapon", Rot4.West, -1) })
        {
            var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false,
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
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 7f);
        Find.Selector.ClearSelection();
        yield return 90;
        Shot("map-ground-and-held.png");
        yield return 20;
        Find.CameraDriver.SetRootPosAndSize((spot + new IntVec3(1, 0, 0)).ToVector3Shifted(), 3.5f);
        CompGraphModularWeapon heldComp = holders[0].equipment.Primary.TryGetComp<CompGraphModularWeapon>();
        heldComp.Notify_UsedWeapon(holders[0]);
        Find.TickManager.DoSingleTick();
        Find.TickManager.DoSingleTick();
        GraphWeaponPose pose = heldComp.CurrentPose();
        Check(pose.carrierTravel > 0.5f, $"A shot cycles the held rifle's carrier ({pose.carrierTravel:0.00} of full travel two ticks later)");
        yield return 30;
        Shot("map-held-closeup.png");
        yield return 20;
        foreach (Pawn pawn in holders) pawn.Destroy();
        foreach (Thing thing in ground) thing.Destroy();

        // Window: factory M4A1, mid-cycle in slow motion, and the swapped long-barrel carbine.
        Thing shown = GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("HDG_Gun_M4A1_GraphWeapon")), map.Center, map);
        var shownComp = shown.TryGetComp<CompGraphModularWeapon>();
        Check(shownComp.CompGetGizmosExtra().OfType<Command_Action>().Any(), "Rifle offers the experimental modding command");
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
        dialog.Close();
        Check(!Find.WindowStack.IsOpen<Dialog_GraphModularWeapon>(), "Modding window opens, draws and closes");

        // The swapped part list and gas setting survive save/load.
        shownComp.GasSetting = 1.2f;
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
              && Math.Abs(comp.GasSetting - 1.2f) < 0.001f && comp.Assembly.nodes.All(n => n.supported),
            "Swapped parts and gas setting survive save/load");
        yield break;
    }

    void Shot(string name)
    {
        ScreenCapture.CaptureScreenshot(Path.Combine(output, name));
        Write("SHOT: " + name);
    }
}
