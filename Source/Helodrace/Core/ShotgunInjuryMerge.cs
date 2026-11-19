using System;
using HarmonyLib;
using Verse;

namespace Helodrace
{
    /// <summary>One fragment of a burst striking a pawn (virtual fragment field); its wounds merge per burst.</summary>
    internal sealed class FragmentWoundContext
    {
        [ThreadStatic] internal static FragmentWoundContext Current;
        internal Pawn pawn;
        internal int burstId;
        internal int fragmentId;
    }

    /// <summary>
    /// Merges same-part, same-type injuries of one shotgun shell (pellets) or one fragment burst into a single
    /// injury whose label carries the count; wounds of different shells and bursts stay separate.
    /// </summary>
    internal sealed class ShotgunInjuryMerge
    {
        [ThreadStatic] internal static ShotgunInjuryMerge Current;
        internal Hediff_Injury incoming;
        internal Hediff_Injury target;
        internal GameComponent_ShotgunWounds ledger;
        internal int groupId;
        internal int memberId = -1;
        internal MergedWoundKind kind;
        internal bool merged;

        internal bool CanMerge(Hediff_Injury existing)
        {
            ShotgunWound wound = ledger.For(existing);
            return wound != null && wound.shellId == groupId && wound.kind == kind
                && existing != incoming && existing.pawn == incoming.pawn
                && incoming.Part != null && existing.Part == incoming.Part && existing.def == incoming.def
                && existing.destroysBodyParts == incoming.destroysBodyParts
                && existing.Severity + incoming.Severity <= existing.def.maxSeverity
                && !existing.IsTended() && !incoming.IsTended()
                && !existing.IsPermanent() && !incoming.IsPermanent();
        }
    }

    // Keep the game's injury addition, part destruction and health notifications.
    // Only enable merging during injury addition from an actual pellet impact.
    [HarmonyPatch(typeof(HediffSet), nameof(HediffSet.AddDirect))]
    public static class Patch_HediffSet_ShotgunInjuryMerge
    {
        internal static void Prefix(HediffSet __instance, Hediff hediff, DamageInfo? dinfo,
            out ShotgunInjuryMerge __state)
        {
            __state = ShotgunInjuryMerge.Current;
            ShotgunInjuryMerge.Current = null;
            GameComponent_ShotgunWounds ledger = GameComponent_ShotgunWounds.Current;
            if (ledger == null || !dinfo.HasValue || dinfo.Value.Amount <= 0f || !(hediff is Hediff_Injury injury)) return;
            ShotgunImpact impact = ShotgunSpreadContext.Impact;
            FragmentWoundContext fragment = FragmentWoundContext.Current;
            if (impact != null && impact.pawn == __instance.pawn)
            {
                ShotgunInjuryMerge.Current = new ShotgunInjuryMerge
                {
                    incoming = injury, ledger = ledger, groupId = impact.shell.id,
                    memberId = impact.pellet != null ? impact.pellet.thingIDNumber : -1, kind = MergedWoundKind.Pellets
                };
            }
            else if (fragment != null && fragment.pawn == __instance.pawn)
            {
                ShotgunInjuryMerge.Current = new ShotgunInjuryMerge
                {
                    incoming = injury, ledger = ledger, groupId = fragment.burstId,
                    memberId = fragment.fragmentId, kind = MergedWoundKind.Fragments
                };
            }
        }

        internal static void Postfix()
        {
            ShotgunInjuryMerge context = ShotgunInjuryMerge.Current;
            if (context != null && context.memberId >= 0)
                context.ledger.Register(context.target ?? context.incoming, context.groupId, context.memberId, context.kind);
        }

        internal static void Finalizer(ShotgunInjuryMerge __state)
        {
            ShotgunInjuryMerge.Current = __state;
        }
    }

    [HarmonyPatch(typeof(Hediff_Injury), nameof(Hediff_Injury.TryMergeWith))]
    public static class Patch_HediffInjury_ShotgunInjuryMerge
    {
        public static bool Prefix(Hediff_Injury __instance, Hediff other, ref bool __result)
        {
            ShotgunInjuryMerge context = ShotgunInjuryMerge.Current;
            if (context == null || context.incoming != other) return true;

            // AddDirect tries every existing hediff even after a successful merge.
            // A pellet's severity must be added to only one of those injuries.
            if (context.merged)
            {
                __result = false;
                return false;
            }

            if (!context.CanMerge(__instance))
            {
                // Even normally mergeable injury types stay separate across
                // shells, preserving previous hits and treatment history.
                __result = false;
                return false;
            }
            context.merged = true;
            context.target = __instance;
            __instance.Severity += context.incoming.Severity;
            __instance.ageTicks = 0;
            if (__instance.comps != null)
                foreach (HediffComp comp in __instance.comps) comp.CompPostMerged(other);
            __result = true;
            return false;
        }
    }
}
