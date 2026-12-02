using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Handling of personal firearms while reloading is tracked. The stock cooldowns were tuned when they stood in
    /// for reloading; with a real reload they shrink to the time the action needs, and the aiming time
    /// (warmup) carries the pacing. Sharpshooter fanning and double taps keep almost no recovery, as in the
    /// Combat Extended patches. Fixed weapons read <see cref="PersonalMagazineExtension"/>; modular rifles scale.
    /// </summary>
    public static class PersonalReloadBalance
    {
        /// <summary>Modular rifles keep their mechanical rate-of-fire floor; the recoil-recovery cooldown above it shrinks.</summary>
        public const float ModularCooldownScale = 0.5f;
        /// <summary>Modular rifles aim longer in exchange.</summary>
        public const float ModularWarmupScale = 1.2f;

        public static CompPersonalMagazine TrackedMagazine(Thing weapon)
        {
            CompPersonalMagazine magazine = weapon?.TryGetComp<CompPersonalMagazine>();
            return magazine != null && magazine.UsesReload ? magazine : null;
        }

        public static bool SharpshooterModeOn(Thing weapon)
        {
            CompSharpshooterWeapon sharpshooter = weapon?.TryGetComp<CompSharpshooterWeapon>();
            return sharpshooter != null && !sharpshooter.Props.ExternallyOwned && sharpshooter.AltModeEffective;
        }
    }

    [HarmonyPatch(typeof(StatExtension), nameof(StatExtension.GetStatValue))]
    public static class Patch_StatExtension_PersonalReloadCooldown
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Thing thing, StatDef stat, ref float __result)
        {
            if (stat != StatDefOf.RangedWeapon_Cooldown || thing == null) return;
            CompPersonalMagazine magazine = PersonalReloadBalance.TrackedMagazine(thing);
            if (magazine == null) return;
            float? cooldown = magazine.TrackedCooldownSeconds(PersonalReloadBalance.SharpshooterModeOn(thing));
            if (cooldown.HasValue) __result = cooldown.Value;
        }
    }

    [HarmonyPatch(typeof(Verb_LaunchProjectile), "get_WarmupTime")]
    public static class Patch_VerbWarmupTime_PersonalReload
    {
        [HarmonyPostfix]
        public static void Postfix(Verb __instance, ref float __result)
        {
            float factor = PersonalReload.MagazineOf(__instance)?.TrackedWarmupFactor ?? 1f;
            if (factor != 1f) __result *= factor;
        }
    }

    /// <summary>The gunslinger's cooldown bonus applies while reloading is not tracked; with it, or when an integration owns ammunition and reloading, the bonus is faster revolver reloads.</summary>
    [HarmonyPatch(typeof(StatExtension), nameof(StatExtension.GetStatValue))]
    public static class Patch_StatExtension_GunslingerCooldown
    {
        [HarmonyPostfix]
        public static void Postfix(Thing thing, StatDef stat, ref float __result)
        {
            if (stat != StatDefOf.RangedCooldownFactor || !(thing is Pawn pawn) || PersonalReload.Enabled || PersonalReload.ExternalAmmunitionOwner) return;
            System.Collections.Generic.List<Trait> traits = pawn.story?.traits?.allTraits;
            if (traits == null) return;
            for (int i = 0; i < traits.Count; i++)
            {
                RevolverReloadTraitExtension trait = traits[i].def.GetModExtension<RevolverReloadTraitExtension>();
                if (trait != null) __result *= trait.cooldownFactorWithoutReload;
            }
        }
    }

    /// <summary>The gunslinger's pistol sharpshooter mode reaches further; the bonus scales with the weapon's range multiplier like the base range.</summary>
    [HarmonyPatch(typeof(Verb), "get_EffectiveRange")]
    public static class Patch_Verb_EffectiveRange_PistolMode
    {
        [HarmonyPostfix]
        public static void Postfix(Verb __instance, ref float __result)
        {
            CompSharpshooterWeapon comp = __instance.EquipmentSource?.TryGetComp<CompSharpshooterWeapon>();
            if (comp == null || !comp.Props.pistolRangeBonus || !comp.altModeActive || __instance != comp.AltVerb) return;
            float bonus = RevolverReloadTraitExtension.PistolModeRangeBonus(comp.Wielder);
            if (bonus > 0f && comp.CanUseSharpshooterMode)
                __result += bonus * __instance.EquipmentSource.GetStatValue(StatDefOf.RangedWeapon_RangeMultiplier);
        }
    }
}
