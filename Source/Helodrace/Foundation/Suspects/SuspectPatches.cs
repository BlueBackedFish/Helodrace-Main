using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation.Suspects
{
    /// <summary>Turrets and drafted pawns leave a suspect alone once the hands are up. Direct orders still work.</summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ThreatDisabled))]
    public static class Patch_Pawn_ThreatDisabled_Suspect
    {
        public static void Postfix(Pawn __instance, ref bool __result)
        {
            if (!__result && SuspectRegistry.HasSurrendered(__instance)) __result = true;
        }
    }

    /// <summary>A suspect who gave up does not resist a normal arrest either.</summary>
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetAcceptArrestChance))]
    public static class Patch_Pawn_GetAcceptArrestChance_Suspect
    {
        public static void Postfix(Pawn __instance, ref float __result)
        {
            if (SuspectRegistry.HasSurrendered(__instance)) __result = 1f;
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.GetInspectString))]
    public static class Patch_Pawn_GetInspectString_Suspect
    {
        public static void Postfix(Pawn __instance, ref string __result)
        {
            SuspectState state = SuspectRegistry.StateOf(__instance);
            if (state == SuspectState.None) return;
            string line = "HD_Suspect_Inspect".Translate(GameComponent_Suspects.StateLabel(state));
            __result = __result.NullOrEmpty() ? line : __result + "\n" + line;
        }
    }
}
