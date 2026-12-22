using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace Helodrace.ModernWar
{
    [HarmonyPatch(typeof(Verb_LaunchProjectile), "get_Projectile")]
    public static class Patch_Verb_Projectile_ModularWeapon
    {
        // Every mod assembly is loaded before patches run. Null without Combat Extended.
        private static readonly Assembly combatExtended = System.Array.Find(
            System.AppDomain.CurrentDomain.GetAssemblies(), assembly => assembly.GetName().Name == "CombatExtended");

        [HarmonyPostfix]
        public static void Postfix(Verb_LaunchProjectile __instance, ref ThingDef __result)
        {
            if (__instance is Verb_ShootModularUnderbarrel) return;
            // CE resolves the projectile from CompAmmoUser.CurrentAmmo. Replacing that
            // result with a vanilla projectile would silently defeat CE ammo selection.
            // Keep the main assembly CE-agnostic by identifying the verb assembly.
            if (combatExtended != null && __instance.GetType().Assembly == combatExtended)
                return;

            ThingWithComps weapon = __instance.EquipmentSource;
            if (weapon == null) return;
            // Experimental graph rifles fire the bullet of their loaded ammunition.
            ThingDef replacement = weapon.GetComp<CompModularWeaponNode>()?.ProjectileOverride
                ?? weapon.GetComp<ModularGraph.CompGraphModularWeapon>()?.ProjectileOverride;
            if (replacement != null) __result = replacement;
        }
    }

    [HarmonyPatch(typeof(Verb), "TryCastNextBurstShot")]
    public static class Patch_Verb_CastSound_ModularWeapon
    {
        private static readonly FieldInfo CastField = AccessTools.Field(
            typeof(VerbProperties),
            nameof(VerbProperties.soundCast));
        private static readonly FieldInfo TailField = AccessTools.Field(
            typeof(VerbProperties),
            nameof(VerbProperties.soundCastTail));
        private static readonly MethodInfo ResolveCastMethod = AccessTools.Method(
            typeof(Patch_Verb_CastSound_ModularWeapon),
            nameof(ResolveCast));
        private static readonly MethodInfo ResolveTailMethod = AccessTools.Method(
            typeof(Patch_Verb_CastSound_ModularWeapon),
            nameof(ResolveTail));

        public static SoundDef ResolveCast(SoundDef original, Verb verb)
        {
            if (verb is Verb_ShootModularUnderbarrel) return original;
            SoundDef replacement = verb?.EquipmentSource
                ?.TryGetComp<CompModularWeaponNode>()
                ?.SoundCastOverride;
            return replacement ?? original;
        }

        public static SoundDef ResolveTail(SoundDef original, Verb verb)
        {
            if (verb is Verb_ShootModularUnderbarrel) return original;
            SoundDef replacement = verb?.EquipmentSource
                ?.TryGetComp<CompModularWeaponNode>()
                ?.SoundCastTailOverride;
            return replacement ?? original;
        }

        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Transpiler(
            IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode != OpCodes.Ldfld
                    || !(instruction.operand is FieldInfo field))
                    continue;

                if (field == CastField)
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, ResolveCastMethod);
                }
                else if (field == TailField)
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, ResolveTailMethod);
                }
            }
        }
    }

    [HarmonyPatch(typeof(Verb_LaunchProjectile), "TryCastShot")]
    public static class Patch_Verb_MuzzleFlash_ModularWeapon
    {
        [HarmonyPostfix]
        public static void Postfix(Verb_LaunchProjectile __instance, bool __result)
        {
            if (!__result || __instance is Verb_ShootModularUnderbarrel) return;

            CompModularWeaponNode comp = __instance?.EquipmentSource
                ?.TryGetComp<CompModularWeaponNode>();
            ModularWeaponCycleUtility.NotifyShot(__instance, comp);
        }
    }
}
