using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helodrace.Economy;
using Helodrace.Economy.ProductionContracts;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Questlines
{
    /// <summary>
    /// Caravan delivery quest for Central Hardware Supply: spawns a nearby delivery point where the player's
    /// caravan drops off the requested hardware supplies.
    /// </summary>
    public sealed class QuestNode_Root_CaravanDelivery : QuestNode
    {
        public TelegraphCompany company = TelegraphCompany.CentralHardwareSupply;
        public List<ThingDefCountClass> requiredGoods = new List<ThingDefCountClass>();
        public IntRange tileDistance = new IntRange(3, 7);
        public int rewardSilver = 350;
        public float rewardTrust = 10f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        [MustTranslate] public string objective;

        protected override bool TestRunInt(Slate slate) => Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            slate.Set("goodsList", string.Join(", ", requiredGoods.Select(g => $"{g.thingDef.label} x{g.count}")));

            PlanetTile tile = PlanetTile.Invalid;
            if (home != null)
            {
                HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, tileDistance, out tile);
            }

            WorldObject_QuestDelivery target = null;
            if (tile.Valid)
            {
                WorldObjectDef woDef = DefDatabase<WorldObjectDef>.GetNamed("HD_HardwareDeliveryPoint");
                target = (WorldObject_QuestDelivery)WorldObjectMaker.MakeWorldObject(woDef);
                target.Tile = tile;
                target.SetFaction(GameComponent_HighContact.LowFaction);
                Find.WorldObjects.Add(target);
            }

            QuestPart_CaravanDelivery part = new QuestPart_CaravanDelivery
            {
                company = company,
                deliveryPoint = target,
                requiredGoods = requiredGoods.ToList(),
                rewardSilver = rewardSilver,
                rewardTrust = rewardTrust,
                rewardItems = rewardItems.ToList(),
                objective = objective,
            };
            quest.AddPart(part);
        }
    }

    public sealed class QuestPart_CaravanDelivery : QuestPart, IQuestBriefSource, IForceCompletable
    {
        public TelegraphCompany company = TelegraphCompany.CentralHardwareSupply;
        public WorldObject_QuestDelivery deliveryPoint;
        public List<ThingDefCountClass> requiredGoods = new List<ThingDefCountClass>();
        public int rewardSilver;
        public float rewardTrust;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        public string objective;
        public bool completed;

        public static QuestPart_CaravanDelivery ForPoint(WorldObject_QuestDelivery point) =>
            Find.QuestManager?.QuestsListForReading
                .Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_CaravanDelivery>())
                .FirstOrDefault(p => p.deliveryPoint == point);

        public void TryDeliver(Caravan caravan)
        {
            if (completed || caravan == null || quest.State != QuestState.Ongoing)
            {
                return;
            }

            List<string> missing = new List<string>();
            foreach (ThingDefCountClass req in requiredGoods)
            {
                int have = CaravanInventoryUtility.AllInventoryItems(caravan)
                    .Where(t => t.def == req.thingDef)
                    .Sum(t => t.stackCount);
                if (have < req.count)
                {
                    missing.Add($"{req.thingDef.LabelCap} {have}/{req.count}");
                }
            }

            if (missing.Count > 0)
            {
                Messages.Message("HD_Delivery_MissingGoods".Translate(string.Join(", ", missing)), caravan, MessageTypeDefOf.RejectInput, false);
                return;
            }

            // Deduct required goods from caravan inventory.
            foreach (ThingDefCountClass req in requiredGoods)
            {
                int left = req.count;
                foreach (Thing item in CaravanInventoryUtility.AllInventoryItems(caravan).Where(t => t.def == req.thingDef).ToList())
                {
                    if (left <= 0) break;
                    int take = Math.Min(left, item.stackCount);
                    if (take >= item.stackCount)
                    {
                        item.Destroy(DestroyMode.Vanish);
                    }
                    else
                    {
                        item.SplitOff(take).Destroy(DestroyMode.Vanish);
                    }

                    left -= take;
                }
            }

            Finish();
        }

        public void ForceComplete() => Finish();

        private void Finish()
        {
            if (completed)
            {
                return;
            }

            completed = true;
            if (deliveryPoint != null && !deliveryPoint.Destroyed)
            {
                deliveryPoint.Destroy();
            }

            Map home = Find.AnyPlayerHomeMap;
            if (home != null)
            {
                List<Thing> rewards = new List<Thing>();
                if (rewardSilver > 0)
                {
                    rewards.AddRange(ContractMoney.Make((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver), rewardSilver));
                }

                if (rewardItems != null && rewardItems.Count > 0)
                {
                    rewards.AddRange(QuestGoods.Make(rewardItems));
                }

                if (rewards.Count > 0)
                {
                    QuestGoods.Send(home, rewards);
                }
            }

            GameComponent_CompanyRelations.Current?.AdjustBaseTrust(company, rewardTrust);
            quest.End(QuestEndOutcome.Success, sendLetter: true);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (deliveryPoint != null && !deliveryPoint.Destroyed)
            {
                deliveryPoint.Destroy();
            }
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                if (deliveryPoint is { Spawned: true })
                {
                    yield return deliveryPoint;
                }
            }
        }

        public override string DescriptionPart => Brief.Format();

        public QuestBrief Brief
        {
            get
            {
                string goodsLine = string.Join(", ", requiredGoods.Select(g => $"{g.thingDef.LabelCap} x{g.count}"));
                List<string> rewardLines = new List<string>();
                if (rewardSilver > 0)
                {
                    rewardLines.Add("HD_QuestBrief_Silver".Translate(rewardSilver.ToString("N0")).Resolve());
                }

                rewardLines.Add("HD_CompanyErrand_Trust".Translate(rewardTrust.ToString("0.#")).Resolve());
                if (rewardItems != null)
                {
                    foreach (ThingDefCountClass item in rewardItems.Where(r => r?.thingDef != null && r.count > 0))
                    {
                        rewardLines.Add($"{item.thingDef.LabelCap} x{item.count}");
                    }
                }

                return new QuestBrief
                {
                    Client = "HD_CompanyErrand_Client".Translate(("HD_ContactAlias_" + company).Translate(), TelegraphCompanies.Name(company)).Resolve(),
                    Goals = objective + "\n" + "HD_Delivery_GoodsLine".Translate(goodsLine).Resolve(),
                    Notes = "HD_Delivery_Note".Translate().Resolve(),
                    Rewards = string.Join("\n", rewardLines),
                };
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref company, "company", TelegraphCompany.CentralHardwareSupply);
            Scribe_References.Look(ref deliveryPoint, "deliveryPoint");
            Scribe_Collections.Look(ref requiredGoods, "requiredGoods", LookMode.Deep);
            Scribe_Values.Look(ref rewardSilver, "rewardSilver");
            Scribe_Values.Look(ref rewardTrust, "rewardTrust");
            Scribe_Collections.Look(ref rewardItems, "rewardItems", LookMode.Deep);
            Scribe_Values.Look(ref objective, "objective");
            Scribe_Values.Look(ref completed, "completed");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                requiredGoods ??= new List<ThingDefCountClass>();
                rewardItems ??= new List<ThingDefCountClass>();
            }
        }
    }

    public sealed class WorldObject_QuestDelivery : WorldObject
    {
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(caravan))
            {
                yield return opt;
            }

            if (QuestPart_CaravanDelivery.ForPoint(this) != null)
            {
                foreach (FloatMenuOption opt in CaravanArrivalActionUtility.GetFloatMenuOptions(
                    () => true,
                    () => new CaravanArrivalAction_QuestDelivery(this),
                    "HD_Delivery_ArriveOption".Translate(),
                    caravan,
                    Tile,
                    this))
                {
                    yield return opt;
                }
            }
        }
    }

    public sealed class CaravanArrivalAction_QuestDelivery : CaravanArrivalAction
    {
        private WorldObject_QuestDelivery target;

        public CaravanArrivalAction_QuestDelivery() { }
        public CaravanArrivalAction_QuestDelivery(WorldObject_QuestDelivery target) => this.target = target;

        public override string Label => "HD_Delivery_ArriveOption".Translate();
        public override string ReportString => "HD_Delivery_ArriveReport".Translate();

        public override void Arrived(Caravan caravan)
        {
            QuestPart_CaravanDelivery.ForPoint(target)?.TryDeliver(caravan);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref target, "target");
        }
    }

    /// <summary>
    /// National Industrial Credit debt collection / ledger recovery quest (Pt.1 &amp; Pt.2).
    /// Pt.1 spawns 3 nearby collection points; the last point has a chance to refuse payment and trigger combat.
    /// Pt.2 guarantees combat if Pt.1 had none; otherwise has a low combat chance for replayability.
    /// </summary>
    public sealed class QuestNode_Root_DebtCollection : QuestNode
    {
        public TelegraphCompany company = TelegraphCompany.NationalIndustrialCredit;
        public int pointCount = 3;
        public bool isPart1 = true;
        public float combatChance = 0.5f;
        public float fallbackCombatChance = 0.2f;
        public float raidPoints = 380f;
        public IntRange tileDistance = new IntRange(2, 6);
        public int rewardSilver = 400;
        public float rewardTrust = 10f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        [MustTranslate] public string objective;

        protected override bool TestRunInt(Slate slate) => Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;

            List<WorldObject_DebtCollectionPoint> points = new List<WorldObject_DebtCollectionPoint>();
            HashSet<PlanetTile> used = new HashSet<PlanetTile>();
            WorldObjectDef woDef = DefDatabase<WorldObjectDef>.GetNamed("HD_DebtCollectionPoint");

            for (int i = 0; i < pointCount; i++)
            {
                if (home == null || !HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, tileDistance, out PlanetTile tile) || used.Contains(tile))
                {
                    continue;
                }

                used.Add(tile);
                WorldObject_DebtCollectionPoint pt = (WorldObject_DebtCollectionPoint)WorldObjectMaker.MakeWorldObject(woDef);
                pt.Tile = tile;
                pt.SetFaction(GameComponent_HighContact.LowFaction);
                Find.WorldObjects.Add(pt);
                points.Add(pt);
            }

            QuestPart_DebtCollection part = new QuestPart_DebtCollection
            {
                inSignalEnable = slate.Get<string>("inSignal"),
                company = company,
                points = points,
                totalPoints = Math.Max(1, points.Count),
                isPart1 = isPart1,
                combatChance = combatChance,
                fallbackCombatChance = fallbackCombatChance,
                raidPoints = raidPoints,
                rewardSilver = rewardSilver,
                rewardTrust = rewardTrust,
                rewardItems = rewardItems.ToList(),
                objective = objective,
            };
            quest.AddPart(part);
        }
    }

    public sealed class QuestPart_DebtCollection : QuestPartActivable, IQuestBriefSource, IForceCompletable
    {
        private const int CheckInterval = 120;

        public TelegraphCompany company = TelegraphCompany.NationalIndustrialCredit;
        public List<WorldObject_DebtCollectionPoint> points = new List<WorldObject_DebtCollectionPoint>();
        public int totalPoints = 3;
        public int collectedCount;
        public bool isPart1 = true;
        public float combatChance = 0.5f;
        public float fallbackCombatChance = 0.2f;
        public float raidPoints = 380f;
        public int rewardSilver = 400;
        public float rewardTrust = 10f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        public string objective;
        public Site combatSite;
        public bool completed;

        public static QuestPart_DebtCollection ForPoint(WorldObject_DebtCollectionPoint pt) =>
            Find.QuestManager?.QuestsListForReading
                .Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_DebtCollection>())
                .FirstOrDefault(p => p.points.Contains(pt));

        public void OnCaravanArrive(Caravan caravan, WorldObject_DebtCollectionPoint pt)
        {
            if (completed || caravan == null || pt == null || !points.Contains(pt))
            {
                return;
            }

            bool isLastPoint = points.Count <= 1;
            bool triggerCombat = false;
            if (isPart1)
            {
                if (isLastPoint)
                {
                    triggerCombat = Rand.Chance(combatChance);
                    if (GameComponent_Questlines.Current != null)
                    {
                        GameComponent_Questlines.Current.badDebtPt1HadCombat = triggerCombat;
                    }
                }
            }
            else
            {
                bool pt1HadCombat = GameComponent_Questlines.Current?.badDebtPt1HadCombat == true;
                triggerCombat = !pt1HadCombat || Rand.Chance(fallbackCombatChance);
            }

            PlanetTile tile = pt.Tile;
            points.Remove(pt);
            if (!pt.Destroyed)
            {
                pt.Destroy();
            }

            if (triggerCombat)
            {
                StartDebtorEncounter(caravan, tile);
                return;
            }

            collectedCount++;
            if (points.Count > 0)
            {
                Messages.Message("HD_Debt_CollectedProgress".Translate(collectedCount, totalPoints), caravan, MessageTypeDefOf.PositiveEvent, false);
            }
            else
            {
                Messages.Message((isPart1 ? "HD_Debt_CollectedAll" : "HD_Debt_RecoveredQuiet").Translate(), caravan, MessageTypeDefOf.PositiveEvent, false);
                Finish();
            }
        }

        private void StartDebtorEncounter(Caravan caravan, PlanetTile tile)
        {
            Faction enemy = Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: false)
                ?? Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: true);
            if (enemy == null)
            {
                collectedCount++;
                Finish();
                return;
            }

            combatSite = SiteMaker.MakeSite(Enumerable.Empty<SitePartDef>(), tile, enemy, ifHostileThenMustRemainHostile: false);
            combatSite.customLabel = (isPart1 ? "HD_Debt_RefusalSiteLabel" : "HD_Debt_AmbushSiteLabel").Translate().Resolve();
            Find.WorldObjects.Add(combatSite);

            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(combatSite.Tile, new IntVec3(100, 1, 100), null);
            if (map == null)
            {
                collectedCount++;
                Finish();
                return;
            }

            BuildDebtorCamp(map, map.Center);
            CaravanEnterMapUtility.Enter(caravan, map, CaravanEnterMode.Edge, CaravanDropInventoryMode.DoNotDrop, draftColonists: true);

            PawnGroupMakerParms groupParms = new PawnGroupMakerParms
            {
                groupKind = PawnGroupKindDefOf.Combat,
                tile = map.Tile,
                faction = enemy,
                points = Math.Max(180f, raidPoints),
            };
            List<Pawn> defenders = PawnGroupMakerUtility.GeneratePawns(groupParms).ToList();
            foreach (Pawn p in defenders)
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(map.Center, map, 8, c => c.Standable(map));
                GenSpawn.Spawn(p, cell.IsValid ? cell : map.Center, map);
            }

            if (defenders.Count > 0)
            {
                Verse.AI.Group.LordMaker.MakeNewLord(enemy, new Verse.AI.Group.LordJob_DefendPoint(map.Center, 18f), map, defenders);
            }

            string label = (isPart1 ? "HD_Debt_RefusalLabel" : "HD_Debt_AmbushLabel").Translate(quest.name);
            string text = (isPart1 ? "HD_Debt_RefusalText" : "HD_Debt_AmbushText").Translate(enemy.Name);
            Find.LetterStack.ReceiveLetter(label, text, LetterDefOf.ThreatBig, new GlobalTargetInfo(map.Center, map), enemy, quest);
        }

        private static void BuildDebtorCamp(Map map, IntVec3 center)
        {
            CellRect pad = CellRect.CenteredOn(center, 9, 9).ClipInsideMap(map);
            foreach (IntVec3 c in pad)
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    if (t.def.destroyable && (t.def.plant != null || t.def.mineable))
                    {
                        t.Destroy(DestroyMode.Vanish);
                    }
                }
            }

            for (int d = -2; d <= 2; d++)
            {
                SpawnProp(map, ThingDefOf.Sandbags, center + new IntVec3(d, 0, 5), ThingDefOf.Cloth);
                SpawnProp(map, ThingDefOf.Sandbags, center + new IntVec3(d, 0, -5), ThingDefOf.Cloth);
            }

            SpawnProp(map, ThingDefOf.Campfire, center, null);
        }

        private static void SpawnProp(Map map, ThingDef def, IntVec3 pos, ThingDef stuff)
        {
            if (def == null || !pos.InBounds(map) || !pos.Standable(map))
            {
                return;
            }

            Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? (stuff ?? GenStuff.DefaultStuffFor(def)) : null);
            GenSpawn.Spawn(thing, pos, map);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (completed || combatSite == null || Find.TickManager == null || Find.TickManager.TicksGame % CheckInterval != 0)
            {
                return;
            }

            if (combatSite.Destroyed || !combatSite.HasMap)
            {
                return;
            }

            Map map = combatSite.Map;
            if (!GenHostility.AnyHostileActiveThreatToPlayer(map, countDormantPawnsAsHostile: false))
            {
                collectedCount = totalPoints;
                Messages.Message((isPart1 ? "HD_Debt_RefusalWon" : "HD_Debt_AmbushWon").Translate(), new GlobalTargetInfo(map.Center, map), MessageTypeDefOf.PositiveEvent);
                Finish();
            }
        }

        public void ForceComplete() => Finish();

        private void Finish()
        {
            if (completed)
            {
                return;
            }

            completed = true;
            foreach (WorldObject_DebtCollectionPoint pt in points.ToList())
            {
                if (pt != null && !pt.Destroyed)
                {
                    pt.Destroy();
                }
            }

            points.Clear();

            Map home = Find.AnyPlayerHomeMap;
            if (home != null)
            {
                List<Thing> rewards = new List<Thing>();
                if (rewardSilver > 0)
                {
                    rewards.AddRange(ContractMoney.Make((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver), rewardSilver));
                }

                if (rewardItems != null && rewardItems.Count > 0)
                {
                    rewards.AddRange(QuestGoods.Make(rewardItems));
                }

                if (rewards.Count > 0)
                {
                    QuestGoods.Send(home, rewards);
                }
            }

            GameComponent_CompanyRelations.Current?.AdjustBaseTrust(company, rewardTrust);
            Complete();
            quest.End(QuestEndOutcome.Success, sendLetter: true);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            foreach (WorldObject_DebtCollectionPoint pt in points.ToList())
            {
                if (pt != null && !pt.Destroyed)
                {
                    pt.Destroy();
                }
            }

            points.Clear();
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (WorldObject_DebtCollectionPoint pt in points)
                {
                    if (pt is { Spawned: true })
                    {
                        yield return pt;
                    }
                }

                if (combatSite is { Spawned: true })
                {
                    yield return combatSite;
                }
            }
        }

        public override string DescriptionPart => Brief.Format();

        public QuestBrief Brief
        {
            get
            {
                string progress = combatSite is { HasMap: true }
                    ? "HD_Debt_StatusCombat".Translate().Resolve()
                    : "HD_Debt_StatusProgress".Translate(collectedCount, totalPoints).Resolve();

                List<string> rewardLines = new List<string>();
                if (rewardSilver > 0)
                {
                    rewardLines.Add("HD_QuestBrief_Silver".Translate(rewardSilver.ToString("N0")).Resolve());
                }

                rewardLines.Add("HD_CompanyErrand_Trust".Translate(rewardTrust.ToString("0.#")).Resolve());
                if (rewardItems != null)
                {
                    foreach (ThingDefCountClass item in rewardItems.Where(r => r?.thingDef != null && r.count > 0))
                    {
                        rewardLines.Add($"{item.thingDef.LabelCap} x{item.count}");
                    }
                }

                return new QuestBrief
                {
                    Client = "HD_CompanyErrand_Client".Translate(("HD_ContactAlias_" + company).Translate(), TelegraphCompanies.Name(company)).Resolve(),
                    Goals = objective + "\n" + progress,
                    Notes = (isPart1 ? "HD_Debt_NotePt1" : "HD_Debt_NotePt2").Translate().Resolve(),
                    Rewards = string.Join("\n", rewardLines),
                };
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref company, "company", TelegraphCompany.NationalIndustrialCredit);
            Scribe_Collections.Look(ref points, "points", LookMode.Reference);
            Scribe_Values.Look(ref totalPoints, "totalPoints", 3);
            Scribe_Values.Look(ref collectedCount, "collectedCount");
            Scribe_Values.Look(ref isPart1, "isPart1", true);
            Scribe_Values.Look(ref combatChance, "combatChance", 0.5f);
            Scribe_Values.Look(ref fallbackCombatChance, "fallbackCombatChance", 0.2f);
            Scribe_Values.Look(ref raidPoints, "raidPoints", 380f);
            Scribe_Values.Look(ref rewardSilver, "rewardSilver", 400);
            Scribe_Values.Look(ref rewardTrust, "rewardTrust", 10f);
            Scribe_Collections.Look(ref rewardItems, "rewardItems", LookMode.Deep);
            Scribe_Values.Look(ref objective, "objective");
            Scribe_References.Look(ref combatSite, "combatSite");
            Scribe_Values.Look(ref completed, "completed");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                points ??= new List<WorldObject_DebtCollectionPoint>();
                points.RemoveAll(p => p == null);
                rewardItems ??= new List<ThingDefCountClass>();
            }
        }
    }

    public sealed class WorldObject_DebtCollectionPoint : WorldObject
    {
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(caravan))
            {
                yield return opt;
            }

            QuestPart_DebtCollection part = QuestPart_DebtCollection.ForPoint(this);
            if (part != null)
            {
                string label = (part.isPart1 ? "HD_Debt_ArriveOptionPt1" : "HD_Debt_ArriveOptionPt2").Translate();
                foreach (FloatMenuOption opt in CaravanArrivalActionUtility.GetFloatMenuOptions(
                    () => true,
                    () => new CaravanArrivalAction_DebtCollection(this),
                    label,
                    caravan,
                    Tile,
                    this))
                {
                    yield return opt;
                }
            }
        }
    }

    public sealed class CaravanArrivalAction_DebtCollection : CaravanArrivalAction
    {
        private WorldObject_DebtCollectionPoint target;

        public CaravanArrivalAction_DebtCollection() { }
        public CaravanArrivalAction_DebtCollection(WorldObject_DebtCollectionPoint target) => this.target = target;

        public override string Label => "HD_Debt_ArriveOptionPt1".Translate();
        public override string ReportString => "HD_Debt_ArriveReport".Translate();

        public override void Arrived(Caravan caravan)
        {
            QuestPart_DebtCollection.ForPoint(target)?.OnCaravanArrive(caravan, target);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref target, "target");
        }
    }

    /// <summary>
    /// Whitmore Arms hunting firearm delivery quest: craft and deliver era-appropriate hunting guns
    /// to any Helod Mercantile Association (LowFaction) settlement by caravan. Supports partial deliveries.
    /// </summary>
    public sealed class QuestNode_Root_SettlementDelivery : QuestNode
    {
        public TelegraphCompany company = TelegraphCompany.WhitmoreArms;
        public List<ThingDef> acceptedWeapons = new List<ThingDef>();
        public int requiredCount = 10;
        public int rewardSilver = 600;
        public float rewardTrust = 10f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        [MustTranslate] public string objective;

        protected override bool TestRunInt(Slate slate) => Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Slate slate = QuestGen.slate;
            slate.Set("weaponList", string.Join(", ", acceptedWeapons.Where(w => w != null).Select(w => w.label)));
            slate.Set("requiredCount", requiredCount);

            QuestGen.quest.AddPart(new QuestPart_SettlementDelivery
            {
                company = company,
                acceptedWeapons = acceptedWeapons.Where(w => w != null).ToList(),
                requiredCount = requiredCount,
                rewardSilver = rewardSilver,
                rewardTrust = rewardTrust,
                rewardItems = rewardItems.ToList(),
                objective = objective,
            });
        }
    }

    public sealed class QuestPart_SettlementDelivery : QuestPart, IQuestBriefSource, IForceCompletable
    {
        public TelegraphCompany company = TelegraphCompany.WhitmoreArms;
        public List<ThingDef> acceptedWeapons = new List<ThingDef>();
        public int requiredCount = 10;
        public int deliveredCount;
        public int rewardSilver = 600;
        public float rewardTrust = 10f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        public string objective;
        public bool completed;

        public static IEnumerable<QuestPart_SettlementDelivery> Active =>
            Find.QuestManager == null ? Enumerable.Empty<QuestPart_SettlementDelivery>()
                : Find.QuestManager.QuestsListForReading
                    .Where(q => q.State == QuestState.Ongoing)
                    .SelectMany(q => q.PartsListForReading.OfType<QuestPart_SettlementDelivery>())
                    .Where(p => !p.completed);

        public void TryDeliver(Caravan caravan, Settlement settlement)
        {
            if (completed || caravan == null || settlement == null || quest.State != QuestState.Ongoing)
            {
                return;
            }

            List<Thing> matching = CaravanInventoryUtility.AllInventoryItems(caravan)
                .Where(t => t != null && acceptedWeapons.Contains(t.def))
                .ToList();
            if (matching.Count == 0)
            {
                string names = string.Join(", ", acceptedWeapons.Where(w => w != null).Select(w => w.LabelCap.Resolve()));
                Messages.Message("HD_SettlementDelivery_None".Translate(names), caravan, MessageTypeDefOf.RejectInput, false);
                return;
            }

            int need = Math.Max(0, requiredCount - deliveredCount);
            int taken = 0;
            foreach (Thing item in matching)
            {
                if (taken >= need) break;
                int take = Math.Min(need - taken, item.stackCount);
                if (take >= item.stackCount)
                {
                    item.Destroy(DestroyMode.Vanish);
                }
                else
                {
                    item.SplitOff(take).Destroy(DestroyMode.Vanish);
                }

                taken += take;
            }

            deliveredCount += taken;
            if (deliveredCount < requiredCount)
            {
                Messages.Message("HD_SettlementDelivery_Partial".Translate(taken, deliveredCount, requiredCount), caravan, MessageTypeDefOf.PositiveEvent, false);
                return;
            }

            Finish();
        }

        public void ForceComplete() => Finish();

        private void Finish()
        {
            if (completed)
            {
                return;
            }

            completed = true;
            deliveredCount = requiredCount;
            Map home = Find.AnyPlayerHomeMap;
            if (home != null)
            {
                List<Thing> rewards = new List<Thing>();
                if (rewardSilver > 0)
                {
                    rewards.AddRange(ContractMoney.Make((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver), rewardSilver));
                }

                if (rewardItems != null && rewardItems.Count > 0)
                {
                    rewards.AddRange(QuestGoods.Make(rewardItems));
                }

                if (rewards.Count > 0)
                {
                    QuestGoods.Send(home, rewards);
                }
            }

            GameComponent_CompanyRelations.Current?.AdjustBaseTrust(company, rewardTrust);
            quest.End(QuestEndOutcome.Success, sendLetter: true);
        }

        public override string DescriptionPart => Brief.Format();

        public QuestBrief Brief
        {
            get
            {
                string weapons = string.Join(", ", acceptedWeapons.Where(w => w != null).Select(w => w.LabelCap.Resolve()));
                List<string> rewardLines = new List<string>();
                if (rewardSilver > 0)
                {
                    rewardLines.Add("HD_QuestBrief_Silver".Translate(rewardSilver.ToString("N0")).Resolve());
                }

                rewardLines.Add("HD_CompanyErrand_Trust".Translate(rewardTrust.ToString("0.#")).Resolve());
                if (rewardItems != null)
                {
                    foreach (ThingDefCountClass item in rewardItems.Where(r => r?.thingDef != null && r.count > 0))
                    {
                        rewardLines.Add($"{item.thingDef.LabelCap} x{item.count}");
                    }
                }

                return new QuestBrief
                {
                    Client = "HD_CompanyErrand_Client".Translate(("HD_ContactAlias_" + company).Translate(), TelegraphCompanies.Name(company)).Resolve(),
                    Goals = objective + "\n" + "HD_SettlementDelivery_Progress".Translate(deliveredCount, requiredCount).Resolve()
                        + "\n" + "HD_SettlementDelivery_Accepted".Translate(weapons).Resolve(),
                    Notes = "HD_SettlementDelivery_Note".Translate().Resolve(),
                    Rewards = string.Join("\n", rewardLines),
                };
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref company, "company", TelegraphCompany.WhitmoreArms);
            Scribe_Collections.Look(ref acceptedWeapons, "acceptedWeapons", LookMode.Def);
            Scribe_Values.Look(ref requiredCount, "requiredCount", 10);
            Scribe_Values.Look(ref deliveredCount, "deliveredCount");
            Scribe_Values.Look(ref rewardSilver, "rewardSilver", 600);
            Scribe_Values.Look(ref rewardTrust, "rewardTrust", 10f);
            Scribe_Collections.Look(ref rewardItems, "rewardItems", LookMode.Deep);
            Scribe_Values.Look(ref objective, "objective");
            Scribe_Values.Look(ref completed, "completed");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                acceptedWeapons ??= new List<ThingDef>();
                rewardItems ??= new List<ThingDefCountClass>();
            }
        }
    }

    public sealed class CaravanArrivalAction_SettlementDelivery : CaravanArrivalAction
    {
        private Settlement settlement;
        private Quest quest;

        public CaravanArrivalAction_SettlementDelivery() { }

        public CaravanArrivalAction_SettlementDelivery(Settlement settlement, Quest quest)
        {
            this.settlement = settlement;
            this.quest = quest;
        }

        public override string Label => "HD_SettlementDelivery_ArriveOption".Translate(quest?.name ?? string.Empty);
        public override string ReportString => "HD_SettlementDelivery_ArriveReport".Translate();

        public override void Arrived(Caravan caravan)
        {
            quest?.PartsListForReading.OfType<QuestPart_SettlementDelivery>().FirstOrDefault()?.TryDeliver(caravan, settlement);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref settlement, "settlement");
            Scribe_References.Look(ref quest, "quest");
        }
    }

    [HarmonyPatch(typeof(Settlement), nameof(Settlement.GetFloatMenuOptions))]
    public static class Patch_Settlement_DeliveryFloatMenu
    {
        public static IEnumerable<FloatMenuOption> Postfix(IEnumerable<FloatMenuOption> values, Settlement __instance, Caravan caravan)
        {
            foreach (FloatMenuOption opt in values)
            {
                yield return opt;
            }

            if (__instance == null || caravan == null || __instance.Faction == null
                || __instance.Faction != GameComponent_HighContact.LowFaction
                || __instance.Faction.HostileTo(Faction.OfPlayer))
            {
                yield break;
            }

            foreach (QuestPart_SettlementDelivery part in QuestPart_SettlementDelivery.Active)
            {
                Quest q = part.quest;
                foreach (FloatMenuOption opt in CaravanArrivalActionUtility.GetFloatMenuOptions(
                    () => true,
                    () => new CaravanArrivalAction_SettlementDelivery(__instance, q),
                    "HD_SettlementDelivery_ArriveOption".Translate(q.name),
                    caravan,
                    __instance.Tile,
                    __instance))
                {
                    yield return opt;
                }
            }
        }
    }
}
