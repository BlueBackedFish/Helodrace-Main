using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using UnityEngine;
using Verse;
namespace Helodrace.Tests.ModularGraph;
public sealed partial class Checks
{
    // The M870's aftermarket: AR-15 stocks and grips on its adapters, and accessories that ride its slide handle.
    IEnumerable<int> PumpChecks(Map map, IntVec3 spot)
    {
        GraphWeaponFrameDef frame = Def<GraphWeaponFrameDef>("HDG_Frame_M870");
        List<GraphWeaponPartDef> Fit(List<GraphWeaponPartDef> parts, params string[] names)
        {
            foreach (string name in names)
            {
                List<GraphWeaponPartDef> next = GraphWeaponAssembly.Install(parts, Part(name), out _, out _);
                if (next == null) return null;
                parts = next;
            }
            return parts;
        }
        List<GraphWeaponPartDef> factory = frame.defaultParts.ToList();
        string[] stocks = DefDatabase<GraphWeaponPartDef>.AllDefs.Where(p => p.shared && p.slot == "stock" && p.parents.Any(l => l.type.StartsWith("ar15_stock_"))).Select(p => p.defName).ToArray();
        string[] grips = DefDatabase<GraphWeaponPartDef>.AllDefs.Where(p => p.parents.Any(l => l.type == "ar15_grip_mount")).Select(p => p.defName).ToArray();
        var wrong = new List<string>();
        foreach (string adapter in new[] { "HDG_M870_StockAdapter_LEO", "HDG_M870_StockAdapter_AGR" })
            foreach (string stock in stocks)
            {
                List<GraphWeaponPartDef> parts = Fit(factory, adapter, stock);
                GraphPartNode node = parts == null ? null : GraphWeaponAssembly.Solve(parts).NodeFor(Part(stock));
                if (node?.supported != true || node.Turn != (adapter.EndsWith("AGR") ? -8.05f : 0f) || !frame.AvailableParts.Contains(Part(stock))) wrong.Add(adapter + " " + stock);
            }
        foreach (string grip in grips)
            if (Fit(factory, "HDG_M870_StockAdapter_LEO", grip) == null || Fit(factory, "HDG_M870_StockAdapter_AGR", grip) != null) wrong.Add(grip);
        Check(wrong.Count == 0 && stocks.Length == 6 && grips.Length == 6, $"Both M870 adapters take the {stocks.Length} AR-15 stocks, and the one without a grip takes the {grips.Length} AR-15 grips ({string.Join("; ", wrong)})");
        List<GraphWeaponPartDef> back = Fit(factory, "HDG_M870_StockAdapter_LEO", "HDG_AR15_Stock_PRS", "HDG_AR15_Grip_Hogue", "HDG_M870_Stock_Walnut");
        Check(back != null && back.Count == factory.Count && back.All(factory.Contains), "The walnut stock pushes the adapter off with all it carries");
        Check(Fit(factory, "HDG_M870_Magazine_10") == null && Fit(factory, "HDG_M870_Barrel_26", "HDG_M870_Magazine_10") != null, "The ten-round tube needs the 26-inch barrel");

        // A turned stock keeps its anchor on the tube, and its butt drops.
        GraphWeaponPartDef prs = Part("HDG_AR15_Stock_PRS");
        List<GraphWeaponPartDef> match = Fit(factory, "HDG_M870_Barrel_26", "HDG_M870_Magazine_10", "HDG_M870_Forend_PR870", "HDG_AR15_Foregrip_AFG", "HDG_M870_StockAdapter_AGR", "HDG_AR15_Stock_PRS");
        GraphPartNode turned = GraphWeaponAssembly.Solve(match).NodeFor(prs);
        System.Numerics.Vector2 seat = turned.PositionLink.SocketPoint, held = turned.OnCanvas(prs.PositionLink.anchor);
        GraphPartLayer flat = prs.layers[0], sloped = turned.Layers[0];
        System.Numerics.Vector2 arm = flat.offset.Value + flat.size.Value * 0.5f - prs.PositionLink.anchor.Value, now = sloped.offset.Value + sloped.size.Value * 0.5f - prs.PositionLink.anchor.Value;
        Check((seat - held).Length() < 0.1f && Math.Abs(arm.Length() - now.Length()) < 0.1f && now.Y > arm.Y + 10f && sloped.rotation == -8.05f && flat.rotation == 0f,
            $"The PRS stock is drawn level and turns with the sloping tube (its middle drops {now.Y - arm.Y:0} px)");

        foreach (string part in new[] { "HDG_AR15_Foregrip_AFG", "HDG_AR15_Light_M600_Bottom" })
        {
            GraphPartNode node = GraphWeaponAssembly.Solve(Fit(factory, "HDG_M870_Forend_PR870", part)).NodeFor(Part(part));
            GraphPartNode far = GraphWeaponAssembly.Solve(Fit(factory, "HDG_M870_Forend_MOE", "HDG_MK22_RailSection", part)).NodeFor(Part(part));
            GraphPartNode still = GraphWeaponAssembly.Solve(Fit(Def<GraphWeaponFrameDef>("HDG_Frame_AR15_MK18").defaultParts.ToList(), part)).NodeFor(Part(part));
            Check(node.RidesCarrier && far.RidesCarrier && node.Layers.All(l => l.motion == GraphPartMotion.BoltCarrier) && !still.RidesCarrier && still.Layers == Part(part).layers,
                part + " runs back with the slide handle, on its rail or on a rail section, and stays put on a rifle");
        }

        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("HD_WW_HelodColonist"), Faction.OfPlayer, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25));
        pawn.equipment.DestroyAllEquipment();
        var gun = (ThingWithComps)ThingMaker.MakeThing(frame.weapon);
        pawn.equipment.AddEquipment(gun);
        var graph = gun.GetComp<CompGraphModularWeapon>();
        GenSpawn.Spawn(pawn, spot, map, Rot4.East);
        pawn.drafter.Drafted = true;
        pawn.drafter.FireAtWill = false;
        pawn.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(spot + IntVec3.East * 8), pawn.equipment.PrimaryEq.PrimaryVerb));
        List<GraphWeaponPartDef> police = Fit(factory, "HDG_M870_Barrel_21", "HDG_M870_GhostRingRail", "HDG_AR15_Optic_EXPS3", "HDG_M870_Forend_MOE", "HDG_MK22_RailSection", "HDG_AR15_Foregrip_AFG",
            "HDG_M870_StockAdapter_LEO", "HDG_AR15_Stock_GLCore", "HDG_AR15_Grip_Hogue", "HDG_M870_Magazine_7");
        foreach ((string name, List<GraphWeaponPartDef> parts) in new[] { ("match", match), ("police", police) })
        {
            Check(parts != null, "The M870 " + name + " build goes together");
            graph.SetParts(parts);
            Check(graph.Performance.CanFire && graph.Assembly.nodes.All(n => n.supported) && graph.FiringHand != null, $"The {name} build can fire: {string.Join(", ", graph.Performance.missingSlots)}");
            for (int i = 0; i < 5; i++) Find.TickManager.DoSingleTick();
            Find.TickManager.Pause();
            Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted() + new Vector3(0.6f, 0f, 0f), 2.2f);
            yield return 60;
            Shot("pump-" + name + ".png");
            yield return 5;
            GraphWeaponAnimDef clip = GraphWeaponAnimPlayer.Choose(graph, GraphAnimKind.Cycle, GraphAnimVariant.Any, GraphStoppage.None);
            GraphWeaponAnimPlayer.Play(graph, clip, 2f);
            for (int i = 0; i < 50; i++) Find.TickManager.DoSingleTick();
            yield return 5;
            Shot("pump-" + name + "-back.png");
            yield return 5;
            GraphWeaponAnimPlayer.Stop(graph);
            var dialog = new Dialog_GraphModularWeapon(graph);
            Find.WindowStack.Add(dialog);
            yield return 90;
            Shot("pump-" + name + "-window.png");
            yield return 5;
            dialog.Close();
        }
        pawn.Destroy();
    }
}
