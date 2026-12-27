using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Foundation.Qrf
{
    /// <summary>An urgent request from Vanguard of the HIGH faction: send a team to a detachment under attack
    /// (Docs/QrfQuest.md).</summary>
    public sealed class QuestNode_Root_Qrf : QuestNode
    {
        /// <summary>Slate flag of the debug action: skips the contact condition.</summary>
        public const string DebugFlag = "qrfDebug";

        public SitePartDef sitePart;
        public int maxTeam = 8;
        public int deployTicks = 7200;
        public IntRange tileDistance = new IntRange(4, 12);
        public FloatRange enemyPoints = new FloatRange(500f, 3500f);
        /// <summary>One rifleman for each of these attacker points.</summary>
        public float pointsPerDefender = 300f;
        public IntRange defenders = new IntRange(3, 6);
        /// <summary>Share of the attackers that arrives as reinforcements.</summary>
        public float reinforcementShare = 0.4f;
        public int notSentGoodwill = -10;
        public int withdrawnGoodwill = -5;

        protected override bool TestRunInt(Slate slate)
        {
            Faction high = GameComponent_HighContact.HighFaction;
            bool open = slate.Get<bool>(DebugFlag)
                || GameComponent_HighContact.Instance?.IntranetAccess == true && !FocusMap.Active && QuestPart_QrfOperation.Current == null;
            return open && sitePart != null && high?.leader != null && !high.defeated && !high.HostileTo(Faction.OfPlayer)
                && HomeMap() is { } home && Attacker(high) != null && HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, tileDistance, out _);
        }

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = HomeMap();
            Faction high = GameComponent_HighContact.HighFaction;
            Faction attacker = Attacker(high);
            float points = Math.Clamp(slate.Get("points", 0f), enemyPoints.min, enemyPoints.max);

            slate.Set("map", home);
            slate.Set("highFaction", high);
            slate.Set("enemyFaction", attacker);
            slate.Set("company", TelegraphCompanies.Name(TelegraphCompany.VanguardExpeditionary));
            slate.Set("teamMax", maxTeam);
            slate.Set("deploySeconds", deployTicks / GenTicks.TicksPerRealSecond);
            slate.Set("notSentLoss", -notSentGoodwill);
            slate.Set("withdrawnLoss", -withdrawnGoodwill);

            string held = QuestGen.GenerateNewSignal("QrfHeld");
            string failed = QuestGen.GenerateNewSignal("QrfFailed");
            string cancelled = QuestGen.GenerateNewSignal("QrfCancelled");
            quest.AddPart(new QuestPart_QrfTeamAvailable());
            quest.AddPart(new QuestPart_InvolvedFactions { factions = { high, attacker } });
            quest.AddPart(new QuestPart_QrfOperation
            {
                inSignalEnable = slate.Get<string>("inSignal"), homeParent = home.Parent, client = high, attacker = attacker, sitePart = sitePart,
                points = points, maxTeam = maxTeam, deployTicks = deployTicks, tileDistance = tileDistance,
                defenderCount = Math.Clamp((int)MathF.Round(points / pointsPerDefender), defenders.min, defenders.max),
                reinforcementShare = reinforcementShare, notSentGoodwill = notSentGoodwill, withdrawnGoodwill = withdrawnGoodwill,
                outSignalHeld = held, outSignalFailed = failed, outSignalCancelled = cancelled
            });

            quest.GiveRewards(new RewardsGeneratorParams
            {
                rewardValue = QuestTuning.PointsToRewardMarketValueCurve.Evaluate(points), giverFaction = high, allowGoodwill = true
            }, held, asker: high.leader);
            quest.End(QuestEndOutcome.Success, inSignal: held);
            quest.End(QuestEndOutcome.Fail, inSignal: failed);
            quest.End(QuestEndOutcome.Unknown, inSignal: cancelled);
        }

        private static Map HomeMap() => QuestGen_Get.GetMap();

        /// <summary>A faction at war with both the client and the player, with rifles where there is a choice.</summary>
        private static Faction Attacker(Faction high)
        {
            List<Faction> all = Find.FactionManager.AllFactionsListForReading.Where(f => !f.IsPlayer && f != high && !f.defeated && !f.temporary
                && !f.Hidden && f.def.humanlikeFaction && f.HostileTo(Faction.OfPlayer) && f.HostileTo(high)
                && PawnGroupMakerUtility.CanGenerateAnyNormalGroup(f, Math.Max(500f, f.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat)))).ToList();
            List<Faction> armed = all.Where(f => f.def.techLevel >= TechLevel.Industrial).ToList();
            return (armed.Count > 0 ? armed : all).RandomElementWithFallback();
        }
    }

    /// <summary>The request can be accepted only while someone at home could board.</summary>
    public sealed class QuestPart_QrfTeamAvailable : QuestPart_RequirementsToAccept
    {
        public override AcceptanceReport CanAccept() =>
            Find.Maps.Any(m => m.IsPlayerHome && QrfTeam.Candidates(m).Any()) ? true : new AcceptanceReport("HD_Qrf_NoTeam".Translate());
    }
}
