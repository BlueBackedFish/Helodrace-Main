using HarmonyLib;
using RimWorld;
using Vector3 = System.Numerics.Vector3;
using Verse;

namespace Helodrace.ModernWar
{
    [HarmonyPatch(typeof(PawnRenderUtility), nameof(PawnRenderUtility.DrawEquipmentAiming))]
    internal static class Patch_DrawEquipmentAiming_HelodraceHeight
    {
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        private static void Prefix(Thing eq, ref UnityEngine.Vector3 drawLoc)
        {
            if (eq?.def?.IsRangedWeapon == true
                && eq.def.modContentPack == HelodraceBase.Instance?.Content)
            {
                Vector3 result = drawLoc.ToNative();
                result.Z += 0.05f;
                drawLoc = result.ToGame();
            }
        }
    }
}
