using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace
{
    public sealed class HelodRefugeeSettingsDef : Def
    {
        public List<FactionDef> helodPlayerFactions = new List<FactionDef>();
        public float helodColonistShare = 0.5f;
        // Base chance factor of the Helod refugee incident for a Helod or other colony.
        public float helodPlayerChanceFactor = 1f;
        public float otherPlayerChanceFactor = 0.15f;
        // Vanilla refugee quests the incident gives; the first that can run is picked at random.
        public List<QuestScriptDef> quests = new List<QuestScriptDef>();
        // Vanilla refugee kinds the incident's quest generates, swapped for helodKind.
        public List<PawnKindDef> refugeeKinds = new List<PawnKindDef>();
        public PawnKindDef helodKind;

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

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (helodKind == null) yield return "helodKind is null";
            if (quests.NullOrEmpty()) yield return "quests is empty";
        }
    }

    // The refugees of one Helod refugee incident. Their vanilla quest runs
    // unchanged; only the pawns it generates meanwhile become Helod.
    internal static class HelodRefugeeGroups
    {
        private static bool active;
        private static int troublemakersLeft;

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

        internal static void Begin(HelodRefugeeSettingsDef settings)
        {
            active = true;
            troublemakersLeft = 0;
            if (Rand.Chance(settings.troublemakerGroupChance))
                troublemakersLeft = Rand.Chance(settings.secondTroublemakerChance) ? 2 : 1;
        }

        internal static void End() => active = false;

        // Returns whether this request is one of the group's refugees and swaps its kind.
        internal static bool Apply(ref PawnGenerationRequest request)
        {
            if (!active) return false;
            HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
            if (settings?.helodKind == null || request.KindDef == null || !settings.refugeeKinds.Contains(request.KindDef))
                return false;
            request.PawnKindDefGetter = null;
            request.KindDef = settings.helodKind;
            request.ForcedXenotype = null;
            return true;
        }

        internal static void MarkTroublemaker(Pawn pawn)
        {
            HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
            if (troublemakersLeft <= 0 || settings?.troublemakerHediff == null || pawn == null
                || !pawn.RaceProps.Humanlike || !pawn.DevelopmentalStage.Adult()) return;
            if (pawn.health.hediffSet.HasHediff(settings.troublemakerHediff)) return;
            troublemakersLeft--;
            pawn.health.AddHediff(settings.troublemakerHediff);
        }
    }

    // A refugee event of its own: gives one of the vanilla refugee quests with
    // Helod refugees, more often for a Helod colony.
    public class IncidentWorker_HelodRefugees : IncidentWorker_GiveQuest
    {
        public override float BaseChanceThisGame
        {
            get
            {
                HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
                if (settings == null) return 0f;
                return base.BaseChanceThisGame * (HelodRefugeeGroups.PlayerIsHelod(settings)
                    ? settings.helodPlayerChanceFactor
                    : settings.otherPlayerChanceFactor);
            }
        }

        private static IEnumerable<QuestScriptDef> RunnableQuests(IncidentParms parms)
        {
            HelodRefugeeSettingsDef settings = HelodRefugeeSettingsDef.Settings;
            if (settings == null) return Enumerable.Empty<QuestScriptDef>();
            return settings.quests.Where(quest => quest != null && quest.CanRun(parms.points, parms.target));
        }

        protected override bool CanFireNowSub(IncidentParms parms)
            => HelodRefugeeSettingsDef.Settings?.helodKind != null && RunnableQuests(parms).Any();

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (!RunnableQuests(parms).TryRandomElement(out QuestScriptDef quest)) return false;
            HelodRefugeeGroups.Begin(HelodRefugeeSettingsDef.Settings);
            try
            {
                GiveQuest(parms, quest);
            }
            finally
            {
                HelodRefugeeGroups.End();
            }
            return true;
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
            __state = HelodRefugeeGroups.Apply(ref request);
        }

        public static void Postfix(Pawn __result, bool __state)
        {
            if (__state) HelodRefugeeGroups.MarkTroublemaker(__result);
        }
    }
}
