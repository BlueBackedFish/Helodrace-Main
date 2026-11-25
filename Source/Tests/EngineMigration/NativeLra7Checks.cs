using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Helodrace.Future;
using RimWorld;
using Verse;
using NV = System.Numerics.Vector3;
using GV = UnityEngine.Vector3;

namespace Helodrace.Tests
{
    internal static class NativeLra7Checks
    {
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        [ThreadStatic] private static Thing damageTarget;
        [ThreadStatic] private static float? damageAmount;
        private static NV Native(GV v) => new NV(v.x, v.y, v.z);
        private static void CaptureDamage(Thing __instance, DamageInfo __0)
        { if (__instance == damageTarget) damageAmount = __0.Amount; }
        private static void Same(float actual, float expected)
        {
            if (!float.IsFinite(actual) || Math.Abs(actual - expected) > 2e-6f * Math.Max(1f, Math.Abs(expected)))
                throw new InvalidOperationException("LRA-7 value differs: " + actual + " != " + expected);
        }

        internal static void Create(string output, Action<bool, string> check)
        {
            Map map = Find.CurrentMap;
            var wall = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog);
            IntVec3 clear = map.AllCells.First(c => c.x > 12 && c.z > 12 && c.x < map.Size.x - 12 && c.z < map.Size.z - 12 && c.GetEdifice(map) == null);
            GenSpawn.Spawn(wall, clear, map);
            int coneCases = 0;
            try
            {
                foreach (IntVec3 origin in new[] { map.Center, clear, clear + new IntVec3(0, 0, -2), IntVec3.Zero, map.Size - new IntVec3(1, 1, 1) })
                    foreach (GV direction in new[] { GV.zero, new GV(.000001f, 2, 0), GV.forward, GV.right, new GV(1, 0, 1), new GV(-3, 4, -2) })
                        foreach (float radius in new[] { 0f, .1f, 1f, 3.2f, 4.2f, 8f })
                            foreach (float angle in new[] { 0f, 1f, 45f, 70f, 90f, 180f, 270f })
                            {
                                var actual = LanceLra7FeedbackUtility.AffectedCells(map, origin, Native(direction), radius, angle).ToArray();
                                var expected = Frozen.LanceLra7FeedbackUtility.AffectedCells(map, origin, direction, radius, angle).ToArray();
                                if (!actual.SequenceEqual(expected)) throw new InvalidOperationException("LRA-7 ordered cone cells changed at " + origin + " direction=" + direction + " radius=" + radius + " angle=" + angle);
                                coneCases++;
                            }
            }
            finally { wall.Destroy(DestroyMode.Vanish); }
            check(!LanceLra7FeedbackUtility.AffectedCells(null, IntVec3.Zero, NV.UnitZ, 4, 70).Any(), "LRA-7 null-map cone remains empty");
            check(true, coneCases + " ordered feedback cone cases match the frozen map/LOS/wall/angle calculation");

            VerifyLaunch(map, clear, check);
        }

        private static void VerifyLaunch(Map map, IntVec3 clear, Action<bool, string> check)
        {
            var harmony = new Harmony("Helodrace.Tests.Lra7Damage");
            harmony.Patch(AccessTools.Method(typeof(Thing), nameof(Thing.TakeDamage)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(NativeLra7Checks), nameof(CaptureDamage))));
            ThingDef projectileDef = DefDatabase<ThingDef>.AllDefsListForReading.Single(d => d.thingClass == typeof(Projectile_LanceLra7));
            Thing launcher = ThingMaker.MakeThing(ThingDefOf.WoodLog);
            Thing equipment = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("Gun_BoltActionRifle"));
            GenSpawn.Spawn(launcher, clear, map);
            int hits = 0;
            try
            {
                for (int seed = 0; seed < 12; seed++)
                {
                    var target = ThingMaker.MakeThing(ThingDefOf.Wall, ThingDefOf.WoodLog);
                    GenSpawn.Spawn(target, clear + new IntVec3(8, 0, 0), map);
                    var projectile = (Projectile_LanceLra7)ThingMaker.MakeThing(projectileDef);
                    GenSpawn.Spawn(projectile, clear, map);
                    GV origin = clear.ToVector3Shifted();
                    float expected = projectileDef.projectile.GetDamageAmount(equipment)
                        + GV.Distance(origin, target.Position.ToVector3Shifted()) * projectileDef.GetModExtension<LanceLra7ProjectileExtension>().damagePerCell;
                    damageTarget = target; damageAmount = null;
                    Rand.PushState(seed);
                    try { projectile.Launch(launcher, origin, target, target, ProjectileHitFlags.All, equipment: equipment); }
                    finally { Rand.PopState(); damageTarget = null; }
                    if (damageAmount.HasValue) { Same(damageAmount.Value, expected); hits++; }
                    if (!projectile.Destroyed) projectile.Destroy();
                    if (!target.Destroyed) target.Destroy();
                }
            }
            finally { damageTarget = null; damageAmount = null; harmony.UnpatchAll(harmony.Id); launcher.Destroy(); equipment.Destroy(); }
            check(hits > 0, "12 actual LRA-7 launches preserve range-derived hit damage (observed hits=" + hits + ")");
        }

        internal static void Verify(string output, Action<bool, string> check)
        {
            // The shot's emitter, channel and impact are transient map-component effects
            // (MapComponent_LanceLra7Effects): nothing of them is written to the save.
            string path = GenFilePaths.FilePathForSavedGame("Lra7NativeState17");
            check(!File.ReadAllText(path).Contains("LanceLra7"), "saved games hold no LRA-7 effect state");
        }
    }
}
