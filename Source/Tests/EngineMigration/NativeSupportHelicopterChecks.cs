using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using RimWorld;
using Verse;
using NV = System.Numerics.Vector2;
using GV = UnityEngine.Vector2;
using G3 = UnityEngine.Vector3;
using GR = UnityEngine.Rect;
using GM = UnityEngine.Matrix4x4;
using Mat = UnityEngine.Material;

namespace Helodrace.Tests
{
    internal static class NativeSupportHelicopterChecks
    {
        private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        [ThreadStatic] private static List<(GM Matrix, Mat Material)> meshes;
        private static int components, visualCases, meshCalls;
        private static float maximumError;
        private static object Get(object v, string name) => v.GetType().GetField(name, All).GetValue(v);
        private static void Set(object v, string name, object data) => v.GetType().GetField(name, All).SetValue(v, data);
        private static object Call(object v, string name, params object[] args) => v.GetType().GetMethod(name, All).Invoke(v, args);
        private static void Same(float a, float e)
        { components++; maximumError = Math.Max(maximumError, Math.Abs(a - e)); if (!float.IsFinite(a) || !float.IsFinite(e) || Math.Abs(a - e) > 2e-5f * Math.Max(1f, Math.Abs(e))) throw new InvalidOperationException("Support helicopter component changed: " + a + " != " + e); }
        private static void Rect(GR a, GR e) { Same(a.x, e.x); Same(a.y, e.y); Same(a.width, e.width); Same(a.height, e.height); }
        private static bool Mesh(GM __1, Mat __2) { if (meshes == null) return true; meshes.Add((__1, __2)); return false; }

        private static void Visuals()
        {
            var a = (HelodSupportHelicopter)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("HD_SupportHelicopter"));
            Type phaseType = a.GetType().GetField("phase", All).FieldType; int originalTick = Find.TickManager.TicksGame;
            try
            {
                foreach (int phase in Enumerable.Range(0, 7))
                    foreach (bool mist in new[] { false, true })
                        foreach (int age in new[] { -1, 0, 1, 30, 59, 60, 61, 121, 150, 179, 180, 181, 239, 240, 241 })
                            foreach (G3 origin in new[] { G3.zero, new G3(.125f, -.25f, 10.5f), new G3(250, 4, -100) })
                                foreach (int gameTick in Enumerable.Range(0, 8))
                                {
                                    Find.TickManager.DebugSetTicksGame(gameTick); Set(a, "phase", Enum.ToObject(phaseType, phase)); Set(a, "phaseTicks", age); Set(a, "mistDispatch", mist);
                                    var e = new Frozen.SupportHelicopterVisual(phase, age, mist);
                                    meshes = new List<(GM, Mat)>(); Call(a, "DrawAt", origin, false); var actual = meshes.ToArray(); meshes.Clear(); e.DrawAt(origin);
                                    if (actual.Length != 4 || meshes.Count != 4) throw new InvalidOperationException("Support helicopter layer count changed.");
                                    for (int i = 0; i < 4; i++)
                                    {
                                        for (int c = 0; c < 16; c++) Same(actual[i].Matrix[c], meshes[i].Matrix[c]);
                                        if (actual[i].Material != meshes[i].Material) throw new InvalidOperationException("Support helicopter layer/rotor material changed.");
                                    }
                                    visualCases++; meshCalls += 4; meshes = null;
                                }
            }
            finally { Find.TickManager.DebugSetTicksGame(originalTick); meshes = null; a.Destroy(); }
        }
        internal static void Run(string output, Action<bool, string> check)
        {
            var harmony = new Harmony("Helodrace.Tests.NativeSupportHelicopter");
            harmony.Patch(AccessTools.Method(typeof(UnityEngine.Graphics), "DrawMesh", new[] { typeof(UnityEngine.Mesh), typeof(GM), typeof(Mat), typeof(int) }), prefix: new HarmonyMethod(typeof(NativeSupportHelicopterChecks), nameof(Mesh)));
            try
            {
                Visuals();
                check(visualCases == 5040 && meshCalls == 20160, "seven support-helicopter phases, MIST timing, body/door offsets and all four rotor frames preserve four-layer draw matrices/materials");
            }
            finally { meshes = null; harmony.UnpatchAll(harmony.Id); }
            File.WriteAllText(Path.Combine(output, "native-support-helicopter.json"), JsonSerializer.Serialize(new { VisualCases = visualCases, MeshSubmissions = meshCalls, Components = components, MaximumFloatError = maximumError, Baseline = "9066b886" }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
