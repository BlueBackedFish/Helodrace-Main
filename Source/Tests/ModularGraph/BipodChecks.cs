using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using UnityEngine;
using Verse;
namespace Helodrace.Tests.ModularGraph;
public sealed partial class Checks
{
    // Folding bipods: the legs come down while the wielder settles behind the rifle and while the modding window shows the part.
    IEnumerable<int> BipodChecks(Map map, IntVec3 spot)
    {
        GraphWeaponPartDef bipod = Part("HDG_M700_Bipod_Harris");
        GraphPartLayer leg = bipod.layers.First(l => l.texPath.EndsWith("BipodLeg")), spring = bipod.layers.First(l => l.texPath.EndsWith("BipodSpring"));
        System.Numerics.Vector2 Turn(System.Numerics.Vector2 p, GraphPartLayer l, float t)
        {
            float a = l.swing * t * MathF.PI / 180f;
            System.Numerics.Vector2 d = p - l.pivot.Value;
            return l.pivot.Value + new System.Numerics.Vector2(d.X * MathF.Cos(a) - d.Y * MathF.Sin(a), d.X * MathF.Sin(a) + d.Y * MathF.Cos(a));
        }
        // The spring's front eye sits on the strap of the leg.
        var hook = new System.Numerics.Vector2(1880f, 426f);
        float apart = Enumerable.Range(0, 11).Max(i => (Turn(hook, leg, i / 10f) - Turn(hook, spring, i / 10f)).Length());
        Check(leg.motion == GraphPartMotion.BipodLeg && spring.motion == GraphPartMotion.BipodLeg && apart < 14f, $"The bipod's spring stays hooked to its leg as they unfold (at most {apart:0.0} px apart)");

        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("HD_WW_HelodColonist"), Faction.OfPlayer, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25));
        pawn.equipment.DestroyAllEquipment();
        var gun = (ThingWithComps)ThingMaker.MakeThing(Def<GraphWeaponFrameDef>("HDG_Frame_M700").weapon);
        pawn.equipment.AddEquipment(gun);
        var graph = gun.GetComp<CompGraphModularWeapon>();
        foreach (string part in new[] { "HDG_M700_Stock_AICS", "HDG_M700_Magazine_AI10", bipod.defName })
        {
            List<GraphWeaponPartDef> next = GraphWeaponAssembly.Install(graph.Parts.ToList(), Part(part), out _, out _);
            Check(next != null, "Fits " + part + " on the M700");
            graph.SetParts(next);
        }
        GenSpawn.Spawn(pawn, spot, map, Rot4.East);
        pawn.drafter.Drafted = true;
        pawn.drafter.FireAtWill = false;
        pawn.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(spot + IntVec3.East * 8), pawn.equipment.PrimaryEq.PrimaryVerb));
        void Look() => Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted() + new Vector3(0.6f, 0f, 0f), 2.2f);
        for (int i = 0; i < 5; i++) Find.TickManager.DoSingleTick();
        Find.TickManager.Pause();
        Look();
        yield return 60;
        float folded = graph.BipodDown();
        Shot("bipod-folded.png");
        yield return 5;
        var mode = gun.GetComp<CompSharpshooterWeapon>();
        pawn.stances.CancelBusyStanceHard();
        bool on = mode.TrySetMode(true);
        pawn.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(spot + IntVec3.East * 8), pawn.equipment.PrimaryEq.PrimaryVerb));
        for (int i = 0; i < 12; i++) Find.TickManager.DoSingleTick();
        float half = graph.BipodDown();
        for (int i = 0; i < 20; i++) Find.TickManager.DoSingleTick();
        float down = graph.BipodDown();
        for (int i = 0; i < graph.PreparationTicks; i++) Find.TickManager.DoSingleTick();
        float ready = graph.BipodDown();
        Check(on && folded == 0f && half > 0f && half < 1f && down == 1f && graph.Braced && ready == 1f,
            $"The bipod unfolds while its wielder settles and stays down once ready (mode {on}, folded {folded:0.00}, {half:0.00}, {down:0.00}, braced {graph.Braced}, {ready:0.00})");
        Look();
        yield return 60;
        Shot("bipod-down.png");
        yield return 5;
        pawn.stances.CancelBusyStanceHard();
        mode.TrySetMode(false);
        for (int i = 0; i < 30; i++) Find.TickManager.DoSingleTick();
        Check(graph.BipodDown() == 0f, "The bipod folds again when the wielder leaves the mode");

        var dialog = new Dialog_GraphModularWeapon(graph);
        Find.WindowStack.Add(dialog);
        yield return 60;
        float before = dialog.BipodDown;
        dialog.SelectSlot(bipod.NodeKey);
        for (int i = 0; i < 1500 && dialog.BipodDown < 1f; i++) yield return 1;
        yield return 30;
        Shot("bipod-window.png");
        yield return 5;
        Check(before == 0f && dialog.BipodDown == 1f, "The modding window unfolds the bipod while it is selected");
        dialog.SelectSlot("stock");
        for (int i = 0; i < 1500 && dialog.BipodDown > 0f; i++) yield return 1;
        Check(dialog.BipodDown == 0f, "It folds when another part is selected");
        dialog.Close();
        pawn.Destroy();
        yield return 2;
    }
}
