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
    // The AR-15's folding sights, tall scope mounts, backup reflex sight, bipod adapter and larger magazines, the M45A1's parts, and the M7 with AR-15 parts.
    IEnumerable<int> AccessoryChecks(Map map, IntVec3 spot)
    {
        const string A = "HDG_AR15_";
        GraphWeaponFrameDef Frame(string name) => Def<GraphWeaponFrameDef>("HDG_Frame_AR15_" + name);
        List<GraphWeaponPartDef> Fit(List<GraphWeaponPartDef> parts, params string[] names)
        {
            foreach (string name in names)
            {
                parts = GraphWeaponAssembly.Install(parts, Part(name), out _, out _);
                if (parts == null) return null;
            }
            return parts;
        }
        GraphWeaponStats Of(string frame, List<GraphWeaponPartDef> parts)
        {
            GraphWeaponAssembly solved = GraphWeaponAssembly.Solve(parts);
            return GraphWeaponStats.Evaluate(Frame(frame), solved, Frame(frame).defaultAmmo, null);
        }
        List<GraphWeaponPartDef> bare = Frame("MK18").defaultParts.Where(p => p.slot != "optic" && p.slot != "magnifier" && p.slot != "optic_mount").ToList();

        // Raised sights aim, folded ones do not, and one of the pair alone does not.
        List<GraphWeaponPartDef> up = Fit(bare, A + "RearSight_KAC_Up", A + "FrontSight_KAC_Up"), down = Fit(bare, A + "RearSight_KAC", A + "FrontSight_KAC"), half = Fit(bare, A + "RearSight_KAC_Up", A + "FrontSight_KAC");
        float aimed = Of("MK18", up).Converted.Long.Accuracy, folded = Of("MK18", down).Converted.Long.Accuracy, alone = Of("MK18", half).Converted.Long.Accuracy;
        Check(aimed != folded && Math.Abs(folded - alone) < 0.01f, $"Raised folding sights change the aim ({aimed:0.000}); folded ones ({folded:0.000}) and a single raised one ({alone:0.000}) do not");

        foreach (string mount in new[] { A + "ScopeMount_Geissele", A + "ScopeMount_SIG" })
        {
            List<GraphWeaponPartDef> scoped = Fit(bare, mount, A + "Optic_Tango6T");
            Check(Fit(scoped, A + "RearSight_KAC") != null && GraphWeaponAssembly.Solve(Fit(scoped, A + "RearSight_KAC")).NodeFor(Part(A + "RearSight_KAC")).supported, mount + " leaves room for a folded rear sight under the scope");
            List<GraphWeaponPartDef> raised = Fit(scoped, A + "RearSight_KAC_Up");
            Check(raised == null || !raised.Contains(Part(A + "Optic_Tango6T")) || !GraphWeaponAssembly.Solve(raised).NodeFor(Part(A + "RearSight_KAC_Up")).supported, mount + " has no room for a raised rear sight under the scope");
        }
        List<GraphWeaponPartDef> low = Fit(Fit(bare, A + "RearSight_KAC"), A + "ScopeMount_30Low");
        Check(low == null || !low.Contains(Part(A + "RearSight_KAC")), "The low rings and the folded rear sight do not go together");

        // The reflex sight on the TA11 helps up close and leaves the scope its reach.
        List<GraphWeaponPartDef> plain = Fit(bare, A + "OpticMount_TA51", A + "Optic_TA11"), backed = Fit(plain, A + "Optic_RMR_RM35");
        GraphWeaponStats one = Of("MK18", plain), two = Of("MK18", backed);
        Check(two.Converted.Touch.Accuracy > one.Converted.Touch.Accuracy && two.Converted.Long.Accuracy > one.Converted.Long.Accuracy * 0.98f && two.Converted.RangeFactor >= one.Converted.RangeFactor * 0.99f,
            $"The RMR on the TA11 steadies close shots ({one.Converted.Touch.Accuracy:0.000} to {two.Converted.Touch.Accuracy:0.000}) and keeps the scope's reach ({one.Converted.Long.Accuracy:0.000} to {two.Converted.Long.Accuracy:0.000})");
        Check(Fit(bare, A + "Optic_RMR_RM35") == null, "The RMR saddle needs a TA11 to sit on");

        Check(Fit(bare, "HDG_M700_Bipod_Harris") == null && Fit(bare, A + "BipodAdapter_KAC", "HDG_M700_Bipod_Harris") != null, "The Harris bipod needs the adapter on a rail");
        Check(Fit(Frame("M27IAR").defaultParts.ToList(), A + "FrontSight_HK416") != null && Fit(bare, A + "FrontSight_HK416") == null, "The HK416 front sight fits the M27 barrel only");
        foreach ((string magazine, int rounds) in new[] { ("Magazine_PMAG40", 40), ("Magazine_D60", 60) })
            Check(GraphWeaponAssembly.Solve(Fit(bare, A + magazine)).NodeFor(Part(A + magazine)).supported && Part(A + magazine).capacity == rounds, $"The {magazine} holds {rounds} rounds");

        // The M45A1's frame has a rail for a pistol light; its slide and grip safety also fit the old frame.
        const string P = "HDG_M1911_";
        List<GraphWeaponPartDef> old = Def<GraphWeaponFrameDef>("HDG_Frame_M1911").defaultParts.ToList();
        List<GraphWeaponPartDef> marine = Fit(old, P + "Frame_M45A1", P + "GripSafety_M45A1", P + "Slide_M45A1", P + "Grips_G10", P + "Hammer_Ring", "HDG_P320_Light_X300");
        Check(marine != null && !marine.Contains(Part(P + "GripSafety")) && marine.Contains(Part(P + "GripSafety_M45A1")) && marine.Contains(Part(P + "Barrel")) && marine.Contains(Part(P + "Magazine_7")), "The M45A1 grip safety replaces the old one and the frame keeps the rest of the pistol");
        Check(Fit(old, "HDG_P320_Light_X300") == null, "The old M1911 frame has no rail for a light");
        List<GraphWeaponPartDef> again = marine == null ? null : Fit(marine, P + "Frame");
        Check(again != null && !again.Contains(Part("HDG_P320_Light_X300")), "The old frame drops the light with the rail");
        Check(Fit(old, P + "Frame_M45A1")?.Contains(Part(P + "GripSafety")) == true, "The M45A1 frame keeps the grip safety that the pistol had");
        Check(Part(P + "GripSafety_M45A1").layers.All(l => l.motion == GraphPartMotion.GripSafety && l.swing != 0f), "The M45A1 grip safety is pressed in by the hand");
        Check(Part(P + "Magazine_11").capacity == 11, "The long M1911 magazine holds eleven rounds");

        // The M7 takes AR-15 pistol grips, carbine stocks and rail parts, but not the AR-15's magazines or barrels.
        const string M = "HDG_M7_";
        List<GraphWeaponPartDef> spear = Def<GraphWeaponFrameDef>("HDG_Frame_M7").defaultParts.ToList();
        List<GraphWeaponPartDef> irons = Fit(spear.Where(p => p.slot != "optic" && p.slot != "optic_mount" && p.slot != "suppressor").ToList(),
            A + "Grip_MOE", A + "Stock_M4", A + "RearSight_KAC_Up", A + "FrontSight_KAC_Up", A + "Optic_EXPS3", "HDG_MK22_RailSection");
        Check(irons != null && irons.Contains(Part(A + "RearSight_KAC_Up")) && irons.Contains(Part(A + "FrontSight_KAC_Up")) && irons.Contains(Part(M + "FlashHider")), "The M7 takes AR-15 grips, stocks and sights");
        Check(Fit(spear, A + "Magazine_30") == null && Fit(spear, A + "Barrel_145") == null, "The M7 does not take AR-15 magazines or barrels");
        Check(Fit(bare, M + "Magazine_25") == null, "The M7's magazine does not fit an AR-15");
        Check(Part(M + "Magazine_25").capacity == 25 && Part(M + "Magazine_25").magazineStack.rounds.Count == 25, "The M7's magazine holds and shows 25 rounds");

        // The M157 clamps to the rail itself, so it takes the place of a scope and its mount.
        List<GraphWeaponPartDef> guided = Fit(spear, A + "Optic_M157");
        Check(guided != null && !guided.Contains(Part(A + "ScopeMount_SIG")) && !guided.Contains(Part(A + "Optic_Tango6T")) && Fit(bare, A + "Optic_M157") != null, "The M157 replaces the scope and its mount on the M7 and fits an AR-15");

        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("HD_WW_HelodColonist"), Faction.OfPlayer, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25));
        GenSpawn.Spawn(pawn, spot, map, Rot4.East);
        pawn.drafter.Drafted = true;
        pawn.drafter.FireAtWill = false;
        foreach ((string name, string frame, List<GraphWeaponPartDef> parts) in new[]
        {
            ("razor", "MK18", Fit(bare, A + "ScopeMount_Geissele", A + "Optic_Razor", A + "RearSight_KAC", A + "FrontSight_KAC", A + "Magazine_D60", A + "BipodAdapter_KAC", "HDG_M700_Bipod_Harris")),
            ("tango", "MK18", Fit(bare, A + "ScopeMount_SIG", A + "Optic_Tango6T", A + "Magazine_PMAG40", A + "Stock_SLK", A + "Grip_SIG")),
            ("irons", "MK18", up),
            ("rmr", "MK18", backed),
            ("m27", "M27IAR", Fit(Frame("M27IAR").defaultParts.Where(p => p.slot != "optic" && p.slot != "optic_mount" && p.slot != "magnifier").ToList(), A + "FrontSight_HK416", A + "RearSight_KAC_Up")),
            ("m16a1", "M16A1", Fit(Frame("M16A1").defaultParts.ToList(), A + "Muzzle_3Prong")),
            ("m45a1", "", marine),
            ("pachmayr", "", Fit(old, P + "Slide_M45A1", P + "Grips_Pachmayr", P + "Magazine_11")),
            ("m7", "HDG_Frame_M7", spear),
            ("m157", "HDG_Frame_M7", guided),
            ("m7irons", "HDG_Frame_M7", irons),
        })
        {
            Check(parts != null, "The accessory build " + name + " goes together");
            if (parts == null) continue;
            pawn.equipment.DestroyAllEquipment();
            var gun = (ThingWithComps)ThingMaker.MakeThing((frame == "" ? Def<GraphWeaponFrameDef>("HDG_Frame_M1911") : frame.StartsWith("HDG_") ? Def<GraphWeaponFrameDef>(frame) : Frame(frame)).weapon);
            pawn.equipment.AddEquipment(gun);
            var graph = gun.GetComp<CompGraphModularWeapon>();
            graph.SetParts(parts);
            Check(graph.Performance.CanFire && graph.Assembly.nodes.All(n => n.supported), $"The accessory build {name} can fire: {string.Join(", ", graph.Performance.missingSlots)}");
            pawn.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(spot + IntVec3.East * 8), pawn.equipment.PrimaryEq.PrimaryVerb));
            for (int i = 0; i < 5; i++) Find.TickManager.DoSingleTick();
            Find.TickManager.Pause();
            Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted() + new Vector3(0.6f, 0f, 0f), 2.2f);
            yield return 60;
            Shot("accessory-" + name + ".png");
            yield return 5;
            var dialog = new Dialog_GraphModularWeapon(graph);
            Find.WindowStack.Add(dialog);
            yield return 90;
            Shot("accessory-" + name + "-window.png");
            yield return 5;
            dialog.Close();
        }
        pawn.Destroy();
    }
}
