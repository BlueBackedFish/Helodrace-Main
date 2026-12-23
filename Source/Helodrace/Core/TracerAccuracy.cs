using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Helodrace
{
    public class TracerProjectileExtension : DefModExtension
    {
        public float accuracyMultiplier = 1.12f;
        public int durationTicks = 300;
    }

    internal static class TracerAccuracyTracker
    {
        private readonly struct Entry
        {
            public readonly int ExpireTick;
            public readonly float Multiplier;

            public Entry(int expireTick, float multiplier)
            {
                ExpireTick = expireTick;
                Multiplier = multiplier;
            }
        }

        private static readonly Dictionary<int, Entry> Entries = new Dictionary<int, Entry>();

        public static void Clear() => Entries.Clear();

        public static void NotifyFired(Thing launcher, float multiplier, int durationTicks)
        {
            if (launcher == null || Find.TickManager == null || durationTicks <= 0 || multiplier <= 1f) return;
            int now = Find.TickManager.TicksGame;
            int expireTick = now + durationTicks;
            float nextMult = multiplier;
            if (Entries.TryGetValue(launcher.thingIDNumber, out Entry existing) && existing.ExpireTick >= now)
                nextMult = Math.Max(existing.Multiplier, multiplier);
            Entries[launcher.thingIDNumber] = new Entry(expireTick, nextMult);
        }

        public static bool TryGetMultiplier(Thing caster, out float multiplier)
        {
            multiplier = 1f;
            if (caster == null || Find.TickManager == null) return false;
            if (!Entries.TryGetValue(caster.thingIDNumber, out Entry entry)) return false;
            if (Find.TickManager.TicksGame > entry.ExpireTick)
            {
                Entries.Remove(caster.thingIDNumber);
                return false;
            }
            multiplier = entry.Multiplier;
            return multiplier > 1f;
        }
    }

    public sealed class GameComponent_TracerAccuracy : GameComponent
    {
        public GameComponent_TracerAccuracy(Game game) { }

        public override void StartedNewGame() => TracerAccuracyTracker.Clear();

        public override void LoadedGame() => TracerAccuracyTracker.Clear();
    }

    [HarmonyPatch(typeof(Projectile), nameof(Projectile.Launch), new[]
    {
        typeof(Thing), typeof(Vector3), typeof(LocalTargetInfo), typeof(LocalTargetInfo),
        typeof(ProjectileHitFlags), typeof(bool), typeof(Thing), typeof(ThingDef)
    })]
    internal static class Patch_TracerProjectileLaunch
    {
        private static void Postfix(Projectile __instance, Thing launcher)
        {
            if (launcher == null || __instance?.def == null) return;
            var tracer = __instance.def.GetModExtension<TracerProjectileExtension>();
            if (tracer != null)
                TracerAccuracyTracker.NotifyFired(launcher, tracer.accuracyMultiplier, tracer.durationTicks);
        }
    }

    [HarmonyPatch(typeof(ShotReport), nameof(ShotReport.HitReportFor))]
    internal static class Patch_TracerShotReport
    {
        private static readonly FieldInfo FactorFromShooterAndDistField =
            AccessTools.Field(typeof(ShotReport), "factorFromShooterAndDist");

        private static void Postfix(Thing caster, ref ShotReport __result)
        {
            if (caster == null || FactorFromShooterAndDistField == null) return;
            if (!TracerAccuracyTracker.TryGetMultiplier(caster, out float mult)) return;
            object boxedReport = __result;
            float current = (float)FactorFromShooterAndDistField.GetValue(boxedReport);
            if (current <= 0f) return;
            FactorFromShooterAndDistField.SetValue(boxedReport, Math.Min(current * mult, 0.99f));
            __result = (ShotReport)boxedReport;
        }
    }
}
