using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar;

internal static partial class Program
{
    private static Dictionary<string,ModularWeaponConvertedStats> AmmoPrecisionBuilds(string[] names)
    {
        var result=new Dictionary<string,ModularWeaponConvertedStats>();
        foreach(string name in names)
        {
            var value=TestRifle(name);result[name]=value;
            foreach(var band in new[]{value.Touch,value.Short,value.Medium,value.Long})
                Check(band.Accuracy<=band.MechanicalCeiling && band.MechanicalCeiling<=.97f,"Ammo remains inside the normal-quality mechanical cap: "+name);
            Console.WriteLine(name+" precision="+value.AmmunitionPrecisionFactor.ToString("P0")
                +" accuracy="+string.Join("/",new[]{value.Touch,value.Short,value.Medium,value.Long}.Select(b=>b.Accuracy.ToString("P1"))));
        }
        return result;
    }

    private static void AmmunitionPrecisionTests()
    {
        string[] rifle556={"HD_Ammunition_556M193_Ammo","HD_Ammunition_556M855_Ammo","HD_Ammunition_556M995_Ammo",
            "HD_Ammunition_556MK262_Ammo","HD_Ammunition_556MK318_Ammo","HD_Ammunition_556M855A1_Ammo"};
        var builds=AmmoPrecisionBuilds(rifle556);
        var service=builds[rifle556[5]];var match=builds[rifle556[3]];var ap=builds[rifle556[2]];
        Near(1,service.AmmunitionPrecisionFactor,"M855A1 preserves the stock accuracy reference");
        Near(service.Long.Accuracy*1.18f,match.Long.Accuracy,"5.56 MATCH has a meaningful long-range improvement");
        Near(service.Long.Accuracy*.90f,ap.Long.Accuracy,"5.56 AP pays a precision cost for its existing penetration role");
        Check(match.Long.Accuracy-ap.Long.Accuracy>.07f,"5.56 MATCH/AP differ by over seven percentage points on the same rifle");
        Check(match.Medium.Accuracy/ap.Medium.Accuracy>1.20f,"Medium-range ammo choice is meaningful too");
        var ordered=new[]{rifle556[2],rifle556[1],rifle556[0],rifle556[5],rifle556[4],rifle556[3]};
        for(int i=1;i<ordered.Length;i++)
            Check(builds[ordered[i]].Long.Accuracy>builds[ordered[i-1]].Long.Accuracy,"Every 5.56 variant has a distinct precision role");
        foreach(var value in builds.Values)
        {
            Near(service.AimStability,value.AimStability,"5.56 ammo does not change hold");
            Near(service.AimSpeed,value.AimSpeed,"5.56 ammo does not change acquisition");
            Near(service.VanillaWarmupFactor,value.VanillaWarmupFactor,"Equal-mass 5.56 consistency changes cannot change warmup");
            Near(service.Long.SightEfficiency,value.Long.SightEfficiency,"Ammo does not change optics");
        }

        string[] rifle762={"HD_ModularPart_Ammunition_762M80_Part","HD_Ammunition_76251M80A1_Ammo","HD_Ammunition_76251M198_Ammo",
            "HD_Ammunition_76251M948_Ammo","HD_Ammunition_76251M993_Ammo","HD_Ammunition_76251M1158_Ammo",
            "HD_Ammunition_76251MK316_Ammo","HD_Ammunition_76251MK319_Ammo"};
        var nato=AmmoPrecisionBuilds(rifle762);
        Check(nato.Values.Select(v=>v.AmmunitionPrecisionFactor).Distinct().Count()==8,"Every 7.62 variant has a distinct consistency profile");
        Check(nato[rifle762[6]].Long.Accuracy>nato[rifle762[0]].Long.Accuracy*1.10f,"7.62 MATCH keeps a substantial advantage even when the cap is reached");
        Check(nato[rifle762[2]].Long.Accuracy<nato[rifle762[6]].Long.Accuracy*.70f,"Duplex has a real per-projectile accuracy cost, independent of secondary spread");
        Check(nato[rifle762[7]].Long.Accuracy>nato[rifle762[0]].Long.Accuracy
            && nato[rifle762[4]].Long.Accuracy<nato[rifle762[0]].Long.Accuracy,"OTM and AP have distinct precision roles");
        Check(nato[rifle762[3]].Long.Accuracy<nato[rifle762[5]].Long.Accuracy
            && nato[rifle762[5]].Long.Accuracy<nato[rifle762[4]].Long.Accuracy,"SLAP/ADVAP/AP have differentiated precision costs");
        AmmoPrecisionContractTests();
        Console.WriteLine("PASS: 6 distinct 5.56 roles, 8 NATO profiles, no stacking, distance scaling and unchanged aim channels.");
    }

    private static void AmmoPrecisionContractTests()
    {
        var body=new ModularWeaponInternalStats {massKg=1,mechanicalPrecision=60,aimSpeed=60,aimStability=65,naturalSupport=.65f,gasFlow=1,operatingReliability=.97f};
        var cartridge=Part(new ModularWeaponInternalStats {massKg=.012f,ammunitionPrecisionFactor=1});cartridge.ammunition=true;
        var parts=new List<ModularStatPart>{Part(body),cartridge};
        var baseline=Convert(body,parts);cartridge.stats.ammunitionPrecisionFactor=1.18f;var match=Convert(body,parts);
        Near(1.027f,match.Touch.Accuracy/baseline.Touch.Accuracy,"Touch receives only 15% of the ammunition difference");
        Near(1.072f,match.Short.Accuracy/baseline.Short.Accuracy,"Short receives 40% of the ammunition difference");
        Near(1.135f,match.Medium.Accuracy/baseline.Medium.Accuracy,"Medium receives 75% of the ammunition difference");
        Near(1.18f,match.Long.Accuracy/baseline.Long.Accuracy,"Long receives the full ammunition difference");
        Near(baseline.VanillaCooldownFactor,match.VanillaCooldownFactor,"Precision alone cannot improve recoil recovery");
        Near(baseline.RangeFactor,match.RangeFactor,"Precision is not a second range bonus");
        cartridge.stats.mechanicalPrecision=100;cartridge.stats.aimStability=100;cartridge.stats.aimSpeed=100;
        var wrongFields=Convert(body,parts);
        Near(match.Long.Accuracy,wrongFields.Long.Accuracy,"Generic ammo precision/stability cannot create a duplicate hit channel");
        Near(match.VanillaWarmupFactor,wrongFields.VanillaWarmupFactor,"Generic ammo acquisition cannot bypass role isolation");
        cartridge.secondary=true;Near(1f,Convert(body,parts).AmmunitionPrecisionFactor,"Underbarrel ammunition cannot affect the primary gun");
        cartridge.secondary=false;
        cartridge.stats.ammunitionPrecisionFactor=10;Near(1.35f,Convert(body,parts).AmmunitionPrecisionFactor,"Factors have an upper bound");
        cartridge.stats.ammunitionPrecisionFactor=.1f;Near(.5f,Convert(body,parts).AmmunitionPrecisionFactor,"Factors have a lower bound too");
        cartridge.stats.ammunitionPrecisionFactor=0;Near(1,Convert(body,parts).AmmunitionPrecisionFactor,"Unspecified cartridge precision is neutral");
        body.ammunitionPrecisionFactor=1.35f;
        Near(1,Convert(body,new List<ModularStatPart>{Part(body)}).AmmunitionPrecisionFactor,"Weapon parts cannot supply cartridge consistency");
    }
}
