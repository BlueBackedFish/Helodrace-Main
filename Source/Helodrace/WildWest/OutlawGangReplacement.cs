using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace
{
    // Tuning for the Wild West outlaw gang that ambushes player caravans in its
    // own incident (HD_OutlawCaravanAmbush).
    public sealed class HelodOutlawGangDef : Def
    {
        public IntRange countRange = new IntRange(4, 5);
        // The gang is a fixed 4-5 pawns, so it only ambushes in this threat range.
        public FloatRange pointsRange = new FloatRange(200f, 1200f);
        // The gang belongs to this existing faction whatever its relation to the player.
        public FactionDef gangFaction;
        public PawnKindDef leaderKind;
        public List<PawnKindDef> memberKinds = new List<PawnKindDef>();

        public static HelodOutlawGangDef Settings =>
            DefDatabase<HelodOutlawGangDef>.GetNamedSilentFail("HD_OutlawGang");

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (gangFaction == null) yield return "gangFaction is null";
            if (leaderKind == null) yield return "leaderKind is null";
            if (memberKinds.NullOrEmpty()) yield return "memberKinds is empty";
            if (countRange.min < 1) yield return "countRange must be at least 1";
        }
    }

    public static class OutlawGangReplacement
    {
        public static Faction GangFaction()
        {
            FactionDef def = HelodOutlawGangDef.Settings?.gangFaction;
            Faction faction = def == null ? null : Find.FactionManager.FirstFactionOfDef(def);
            return faction == null || faction.defeated || faction.IsPlayer ? null : faction;
        }

        public static bool CanAmbush(float points)
        {
            HelodOutlawGangDef settings = HelodOutlawGangDef.Settings;
            return settings != null && settings.leaderKind != null && !settings.memberKinds.NullOrEmpty()
                && settings.pointsRange.Includes(points) && GangFaction() != null;
        }

        public static List<Pawn> Generate(Faction faction, PlanetTile tile)
        {
            HelodOutlawGangDef settings = HelodOutlawGangDef.Settings;
            int count = settings.countRange.RandomInRange;
            var gang = new List<Pawn>(count);
            for (int i = 0; i < count; i++)
            {
                PawnKindDef kind = i == 0 ? settings.leaderKind : settings.memberKinds.RandomElement();
                var request = new PawnGenerationRequest(kind, faction, PawnGenerationContext.NonPlayer,
                    tile: tile, forceGenerateNewPawn: true, mustBeCapableOfViolence: true);
                try { gang.Add(PawnGenerator.GeneratePawn(request)); }
                catch (Exception e) { Log.Error("[Helodrace] Outlaw gang pawn generation failed: " + e); }
            }
            return gang;
        }

        // Generated but never spawned, the same disposal native ambushes use.
        public static void Discard(IEnumerable<Pawn> pawns)
        {
            foreach (Pawn pawn in pawns)
                if (pawn != null && !pawn.Spawned && !pawn.Destroyed)
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
        }

        public static bool IsOutlaw(Pawn pawn)
        {
            HelodOutlawGangDef settings = HelodOutlawGangDef.Settings;
            return pawn?.kindDef != null && settings != null
                && (pawn.kindDef == settings.leaderKind || settings.memberKinds.Contains(pawn.kindDef));
        }

        public static bool IsFleeing(Pawn pawn)
        {
            if (pawn.MentalStateDef == MentalStateDefOf.PanicFlee) return true;
            LordToil toil = pawn.GetLord()?.CurLordToil;
            return toil is LordToil_PanicFlee || toil is LordToil_ExitMap;
        }

        // A gang member fighting the player: hostile to the player on its own,
        // while its faction relation, name colour and goodwill stay untouched.
        public static bool IsFightingOutlaw(Pawn pawn)
            => IsOutlaw(pawn) && pawn.Faction != null && !pawn.Faction.IsPlayer
                && !pawn.IsPrisoner && !pawn.IsSlave && !IsFleeing(pawn);

        public static bool IsFightingOutlaw(Thing thing) => thing is Pawn pawn && IsFightingOutlaw(pawn);

        // Set while a gang member's death or capture is being processed.
        [ThreadStatic] internal static Faction suppressedGoodwill;
    }

    // A caravan ambush of its own, beside the native bandit ambush.
    public class IncidentWorker_OutlawCaravanAmbush : IncidentWorker_Ambush
    {
        protected override bool CanFireNowSub(IncidentParms parms)
            => base.CanFireNowSub(parms) && OutlawGangReplacement.CanAmbush(parms.points);

        protected override List<Pawn> GeneratePawns(IncidentParms parms)
        {
            Faction faction = OutlawGangReplacement.GangFaction();
            if (faction == null || parms.target == null) return new List<Pawn>();
            // The ambush builds its lord and letter from parms.faction.
            parms.faction = faction;
            return OutlawGangReplacement.Generate(faction, parms.target.Tile);
        }

        protected override LordJob CreateLordJob(List<Pawn> generatedPawns, IncidentParms parms)
            => new LordJob_AssaultColony(parms.faction);

        protected override string GetLetterText(Pawn anyPawn, IncidentParms parms)
        {
            string target = parms.target is Caravan caravan ? caravan.Name : "yourCaravan".TranslateSimple();
            return def.letterText.Formatted(target, parms.faction.NameColored).Resolve().CapitalizeFirst();
        }
    }

    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Thing) })]
    public static class Patch_OutlawGang_ThingHostility
    {
        public static bool Prefix([HarmonyArgument(0)] Thing a, [HarmonyArgument(1)] Thing b, ref bool __result)
        {
            if (!(OutlawGangReplacement.IsFightingOutlaw(a) && b?.Faction == Faction.OfPlayer)
                && !(OutlawGangReplacement.IsFightingOutlaw(b) && a?.Faction == Faction.OfPlayer)) return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(GenHostility), nameof(GenHostility.HostileTo), new[] { typeof(Thing), typeof(Faction) })]
    public static class Patch_OutlawGang_FactionHostility
    {
        public static bool Prefix([HarmonyArgument(0)] Thing t, [HarmonyArgument(1)] Faction fac, ref bool __result)
        {
            if (!OutlawGangReplacement.IsFightingOutlaw(t) || fac == null || fac != Faction.OfPlayer) return true;
            __result = true;
            return false;
        }
    }

    // Targets are cached per searcher faction, so a gang from a non-hostile
    // faction would not see the player's pawns without this.
    [HarmonyPatch(typeof(AttackTargetsCache), nameof(AttackTargetsCache.GetPotentialTargetsFor))]
    public static class Patch_OutlawGang_Targets
    {
        public static void Postfix(IAttackTargetSearcher th, HashSet<IAttackTarget> ___allTargets, List<IAttackTarget> __result)
        {
            Thing searcher = th?.Thing;
            if (!OutlawGangReplacement.IsFightingOutlaw(searcher) || searcher.Faction.HostileTo(Faction.OfPlayer)) return;
            foreach (IAttackTarget target in ___allTargets)
            {
                Thing thing = target.Thing;
                if (thing != null && thing.Faction == Faction.OfPlayer && !__result.Contains(target)
                    && searcher.HostileTo(thing)) __result.Add(target);
            }
        }
    }

    // Shooting a gang member that is still fighting costs no goodwill.
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberTookDamage))]
    public static class Patch_OutlawGang_Damage
    {
        public static bool Prefix(Faction __instance, [HarmonyArgument(0)] Pawn member, [HarmonyArgument(1)] DamageInfo dinfo)
            => !(member?.Faction == __instance && dinfo.Instigator?.Faction == Faction.OfPlayer
                && OutlawGangReplacement.IsFightingOutlaw(member));
    }

    // The fleeing state is read before the death clears the lord and mental state.
    [HarmonyPatch(typeof(Pawn), nameof(Pawn.Kill))]
    public static class Patch_OutlawGang_Death
    {
        public static void Prefix(Pawn __instance, out Faction __state)
        {
            __state = OutlawGangReplacement.suppressedGoodwill;
            if (!__instance.Dead && OutlawGangReplacement.IsFightingOutlaw(__instance))
                OutlawGangReplacement.suppressedGoodwill = __instance.Faction;
        }

        public static void Finalizer(Faction __state) => OutlawGangReplacement.suppressedGoodwill = __state;
    }

    // Capturing a downed gang member costs no goodwill either.
    [HarmonyPatch(typeof(Faction), nameof(Faction.Notify_MemberCaptured))]
    public static class Patch_OutlawGang_Capture
    {
        public static void Prefix(Faction __instance, [HarmonyArgument(0)] Pawn member, out Faction __state)
        {
            __state = OutlawGangReplacement.suppressedGoodwill;
            if (member?.Faction == __instance && OutlawGangReplacement.IsOutlaw(member) && !OutlawGangReplacement.IsFleeing(member))
                OutlawGangReplacement.suppressedGoodwill = __instance;
        }

        public static void Finalizer(Faction __state) => OutlawGangReplacement.suppressedGoodwill = __state;
    }

    [HarmonyPatch(typeof(Faction), nameof(Faction.TryAffectGoodwillWith))]
    public static class Patch_OutlawGang_Goodwill
    {
        [HarmonyPriority(Priority.First)]
        public static bool Prefix(Faction __instance, Faction other, int goodwillChange, ref bool __result)
        {
            Faction gang = OutlawGangReplacement.suppressedGoodwill;
            if (gang == null || goodwillChange >= 0 || other == null
                || !(__instance == gang && other.IsPlayer || __instance.IsPlayer && other == gang)) return true;
            __result = false;
            return false;
        }
    }

    // A gang member that leaves alive becomes an ordinary member of its faction,
    // so the world pawn is never reused as a hostile outlaw.
    [HarmonyPatch(typeof(WorldPawns), nameof(WorldPawns.PassToWorld))]
    public static class Patch_OutlawGang_LeaveMap
    {
        public static void Postfix(Pawn pawn)
        {
            if (pawn == null || pawn.Dead || pawn.Discarded || pawn.Faction == null || pawn.Faction.IsPlayer
                || !OutlawGangReplacement.IsOutlaw(pawn)) return;
            PawnKindDef basic = pawn.Faction.def.basicMemberKind;
            if (basic != null) pawn.ChangeKind(basic);
        }
    }
}
