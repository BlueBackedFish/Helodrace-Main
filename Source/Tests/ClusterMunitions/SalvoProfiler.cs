using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Verse;

namespace Helodrace.Tests.ClusterMunitions;

// Inclusive wall time of the methods a salvo leans on, while Active (nested methods are counted in each of them).
internal static class SalvoProfiler
{
    public static bool Active;
    private static readonly Dictionary<MethodBase, (long ticks, int calls)> Times = new();
    private static readonly Dictionary<MethodBase, string> Names = new();
    private static bool patched;

    public static void PatchOnce()
    {
        if (patched) return;
        patched = true;
        var harmony = new Harmony("helodrace.tests.clustermunitions.profile");
        void Add(string name, MethodBase method)
        {
            if (method == null || method.IsAbstract) return;
            Names[method] = name;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(SalvoProfiler), nameof(Pre)),
                postfix: new HarmonyMethod(typeof(SalvoProfiler), nameof(Post)));
        }
        Add("TickList.Tick (all things)", AccessTools.Method(typeof(TickList), "Tick"));
        Add("MapComponents tick", AccessTools.Method(typeof(MapComponentUtility), nameof(MapComponentUtility.MapComponentTick)));
        Add("Projectile.TickInterval", AccessTools.Method(typeof(Projectile), "TickInterval"));
        Add("ClusterMunition.Dispense", AccessTools.Method(typeof(Helodrace.Projectile_ClusterMunition), "Dispense"));
        Add("Submunition.Explode", AccessTools.Method(typeof(Helodrace.Projectile_Submunition), "Explode"));
        Add("GenExplosion.DoExplosion", AccessTools.Method(typeof(GenExplosion), nameof(GenExplosion.DoExplosion)));
        Add("GenExplosion.NotifyNearbyPawns", AccessTools.Method(typeof(GenExplosion), "NotifyNearbyPawnsOfDangerousExplosive"));
        Add("Explosion.StartExplosion", AccessTools.Method(typeof(Explosion), nameof(Explosion.StartExplosion)));
        Add("Explosion.Tick", AccessTools.Method(typeof(Explosion), "Tick"));
        Add("Explosion.AffectCell", AccessTools.Method(typeof(Explosion), "AffectCell"));
        Add("VirtualFragmentField.Burst", AccessTools.Method(typeof(Helodrace.ModernWar.VirtualFragmentField), nameof(Helodrace.ModernWar.VirtualFragmentField.Burst)));
        Add("VirtualFragments tick", AccessTools.Method(typeof(Helodrace.ModernWar.MapComponent_VirtualFragments), nameof(MapComponent.MapComponentTick)));
        Add("ThrowFragments", AccessTools.Method(AccessTools.TypeByName("Helodrace.ModernWar.GrenadeExplosionEffectUtility"), "ThrowFragments"));
        Add("Thing.TakeDamage", AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)));
        Add("GenSpawn.Spawn (thing)", AccessTools.Method(typeof(GenSpawn), nameof(GenSpawn.Spawn),
            new[] { typeof(Thing), typeof(IntVec3), typeof(Map), typeof(Rot4), typeof(WipeMode), typeof(bool), typeof(bool) }));
        Add("Regions rebuild", AccessTools.Method(typeof(RegionAndRoomUpdater), nameof(RegionAndRoomUpdater.TryRebuildDirtyRegionsAndRooms)));
        Add("Map.MapUpdate (frame)", AccessTools.Method(typeof(Map), nameof(Map.MapUpdate)));
        Add("Projectile.DrawAt (frame)", AccessTools.Method(typeof(Projectile), "DrawAt"));
    }

    public static void Reset() => Times.Clear();

    public static void Pre(out long __state) => __state = Active ? Stopwatch.GetTimestamp() : 0;

    public static void Post(long __state, MethodBase __originalMethod)
    {
        if (__state == 0) return;
        long elapsed = Stopwatch.GetTimestamp() - __state;
        Times.TryGetValue(__originalMethod, out var entry);
        Times[__originalMethod] = (entry.ticks + elapsed, entry.calls + 1);
    }

    public static IEnumerable<string> Report(int ticks)
    {
        foreach (var pair in Times.OrderByDescending(p => p.Value.ticks))
        {
            double ms = pair.Value.ticks * 1000.0 / Stopwatch.Frequency;
            yield return $"  {Names[pair.Key],-32} {ms,9:0.0} ms total, {ms / Math.Max(1, ticks),7:0.00} ms/tick, {pair.Value.calls,7} calls";
        }
    }
}
