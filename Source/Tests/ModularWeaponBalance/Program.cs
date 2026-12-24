using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Xml.Linq;
using System.Xml.XPath;
using Helodrace;
using Helodrace.ModernWar;
using UnityEngine;
using Verse;

internal static partial class Program
{
    private const string CompClass = "Helodrace.ModernWar.CompProperties_ModularAmmunition";
    private static readonly Dictionary<string, XElement> definitions = new();
    private static readonly Dictionary<string, XElement> parents = new();
    private static string root;
    private static int checks;
    private static T Bare<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
    private static float Number(XElement e, float fallback = 0) => e == null ? fallback : float.Parse(e.Value, CultureInfo.InvariantCulture);
    private static void Check(bool value, string reason) { checks++; if (!value) throw new Exception(reason); }
    private static void Near(float a, float b, string reason) => Check(Math.Abs(a-b)<0.0001f, reason+": "+a+" != "+b);
    private static int Main(string[] args)
    {
        return Run(args);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string[] args)
    {
        try
        {
            root=Path.GetFullPath(args.Length>0 ? args[0] : ".");
            Load();
            if (args.Contains("--graph-snapshot")) { GraphPartStatTests(true); return 0; }
            StatDirectionTests();
            GraphPartStatTests(false);
            SightTests();
            CartridgeTests();
            Rifle762Tests();
            AmmunitionPrecisionTests();
            BallisticAuthoringTests();
            Console.WriteLine("PASS: "+checks+" modular balance checks using production sight/stat code.");
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
    private static void Load()
    {
        var all=new XElement("Defs");
        foreach(string file in Directory.GetFiles(Path.Combine(root,"Defs"),"*.xml",SearchOption.AllDirectories))
            all.Add(XDocument.Load(file).Root.Elements().Select(e=>new XElement(e)));
        var patchFiles=new[]{"ModularWeapon_Balance.xml","ModularWeapon_Balance_Tracer.xml"}.Select(name=>Path.Combine(root,"Patches",name));
        foreach(string patchFile in patchFiles)
        foreach(XElement op in XDocument.Load(patchFile).Root.Elements())
        {
            string path=op.Element("xpath").Value;
            var document=new XDocument(all); var nodes=document.XPathSelectElements(path).ToArray();
            Check(nodes.Length>0,"Balance operation has no target: "+path);
            foreach(XElement n in nodes)
            {
                switch((string)op.Attribute("Class"))
                {
                    case "PatchOperationRemove": n.Remove(); break;
                    case "PatchOperationReplace": n.ReplaceWith(new XElement(op.Element("value").Elements().Single())); break;
                    case "PatchOperationAdd": n.Add(op.Element("value").Elements().Select(e=>new XElement(e))); break;
                    default: throw new Exception("Unsupported balance operation");
                }
            }
            all=document.Root; all.Remove();
        }
        foreach(XElement e in all.Elements())
        {
            if(e.Attribute("Name")!=null) parents[e.Attribute("Name").Value]=e;
            if(e.Element("defName")!=null) definitions[e.Element("defName").Value]=e;
        }
    }
    private static XElement Merge(XElement parent, XElement child)
    {
        var result=new XElement(parent);
        foreach(XElement item in child.Elements())
        {
            XElement old=result.Element(item.Name);
            if(old==null) { result.Add(new XElement(item)); continue; }
            if(item.Name=="statBases" || item.Name=="graphicData" || item.Name=="projectile") old.ReplaceWith(Merge(old,item));
            else if(item.Name=="comps")
            {
                foreach(XElement comp in item.Elements())
                {
                    XElement inherited=old.Elements().FirstOrDefault(c=>(string)c.Attribute("Class")== (string)comp.Attribute("Class"));
                    if(inherited==null) old.Add(new XElement(comp)); else inherited.ReplaceWith(Merge(inherited,comp));
                }
            }
            else if(item.Name=="verbs" && (string)item.Attribute("Inherit")!="False") old.Add(item.Elements().Select(e=>new XElement(e)));
            else old.ReplaceWith(new XElement(item));
        }
        return result;
    }
    private static XElement Resolve(XElement def)
    {
        string parent=(string)def.Attribute("ParentName");
        return parent!=null && parents.TryGetValue(parent,out var inherited) ? Merge(Resolve(inherited),def) : new XElement(def);
    }
    private static object Parse(Type type, XElement e)
    {
        if(type==typeof(string)) return e.Value;
        if(type==typeof(float)) return Number(e);
        if(type==typeof(int)) return (int)e;
        if(type==typeof(bool)) return (bool)e;
        if(typeof(Def).IsAssignableFrom(type))
        {
            var def=(Def)RuntimeHelpers.GetUninitializedObject(type);def.defName=e.Value;return def;
        }
        if(type.IsEnum) return Enum.Parse(type,e.Value);
        if(type==typeof(Vector2) || type==typeof(Vector3))
        {
            float[] v=e.Value.Trim('(',')').Split(',').Select(s=>float.Parse(s,CultureInfo.InvariantCulture)).ToArray();
            return type==typeof(Vector2) ? (object)new Vector2(v[0],v[1]) : new Vector3(v[0],v[1],v[2]);
        }
        if(type.IsGenericType && type.GetGenericTypeDefinition()==typeof(List<>))
        {
            var list=(IList)Activator.CreateInstance(type);
            foreach(XElement item in e.Elements()) list.Add(Parse(type.GenericTypeArguments[0],item));
            return list;
        }
        object obj=Activator.CreateInstance(type);
        foreach(XElement item in e.Elements())
        {
            FieldInfo field=type.GetField(item.Name.LocalName,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
            if(field==null) throw new Exception("Unknown authored field: "+type.Name+"."+item.Name);
            field.SetValue(obj,Parse(field.FieldType,item));
        }
        return obj;
    }
    private static CompProperties_ModularAmmunition Cartridge(string name)
    {
        XElement c=Resolve(definitions[name]).Element("comps").Elements().Single(e=>(string)e.Attribute("Class")==CompClass);
        var props=new CompProperties_ModularAmmunition();
        foreach(string key in new[]{"projectileOverride","ammunitionType","ammunitionCaliber","feedingRoundTexPath","internalStats"})
            if(c.Element(key)!=null)
            {
                FieldInfo field=typeof(CompProperties_ModularAmmunition).GetField(key);
                field.SetValue(props,Parse(field.FieldType,c.Element(key)));
            }
        return props;
    }
    private static IEnumerable<string> Cartridges() => definitions.Where(d=>d.Value.Name.LocalName=="ThingDef"
        && Resolve(d.Value).Element("comps")?.Elements().Any(c=>(string)c.Attribute("Class")==CompClass)==true).Select(d=>d.Key);
    private static ModularWeaponConvertedStats Convert(ModularWeaponInternalStats root,List<ModularStatPart> parts,ModularWeaponSightPerformance sight=null)
        => (ModularWeaponConvertedStats)typeof(ModularStatPart).Assembly.GetType("Helodrace.ModernWar.ModularWeaponStatConverter")
            .GetMethod("Resolve",BindingFlags.Public|BindingFlags.Static)
            .Invoke(null,new object[]{root,parts,1f,sight ?? ModularWeaponSightPerformance.For(ModularSightKind.IronFront,false)});
    private static ModularStatPart Part(ModularWeaponInternalStats stats) => new() {stats=stats,massKg=Math.Max(0f,stats.massKg)};
    // The cartridges are compared on one fixed rifle, so only the round changes.
    private static ModularWeaponConvertedStats TestRifle(string cartridge)
    {
        var body=new ModularWeaponInternalStats {massKg=3,recoilImpulse=5,muzzleRise=4,mechanicalPrecision=60,aimSpeed=55,aimStability=65,
            naturalSupport=.65f,gasFlow=1,operatingReliability=.97f,barrelLengthInches=20};
        var round=Part(Cartridge(cartridge).internalStats);round.ammunition=true;
        return Convert(body,new List<ModularStatPart>{Part(body),round});
    }
    private static void CartridgeTests()
    {
        var loaded=new HashSet<string>(definitions.Values
            .Where(e=>e.Name.LocalName=="Helodrace.ModernWar.ModularGraph.GraphWeaponFrameDef")
            .SelectMany(e=>Resolve(e).Element("ammunition")?.Elements() ?? Enumerable.Empty<XElement>())
            .Select(e=>(string)e.Element("ammo")));
        var m14=new HashSet<string>(Resolve(definitions["HDG_Frame_M14_M14"]).Element("ammunition").Elements().Select(e=>(string)e.Element("ammo")));
        int count=0,nato=0,balanced=0;
        foreach(string name in Cartridges())
        {
            var props=Cartridge(name);count++;
            Check(definitions.ContainsKey(props.projectileOverride.defName),"Cartridge projectile exists: "+name);
            Check(!string.IsNullOrEmpty(props.ammunitionType) && !string.IsNullOrEmpty(props.ammunitionCaliber),"Cartridge has a name and calibre: "+name);
            foreach(string texture in new[]{(string)Resolve(definitions[name]).Element("graphicData")?.Element("texPath"),props.feedingRoundTexPath})
                Check(File.Exists(Path.Combine(root,"Textures",texture+".png")),"Cartridge image exists: "+name+" "+texture);
            if(props.ammunitionCaliber=="762x51") { Check(m14.Contains(name),"Every 7.62x51 selection loads in the M14: "+name);nato++; }
            if(props.internalStats==null) continue;
            balanced++;
            Check(props.internalStats.massKg==-1f || props.internalStats.massKg>0,"Cartridge mass is positive or left out: "+name);
            Check(props.internalStats.ammunitionPrecisionFactor>=.5f && props.internalStats.ammunitionPrecisionFactor<=1.35f,"Cartridge has a bounded consistency factor: "+name);
            Near(0,props.internalStats.mechanicalPrecision,"Ammo does not also add generic precision points");
            Near(0,props.internalStats.aimStability,"Ammo cannot add hold stability");
            Near(0,props.internalStats.aimSpeed,"Ammo cannot add acquisition speed");
        }
        foreach(string ammo in loaded.Where(name=>name!=null)) Check(definitions.ContainsKey(ammo),"A frame loads an existing cartridge: "+ammo);
        Check(nato==11,"All eight 7.62x51 loads and their three tracers are selectable: "+nato);
        Check(balanced==30,"The 18 service cartridges, six tracers and six .458 loads carry stats: "+balanced);
        Console.WriteLine("PASS: "+count+" cartridges have projectiles, names and images; "+balanced+" carry balance stats.");
    }
    private static void Rifle762Tests()
    {
        var selectors=new Dictionary<string,(int damage,float ap,int count)>{
            {"HD_ModularPart_Ammunition_762M80_Part",(16,.28f,1)},
            {"HD_Ammunition_76251M80A1_Ammo",(17,.34f,1)},
            {"HD_Ammunition_76251M198_Ammo",(8,.14f,2)},
            {"HD_Ammunition_76251M948_Ammo",(9,.58f,1)},
            {"HD_Ammunition_76251M993_Ammo",(12,.48f,1)},
            {"HD_Ammunition_76251M1158_Ammo",(14,.56f,1)},
            {"HD_Ammunition_76251MK316_Ammo",(16,.26f,1)},
            {"HD_Ammunition_76251MK319_Ammo",(18,.29f,1)}};
        var projectiles=new HashSet<string>();
        foreach(var pair in selectors)
        {
            string name=Cartridge(pair.Key).projectileOverride.defName;
            Check(projectiles.Add(name),"7.62x51 cartridges have distinct projectiles: "+pair.Key);
            XElement projectile=Resolve(definitions[name]);
            Check((int)projectile.Element("projectile").Element("damageAmountBase")==pair.Value.damage,"Cartridge damage: "+pair.Key);
            Near(Number(projectile.Element("projectile").Element("armorPenetrationBase")),pair.Value.ap,"Cartridge penetration: "+pair.Key);
            bool Has(Type type)=>projectile.Element("modExtensions").Elements().Any(e=>(string)e.Attribute("Class")==type.FullName);
            Check(Has(typeof(DuplexProjectileExtension))==(pair.Value.count==2),"Only the duplex load fires two bullets: "+pair.Key);
            Check(Has(typeof(BulletFragmentationExtension))==(pair.Key.Contains("M80A1")||pair.Key.Contains("MK316")||pair.Key.Contains("MK319")),
                "EPR, MATCH and OTM fragment; ball, AP, SLAP and duplex do not: "+pair.Key);
        }
        var epr=TestRifle("HD_Ammunition_76251M80A1_Ammo");var match=TestRifle("HD_Ammunition_76251MK316_Ammo");
        Check(match.RangeFactor>epr.RangeFactor && match.Long.Accuracy>epr.Long.Accuracy,"MATCH provides a real precision/range benefit");
        Check(TestRifle("HD_Ammunition_76251MK319_Ammo").RecoilControl>epr.RecoilControl,"OTM has a real recoil tradeoff");
        var endpoint=DuplexProjectileRules.SecondaryEndpoint(System.Numerics.Vector3.Zero,new System.Numerics.Vector3(20,0,0),1.2f,1);
        var far=DuplexProjectileRules.SecondaryEndpoint(System.Numerics.Vector3.Zero,new System.Numerics.Vector3(40,0,0),1.2f,1);
        Near(endpoint.X,20,"Duplex spread stays around the primary resolved trajectory");Near(far.Z,endpoint.Z*2,"Duplex dispersion grows with distance");
        Check(new DuplexProjectileExtension {secondarySpreadDegrees=float.NaN}.ConfigErrors().Any(),"Invalid duplex XML spread is rejected");
        Console.WriteLine("PASS: all 8 7.62x51 loads, distinct projectiles, duplex count/spread and fragmentation roles.");
    }
    private static void SightTests()
    {
        var iron=ModularWeaponSightPerformance.For(ModularSightKind.IronFront,false);
        var scope=ModularWeaponSightPerformance.For(ModularSightKind.Scope,false);
        var dot=ModularWeaponSightPerformance.For(ModularSightKind.Reflex,false);
        var magnified=ModularWeaponSightPerformance.For(ModularSightKind.Holographic,true);
        Check(scope.Touch<iron.Touch && scope.Short<iron.Short && scope.Warmup>1 && scope.Long>iron.Long,"A fixed scope pays close-range and warmup costs");
        Check(dot.Long<iron.Long && dot.Short>iron.Short,"A reflex has a long-range disadvantage");
        Check(magnified.Touch<iron.Touch && magnified.Short<iron.Short && magnified.Warmup>1 && magnified.Long>iron.Long,"A magnifier retains close-range and acquisition drawbacks");
        Check(ModularWeaponSightPerformance.For(ModularSightKind.LowPowerVariableOptic,false).Short<iron.Short,"LPVOs keep a separate conservative profile");
        var body=new ModularWeaponInternalStats {massKg=1,aimSpeed=55,mechanicalPrecision=60,aimStability=55};
        var optic=Part(new ModularWeaponInternalStats {massKg=.15f,aimSpeed=-2});optic.optic=true;
        var parts=new List<ModularStatPart>{Part(body),optic};
        var plain=Convert(body,parts,scope);
        optic.stats.aimStability=100;optic.stats.mechanicalPrecision=100;optic.stats.identificationDistanceMeters=1000;optic.stats.rangeAdjustmentPercent=100;
        var authored=Convert(body,parts,scope);
        Near(plain.Long.Accuracy,authored.Long.Accuracy,"Optic values cannot add a second accuracy channel on top of the sight line");
        Near(plain.RangeFactor,authored.RangeFactor,"Optic values cannot bypass the sight line's range");
        optic.stats.aimSpeed=50;var quick=Convert(body,parts,scope);
        optic.stats.aimSpeed=0;Near(Convert(body,parts,scope).VanillaWarmupFactor,quick.VanillaWarmupFactor,"An optic can only cost acquisition speed");
        Check(Convert(body,new List<ModularStatPart>{Part(body)},scope).MassKg<plain.MassKg,"An optic still has its weight");
        body.rangeAdjustmentPercent=10000;Check(Convert(body,parts,scope).RangeFactor<=1.5f,"Extreme positive range authoring is capped");
        body.rangeAdjustmentPercent=-10000;Check(Convert(body,parts,scope).RangeFactor>=.5f,"Extreme negative range authoring is capped");
    }
    private static void BallisticAuthoringTests()
    {
        int count=0;
        foreach(XElement def in definitions.Values)
            foreach(XElement ext in def.Element("modExtensions")?.Elements() ?? Enumerable.Empty<XElement>())
            {
                if((string)ext.Attribute("Class")!=typeof(BulletBallisticsExtension).FullName) continue;
                Check(!((BulletBallisticsExtension)Parse(typeof(BulletBallisticsExtension),ext)).ConfigErrors().Any(),"Authored ballistic input is valid: "+def.Element("defName")?.Value);
                count++;
            }
        Check(count>0 && new BulletBallisticsExtension {referenceVelocityMetersPerSecond=0}.ConfigErrors().Any(),"Invalid ballistic inputs report XML errors");
    }
}
