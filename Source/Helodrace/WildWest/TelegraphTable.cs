using System;
using System.Collections.Generic;
using System.Text;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Waylith.Math;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;
using Color = Waylith.Math.Color;
using Verse;
using Verse.AI;
using ForwardBaseService = Helodrace.HelodForwardBaseService;
using ForwardBaseKind = Helodrace.HelodForwardBaseKind;

namespace Helodrace
{
    public class JobDriver_UseTelegraphTable : JobDriver
    {
        private const TargetIndex TableInd = TargetIndex.A;

        private Thing TelegraphTable => job.GetTarget(TableInd).Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TelegraphTable, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TableInd);
            this.FailOnBurningImmobile(TableInd);

            yield return Toils_Goto.GotoThing(TableInd, PathEndMode.InteractionCell);

            yield return new Toil
            {
                initAction = delegate
                {
                    pawn.pather.StopDead();
                    pawn.rotationTracker.FaceTarget(TelegraphTable);
                    Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
                    CompTelegraphTable comp = TelegraphTable?.TryGetComp<CompTelegraphTable>();
                    Window window = comp?.IsIntranet == true
                        ? (Window)new Dialog_VesenicaIntranet(TelegraphTable, pawn)
                        : new Dialog_TelegraphTable(TelegraphTable, pawn);
                    Find.WindowStack.Add(window);
                },
                defaultCompleteMode = ToilCompleteMode.Instant
            };
        }
    }

    public partial class Dialog_TelegraphTable : Window
    {
        private const float MaxForwardBaseDistance = 60f;
        private const float SthalerSilverValue = HelodForwardBaseServiceUtility.SthalerSilverValue;
        private static readonly ForwardBaseService[] InfantryServices = { ForwardBaseService.InfantryMortarSupport, ForwardBaseService.InfantrySniperSupport, ForwardBaseService.InfantryDeployment };
        private static readonly ForwardBaseService[] ArtilleryServices = { ForwardBaseService.Artillery105mmSupport, ForwardBaseService.Artillery155mmSupport, ForwardBaseService.W48Support, ForwardBaseService.HimarsSupport, ForwardBaseService.HimarsAtacmsSupport, ForwardBaseService.HimarsChemicalSupport };
        // Artillery systems that share no guns: a base contracts one of them.
        private static readonly ForwardBaseService[] ArtillerySystems = { ForwardBaseService.Artillery105mmSupport, ForwardBaseService.Artillery155mmSupport, ForwardBaseService.HimarsSupport };
        private static readonly ForwardBaseService[] AirForceServices = { ForwardBaseService.CloseAirSupport, ForwardBaseService.HelicopterQRF, ForwardBaseService.HelicopterMedevac };
        private static readonly ForwardBaseService[] LogisticsServices = { ForwardBaseService.LogisticsFreshFood, ForwardBaseService.LogisticsPreservedFood, ForwardBaseService.LogisticsMedicalSupplies, ForwardBaseService.LogisticsWeapons };
        private static readonly ForwardBaseService[] AllForwardBaseServices = { ForwardBaseService.InfantryMortarSupport, ForwardBaseService.InfantrySniperSupport, ForwardBaseService.InfantryDeployment, ForwardBaseService.Artillery105mmSupport, ForwardBaseService.Artillery155mmSupport, ForwardBaseService.W48Support, ForwardBaseService.HimarsSupport, ForwardBaseService.HimarsAtacmsSupport, ForwardBaseService.HimarsChemicalSupport, ForwardBaseService.LogisticsFreshFood, ForwardBaseService.LogisticsPreservedFood, ForwardBaseService.LogisticsMedicalSupplies, ForwardBaseService.LogisticsWeapons, ForwardBaseService.CloseAirSupport, ForwardBaseService.HelicopterQRF, ForwardBaseService.HelicopterMedevac };

        private readonly Thing telegraphTable;
        private readonly Pawn operatorPawn;
        private readonly TelegraphDirectoryState directory = new TelegraphDirectoryState();
        private Vector2 directoryScroll;
        private Vector2 companyPageScroll;
        private TelegraphCompany SelectedCompany
        {
            get => directory.Company ?? TelegraphCompany.NationalIndustrialCredit;
            set => directory.OpenCompany(FactionForCompany(value)?.loadID ?? -1, value);
        }
        private MilitaryActivity selectedMilitaryActivity;
        private ForwardBaseKind selectedForwardBaseKind;
        private ContractCostKind selectedContractCostKind;
        private ContractDuration selectedContractDuration = ContractDuration.Days30;
        private int selectedForwardBaseTile = -1;
        private bool includeInfantryMortarSupport;
        private bool includeInfantrySniperSupport;
        private bool includeInfantryDeployment;
        private bool includeHelicopterQRF;
        private bool includeHelicopterMedevac;
        private bool includeLogisticsFreshFood;
        private bool includeLogisticsPreservedFood;
        private bool includeLogisticsMedicalSupplies;
        private bool includeLogisticsWeapons;
        private bool includeCloseAirSupport;
        private bool includeArtillery105mmSupport;
        private bool includeArtillery155mmSupport;
        private bool includeW48Support;
        private bool includeHimarsSupport;
        private bool includeHimarsAtacmsSupport;
        private bool includeHimarsChemicalSupport;
        private readonly Dictionary<ForwardBaseService, int> ffpServiceUnitCounts = new Dictionary<ForwardBaseService, int>();
        private readonly Dictionary<ForwardBaseService, string> ffpServiceUnitBuffers = new Dictionary<ForwardBaseService, string>();
        private readonly ContractDocumentSurface forwardBaseDocumentSurface = new ContractDocumentSurface();
        private float forwardBaseServicesHeight = 250f;
        private Vector2 forwardBaseContractsScroll;

        private static readonly Vector2 TelegraphWindowSize = new Vector2(960f, 760f);
        private static readonly Vector2 ContractWindowSize = new Vector2(820f, 1080f);
        private static readonly Vector2 ContractViewerWindowSize = new Vector2(1020f, 1080f);
        private const float ContractEntranceDuration = 0.6f;
        private bool contractEntranceAnimating;
        private double contractEntranceStartedAt;
        private Vector2 contractEntranceStartPosition;
        private Vector2 contractEntranceTargetPosition;

        public override UnityEngine.Vector2 InitialSize => (selectedMilitaryActivity == MilitaryActivity.ForwardBaseContract
            ? ContractWindowSize
            : TelegraphWindowSize).ToGame();

        public Dialog_TelegraphTable(Thing telegraphTable, Pawn operatorPawn)
        {
            this.telegraphTable = telegraphTable;
            this.operatorPawn = operatorPawn;
            doCloseX = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = true;
        }

        private void StartContractEntranceAnimation()
        {
            windowRect.size = ContractWindowSize.ToGame();
            contractEntranceTargetPosition = new Vector2(
                Mathf.Max(0f, (UI.screenWidth - ContractWindowSize.X) * 0.5f),
                Mathf.Max(0f, (UI.screenHeight - ContractWindowSize.Y) * 0.5f));
            contractEntranceStartPosition = new Vector2(contractEntranceTargetPosition.X, -ContractWindowSize.Y - 24f);
            windowRect.position = contractEntranceStartPosition.ToGame();
            contractEntranceStartedAt = Waylith.Time.RealtimeSinceStartupAsDouble;
            contractEntranceAnimating = true;
        }

        private void UpdateContractEntranceAnimation()
        {
            if (!contractEntranceAnimating)
            {
                return;
            }

            float progress = (float)Math.Clamp((Waylith.Time.RealtimeSinceStartupAsDouble - contractEntranceStartedAt) / ContractEntranceDuration, 0.0, 1.0);
            float easedProgress = 1f - Mathf.Pow(1f - progress, 3f);
            windowRect.position = (SpatialMath.Interpolate2D(contractEntranceStartPosition, contractEntranceTargetPosition, easedProgress)).ToGame();
            if (progress >= 1f)
            {
                windowRect.position = contractEntranceTargetPosition.ToGame();
                contractEntranceAnimating = false;
            }
        }

        public override void DoWindowContents(UnityEngine.Rect gameRect)
        {
            Rect inRect = gameRect.ToNative();
            CompTelegraphTable comp = telegraphTable?.TryGetComp<CompTelegraphTable>();
            string failure = comp?.ConnectionFailure ?? (comp == null ? "HD_Telegraph_Status_ProviderUnavailable".Translate().ToString() : null);
            if (failure != null && selectedMilitaryActivity == MilitaryActivity.ForwardBaseContract)
            {
                directory.Clear();
                selectedMilitaryActivity = MilitaryActivity.None;
                contractEntranceAnimating = false;
                windowRect.size = TelegraphWindowSize.ToGame();
                windowRect.position = (new Vector2(Mathf.Max(0f, (UI.screenWidth - windowRect.width) / 2f),
                    Mathf.Max(0f, (UI.screenHeight - windowRect.height) / 2f))).ToGame();
                return;
            }
            if (failure != null) directory.Clear();
            if (failure == null && TelegraphCompanies.IsForwardBaseCompany(SelectedCompany) && selectedMilitaryActivity == MilitaryActivity.ForwardBaseContract)
            {
                UpdateContractEntranceAnimation();
                closeOnClickedOutside = false;
                doWindowBackground = false;
                doCloseX = false;
                draggable = true;
                DrawA4StandaloneForwardBaseContract(inRect);
                return;
            }

            closeOnClickedOutside = true;
            doWindowBackground = true;
            doCloseX = true;
            draggable = true;
            Text.Font = GameFont.Medium;
            Widgets.Label((new Rect(inRect.x, inRect.y, inRect.width, 34f)).ToGame(),
                (comp?.IsIntranet == true ? "HD_Intranet_WindowTitle" : comp?.IsWireless == true ? "HD_Radio_WindowTitle" : "HD_TelegraphTable_Window_Title").Translate());
            Text.Font = GameFont.Small;

            bool wireless = comp?.IsWireless == true;
            Rect statusRect = new Rect(inRect.x, inRect.y + 42f, inRect.width, wireless ? 94f : 116f);
            Widgets.DrawMenuSection(statusRect.ToGame());
            Rect status = UiMath.Inset(statusRect, 12f);
            Widgets.Label((new Rect(status.x, status.y, status.width, 22f)).ToGame(),
                "HD_TelegraphTable_Operator".Translate(operatorPawn?.LabelShortCap ?? "Unknown".Translate()));
            if (!wireless)
                Widgets.Label((new Rect(status.x, status.y + 22f, status.width, 22f)).ToGame(),
                    "HD_Telegraph_LocalTime".Translate(comp?.Network?.LocalHour ?? 0, comp?.StoredPrimaryCells ?? 0));
            GUI.color = (failure == null ? new Color(0.65f, 0.9f, 0.65f) : Color.gray).ToGame();
            Widgets.Label((new Rect(status.x, status.y + (wireless ? 24f : 46f), status.width, 44f)).ToGame(), failure ??
                (comp?.IsIntranet == true ? "HD_Intranet_Connected" : comp?.IsWireless == true ? "HD_Radio_CompanyFrequency" : "HD_Telegraph_OnlineProvider")
                    .Translate(comp?.PrimaryProvider?.Name ?? "?").ToString());
            GUI.color = Color.white.ToGame();

            float contentY = statusRect.yMax + 10f;
            float contentHeight = inRect.yMax - contentY - 50f;
            if (failure != null)
            {
                selectedMilitaryActivity = MilitaryActivity.None;
                Rect offlineRect = new Rect(inRect.x, contentY, inRect.width, contentHeight);
                Widgets.DrawMenuSection(offlineRect.ToGame());
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray.ToGame();
                Widgets.Label((UiMath.Inset(offlineRect, 12f)).ToGame(),
                    (comp?.IsIntranet == true ? "HD_Intranet_OfflineDirectory" : comp?.IsWireless == true ? "HD_Radio_OfflineDirectory" : "HD_Telegraph_OfflineDirectory").Translate());
                GUI.color = Color.white.ToGame();
                Text.Anchor = TextAnchor.UpperLeft;
            }
            else
            {
                bool tabWasOpen = directory.TabOpen;
                float taskHeight = (contentHeight - 150f - 8f) * 0.5f;
                float directoryHeight = tabWasOpen ? contentHeight - taskHeight - 8f : contentHeight;
                Rect directoryRect = new Rect(inRect.x, contentY, inRect.width, directoryHeight);
                DrawContactDirectory(directoryRect);
                if (directory.TabOpen != tabWasOpen) return;
                if (directory.TabOpen)
                {
                    if (directory.Company.HasValue && Economy.GameComponent_CompanyRelations.Current?.IsUnlocked(directory.Company.Value) == false)
                    {
                        directory.CloseTab();
                        selectedMilitaryActivity = MilitaryActivity.None;
                        return;
                    }
                    Rect bodyRect = new Rect(inRect.x, directoryRect.yMax + 8f, inRect.width, contentHeight - directoryHeight - 8f);
                    Widgets.DrawMenuSection(bodyRect.ToGame());
                    Rect inner = UiMath.Inset(bodyRect, 12f);
                    Text.Font = GameFont.Medium;
                    Widgets.Label((new Rect(inner.x, inner.y, inner.width - 296f, 30f)).ToGame(), TelegraphCompanies.Name(SelectedCompany));
                    DrawCompanyTrustBadge(new Rect(inner.xMax - 286f, inner.y + 2f, 158f, 24f), SelectedCompany);
                    Text.Font = GameFont.Small;
                    if (Widgets.ButtonText((new Rect(inner.xMax - 120f, inner.y, 120f, 26f)).ToGame(), "HD_Company_CloseTab".Translate()))
                    {
                        directory.CloseTab();
                        selectedMilitaryActivity = MilitaryActivity.None;
                    }
                    Rect page = new Rect(inner.x, inner.y + 36f, inner.width, inner.height - 36f);
                    if (TelegraphCompanies.IsForwardBaseCompany(SelectedCompany)) DrawMilitaryTab(page);
                    else
                    {
                        Rect view = new Rect(0f, 0f, page.width - 18f, Mathf.Max(page.height, CompanyPageHeight(SelectedCompany)));
                        UnityEngine.Vector2 gameScroll0 = companyPageScroll.ToGame();
                        Widgets.BeginScrollView(page.ToGame(), ref gameScroll0, view.ToGame());
                        companyPageScroll = gameScroll0.ToNative();
                        DrawCompanyPage(view, comp);
                        Widgets.EndScrollView();
                    }
                }
            }

            if (Widgets.ButtonText((new Rect(inRect.xMax - 120f, inRect.yMax - 38f, 120f, 38f)).ToGame(), "CloseButton".Translate())) Close();
        }

        private sealed class DirectoryGroup
        {
            public Faction Faction;
            public IReadOnlyList<TelegraphCompany> Companies;
        }

        private IEnumerable<DirectoryGroup> DirectoryGroups()
        {
            // LOW companies come from the installed LOW provider; Vesenica companies
            // appear on the radio and the intranet once intranet access is open.
            CompTelegraphTable comp = telegraphTable?.TryGetComp<CompTelegraphTable>();
            if (comp == null) yield break;
            Economy.GameComponent_CompanyRelations relations = Economy.GameComponent_CompanyRelations.Current;
            if (!comp.IsIntranet && comp.Provider != null)
            {
                IReadOnlyList<TelegraphCompany> low = relations?.FilterUnlocked(TelegraphCompanies.LowCompanies) ?? TelegraphCompanies.LowCompanies;
                yield return new DirectoryGroup { Faction = comp.Provider, Companies = low };
            }
            if (comp.HighProvider != null)
            {
                IReadOnlyList<TelegraphCompany> high = relations?.FilterUnlocked(TelegraphCompanies.VesenicaCompanies) ?? TelegraphCompanies.VesenicaCompanies;
                yield return new DirectoryGroup { Faction = comp.HighProvider, Companies = high };
            }
        }

        private Faction FactionForCompany(TelegraphCompany company)
        {
            CompTelegraphTable comp = telegraphTable?.TryGetComp<CompTelegraphTable>();
            return TelegraphCompanies.IsVesenica(company) ? comp?.HighProvider : comp?.Provider;
        }

        private void DrawContactDirectory(Rect rect)
        {
            Widgets.DrawMenuSection(rect.ToGame());
            Rect inner = UiMath.Inset(rect, 8f);
            Widgets.Label((new Rect(inner.x, inner.y, inner.width, 24f)).ToGame(), "HD_Company_Directory".Translate());
            Rect list = new Rect(inner.x, inner.y + 28f, inner.width, inner.height - 28f);
            float height = 0f;
            foreach (DirectoryGroup group in DirectoryGroups())
                height += 46f + (directory.IsExpanded(group.Faction.loadID) ? Math.Max(1, group.Companies.Count) * 40f : 0f);
            Rect view = new Rect(0f, 0f, list.width - 18f, Mathf.Max(list.height, height));
            UnityEngine.Vector2 gameScroll1 = directoryScroll.ToGame();
            Widgets.BeginScrollView(list.ToGame(), ref gameScroll1, view.ToGame());
            directoryScroll = gameScroll1.ToNative();
            float y = 0f;
            foreach (DirectoryGroup group in DirectoryGroups())
            {
                Faction faction = group.Faction;
                Rect row = new Rect(0f, y, view.width, 42f);
                Widgets.DrawHighlightIfMouseover(row.ToGame());
                bool expanded = directory.IsExpanded(faction.loadID);
                Text.Anchor = TextAnchor.MiddleLeft;
                Widgets.Label((new Rect(row.x + 8f, row.y, 20f, row.height)).ToGame(), expanded ? "v" : ">");
                GUI.color = faction.Color;
                GUI.DrawTexture((new Rect(row.x + 32f, row.y + 9f, 24f, 24f)).ToGame(), faction.def.FactionIcon);
                GUI.color = Color.white.ToGame();
                Widgets.Label((new Rect(row.x + 64f, row.y, row.width - 314f, row.height)).ToGame(), faction.Name);
                Widgets.Label((new Rect(row.xMax - 246f, row.y, 238f, row.height)).ToGame(),
                    "HD_Company_FactionGoodwill".Translate(faction.PlayerRelationKind.GetLabelCap(), faction.PlayerGoodwill.ToStringWithSign()));
                Text.Anchor = TextAnchor.UpperLeft;
                if (Widgets.ButtonInvisible(row.ToGame()))
                {
                    directory.ToggleFaction(faction.loadID);
                    selectedMilitaryActivity = MilitaryActivity.None;
                }
                y += 46f;
                // Use the state from the start of this GUI pass to keep scroll
                // geometry consistent while expanding or collapsing a faction.
                if (!expanded) continue;
                if (group.Companies.Count == 0)
                {
                    Rect emptyRow = new Rect(32f, y, view.width - 32f, 36f);
                    Text.Anchor = TextAnchor.MiddleLeft;
                    GUI.color = Color.gray.ToGame();
                    Widgets.Label((new Rect(emptyRow.x + 12f, emptyRow.y, emptyRow.width - 24f, emptyRow.height)).ToGame(),
                        "HD_Company_NoneUnlocked".Translate());
                    GUI.color = Color.white.ToGame();
                    Text.Anchor = TextAnchor.UpperLeft;
                    y += 40f;
                    continue;
                }
                foreach (TelegraphCompany company in group.Companies)
                {
                    Rect companyRow = new Rect(32f, y, view.width - 32f, 36f);
                    bool selected = directory.FactionId == faction.loadID && directory.Company == company;
                    if (selected) Widgets.DrawBoxSolid(companyRow.ToGame(), (new Color(0.2f, 0.3f, 0.4f, 0.7f)).ToGame());
                    Widgets.DrawHighlightIfMouseover(companyRow.ToGame());
                    Text.Anchor = TextAnchor.MiddleLeft;
                    Widgets.Label((new Rect(companyRow.x + 12f, companyRow.y, companyRow.width - 396f, companyRow.height)).ToGame(), TelegraphCompanies.Name(company));
                    DrawCompanyTrustBadge(new Rect(companyRow.xMax - 374f, companyRow.y + 7f, 140f, 22f), company);
                    Text.Anchor = TextAnchor.MiddleLeft;
                    Widgets.Label((new Rect(companyRow.xMax - 224f, companyRow.y, 212f, companyRow.height)).ToGame(), TelegraphCompanies.ServiceKey(company).Translate());
                    Text.Anchor = TextAnchor.UpperLeft;
                    TooltipHandler.TipRegion(companyRow.ToGame(), TelegraphCompanies.Name(company));
                    if (Widgets.ButtonInvisible(companyRow.ToGame()))
                    {
                        SelectedCompany = company;
                        companyPageScroll = Vector2.Zero;
                        selectedMilitaryActivity = MilitaryActivity.None;
                        directoryScroll.Y = Mathf.Max(0f, y - 46f);
                    }
                    y += 40f;
                }
            }
            Widgets.EndScrollView();
        }

        internal static Color TrustTierColor(Economy.CompanyTrustTier tier) => tier switch
        {
            Economy.CompanyTrustTier.Known => new Color(0.42f, 0.72f, 0.94f, 1f),
            Economy.CompanyTrustTier.Trusted => new Color(0.45f, 0.82f, 0.52f, 1f),
            Economy.CompanyTrustTier.Preferred => new Color(0.95f, 0.76f, 0.30f, 1f),
            Economy.CompanyTrustTier.Partner => new Color(0.36f, 0.90f, 0.84f, 1f),
            _ => new Color(0.62f, 0.65f, 0.70f, 1f)
        };

        internal static void DrawCompanyTrustBadge(Rect rect, TelegraphCompany company)
        {
            Economy.GameComponent_CompanyRelations relations = Economy.GameComponent_CompanyRelations.Current;
            float trust = relations?.GetTrust(company) ?? 0f;
            float baseTrust = relations?.GetBaseTrust(company) ?? 0f;
            float activityTrust = relations?.GetActivityTrust(company) ?? 0f;
            string activityText = activityTrust > 0f ? "+" + activityTrust.ToString("0.##") : activityTrust.ToString("0.##");
            Economy.CompanyTrustTier tier = Economy.CompanyTrustRules.TierFor(trust);
            string tierLabel = Economy.GameComponent_CompanyRelations.TierLabel(tier);
            Color tierColor = TrustTierColor(tier);
            Color badgeFill = new Color(0.11f, 0.13f, 0.16f, 0.95f);

            GameFont prevFont = Text.Font;
            TextAnchor prevAnchor = Text.Anchor;
            UnityEngine.Color prevColor = GUI.color;

            Widgets.DrawBoxSolidWithOutline(rect.ToGame(), badgeFill.ToGame(), tierColor.ToGame(), 1);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.MiddleCenter;
            GUI.color = tierColor.ToGame();
            Widgets.Label(rect.ToGame(), "HD_Company_TrustBadge".Translate(tierLabel, trust.ToString("0.#")));
            TooltipHandler.TipRegion(rect.ToGame(), "HD_Company_TrustTip".Translate(
                tierLabel,
                trust.ToString("0.##"),
                baseTrust.ToString("0.##"),
                activityText,
                Economy.CompanyTrustRules.ActivityDecayPerDay.ToString("0.##")));

            GUI.color = prevColor;
            Text.Anchor = prevAnchor;
            Text.Font = prevFont;
        }

        private void DrawCompanyPage(Rect rect, CompTelegraphTable comp)
        {
            if (DrawVesenicaCompanyPage(rect, comp)) return;
            MapComponent_TelegraphCompanies companies = telegraphTable.Map.GetComponent<MapComponent_TelegraphCompanies>();
            if (SelectedCompany != TelegraphCompany.NationalIndustrialCredit && SelectedCompany != TelegraphCompany.CentralHardwareSupply
                && SelectedCompany != TelegraphCompany.WhitmoreArms && SelectedCompany != TelegraphCompany.ContinentalPetroleum
                && SelectedCompany != TelegraphCompany.HarringtonProtective)
            {
                Widgets.Label((new Rect(rect.x, rect.y, rect.width, 82f)).ToGame(), "HD_Company_Service_Unavailable".Translate());
                return;
            }
            bool harrington = SelectedCompany == TelegraphCompany.HarringtonProtective;
            string description = TelegraphCompanies.DescriptionKey(SelectedCompany);
            Widgets.Label((new Rect(rect.x, rect.y, rect.width, 82f)).ToGame(), description.Translate(comp.TransmissionCostLabel));
            int now = Find.TickManager.TicksGame;
            if (harrington)
            {
                Widgets.Label((new Rect(rect.x, rect.y + 90f, rect.width, 40f)).ToGame(), companies.HarringtonWait > 0
                    ? "HD_Company_Cooldown".Translate(companies.HarringtonWait.ToStringTicksToPeriod())
                    : "HD_Company_Ready".Translate());
                DrawCompanyButton(new Rect(rect.x, rect.y + 146f, rect.width, 42f), "HD_Company_HireHarrington".Translate(TelegraphCompanies.HarringtonCost),
                    companies.HarringtonWait == 0 && comp.TransmissionFailure(comp.Provider) == null, () => Find.WindowStack.Add(new Dialog_MessageBox(
                        "HD_Company_HarringtonConfirm".Translate(TelegraphCompanies.HarringtonGuardCount, TelegraphCompanies.HarringtonCost, comp.TransmissionCostLabel),
                        "Confirm".Translate(), () =>
                        {
                            if (!companies.TryRequestHarrington(operatorPawn, comp, out string reason)) Messages.Message(reason, MessageTypeDefOf.RejectInput);
                        }, "CancelButton".Translate(), null)));
                return;
            }
            bool hasCommitment = SelectedCompany is TelegraphCompany.CentralHardwareSupply or TelegraphCompany.WhitmoreArms or TelegraphCompany.ContinentalPetroleum;
            float goodwillY = hasCommitment ? Mathf.Max(rect.yMax - 34f, rect.y + 292f) : rect.yMax - 38f;
            Rect goodwillRect = new Rect(rect.x, goodwillY, rect.width, 30f);
            if (SelectedCompany == TelegraphCompany.NationalIndustrialCredit)
            {
                goodwillRect.width -= 160f;
                if (Widgets.ButtonText((new Rect(rect.xMax - 150f, goodwillRect.y, 150f, 30f)).ToGame(), "HD_CaravanLoss_Open".Translate()))
                    Find.WindowStack.Add(new Economy.Dialog_CaravanLosses(SelectedMilitaryFaction()));
            }
            float financialGoodwill = Economy.GameComponent_FinancialGoodwill.Current?.Get(SelectedMilitaryFaction()) ?? 0f;
            if (Economy.GameComponent_FinancialGoodwill.Supports(SelectedMilitaryFaction()))
            {
                Widgets.Label(goodwillRect.ToGame(), "HD_Company_FinancialGoodwill".Translate(financialGoodwill.ToString("0.##")));
                TooltipHandler.TipRegion(goodwillRect.ToGame(), "HD_Company_FinancialGoodwillTip".Translate());
            }
            CompanyDispatchSchedule schedule = companies.Schedule(SelectedCompany);
            string status = schedule.Pending
                ? "HD_Company_InTransit".Translate(Mathf.Max(0, schedule.ArrivalTick - now).ToStringTicksToPeriod()).ToString()
                : schedule.CanRequest(now) ? "HD_Company_Ready".Translate().ToString()
                : "HD_Company_Cooldown".Translate(Mathf.Max(0, schedule.LastRequestTick + CompanyDispatchSchedule.CooldownTicks - now).ToStringTicksToPeriod()).ToString();
            Widgets.Label((new Rect(rect.x, rect.y + 90f, rect.width, 40f)).ToGame(), status);
            var requested = new[] { SelectedCompany };
            Rect requestRect = new Rect(rect.x, rect.y + 146f, rect.width, 42f);
            if (SelectedCompany == TelegraphCompany.NationalIndustrialCredit)
            {
                requestRect.width = (rect.width - 12f) * 0.5f;
                DrawCompanyButton(new Rect(requestRect.xMax + 12f, requestRect.y, requestRect.width, requestRect.height),
                    "HD_Loan_Open".Translate(), comp.TransmissionFailure(comp.Provider, true) == null,
                    () => Find.WindowStack.Add(new Economy.Dialog_LoanContract(operatorPawn, comp)));
            }
            string failure = companies.CaravanRequestFailure(comp, requested);
            DrawCompanyButton(requestRect, "HD_Company_RequestCaravan".Translate(), failure == null,
                () => ConfirmCaravanRequest(companies, comp, requested));
            if (failure != null) TooltipHandler.TipRegion(requestRect.ToGame(), failure);
            if (hasCommitment)
            {
                var contract = companies.ActiveCommitment(SelectedCompany);
                Rect commitmentRect = new Rect(rect.x, rect.y + 202f, rect.width, 40f);
                if (contract == null)
                {
                    float commitmentMinimum = companies.CommitmentMinimumFor(SelectedCompany);
                    string commitmentFailure = companies.CommitmentFailure(comp, SelectedCompany);
                    DrawCompanyButton(commitmentRect, "HD_Commitment_Request".Translate(commitmentMinimum.ToString("0")), commitmentFailure == null,
                        () => Find.WindowStack.Add(new Dialog_MessageBox("HD_Commitment_Confirm".Translate(commitmentMinimum.ToString("0"), comp.TransmissionCostLabel),
                            "Confirm".Translate(), () =>
                            {
                                if (!companies.TryRequestCommittedCaravan(operatorPawn, comp, SelectedCompany, out string reason)) Messages.Message(reason, MessageTypeDefOf.RejectInput);
                            }, "CancelButton".Translate(), null)));
                    if (commitmentFailure != null) TooltipHandler.TipRegion(commitmentRect.ToGame(), commitmentFailure);
                }
                else
                {
                    Widgets.Label(commitmentRect.ToGame(), "HD_Commitment_Progress".Translate(contract.Turnover.ToString("0.##"), contract.Minimum.ToString("0.##")));
                    if (!contract.Arrived)
                        DrawCompanyButton(new Rect(rect.x, rect.y + 250f, rect.width, 32f), "HD_Commitment_Cancel".Translate(), true,
                            () => Find.WindowStack.Add(new Dialog_MessageBox("HD_Commitment_CancelConfirm".Translate(), "Confirm".Translate(),
                                () => companies.CancelCommitment(SelectedCompany), "CancelButton".Translate(), null)));
                }
            }
        }

        private void ConfirmCaravanRequest(MapComponent_TelegraphCompanies companies, CompTelegraphTable comp, IReadOnlyList<TelegraphCompany> requested)
        {
            var names = new List<string>();
            foreach (TelegraphCompany company in requested) names.Add(TelegraphCompanies.Name(company));
            int cost = TelegraphTradeRules.Cost(comp.Provider.HostileTo(Faction.OfPlayer), requested.Count);
            Find.WindowStack.Add(new Dialog_MessageBox((comp.IsWireless ? "HD_Radio_CaravanConfirm" : "HD_Company_CaravanConfirm")
                .Translate(string.Join(", ", names.ToArray()), requested.Count, cost),
                "Confirm".Translate(), () =>
                {
                    if (!companies.TryRequestCaravans(operatorPawn, comp, requested, out string reason)) Messages.Message(reason, MessageTypeDefOf.RejectInput);
                }, "CancelButton".Translate(), null));
        }

        private static void DrawCompanyButton(Rect rect, string label, bool available, Action action)
        {
            GUI.color = (available ? Color.white : Color.gray).ToGame();
            if (Widgets.ButtonText(rect.ToGame(), label) && available) action();
            GUI.color = Color.white.ToGame();
        }

        private void DrawMilitaryTab(Rect bodyInner)
        {
            if (selectedMilitaryActivity == MilitaryActivity.ForwardBaseContract)
            {
                DrawA4StandaloneForwardBaseContract(bodyInner);
                return;
            }

            if (selectedMilitaryActivity == MilitaryActivity.ForwardBaseContracts)
            {
                DrawForwardBaseContracts(bodyInner);
                return;
            }

            DrawMilitaryActivityList(bodyInner);
        }

        private void DrawMilitaryActivityList(Rect rect)
        {
            Widgets.Label((new Rect(rect.x, rect.y, rect.width, 50f)).ToGame(), TelegraphCompanies.DescriptionKey(SelectedCompany).Translate());
            float width = (rect.width - 12f) / 2f;
            if (Widgets.ButtonText((new Rect(rect.x, rect.y + 68f, width, 42f)).ToGame(), "HD_TelegraphTable_Military_ForwardBase".Translate()))
            {
                selectedMilitaryActivity = MilitaryActivity.ForwardBaseContract;
                windowRect.size = ContractWindowSize.ToGame();
                doWindowBackground = false;
                doCloseX = false;
                closeOnClickedOutside = false;
                StartContractEntranceAnimation();
            }
            if (Widgets.ButtonText((new Rect(rect.x + width + 12f, rect.y + 68f, width, 42f)).ToGame(), "HD_TelegraphTable_Military_ForwardBaseContracts".Translate()))
                selectedMilitaryActivity = MilitaryActivity.ForwardBaseContracts;
        }

        // The faction of the open company tab; with no tab open, the terminal's first provider.
        private Faction SelectedMilitaryFaction() => directory.Company.HasValue
            ? FactionForCompany(directory.Company.Value)
            : telegraphTable?.TryGetComp<CompTelegraphTable>()?.PrimaryProvider;

        private string SelectedMilitaryFactionLabel() => MilitaryFactionLabel(SelectedMilitaryFaction());

        private static string MilitaryFactionLabel(Faction faction)
        {
            return faction == null ? "HD_TelegraphTable_Military_FactionNone".Translate().ToString() : faction.Name;
        }

        private void DrawForwardBaseContracts(Rect rect)
        {
            Rect backRect = new Rect(rect.x, rect.y, 96f, 32f);
            if (Widgets.ButtonText(backRect.ToGame(), "Back".Translate()))
            {
                selectedMilitaryActivity = MilitaryActivity.None;
                return;
            }

            Text.Font = GameFont.Medium;
            Widgets.Label((new Rect(rect.x + 110f, rect.y + 3f, rect.width - 110f, 30f)).ToGame(), "HD_TelegraphTable_ForwardBaseContracts_Title".Translate());
            Text.Font = GameFont.Small;

            Rect listRect = new Rect(rect.x, rect.y + 44f, rect.width, rect.height - 44f);
            Widgets.DrawMenuSection(listRect.ToGame());
            Rect inner = UiMath.Inset(listRect, 10f);

            List<WorldObject> contracts = ForwardBaseContractObjects();
            if (contracts.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = Color.gray.ToGame();
                Widgets.Label(inner.ToGame(), "HD_TelegraphTable_ForwardBaseContracts_None".Translate());
                GUI.color = Color.white.ToGame();
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            const float rowHeight = 76f;
            Rect viewRect = new Rect(0f, 0f, inner.width - 16f, contracts.Count * rowHeight);
            UnityEngine.Vector2 gameScroll2 = forwardBaseContractsScroll.ToGame();
            Widgets.BeginScrollView(inner.ToGame(), ref gameScroll2, viewRect.ToGame());
            forwardBaseContractsScroll = gameScroll2.ToNative();
            float y = 0f;
            for (int i = 0; i < contracts.Count; i++)
            {
                WorldObject contract = contracts[i];
                Rect row = new Rect(0f, y, viewRect.width, rowHeight - 8f);
                Widgets.DrawBox(row.ToGame());
                Widgets.DrawHighlightIfMouseover(row.ToGame());

                string status = ForwardBaseContractStatus(contract);
                string rowText = string.Format("HD_TelegraphTable_ForwardBaseContracts_Row".Translate().ToString(), status, contract.Tile);
                Widgets.Label((new Rect(row.x + 8f, row.y + 6f, row.width - 220f, 22f)).ToGame(), contract.LabelCap);
                Widgets.Label((new Rect(row.x + 8f, row.y + 28f, row.width - 220f, 22f)).ToGame(), rowText);

                Rect infoRect = new Rect(row.xMax - 208f, row.y + 17f, 96f, 34f);
                if (Widgets.ButtonText(infoRect.ToGame(), "HD_TelegraphTable_ForwardBaseContracts_Info".Translate()))
                {
                    Find.WindowStack.Add(new ForwardBaseContractViewer(contract, ForwardBaseContractInfo(contract)));
                }

                Rect jumpRect = new Rect(row.xMax - 104f, row.y + 17f, 96f, 34f);
                if (Widgets.ButtonText(jumpRect.ToGame(), "HD_TelegraphTable_ForwardBaseContracts_Jump".Translate()))
                {
                    CameraJumper.TryJump(new GlobalTargetInfo(contract.Tile));
                }

                y += rowHeight;
            }
            Widgets.EndScrollView();
        }

        private void DrawA4StandaloneForwardBaseContract(Rect inRect)
        {
            Faction selectedFaction = SelectedMilitaryFaction();
            float credit = MilitaryCredit(telegraphTable.Map, selectedFaction);
            bool hasSelectedTile = selectedForwardBaseTile >= 0;
            float distance = hasSelectedTile ? NearestMilitarySettlementDistance(selectedForwardBaseTile, selectedFaction) : MaxForwardBaseDistance;
            EnsureForwardBaseSelectionCredit(credit);

            Rect paper = forwardBaseDocumentSurface.Begin(inRect);
            ContractPaper.Sheet(paper);
            Rect content = UiMath.Inset(paper, 34f);
            float y = content.y;
            GUI.color = ContractPaper.Ink.ToGame();
            Text.Anchor = TextAnchor.UpperLeft;

            Texture2D logo = SelectedProviderLogo();
            if (logo != null)
            {
                GUI.color = Color.white.ToGame();
                Widgets.DrawTextureFitted((new Rect(content.x, y, 88f, 88f)).ToGame(), logo, 0.9f);
                GUI.color = ContractPaper.Ink.ToGame();
            }

            Text.Font = GameFont.Medium;
            Widgets.Label((new Rect(content.x + 106f, y + 3f, content.width - 260f, 30f)).ToGame(), ProviderCompanyName(selectedFaction));
            Text.Font = GameFont.Small;
            GUI.color = ContractPaper.Faded.ToGame();
            Widgets.Label((new Rect(content.x + 106f, y + 38f, content.width - 260f, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_Division".Translate());
            Widgets.Label((new Rect(content.x + 106f, y + 61f, content.width - 260f, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_OfficialDocument".Translate());
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label((new Rect(content.xMax - 150f, y + 8f, 150f, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_FormNumber".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            ContractPaper.Stamp(new Rect(content.xMax - 170f, y + 36f, 170f, 38f), "HD_TelegraphTable_ForwardBaseDoc_DraftStamp".Translate(), ContractPaper.StampBlue);
            GUI.color = ContractPaper.Ink.ToGame();
            y += 100f;
            ContractPaper.Solid(content.x, y, content.width, 2f, ContractPaper.Rule);
            ContractPaper.Solid(content.x, y + 5f, content.width, 1f, ContractPaper.Rule);
            y += 20f;

            Text.Anchor = TextAnchor.MiddleCenter;
            Text.Font = GameFont.Medium;
            Widgets.Label((new Rect(content.x, y, content.width, 30f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_Title".Translate());
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            y += 36f;
            y += DrawContractParagraph(new Rect(content.x, y, content.width, 80f), "HD_TelegraphTable_ForwardBaseDoc_Preamble".Translate()) + 12f;

            y = DrawContractArticleHeader(content, y, "HD_TelegraphTable_ForwardBaseDoc_Article1".Translate());
            string providerValue = ProviderCompanyName(selectedFaction) + "  /  " + MilitaryFactionLabel(selectedFaction);
            float providerHeight = ContractEditableRowHeight(providerValue, content.width);
            Rect providerRect = new Rect(content.x, y, content.width, providerHeight);
            Widgets.Label(providerRect.ToGame(), "HD_TelegraphTable_ForwardBaseDoc_ProviderLine".Translate(providerValue));
            y += providerHeight + 8f;
            string locationValue = hasSelectedTile
                ? "HD_TelegraphTable_ForwardBaseDoc_DestinationValue".Translate(selectedForwardBaseTile, distance.ToString("F0")).ToString()
                : "HD_TelegraphTable_ForwardBaseDoc_DestinationUnset".Translate().ToString();
            float locationHeight = ContractEditableRowHeight(locationValue, content.width);
            Rect locationRect = new Rect(content.x, y, content.width, locationHeight);
            if (DrawContractEditableRow(locationRect, "HD_TelegraphTable_ForwardBaseDoc_Destination".Translate(), locationValue))
            {
                BeginForwardBaseTileTargeting();
                return;
            }
            y += locationHeight + 10f;

            y = DrawContractArticleHeader(content, y, "HD_TelegraphTable_ForwardBaseDoc_Article2".Translate());
            Rect baseRect = new Rect(content.x, y, content.width * 0.5f - 9f, 32f);
            if (DrawContractEditableRow(baseRect, "HD_TelegraphTable_ForwardBaseDoc_BaseType".Translate(), ForwardBaseKindLabel(selectedForwardBaseKind)))
            {
                OpenBaseKindEditor(credit);
            }
            Rect costRect = new Rect(content.x + content.width * 0.5f + 9f, y, content.width * 0.5f - 9f, 32f);
            if (DrawContractEditableRow(costRect, "HD_TelegraphTable_ForwardBaseDoc_CostModel".Translate(), ContractCostKindLabel(selectedContractCostKind)))
            {
                OpenCostKindEditor(credit);
            }
            y += 36f;
            Rect durationRect = new Rect(content.x, y, content.width, 32f);
            if (DrawContractEditableRow(durationRect, "HD_TelegraphTable_ForwardBaseDoc_Term".Translate(), ContractDurationLabel(selectedContractDuration)))
            {
                OpenDurationEditor();
            }
            y += 42f;

            y = DrawContractArticleHeader(content, y, "HD_TelegraphTable_ForwardBaseDoc_Article3".Translate());
            Rect servicesRect = new Rect(content.x, y, content.width, forwardBaseServicesHeight);
            ContractPaper.Solid(servicesRect.x, servicesRect.y, servicesRect.width, 36f, ContractPaper.Shade);
            ContractPaper.Outline(servicesRect, 1f, ContractPaper.Rule);
            Widgets.DrawHighlightIfMouseover(servicesRect.ToGame());
            Widgets.Label((new Rect(servicesRect.x + 12f, servicesRect.y + 10f, servicesRect.width - 24f, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_ServicesIntro".Translate());
            // The schedule box fits the listed services, measured on the previous frame.
            forwardBaseServicesHeight = Mathf.Max(96f, DrawContractServiceText(UiMath.Inset(servicesRect, 12f)) - servicesRect.y + 12f);
            if (Widgets.ButtonInvisible(servicesRect.ToGame()))
            {
                GUI.color = Color.white.ToGame();
                Find.WindowStack.Add(new ForwardBaseServiceEditor(this));
                GUI.color = ContractPaper.Ink.ToGame();
            }
            y += servicesRect.height + 14f;

            y = DrawContractArticleHeader(content, y, "HD_TelegraphTable_ForwardBaseDoc_Article4".Translate());
            Rect creditRect = new Rect(content.x, y, content.width, 26f);
            Widgets.Label(creditRect.ToGame(), "HD_TelegraphTable_ForwardBaseDoc_CreditAvailable".Translate(credit.ToString("F0")));
            y += 24f;
            string total = hasSelectedTile
                ? FormatContractValue(EstimateForwardBaseCost(credit, distance))
                : "HD_TelegraphTable_ForwardBase_CostPending".Translate().ToString();
            Rect amountRect = new Rect(content.x, y, content.width, 32f);
            if (DrawContractEditableRow(amountRect, "HD_TelegraphTable_ForwardBaseDoc_EstimatedValue".Translate(), ContractAmountLabel(selectedContractCostKind) + "  /  " + total))
            {
                OpenCostKindEditor(credit);
            }
            y += 36f;
            y += DrawContractParagraph(new Rect(content.x, y, content.width, 80f), "HD_TelegraphTable_ForwardBaseDoc_CommercialTerms".Translate()) + 12f;

            y = DrawContractArticleHeader(content, y, "HD_TelegraphTable_ForwardBaseDoc_Article5".Translate());
            y += DrawContractParagraph(new Rect(content.x, y, content.width, 80f), "HD_TelegraphTable_ForwardBaseDoc_ExecutionTerms".Translate()) + 10f;
            float signatureGap = 24f;
            float signatureWidth = (content.width - signatureGap) * 0.5f;
            y += 50f;
            ContractPaper.Seal(new Rect(content.x + signatureWidth - 56f, y - 54f, 52f, 52f), null);
            ContractPaper.Solid(content.x, y, signatureWidth, 1f, ContractPaper.Rule);
            ContractPaper.Solid(content.x + signatureWidth + signatureGap, y, signatureWidth, 1f, ContractPaper.Rule);
            GUI.color = ContractPaper.Faded.ToGame();
            Widgets.Label((new Rect(content.x, y + 6f, signatureWidth, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_SignProvider".Translate());
            Widgets.Label((new Rect(content.x + signatureWidth + signatureGap, y + 6f, signatureWidth, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_SignParty".Translate());
            GUI.color = ContractPaper.Ink.ToGame();
            // The execute button sits on the contracting party's signature line.
            Rect executeRect = new Rect(content.x + signatureWidth + signatureGap, y - 40f, signatureWidth, 36f);
            GUI.color = Color.white.ToGame();
            if (Widgets.ButtonText(executeRect.ToGame(), "HD_TelegraphTable_ForwardBaseDoc_Conclude".Translate()))
            {
                TryStartForwardBaseConstructionContract(credit, distance);
            }
            GUI.color = ContractPaper.Ink.ToGame();
            forwardBaseDocumentSurface.End(paper, y + 28f);
            float windowHeight = Mathf.Min(forwardBaseDocumentSurface.WindowHeight(paper, Margin), UI.screenHeight);
            if (Mathf.Abs(windowRect.height - windowHeight) >= 0.5f)
            {
                windowRect.height = windowHeight;
                if (!contractEntranceAnimating)
                {
                    windowRect.y = Mathf.Clamp(windowRect.y, 0f, Mathf.Max(0f, UI.screenHeight - windowHeight));
                }
            }

            if (ContractPaper.CloseMark(paper))
            {
                Close();
            }
            GUI.color = Color.white.ToGame();
        }

        private static float DrawContractArticleHeader(Rect content, float y, string title)
        {
            GUI.color = ContractPaper.Ink.ToGame();
            Widgets.Label((new Rect(content.x, y, content.width, 22f)).ToGame(), title);
            ContractPaper.Solid(content.x, y + 24f, content.width, 1f, ContractPaper.Rule);
            return y + 28f;
        }

        // A printed caption and a dashed fill-in blank; the whole row is the click target.
        private bool DrawContractEditableRow(Rect rect, string caption, string value)
        {
            Widgets.DrawHighlightIfMouseover(rect.ToGame());
            GUI.color = ContractPaper.Faded.ToGame();
            Widgets.Label((new Rect(rect.x + 8f, rect.y + 6f, 154f, rect.height - 12f)).ToGame(), caption);
            GUI.color = ContractPaper.Ink.ToGame();
            Widgets.Label((new Rect(rect.x + 164f, rect.y + 6f, rect.width - 172f, rect.height - 12f)).ToGame(), value);
            ContractPaper.Dashed(rect.x + 164f, rect.yMax - 3f, rect.width - 172f, ContractPaper.Faded);
            GUI.color = ContractPaper.Ink.ToGame();
            return Widgets.ButtonInvisible(rect.ToGame());
        }

        private static float ContractEditableRowHeight(string value, float width)
        {
            return Mathf.Max(34f, Text.CalcHeight(value, width - 172f) + 12f);
        }

        private static float DrawContractParagraph(Rect rect, string text)
        {
            float height = Mathf.Max(22f, Text.CalcHeight(text, rect.width));
            GUI.color = ContractPaper.Ink.ToGame();
            Widgets.Label((new Rect(rect.x, rect.y, rect.width, height)).ToGame(), text);
            return height;
        }

        private float DrawContractServiceText(Rect rect)
        {
            float columnGap = 18f;
            float columnWidth = (rect.width - columnGap) * 0.5f;
            Rect leftColumn = new Rect(rect.x, rect.y, columnWidth, rect.height);
            Rect rightColumn = new Rect(rect.x + columnWidth + columnGap, rect.y, columnWidth, rect.height);
            float leftY = leftColumn.y + 26f;
            float rightY = rightColumn.y + 26f;
            DrawContractServiceGroup(leftColumn, ref leftY, ForwardBaseServiceType.Artillery, ArtilleryServices);
            DrawContractServiceGroup(leftColumn, ref leftY, ForwardBaseServiceType.Infantry, InfantryServices);
            DrawContractServiceGroup(rightColumn, ref rightY, ForwardBaseServiceType.AirForce, AirForceServices);
            DrawContractServiceGroup(rightColumn, ref rightY, ForwardBaseServiceType.Logistics, LogisticsServices);
            if (leftY <= leftColumn.y + 26f && rightY <= rightColumn.y + 26f)
            {
                GUI.color = ContractPaper.Faded.ToGame();
                Widgets.Label((new Rect(rect.x, rect.y + 26f, rect.width, 22f)).ToGame(), "- " + "HD_TelegraphTable_ForwardBase_Service_None".Translate());
                GUI.color = ContractPaper.Ink.ToGame();
                return rect.y + 48f;
            }
            return Mathf.Max(leftY, rightY);
        }

        private void DrawContractServiceGroup(Rect rect, ref float y, ForwardBaseServiceType type, ForwardBaseService[] services)
        {
            bool hasService = false;
            for (int i = 0; i < services.Length; i++)
            {
                if (IsServiceSelected(services[i]))
                {
                    hasService = true;
                    break;
                }
            }

            if (!hasService)
            {
                return;
            }

            GUI.color = ContractPaper.Faded.ToGame();
            Widgets.Label((new Rect(rect.x, y, rect.width, 20f)).ToGame(), ForwardBaseServiceTypeLabel(type).ToUpperInvariant());
            GUI.color = ContractPaper.Ink.ToGame();
            y += 20f;
            for (int i = 0; i < services.Length; i++)
            {
                ForwardBaseService service = services[i];
                if (!IsServiceSelected(service))
                {
                    continue;
                }

                string line = "- " + ForwardBaseServiceLabel(service);
                if (selectedContractCostKind == ContractCostKind.FFP)
                {
                    line += "  /  " + (HelodForwardBaseServiceUtility.IsAmmunitionSupport(service)
                        ? "HD_TelegraphTable_ForwardBaseDoc_PerThirtyDaysRounds" : "HD_TelegraphTable_ForwardBaseDoc_PerThirtyDays").Translate(FfpServiceUnitCount(service));
                }
                float lineHeight = Mathf.Max(20f, Text.CalcHeight(line, rect.width - 12f));
                Widgets.Label((new Rect(rect.x + 12f, y, rect.width - 12f, lineHeight)).ToGame(), line);
                y += lineHeight;
            }
        }

        internal static string ProviderCompanyName(Faction faction) => TelegraphCompanies.Name(TelegraphCompanies.ForwardBaseCompany(faction?.def?.defName));

        private static Texture2D ProviderLogo(Faction faction)
            => TelegraphCompanies.ForwardBaseCompany(faction?.def?.defName) == TelegraphCompany.PioneerOverseasService
                ? ContentFinder<Texture2D>.Get("Icons/HD_POSC", false) : null;

        private Texture2D SelectedProviderLogo() => ProviderLogo(SelectedMilitaryFaction());

        private void OpenBaseKindEditor(float credit)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            List<ForwardBaseKind> kinds = new List<ForwardBaseKind> { ForwardBaseKind.PB, ForwardBaseKind.FB, ForwardBaseKind.COP, ForwardBaseKind.FOB };
            for (int i = 0; i < kinds.Count; i++)
            {
                ForwardBaseKind kind = kinds[i];
                bool unlocked = credit >= RequiredCredit(kind);
                Action baseAction = unlocked ? (Action)delegate
                {
                    selectedForwardBaseKind = kind;
                    EnsureForwardBaseSelectionCredit(credit);
                } : null;
                options.Add(new FloatMenuOption(ForwardBaseKindLabel(kind) + (unlocked ? string.Empty : "  " + "HD_TelegraphTable_ForwardBase_Locked".Translate(RequiredCredit(kind).ToString("F0"))), baseAction));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void OpenCostKindEditor(float credit)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            options.Add(new FloatMenuOption(ContractCostKindLabel(ContractCostKind.FFP), delegate
            {
                selectedContractCostKind = ContractCostKind.FFP;
            }));
            bool reimbursementUnlocked = credit >= RequiredCredit(ContractCostKind.CostReimbursement);
            Action reimbursementAction = reimbursementUnlocked ? (Action)delegate
            {
                selectedContractCostKind = ContractCostKind.CostReimbursement;
            } : null;
            options.Add(new FloatMenuOption(ContractCostKindLabel(ContractCostKind.CostReimbursement) + (reimbursementUnlocked ? string.Empty : "  " + "HD_TelegraphTable_ForwardBase_Locked".Translate(RequiredCredit(ContractCostKind.CostReimbursement).ToString("F0"))), reimbursementAction));
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void OpenDurationEditor()
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            ContractDuration[] durations =
            {
                ContractDuration.Days30,
                ContractDuration.Days60,
                ContractDuration.Days120,
                ContractDuration.Days240
            };
            for (int i = 0; i < durations.Length; i++)
            {
                ContractDuration duration = durations[i];
                options.Add(new FloatMenuOption(ContractDurationLabel(duration), delegate
                {
                    selectedContractDuration = duration;
                }));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void TryStartForwardBaseConstructionContract(float credit, float distance)
        {
            string connectionFailure = telegraphTable.TryGetComp<CompTelegraphTable>()?.TransmissionFailure(SelectedMilitaryFaction());
            if (connectionFailure != null)
            {
                Messages.Message(connectionFailure, MessageTypeDefOf.RejectInput);
                return;
            }
            if (selectedForwardBaseTile < 0)
            {
                Messages.Message("HD_TelegraphTable_ForwardBase_NoLocation".Translate(), telegraphTable, MessageTypeDefOf.RejectInput);
                return;
            }

            StringBuilder reason = new StringBuilder();
            if (!TileFinder.IsValidTileForNewSettlement(selectedForwardBaseTile, reason, false))
            {
                Messages.Message("HD_TelegraphTable_ForwardBase_CannotBuildHere".Translate(reason.ToString()), telegraphTable, MessageTypeDefOf.RejectInput);
                return;
            }

            if (Find.WorldObjects.AnyWorldObjectAt(selectedForwardBaseTile))
            {
                Messages.Message("HD_TelegraphTable_ForwardBase_TileOccupied".Translate(), telegraphTable, MessageTypeDefOf.RejectInput);
                return;
            }

            CompTelegraphTable telegraphComp = telegraphTable.TryGetComp<CompTelegraphTable>();
            if (telegraphComp?.HasTransmissionCapacity() != true)
            {
                Messages.Message("HD_TelegraphTable_ActionNeedsPrimaryCell".Translate(), telegraphTable, MessageTypeDefOf.RejectInput);
                return;
            }

            WorldObjectDef constructionDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail("HD_ForwardBaseConstruction");
            if (constructionDef == null)
            {
                Messages.Message("HD_TelegraphTable_ForwardBase_ContractFailed".Translate(), telegraphTable, MessageTypeDefOf.RejectInput);
                return;
            }

            HelodForwardBaseConstruction construction = WorldObjectMaker.MakeWorldObject(constructionDef) as HelodForwardBaseConstruction;
            if (construction == null)
            {
                Messages.Message("HD_TelegraphTable_ForwardBase_ContractFailed".Translate(), telegraphTable, MessageTypeDefOf.RejectInput);
                return;
            }

            construction.Tile = selectedForwardBaseTile;
            Faction selectedFaction = SelectedMilitaryFaction();
            construction.SetFaction(selectedFaction ?? Faction.OfPlayer);
            int constructionDays = HelodForwardBaseServiceUtility.ConstructionDaysFor(selectedFaction);
            construction.StartConstruction(GenDate.TicksPerDay * constructionDays);
            construction.SetContractInfo(BuildForwardBaseContractInfo(credit, distance));
            construction.SetBaseKind(selectedForwardBaseKind);
            construction.SetContractServices(SelectedServices(), SelectedServiceUnitCounts());
            construction.ConfigureContract(ToForwardBaseCostKind(selectedContractCostKind), ContractDurationDays(selectedContractDuration), credit);
            Find.WorldObjects.Add(construction);
            telegraphComp.TryTransmit();
            Messages.Message("HD_TelegraphTable_ForwardBase_ConstructionStarted".Translate(constructionDays), construction, MessageTypeDefOf.PositiveEvent);
            Close();
        }

        private string BuildForwardBaseContractInfo(float credit, float distance)
        {
            List<string> lines = new List<string>();
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_Title".Translate().ToString());
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoLocation".Translate(selectedForwardBaseTile, distance.ToString("F0")).ToString());
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoFaction".Translate(SelectedMilitaryFactionLabel()).ToString());
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoBase".Translate(ForwardBaseKindLabel(selectedForwardBaseKind)).ToString());
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoCostKind".Translate(ContractCostKindLabel(selectedContractCostKind)).ToString());
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoDuration".Translate(ContractDurationLabel(selectedContractDuration)).ToString());
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoServices".Translate(SelectedServiceSummary()).ToString());
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoServiceUnit".Translate(HelodForwardBaseServiceUtility.ServiceBillingPeriodDays).ToString());
            if (selectedContractCostKind != ContractCostKind.FFP)
            {
                lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoCredit".Translate(credit.ToString("F0")).ToString());
            }
            lines.Add("HD_TelegraphTable_ForwardBaseContracts_InfoAmount".Translate(
                ContractAmountLabel(selectedContractCostKind),
                FormatContractValue(EstimateForwardBaseCost(credit, distance))
            ).ToString());

            return string.Join("\n", lines.ToArray());
        }

        private List<WorldObject> ForwardBaseContractObjects()
        {
            List<WorldObject> contracts = new List<WorldObject>();
            if (Find.WorldObjects?.AllWorldObjects == null)
            {
                return contracts;
            }

            for (int i = 0; i < Find.WorldObjects.AllWorldObjects.Count; i++)
            {
                WorldObject worldObject = Find.WorldObjects.AllWorldObjects[i];
                if ((worldObject is HelodForwardBaseConstruction || worldObject is HelodForwardBase) && worldObject.Faction == SelectedMilitaryFaction())
                {
                    contracts.Add(worldObject);
                }
            }

            contracts.Sort((a, b) => a.Tile.tileId.CompareTo(b.Tile.tileId));
            return contracts;
        }

        private static string ForwardBaseContractStatus(WorldObject worldObject)
        {
            HelodForwardBaseConstruction construction = worldObject as HelodForwardBaseConstruction;
            if (construction != null)
            {
                int ticksLeft = Mathf.Max(0, construction.CompleteTick - Find.TickManager.TicksGame);
                return "HD_TelegraphTable_ForwardBaseContracts_StatusConstruction".Translate(ticksLeft.ToStringTicksToPeriod()).ToString();
            }

            return "HD_TelegraphTable_ForwardBaseContracts_StatusComplete".Translate().ToString();
        }

        private static string ForwardBaseContractInfo(WorldObject worldObject)
        {
            HelodForwardBaseConstruction construction = worldObject as HelodForwardBaseConstruction;
            if (construction != null && !construction.ContractInfo.NullOrEmpty())
            {
                return construction.ContractInfo;
            }

            HelodForwardBase forwardBase = worldObject as HelodForwardBase;
            if (forwardBase != null && !forwardBase.ContractInfo.NullOrEmpty())
            {
                return forwardBase.ContractInfo;
            }

            return string.Format("HD_TelegraphTable_ForwardBaseContracts_InfoFallback".Translate().ToString(), worldObject.LabelCap, worldObject.Tile);
        }

        private void BeginForwardBaseTileTargeting()
        {
            ForwardBaseKind baseKind = selectedForwardBaseKind;
            ContractCostKind costKind = selectedContractCostKind;
            ContractDuration duration = selectedContractDuration;
            bool[] selectedServices = SelectedServiceFlags();
            int[] selectedServiceUnitCounts = SelectedServiceUnitCounts();

            Close(false);
            if (telegraphTable?.Map != null)
            {
                CameraJumper.TryJump(new GlobalTargetInfo(telegraphTable.Map.Tile));
            }

            Find.WorldTargeter.BeginTargeting(delegate(GlobalTargetInfo target)
            {
                if (target.Tile < 0)
                {
                    Messages.Message("HD_TelegraphTable_ForwardBase_InvalidLocation".Translate(), MessageTypeDefOf.RejectInput);
                    ReopenForwardBaseContract(baseKind, costKind, duration, selectedForwardBaseTile, selectedServices, selectedServiceUnitCounts);
                    return false;
                }

                ReopenForwardBaseContract(baseKind, costKind, duration, target.Tile, selectedServices, selectedServiceUnitCounts);
                return true;
            }, true);
        }

        private void ReopenForwardBaseContract(ForwardBaseKind baseKind, ContractCostKind costKind, ContractDuration duration, int tile, bool[] selectedServices, int[] serviceUnitCounts)
        {
            TelegraphCompany company = SelectedCompany;
            Dialog_TelegraphTable dialog = new Dialog_TelegraphTable(telegraphTable, operatorPawn)
            {
                SelectedCompany = company,
                selectedMilitaryActivity = MilitaryActivity.ForwardBaseContract,
                selectedForwardBaseKind = baseKind,
                selectedContractCostKind = costKind,
                selectedContractDuration = duration,
                selectedForwardBaseTile = tile
            };
            dialog.doWindowBackground = false;
            dialog.doCloseX = false;
            dialog.closeOnClickedOutside = false;
            dialog.windowRect.size = ContractWindowSize.ToGame();
            dialog.ApplySelectedServiceFlags(selectedServices);
            dialog.ApplySelectedServiceUnitCounts(serviceUnitCounts);
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            Find.WindowStack.Add(dialog);
        }

        private int FfpServiceUnitCount(ForwardBaseService service)
        {
            int units;
            if (!ffpServiceUnitCounts.TryGetValue(service, out units))
            {
                units = HelodForwardBaseServiceUtility.DefaultFfpUnits(service);
                ffpServiceUnitCounts[service] = units;
            }

            return Mathf.Clamp(units, 1, 999999);
        }

        private string FfpServiceUnitBuffer(ForwardBaseService service)
        {
            string buffer;
            if (!ffpServiceUnitBuffers.TryGetValue(service, out buffer))
            {
                buffer = FfpServiceUnitCount(service).ToString();
                ffpServiceUnitBuffers[service] = buffer;
            }

            return buffer;
        }

        private static string ForwardBaseKindLabel(ForwardBaseKind kind)
        {
            return ("HD_TelegraphTable_ForwardBase_Kind_" + kind).Translate();
        }

        private static string ContractCostKindLabel(ContractCostKind kind)
        {
            return ("HD_TelegraphTable_ForwardBase_Cost_" + kind).Translate();
        }

        private static string ContractAmountLabel(ContractCostKind kind)
        {
            switch (kind)
            {
                case ContractCostKind.FFP:
                    return "HD_TelegraphTable_ForwardBase_FixedPrice".Translate().ToString();
                case ContractCostKind.CostReimbursement:
                    return "HD_TelegraphTable_ForwardBase_ReimbursableEstimate".Translate().ToString();
                default:
                    return "HD_TelegraphTable_ForwardBase_EstimatedCost".Translate().ToString();
            }
        }

        private static string ContractDurationLabel(ContractDuration duration)
        {
            return "HD_TelegraphTable_ForwardBase_DurationDays".Translate(ContractDurationDays(duration)).ToString();
        }

        private static string ForwardBaseServiceLabel(ForwardBaseService service)
        {
            return ("HD_TelegraphTable_ForwardBase_Service_" + service).Translate();
        }

        private static string ForwardBaseServiceTypeLabel(ForwardBaseServiceType type)
        {
            return ("HD_TelegraphTable_ForwardBase_ServiceType_" + type).Translate();
        }

        private void EnsureForwardBaseSelectionCredit(float credit)
        {
            if (credit < RequiredCredit(selectedForwardBaseKind))
            {
                selectedForwardBaseKind = credit >= RequiredCredit(ForwardBaseKind.FB) ? ForwardBaseKind.FB : ForwardBaseKind.PB;
            }

            if (credit < RequiredCredit(selectedContractCostKind))
            {
                selectedContractCostKind = ContractCostKind.FFP;
            }

            for (int i = 0; i < AllForwardBaseServices.Length; i++)
            {
                ForwardBaseService service = AllForwardBaseServices[i];
                if (!HelodHelicopterSupport.ProviderAllows(SelectedMilitaryFaction(), service) || credit < RequiredCredit(service) || !IsServiceAvailableForBase(selectedForwardBaseKind, service))
                {
                    SetServiceSelected(service, false);
                }
            }

            if (!includeArtillery155mmSupport)
            {
                includeW48Support = false;
            }
            if (!includeHimarsSupport)
            {
                includeHimarsAtacmsSupport = false;
                includeHimarsChemicalSupport = false;
            }
            // One artillery system: keep the first picked.
            bool kept = false;
            for (int i = 0; i < ArtillerySystems.Length; i++)
            {
                if (!IsServiceSelected(ArtillerySystems[i])) continue;
                if (kept) SetServiceSelected(ArtillerySystems[i], false);
                kept = true;
            }
        }

        private string SelectedServiceSummary()
        {
            List<string> services = new List<string>();
            for (int i = 0; i < AllForwardBaseServices.Length; i++)
            {
                ForwardBaseService service = AllForwardBaseServices[i];
                if (IsServiceSelected(service))
                {
                    services.Add(selectedContractCostKind == ContractCostKind.FFP
                        ? (HelodForwardBaseServiceUtility.IsAmmunitionSupport(service) ? "HD_TelegraphTable_ForwardBase_ServiceRoundCount" : "HD_TelegraphTable_ForwardBase_ServiceUnitCount").Translate(
                            ForwardBaseServiceLabel(service),
                            FfpServiceUnitCount(service)).ToString()
                        : ForwardBaseServiceLabel(service));
                }
            }

            return services.Count == 0 ? "HD_TelegraphTable_ForwardBase_Service_None".Translate().ToString() : string.Join(", ", services.ToArray());
        }

        private List<ForwardBaseService> SelectedServices()
        {
            List<ForwardBaseService> services = new List<ForwardBaseService>();
            for (int i = 0; i < AllForwardBaseServices.Length; i++)
            {
                ForwardBaseService service = AllForwardBaseServices[i];
                if (IsServiceSelected(service))
                {
                    services.Add(service);
                }
            }

            return services;
        }

        private int[] SelectedServiceUnitCounts()
        {
            int[] counts = new int[AllForwardBaseServices.Length];
            for (int i = 0; i < AllForwardBaseServices.Length; i++)
            {
                counts[i] = FfpServiceUnitCount(AllForwardBaseServices[i]);
            }

            return counts;
        }

        // FFP bundles ten calls per service per 30 days; price them at 60% of ten reimbursed calls.
        private const float FfpServicePackageDiscount = 0.6f;

        private float EstimateForwardBaseCost(float credit, float distance)
        {
            float baseCost = BaseCost(selectedForwardBaseKind);
            float serviceCost = SelectedServiceCost();

            float contractMultiplier = ContractCostMultiplier(selectedContractCostKind);
            float durationMultiplier = ContractDurationMultiplier(selectedContractCostKind, selectedContractDuration);
            float servicePeriods = ServiceBillingPeriodCount(selectedContractDuration);
            float distanceMultiplier = 1f + Mathf.Clamp01(distance / MaxForwardBaseDistance) * 0.25f;
            float creditMultiplier = Mathf.Lerp(1.20f, 0.82f, Mathf.InverseLerp(100f, 3500f, credit));
            float contractBase = baseCost * contractMultiplier * durationMultiplier;
            float services = selectedContractCostKind == ContractCostKind.CostReimbursement ? 0f : serviceCost * servicePeriods * FfpServicePackageDiscount;
            float factionDiscount = HelodForwardBaseServiceUtility.ContractCostMultiplierFor(SelectedMilitaryFaction());
            return ContractSilverValue(Mathf.Max(1f, (contractBase + services) * distanceMultiplier * creditMultiplier * factionDiscount));
        }

        private static float ContractSilverValue(float sthalerValue)
        {
            return sthalerValue * SthalerSilverValue;
        }

        private static string FormatContractValue(float silverValue)
        {
            float sthalerValue = silverValue / SthalerSilverValue;
            return "HD_TelegraphTable_ForwardBase_SthalerAmount".Translate(sthalerValue.ToString("F0")).ToString();
        }

        private float SelectedServiceCost()
        {
            float serviceCost = 0f;
            for (int i = 0; i < AllForwardBaseServices.Length; i++)
            {
                ForwardBaseService service = AllForwardBaseServices[i];
                if (IsServiceSelected(service))
                {
                    serviceCost += ServiceCost(service);
                }
            }

            return serviceCost;
        }

        private bool[] SelectedServiceFlags()
        {
            return new[]
            {
                includeInfantryMortarSupport,
                includeInfantryDeployment,
                includeLogisticsFreshFood,
                includeLogisticsPreservedFood,
                includeLogisticsMedicalSupplies,
                includeLogisticsWeapons,
                includeCloseAirSupport,
                includeInfantrySniperSupport,
                includeArtillery105mmSupport,
                includeArtillery155mmSupport,
                includeW48Support,
                includeHelicopterQRF,
                includeHelicopterMedevac,
                includeHimarsSupport,
                includeHimarsAtacmsSupport,
                includeHimarsChemicalSupport
            };
        }

        private void ApplySelectedServiceFlags(bool[] flags)
        {
            if (flags == null || flags.Length < 7)
            {
                return;
            }

            includeInfantryMortarSupport = flags[0];
            includeInfantryDeployment = flags[1];
            includeLogisticsFreshFood = flags[2];
            includeLogisticsPreservedFood = flags[3];
            includeLogisticsMedicalSupplies = flags[4];
            includeLogisticsWeapons = flags[5];
            includeCloseAirSupport = flags[6];
            includeInfantrySniperSupport = flags.Length > 7 && flags[7];
            includeArtillery105mmSupport = flags.Length > 8 && flags[8];
            includeArtillery155mmSupport = flags.Length > 9 && flags[9];
            includeW48Support = flags.Length > 10 && flags[10];
            includeHelicopterQRF = flags.Length > 11 && flags[11];
            includeHelicopterMedevac = flags.Length > 12 && flags[12];
            includeHimarsSupport = flags.Length > 13 && flags[13];
            includeHimarsAtacmsSupport = flags.Length > 14 && flags[14];
            includeHimarsChemicalSupport = flags.Length > 15 && flags[15];
        }

        private void ApplySelectedServiceUnitCounts(int[] counts)
        {
            if (counts == null)
            {
                return;
            }

            for (int i = 0; i < AllForwardBaseServices.Length && i < counts.Length; i++)
            {
                int units = Mathf.Clamp(counts[i], 1, 999999);
                ForwardBaseService service = AllForwardBaseServices[i];
                ffpServiceUnitCounts[service] = units;
                ffpServiceUnitBuffers[service] = units.ToString();
            }
        }

        private bool IsServiceSelected(ForwardBaseService service)
        {
            if (!HelodHelicopterSupport.ProviderAllows(SelectedMilitaryFaction(), service)) return false;
            switch (service)
            {
                case ForwardBaseService.HelicopterQRF: return includeHelicopterQRF;
                case ForwardBaseService.HelicopterMedevac: return includeHelicopterMedevac;
                case ForwardBaseService.InfantryMortarSupport:
                    return includeInfantryMortarSupport;
                case ForwardBaseService.InfantrySniperSupport:
                    return includeInfantrySniperSupport;
                case ForwardBaseService.InfantryDeployment:
                    return includeInfantryDeployment;
                case ForwardBaseService.LogisticsFreshFood:
                    return includeLogisticsFreshFood;
                case ForwardBaseService.LogisticsPreservedFood:
                    return includeLogisticsPreservedFood;
                case ForwardBaseService.LogisticsMedicalSupplies:
                    return includeLogisticsMedicalSupplies;
                case ForwardBaseService.LogisticsWeapons:
                    return includeLogisticsWeapons;
                case ForwardBaseService.CloseAirSupport:
                    return includeCloseAirSupport;
                case ForwardBaseService.Artillery105mmSupport:
                    return includeArtillery105mmSupport;
                case ForwardBaseService.Artillery155mmSupport:
                    return includeArtillery155mmSupport;
                case ForwardBaseService.W48Support:
                    return includeW48Support;
                case ForwardBaseService.HimarsSupport:
                    return includeHimarsSupport;
                case ForwardBaseService.HimarsAtacmsSupport:
                    return includeHimarsAtacmsSupport;
                case ForwardBaseService.HimarsChemicalSupport:
                    return includeHimarsChemicalSupport;
                default:
                    return false;
            }
        }

        private void SetServiceSelected(ForwardBaseService service, bool selected)
        {
            // Picking one artillery system drops the others (and what rides on their guns).
            if (selected && System.Array.IndexOf(ArtillerySystems, service) >= 0 && !IsServiceSelected(service))
            {
                for (int i = 0; i < ArtillerySystems.Length; i++)
                {
                    if (ArtillerySystems[i] != service) SetServiceSelected(ArtillerySystems[i], false);
                }
            }
            switch (service)
            {
                case ForwardBaseService.HelicopterQRF: includeHelicopterQRF = selected; break;
                case ForwardBaseService.HelicopterMedevac: includeHelicopterMedevac = selected; break;
                case ForwardBaseService.InfantryMortarSupport:
                    includeInfantryMortarSupport = selected;
                    break;
                case ForwardBaseService.InfantrySniperSupport:
                    includeInfantrySniperSupport = selected;
                    break;
                case ForwardBaseService.InfantryDeployment:
                    includeInfantryDeployment = selected;
                    break;
                case ForwardBaseService.LogisticsFreshFood:
                    includeLogisticsFreshFood = selected;
                    break;
                case ForwardBaseService.LogisticsPreservedFood:
                    includeLogisticsPreservedFood = selected;
                    break;
                case ForwardBaseService.LogisticsMedicalSupplies:
                    includeLogisticsMedicalSupplies = selected;
                    break;
                case ForwardBaseService.LogisticsWeapons:
                    includeLogisticsWeapons = selected;
                    break;
                case ForwardBaseService.CloseAirSupport:
                    includeCloseAirSupport = selected;
                    break;
                case ForwardBaseService.Artillery105mmSupport:
                    includeArtillery105mmSupport = selected;
                    break;
                case ForwardBaseService.Artillery155mmSupport:
                    includeArtillery155mmSupport = selected;
                    if (!selected)
                    {
                        includeW48Support = false;
                    }
                    break;
                case ForwardBaseService.W48Support:
                    includeW48Support = selected;
                    break;
                case ForwardBaseService.HimarsSupport:
                    includeHimarsSupport = selected;
                    if (!selected)
                    {
                        includeHimarsAtacmsSupport = false;
                        includeHimarsChemicalSupport = false;
                    }
                    break;
                case ForwardBaseService.HimarsAtacmsSupport:
                    includeHimarsAtacmsSupport = selected;
                    break;
                case ForwardBaseService.HimarsChemicalSupport:
                    includeHimarsChemicalSupport = selected;
                    break;
            }
        }

        private static float MilitaryCredit(Map map, Faction faction)
        {
            float wealth = Mathf.Max(0f, map?.wealthWatcher?.WealthTotal ?? 0f);
            float wealthCredit = Mathf.Sqrt(Mathf.Max(wealth, 1f)) * 16f;
            float goodwillCredit = MilitaryGoodwill(faction) * 7f;
            float total = Mathf.Max(100f, wealthCredit + goodwillCredit);
            if (HelodForwardBaseServiceUtility.IsLowFaction(faction)) total *= 1.25f;
            return total;
        }

        private static int MilitaryGoodwill(Faction faction)
        {
            return faction?.PlayerGoodwill ?? 0;
        }

        private static float NearestMilitarySettlementDistance(int tile, Faction faction)
        {
            if (tile < 0 || faction == null || Find.WorldObjects?.Settlements == null || Find.WorldGrid == null)
            {
                return MaxForwardBaseDistance;
            }

            float nearest = MaxForwardBaseDistance;
            foreach (Settlement settlement in Find.WorldObjects.Settlements)
            {
                if (settlement?.Faction != faction || settlement.Destroyed)
                {
                    continue;
                }

                float distance = Find.WorldGrid.ApproxDistanceInTiles(tile, settlement.Tile);
                nearest = Mathf.Min(nearest, distance);
            }

            return nearest;
        }

        private static float RequiredCredit(ForwardBaseKind kind)
        {
            switch (kind)
            {
                case ForwardBaseKind.FB:
                    return 450f;
                case ForwardBaseKind.COP:
                    return 950f;
                case ForwardBaseKind.FOB:
                    return 1700f;
                default:
                    return 100f;
            }
        }

        private static float RequiredCredit(ContractCostKind kind)
        {
            switch (kind)
            {
                case ContractCostKind.CostReimbursement:
                    return 700f;
                default:
                    return 100f;
            }
        }

        private static float RequiredCredit(ForwardBaseService service)
        {
            switch (service)
            {
                case ForwardBaseService.InfantryDeployment:
                    return 350f;
                case ForwardBaseService.LogisticsFreshFood:
                    return 450f;
                case ForwardBaseService.LogisticsPreservedFood:
                    return 520f;
                case ForwardBaseService.LogisticsMedicalSupplies:
                    return 650f;
                case ForwardBaseService.LogisticsWeapons:
                    return 900f;
                case ForwardBaseService.CloseAirSupport:
                    return 1800f;
                case ForwardBaseService.Artillery105mmSupport:
                    return 900f;
                case ForwardBaseService.Artillery155mmSupport:
                    return 1500f;
                case ForwardBaseService.W48Support:
                    return 2000f;
                case ForwardBaseService.HimarsSupport:
                    return 1700f;
                case ForwardBaseService.HimarsAtacmsSupport:
                    return 2200f;
                case ForwardBaseService.HimarsChemicalSupport:
                    return 2000f;
                default:
                    return 250f;
            }
        }

        private static int ForwardBaseServiceLevel(ForwardBaseService service)
        {
            switch (service)
            {
                case ForwardBaseService.InfantryDeployment:
                case ForwardBaseService.LogisticsMedicalSupplies:
                    return 2;
                case ForwardBaseService.LogisticsWeapons:
                case ForwardBaseService.CloseAirSupport:
                case ForwardBaseService.Artillery155mmSupport:
                case ForwardBaseService.HimarsSupport:
                    return 3;
                case ForwardBaseService.W48Support:
                case ForwardBaseService.HimarsAtacmsSupport:
                case ForwardBaseService.HimarsChemicalSupport:
                    return 4;
                case ForwardBaseService.Artillery105mmSupport:
                    return 2;
                default:
                    return 1;
            }
        }

        private static ForwardBaseServiceType ForwardBaseServiceTypeOf(ForwardBaseService service)
        {
            switch (service)
            {
                case ForwardBaseService.InfantryMortarSupport:
                case ForwardBaseService.InfantrySniperSupport:
                case ForwardBaseService.InfantryDeployment:
                    return ForwardBaseServiceType.Infantry;
                case ForwardBaseService.LogisticsFreshFood:
                case ForwardBaseService.LogisticsPreservedFood:
                case ForwardBaseService.LogisticsMedicalSupplies:
                case ForwardBaseService.LogisticsWeapons:
                    return ForwardBaseServiceType.Logistics;
                case ForwardBaseService.HelicopterQRF:
                case ForwardBaseService.HelicopterMedevac:
                case ForwardBaseService.CloseAirSupport:
                    return ForwardBaseServiceType.AirForce;
                default:
                    return ForwardBaseServiceType.Artillery;
            }
        }

        private static bool BaseAllowsServiceType(ForwardBaseKind baseKind, ForwardBaseServiceType type)
        {
            switch (baseKind)
            {
                case ForwardBaseKind.PB:
                    return type == ForwardBaseServiceType.Infantry;
                case ForwardBaseKind.FB:
                    return type == ForwardBaseServiceType.Artillery;
                case ForwardBaseKind.COP:
                    return type == ForwardBaseServiceType.Artillery || type == ForwardBaseServiceType.Infantry || type == ForwardBaseServiceType.Logistics;
                case ForwardBaseKind.FOB:
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsServiceAvailableForBase(ForwardBaseKind baseKind, ForwardBaseService service)
        {
            switch (baseKind)
            {
                case ForwardBaseKind.PB:
                    return service == ForwardBaseService.InfantryMortarSupport
                        || service == ForwardBaseService.InfantrySniperSupport;
                case ForwardBaseKind.FB:
                    return ForwardBaseServiceTypeOf(service) == ForwardBaseServiceType.Artillery;
                case ForwardBaseKind.COP:
                    return ForwardBaseServiceTypeOf(service) == ForwardBaseServiceType.Artillery
                        || ForwardBaseServiceTypeOf(service) == ForwardBaseServiceType.Infantry
                        || service == ForwardBaseService.LogisticsFreshFood
                        || service == ForwardBaseService.LogisticsPreservedFood
                        || service == ForwardBaseService.LogisticsMedicalSupplies;
                case ForwardBaseKind.FOB:
                    return true;
                default:
                    return false;
            }
        }

        private static float BaseCost(ForwardBaseKind kind)
        {
            switch (kind)
            {
                case ForwardBaseKind.FB:
                    return 400f;
                case ForwardBaseKind.COP:
                    return 750f;
                case ForwardBaseKind.FOB:
                    return 1400f;
                default:
                    return 200f;
            }
        }

        private static float ContractCostMultiplier(ContractCostKind kind)
        {
            switch (kind)
            {
                case ContractCostKind.CostReimbursement:
                    return 0.05f;
                default:
                    return 1f;
            }
        }

        private static int ContractDurationDays(ContractDuration duration)
        {
            switch (duration)
            {
                case ContractDuration.Days60:
                    return 60;
                case ContractDuration.Days120:
                    return 120;
                case ContractDuration.Days240:
                    return 240;
                default:
                    return 30;
            }
        }

        private static float ContractDurationMultiplier(ContractCostKind kind, ContractDuration duration)
        {
            float durationFactor = Mathf.Max(1f, ContractDurationDays(duration) / 30f);
            switch (kind)
            {
                case ContractCostKind.FFP:
                    return Mathf.Pow(durationFactor, 0.72f);
                case ContractCostKind.CostReimbursement:
                    return 1f + (durationFactor - 1f) * 0.04f;
                default:
                    return 1f;
            }
        }

        private static float ServiceBillingPeriodCount(ContractDuration duration)
        {
            return Mathf.CeilToInt(ContractDurationDays(duration) / (float)HelodForwardBaseServiceUtility.ServiceBillingPeriodDays);
        }

        private static float ServiceCost(ForwardBaseService service)
        {
            return HelodForwardBaseServiceUtility.ServiceBaseCost(service);
        }

        private static HelodForwardBaseCostKind ToForwardBaseCostKind(ContractCostKind kind)
        {
            switch (kind)
            {
                case ContractCostKind.CostReimbursement:
                    return HelodForwardBaseCostKind.CostReimbursement;
                default:
                    return HelodForwardBaseCostKind.FFP;
            }
        }

        internal static void OpenVanguardContractForm(Thing telegraphTable, Pawn operatorPawn)
        {
            var dialog = new Dialog_TelegraphTable(telegraphTable, operatorPawn)
            {
                SelectedCompany = TelegraphCompany.VanguardExpeditionary,
                selectedMilitaryActivity = MilitaryActivity.ForwardBaseContract
            };
            dialog.windowRect.size = ContractWindowSize.ToGame();
            dialog.doWindowBackground = false;
            dialog.doCloseX = false;
            dialog.closeOnClickedOutside = false;
            dialog.StartContractEntranceAnimation();
            Find.WindowStack.Add(dialog);
        }

        internal static void OpenForwardBaseContractViewer(WorldObject contract)
        {
            if (contract == null) return;
            Find.WindowStack.Add(new ForwardBaseContractViewer(contract, ForwardBaseContractInfo(contract)));
        }

        internal static string GetForwardBaseContractStatus(WorldObject contract) => ForwardBaseContractStatus(contract);

        internal static float GetMilitaryCredit(Map map, Faction faction) => MilitaryCredit(map, faction);

        private sealed class ForwardBaseContractViewer : Window
        {
            private readonly WorldObject contract;
            private readonly string contractInfo;

            public override UnityEngine.Vector2 InitialSize => ContractViewerWindowSize.ToGame();

            public ForwardBaseContractViewer(WorldObject contract, string contractInfo)
            {
                this.contract = contract;
                this.contractInfo = contractInfo ?? string.Empty;
                doCloseX = false;
                closeOnClickedOutside = false;
                absorbInputAroundWindow = true;
                doWindowBackground = false;
                draggable = true;
            }

            public override void DoWindowContents(UnityEngine.Rect gameRect)
            {
                Rect inRect = gameRect.ToNative();
                float pageWidth = 740f;
                float pageHeight = pageWidth * (297f / 210f);
                float noteWidth = 120f;
                float noteOverlap = 26f;
                float compositionWidth = pageWidth + noteWidth - noteOverlap;
                Rect paper = new Rect((inRect.width - compositionWidth) * 0.5f, 14f, pageWidth, pageHeight);
                ContractPaper.Sheet(paper);
                Rect content = UiMath.Inset(paper, 34f);
                Faction faction = contract?.Faction;
                float y = content.y;

                GUI.color = ContractPaper.Ink.ToGame();
                Texture2D logo = Dialog_TelegraphTable.ProviderLogo(faction);
                if (logo != null)
                {
                    GUI.color = Color.white.ToGame();
                    Widgets.DrawTextureFitted((new Rect(content.x, y, 88f, 88f)).ToGame(), logo, 0.9f);
                    GUI.color = ContractPaper.Ink.ToGame();
                }

                Text.Font = GameFont.Medium;
                Widgets.Label((new Rect(content.x + 106f, y + 3f, content.width - 260f, 30f)).ToGame(), Dialog_TelegraphTable.ProviderCompanyName(faction));
                Text.Font = GameFont.Small;
                Widgets.Label((new Rect(content.x + 106f, y + 38f, content.width - 260f, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_Title".Translate());
                Widgets.Label((new Rect(content.x + 106f, y + 61f, content.width - 260f, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_RecordSubtitle".Translate());
                Widgets.Label((new Rect(content.xMax - 170f, y + 8f, 170f, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_RecordLabel".Translate());
                Widgets.Label((new Rect(content.xMax - 170f, y + 34f, 170f, 22f)).ToGame(), contract?.LabelCap ?? "HD_TelegraphTable_ForwardBaseDoc_UnknownContract".Translate().ToString());
                y += 100f;
                ContractPaper.Solid(content.x, y, content.width, 2f, ContractPaper.Rule);
                ContractPaper.Solid(content.x, y + 5f, content.width, 1f, ContractPaper.Rule);
                y += 20f;

                Widgets.Label((new Rect(content.x, y, content.width, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_Provider".Translate());
                y += 24f;
                Widgets.Label((new Rect(content.x + 12f, y, content.width - 12f, 24f)).ToGame(), Dialog_TelegraphTable.ProviderCompanyName(faction) + "  /  " + (faction?.Name ?? "HD_TelegraphTable_ForwardBaseDoc_UnknownFaction".Translate().ToString()));
                y += 36f;
                Widgets.Label((new Rect(content.x, y, content.width, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_Status".Translate());
                y += 24f;
                Widgets.Label((new Rect(content.x + 12f, y, content.width - 12f, 24f)).ToGame(), Dialog_TelegraphTable.ForwardBaseContractStatus(contract));
                y += 42f;
                Widgets.DrawLineHorizontal(content.x, y, content.width);
                y += 18f;
                Widgets.Label((new Rect(content.x, y, content.width, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_ContractTerms".Translate());
                y += 30f;
                GUI.color = ContractPaper.Ink.ToGame();
                float infoHeight = Mathf.Max(22f, Text.CalcHeight(contractInfo, content.width));
                Rect termsRect = new Rect(content.x, y, content.width, infoHeight + 16f);
                ContractPaper.Outline(termsRect, 1f, ContractPaper.Rule);
                Widgets.Label((UiMath.Inset(termsRect, 8f)).ToGame(), contractInfo);

                // The note is stuck over the sheet's right edge rather than floating beside it.
                Rect noteRect = new Rect(paper.xMax - noteOverlap, paper.y + 176f, noteWidth, 126f);
                Widgets.DrawBoxSolid(noteRect.ToGame(), (new Color(1f, 0.93f, 0.45f)).ToGame());
                Widgets.DrawBox(noteRect.ToGame());
                Text.Font = GameFont.Medium;
                Widgets.Label((new Rect(noteRect.x + 10f, noteRect.y + 10f, noteRect.width - 20f, 24f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_Note".Translate());
                Text.Font = GameFont.Small;
                Widgets.Label((new Rect(noteRect.x + 10f, noteRect.y + 42f, noteRect.width - 20f, 22f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_TimeRemaining".Translate());
                Widgets.Label((new Rect(noteRect.x + 10f, noteRect.y + 68f, noteRect.width - 20f, 42f)).ToGame(), RemainingContractTime());

                if (ContractPaper.CloseMark(paper))
                {
                    Close();
                }
                GUI.color = Color.white.ToGame();
            }

            private string RemainingContractTime()
            {
                int ticksLeft = 0;
                HelodForwardBaseConstruction construction = contract as HelodForwardBaseConstruction;
                if (construction != null)
                {
                    ticksLeft = construction.CompleteTick - (Find.TickManager?.TicksGame ?? 0);
                }
                else
                {
                    HelodForwardBase forwardBase = contract as HelodForwardBase;
                    if (forwardBase != null)
                    {
                        ticksLeft = forwardBase.ContractEndTick - (Find.TickManager?.TicksGame ?? 0);
                    }
                }

                return ticksLeft > 0 ? ticksLeft.ToStringTicksToPeriod() : "HD_TelegraphTable_ForwardBaseDoc_Completed".Translate().ToString();
            }
        }

        private sealed class ContractDocumentSurface
        {
            private const float BottomMargin = 40f;
            private float contentHeight = 1046f;

            // The sheet is as tall as the last frame's content plus a bottom margin.
            public Rect Begin(Rect windowRect)
            {
                float pageWidth = Mathf.Min(740f, windowRect.width - 28f);
                return new Rect((windowRect.width - pageWidth) * 0.5f, 0f, pageWidth, contentHeight);
            }

            public void End(Rect paper, float contentBottom)
            {
                contentHeight = contentBottom - paper.y + BottomMargin;
            }

            public float WindowHeight(Rect paper, float windowMargin) => paper.height + windowMargin * 2f;
        }

        private class ForwardBaseServiceEditor : Window
        {
            private readonly Dialog_TelegraphTable owner;
            private Vector2 scrollPosition;

            public override UnityEngine.Vector2 InitialSize => (new Vector2(720f, 680f)).ToGame();

            public ForwardBaseServiceEditor(Dialog_TelegraphTable owner)
            {
                this.owner = owner;
                doCloseX = true;
                closeOnClickedOutside = false;
                absorbInputAroundWindow = true;
                doWindowBackground = false;
            }

            public override void DoWindowContents(UnityEngine.Rect gameRect)
            {
                Rect inRect = gameRect.ToNative();
                GUI.color = Color.white.ToGame();
                Text.Anchor = TextAnchor.UpperLeft;
                Widgets.DrawWindowBackground(inRect.ToGame());
                Text.Font = GameFont.Medium;
                Widgets.Label((new Rect(inRect.x + 16f, inRect.y + 12f, inRect.width - 32f, 30f)).ToGame(), "HD_TelegraphTable_ForwardBaseDoc_EditorTitle".Translate());
                Text.Font = GameFont.Small;
                float descriptionHeight = Dialog_TelegraphTable.DrawContractParagraph(new Rect(inRect.x + 16f, inRect.y + 45f, inRect.width - 32f, 60f), "HD_TelegraphTable_ForwardBaseDoc_EditorHelp".Translate());
                GUI.color = Color.white.ToGame();

                Rect listRect = new Rect(inRect.x + 16f, inRect.y + 52f + descriptionHeight, inRect.width - 32f, inRect.height - 68f - descriptionHeight);
                Rect viewRect = new Rect(0f, 0f, listRect.width - 18f, 820f);
                UnityEngine.Vector2 gameScroll4 = scrollPosition.ToGame();
                Widgets.BeginScrollView(listRect.ToGame(), ref gameScroll4, viewRect.ToGame());
                scrollPosition = gameScroll4.ToNative();
                float y = 0f;
                DrawServiceGroup(viewRect, ref y, ForwardBaseServiceType.Artillery, ArtilleryServices);
                DrawServiceGroup(viewRect, ref y, ForwardBaseServiceType.Infantry, InfantryServices);
                DrawServiceGroup(viewRect, ref y, ForwardBaseServiceType.AirForce, AirForceServices);
                DrawServiceGroup(viewRect, ref y, ForwardBaseServiceType.Logistics, LogisticsServices);
                Widgets.EndScrollView();
            }

            private void DrawServiceGroup(Rect viewRect, ref float y, ForwardBaseServiceType type, ForwardBaseService[] services)
            {
                GUI.color = Color.white.ToGame();
                Widgets.Label((new Rect(viewRect.x, y, viewRect.width, 24f)).ToGame(), Dialog_TelegraphTable.ForwardBaseServiceTypeLabel(type).ToUpperInvariant());
                y += 28f;
                if (type == ForwardBaseServiceType.Artillery)
                {
                    string note = "HD_TelegraphTable_ForwardBaseDoc_OneArtillerySystem".Translate(
                        HelodForwardBaseServiceUtility.ArtilleryGuns(owner.selectedForwardBaseKind),
                        HelodForwardBaseServiceUtility.HimarsLaunchers(owner.selectedForwardBaseKind),
                        HelodForwardBaseServiceUtility.HimarsCooldownTicks(owner.selectedForwardBaseKind).ToStringTicksToPeriod());
                    float noteHeight = Text.CalcHeight(note, viewRect.width - 12f);
                    GUI.color = (new Color(0.62f, 0.62f, 0.62f)).ToGame();
                    Widgets.Label((new Rect(viewRect.x + 6f, y, viewRect.width - 12f, noteHeight)).ToGame(), note);
                    GUI.color = Color.white.ToGame();
                    y += noteHeight + 6f;
                }
                float credit = Dialog_TelegraphTable.MilitaryCredit(owner.telegraphTable.Map, owner.SelectedMilitaryFaction());
                for (int i = 0; i < services.Length; i++)
                {
                    ForwardBaseService service = services[i];
                    bool available = HelodHelicopterSupport.ProviderAllows(owner.SelectedMilitaryFaction(), service)
                        && Dialog_TelegraphTable.IsServiceAvailableForBase(owner.selectedForwardBaseKind, service)
                        && credit >= Dialog_TelegraphTable.RequiredCredit(service)
                        && (service != ForwardBaseService.W48Support || owner.includeArtillery155mmSupport)
                        && ((service != ForwardBaseService.HimarsAtacmsSupport && service != ForwardBaseService.HimarsChemicalSupport)
                            || owner.includeHimarsSupport);
                    Rect row = new Rect(viewRect.x, y, viewRect.width, 32f);
                    if (!available)
                    {
                        GUI.color = (new Color(0.22f, 0.22f, 0.22f)).ToGame();
                        Widgets.Label((new Rect(row.x + 10f, row.y + 6f, row.width - 20f, 20f)).ToGame(), "- " + Dialog_TelegraphTable.ForwardBaseServiceLabel(service) + "  " + "HD_TelegraphTable_ForwardBaseDoc_Unavailable".Translate());
                        GUI.color = Color.white.ToGame();
                        y += 38f;
                        continue;
                    }

                    Widgets.DrawHighlightIfMouseover(row.ToGame());
                    float countWidth = owner.selectedContractCostKind == ContractCostKind.FFP ? 116f : 0f;
                    bool selected = owner.IsServiceSelected(service);
                    Rect checkRect = new Rect(row.x + 6f, row.y, row.width - countWidth - 12f, row.height);
                    Widgets.CheckboxLabeled(checkRect.ToGame(), Dialog_TelegraphTable.ForwardBaseServiceLabel(service), ref selected);
                    owner.SetServiceSelected(service, selected);

                    if (owner.selectedContractCostKind == ContractCostKind.FFP && owner.IsServiceSelected(service))
                    {
                        int units = owner.FfpServiceUnitCount(service);
                        string buffer = owner.FfpServiceUnitBuffer(service);
                        Widgets.Label((new Rect(row.xMax - countWidth, row.y + 6f, 60f, 20f)).ToGame(), (HelodForwardBaseServiceUtility.IsAmmunitionSupport(service) ? "HD_TelegraphTable_ForwardBaseDoc_PerThirtyRoundsShort" : "HD_TelegraphTable_ForwardBaseDoc_PerThirtyShort").Translate());
                        Widgets.TextFieldNumeric((new Rect(row.xMax - 48f, row.y + 3f, 48f, 26f)).ToGame(), ref units, ref buffer, 1, 999999);
                        owner.ffpServiceUnitCounts[service] = Mathf.Clamp(units, 1, 999999);
                        owner.ffpServiceUnitBuffers[service] = buffer;
                    }
                    GUI.color = Color.white.ToGame();
                    y += 38f;
                }
                GUI.color = Color.white.ToGame();
                y += 8f;
            }
        }

        private enum MilitaryActivity
        {
            None,
            ForwardBaseContract,
            ForwardBaseContracts
        }

        private enum ContractCostKind
        {
            FFP,
            CostReimbursement
        }

        private enum ContractDuration
        {
            Days30,
            Days60,
            Days120,
            Days240
        }

        private enum ForwardBaseServiceType
        {
            Artillery,
            Infantry,
            AirForce,
            Logistics
        }
    }
}
