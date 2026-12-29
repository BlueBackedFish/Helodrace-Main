using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using NativeColor = Waylith.Math.Color;
using NativeColor32 = Waylith.Math.Color32;

namespace Helodrace
{
    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn),
        new[] { typeof(PawnGenerationRequest) })]
    public static class Patch_HelodPawnRequest
    {
        public static void Prefix(ref PawnGenerationRequest request)
        {
            Patch_HelodKeepScenarioSlotKind.Restore(ref request);
            HelodRaceSettingsDef settings = HelodRace.Settings;
            if (settings == null || HelodRace.ColonistKind == null || request.KindDef == null) return;
            PawnKindDef colonist = HelodRace.ColonistKind;
            bool explicitHelod = request.ForcedXenotype != null
                && HelodRace.XenotypeSet.Contains(request.ForcedXenotype);
            // Scenario xenotypes must create an actual Helod, not a human with Helod genes.
            if (explicitHelod && request.KindDef.race == ThingDefOf.Human)
            {
                request.PawnKindDefGetter = null;
                request.KindDef = colonist;
            }
            if (request.KindDef.race != HelodRace.Def) return;
            bool newborn = request.AllowedDevelopmentalStages.Newborn();
            // Native generation applies a chosen xenotype before forced endogenes.
            // Mixed-parent babies must start from an empty baseline, not a random
            // adult role. An explicitly inherited named lineage remains intact.
            if (newborn && request.ForcedEndogenes != null && request.ForcedCustomXenotype == null
                && request.ForcedXenotype == null)
                request.ForcedXenotype = XenotypeDefOf.Baseliner;
            // The crisis replacement is a trained Mackenzie rescuer. Keep this
            // default ahead of the ordinary five-lineage random fallback.
            if (!newborn && request.KindDef.defName == "HD_RescuerInBlack"
                && request.ForcedCustomXenotype == null && !explicitHelod)
                request.ForcedXenotype = DefDatabase<XenotypeDef>.GetNamed("HD_MackenzieValleyHelod");
            if (!request.FixedGender.HasValue && !request.KindDef.fixedGender.HasValue)
                request.FixedGender = Rand.Chance(settings.maleProbability) ? Gender.Male : Gender.Female;
            // Keep explicit custom xenotypes; their incompatible genes are filtered on insertion.
            if (!newborn
                && request.ForcedCustomXenotype == null
                && !HelodRace.XenotypeSet.Contains(request.ForcedXenotype))
                request.ForcedXenotype = HelodXenotypeSelection.Choose(request.KindDef,request.Faction);
        }
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.XenotypesAvailableFor))]
    public static class Patch_HelodXenotypeChoices
    {
        [ThreadStatic] private static List<XenotypeDef> removed;

        public static void Postfix(PawnKindDef kind, Dictionary<XenotypeDef, float> __result)
        {
            HelodRaceSettingsDef settings = HelodRace.Settings;
            if (settings == null) return;
            bool helod = kind.race == HelodRace.Def;
            // Vanilla also reads its shared dictionary directly, so mutate it in place.
            if (removed == null) removed = new List<XenotypeDef>();
            removed.Clear();
            foreach (KeyValuePair<XenotypeDef, float> entry in __result)
                if (HelodRace.XenotypeSet.Contains(entry.Key) != helod) removed.Add(entry.Key);
            for (int i = 0; i < removed.Count; i++) __result.Remove(removed[i]);
            removed.Clear();
            if (__result.Count == 0)
            {
                if (helod)
                    foreach (XenotypeDef xenotype in HelodRace.HelodXenotypes) __result[xenotype] = 1f;
                else __result[XenotypeDefOf.Baseliner] = 1f;
            }
        }
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.AdjustXenotypeForFactionlessPawn))]
    public static class Patch_HelodFactionlessXenotype
    {
        public static void Postfix(Pawn pawn, PawnGenerationRequest request, ref XenotypeDef xenotype)
        {
            HelodRaceSettingsDef settings = HelodRace.Settings;
            if (settings == null || request.ForcedCustomXenotype != null || request.AllowedDevelopmentalStages.Newborn()) return;
            bool helod = HelodRace.IsHelod(pawn);
            if (HelodRace.XenotypeSet.Contains(xenotype) == helod) return;
            if (helod) xenotype = HelodXenotypeSelection.Choose(request.KindDef,request.Faction);
            else if (!HelodRace.NonHelodXenotypes
                .TryRandomElementByWeight(x => x.factionlessGenerationWeight, out xenotype))
                xenotype = XenotypeDefOf.Baseliner;
        }
    }

    [HarmonyPatch(typeof(StartingPawnUtility), "get_DefaultStartingPawnRequest")]
    public static class Patch_HelodStartingPawn
    {
        public static void Postfix(ref PawnGenerationRequest __result)
        {
            if (HelodRace.Settings == null || HelodRace.ColonistKind == null) return;
            string faction = __result.Faction?.def?.defName;
            if (faction == "HD_HelodPlayerColony"
                && __result.KindDef == PawnKindDefOf.Colonist
                && __result.ForcedCustomXenotype == null
                && (__result.ForcedXenotype == null || __result.ForcedXenotype == XenotypeDefOf.Baseliner))
            {
                __result.PawnKindDefGetter = null;
                __result.KindDef = HelodRace.ColonistKind;
                __result.ForcedXenotype = null;
            }
        }
    }

    // Scenario xenotype slots store a per-xenotype kind getter (e.g. fixed caravan outfits).
    // Humanoid Alien Races' reroll option swaps the slot to its default request while the pawn
    // is generated, which yields a generic colonist. Capture the slot's own request before that
    // swap and restore its getter and xenotype on the request actually generated.
    [HarmonyPatch(typeof(StartingPawnUtility), "NewGeneratedStartingPawn")]
    public static class Patch_HelodKeepScenarioSlotKind
    {
        private static readonly AccessTools.FieldRef<List<PawnGenerationRequest>> Requests =
            AccessTools.StaticFieldRefAccess<List<PawnGenerationRequest>>(
                AccessTools.Field(typeof(StartingPawnUtility), "StartingAndOptionalPawnGenerationRequests"));

        [ThreadStatic] private static Func<XenotypeDef, PawnKindDef> slotGetter;
        [ThreadStatic] private static XenotypeDef slotXenotype;

        [HarmonyPriority(Priority.First)]
        public static void Prefix(int index, out (Func<XenotypeDef, PawnKindDef>, XenotypeDef) __state)
        {
            __state = (slotGetter, slotXenotype);
            List<PawnGenerationRequest> requests = Requests();
            bool valid = requests != null && index >= 0 && index < requests.Count;
            slotGetter = valid ? requests[index].PawnKindDefGetter : null;
            slotXenotype = valid ? requests[index].ForcedXenotype : null;
        }

        // HAR also leaves its default request in the slot afterwards; put the slot's
        // getter and xenotype back so later rerolls and the page keep the scenario kind.
        public static void Finalizer(int index, (Func<XenotypeDef, PawnKindDef>, XenotypeDef) __state)
        {
            List<PawnGenerationRequest> requests = Requests();
            if (slotGetter != null && requests != null && index >= 0 && index < requests.Count)
            {
                PawnGenerationRequest stored = requests[index];
                if (stored.PawnKindDefGetter == null)
                {
                    Restore(ref stored);
                    requests[index] = stored;
                }
            }
            (slotGetter, slotXenotype) = __state;
        }

        internal static void Restore(ref PawnGenerationRequest request)
        {
            if (slotGetter == null || request.PawnKindDefGetter != null) return;
            request.PawnKindDefGetter = slotGetter;
            if (request.ForcedCustomXenotype == null && slotXenotype != null)
                request.ForcedXenotype = slotXenotype;
        }
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GetBodyTypeFor))]
    public static class Patch_HelodBodyType
    {
        public static bool Prefix(Pawn pawn, ref BodyTypeDef __result)
        {
            if (!HelodRace.IsHelod(pawn)) return true;
            __result = pawn.DevelopmentalStage.Baby() ? BodyTypeDefOf.Baby
                : pawn.DevelopmentalStage.Child() ? BodyTypeDefOf.Child : BodyTypeDefOf.Female;
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_StoryTracker), nameof(Pawn_StoryTracker.TryGetRandomHeadFromSet))]
    public static class Patch_HelodHeadChoices
    {
        public static void Prefix(Pawn ___pawn, ref IEnumerable<HeadTypeDef> options)
        {
            if (HelodRace.Settings == null || options == null) return;
            if (HelodRace.IsHelod(___pawn)) options = HelodRace.HeadsFor(___pawn.gender);
            else options = options.Where(head => !HelodRace.NonHumanHeads.Contains(head));
        }
    }

    [HarmonyPatch(typeof(PawnStyleItemChooser), nameof(PawnStyleItemChooser.WantsToUseStyle))]
    public static class Patch_HelodStyleChoices
    {
        public static bool Prefix(Pawn pawn, StyleItemDef styleItemDef, ref bool __result)
        {
            if (!HelodRace.IsHelod(pawn)) return true;
            if (styleItemDef is HairDef hair)
                __result = HelodRace.HairAllowed(hair, pawn.gender);
            else if (styleItemDef is BeardDef)
                __result = styleItemDef == BeardDefOf.NoBeard;
            else if (styleItemDef is TattooDef)
                __result = styleItemDef == TattooDefOf.NoTattoo_Body
                    || styleItemDef == TattooDefOf.NoTattoo_Face;
            else return true;
            return false;
        }
    }

    [HarmonyPatch(typeof(PawnStyleItemChooser), nameof(PawnStyleItemChooser.RandomHairFor))]
    public static class Patch_HelodHair
    {
        public static void Postfix(Pawn pawn, ref HairDef __result)
        {
            if (!HelodRace.IsHelod(pawn) || __result != null && HelodRace.HairAllowed(__result, pawn.gender)) return;
            if (HelodRace.HelodHairs.Where(h => HelodRace.HairAllowed(h, pawn.gender))
                .TryRandomElement(out HairDef hair)) __result = hair;
        }
    }

    [HarmonyPatch(typeof(PawnHairColors), nameof(PawnHairColors.RandomHairColor))]
    public static class Patch_HelodHairPalette
    {
        private static readonly NativeColor32[] Colors =
        {
            new NativeColor32(92,92,92,255), new NativeColor32(181,132,102,255),
            new NativeColor32(153,69,0,255), new NativeColor32(221,150,0,255),
            new NativeColor32(242,214,153,255), new NativeColor32(148,138,138,255),
            new NativeColor32(181,135,89,255), new NativeColor32(171,40,46,255),
            new NativeColor32(229,193,255,255), new NativeColor32(0,206,255,255),
            new NativeColor32(230,230,230,255)
        };
        private static readonly int[] Weights = { 70,150,150,100,100,50,40,30,40,40,20 };
        private static readonly int[] ColorIndices = { 0,1,2,3,4,5,6,7,8,9,10 };

        public static bool Prefix(Pawn pawn, int ageYears, ref Color __result)
        {
            if (!HelodRace.IsHelod(pawn)) return true;
            // Gene hair overrides still take precedence in the vanilla gene tracker.
            __result = PawnHairColors.HasGreyHair(pawn, ageYears)
                ? PawnHairColors.RandomGreyHairColor()
                : ((NativeColor)Colors[ColorIndices.RandomElementByWeight(i => Weights[i])]).ToGame();
            return false;
        }
    }

    /// <summary>Marks a pawn kind whose members are never scarred or blinded for their beliefs when they are generated.</summary>
    public sealed class IntactPawnExtension : DefModExtension { }

    [HarmonyPatch]
    public static class Patch_IntactPawns
    {
        private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(PawnGenerator), "AddRequiredScars");
            yield return AccessTools.Method(typeof(PawnGenerator), "AddBlindness");
        }

        public static bool Prefix(Pawn pawn) => pawn.kindDef.GetModExtension<IntactPawnExtension>() == null;
    }
}
