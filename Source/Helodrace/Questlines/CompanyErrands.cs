using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helodrace.Economy;
using RimWorld;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Questlines
{
    public enum CompanyErrandKind
    {
        /// <summary>Buying and selling with the company's caravans, in silver.</summary>
        Trade,
        /// <summary>Selling the listed goods to the company's caravans, at market value in silver.</summary>
        Sell,
        /// <summary>Paying for the company's services or orders, in Sthaler.</summary>
        Pay
    }

    /// <summary>The first piece of business with a company, given by the person the Straw Boss introduces there.</summary>
    public sealed class QuestNode_Root_CompanyErrand : QuestNode
    {
        public TelegraphCompany company;
        public CompanyErrandKind kind;
        public List<ThingDef> goods = new List<ThingDef>();
        /// <summary>For <see cref="CompanyErrandKind.Sell"/>: any ranged weapon counts.</summary>
        public bool rangedWeapons;
        public int amount = 1;
        public int rewardSilver;
        public float rewardTrust = 10f;
        [MustTranslate] public string objective;

        protected override bool TestRunInt(Slate slate) => Find.AnyPlayerHomeMap != null;

        protected override void RunInt() => QuestGen.quest.AddPart(new QuestPart_CompanyErrand
        {
            company = company, kind = kind, goods = goods.ToList(), rangedWeapons = rangedWeapons, amount = amount,
            rewardSilver = rewardSilver, rewardTrust = rewardTrust, objective = objective,
        });
    }

    public sealed class QuestPart_CompanyErrand : QuestPart, IQuestBriefSource, IForceCompletable
    {
        public TelegraphCompany company;
        public CompanyErrandKind kind;
        public List<ThingDef> goods = new List<ThingDef>();
        public bool rangedWeapons;
        public int amount;
        public int rewardSilver;
        public float rewardTrust;
        public string objective;
        public float done;

        public static IEnumerable<QuestPart_CompanyErrand> Active(TelegraphCompany company) =>
            Find.QuestManager == null ? Enumerable.Empty<QuestPart_CompanyErrand>()
                : Find.QuestManager.QuestsListForReading.Where(q => q.State == QuestState.Ongoing)
                    .SelectMany(q => q.PartsListForReading.OfType<QuestPart_CompanyErrand>()).Where(p => p.company == company);

        public bool Wants(ThingDef def) => kind == CompanyErrandKind.Sell && (goods.Contains(def) || rangedWeapons && def.IsRangedWeapon);

        /// <summary>The first errand of a company names its contact in full; later ones use the alias.</summary>
        private bool IsIntroduction => Find.QuestManager.QuestsListForReading.All(q => q.id >= quest.id
            || !q.PartsListForReading.OfType<QuestPart_CompanyErrand>().Any(p => p.company == company));

        public override string DescriptionPart => Brief.Format();

        public QuestBrief Brief => new QuestBrief
        {
            Client = "HD_CompanyErrand_Client".Translate(((IsIntroduction ? "HD_Contact_" : "HD_ContactAlias_") + company).Translate(), TelegraphCompanies.Name(company)).Resolve(),
            Goals = objective + (amount > 1 ? "\n" + (kind == CompanyErrandKind.Pay ? "HD_CompanyErrand_Paid" : "HD_CompanyErrand_Traded")
                .Translate(Math.Floor(Math.Min(done, amount)).ToString("N0"), amount.ToString("N0")).Resolve() : string.Empty),
            Rewards = (rewardSilver > 0 ? "HD_QuestBrief_Silver".Translate(rewardSilver.ToString("N0")).Resolve() + "\n" : string.Empty)
                + "HD_CompanyErrand_Trust".Translate(rewardTrust.ToString("0.#")).Resolve(),
        };

        /// <summary>Records business of <paramref name="kind"/> with <paramref name="company"/>. Goods bought back are taken off.</summary>
        public static void Notify(TelegraphCompany company, CompanyErrandKind kind, float value)
        {
            // Finishing an errand ends its quest.
            foreach (QuestPart_CompanyErrand errand in Active(company).Where(e => e.kind == kind).ToList())
            {
                errand.Add(value);
            }
        }

        public void ForceComplete() => Add(amount - done);

        public void Add(float value)
        {
            done = Math.Max(0f, done + value);
            if (done < amount)
            {
                return;
            }

            if (rewardSilver > 0)
            {
                QuestGoods.Send(Find.AnyPlayerHomeMap, Economy.ProductionContracts.ContractMoney.Make((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver), rewardSilver));
            }

            GameComponent_CompanyRelations.Current?.AdjustBaseTrust(company, rewardTrust);
            quest.End(QuestEndOutcome.Success, sendLetter: true);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref company, "company");
            Scribe_Values.Look(ref kind, "kind");
            Scribe_Collections.Look(ref goods, "goods", LookMode.Def);
            Scribe_Values.Look(ref rangedWeapons, "rangedWeapons");
            Scribe_Values.Look(ref amount, "amount");
            Scribe_Values.Look(ref rewardSilver, "rewardSilver");
            Scribe_Values.Look(ref rewardTrust, "rewardTrust");
            Scribe_Values.Look(ref objective, "objective");
            Scribe_Values.Look(ref done, "done");
        }
    }

    /// <summary>A finished sale of wanted goods to a caravan of an errand's company.</summary>
    [HarmonyPatch(typeof(TradeDeal), nameof(TradeDeal.TryExecute))]
    public static class Patch_CompanyErrand_Sale
    {
        // The deal is cleared once it is carried out, so its lines are read before.
        public static void Prefix(TradeDeal __instance, out List<(QuestPart_CompanyErrand Errand, float Value)> __state)
        {
            __state = null;
            if (TradeSession.giftMode || TradeSession.trader is not Pawn merchant
                || !TelegraphCompanies.TryCompanyForTraderKind(merchant.TraderKind?.defName, out TelegraphCompany company))
            {
                return;
            }

            __state = QuestPart_CompanyErrand.Active(company).Where(e => e.kind == CompanyErrandKind.Sell)
                .Select(e => (e, __instance.AllTradeables.Where(t => t.ThingDef != null && e.Wants(t.ThingDef)).Sum(Value))).ToList();
        }

        private static float Value(Tradeable item) => item.ActionToDo switch
        {
            TradeAction.PlayerSells => Math.Abs(item.CountToTransfer) * item.AnyThing.MarketValue,
            TradeAction.PlayerBuys => -Math.Abs(item.CountToTransfer) * item.AnyThing.MarketValue,
            _ => 0f
        };

        public static void Postfix(bool __result, bool actuallyTraded, List<(QuestPart_CompanyErrand Errand, float Value)> __state)
        {
            if (!__result || !actuallyTraded || __state == null)
            {
                return;
            }

            foreach ((QuestPart_CompanyErrand errand, float value) in __state)
            {
                if (value != 0f && errand.quest.State == QuestState.Ongoing)
                {
                    errand.Add(value);
                }
            }
        }
    }

    /// <summary>The Straw Boss only introduces people to settlements of his own program.</summary>
    public sealed class QuestlineCondition_FrontierProgram : IQuestlineCondition
    {
        public bool IsMet(out string label, out bool met)
        {
            met = GameComponent_FrontierProgram.Current?.Stage >= FrontierProgramStage.Education;
            label = "HD_Questline_Cond_FrontierProgram".Translate();
            return met;
        }
    }
}
