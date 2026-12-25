using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Tests.ModularGraph;

// Guns out of the hands and in the weather: the sling each rifle takes, the rifle on the back in all four facings, the gun
// beside or in the arms of a sleeper, rain on a rifle under the open sky, and the shimmer over a hot barrel.
public sealed partial class Checks
{
    static readonly Dictionary<string, int> SlingPoints = new Dictionary<string, int>
    {
        ["HD_Gun_M1897_Weapon"] = 1, ["HD_Gun_M3A1_Weapon"] = 1, ["HD_Gun_M14_Weapon"] = 2, ["HD_Gun_M700_Weapon"] = 2,
        ["HD_Gun_M1941_Weapon"] = 2, ["HD_Gun_M1903A4_Weapon"] = 3,
    };

    IEnumerable<int> CarryChecks(Map map, IntVec3 spot)
    {
        // Which sling each rifle takes.
        var rifles = new List<(ThingDef def, int points)>();
        foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.HasComp(typeof(CompGraphModularWeapon))))
        {
            Thing thing = ThingMaker.MakeThing(def);
            var comp = thing.TryGetComp<CompGraphModularWeapon>();
            if (comp?.Frame == null) continue;
            int points = GraphSlingLayout.For(comp.Assembly).Points;
            rifles.Add((def, points));
            Write($"  sling: {def.defName} {points} point(s)");
        }
        foreach (var expected in SlingPoints)
        {
            var found = rifles.Where(r => r.def.defName == expected.Key).ToList();
            if (found.Count == 0) { Write("  sling: no Def named " + expected.Key); continue; }
            Check(found[0].points == expected.Value, $"{expected.Key} takes a {expected.Value}-point sling ({found[0].points})");
        }
        Check(new[] { 1, 2, 3 }.All(n => rifles.Any(r => r.points == n)), "Rifles with one, two and three sling points exist");

        // Who holds the gun asleep is fixed by the pawn's ID.
        int huggers = Enumerable.Range(1, 20000).Count(GraphWeaponCarry.HugsByNature);
        Check(Math.Abs(huggers / 200f - GraphWeaponCarry.HuggersPerHundred) < 1.5f && GraphWeaponCarry.HugsByNature(1234) == GraphWeaponCarry.HugsByNature(1234),
            $"{huggers / 200f:0.0}% of pawn IDs sleep holding the gun");

        foreach (IntVec3 c in CellRect.CenteredOn(spot, 9))
        {
            if (!c.InBounds(map)) continue;
            foreach (Thing t in c.GetThingList(map).ToList()) if (t.def.destroyable) t.Destroy();
            map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete); map.roofGrid.SetRoof(c, null); map.fogGrid.Unfog(c);
        }
        Find.TickManager.Pause();
        // Closer than the game lets the player zoom, to see the details.
        float closest = Find.CameraDriver.config.sizeRange.min;
        Find.CameraDriver.config.sizeRange.min = 2f;
        // Around noon, so the pictures are bright.
        Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + 15000);
        Find.WindowStack.TryRemove(typeof(LudeonTK.EditWindow_Log), false);

        foreach (int wait in StyleChecks(map, spot)) yield return wait;
        foreach (int wait in LeanChecks(map, spot)) yield return wait;

        // On the back: a row per kind of sling, a column per facing.
        var spawned = new List<Thing>();
        var shown = new[] { 1, 2, 3 }.Select(n => rifles.First(r => r.points == n).def).ToList();
        for (int row = 0; row < shown.Count; row++)
            for (int facing = 0; facing < 4; facing++)
            {
                Pawn pawn = Carrier(shown[row], GraphCarryStyle.Back);
                GenSpawn.Spawn(pawn, spot + new IntVec3(facing * 2 - 3, 0, 2 - row * 2), map, new Rot4(facing));
                spawned.Add(pawn);
            }
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 3.5f);
        yield return 60;
        for (int i = 0; i < spawned.Count; i++) spawned[i].Rotation = new Rot4(i % 4);
        yield return 5;
        Check(spawned.Cast<Pawn>().All(p => !p.Drafted && !p.equipment.Primary.TryGetComp<CompGraphModularWeapon>().DrawnInHands),
            "Undrafted pawns do not have the rifle in their hands");
        Shot("carry-slung.png");
        yield return 10;
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 24f);
        yield return 30;
        Shot("carry-slung-far.png");
        yield return 10;
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 3.5f);
        foreach (Pawn pawn in spawned.Cast<Pawn>()) pawn.drafter.Drafted = true;
        for (int i = 0; i < 3; i++) Find.TickManager.DoSingleTick();
        yield return 30;
        Shot("carry-drafted.png");
        yield return 10;
        foreach (Thing thing in spawned) thing.Destroy();
        spawned.Clear();

        foreach (int wait in AimChecks(map, spot)) yield return wait;

        // Asleep in beds with the head toward each side; the upper row leaves the gun beside them, the lower row holds it.
        for (int i = 0; i < 8; i++)
        {
            bool hug = i >= 4;
            Pawn pawn = Carrier(i % 4 == 3 ? Def<ThingDef>("Gun_BoltActionRifle") : shown[i % 4 % shown.Count]);
            for (int tries = 0; GraphWeaponCarry.HugsByNature(pawn.thingIDNumber) != hug && tries < 400; tries++)
            { pawn.Destroy(); pawn = Carrier(i % 4 == 3 ? Def<ThingDef>("Gun_BoltActionRifle") : shown[i % 4 % shown.Count]); }
            Check(GraphWeaponCarry.Hugs(pawn) == hug, "A sleeper who " + (hug ? "holds" : "puts down") + " the gun is found");
            IntVec3 at = spot + new IntVec3(i % 4 * 3 - 5, 0, hug ? -3 : 2);
            var bed = (Building_Bed)GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Bed, ThingDefOf.WoodLog), at, map, new Rot4(i % 4));
            bed.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(pawn, bed.GetSleepingSlotPos(0), map);
            pawn.ownership.ClaimBedIfNonMedical(bed);
            Job sleep = JobMaker.MakeJob(JobDefOf.LayDown, bed);
            sleep.forceSleep = true;
            pawn.jobs.StartJob(sleep, JobCondition.InterruptForced);
            spawned.Add(bed);
            spawned.Add(pawn);
        }
        for (int i = 0; i < 30; i++) Find.TickManager.DoSingleTick();
        Check(spawned.OfType<Pawn>().All(p => p.GetPosture().Laying()), "The sleepers lie down: " + string.Join(", ", spawned.OfType<Pawn>().Select(p => p.CurJobDef?.defName + " " + p.GetPosture())));
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 4.5f);
        yield return 60;
        Shot("carry-asleep.png");
        yield return 10;
        foreach (Thing thing in spawned) if (!thing.Destroyed) thing.Destroy();
        spawned.Clear();

        // In a cryptosleep casket everyone holds the gun, whatever they do in bed.
        Pawn frozen = Carrier(shown[1]);
        for (int tries = 0; GraphWeaponCarry.HugsByNature(frozen.thingIDNumber) && tries < 400; tries++) { frozen.Destroy(); frozen = Carrier(shown[1]); }
        var casket = (Building_CryptosleepCasket)GenSpawn.Spawn(ThingMaker.MakeThing(Def<ThingDef>("CryptosleepCasket")), spot, map, Rot4.South);
        Check(!GraphWeaponCarry.Hugs(frozen) && casket.TryAcceptThing(frozen, false) && GraphWeaponCarry.Hugs(frozen),
            "A pawn that puts the gun down in bed holds it in a cryptosleep casket");
        yield return 10;
        casket.Destroy();
        if (!frozen.Destroyed) frozen.Destroy();

        // Rain: the open sky wets a rifle on the ground and one on the back; a roof keeps it dry.
        WeatherDef before = map.weatherManager.curWeather;
        map.weatherManager.curWeather = map.weatherManager.lastWeather = Def<WeatherDef>("Rain");
        map.weatherManager.curWeatherAge = 100000;
        IntVec3 roofed = spot + new IntVec3(3, 0, 0);
        map.roofGrid.SetRoof(roofed, RoofDefOf.RoofConstructed);
        Thing open = GenSpawn.Spawn(ThingMaker.MakeThing(shown[1]), spot + new IntVec3(-2, 0, 0), map);
        Thing dry = GenSpawn.Spawn(ThingMaker.MakeThing(shown[1]), roofed, map);
        Pawn wetPawn = Carrier(shown[1]);
        GenSpawn.Spawn(wetPawn, spot, map, Rot4.North);
        spawned.Add(open); spawned.Add(dry); spawned.Add(wetPawn);
        var openComp = open.TryGetComp<CompGraphModularWeapon>();
        var dryComp = dry.TryGetComp<CompGraphModularWeapon>();
        var heldComp = wetPawn.equipment.Primary.TryGetComp<CompGraphModularWeapon>();
        for (int i = 0; i < 1500; i++)
        {
            Find.TickManager.DoSingleTick();
            if (i % 60 == 0) { _ = openComp.Thermal; _ = dryComp.Thermal; _ = heldComp.Thermal; wetPawn.Position = spot; }
        }
        Check(map.weatherManager.RainRate > 0.05f, $"It rains ({map.weatherManager.RainRate:0.00})");
        Check(openComp.Thermal.wetBody > 0.5f && heldComp.Thermal.wetBody > 0.5f, $"Rain wets a rifle on the ground ({openComp.Thermal.wetBody:0.00}) and a carried one ({heldComp.Thermal.wetBody:0.00})");
        Check(dryComp.Thermal.wetBody == 0f, "A rifle under a roof stays dry");
        // The water films are painted in the background; a rifle on the ground is printed again once they are ready.
        yield return 60;
        for (int i = 0; i < 300; i++) { Find.TickManager.DoSingleTick(); Stay(Rot4.North); }
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 2.5f);
        yield return 60;
        Shot("carry-rain.png");
        yield return 10;

        // Hot barrel: dries its own front, and the air over it shimmers.
        map.weatherManager.curWeather = map.weatherManager.lastWeather = before;
        wetPawn.drafter.Drafted = true;
        foreach (IntVec3 c in CellRect.CenteredOn(spot, 2)) map.terrainGrid.SetTerrain(c, TerrainDefOf.WoodPlankFloor);
        heldComp.Thermal.heat = 260f;
        for (int i = 0; i < 300; i++) { Find.TickManager.DoSingleTick(); if (i % 30 == 0) heldComp.Thermal.heat = 260f; Stay(Rot4.East); }
        Check(heldComp.Thermal.wetFront < heldComp.Thermal.wetBody * 0.6f, $"The hot barrel dries first ({heldComp.Thermal.wetFront:0.00} against {heldComp.Thermal.wetBody:0.00})");
        yield return 20;
        Shot("carry-hot.png");
        yield return 10;
        heldComp.Thermal.heat = 0f;
        yield return 5;
        Shot("carry-cold.png");
        yield return 10;
        void Stay(Rot4 facing)
        {
            wetPawn.pather.StopDead();
            wetPawn.Position = spot;
            wetPawn.Notify_Teleported(false);
            wetPawn.Rotation = facing;
        }
        foreach (Thing thing in spawned) if (!thing.Destroyed) thing.Destroy();
        map.roofGrid.SetRoof(roofed, null);
        Find.CameraDriver.config.sizeRange.min = closest;
        yield return 2;
    }

    /// <summary>A pawn whose ID makes it carry a rifle that way and put the gun down asleep.</summary>
    static Pawn Carrier(ThingDef gun, GraphCarryStyle style)
    {
        bool Fits(int id) => GraphWeaponCarry.StyleOf(id) == style && !GraphWeaponCarry.HugsByNature(id);
        for (int tries = 0; tries < 20; tries++)
        {
            // The pawn takes the next free ID; skip those that do not fit.
            while (!Fits(Find.UniqueIDsManager.GetNextThingID() + 1)) { }
            Pawn pawn = Carrier(gun);
            if (Fits(pawn.thingIDNumber)) return pawn;
            pawn.Destroy();
        }
        throw new InvalidOperationException("No pawn carries " + gun + " the " + style + " way");
    }

    /// <summary>Every way of carrying a rifle, a row each, in all four facings.</summary>
    IEnumerable<int> StyleChecks(Map map, IntVec3 spot)
    {
        var styles = (GraphCarryStyle[])Enum.GetValues(typeof(GraphCarryStyle));
        foreach (GraphCarryStyle style in styles)
        {
            float share = Enumerable.Range(1, 20000).Count(id => GraphWeaponCarry.StyleOf(id) == style) / 200f;
            Check(share > 5f && (style != GraphCarryStyle.Hand || share < 15f), $"{share:0.0}% of pawn IDs carry the rifle the {style} way");
        }
        foreach (string gun in new[] { "HD_Gun_M700_Weapon", "HD_Gun_M1Garand_Weapon", "HD_Gun_M1A1Harrington_Weapon" })
        {
            var pawns = new List<Pawn>();
            for (int row = 0; row < styles.Length; row++)
                for (int facing = 0; facing < 4; facing++)
                {
                    Pawn pawn = Carrier(Def<ThingDef>(gun), styles[row]);
                    GenSpawn.Spawn(pawn, spot + new IntVec3(facing * 2 - 3, 0, 3 - row * 2), map, new Rot4(facing));
                    pawns.Add(pawn);
                }
            Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 4.2f);
            yield return 40;
            for (int i = 0; i < pawns.Count; i++) pawns[i].Rotation = new Rot4(i % 4);
            yield return 5;
            Shot("carry-styles-" + gun + ".png");
            yield return 10;
            foreach (Pawn pawn in pawns) pawn.Destroy();
        }
    }

    /// <summary>Guns leaned on walls, benches and chairs by pawns that sit, work and sleep.</summary>
    IEnumerable<int> LeanChecks(Map map, IntVec3 spot)
    {
        var things = new List<Thing>();
        Thing Put(ThingDef def, IntVec3 at, Rot4 rot, ThingDef stuff = null)
        {
            Thing thing = GenSpawn.Spawn(ThingMaker.MakeThing(def, stuff), at, map, rot);
            thing.SetFaction(Faction.OfPlayer);
            things.Add(thing);
            return thing;
        }
        Pawn Person(string gun, IntVec3 at, Rot4 rot)
        {
            Pawn pawn = Carrier(Def<ThingDef>(gun), GraphCarryStyle.Back);
            GenSpawn.Spawn(pawn, at, map, rot);
            things.Add(pawn);
            return pawn;
        }
        void Busy(Pawn pawn, bool work)
        {
            Job job = JobMaker.MakeJob(JobDefOf.Wait, 9999);
            if (work) job.workGiverDef = DefDatabase<WorkGiverDef>.AllDefsListForReading.First();
            pawn.jobs.StartJob(job, JobCondition.InterruptForced);
        }
        // A wall along the north, a bench on it, a table with chairs, a side wall, and beds: near the wall and in the open.
        for (int x = -7; x <= 7; x++) Put(ThingDefOf.Wall, spot + new IntVec3(x, 0, 4), Rot4.North, ThingDefOf.WoodLog);
        for (int z = 0; z < 4; z++) Put(ThingDefOf.Wall, spot + new IntVec3(7, 0, z), Rot4.North, ThingDefOf.WoodLog);
        Put(Def<ThingDef>("HandTailoringBench"), spot + new IntVec3(-4, 0, 3), Rot4.South, ThingDefOf.WoodLog);
        Put(Def<ThingDef>("Table2x2c"), spot + new IntVec3(0, 0, 0), Rot4.North, ThingDefOf.WoodLog);
        ThingDef chair = Def<ThingDef>("DiningChair");
        Put(chair, spot + new IntVec3(0, 0, -1), Rot4.North, ThingDefOf.WoodLog);
        Put(chair, spot + new IntVec3(2, 0, 1), Rot4.West, ThingDefOf.WoodLog);
        Put(chair, spot + new IntVec3(-5, 0, -3), Rot4.South, ThingDefOf.WoodLog);
        Pawn bench = Person("HD_Gun_M700_Weapon", spot + new IntVec3(-4, 0, 2), Rot4.North);
        Pawn north = Person("HD_Gun_M1Garand_Weapon", spot + new IntVec3(0, 0, -1), Rot4.North);
        Pawn west = Person("HD_Gun_M14_Weapon", spot + new IntVec3(2, 0, 1), Rot4.West);
        Pawn alone = Person("HD_Gun_M1941_Weapon", spot + new IntVec3(-5, 0, -3), Rot4.South);
        Pawn field = Person("HD_Gun_M1941_Weapon", spot + new IntVec3(-2, 0, -4), Rot4.South);
        Pawn wall = Person("HD_Gun_M1903A4_Weapon", spot + new IntVec3(6, 0, 1), Rot4.East);
        Busy(bench, true); Busy(north, false); Busy(west, false); Busy(alone, false); Busy(field, true); Busy(wall, true);
        var sleepers = new List<Pawn>();
        foreach (var (gun, x, z) in new[] { ("HD_Gun_M700_Weapon", 4, 2), ("Gun_BoltActionRifle", -1, 3), ("HD_Gun_M14_Weapon", 5, -4), ("HD_Gun_M1911_Weapon", 1, 3) })
        {
            var bed = (Building_Bed)Put(ThingDefOf.Bed, spot + new IntVec3(x, 0, z), Rot4.South, ThingDefOf.WoodLog);
            Pawn pawn = Person(gun, bed.GetSleepingSlotPos(0), Rot4.South);
            pawn.ownership.ClaimBedIfNonMedical(bed);
            Job sleep = JobMaker.MakeJob(JobDefOf.LayDown, bed);
            sleep.forceSleep = true;
            pawn.jobs.StartJob(sleep, JobCondition.InterruptForced);
            sleepers.Add(pawn);
        }
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 5.5f);
        yield return 40;
        for (int i = 0; i < 100; i++) { Find.TickManager.DoSingleTick(); if (i % 20 == 0) yield return 1; }
        bench.Rotation = Rot4.North; north.Rotation = Rot4.North; west.Rotation = Rot4.West; alone.Rotation = Rot4.South; wall.Rotation = Rot4.East;
        yield return 10;
        foreach (var (pawn, asleep, leans, what) in new[]
        {
            (bench, false, true, "at a bench"), (north, false, true, "in a chair south of a table"), (west, false, true, "in a chair east of a table"),
            (alone, false, true, "in a chair in the open"), (field, false, false, "working in the open"), (wall, false, true, "working by a wall"),
            (sleepers[0], true, true, "asleep near a wall"), (sleepers[2], true, false, "asleep in the open"),
        })
        {
            GraphLeanSpot found = GraphWeaponLean.For(pawn, asleep);
            Check(found != null == leans, $"The gun of a pawn {what} {(leans ? "is leaned on something" : "stays with it")}"
                + (found == null ? "" : $" ({found.cell - pawn.Position} on {found.against - found.cell}, foot {found.foot})"));
        }
        Shot("carry-lean.png");
        yield return 10;
        north.pather.StartPath(spot + new IntVec3(3, 0, -5), PathEndMode.OnCell);
        for (int i = 0; i < 5; i++) Find.TickManager.DoSingleTick();
        Check(GraphWeaponLean.For(north, false) == null, "A pawn that walks off takes its gun along");
        for (int i = things.Count - 1; i >= 0; i--) if (!things[i].Destroyed) things[i].Destroy();
        yield return 5;
    }

    /// <summary>Taking aim: shouldered in the upper two rows, from the hip in the rest, a column per direction.</summary>
    IEnumerable<int> AimChecks(Map map, IntVec3 spot)
    {
        var rows = new (string gun, bool special)[] { ("HD_Gun_M4A1_Weapon", false), ("HD_Gun_ColtSAA_Weapon", false), ("HD_Gun_P320_Weapon", false), ("HD_Gun_ColtSAA_Weapon", true),
            ("HD_Gun_Henry_Weapon", true), ("HD_Gun_WinM1887_Weapon", true) };
        // A gun with a mode verb of its own fires it as the def says, whatever its role would do.
        foreach (GraphWeaponFrameDef frame in DefDatabase<GraphWeaponFrameDef>.AllDefsListForReading)
        {
            ThingDef def = frame.weapon;
            if (def?.GetCompProperties<CompProperties_SharpshooterWeapon>() == null) continue;
            Pawn pawn = Carrier(def);
            GenSpawn.Spawn(pawn, spot, map);
            var mode = pawn.equipment.Primary.TryGetComp<CompSharpshooterWeapon>();
            var graph = pawn.equipment.Primary.TryGetComp<CompGraphModularWeapon>();
            if (mode.AltVerb == null) { pawn.Destroy(); continue; }
            float usual = pawn.equipment.Primary.GetStatValue(StatDefOf.RangedWeapon_Cooldown);
            float usualAim = pawn.equipment.PrimaryEq.PrimaryVerb.WarmupTime;
            int usualShots = pawn.equipment.PrimaryEq.PrimaryVerb.BurstShotCount;
            bool on = mode.TrySetMode(true);
            Verb verb = mode.AltVerb;
            Check(on == mode.CanUseSharpshooterMode && (!on || pawn.equipment.PrimaryEq.PrimaryVerb == verb) && verb.BurstShotCount == verb.verbProps.burstShotCount && verb.TicksBetweenBurstShots == verb.verbProps.ticksBetweenBurstShots,
                $"{def.defName} in {(on ? mode.CurrentModeLabel : "a mode its holder lacks")}: {usualShots} -> {verb.BurstShotCount} shots every {verb.TicksBetweenBurstShots} ticks to {verb.EffectiveRange:0.0} cells (its role {graph.Role?.defName} would fire {graph.FireMode?.BurstShots(graph.Stats?.BurstShots ?? 1)}), "
                + $"aim {usualAim:0.00} -> {verb.WarmupTime:0.00} s, recovery {usual:0.00} -> {pawn.equipment.Primary.GetStatValue(StatDefOf.RangedWeapon_Cooldown):0.00} s");
            pawn.Destroy();
        }
        var directions = new[] { new IntVec3(6, 0, 0), new IntVec3(6, 0, -6), new IntVec3(0, 0, -6), new IntVec3(-6, 0, 0), new IntVec3(-6, 0, 6), new IntVec3(0, 0, 6) };
        var pawns = new List<Pawn>();
        for (int row = 0; row < rows.Length; row++)
            for (int i = 0; i < directions.Length; i++)
            {
                Pawn pawn = Carrier(Def<ThingDef>(rows[row].gun));
                GenSpawn.Spawn(pawn, spot + new IntVec3(i * 2 - 5, 0, 4 - row * 2), map);
                pawn.drafter.Drafted = true;
                var mode = pawn.equipment.Primary.TryGetComp<CompSharpshooterWeapon>();
                if (rows[row].special) Check(mode.TrySetMode(true), rows[row].gun + " goes into its special mode");
                pawns.Add(pawn);
            }
        Find.CameraDriver.SetRootPosAndSize(spot.ToVector3Shifted(), 5.2f);
        for (int i = 0; i < 3; i++) Find.TickManager.DoSingleTick();
        yield return 60;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            IntVec3 to = pawn.Position + directions[i % directions.Length];
            pawn.stances.SetStance(new Stance_Warmup(9999, to, pawn.equipment.PrimaryEq.PrimaryVerb));
            pawn.Rotation = Rot4.FromAngleFlat((to - pawn.Position).AngleFlat);
        }
        yield return 5;
        for (int i = 0; i < pawns.Count; i++)
        {
            // The modular guns record where they were drawn; the game's own place is 0.4 cells ahead, and ours 0.05 up.
            float angle = directions[i % directions.Length].AngleFlat;
            var drawn = ((GraphAimPose)HarmonyLib.AccessTools.Field(typeof(CompGraphModularWeapon), "lastAim").GetValue(pawns[i].equipment.Primary.TryGetComp<CompGraphModularWeapon>())).origin;
            float raised = drawn.Z - (pawns[i].DrawPos.z + 0.4f * (float)Math.Cos(angle * Math.PI / 180) + 0.05f);
            bool hip = rows[i / directions.Length].special;
            HandgunStance stance = hip ? HandgunStance.None : HandgunStanceExtension.For(pawns[i].equipment.Primary.def);
            // A handgun is held out along the aim besides.
            System.Numerics.Vector3 held = HelodAimHeight.Offset(pawns[i], pawns[i].equipment.Primary, angle);
            float away = 0f;
            if (stance != HandgunStance.None)
            {
                away = held.X / (float)Math.Sin(angle * Math.PI / 180 + 1e-4);
                if (i % directions.Length == 0) Check(away > 0.08f && Math.Abs(drawn.X - (pawns[i].DrawPos.x + 0.4f + away)) < 0.05f, $"{rows[i / directions.Length].gun} is held out {away:0.00} cells further ({stance})");
                raised -= held.Z - HelodAimHeight.Offset(pawns[i], pawns[i].equipment.Primary, 90f).Z;
            }
            Check(HelodAimHeight.FromHip(pawns[i], pawns[i].equipment.Primary) == hip && (hip ? raised < 0.05f : raised > 0.09f),
                $"{rows[i / directions.Length].gun} aimed at {angle:0} from the {(hip ? "hip" : "shoulder")} is drawn {raised:0.00} above the game's height");
            bool still = HelodAimHeight.HeadMove(pawns[i], pawns[i].Rotation) == System.Numerics.Vector3.Zero && HelodAimHeight.Lean(pawns[i], pawns[i].Rotation) == 0f;
            bool upright = hip || stance == HandgunStance.OneHanded || stance == HandgunStance.Isosceles && !pawns[i].Rotation.IsHorizontal;
            Check(still == upright && HelodAimHeight.InOneHand(pawns[i]) == (stance == HandgunStance.OneHanded),
                $"{rows[i / directions.Length].gun} aimed at {angle:0} ({(hip ? "hip" : stance == HandgunStance.None ? "shoulder" : stance.ToString())}) {(upright ? "leaves the head and body alone" : "bends the head and body to the gun")}");
        }
        Shot("carry-aim.png");
        yield return 10;
        Find.CameraDriver.SetRootPosAndSize((spot + new IntVec3(1, 0, 1)).ToVector3Shifted(), 2.8f);
        yield return 30;
        Shot("carry-handguns.png");
        yield return 10;
        foreach (Pawn pawn in pawns) pawn.Destroy();
    }

    static Pawn Carrier(ThingDef gun)
    {
        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(Def<PawnKindDef>("HD_GW_HelodColonist"), Faction.OfPlayer, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25));
        pawn.equipment.DestroyAllEquipment();
        pawn.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(gun, gun.MadeFromStuff ? GenStuff.DefaultStuffFor(gun) : null));
        return pawn;
    }
}
