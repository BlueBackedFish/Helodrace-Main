using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    public sealed class HelodRefugeeReplacement
    {
        public PawnKindDef from;
        public PawnKindDef to;
    }

    public sealed class HelodRefugeeSettingsDef : Def
    {
        public List<FactionDef> helodPlayerFactions = new List<FactionDef>();
        public float helodColonistShare = 0.5f;
        public float helodPlayerReplaceChance = 0.7f;
        public float otherPlayerReplaceChance = 0.1f;
        public List<HelodRefugeeReplacement> replacements = new List<HelodRefugeeReplacement>();

        public HediffDef troublemakerHediff;
        public float troublemakerGroupChance = 0.12f;
        public float secondTroublemakerChance = 0.25f;
        public int secondTroublemakerMinGroup = 3;
        public FloatRange firstMisdeedDelayDays = new FloatRange(1.5f, 3f);
        public FloatRange misdeedIntervalDays = new FloatRange(5f, 9f);
        public float retryDelayDays = 0.5f;
        public float theftWeight = 0.45f;
        public float arsonWeight = 0.2f;
        public float sabotageWeight = 0.35f;
        public FloatRange stealValueRange = new FloatRange(40f, 1200f);
        public float arsonFireSize = 0.3f;
        public float sabotageDamageFraction = 0.3f;
        public float baseDiscoveryChance = 0.3f;
        public float discoveryChancePerWitness = 0.25f;
        public float witnessRadius = 12f;

        private static HelodRefugeeSettingsDef cached;
        public static HelodRefugeeSettingsDef Settings =>
            cached ?? (cached = DefDatabase<HelodRefugeeSettingsDef>.GetNamedSilentFail("HD_RefugeeSettings"));

        public PawnKindDef ReplacementFor(PawnKindDef kind)
        {
            if (kind == null) return null;
            for (int i = 0; i < replacements.Count; i++)
                if (replacements[i].from == kind) return replacements[i].to;
            return null;
        }
    }

    // One roll per refugee group. Quest-generated groups share the roll of their
    // quest so a lodger party is either all Helod or all vanilla; pawns generated
    // outside quest generation roll alone.
    internal static class HelodRefugeeGroups
    {
        private sealed class GroupRoll
        {
            public bool helod;
            public int troublemakersLeft;
        }

        private static Quest rolledQuest;
        private static GroupRoll questRoll;

        internal static bool PlayerIsHelod(HelodRefugeeSettingsDef settings)
        {
            Faction player = Faction.OfPlayerSilentFail;
            if (player != null && settings.helodPlayerFactions.Contains(player.def)) return true;
            List<Pawn> colonists = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive_FreeColonists;
            if (colonists.Count == 0) return false;
            int helod = 0;
            for (int i = 0; i < colonists.Count; i++)
                if (HelodRace.IsHelod(colonists[i])) helod++;
            return helod >= colonists.Count * settings.helodColonistShare;
        }

        private static GroupRoll NewRoll(HelodRefugeeSettingsDef settings)
        {
            float chance = PlayerIsHelod(settings)
                ? settings.helodPlayerReplaceChance
                : settings.otherPlayerReplaceChance;
            int troublemakers = 0;
            if (Rand.Chance(settings.troublemakerGroupChance))
                troublemakers = Rand.Chance(settings.secondTroublemakerChance) ? 2 : 1;
            return new GroupRoll { helod = Rand.Chance(chance), troublemakersLeft = troublemakers };
        }

        private static GroupRoll Current(HelodRefugeeSettingsDef settings)
        {
            Quest quest = QuestGen.quest;
            if (quest == null) return NewRoll(settings);
            if (rolledQuest != quest)
            {
                rolledQuest = quest;
                questRoll = NewRoll(settings);
            }
            return questRoll;
        }

        // Returns whether this request is a refugee and swaps its kind when the group rolled Helod.
        internal static bool Apply(ref PawnGenerationRequest request, out bool troublemaker)
        {
            troublemaker = false;
            HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
            PawnKindDef replacement = settings?.ReplacementFor(request.KindDef);
            if (replacement == null) return false;
            GroupRoll roll = Current(settings);
            if (roll.helod)
            {
                request.PawnKindDefGetter = null;
                request.KindDef = replacement;
                request.ForcedXenotype = null;
            }
            troublemaker = roll.troublemakersLeft > 0;
            return true;
        }

        internal static void MarkTroublemaker(Pawn pawn)
        {
            HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
            if (settings?.troublemakerHediff == null || pawn == null || !pawn.RaceProps.Humanlike
                || !pawn.DevelopmentalStage.Adult()) return;
            GroupRoll roll = QuestGen.quest != null && rolledQuest == QuestGen.quest ? questRoll : null;
            if (roll != null)
            {
                if (roll.troublemakersLeft <= 0) return;
                roll.troublemakersLeft--;
            }
            if (pawn.health.hediffSet.HasHediff(settings.troublemakerHediff)) return;
            pawn.health.AddHediff(settings.troublemakerHediff);
        }
    }

    // Runs before Patch_HelodPawnRequest so a swapped Helod kind gets its lineage there.
    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn),
        new[] { typeof(PawnGenerationRequest) })]
    public static class Patch_HelodRefugeeRequest
    {
        [HarmonyPriority(Priority.VeryHigh)]
        public static void Prefix(ref PawnGenerationRequest request, out bool __state)
        {
            __state = false;
            if (HelodRefugeeGroups.Apply(ref request, out bool troublemaker)) __state = troublemaker;
        }

        public static void Postfix(Pawn __result, bool __state)
        {
            if (__state) HelodRefugeeGroups.MarkTroublemaker(__result);
        }
    }
}
