using System.Collections.Generic;
using System.Linq;
using LudeonTK;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace
{
    /// <summary>Where the Vesenica contact questline stands (Docs/HighFaction_Contact.md).</summary>
    public enum HighContactStage
    {
        /// <summary>Waiting for a home map to reach the trigger; checked every <see cref="GameComponent_HighContact.TriggerIntervalTicks"/>.</summary>
        Watching,
        /// <summary>The MQ-1 has flown over; waiting for one of the three introductions to become possible.</summary>
        Contacted,
        /// <summary>An intermediary has introduced the colony; Vesenica's first order is open or being placed.</summary>
        Introduced,
        Completed
    }

    /// <summary>The three ways into the questline, by who introduces the colony to Vesenica.</summary>
    public enum HighContactBranch
    {
        None,
        /// <summary>Goodwill 50 or more with the Mercantile Association (LOW).</summary>
        Mercantile,
        /// <summary>Allied with the Empire (Royalty).</summary>
        Empire,
        /// <summary>Allied with the local outlander union (OutlanderCivil).</summary>
        Union
    }

    /// <summary>
    /// HIGH faction contact. Every three in-game days it checks whether a player home map has reached the Cold War
    /// industrial level: The Tireless Factory and Better Living researched, a machining center, a radio and more than
    /// 10,000 W of rated generator capacity (switched off or not). The first time it does, an unarmed Vesenica MQ-1
    /// circles that map and the trigger is never checked again. Then, once a day, it looks for an introduction (LOW
    /// goodwill 50+, Empire ally, union ally) and offers the ones that hold in a letter; the chosen intermediary
    /// opens relations, Vesenica places a munitions order, and delivering it completes the contact.
    /// </summary>
    public sealed class GameComponent_HighContact : GameComponent
    {
        public const string HighFactionDefName = "HD_HelodCivilHighFaction";
        public const string LowFactionDefName = "HD_HelodCivilLowFaction";
        public const string UnionFactionDefName = "OutlanderCivil";
        public const string MachiningResearch = "HelodIndustrialAutomation";
        public const string ColdWarResearch = "HelodColdWarTech";
        public const string MachiningCenterDefName = "HD_MachiningCenter";
        public const string RadioDefName = "HD_Radio";
        public const string FirstOrderQuest = "HD_Quest_MunitionsContract";
        public const float RequiredGeneratorWatts = 10000f;
        public const int MercantileGoodwill = 50;
        public const int TriggerIntervalTicks = 3 * GenDate.TicksPerDay;
        public const int BranchIntervalTicks = GenDate.TicksPerDay;
        public const int NotNowDelayTicks = 5 * GenDate.TicksPerDay;
        public const int OrderRetryTicks = 15 * GenDate.TicksPerDay;
        public const int IntroductionGoodwill = 15;
        public const int CompletionGoodwill = 20;

        private HighContactStage stage = HighContactStage.Watching;
        private HighContactBranch branch = HighContactBranch.None;
        private int nextCheckTick;
        private int contactTick = -1;
        private Quest order;
        private bool orderWaitNotified;

        public GameComponent_HighContact(Game game) { }

        public static GameComponent_HighContact Instance => Current.Game?.GetComponent<GameComponent_HighContact>();
        public HighContactStage Stage => stage;
        public HighContactBranch Branch => branch;

        public static Faction HighFaction => FactionOf(HighFactionDefName);
        public static Faction LowFaction => FactionOf(LowFactionDefName);
        public static Faction EmpireFaction => ModsConfig.RoyaltyActive ? Find.FactionManager.OfEmpire : null;

        private static Faction FactionOf(string defName)
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
            return def == null ? null : Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f => f.def == def && !f.defeated);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref stage, "highContactStage", HighContactStage.Watching);
            Scribe_Values.Look(ref branch, "highContactBranch", HighContactBranch.None);
            Scribe_Values.Look(ref nextCheckTick, "highContactNextCheck");
            Scribe_Values.Look(ref contactTick, "highContactTick", -1);
            Scribe_References.Look(ref order, "highContactOrder");
            Scribe_Values.Look(ref orderWaitNotified, "highContactOrderWaitNotified");
        }

        public override void GameComponentTick()
        {
            if (stage == HighContactStage.Completed || Find.TickManager.TicksGame < nextCheckTick)
            {
                return;
            }

            switch (stage)
            {
                case HighContactStage.Watching:
                    nextCheckTick = Find.TickManager.TicksGame + TriggerIntervalTicks;
                    Map map = Find.Maps.FirstOrDefault(m => m.IsPlayerHome && TriggerMet(m));
                    if (map != null)
                    {
                        SendFlyover(map);
                    }
                    break;
                case HighContactStage.Contacted:
                    nextCheckTick = Find.TickManager.TicksGame + BranchIntervalTicks;
                    OfferIntroductions();
                    break;
                case HighContactStage.Introduced:
                    nextCheckTick = Find.TickManager.TicksGame + BranchIntervalTicks;
                    TickOrder();
                    break;
            }
        }

        // ---- Trigger -----------------------------------------------------------------------------------------

        public static bool ResearchMet() => Finished(MachiningResearch) && Finished(ColdWarResearch);

        private static bool Finished(string defName) => DefDatabase<ResearchProjectDef>.GetNamedSilentFail(defName)?.IsFinished ?? false;

        public static bool TriggerMet(Map map) =>
            ResearchMet() && HasBuilding(map, MachiningCenterDefName) && HasBuilding(map, RadioDefName)
            && RatedGeneratorWatts(map) > RequiredGeneratorWatts;

        public static bool HasBuilding(Map map, string defName)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            return def != null && map.listerBuildings.ColonistsHaveBuilding(def);
        }

        /// <summary>Rated output of every player generator on the map, on or off and whatever it makes right now, watts.</summary>
        public static float RatedGeneratorWatts(Map map)
        {
            float total = 0f;
            foreach (Building building in map.listerBuildings.allBuildingsColonist)
            {
                CompPowerPlant plant = building.GetComp<CompPowerPlant>();
                if (plant == null)
                {
                    continue;
                }

                CompMechanicalGenerator mechanical = building.GetComp<CompMechanicalGenerator>();
                float rated = mechanical != null ? mechanical.MaximumElectricalOutput : -plant.Props.PowerConsumption;
                if (rated > 0f)
                {
                    total += rated;
                }
            }

            return total;
        }

        /// <summary>Starts the questline: the MQ-1 comes over <paramref name="map"/>. The trigger is not checked again.</summary>
        public bool SendFlyover(Map map)
        {
            Faction high = HighFaction;
            if (high == null || stage != HighContactStage.Watching)
            {
                return false;
            }

            HighContactFlyover uav = HighContactFlyover.SendOver(map);
            if (uav == null)
            {
                return false;
            }

            stage = HighContactStage.Contacted;
            contactTick = Find.TickManager.TicksGame;
            nextCheckTick = contactTick + BranchIntervalTicks;
            List<string> conditions = new List<string> { "HD_HighContact_Condition_Mercantile".Translate(LowFaction?.Name ?? "?") };
            if (ModsConfig.RoyaltyActive)
            {
                conditions.Add("HD_HighContact_Condition_Empire".Translate());
            }

            conditions.Add("HD_HighContact_Condition_Union".Translate());
            Find.LetterStack.ReceiveLetter("HD_HighContact_FlyoverLabel".Translate(),
                "HD_HighContact_FlyoverText".Translate(high.Name, string.Join("\n", conditions)), LetterDefOf.NeutralEvent, uav, high);
            return true;
        }

        // ---- Introductions -----------------------------------------------------------------------------------

        public static bool BranchHolds(HighContactBranch which)
        {
            Faction player = Faction.OfPlayer;
            switch (which)
            {
                case HighContactBranch.Mercantile:
                    Faction low = LowFaction;
                    return low != null && low.PlayerGoodwill >= MercantileGoodwill;
                case HighContactBranch.Empire:
                    Faction empire = EmpireFaction;
                    return empire != null && !empire.defeated && empire.RelationKindWith(player) == FactionRelationKind.Ally;
                case HighContactBranch.Union:
                    return UnionAlly() != null;
                default:
                    return false;
            }
        }

        public static Faction UnionAlly()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(UnionFactionDefName);
            return def == null ? null : Find.FactionManager.AllFactionsListForReading.FirstOrDefault(f =>
                f.def == def && !f.defeated && f.RelationKindWith(Faction.OfPlayer) == FactionRelationKind.Ally);
        }

        public static Faction Intermediary(HighContactBranch which) => which switch
        {
            HighContactBranch.Mercantile => LowFaction,
            HighContactBranch.Empire => EmpireFaction,
            HighContactBranch.Union => UnionAlly(),
            _ => null
        };

        public static List<HighContactBranch> HoldingBranches() =>
            new[] { HighContactBranch.Mercantile, HighContactBranch.Empire, HighContactBranch.Union }.Where(BranchHolds).ToList();

        /// <summary>Sends one letter offering every introduction that holds now, unless one is still waiting.</summary>
        public void OfferIntroductions()
        {
            if (stage != HighContactStage.Contacted || HighFaction == null
                || Find.LetterStack.LettersListForReading.Any(l => l is ChoiceLetter_HighContactIntroduction))
            {
                return;
            }

            List<HighContactBranch> holding = HoldingBranches();
            if (holding.Count == 0)
            {
                return;
            }

            LetterDef def = DefDatabase<LetterDef>.GetNamed("HD_HighContactIntroductionLetter");
            ChoiceLetter_HighContactIntroduction letter = (ChoiceLetter_HighContactIntroduction)LetterMaker.MakeLetter(def);
            letter.Label = "HD_HighContact_OfferLabel".Translate(HighFaction.Name);
            letter.Text = "HD_HighContact_OfferText".Translate(HighFaction.Name);
            letter.relatedFaction = HighFaction;
            letter.branches = holding;
            Find.LetterStack.ReceiveLetter(letter);
        }

        public void PostponeIntroductions() => nextCheckTick = Find.TickManager.TicksGame + NotNowDelayTicks;

        /// <summary>The chosen intermediary introduces the colony: relations open and Vesenica's first order is placed.</summary>
        public bool Introduce(HighContactBranch which)
        {
            Faction high = HighFaction;
            Faction intermediary = Intermediary(which);
            if (stage != HighContactStage.Contacted || high == null || intermediary == null || !BranchHolds(which))
            {
                Messages.Message("HD_HighContact_OfferStale".Translate(), MessageTypeDefOf.RejectInput, false);
                return false;
            }

            branch = which;
            stage = HighContactStage.Introduced;
            // The introduction ends any open hostility: Vesenica starts from neutral at worst.
            if (high.HostileTo(Faction.OfPlayer))
            {
                high.SetRelationDirect(Faction.OfPlayer, FactionRelationKind.Neutral, canSendHostilityLetter: false);
                high.RelationWith(Faction.OfPlayer).baseGoodwill = 0;
                Faction.OfPlayer.RelationWith(high).baseGoodwill = 0;
            }

            high.TryAffectGoodwillWith(Faction.OfPlayer, IntroductionGoodwill, canSendMessage: false, canSendHostilityLetter: false);
            string key = "HD_HighContact_Introduced_" + which;
            Find.LetterStack.ReceiveLetter((key + "_Label").Translate(),
                (key + "_Text").Translate(intermediary.Name, high.Name, IntroductionGoodwill), LetterDefOf.PositiveEvent, null, high);
            nextCheckTick = Find.TickManager.TicksGame;
            orderWaitNotified = false;
            return true;
        }

        // ---- First order -------------------------------------------------------------------------------------

        private void TickOrder()
        {
            if (order != null)
            {
                switch (order.State)
                {
                    case QuestState.EndedSuccess:
                        Complete();
                        return;
                    case QuestState.EndedFailed:
                    case QuestState.EndedOfferExpired:
                    case QuestState.EndedUnknownOutcome:
                    case QuestState.EndedInvalid:
                        order = null;
                        nextCheckTick = Find.TickManager.TicksGame + OrderRetryTicks;
                        Messages.Message("HD_HighContact_OrderAgain".Translate(HighFaction?.Name ?? "?",
                            OrderRetryTicks.ToStringTicksToPeriod()), MessageTypeDefOf.NeutralEvent, false);
                        return;
                    default:
                        return;
                }
            }

            TryPlaceOrder();
        }

        /// <summary>Offers Vesenica's munitions contract as the first order, if it can be planned now.</summary>
        public bool TryPlaceOrder()
        {
            QuestScriptDef def = DefDatabase<QuestScriptDef>.GetNamedSilentFail(FirstOrderQuest);
            Map map = Find.Maps.FirstOrDefault(m => m.IsPlayerHome);
            if (def == null || map == null || HighFaction == null)
            {
                return false;
            }

            Slate slate = new Slate();
            slate.Set("points", StorytellerUtility.DefaultThreatPointsNow(map));
            if (!def.CanRun(slate, map))
            {
                if (!orderWaitNotified)
                {
                    orderWaitNotified = true;
                    Messages.Message("HD_HighContact_OrderWaiting".Translate(HighFaction.Name), MessageTypeDefOf.NeutralEvent, false);
                }

                return false;
            }

            order = QuestUtility.GenerateQuestAndMakeAvailable(def, slate);
            orderWaitNotified = false;
            Find.LetterStack.ReceiveLetter("HD_HighContact_OrderLabel".Translate(HighFaction.Name),
                "HD_HighContact_OrderText".Translate(HighFaction.Name, order.name), LetterDefOf.PositiveEvent, null, HighFaction, order);
            return true;
        }

        private void Complete()
        {
            Faction high = HighFaction;
            stage = HighContactStage.Completed;
            order = null;
            if (high == null)
            {
                return;
            }

            high.TryAffectGoodwillWith(Faction.OfPlayer, CompletionGoodwill, canSendMessage: false, canSendHostilityLetter: false);
            Find.LetterStack.ReceiveLetter("HD_HighContact_CompleteLabel".Translate(high.Name),
                "HD_HighContact_CompleteText".Translate(high.Name, CompletionGoodwill), LetterDefOf.PositiveEvent, null, high);
        }

        // ---- Debug -------------------------------------------------------------------------------------------

        public string DescribeFor(Map map) =>
            $"stage={stage} branch={branch} nextCheck={nextCheckTick - Find.TickManager.TicksGame} ticks; "
            + $"research={ResearchMet()} machiningCenter={HasBuilding(map, MachiningCenterDefName)} radio={HasBuilding(map, RadioDefName)} "
            + $"ratedWatts={RatedGeneratorWatts(map):F0} trigger={TriggerMet(map)}; "
            + $"mercantile={BranchHolds(HighContactBranch.Mercantile)} empire={BranchHolds(HighContactBranch.Empire)} union={BranchHolds(HighContactBranch.Union)}; "
            + $"order={order?.name ?? "none"} {order?.State}";

        [DebugAction("Helodrace/HIGH contact", "Log contact state", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugLog() => Log.Message("[Helodrace] HIGH contact: " + Instance.DescribeFor(Find.CurrentMap));

        [DebugAction("Helodrace/HIGH contact", "Send MQ-1 flyover now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugFlyover()
        {
            if (!Instance.SendFlyover(Find.CurrentMap))
            {
                Log.Warning("[Helodrace] HIGH contact flyover not sent: " + Instance.DescribeFor(Find.CurrentMap));
            }
        }

        [DebugAction("Helodrace/HIGH contact", "Run next check now", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugCheckNow() => Instance.nextCheckTick = 0;
    }

    /// <summary>Offers the introductions to Vesenica that hold right now; one option per branch.</summary>
    public class ChoiceLetter_HighContactIntroduction : ChoiceLetter
    {
        public List<HighContactBranch> branches = new List<HighContactBranch>();

        public override bool CanDismissWithRightClick => false;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly)
                {
                    yield return Option_Close;
                    yield break;
                }

                foreach (HighContactBranch which in branches)
                {
                    HighContactBranch chosen = which;
                    Faction intermediary = GameComponent_HighContact.Intermediary(chosen);
                    DiaOption option = new DiaOption(("HD_HighContact_OfferOption_" + chosen).Translate(intermediary?.Name ?? "?"))
                    {
                        action = () =>
                        {
                            Find.LetterStack.RemoveLetter(this);
                            GameComponent_HighContact.Instance?.Introduce(chosen);
                        },
                        resolveTree = true
                    };
                    if (!GameComponent_HighContact.BranchHolds(chosen))
                    {
                        option.Disable("HD_HighContact_OfferStale".Translate());
                    }

                    yield return option;
                }

                yield return new DiaOption("HD_HighContact_OfferNotNow".Translate())
                {
                    action = () =>
                    {
                        Find.LetterStack.RemoveLetter(this);
                        GameComponent_HighContact.Instance?.PostponeIntroductions();
                    },
                    resolveTree = true
                };
                yield return Option_Postpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref branches, "branches", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && branches == null)
            {
                branches = new List<HighContactBranch>();
            }
        }
    }
}
