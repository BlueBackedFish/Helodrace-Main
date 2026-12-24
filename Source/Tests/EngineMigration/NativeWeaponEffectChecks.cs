using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Helodrace.ModernWar;
using Verse;
using NVector = System.Numerics.Vector3;
using NColor = Waylith.Math.Color;
using NColor32 = Waylith.Math.Color32;
using GVector = UnityEngine.Vector3;
using GColor = UnityEngine.Color;
using GColor32 = UnityEngine.Color32;

namespace Helodrace.Tests
{
    internal static class NativeWeaponEffectChecks
    {
        internal static void Run(string output, Action<bool, string> check)
        {
            Assembly product = typeof(ModularWeaponRecoilUtility).Assembly;
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            Type spatial = product.GetType("Helodrace.SpatialMath", true);
            var flatAngle = (Func<NVector, float>)spatial.GetMethod("FlatAngle", flags).CreateDelegate(typeof(Func<NVector, float>));
            var shotDirection = (Func<NVector, NVector, NVector, NVector>)spatial.GetMethod("ShotDirection", flags)
                .CreateDelegate(typeof(Func<NVector, NVector, NVector, NVector>));
            Type boundary = product.GetType("Helodrace.GameGeometry", true);
            T ConvertMethod<T>(string name, Type input) where T : Delegate => (T)boundary.GetMethod(name, flags, null, new[] { input }, null).CreateDelegate(typeof(T));
            var colorToNative = ConvertMethod<Func<GColor, NColor>>("ToNative", typeof(GColor));
            var colorToGame = ConvertMethod<Func<NColor, GColor>>("ToGame", typeof(NColor));
            var bytesToNative = ConvertMethod<Func<GColor32, NColor32>>("ToNative", typeof(GColor32));
            var bytesToGame = ConvertMethod<Func<NColor32, GColor32>>("ToGame", typeof(NColor32));
            int angles = 0, colors = 0, shotDirections = 0;
            void Near(float actual, float expected)
            {
                if (!float.IsFinite(actual) || !float.IsFinite(expected)
                    || Math.Abs(actual - expected) > 2e-5f * Math.Max(1f, Math.Abs(expected)))
                    throw new InvalidOperationException("Weapon effect geometry differs: " + actual + " != " + expected);
            }
            var values = new[] { -10000f, -1f, -.2f, -1e-5f, -1e-6f, -0f, 0f, 1e-6f, 1e-5f, .1f, 2f, 10000f };
            foreach (float x in values)
                foreach (float z in values)
                    foreach (float y in new[] { -1f, 0f, .5f })
                    {
                        Near(flatAngle(new NVector(x, y, z)), new GVector(x, y, z).AngleFlat());
                        angles++;
                    }
            foreach (float yaw in new[] { 0f, 20f, 160f, 200f, 340f, 360f })
                foreach (float scale in new[] { .000001f, .001f, 1f, 1000f })
                {
                    var game = UnityEngine.Quaternion.AngleAxis(yaw, GVector.up) * GVector.forward * scale;
                    float actual = flatAngle(new NVector(game.x, game.y, game.z));
                    float expected = game.AngleFlat();
                    Near(actual, expected);
                    if ((actual > 200f && actual < 340f) != (expected > 200f && expected < 340f))
                        throw new InvalidOperationException("Direction conversion changed a west-facing threshold.");
                    angles++;
                }
            foreach (var source in new[] { NVector.Zero, new NVector(20, 2, 30), new NVector(-4, -.5f, 2) })
                foreach (var delta in new[] { NVector.Zero, new NVector(.000001f, 2, 0), new NVector(.009999f, 0, 0),
                    new NVector(.01f, 0, 0), new NVector(.010001f, 0, 0), new NVector(3, 1, 4), new NVector(-5, -2, -3) })
                    foreach (var fallback in new[] { NVector.Zero, NVector.UnitX, -NVector.UnitX, NVector.UnitZ,
                        -NVector.UnitZ, new NVector(.000001f, 0, 0) })
                    {
                        NVector target = source + delta;
                        GVector gameSource = new GVector(source.X, source.Y, source.Z);
                        GVector expected = new GVector(target.X, target.Y, target.Z) - gameSource;
                        expected.y = 0;
                        if (expected.sqrMagnitude < .0001f) expected = new GVector(fallback.X, fallback.Y, fallback.Z);
                        expected.Normalize();
                        NVector actual = shotDirection(source, target, fallback);
                        Near(actual.X, expected.x); Near(actual.Y, expected.y); Near(actual.Z, expected.z);
                        Near(flatAngle(actual), expected.AngleFlat());
                        shotDirections++;
                    }
            var colorValues = new[] { -10f, -1f, -0f, 0f, .00001f, .5f, 1f, 100f, float.NaN, float.PositiveInfinity };
            var gameColors = colorValues.Select(v => new GColor(v, .25f, .5f, v)).ToArray();
            var nativeColors = gameColors.Select(colorToNative).ToArray();
            void SameBits(float actual, float expected)
            {
                if (BitConverter.SingleToInt32Bits(actual) != BitConverter.SingleToInt32Bits(expected))
                    throw new InvalidOperationException("Color boundary changed component bits.");
                colors++;
            }
            for (int i = 0; i < gameColors.Length; i++)
            {
                var back = colorToGame(nativeColors[i]);
                SameBits(back.r, gameColors[i].r); SameBits(back.g, gameColors[i].g);
                SameBits(back.b, gameColors[i].b); SameBits(back.a, gameColors[i].a);
                for (int j = 0; j < gameColors.Length; j++)
                    if (nativeColors[i].Equals(nativeColors[j]) != gameColors[i].Equals(gameColors[j]))
                        throw new InvalidOperationException("Native/game color dictionary equality differs.");
            }
            for (int alpha = 0; alpha < 256; alpha++)
            {
                var original = new GColor32((byte)alpha, (byte)(255 - alpha), 128, (byte)alpha);
                var back = bytesToGame(bytesToNative(original));
                if (back.r != original.r || back.g != original.g || back.b != original.b || back.a != original.a)
                    throw new InvalidOperationException("Color32 boundary changed a byte.");
                colors += 4;
            }
            check(true, angles + " actual native/game flat angles match, including tiny vectors and facing boundaries");
            check(true, colors + " color boundary components and dictionary equality cases preserve game behavior");
            check(true, shotDirections + " shot directions match frozen behavior");
            File.WriteAllText(Path.Combine(output, "native-weapon-effects.json"), JsonSerializer.Serialize(new {
                FlatAngles = angles, ColorComponents = colors, ShotDirections = shotDirections, Baseline = "59bb4564"
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
