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
    // The M250: its covers, pouches and barrels, the M7's muzzle devices and AR-15 parts on it, and a pouch change after real fire.
    IEnumerable<int> BeltGunChecks(Map map, IntVec3 spot)
    {
        const string M = "HDG_M250_", A = "HDG_AR15_", S = "HDG_M7_";
        GraphWeaponFrameDef frame = Def<GraphWeaponFrameDef>("HDG_Frame_M250");
        List<GraphWeaponPartDef> issued = frame.defaultParts.ToList();
        List<GraphWeaponPartDef> Fit(List<GraphWeaponPartDef> parts, params string[] names)
        {
            foreach (string name in names)
            {
                if (parts == null) return null;
                parts = GraphWeaponAssembly.Install(parts, Part(name), out _, out _);
            }
            return parts;
        }
        GraphWeaponPerformance Works(List<GraphWeaponPartDef> parts) => GraphWeaponPerformance.Evaluate(frame, GraphWeaponAssembly.Solve(parts), 1f);

        GraphWeaponPerformance plain = Works(issued);
        Check(plain.CanFire && plain.OpenBolt && plain.Capacity == 100 && plain.Burst == 0 && plain.GasState == GraphGasState.Nominal,
            $"The M250 fires from an open bolt with 100 rounds ({plain.Capacity}, {plain.RoundsPerMinute:0} rpm, {plain.MassKg:0.0} kg)");
        List<GraphWeaponPartDef> light = Fit(issued, M + "Pouch_50", M + "Barrel_13", M + "SideRail", A + "Laser_ANPEQ15_Side");
        Check(light != null && Works(light).CanFire && Works(light).Capacity == 50 && light.Contains(Part(S + "Suppressor")) && Works(light).MassKg < plain.MassKg,
            "The A1 barrel, the 50-round pouch and a laser on the side rail go on the M250");
        List<GraphWeaponPartDef> bare = issued.Where(p => p.slot != "optic").ToList();
        List<GraphWeaponPartDef> low = Fit(bare, M + "TopCover_Low", A + "Optic_EXPS3", A + "RearSight_KAC", A + "FrontSight_KAC");
        Check(low != null && GraphWeaponAssembly.Solve(low).nodes.All(n => n.supported), "The low cover takes a holographic sight and folding sights");
        Check(Fit(issued, M + "TopCover_Low")?.Contains(Part(A + "Optic_M157")) == true && Fit(low, M + "TopCover")?.Contains(Part(A + "Optic_EXPS3")) == true, "Sights stay on when the feed cover is changed");
        List<GraphWeaponPartDef> nato = Fit(issued, M + "Barrel_762_16"), natoFull = Fit(nato, S + "FlashHider_762", S + "Suppressor_762");
        Check(nato != null && !nato.Contains(Part(S + "FlashHider")) && !nato.Contains(Part(S + "Suppressor")) && natoFull != null && Works(natoFull).CanFire && Fit(nato, S + "FlashHider") == null,
            "The M250's 7.62mm barrel takes muzzle devices of its own bore only");
        GraphWeaponAssembly natoSolved = GraphWeaponAssembly.Solve(natoFull);
        Check(frame.ammunition.Where(o => GraphAmmo.MatchesCaliber(frame, natoSolved, o)).All(o => o.ammo.defName.Contains("762")) && GraphAmmo.DefaultForCaliber(frame, natoSolved).defName.Contains("762"),
            "It then loads 7.62mm cartridges");
        List<GraphWeaponPartDef> spear = Def<GraphWeaponFrameDef>("HDG_Frame_M7").defaultParts.ToList(), saw = Def<GraphWeaponFrameDef>("HDG_Frame_M249").defaultParts.ToList();
        Check(Fit(issued, S + "Magazine_25") == null && Fit(issued, S + "Barrel_13") == null && Fit(issued, "HDG_M249_Barrel_E2") == null && Fit(spear, M + "Barrel_16") == null && Fit(saw, M + "Pouch_100") == null,
            "Barrels, magazines and pouches do not cross between the M250, the M7 and the M249");
        List<GraphWeaponPartDef> folding = Fit(issued, S + "StockTube"), foldingFull = Fit(folding, A + "Stock_SLK");
        Check(folding != null && !folding.Contains(Part(M + "StockTube")) && foldingFull != null && GraphWeaponAssembly.Solve(foldingFull).nodes.All(n => n.supported) && Works(foldingFull).CanFire
            && Fit(folding, M + "Stock") != null && frame.AvailableParts.Contains(Part(S + "StockTube")) && !Def<GraphWeaponFrameDef>("HDG_Frame_M7").AvailableParts.Contains(Part(M + "StockTube")), "The M7's folding stock tube takes the place of the M250's own on the rail at the back");
        List<GraphWeaponPartDef> legless = issued.Where(p => p != Part(M + "Bipod")).ToList();
        Check(Part(M + "BipodMount").required && !Part(M + "Bipod").required && Works(legless).CanFire && Fit(legless, M + "Bipod") != null
            && issued.IndexOf(Part(M + "BipodMount")) >= 0, "The bipod's legs come off and its mount stays");
        foreach (string name in new[] { "Pouch_50", "Pouch_100" })
            Check(Part(M + name).magazineStack.rounds.Count == 8 && Part(M + name).label.Length > 0, $"The {name} shows its belt climbing to the feed tray");

        foreach (IntVec3 c in CellRect.CenteredOn(spot, 9))
        {
            foreach (Thing thing in c.GetThingList(map).ToList())
                if (thing is Pawn) continue;
                else if (thing.def.destroyable) thing.Destroy();
                else thing.DeSpawn();
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.roofGrid.SetRoof(c, null); map.fogGrid.Unfog(c);
        }
        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("HD_WW_HelodColonist"), Faction.OfPlayer, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25));
        GenSpawn.Spawn(pawn, spot, map, Rot4.East);
        pawn.drafter.Drafted = true;
        pawn.drafter.FireAtWill = false;
        void Look() => Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted() + new Vector3(0.6f, 0f, 0f), 2.2f);
        void Aim() => pawn.stances.SetStance(new Stance_Warmup(100000, new LocalTargetInfo(spot + IntVec3.East * 8), pawn.equipment.PrimaryEq.PrimaryVerb));
        CompGraphModularWeapon Hand(List<GraphWeaponPartDef> parts)
        {
            pawn.stances.CancelBusyStanceHard();
            pawn.equipment.DestroyAllEquipment();
            var gun = (ThingWithComps)ThingMaker.MakeThing(frame.weapon);
            pawn.equipment.AddEquipment(gun);
            gun.GetComp<CompGraphModularWeapon>().SetParts(parts);
            return gun.GetComp<CompGraphModularWeapon>();
        }
        CompGraphModularWeapon graph = null;
        foreach ((string name, List<GraphWeaponPartDef> parts) in new[] { ("a1", light), ("low", low), ("nato", natoFull), ("folding", foldingFull), ("issued", issued) })
        {
            graph = Hand(parts);
            Aim();
            for (int i = 0; i < 5; i++) Find.TickManager.DoSingleTick();
            Find.TickManager.Pause();
            Look();
            yield return 60;
            Shot("m250-" + name + ".png");
            yield return 5;
            var dialog = new Dialog_GraphModularWeapon(graph);
            Find.WindowStack.Add(dialog);
            yield return 90;
            Shot("m250-" + name + "-window.png");
            yield return 5;
            if (name == "issued")
            {
                dialog.SelectSlot("bipod");
                for (int i = 0; i < 1500 && dialog.BipodDown < 1f; i++) yield return 1;
                yield return 30;
                Shot("m250-bipod-window.png");
                yield return 5;
                Check(dialog.BipodDown == 1f, "The modding window unfolds the M250's bipod");
            }
            dialog.Close();
        }

        // Real fire at a wall, then a pouch change with rounds left and one with none.
        bool reloads = HelodraceBase.Instance.RaidOptions.personalReload;
        HelodraceBase.Instance.RaidOptions.personalReload = true;
        var magazine = graph.parent.GetComp<CompPersonalMagazine>();
        Check(magazine.Capacity == 100 && !magazine.SeparateChamber && magazine.Rounds == 100, $"The gun holds the pouch's rounds and none in the chamber ({magazine.Rounds} of {magazine.Capacity})");
        pawn.stances.CancelBusyStanceHard();
        Thing wall = GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.BlocksGranite), spot + IntVec3.East * 6, map);
        Verb verb = pawn.equipment.PrimaryEq.PrimaryVerb;
        Check(verb.TryStartCastOn(new LocalTargetInfo(wall)), "The M250 starts firing at a wall");
        for (int i = 0; i < 600 && (magazine.Rounds == 100 || verb.Bursting); i++) Find.TickManager.DoSingleTick();
        Check(magazine.Rounds < 100 && magazine.Rounds >= 90, $"A burst takes its rounds from the belt ({magazine.Rounds} left)");
        for (int run = 0; run < 2; run++)
        {
            string kind = run == 0 ? "tactical" : "empty";
            if (run == 1) for (int i = 0; i < 100; i++) magazine.NotifyShotFired();
            pawn.stances.CancelBusyStanceHard();
            GraphAnimVariant variant = run == 0 ? GraphAnimVariant.Tactical : GraphAnimVariant.Empty;
            Check(GraphWeaponAnimPlayer.Choose(graph, GraphAnimKind.Reload, variant, GraphStoppage.None)?.defName == (run == 0 ? "HDGA_M250_ReloadTactical" : "HDGA_M250_ReloadEmpty"), $"The M250 has its own {kind} reload");
            Look();
            magazine.StartReload(false, false);
            int ticks = 0;
            float[] marks = { 0.15f, 0.35f, 0.55f, 0.75f, 0.92f };
            int mark = 0;
            while (magazine.Reloading && ticks < 2000)
            {
                Find.TickManager.DoSingleTick();
                ticks++;
                if (mark < marks.Length && magazine.ReloadProgress >= marks[mark])
                {
                    yield return 2;
                    Shot($"m250-reload-{kind}-{mark}.png");
                    yield return 3;
                    mark++;
                }
            }
            Check(!magazine.Reloading && magazine.Rounds == 100 && ticks > 60, $"The {kind} pouch change fills the gun after {ticks} ticks ({magazine.Rounds} rounds)");
        }
        // Guns whose magazine art had rounds painted on: in the hand with a full magazine, one round and none, then through a reload.
        // A camera of its own, far closer than the game's allows, so that single rounds can be told apart.
        var lens = new GameObject("rounds-lens").AddComponent<Camera>();
        lens.CopyFrom(Find.Camera);
        lens.targetTexture = new RenderTexture(960, 640, 24);
        lens.orthographicSize = 0.55f;
        void Close(string file)
        {
            RenderTexture before = RenderTexture.active;
            RenderTexture.active = lens.targetTexture;
            var picture = new Texture2D(960, 640, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0f, 0f, 960f, 640f), 0, 0);
            RenderTexture.active = before;
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(output, file), picture.EncodeToPNG());
            UnityEngine.Object.Destroy(picture);
        }
        foreach (string name in new[] { "M1911", "M1Rifle", "M2Carbine", "M1918A2HAR", "M1919A6LMG", "M60E3" })
        {
            pawn.stances.CancelBusyStanceHard();
            pawn.equipment.DestroyAllEquipment();
            var gun = (ThingWithComps)ThingMaker.MakeThing(Def<GraphWeaponFrameDef>("HDG_Frame_" + name).weapon);
            pawn.equipment.AddEquipment(gun);
            var rounds = gun.GetComp<CompPersonalMagazine>();
            GraphWeaponPartDef box = gun.GetComp<CompGraphModularWeapon>().Assembly.Supported.First(n => n.def.slot == "magazine").def;
            int full = rounds.Rounds;
            foreach (int left in new[] { full, 2, 0 })
            {
                while (rounds.Rounds > left) rounds.NotifyShotFired();
                Aim();
                Find.TickManager.DoSingleTick();
                lens.transform.position = pawn.DrawPos + new Vector3(0.45f, 10f, 0f);
                yield return 40;
                Close($"rounds-{name}-{left}.png");
            }
            Check(rounds.Rounds == 0 && gun.GetComp<CompGraphModularWeapon>().MagazineRoundsShown(box) == 0, $"The empty {name} shows no rounds in its magazine");
            pawn.stances.CancelBusyStanceHard();
            rounds.StartReload(false, false);
            float[] marks = { 0.2f, 0.35f, 0.5f, 0.65f, 0.8f };
            int mark = 0;
            for (int ticks = 0; rounds.Reloading && ticks < 3000; ticks++)
            {
                Find.TickManager.DoSingleTick();
                if (mark == marks.Length || rounds.ReloadProgress < marks[mark]) continue;
                yield return 2;
                Close($"rounds-{name}-reload-{mark++}.png");
            }
            Check(rounds.Rounds == full, $"The {name} is full again after its reload ({rounds.Rounds} of {full})");
        }
        lens.targetTexture.Release();
        UnityEngine.Object.Destroy(lens.gameObject);
        HelodraceBase.Instance.RaidOptions.personalReload = reloads;
        if (!wall.Destroyed) wall.Destroy();
        pawn.Destroy();
        yield return 2;
    }
}
