using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.ModernWar;

internal static partial class Program
{
    private static void StatDirectionTests()
    {
        var raw=new ModularWeaponInternalStats {massKg=1.5f,recoilImpulse=5,muzzleRise=4,
            aimSpeed=55,aimStability=65,mechanicalPrecision=60,operatingReliability=.97f,gasFlow=1,
            receiverLengthMeters=.18f,naturalSupport=.15f};
        var profile=new ModularWeaponStockProperties {adjustable=true,retractedOffset=.04f,extendedOffset=-.04f};
        var stock=Part(new ModularWeaponInternalStats {massKg=.3f});stock.stock=profile;
        var parts=new List<ModularStatPart>{Part(raw),stock};
        stock.stockOffset=profile.retractedOffset;var retracted=Convert(raw,parts);
        stock.stockOffset=profile.extendedOffset;var extended=Convert(raw,parts);
        Near(retracted.MassKg,extended.MassKg,"Extension does not change component mass");
        Near(retracted.Long.MechanicalCeiling,extended.Long.MechanicalCeiling,"Stock state cannot improve inherent precision");
        Check(extended.AimStability>retracted.AimStability && extended.Long.Accuracy>retracted.Long.Accuracy,"Extension improves sustained aim");
        Check(extended.VanillaCooldownFactor<retracted.VanillaCooldownFactor,"Extension improves recoil recovery");
        Check(extended.VanillaWarmupFactor>retracted.VanillaWarmupFactor,"Extension pays a handling-length cost");
        Check(extended.Long.HoldEfficiency-retracted.Long.HoldEfficiency>extended.Touch.HoldEfficiency-retracted.Touch.HoldEfficiency,
            "Stock support matters more at long range than touch range");
        Near(0,profile.Extension(.5f),"Retracted stop clamps in reverse-sign geometry");
        Near(1,profile.Extension(-.5f),"Extended stop clamps in reverse-sign geometry");
        var before=Convert(raw,parts);raw.aimSpeed+=20;var faster=Convert(raw,parts);
        Check(faster.VanillaWarmupFactor<before.VanillaWarmupFactor,"Aim speed improves pre-shot readiness");
        Near(before.VanillaCooldownFactor,faster.VanillaCooldownFactor,"Aim speed cannot improve cooldown");
        Near(before.Long.Accuracy,faster.Long.Accuracy,"Aim speed cannot directly improve long-range accuracy");
        raw.aimSpeed-=20;raw.mechanicalPrecision+=10;var precise=Convert(raw,parts);
        Check(precise.Long.MechanicalCeiling>before.Long.MechanicalCeiling,"Mechanical precision improves the accuracy ceiling");
        Near(before.Long.HoldEfficiency,precise.Long.HoldEfficiency,"Precision cannot improve hold efficiency");
        raw.mechanicalPrecision-=10;raw.aimStability-=20;var shaky=Convert(raw,parts);
        Near(before.Long.MechanicalCeiling,shaky.Long.MechanicalCeiling,"Hold stability cannot improve mechanical ceiling");
        Check(shaky.Long.Accuracy<before.Long.Accuracy,"Hold affects accuracy");
        raw.aimStability+=20;
        Check(new ModularWeaponStockProperties {adjustable=true}.ConfigErrors().Any(),"Coincident adjustable endpoints rejected");
        Near(0,new ModularWeaponStockProperties {adjustable=true}.Extension(0),"Incomplete live stock authoring never produces NaN");
        Check(new ModularWeaponStockProperties {extendedSupport=float.NaN}.ConfigErrors().Any(),"Non-finite stock support rejected");
        Check(new ModularWeaponStockProperties {extendedLengthMeters=-1}.ConfigErrors().Any(),"Invalid physical stock lengths rejected");

        var launcher=Part(new ModularWeaponInternalStats {massKg=.5f,mechanicalPrecision=100,aimStability=100,
            barrelLengthInches=30,rangeAdjustmentPercent=100,gasFlow=1});
        launcher.secondary=true;
        var own=Convert(raw,parts);var combined=Convert(raw,new List<ModularStatPart>(parts){launcher});
        Near(own.Long.MechanicalCeiling,combined.Long.MechanicalCeiling,"Secondary launcher cannot improve primary precision");
        Near(own.AimStability,combined.AimStability,"Secondary launcher cannot improve primary hold");
        Near(own.RangeFactor,combined.RangeFactor,"Secondary launcher cannot improve primary range");
        Near(own.HandlingLengthMeters,combined.HandlingLengthMeters,"Secondary barrel cannot change the primary barrel's length");
        Check(combined.MassKg>own.MassKg,"Secondary launchers still add handling mass");
        Console.WriteLine("PASS: split precision/hold/acquisition, stock travel and secondary launchers.");
    }
}
