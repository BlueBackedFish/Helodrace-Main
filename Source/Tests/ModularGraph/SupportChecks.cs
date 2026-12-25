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
    // A settled marksman lies down in the open and beside a wall, and lays the gun on low cover.
    IEnumerable<int> SupportChecks(Map map, IntVec3 spot)
    {
        foreach (IntVec3 cell in CellRect.CenteredOn(spot, 9))
        {
            foreach (Thing thing in cell.GetThingList(map).ToList())
                if (thing is Pawn) continue;
                else if (thing.def.destroyable) thing.Destroy();
                else thing.DeSpawn();
            map.terrainGrid.SetTerrain(cell, TerrainDefOf.Concrete);
        }
        // Every modular gun whose def has one firing verb takes its mode from its role, stock blows or not.
        var broken = new List<string>();
        foreach (GraphWeaponFrameDef frame in DefDatabase<GraphWeaponFrameDef>.AllDefsListForReading)
        {
            if (frame.weapon?.GetCompProperties<CompProperties_SharpshooterWeapon>() == null) continue;
            var thing = (ThingWithComps)ThingMaker.MakeThing(frame.weapon);
            var comp = thing.GetComp<CompSharpshooterWeapon>();
            Verb second = thing.GetComp<CompEquippable>().AllVerbs.ElementAtOrDefault(comp.Props.altVerbIndex);
            bool own = second != null && !second.IsMeleeAttack && !(second is Helodrace.ModernWar.Verb_ShootModularUnderbarrel);
            if (own ? comp.AltVerb != second : comp.Source == null || comp.AltVerb != null) broken.Add(frame.weapon.defName);
        }
        Check(broken.Count == 0, "No gun takes the blow of its stock for a firing mode: " + string.Join(", ", broken));

        Pawn Shooter(IntVec3 at, string gun)
        {
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("HD_WW_HelodColonist"), Faction.OfPlayer, canGeneratePawnRelations: false,
                mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25));
            pawn.equipment.DestroyAllEquipment();
            pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>(gun)));
            GenSpawn.Spawn(pawn, at, map, Rot4.East);
            pawn.drafter.Drafted = true;
            pawn.drafter.FireAtWill = false;
            return pawn;
        }
        CompSharpshooterWeapon Mode(Pawn pawn) => pawn.equipment.Primary.GetComp<CompSharpshooterWeapon>();
        void Aim(Pawn pawn, IntVec3 way) => pawn.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(pawn.Position + way * 8), pawn.equipment.PrimaryEq.PrimaryVerb));
        void Ticks(int count) { for (int i = 0; i < count; i++) Find.TickManager.DoSingleTick(); }

        IntVec3[] ways = { IntVec3.East, IntVec3.West, IntVec3.North, IntVec3.South };
        // Rows: open ground, sandbags, a wall end.
        var pawns = new List<Pawn>();
        var built = new List<Thing>();
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 4; i++)
            {
                IntVec3 at = spot + new IntVec3(i * 4 - 6, 0, 4 - row * 4);
                if (row > 0) built.Add(GenSpawn.Spawn(ThingMaker.MakeThing(row == 1 ? ThingDefOf.Sandbags : ThingDefOf.Wall, row == 1 ? ThingDefOf.Cloth : ThingDefOf.Steel), at + ways[i], map));
                pawns.Add(Shooter(at, "HD_Gun_M700_Weapon"));
            }
        CompSharpshooterWeapon first = Mode(pawns[0]);
        var graph = pawns[0].equipment.Primary.GetComp<CompGraphModularWeapon>();
        Check(first.Source == graph && graph.Role == Def<GraphWeaponRoleDef>("HDG_Role_Marksman") && first.HasAlternateMode && first.CanSwitchMode
              && pawns[0].equipment.PrimaryEq.GetVerbsCommands().OfType<Command_Action>().Any(), "The M700 offers its marksman mode");
        float rangeOff = pawns[0].equipment.Primary.GetStatValue(StatDefOf.RangedWeapon_RangeMultiplier);
        Check(pawns.All(p => Mode(p).TrySetMode(true)) && first.CurrentModeLabel.Contains(Def<GraphFireModeDef>("HDG_FireMode_Sniper").LabelCap.ToString())
              && first.SelectedVerb is Verb_Shoot, "It switches to " + first.CurrentModeLabel);
        Ticks(12);
        Check(pawns.All(p => !p.Downed && p.equipment.Primary != null), "The shooters are fit: " + string.Join(", ", pawns.Where(p => p.Downed || p.equipment.Primary == null).Select(p => p.LabelShort + " " + string.Join("/", p.health.hediffSet.hediffs.Select(h => h.def.defName)))));
        Check(pawns.All(p => SupportedFire.For(p) is SupportedFire fire && fire.Amount > 0f && fire.Amount < 1f), "They go down while the mode is getting ready");
        for (int i = 0; i < pawns.Count; i++) Aim(pawns[i], ways[i % 4]);
        Ticks(130);
        Check(first.ReadyToFire && Math.Abs(pawns[0].equipment.Primary.GetStatValue(StatDefOf.RangedWeapon_RangeMultiplier) / rangeOff - 1.15f) < 0.01f, "Settled, the M700 reaches further");
        for (int i = 0; i < pawns.Count; i++)
        {
            SupportedFire fire = SupportedFire.For(pawns[i]);
            SupportedFireKind expected = i / 4 == 1 ? SupportedFireKind.Cover : SupportedFireKind.Prone;
            Check(fire?.Kind == expected && fire.Amount == 1f, $"Row {i / 4} aiming {ways[i % 4]}: {fire?.Kind} at {fire?.Amount}, facing {fire?.Angle}");
        }
        // Row 0 lies in the open, row 1 stands at sandbags. The same shot, with the rest and without it.
        (float chance, string text) Shot2(Pawn from, Pawn at)
        {
            ShotReport report = ShotReport.HitReportFor(from, from.equipment.PrimaryEq.PrimaryVerb, at);
            return (report.AimOnTargetChance_StandardTarget, report.GetTextReadout());
        }
        Pawn enemy = Shooter(spot + new IntVec3(-6, 0, 8), "HD_Gun_M1911_Weapon"), near = Shooter(spot + new IntVec3(-6, 0, 6), "HD_Gun_M1911_Weapon");
        var atProne = Shot2(enemy, pawns[3]);
        var nearProne = Shot2(near, pawns[0]);
        var fromRest = Shot2(pawns[0], enemy);
        float modeOnly = first.AccuracyMultiplier;
        SupportedFire.For(pawns[3]).Reset();
        var atStanding = Shot2(enemy, pawns[3]);
        SupportedFire.For(pawns[0]).Reset();
        var nearStanding = Shot2(near, pawns[0]);
        var fromFeet = Shot2(pawns[0], enemy);
        string proneLine = "HD_SupportedFire_ProneTarget".Translate(0.7f.ToStringPercent()).Resolve();
        Check(Math.Abs(atProne.chance / atStanding.chance - 0.7f) < 0.01f && atProne.text.Contains(proneLine) && !atStanding.text.Contains(proneLine),
            $"A shooter lying down is harder to hit: {atProne.chance:0.000} against {atStanding.chance:0.000}");
        Check(nearProne.chance == nearStanding.chance, $"Up close lying down does not help: {nearProne.chance:0.000}");
        Check(fromRest.text.Contains((modeOnly * 1.1f).ToStringPercent()) && fromFeet.text.Contains(modeOnly.ToStringPercent()) && fromRest.chance > fromFeet.chance,
            $"A settled shooter hits more often: {fromRest.chance:0.000} against {fromFeet.chance:0.000}");
        string effect = "HD_SupportedFire_Effect".Translate(1.1f.ToStringPercent(), 0.7f.ToStringPercent(), "4.5").Resolve();
        Check(first.ModeDescription.Contains(effect) && !Mode(enemy).ModeDescription.Contains(effect), "The mode says so: " + first.ModeDescription.Replace("\n", " / "));
        enemy.Destroy();
        near.Destroy();
        Ticks(40);
        Find.TickManager.Pause();
        void Look(int row, float size) => Find.CameraDriver.SetRootPosAndSize((spot + new IntVec3(0, 0, 4 - row * 4)).ToVector3Shifted(), size);
        for (int row = 0; row < 3; row++)
        {
            Look(row, 4.6f);
            yield return 60;
            Shot($"support-{row}.png");
            yield return 5;
        }
        // Raised aims to either side, half way to the diagonal.
        IntVec3[] slants = { new IntVec3(2, 0, 1), new IntVec3(-2, 0, 1), new IntVec3(2, 0, -1), new IntVec3(-2, 0, -1) };
        for (int i = 0; i < 4; i++) { pawns[i].stances.CancelBusyStanceHard(); Aim(pawns[i], slants[i]); }
        Ticks(40);
        Find.TickManager.Pause();
        Look(0, 4.6f);
        yield return 60;
        Shot("support-slant.png");
        yield return 5;
        // No target: they wait where they are, gun forward.
        foreach (Pawn pawn in pawns) pawn.stances.CancelBusyStanceHard();
        Ticks(30);
        Check(pawns.All(p => SupportedFire.For(p)?.Amount == 1f), "Drafted, they stay settled between targets");
        Find.TickManager.Pause();
        Look(0, 4.6f);
        yield return 60;
        Shot("support-waiting.png");
        yield return 5;
        pawns[0].drafter.Drafted = false;
        Ticks(400);
        Check(SupportedFire.For(pawns[0]) == null, "Off duty, a pawn with the mode left on stands up");
        pawns[1].pather.StartPath(pawns[1].Position + IntVec3.North * 2, Verse.AI.PathEndMode.OnCell);
        Ticks(15);
        Check(SupportedFire.For(pawns[1]) == null, "Walking off, the shooter is on their feet");
        // Quick modes are fired standing.
        Pawn quick = Shooter(spot + new IntVec3(0, 0, 8), "HD_Gun_M1911_Weapon");
        bool on = Mode(quick).TrySetMode(true);
        Aim(quick, IntVec3.East);
        Ticks(40);
        Check(on && SupportedFire.For(quick) == null, "A pistol's mode is fired standing: " + Mode(quick).CurrentModeLabel);
        quick.Destroy();
        foreach (Pawn pawn in pawns) pawn.Destroy();
        // Without hair, to see the head sit on the neck: lying, resting on sandbags and standing.
        var bald = new List<Pawn>();
        int[] lines = { 7, 0, -8 };
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 4; i++)
            {
                Pawn pawn = Shooter(spot + new IntVec3(i * 4 - 6, 0, lines[row]), "HD_Gun_M700_Weapon");
                pawn.story.hairDef = HairDefOf.Bald;
                pawn.Drawer.renderer.SetAllGraphicsDirty();
                if (row < 2) Mode(pawn).TrySetMode(true);
                Aim(pawn, ways[i]);
                bald.Add(pawn);
            }
        Ticks(130);
        for (int row = 0; row < 3; row++)
        {
            Find.TickManager.Pause();
            Find.CameraDriver.SetRootPosAndSize((spot + new IntVec3(0, 0, lines[row])).ToVector3Shifted(), 4.6f);
            yield return 60;
            Shot($"support-bald-{row}.png");
            yield return 5;
        }
        foreach (Pawn pawn in bald) pawn.Destroy();
        foreach (Thing thing in built) thing.Destroy();
        yield return 2;
    }
}
