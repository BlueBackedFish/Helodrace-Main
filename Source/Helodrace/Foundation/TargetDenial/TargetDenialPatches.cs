using System;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using Event = UnityEngine.Event;
using EventType = UnityEngine.EventType;

namespace Helodrace.Foundation
{
    /// <summary>
    /// Filters what the targeter finds under the mouse. A protected pawn is skipped like any other invalid target, so
    /// whatever else is there (a building, or the ground for weapons that accept a cell) can still be picked.
    /// </summary>
    [HarmonyPatch(typeof(Targeter), "CurrentTargetUnderMouse")]
    public static class Patch_Targeter_CurrentTargetUnderMouse_TargetDenial
    {
        private static bool searching;
        private static ITargetingSource source;
        private static TargetingParameters parameters;

        /// <summary>The protected pawn the last search skipped, if any.</summary>
        internal static Pawn Skipped { get; private set; }

        public static void Prefix(Targeter __instance, TargetingParameters ___targetParams)
        {
            searching = true;
            Skipped = null;
            source = __instance.targetingSource;
            parameters = ___targetParams;
        }

        public static void Finalizer()
        {
            searching = false;
            source = null;
            parameters = null;
        }

        internal static bool Skips(Thing thing)
        {
            if (!searching || !(thing is Pawn pawn) || !TargetDenial.Blocks(source?.Caster, pawn)
                || !TargetDenial.IsAttackTargeting(source, parameters, pawn))
            {
                return false;
            }
            Skipped = pawn;
            return true;
        }
    }

    [HarmonyPatch(typeof(TargetingParameters), nameof(TargetingParameters.CanTarget))]
    public static class Patch_TargetingParameters_CanTarget_TargetDenial
    {
        public static void Postfix(TargetInfo targ, ref bool __result)
        {
            if (__result && Patch_Targeter_CurrentTargetUnderMouse_TargetDenial.Skips(targ.Thing))
            {
                __result = false;
            }
        }
    }

    [HarmonyPatch(typeof(TargetingParameters), nameof(TargetingParameters.ForAttackAny))]
    public static class Patch_TargetingParameters_ForAttackAny_TargetDenial
    {
        public static void Postfix(TargetingParameters __result) => TargetDenial.MarkAttack(__result);
    }

    /// <summary>Explains a click on a protected pawn and keeps the targeter open for another choice.</summary>
    [HarmonyPatch(typeof(Targeter), nameof(Targeter.ProcessInputEvents))]
    public static class Patch_Targeter_ProcessInputEvents_TargetDenial
    {
        private static readonly Func<Targeter, bool, LocalTargetInfo> underMouse =
            AccessTools.MethodDelegate<Func<Targeter, bool, LocalTargetInfo>>(
                AccessTools.Method(typeof(Targeter), "CurrentTargetUnderMouse"));

        public static bool Prefix(Targeter __instance)
        {
            // The targeter reads its clicks from the game's IMGUI event, so consuming one has to go through it too.
            Event current = Event.current;
            if (current.type != EventType.MouseDown || current.button != 0 || !__instance.IsTargeting)
            {
                return true;
            }
            if (underMouse(__instance, false).IsValid)
            {
                return true;
            }
            Pawn skipped = Patch_Targeter_CurrentTargetUnderMouse_TargetDenial.Skipped;
            if (skipped == null)
            {
                return true;
            }
            TargetDenial.NotifyBlocked(skipped);
            current.Use();
            return false;
        }
    }

    /// <summary>
    /// The menu only greys the attack out, so the right click that opens it counts as the attempt. The open menu asks for
    /// the same actions again every few frames, which does not.
    /// </summary>
    internal static class TargetDenialRightClick
    {
        internal static void Notice(Thing target)
        {
            Event current = Event.current;
            if (current != null && current.type == EventType.MouseDown && current.button == 1)
            {
                TargetDenialGlitch.Play(target);
            }
        }
    }

    /// <summary>Drafted right-click attacks, the squad and melee attack commands and ordered animal attacks.</summary>
    [HarmonyPatch(typeof(FloatMenuUtility), nameof(FloatMenuUtility.GetRangedAttackAction))]
    public static class Patch_FloatMenuUtility_GetRangedAttackAction_TargetDenial
    {
        public static void Postfix(Pawn pawn, LocalTargetInfo target, ref string failStr, ref Action __result)
        {
            if (__result != null && TargetDenial.Blocks(pawn, target))
            {
                __result = null;
                failStr = "HD_TargetDenial_FailReason".Translate().ToString();
                TargetDenialRightClick.Notice(target.Thing);
            }
        }
    }

    [HarmonyPatch(typeof(FloatMenuUtility), nameof(FloatMenuUtility.GetMeleeAttackAction))]
    public static class Patch_FloatMenuUtility_GetMeleeAttackAction_TargetDenial
    {
        public static void Postfix(Pawn pawn, LocalTargetInfo target, ref string failStr, ref Action __result)
        {
            if (__result != null && TargetDenial.Blocks(pawn, target))
            {
                __result = null;
                failStr = "HD_TargetDenial_FailReason".Translate().ToString();
                TargetDenialRightClick.Notice(target.Thing);
            }
        }
    }

    /// <summary>
    /// The last gate for player orders to pawns: menus opened, or ability confirmations shown, before the device came
    /// on, and any order that reached here without the targeter.
    /// </summary>
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob))]
    public static class Patch_PawnJobTracker_TryTakeOrderedJob_TargetDenial
    {
        public static bool Prefix(Pawn ___pawn, Job job, ref bool __result)
        {
            if (___pawn.Faction?.IsPlayer != true && !___pawn.IsPlayerControlled
                || !TargetDenial.BlocksJob(___pawn, job))
            {
                return true;
            }
            TargetDenial.NotifyBlocked(TargetDenial.Blocks(___pawn, job.targetA) ? job.targetA.Thing : job.targetB.Thing);
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(Building_TurretGun), nameof(Building_TurretGun.OrderAttack))]
    public static class Patch_BuildingTurretGun_OrderAttack_TargetDenial
    {
        public static bool Prefix(Building_TurretGun __instance, LocalTargetInfo targ)
        {
            if (!TargetDenial.Blocks(__instance, targ))
            {
                return true;
            }
            TargetDenial.NotifyBlocked(targ.Thing);
            return false;
        }
    }
}
