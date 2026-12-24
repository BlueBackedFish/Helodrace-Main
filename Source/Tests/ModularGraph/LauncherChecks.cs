using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar.ModularGraph;
using RimWorld;
using Verse;

namespace Helodrace.Tests.ModularGraph;

// 40mm launchers loaded from the inventory: one breech (M79) and several chambers (M32). A real reload job loads the
// rounds, drops the empties and keeps what was loaded when it is broken off, and the reload clip follows the job.
public sealed partial class Checks
{
    IEnumerable<int> LauncherChecks(Map map, IntVec3 spot)
    {
        ThingDef ammo = Def<ThingDef>("HD_40mmM381HE_Round");
        Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, Faction.OfPlayer, canGeneratePawnRelations: false,
            mustBeCapableOfViolence: true, fixedBiologicalAge: 25, fixedChronologicalAge: 25));
        pawn.equipment.DestroyAllEquipment();
        pawn.inventory.innerContainer.ClearAndDestroyContents();
        var gun = (ThingWithComps)ThingMaker.MakeThing(Def<ThingDef>("HD_Gun_M79_Weapon"));
        pawn.equipment.AddEquipment(gun);
        GenSpawn.Spawn(pawn, spot, map, Rot4.East);
        pawn.drafter.Drafted = true;
        yield return 5;
        CompM79Launcher launcher = gun.GetComp<CompM79Launcher>();
        CompProperties_M79Launcher single = launcher.Props;
        int Carried() => InventoryAmmoUtility.Count(pawn, ammo);
        void Give(int count) { Thing t = ThingMaker.MakeThing(ammo); t.stackCount = count; pawn.inventory.innerContainer.TryAdd(t); }
        void Tick(int ticks) { for (int i = 0; i < ticks; i++) Find.TickManager.DoSingleTick(); }

        launcher.SetSelectedAmmo(ammo);
        Check(!launcher.Loaded && !launcher.TryStartReloadJob(pawn, false), "A launcher without grenades in the inventory does not start a reload");
        Give(9);
        Check(launcher.TryStartReloadJob(pawn, false), "A single-shot launcher starts its reload");
        Tick(single.reloadTicks / 2);
        Check(launcher.Reloading && !launcher.Loaded && Carried() == 9, "Its round goes in as the launcher closes, not before");
        Tick(single.reloadTicks / 2 + 5);
        Check(launcher.Rounds == 1 && launcher.Full && Carried() == 8 && !launcher.Reloading, "The single-shot launcher holds one round after the reload");
        launcher.NotifyShotFired(gun.GetComp<CompEquippable>().PrimaryVerb);
        Check(!launcher.Loaded && launcher.TakeSpentCase() && !launcher.TakeSpentCase(), "A shot empties it and leaves one case in the breech");

        // The same launcher with six chambers.
        var six = new CompProperties_M79Launcher
        {
            allowedAmmoDefs = single.allowedAmmoDefs, casingMoteDef = single.casingMoteDef, autoReloadDelayTicks = 100000,
            capacity = 6, reloadTicks = 120, roundTicks = 40,
        };
        launcher.props = six;
        Check(!six.ConfigErrors(gun.def).Any() && new CompProperties_M79Launcher { capacity = 6 }.ConfigErrors(gun.def).Any(),
            "Several chambers need a time per round");
        Check(launcher.TryStartReloadJob(pawn, false), "A six-shot launcher starts its reload");
        Tick(60 + 40 * 2 + 10);
        Check(launcher.Rounds == 2 && Carried() == 6 && launcher.ReloadStep == 2, $"Rounds go in one at a time ({launcher.Rounds} in after two and a quarter, step {launcher.ReloadStep})");
        pawn.jobs.StopAll();
        Tick(2);
        Check(launcher.Rounds == 2 && !launcher.Full && !launcher.Reloading, "Breaking the reload off keeps the loaded rounds");
        Check(launcher.TryStartReloadJob(pawn, false), "A partly loaded launcher can be topped up");
        Tick(120 + 40 * 4 + 5);
        Check(launcher.Rounds == 6 && Carried() == 2, $"Topping up loads only the empty chambers ({launcher.Rounds} loaded, {Carried()} carried)");
        for (int i = 0; i < 6; i++) launcher.NotifyShotFired(gun.GetComp<CompEquippable>().PrimaryVerb);
        Check(!launcher.Loaded && launcher.RoundsToLoad(pawn) == 2, "Six shots empty it, and the inventory limits the next reload");
        int cases = GunCasings.Thrown;
        Check(launcher.TryStartReloadJob(pawn, false), "The empty launcher reloads");
        Tick(120 + 80 + 5);
        Check(launcher.Rounds == 2 && Carried() == 0 && GunCasings.Thrown - cases == 6, $"All six empties drop out and both rounds go in ({GunCasings.Thrown - cases} cases)");

        // Clip time: opening, one loop per round, closing.
        var clip = new GraphWeaponAnimDef { length = 4f, perRound = true, loopStart = 1f, loopEnd = 3f };
        float At(int elapsed) { launcher.NotifyReloadProgress(elapsed, 3); return launcher.ReloadClipTime(clip); }
        float[] times = { At(0), At(30), At(60), At(80), At(100), At(140), At(180), At(210), At(240) };
        float[] expected = { 0f, 0.5f, 1f, 2f, 1f, 1f, 3f, 3.5f, 4f };
        Check(times.Zip(expected, (a, b) => Math.Abs(a - b) < 0.001f).All(ok => ok), "The round-by-round clip opens, loops once per round and closes: " + string.Join(" ", times));
        clip.perRound = false;
        Check(Math.Abs(At(120) - 2f) < 0.001f, "Any other clip stretches over the whole reload");
        launcher.props = single;
        pawn.Destroy();
        yield return 5;
    }
}
