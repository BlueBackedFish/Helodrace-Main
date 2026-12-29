using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace.Economy;

// The union liaison observer keeps the gear it came with while it serves the colony, as quest lodgers keep theirs. Its
// apparel is locked when it arrives; these patches cover the weapon and the inventory. The observer counts as a lodger
// only while the game asks what its gear may do, so work, trade and mood treat it as any other colonist.
internal static class LiaisonGear
{
    [ThreadStatic] internal static int Asking;

    internal static bool Keeps(Pawn pawn) => pawn != null && GameComponent_CommercialUnionProtection.Current?.IsServingLiaison(pawn) == true;
}

[HarmonyPatch]
internal static class Patch_LiaisonGear_Questions
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ITab_Pawn_Gear), "DrawThingRow");
        yield return AccessTools.Method(typeof(FloatMenuOptionProvider_DropEquipment), "GetSingleOptionFor", new[] { typeof(Pawn), typeof(FloatMenuContext) });
        yield return AccessTools.Method(typeof(FloatMenuOptionProvider_Equip), "GetSingleOptionFor", new[] { typeof(Thing), typeof(FloatMenuContext) });
        yield return AccessTools.Method(typeof(Building_OutfitStand), "GetFloatMenuOptionToEquipWeapon");
        yield return AccessTools.Method(typeof(JobDriver_UseOutfitStand), "PawnCanWieldWeapon");
    }

    private static void Prefix() => LiaisonGear.Asking++;

    private static void Finalizer() => LiaisonGear.Asking--;
}

[HarmonyPatch(typeof(QuestUtility), nameof(QuestUtility.IsQuestLodger))]
internal static class Patch_LiaisonGear_Lodger
{
    private static void Postfix(Pawn p, ref bool __result)
    {
        if (!__result && LiaisonGear.Asking > 0) __result = LiaisonGear.Keeps(p);
    }
}

[HarmonyPatch(typeof(EquipmentUtility), nameof(EquipmentUtility.QuestLodgerCanUnequip))]
internal static class Patch_LiaisonGear_Unequip
{
    private static void Postfix(Pawn pawn, ref bool __result)
    {
        if (__result) __result = !LiaisonGear.Keeps(pawn);
    }
}

// Whatever else would take the weapon out of its hands, being downed included.
[HarmonyPatch(typeof(Pawn_EquipmentTracker), nameof(Pawn_EquipmentTracker.TryDropEquipment))]
internal static class Patch_LiaisonGear_Drop
{
    private static bool Prefix(Pawn_EquipmentTracker __instance, ref ThingWithComps resultingEq, ref bool __result)
    {
        if (!LiaisonGear.Keeps(__instance.pawn)) return true;
        resultingEq = null;
        __result = false;
        return false;
    }
}

[HarmonyPatch(typeof(StrippableUtility), nameof(StrippableUtility.CanBeStrippedByColony))]
internal static class Patch_LiaisonGear_Strip
{
    private static void Postfix(Thing th, ref bool __result)
    {
        if (__result) __result = !LiaisonGear.Keeps(th as Pawn);
    }
}

// The caravan gear tab moves weapons directly between pawns.
[HarmonyPatch]
internal static class Patch_LiaisonGear_Caravan
{
    private static readonly AccessTools.FieldRef<WITab_Caravan_Gear, Thing> Dragged = AccessTools.FieldRefAccess<WITab_Caravan_Gear, Thing>("draggedItem");
    private static readonly AccessTools.FieldRef<WITab_Caravan_Gear, bool> Dropped = AccessTools.FieldRefAccess<WITab_Caravan_Gear, bool>("droppedDraggedItem");

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(WITab_Caravan_Gear), "MoveDraggedItemToInventory");
        yield return AccessTools.Method(typeof(WITab_Caravan_Gear), "TryEquipDraggedItem");
    }

    private static bool Prefix(WITab_Caravan_Gear __instance, object[] __args)
    {
        Thing item = Dragged(__instance);
        Pawn holder = (item?.ParentHolder as Pawn_EquipmentTracker)?.pawn;
        Pawn receiver = __args.Length > 0 && item?.def.IsWeapon == true ? __args[0] as Pawn : null;
        Pawn keeper = LiaisonGear.Keeps(holder) ? holder : LiaisonGear.Keeps(receiver) ? receiver : null;
        if (keeper == null) return true;
        Messages.Message("HD_UnionProtection_GearIssued".Translate(keeper.LabelShortCap), keeper, MessageTypeDefOf.RejectInput, false);
        Dropped(__instance) = false;
        Dragged(__instance) = null;
        return false;
    }
}
