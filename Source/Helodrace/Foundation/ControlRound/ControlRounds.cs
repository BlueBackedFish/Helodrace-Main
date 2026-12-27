using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation.ControlRound
{
    /// <summary>On the damage def of a control round: the hediff a hit leaves in the pawn.</summary>
    public sealed class ControlRoundDamageExtension : DefModExtension
    {
        public HediffDef hediff;
    }

    /// <summary>On the hediff of an embedded control round. The duration is its Disappears comp.</summary>
    public sealed class ControlRoundExtension : DefModExtension
    {
        /// <summary>Tiles around the spot of the hit in which the pawn takes up positions and charges in melee.</summary>
        public float guardRadius = 12f;
        /// <summary>Ticks another pawn needs to pull the round out.</summary>
        public int removeTicks = 150;
    }

    /// <summary>Public entry points: embed, query and remove control rounds.</summary>
    public static class ControlRounds
    {
        // Read by pawn property getters on any thread, so changes replace the table instead of editing it.
        private static volatile Dictionary<Pawn, Hediff_ControlRound> embedded = new Dictionary<Pawn, Hediff_ControlRound>();

        /// <summary>The round stuck in the pawn, or null.</summary>
        public static Hediff_ControlRound EmbeddedIn(Pawn pawn)
        {
            Dictionary<Pawn, Hediff_ControlRound> table = embedded;
            return pawn != null && table.Count > 0 && table.TryGetValue(pawn, out Hediff_ControlRound round) ? round : null;
        }

        /// <summary>True while a round moves the pawn: not while downed, dead, off the map or in a mental state.</summary>
        public static bool IsControlled(Pawn pawn) => EmbeddedIn(pawn)?.Controlling == true;

        /// <summary>The guard behaviour lives in the humanlike think tree; other pawns only take the impact.</summary>
        public static bool CanAffect(Pawn pawn) => pawn != null && !pawn.Dead && pawn.RaceProps.Humanlike && !pawn.IsSubhuman;

        /// <summary>Sticks a round in the pawn, or restarts the duration of the one already there.</summary>
        public static Hediff_ControlRound TryEmbed(Pawn pawn, HediffDef def, BodyPartRecord part = null, DamageInfo? dinfo = null)
        {
            if (def == null || !CanAffect(pawn)) return null;
            if (pawn.health.hediffSet.GetFirstHediffOfDef(def) is Hediff_ControlRound current)
            {
                current.TryGetComp<HediffComp_Disappears>()?.ResetElapsedTicks();
                return current;
            }
            if (part != null && pawn.health.hediffSet.PartIsMissing(part)) part = null;
            var round = HediffMaker.MakeHediff(def, pawn, part) as Hediff_ControlRound;
            if (round != null) pawn.health.AddHediff(round, part, dinfo);
            return round;
        }

        /// <summary>Takes the round out and returns the pawn to its earlier state.</summary>
        public static bool Remove(Pawn pawn)
        {
            Hediff_ControlRound round = EmbeddedIn(pawn);
            if (round == null) return false;
            pawn.health.RemoveHediff(round);
            return true;
        }

        internal static void Register(Hediff_ControlRound round)
        {
            if (EmbeddedIn(round.pawn) == round) return;
            embedded = new Dictionary<Pawn, Hediff_ControlRound>(embedded) { [round.pawn] = round };
        }

        internal static void Unregister(Hediff_ControlRound round)
        {
            if (EmbeddedIn(round.pawn) != round) return;
            var table = new Dictionary<Pawn, Hediff_ControlRound>(embedded);
            table.Remove(round.pawn);
            embedded = table;
        }

        internal static void Clear() => embedded = new Dictionary<Pawn, Hediff_ControlRound>();
    }

    /// <summary>Drops the pawns of the previous game; rounds of a loaded game register again after loading.</summary>
    public sealed class GameComponent_ControlRounds : GameComponent
    {
        public GameComponent_ControlRounds(Game game) => ControlRounds.Clear();
    }

    public sealed class DamageWorker_ControlRound : DamageWorker_Blunt
    {
        public override DamageResult Apply(DamageInfo dinfo, Thing victim)
        {
            DamageResult result = base.Apply(dinfo, victim);
            // Like the X12, the probes hold in clothing and armour; only a shield keeps the dart away.
            if (victim is Pawn pawn)
                ControlRounds.TryEmbed(pawn, def.GetModExtension<ControlRoundDamageExtension>()?.hediff, result.LastHitPart, dinfo);
            return result;
        }
    }

    // One property decides the draft button, weapon and ability commands, right-click orders and group moves,
    // the same way a mental state takes them away.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.IsColonistPlayerControlled), MethodType.Getter)]
    public static class Patch_ControlRound_NotPlayerControlled
    {
        public static void Postfix(Pawn __instance, ref bool __result)
        {
            if (__result && ControlRounds.IsControlled(__instance)) __result = false;
        }
    }

    // Commands that do not ask that property still end here.
    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob))]
    public static class Patch_ControlRound_RefuseOrders
    {
        public static bool Prefix(Pawn ___pawn, ref bool __result)
        {
            if (!ControlRounds.IsControlled(___pawn) || !___pawn.IsColonist) return true;
            __result = false;
            return false;
        }
    }
}
