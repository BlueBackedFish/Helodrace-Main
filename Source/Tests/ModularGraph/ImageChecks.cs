using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using UnityEngine;
using Verse;

namespace Helodrace.Tests.ModularGraph;

// The composed picture of a graph rifle: its icon, fire command icon and ground drawing show the current build, the
// picture is composed once per build and shared, and it lines up with the factory item texture.
public sealed partial class Checks
{
    // The composed picture beside the item texture, both on a mid-grey ground (engine texture rows go top-down).
    void SavePicture(string name, Waylith.Math.Color32[] picture, int size, int referenceSize, Waylith.Math.Color32[] reference)
    {
        int width = size + referenceSize;
        var sheet = new byte[width * size * 4];
        for (int i = 0; i < width * size; i++) { sheet[i * 4] = 128; sheet[i * 4 + 1] = 128; sheet[i * 4 + 2] = 128; sheet[i * 4 + 3] = 255; }
        Blit(sheet, width, BottomUp(picture, size), size, size, 0, 0, false, 128);
        if (reference.Length == referenceSize * referenceSize)
            Blit(sheet, width, BottomUp(reference, referenceSize), referenceSize, referenceSize, size, 0, false, 128);
        Png.Write(System.IO.Path.Combine(output, name), sheet, width, size);
        Write("PICTURE: " + name);
    }

    static Waylith.Math.Color32[] BottomUp(Waylith.Math.Color32[] pixels, int size)
    {
        var flipped = new Waylith.Math.Color32[pixels.Length];
        for (int y = 0; y < size; y++) Array.Copy(pixels, y * size, flipped, (size - 1 - y) * size, size);
        return flipped;
    }

    IEnumerable<int> ImageChecks(Map map)
    {
        // A cleared patch north of the centre, with a modified rifle on the ground and a drafted colonist holding one.
        IntVec3 spot = map.Center + new IntVec3(0, 0, 12);
        foreach (IntVec3 c in CellRect.CenteredOn(spot, 4))
        {
            foreach (Thing t in c.GetThingList(map).ToList()) if (t.def.destroyable && t is not Pawn) t.Destroy();
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.roofGrid.SetRoof(c, null); map.fogGrid.Unfog(c);
        }
        var ground = new List<Thing>();
        foreach ((string rifle, int dx) in new[] { ("HD_Gun_M4A1_Weapon", -1), ("HD_Gun_M4A1_Weapon", 1) })
            ground.Add(GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>(rifle)), spot + new IntVec3(dx, 0, 0), map));
        var groundComp = ground[0].TryGetComp<CompGraphModularWeapon>();
        List<GraphWeaponPartDef> modified = GraphWeaponAssembly.Install(groundComp.Parts.ToList(), Part("HDG_AR15_Barrel_20A2"), out _, out _);
        modified = GraphWeaponAssembly.Install(modified, Part("HDG_AR15_GasTube_Rifle"), out _, out _);
        modified = GraphWeaponAssembly.Install(modified, Part("HDG_AR15_Handguard_A2"), out _, out _);
        groundComp.SetParts(modified);
        var request = new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false, mustBeCapableOfViolence: true,
            fixedBiologicalAge: 25, fixedChronologicalAge: 25);
        Pawn holder = PawnGenerator.GeneratePawn(request);
        holder.equipment.DestroyAllEquipment();
        var heldRifle = (ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"));
        heldRifle.GetComp<CompGraphModularWeapon>().SetParts(modified.ToList());
        holder.equipment.AddEquipment(heldRifle);
        GenSpawn.Spawn(holder, spot + new IntVec3(0, 0, -2), map, Rot4.East);
        holder.drafter.Drafted = true;

        // Each factory picture covers the same pixels as the hand-made assembled item texture.
        foreach (GraphWeaponFrameDef frame in DefDatabase<GraphWeaponFrameDef>.AllDefsListForReading)
        {
            Thing rifle = ThingMaker.MakeThing(frame.weapon);
            GraphWeaponImage.Picture picture = GraphWeaponImage.PaintFor(rifle.TryGetComp<CompGraphModularWeapon>());
            Texture2D assembled = ContentFinder<Texture2D>.Get(frame.weapon.graphicData.texPath);
            Waylith.Rendering.Texture2D core = assembled.CoreTexture;
            core.EnsureCpuData();
            Waylith.Math.Color32[] reference = core.GetPixels32();
            // One cell, or more for a rifle longer than a cell with its outline (the M14), at the item texture's pixels per cell.
            Check(picture != null && assembled.width == assembled.height && picture.sizeCells >= 1f
                  && picture.size == Math.Max(assembled.width, (int)MathF.Ceiling(picture.sizeCells * assembled.width - 1e-3f)),
                $"{frame.defName} factory picture is {picture?.sizeCells:0.00} cells at the item texture's resolution ({picture?.size} px, {assembled.width} px a cell)");
            // The picture adds the outline around the rifle, so it covers the item texture and reaches no further than the
            // item texture grown by the outline's width (square growth, a little generous at corners).
            // A picture longer than a cell is compared shrunk into the one-cell item texture.
            int w = assembled.width, reach = (int)MathF.Ceiling(GraphWeaponOutline.Radius / picture.sizeCells) + 1;
            var solid = new bool[reference.Length];
            for (int i = 0; i < reference.Length; i++) solid[i] = reference[i].a >= 128;
            var rows = new bool[reference.Length];
            for (int y = 0; y < w; y++)
            {
                int last = int.MinValue;
                for (int x = 0; x < w; x++) if (solid[y * w + x]) last = x;
                    else if (x - last <= reach) rows[y * w + x] = true;
                last = int.MaxValue;
                for (int x = w - 1; x >= 0; x--) if (solid[y * w + x]) { last = x; rows[y * w + x] = true; }
                    else if (last - x <= reach) rows[y * w + x] = true;
            }
            var grownRef = new bool[reference.Length];
            for (int x = 0; x < w; x++)
            {
                int last = int.MinValue;
                for (int y = 0; y < w; y++) if (rows[y * w + x]) { last = y; grownRef[y * w + x] = true; }
                    else if (y - last <= reach) grownRef[y * w + x] = true;
                last = int.MaxValue;
                for (int y = w - 1; y >= 0; y--) if (rows[y * w + x]) last = y;
                    else if (last - y <= reach) grownRef[y * w + x] = true;
            }
            int both = 0, theirs = 0, mine = 0, inside = 0;
            for (int i = 0; i < reference.Length; i++)
            {
                int px = (int)((i % w + 0.5f) * picture.size / w), py = (int)((i / w + 0.5f) * picture.size / w);
                bool inMine = picture.pixels[py * picture.size + px].a >= 128;
                if (inMine) mine++;
                if (solid[i]) theirs++;
                if (inMine && solid[i]) both++;
                if (inMine && grownRef[i]) inside++;
            }
            float covered = theirs == 0 ? 0f : both / (float)theirs, within = mine == 0 ? 0f : inside / (float)mine;
            SavePicture(frame.defName + "-picture.png", picture.pixels, picture.size, assembled.width, reference);
            Check(covered > 0.95f && within > 0.98f,
                $"{frame.defName} factory picture lines up with its assembled item texture (covers {covered:0.000} of it; {within:0.000} of the picture lies within the texture grown by the outline)");
            rifle.Destroy();
        }

        // One picture per build: kept while the parts stay, replaced when they change, shared by rifles built alike.
        var first = (ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"));
        var second = (ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"));
        var comp = first.GetComp<CompGraphModularWeapon>();
        GraphWeaponImage.Image factory = GraphWeaponImage.ForNow(comp);
        Check(factory?.texture != null && factory.material != null && ReferenceEquals(GraphWeaponImage.ForNow(comp), factory),
            "The rifle's picture is composed once and reused while its parts stay");
        Check(ReferenceEquals(GraphWeaponImage.ForNow(second.GetComp<CompGraphModularWeapon>()), factory), "Rifles built alike share one picture");
        // Showing a rifle never waits for its picture: it composes over the next frames.
        var waiting = ((ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M4A1_Weapon"))).GetComp<CompGraphModularWeapon>();
        waiting.SetParts(waiting.Parts.Where(part => part.slot != Part("HDG_AR15_Muzzle_A1").slot).ToList());
        bool deferred = GraphWeaponImage.For(waiting) == null;
        for (int i = 0; i < 300 && GraphWeaponImage.For(waiting) == null; i++) yield return 1;
        Check(deferred && GraphWeaponImage.For(waiting)?.texture != null, "A new build's picture is composed in the background and then shown");
        waiting.parent.Destroy();
        List<GraphWeaponPartDef> factoryParts = comp.Parts.ToList();
        comp.SetParts(GraphWeaponAssembly.Install(comp.Parts.ToList(), Part("HDG_AR15_Barrel_20A2"), out _, out _));
        GraphWeaponImage.Image swapped = GraphWeaponImage.ForNow(comp);
        Check(swapped != null && !ReferenceEquals(swapped, factory) && swapped.sizeCells >= factory.sizeCells,
            $"Changing parts composes a new picture ({swapped?.sizeCells:0.000} cells with the 20-inch barrel)");
        comp.SetParts(factoryParts);
        Check(ReferenceEquals(GraphWeaponImage.ForNow(comp), factory), "Putting the factory parts back returns the factory picture");

        // Icons: the item icon and the fire command of a held rifle show the build.
        GraphWeaponImage.ForNow(groundComp);
        GraphWeaponImage.ForNow(heldRifle.GetComp<CompGraphModularWeapon>());
        Texture icon = Widgets.GetIconFor(ground[0], Vector2.one, null, false, out _, out _, out _, out _, out _);
        Check(icon != null && icon == GraphWeaponImage.ForNow(groundComp).texture && icon != ground[0].def.uiIcon,
            "A modified rifle's item icon is its composed picture");
        ThingWithComps held = holder.equipment.Primary;
        Command_VerbTarget command = holder.equipment.PrimaryEq.GetVerbsCommands().OfType<Command_VerbTarget>().First();
        Check(command.ownerThing == held && Widgets.GetIconFor(held, Vector2.one, null, false, out _, out _, out _, out _, out _)
                == GraphWeaponImage.ForNow(held.GetComp<CompGraphModularWeapon>()).texture,
            "The held rifle's fire command draws the rifle's composed picture as its icon");

        // Ground: the lying rifle prints its picture and hands its material to real-time drawing (racks, carrying), also through
        // the random-rotation wrapper the weapon base adds.
        Material groundMaterial = GraphWeaponImage.ForNow(groundComp).material;
        Check(ground[0].Graphic is Graphic_RandomRotated && ground[0].Graphic.MatSingleFor(ground[0]) == groundMaterial
              && ground[0].Graphic.MatAt(Rot4.North, ground[0]) == groundMaterial,
            $"A rifle on the ground and in real-time item drawing uses its composed picture ({ground[0].Graphic.GetType().Name} of "
            + $"{((Graphic)HarmonyLib.AccessTools.Field(typeof(Graphic_RandomRotated), "subGraphic").GetValue(ground[0].Graphic))?.GetType().Name}, "
            + $"material {ground[0].Graphic.MatSingleFor(ground[0])?.mainTexture?.name}: "
            + $"single {ground[0].Graphic.MatSingleFor(ground[0]) == groundMaterial}, at {ground[0].Graphic.MatAt(Rot4.North, ground[0]) == groundMaterial})");

        // Seen in game: the modified rifle on the ground, and the held rifle's icon in the gear tab and fire command.
        Find.Selector.ClearSelection();
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted() + new Vector3(0f, 0f, -0.8f), 3f);
        yield return 120;
        Shot("map-ground-pictures.png");
        yield return 60;
        Find.Selector.Select(holder);
        yield return 30;
        InspectPaneUtility.OpenTab(typeof(ITab_Pawn_Gear));
        yield return 120;
        Shot("icon-gear-and-command.png");
        yield return 60;
        Find.Selector.ClearSelection();
        yield return 5;
        first.Destroy();
        second.Destroy();
        foreach (Thing thing in ground) thing.Destroy();
        holder.Destroy();
        yield return 2;
    }
}
