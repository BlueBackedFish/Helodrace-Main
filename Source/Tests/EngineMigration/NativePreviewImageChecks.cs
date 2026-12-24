using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Helodrace.ModernWar;
using Verse;
using GR = UnityEngine.Rect;
using NR = Waylith.Math.Rect;
using Texture2D = UnityEngine.Texture2D;

namespace Helodrace.Tests
{
    internal static class NativePreviewImageChecks
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private static readonly Assembly Product = typeof(CompModularArmor).Assembly;
        private static readonly Type Armor = Product.GetType("Helodrace.ModernWar.ModularArmorPreviewBounds", true);
        private delegate bool FindMask(byte[] alpha, int width, int height, out NR uv);
        private static int components, maskCases, crops, combined;
        private static float maximumError;
        private static NR Native(GR r) => new(r.x, r.y, r.width, r.height);
        private static GR Game(NR r) => new(r.x, r.y, r.width, r.height);
        private static object Call(Type type, object instance, string name, params object[] args) => type.GetMethod(name, All).Invoke(instance, args);
        private static void Same(float a, float e)
        {
            components++; maximumError = Math.Max(maximumError, Math.Abs(a - e));
            if (!float.IsFinite(a) || !float.IsFinite(e) || Math.Abs(a - e) > 2e-5f * Math.Max(1, Math.Abs(e)))
                throw new InvalidOperationException("Image geometry differs: " + a + " != " + e);
        }
        private static void Rect(NR a, GR e) { Same(a.x, e.x); Same(a.y, e.y); Same(a.width, e.width); Same(a.height, e.height); }
        private static void Pure()
        {
            var armorFind = (FindMask)Armor.GetMethod("TryFindVisibleBounds", All).CreateDelegate(typeof(FindMask));
            var destination = (Func<NR, NR, int, int, NR, NR>)Armor.GetMethod("DestinationFor", All).CreateDelegate(typeof(Func<NR, NR, int, int, NR, NR>));
            var viewports = new[] { new GR(0,0,400,300), new GR(-7.25f,12,1,1), new GR(30,-50,0,200), new GR(0,0,-100,73), new GR(-0f,float.Epsilon,1024,768) };
            foreach (var dimension in new[] { (1,1), (2,3), (64,32), (33,65) })
                for (int profile = 0; profile < 12; profile++)
                {
                    int w = dimension.Item1, h = dimension.Item2; var alpha = new byte[w*h];
                    if (profile > 0)
                        for (int i = 0; i < alpha.Length; i++)
                            if (profile < 5 ? i == 0 || i == alpha.Length - 1 : profile >= 8 ? i == (h/3)*w+w/3 || i == (h*2/3)*w+w*2/3 : (i * 17 + profile) % 23 == 0)
                                alpha[i] = new byte[] { 0, 7, 8, 9, 24, 25, 127, 255 }[profile % 8];
                    bool a = armorFind(alpha,w,h,out NR ar), e = FrozenImages.ModularArmorPreviewBounds.TryFindVisibleBounds(alpha,w,h,out GR er);
                    if (a != e) throw new InvalidOperationException("Armor alpha threshold changed."); Rect(ar,er);
                    foreach (GR area in viewports)
                        foreach (GR crop in new[] { new GR(0,0,1,1), new GR(.25f,.125f,.5f,.75f), new GR(0,0,-1,0) })
                            foreach (var textureSize in new[] { (1,1),(64,32),(4096,2048) })
                            { Rect(destination(Native(area),ar,textureSize.Item1,textureSize.Item2,Native(crop)), FrozenImages.ModularArmorPreviewBounds.DestinationFor(area,er,textureSize.Item1,textureSize.Item2,crop)); crops++; }
                    maskCases++;
                }
            foreach (var invalid in new[] { ((byte[])null,2,2), (new byte[1],0,1), (new byte[1],1,-1), (new byte[1],2,2) })
            {
                bool a = armorFind(invalid.Item1,invalid.Item2,invalid.Item3,out NR ar), e = FrozenImages.ModularArmorPreviewBounds.TryFindVisibleBounds(invalid.Item1,invalid.Item2,invalid.Item3,out GR er);
                if (a != e) throw new InvalidOperationException("Armor invalid mask handling changed."); Rect(ar,er); maskCases++;
            }
        }
        private static void Combined(Texture2D[] source)
        {
            object actual=Activator.CreateInstance(Armor,true); var expected=new FrozenImages.ModularArmorPreviewBounds();
            var a=(IDictionary)Armor.GetField("cache",All).GetValue(actual); var e=(IDictionary)expected.GetType().GetField("cache",All).GetValue(expected);
            GR[] regions={new GR(.125f,.25f,.5f,.25f),new GR(0,0,0,0),new GR(.25f,.125f,.75f,.875f)};
            for (int i=0;i<source.Length;i++) { a.Add(source[i],Native(regions[i])); e.Add(source[i],regions[i]); }
            for (int flags=0;flags<8;flags++)
                foreach (bool reverse in new[] {false,true})
                {
                    var layers=new List<Texture2D>{null}; for(int i=0;i<3;i++) if((flags&(1<<i))!=0) layers.Add(source[i]); if(reverse) layers.Reverse();
                    Rect((NR)Call(Armor,actual,"CombinedBounds",layers),expected.CombinedBounds(layers)); combined++;
                }
        }
        internal static void Run(string output, Action<bool,string> check)
        {
            Pure(); var source=new[] {BaseContent.WhiteTex,BaseContent.BlackTex,BaseContent.GreyTex}; Combined(source);
            check(maskCases==52,"native armor alpha thresholds, padding, edge cases and invalid armor masks match actual game geometry");
            check(crops==2160 && combined==16,"crop fitting, negative extents and per-texture unions match frozen calculations");
            check(Armor.GetField("cache",All).FieldType.GetGenericArguments()[1]==typeof(NR),"owned image bounds use native rectangles");
            File.WriteAllText(Path.Combine(output,"native-preview-images.json"),JsonSerializer.Serialize(new {MaskCases=maskCases,CropCases=crops,CombinedCases=combined,Components=components,MaximumFloatError=maximumError,Baseline="debae443"},new JsonSerializerOptions{WriteIndented=true}));
        }
    }
}
