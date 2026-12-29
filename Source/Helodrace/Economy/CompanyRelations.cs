using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace.Economy
{
    public sealed class GameComponent_CompanyRelations : GameComponent
    {
        private bool initialized;
        private HashSet<TelegraphCompany> unlocked = new HashSet<TelegraphCompany>();
        private List<TelegraphCompany> savedUnlocked;

        private Dictionary<TelegraphCompany, float> baseTrustValues = new Dictionary<TelegraphCompany, float>();
        private List<TelegraphCompany> savedBaseTrustKeys;
        private List<float> savedBaseTrustValues;

        private Dictionary<TelegraphCompany, float> activityTrustValues = new Dictionary<TelegraphCompany, float>();
        private List<TelegraphCompany> savedActivityTrustKeys;
        private List<float> savedActivityTrustValues;

        private int nextDecayTick = -1;

        public GameComponent_CompanyRelations(Game game) { }

        public static GameComponent_CompanyRelations Current
            => Verse.Current.Game?.GetComponent<GameComponent_CompanyRelations>();

        public override void StartedNewGame()
        {
            base.StartedNewGame();
            InitializeDefaults(isNewGame: true);
            if (Find.TickManager != null)
            {
                nextDecayTick = Find.TickManager.TicksGame + CompanyTrustRules.DecayIntervalTicks;
            }
        }

        public override void LoadedGame()
        {
            base.LoadedGame();
            InitializeDefaults(isNewGame: false);
            SyncVesenicaIfIntranetOpen();
        }

        public override void GameComponentTick()
        {
            if (Find.TickManager == null)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (nextDecayTick < 0)
            {
                nextDecayTick = now + CompanyTrustRules.DecayIntervalTicks;
                return;
            }

            if (now < nextDecayTick)
            {
                return;
            }

            int intervals = 1 + (now - nextDecayTick) / CompanyTrustRules.DecayIntervalTicks;
            nextDecayTick += intervals * CompanyTrustRules.DecayIntervalTicks;
            float daysElapsed = intervals * (CompanyTrustRules.DecayIntervalTicks / (float)GenDate.TicksPerDay);
            DecayAllActivityTrust(daysElapsed);
        }

        private void EnsureInitialized()
        {
            if (!initialized)
            {
                InitializeDefaults(isNewGame: false);
            }
        }

        private void InitializeDefaults(bool isNewGame)
        {
            if (initialized)
            {
                SyncVesenicaIfIntranetOpen();
                return;
            }

            initialized = true;
            bool restrictedStart = isNewGame
                && Find.Scenario?.AllParts?.OfType<Helodrace.Questlines.ScenPart_FrontierSettlementProgram>().Any() == true;

            if (!restrictedStart)
            {
                for (int i = 0; i < TelegraphCompanies.LowCompanies.Count; i++)
                {
                    unlocked.Add(TelegraphCompanies.LowCompanies[i]);
                }
            }

            SyncVesenicaIfIntranetOpen();
        }

        private void SyncVesenicaIfIntranetOpen()
        {
            if (GameComponent_HighContact.Instance?.IntranetAccess == true)
            {
                for (int i = 0; i < TelegraphCompanies.VesenicaCompanies.Count; i++)
                {
                    unlocked.Add(TelegraphCompanies.VesenicaCompanies[i]);
                }
            }
        }

        // ---- Unlock API ---------------------------------------------------------------------------------------

        public bool IsUnlocked(TelegraphCompany company)
        {
            EnsureInitialized();
            return unlocked.Contains(company);
        }

        public bool Unlock(TelegraphCompany company, bool notify = true)
        {
            EnsureInitialized();
            if (!unlocked.Add(company))
            {
                return false;
            }

            if (notify)
            {
                Messages.Message("HD_Company_Unlocked".Translate(TelegraphCompanies.Name(company)), MessageTypeDefOf.PositiveEvent);
            }

            return true;
        }

        public void UnlockAll(IEnumerable<TelegraphCompany> companies, bool notify = false)
        {
            EnsureInitialized();
            if (companies == null)
            {
                return;
            }

            foreach (TelegraphCompany company in companies)
            {
                Unlock(company, notify);
            }
        }

        public bool Lock(TelegraphCompany company)
        {
            EnsureInitialized();
            return unlocked.Remove(company);
        }

        public List<TelegraphCompany> FilterUnlocked(IReadOnlyList<TelegraphCompany> candidates)
        {
            EnsureInitialized();
            List<TelegraphCompany> result = new List<TelegraphCompany>();
            if (candidates == null)
            {
                return result;
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                if (unlocked.Contains(candidates[i]))
                {
                    result.Add(candidates[i]);
                }
            }

            return result;
        }

        // ---- Split Trust API (Base from quests + decaying Activity delta from P&L) ----------------------------

        public float GetBaseTrust(TelegraphCompany company)
            => baseTrustValues != null && baseTrustValues.TryGetValue(company, out float value) ? value : 0f;

        public float GetActivityTrust(TelegraphCompany company)
            => activityTrustValues != null && activityTrustValues.TryGetValue(company, out float value) ? value : 0f;

        public float GetTrust(TelegraphCompany company)
            => CompanyTrustRules.EffectiveTrust(GetBaseTrust(company), GetActivityTrust(company));

        public CompanyTrustTier GetTier(TelegraphCompany company)
            => CompanyTrustRules.TierFor(GetTrust(company));

        public static string TierLabel(CompanyTrustTier tier)
            => CompanyTrustRules.TierKey(tier).Translate().ToString();

        public bool SetBaseTrust(TelegraphCompany company, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return false;
            }

            baseTrustValues ??= new Dictionary<TelegraphCompany, float>();
            float clamped = CompanyTrustRules.ClampBase(value);
            if (clamped == 0f)
            {
                baseTrustValues.Remove(company);
            }
            else
            {
                baseTrustValues[company] = clamped;
            }

            return true;
        }

        public float AdjustBaseTrust(TelegraphCompany company, float delta, bool notify = true)
        {
            float prevTotal = GetTrust(company);
            CompanyTrustTier oldTier = CompanyTrustRules.TierFor(prevTotal);
            float prevBase = GetBaseTrust(company);
            float afterBase = CompanyTrustRules.AddBase(prevBase, delta);
            SetBaseTrust(company, afterBase);

            float applied = (float)Math.Round(afterBase - prevBase, 2, MidpointRounding.AwayFromZero);
            float afterTotal = GetTrust(company);
            if (notify && Math.Abs(applied) >= 0.01f)
            {
                string sign = applied > 0f ? "+" + applied.ToString("0.##") : applied.ToString("0.##");
                Messages.Message(
                    "HD_Company_BaseTrustChanged".Translate(
                        TelegraphCompanies.Name(company),
                        sign,
                        afterBase.ToString("0.##"),
                        afterTotal.ToString("0.##")),
                    applied > 0f ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NegativeEvent,
                    false);
            }

            CheckTierUp(company, oldTier, afterTotal);
            return applied;
        }

        public bool SetActivityTrust(TelegraphCompany company, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return false;
            }

            activityTrustValues ??= new Dictionary<TelegraphCompany, float>();
            float clamped = CompanyTrustRules.ClampActivity(value);
            if (clamped == 0f)
            {
                activityTrustValues.Remove(company);
            }
            else
            {
                activityTrustValues[company] = clamped;
            }

            return true;
        }

        public float AdjustActivityTrust(TelegraphCompany company, float delta, bool notify = false)
        {
            float prevTotal = GetTrust(company);
            CompanyTrustTier oldTier = CompanyTrustRules.TierFor(prevTotal);
            float prevActivity = GetActivityTrust(company);
            float afterActivity = CompanyTrustRules.AddActivity(prevActivity, delta);
            SetActivityTrust(company, afterActivity);

            float applied = (float)Math.Round(afterActivity - prevActivity, 2, MidpointRounding.AwayFromZero);
            float afterTotal = GetTrust(company);
            if (notify && Math.Abs(applied) >= 0.01f)
            {
                string sign = applied > 0f ? "+" + applied.ToString("0.##") : applied.ToString("0.##");
                string deltaText = afterActivity > 0f ? "+" + afterActivity.ToString("0.##") : afterActivity.ToString("0.##");
                Messages.Message(
                    "HD_Company_ActivityTrustChanged".Translate(
                        TelegraphCompanies.Name(company),
                        sign,
                        deltaText,
                        afterTotal.ToString("0.##")),
                    applied > 0f ? MessageTypeDefOf.PositiveEvent : MessageTypeDefOf.NegativeEvent,
                    false);
            }

            CheckTierUp(company, oldTier, afterTotal);
            return applied;
        }

        public float RecordPaymentTrust(TelegraphCompany company, int sthalerPaid)
        {
            float applied = AdjustActivityTrust(company, CompanyTrustRules.FromSthalerPayment(sthalerPaid));
            Questlines.QuestPart_CompanyErrand.Notify(company, Questlines.CompanyErrandKind.Pay, sthalerPaid);
            return applied;
        }

        public float RecordTradeTrust(TelegraphCompany company, float silverValue)
        {
            float applied = AdjustActivityTrust(company, CompanyTrustRules.FromTradeSilver(silverValue));
            Questlines.QuestPart_CompanyErrand.Notify(company, Questlines.CompanyErrandKind.Trade, silverValue);
            return applied;
        }

        public void DecayAllActivityTrust(float daysElapsed)
        {
            if (activityTrustValues == null || activityTrustValues.Count == 0 || daysElapsed <= 0f)
            {
                return;
            }

            List<TelegraphCompany> keys = activityTrustValues.Keys.ToList();
            for (int i = 0; i < keys.Count; i++)
            {
                TelegraphCompany company = keys[i];
                float next = CompanyTrustRules.DecayActivity(activityTrustValues[company], daysElapsed);
                if (next == 0f)
                {
                    activityTrustValues.Remove(company);
                }
                else
                {
                    activityTrustValues[company] = next;
                }
            }
        }

        private static void CheckTierUp(TelegraphCompany company, CompanyTrustTier oldTier, float afterTotal)
        {
            CompanyTrustTier newTier = CompanyTrustRules.TierFor(afterTotal);
            if (newTier > oldTier)
            {
                Messages.Message(
                    "HD_Company_TrustTierUp".Translate(TelegraphCompanies.Name(company), TierLabel(newTier)),
                    MessageTypeDefOf.PositiveEvent);
            }
        }

        // ---- Persistence --------------------------------------------------------------------------------------

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref initialized, "companyRelInitialized", false);
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                savedUnlocked = unlocked.ToList();
            }

            Scribe_Collections.Look(ref savedUnlocked, "companyRelUnlocked", LookMode.Value);
            Scribe_Collections.Look(ref baseTrustValues, "companyRelBaseTrust", LookMode.Value, LookMode.Value,
                ref savedBaseTrustKeys, ref savedBaseTrustValues);
            Scribe_Collections.Look(ref activityTrustValues, "companyRelActivityTrust", LookMode.Value, LookMode.Value,
                ref savedActivityTrustKeys, ref savedActivityTrustValues);
            Scribe_Values.Look(ref nextDecayTick, "companyRelNextDecayTick", -1);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                unlocked = new HashSet<TelegraphCompany>(savedUnlocked ?? Enumerable.Empty<TelegraphCompany>());
                baseTrustValues ??= new Dictionary<TelegraphCompany, float>();
                activityTrustValues ??= new Dictionary<TelegraphCompany, float>();
            }
        }

        // ---- Debug Actions ------------------------------------------------------------------------------------

        [DebugAction("Helodrace/Company Relations", "Unlock company...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugUnlockCompany()
        {
            GameComponent_CompanyRelations rel = Current;
            if (rel == null) return;
            List<DebugMenuOption> options = TelegraphCompanies.All
                .Where(c => !rel.IsUnlocked(c))
                .Select(c => new DebugMenuOption(TelegraphCompanies.Name(c), DebugMenuOptionMode.Action, () => rel.Unlock(c)))
                .ToList();
            if (options.Count == 0)
            {
                return;
            }

            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options));
        }

        [DebugAction("Helodrace/Company Relations", "Unlock all LOW companies", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugUnlockAllLow()
        {
            Current?.UnlockAll(TelegraphCompanies.LowCompanies, notify: true);
        }

        [DebugAction("Helodrace/Company Relations", "Lock company...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugLockCompany()
        {
            GameComponent_CompanyRelations rel = Current;
            if (rel == null) return;
            List<DebugMenuOption> options = TelegraphCompanies.All
                .Where(c => rel.IsUnlocked(c))
                .Select(c => new DebugMenuOption(TelegraphCompanies.Name(c), DebugMenuOptionMode.Action, () => rel.Lock(c)))
                .ToList();
            if (options.Count == 0) return;
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options));
        }

        [DebugAction("Helodrace/Company Relations", "Add +20 base trust (quest) to company...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugAddBaseTrust()
        {
            GameComponent_CompanyRelations rel = Current;
            if (rel == null) return;
            List<DebugMenuOption> options = TelegraphCompanies.All
                .Select(c => new DebugMenuOption(
                    $"{TelegraphCompanies.Name(c)} (base {rel.GetBaseTrust(c):0.##} / total {rel.GetTrust(c):0.##})",
                    DebugMenuOptionMode.Action,
                    () => rel.AdjustBaseTrust(c, 20f, notify: true)))
                .ToList();
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options));
        }

        [DebugAction("Helodrace/Company Relations", "Add +20 activity trust (P&L) to company...", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugAddActivityTrust()
        {
            GameComponent_CompanyRelations rel = Current;
            if (rel == null) return;
            List<DebugMenuOption> options = TelegraphCompanies.All
                .Select(c => new DebugMenuOption(
                    $"{TelegraphCompanies.Name(c)} (delta {rel.GetActivityTrust(c):+0.##;-0.##;0} / total {rel.GetTrust(c):0.##})",
                    DebugMenuOptionMode.Action,
                    () => rel.AdjustActivityTrust(c, 20f, notify: true)))
                .ToList();
            Find.WindowStack.Add(new Dialog_DebugOptionListLister(options));
        }

        [DebugAction("Helodrace/Company Relations", "Decay activity trust by 5 days", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugDecayActivityTrust()
        {
            Current?.DecayAllActivityTrust(5f);
            DebugLogStates();
        }

        [DebugAction("Helodrace/Company Relations", "Log company unlock & trust states", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        public static void DebugLogStates()
        {
            GameComponent_CompanyRelations rel = Current;
            if (rel == null) return;
            string lines = string.Join("\n", TelegraphCompanies.All.Select(c =>
                $"- {c}: unlocked={rel.IsUnlocked(c)} total={rel.GetTrust(c):0.##} base={rel.GetBaseTrust(c):0.##} activity={rel.GetActivityTrust(c):+0.##;-0.##;0} tier={rel.GetTier(c)}"));
            Log.Message("[Helodrace] Company Relations:\n" + lines);
        }
    }

    [HarmonyPatch(typeof(TradeDeal), nameof(TradeDeal.TryExecute))]
    public static class Patch_CompanyTradeTrust
    {
        public readonly record struct Pending(TelegraphCompany Company, float Value, bool IsGift, bool Valid);

        [HarmonyPrefix]
        public static void Prefix(TradeDeal __instance, out Pending __state)
        {
            __state = default;
            if (TradeSession.trader is not Pawn merchant)
            {
                return;
            }

            if (!TelegraphCompanies.TryCompanyForTraderKind(merchant.TraderKind?.defName, out TelegraphCompany company))
            {
                return;
            }

            bool gift = TradeSession.giftMode;
            float value = 0f;
            foreach (Tradeable item in __instance.AllTradeables)
            {
                if (item.ThingDef == null) continue;
                if (gift)
                {
                    if (item.ActionToDo == TradeAction.PlayerSells)
                    {
                        value += Math.Abs(item.CountToTransfer) * item.GetPriceFor(TradeAction.PlayerSells);
                    }
                }
                else if (item.ThingDef != ThingDefOf.Silver && item.ThingDef.defName != "HD_Money" && item.ActionToDo != TradeAction.None)
                {
                    value += Math.Abs(item.CountToTransfer) * item.GetPriceFor(item.ActionToDo);
                }
            }

            __state = new Pending(company, value, gift, true);
        }

        [HarmonyPostfix]
        public static void Postfix(bool __result, bool actuallyTraded, Pending __state)
        {
            if (__state.Valid && __result && (actuallyTraded || __state.IsGift) && __state.Value > 0f)
            {
                GameComponent_CompanyRelations.Current?.RecordTradeTrust(__state.Company, __state.Value);
            }
        }
    }
}
