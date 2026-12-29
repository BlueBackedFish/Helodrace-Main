using System;
using System.Collections.Generic;
using System.Linq;
using Helodrace.Economy;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;

namespace Helodrace.Questlines
{
    // =========================================================================
    // 1. Tainted Apparel Collection ("유품 수거" / "Secondhand Cut")
    //    Accepts ANY tainted apparel (WornByCorpse == true) at Redwood's drop-off.
    // =========================================================================

    public sealed class QuestNode_Root_TaintedApparelDelivery : QuestNode
    {
        public TelegraphCompany company = TelegraphCompany.RedwoodSurplus;
        public int requiredCount = 10;
        public IntRange tileDistance = new IntRange(3, 7);
        public int rewardSilver = 90;
        public float rewardTrust = 1f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        [MustTranslate] public string objective;

        protected override bool TestRunInt(Slate slate) => Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            slate.Set("requiredCount", requiredCount);

            WorldObject_RedwoodDelivery point = SpawnRedwoodPoint(home, tileDistance);

            quest.AddPart(new QuestPart_TaintedApparelDelivery
            {
                company = company,
                deliveryPoint = point,
                requiredCount = requiredCount,
                rewardSilver = rewardSilver,
                rewardTrust = rewardTrust,
                rewardItems = rewardItems.ToList(),
                objective = objective,
            });
        }

        internal static WorldObject_RedwoodDelivery SpawnRedwoodPoint(Map home, IntRange dist)
        {
            if (home == null) return null;
            if (!HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, dist, out PlanetTile tile)) return null;
            WorldObjectDef woDef = DefDatabase<WorldObjectDef>.GetNamedSilentFail("HD_RedwoodDeliveryPoint");
            if (woDef == null) return null;
            WorldObject_RedwoodDelivery pt = (WorldObject_RedwoodDelivery)WorldObjectMaker.MakeWorldObject(woDef);
            pt.Tile = tile;
            pt.SetFaction(GameComponent_HighContact.LowFaction);
            Find.WorldObjects.Add(pt);
            return pt;
        }
    }

    public sealed class QuestPart_TaintedApparelDelivery : QuestPart, IQuestBriefSource, IForceCompletable
    {
        public TelegraphCompany company = TelegraphCompany.RedwoodSurplus;
        public WorldObject_RedwoodDelivery deliveryPoint;
        public int requiredCount = 10;
        public int deliveredCount;
        public int rewardSilver = 90;
        public float rewardTrust = 1f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        public string objective;
        public bool completed;

        public int Remaining => Math.Max(0, requiredCount - deliveredCount);

        public static QuestPart_TaintedApparelDelivery ForPoint(WorldObject_RedwoodDelivery pt) =>
            Find.QuestManager?.QuestsListForReading
                .Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_TaintedApparelDelivery>())
                .FirstOrDefault(p => p.deliveryPoint == pt);

        public void TryDeliver(Caravan caravan)
        {
            if (completed || caravan == null || quest.State != QuestState.Ongoing || Remaining <= 0) return;

            List<Apparel> tainted = CaravanInventoryUtility.AllInventoryItems(caravan)
                .OfType<Apparel>()
                .Where(a => a.WornByCorpse)
                .ToList();

            if (tainted.Count == 0)
            {
                Messages.Message("HD_Redwood_NoTaintedApparel".Translate(Remaining), caravan, MessageTypeDefOf.RejectInput, false);
                return;
            }

            int take = Math.Min(tainted.Count, Remaining);
            for (int i = 0; i < take; i++)
            {
                tainted[i].Destroy(DestroyMode.Vanish);
            }

            deliveredCount += take;
            if (deliveredCount >= requiredCount)
            {
                Complete(caravan);
            }
            else
            {
                Messages.Message("HD_Redwood_TaintedProgress".Translate(deliveredCount, requiredCount, Remaining),
                    caravan, MessageTypeDefOf.PositiveEvent, false);
            }
        }

        private void Complete(Caravan caravan)
        {
            completed = true;
            if (deliveryPoint != null && deliveryPoint.Spawned) deliveryPoint.Destroy();

            if (rewardSilver > 0)
            {
                Thing silver = ThingMaker.MakeThing((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver));
                silver.stackCount = rewardSilver;
                if (caravan != null) CaravanInventoryUtility.GiveThing(caravan, silver);
                else QuestGoods.Send(Find.AnyPlayerHomeMap, new List<Thing> { silver });
            }

            if (rewardTrust > 0f)
            {
                GameComponent_CompanyRelations.Current?.AdjustBaseTrust(company, rewardTrust);
            }

            if (rewardItems != null && rewardItems.Count > 0)
            {
                QuestGoods.Send(Find.AnyPlayerHomeMap, QuestGoods.Make(rewardItems));
            }

            Messages.Message("HD_Redwood_TaintedDone".Translate(rewardSilver), caravan, MessageTypeDefOf.PositiveEvent, true);
            quest.End(QuestEndOutcome.Success, sendLetter: false);
        }

        public void ForceComplete()
        {
            deliveredCount = requiredCount;
            if (!completed && quest.State == QuestState.Ongoing) Complete(null);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (deliveryPoint != null && deliveryPoint.Spawned) deliveryPoint.Destroy();
        }

        public override string DescriptionPart => Brief?.Format();

        public QuestBrief Brief => new QuestBrief
        {
            Client = ("HD_ContactAlias_" + company).Translate().Resolve(),
            Goals = completed
                ? "HD_FrontierProgram_Status_Done".Translate().Resolve()
                : "HD_Redwood_TaintedGoal".Translate(deliveredCount, requiredCount).Resolve(),
            Notes = objective,
            Rewards = BuildRewardText(rewardSilver, company, rewardTrust, rewardItems),
        };

        internal static string BuildRewardText(int silver, TelegraphCompany comp, float trust, List<ThingDefCountClass> items)
        {
            List<string> lines = new List<string>();
            if (silver > 0) lines.Add("HD_Delivery_RewardSilver".Translate(silver).Resolve());
            if (trust > 0f) lines.Add($"{TelegraphCompanies.Name(comp)} +{trust:0}");
            if (items != null)
            {
                foreach (ThingDefCountClass it in items)
                {
                    if (it?.thingDef != null && it.count > 0) lines.Add($"{it.thingDef.LabelCap} x{it.count}");
                }
            }

            return string.Join("\n", lines);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref company, "company", TelegraphCompany.RedwoodSurplus);
            Scribe_References.Look(ref deliveryPoint, "deliveryPoint");
            Scribe_Values.Look(ref requiredCount, "requiredCount", 10);
            Scribe_Values.Look(ref deliveredCount, "deliveredCount");
            Scribe_Values.Look(ref rewardSilver, "rewardSilver", 90);
            Scribe_Values.Look(ref rewardTrust, "rewardTrust", 1f);
            Scribe_Collections.Look(ref rewardItems, "rewardItems", LookMode.Deep);
            Scribe_Values.Look(ref objective, "objective");
            Scribe_Values.Look(ref completed, "completed");
            if (rewardItems == null) rewardItems = new List<ThingDefCountClass>();
        }
    }

    // =========================================================================
    // 2. Discounted Material Bulk Production ("철모 대량 압연" / "Stamped by the Crate")
    //    Offers discounted raw materials (e.g. 250 rolled steel plate for 400 silver)
    //    via a persistent ChoiceLetter, then requires crafting & delivering 50 M1 helmets.
    // =========================================================================

    public sealed class QuestNode_Root_DiscountedBulkOrder : QuestNode
    {
        public TelegraphCompany company = TelegraphCompany.RedwoodSurplus;
        public ThingDef targetProduct;
        public int requiredCount = 50;
        public ThingDef discountMaterial;
        public int discountMaterialCount = 250;
        public int discountPriceSilver = 400;
        public IntRange tileDistance = new IntRange(3, 8);
        public int rewardSilver = 300;
        public float rewardTrust = 3f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        [MustTranslate] public string objective;

        protected override bool TestRunInt(Slate slate) => Find.AnyPlayerHomeMap != null && targetProduct != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            slate.Set("productLabel", targetProduct.label);
            slate.Set("requiredCount", requiredCount);
            slate.Set("materialLabel", discountMaterial?.label ?? "?");
            slate.Set("materialCount", discountMaterialCount);
            slate.Set("discountPrice", discountPriceSilver);

            WorldObject_RedwoodDelivery point = QuestNode_Root_TaintedApparelDelivery.SpawnRedwoodPoint(home, tileDistance);

            QuestPart_DiscountedBulkOrder part = new QuestPart_DiscountedBulkOrder
            {
                company = company,
                deliveryPoint = point,
                targetProduct = targetProduct,
                requiredCount = requiredCount,
                discountMaterial = discountMaterial,
                discountMaterialCount = discountMaterialCount,
                discountPriceSilver = discountPriceSilver,
                rewardSilver = rewardSilver,
                rewardTrust = rewardTrust,
                rewardItems = rewardItems.ToList(),
                objective = objective,
            };
            quest.AddPart(part);
            part.SendDiscountOfferLetter();
        }
    }

    public sealed class QuestPart_DiscountedBulkOrder : QuestPart, IQuestBriefSource, IForceCompletable
    {
        public TelegraphCompany company = TelegraphCompany.RedwoodSurplus;
        public WorldObject_RedwoodDelivery deliveryPoint;
        public ThingDef targetProduct;
        public int requiredCount = 50;
        public int deliveredCount;
        public ThingDef discountMaterial;
        public int discountMaterialCount = 250;
        public int discountPriceSilver = 400;
        public bool discountPurchased;
        public int rewardSilver = 300;
        public float rewardTrust = 3f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        public string objective;
        public bool completed;

        public int Remaining => Math.Max(0, requiredCount - deliveredCount);

        public static QuestPart_DiscountedBulkOrder ForPoint(WorldObject_RedwoodDelivery pt) =>
            Find.QuestManager?.QuestsListForReading
                .Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_DiscountedBulkOrder>())
                .FirstOrDefault(p => p.deliveryPoint == pt);

        public void SendDiscountOfferLetter()
        {
            if (discountMaterial == null || discountMaterialCount <= 0 || discountPurchased) return;
            ChoiceLetter_DiscountedMaterials letter = (ChoiceLetter_DiscountedMaterials)LetterMaker.MakeLetter(
                "HD_Redwood_DiscountLetterLabel".Translate(discountMaterial.label, discountMaterialCount),
                "HD_Redwood_DiscountLetterText".Translate(
                    TelegraphCompanies.Name(company),
                    discountMaterial.label,
                    discountMaterialCount,
                    discountPriceSilver,
                    targetProduct?.label ?? "?",
                    requiredCount),
                DefDatabase<LetterDef>.GetNamedSilentFail("HD_DiscountedMaterialsOffer") ?? LetterDefOf.NeutralEvent,
                relatedFaction: GameComponent_HighContact.LowFaction,
                quest: quest);
            letter.quest = quest;
            letter.StartTimeout(30 * GenDate.TicksPerDay);
            Find.LetterStack?.ReceiveLetter(letter);
        }

        public bool TryBuyDiscountedMaterials()
        {
            if (discountPurchased || discountMaterial == null || discountMaterialCount <= 0) return false;
            Map home = Find.AnyPlayerHomeMap;
            if (home == null) return false;

            if (!TradeUtility.ColonyHasEnoughSilver(home, discountPriceSilver))
            {
                Messages.Message("HD_Redwood_NotEnoughSilver".Translate(discountPriceSilver), MessageTypeDefOf.RejectInput, false);
                return false;
            }

            TradeUtility.LaunchSilver(home, discountPriceSilver);
            QuestGoods.Send(home, QuestGoods.Make(new[] { new ThingDefCountClass(discountMaterial, discountMaterialCount) }));
            discountPurchased = true;
            Messages.Message("HD_Redwood_DiscountBought".Translate(discountMaterial.label, discountMaterialCount, discountPriceSilver),
                new TargetInfo(DropCellFinder.TradeDropSpot(home), home), MessageTypeDefOf.PositiveEvent, true);
            return true;
        }

        public void TryDeliver(Caravan caravan)
        {
            if (completed || caravan == null || quest.State != QuestState.Ongoing || Remaining <= 0) return;

            List<Thing> matching = CaravanInventoryUtility.AllInventoryItems(caravan)
                .Where(t => t.def == targetProduct && !(t is Apparel app && app.WornByCorpse))
                .ToList();

            int available = matching.Sum(t => t.stackCount);
            if (available <= 0)
            {
                Messages.Message("HD_Redwood_NoProducts".Translate(targetProduct?.label ?? "?", Remaining),
                    caravan, MessageTypeDefOf.RejectInput, false);
                return;
            }

            int takeTotal = Math.Min(available, Remaining);
            int left = takeTotal;
            foreach (Thing item in matching)
            {
                if (left <= 0) break;
                int take = Math.Min(left, item.stackCount);
                if (take >= item.stackCount) item.Destroy(DestroyMode.Vanish);
                else item.SplitOff(take).Destroy(DestroyMode.Vanish);
                left -= take;
            }

            deliveredCount += takeTotal;
            if (deliveredCount >= requiredCount)
            {
                Complete(caravan);
            }
            else
            {
                Messages.Message("HD_Redwood_BulkProgress".Translate(targetProduct?.label ?? "?", deliveredCount, requiredCount, Remaining),
                    caravan, MessageTypeDefOf.PositiveEvent, false);
            }
        }

        private void Complete(Caravan caravan)
        {
            completed = true;
            if (deliveryPoint != null && deliveryPoint.Spawned) deliveryPoint.Destroy();

            if (rewardSilver > 0)
            {
                Thing silver = ThingMaker.MakeThing((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver));
                silver.stackCount = rewardSilver;
                if (caravan != null) CaravanInventoryUtility.GiveThing(caravan, silver);
                else QuestGoods.Send(Find.AnyPlayerHomeMap, new List<Thing> { silver });
            }

            if (rewardTrust > 0f)
            {
                GameComponent_CompanyRelations.Current?.AdjustBaseTrust(company, rewardTrust);
            }

            if (rewardItems != null && rewardItems.Count > 0)
            {
                QuestGoods.Send(Find.AnyPlayerHomeMap, QuestGoods.Make(rewardItems));
            }

            Messages.Message("HD_Redwood_BulkDone".Translate(targetProduct?.label ?? "?", rewardSilver),
                caravan, MessageTypeDefOf.PositiveEvent, true);
            quest.End(QuestEndOutcome.Success, sendLetter: false);
        }

        public void ForceComplete()
        {
            deliveredCount = requiredCount;
            if (!completed && quest.State == QuestState.Ongoing) Complete(null);
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (deliveryPoint != null && deliveryPoint.Spawned) deliveryPoint.Destroy();
        }

        public override string DescriptionPart => Brief?.Format();

        public QuestBrief Brief => new QuestBrief
        {
            Client = ("HD_ContactAlias_" + company).Translate().Resolve(),
            Goals = completed
                ? "HD_FrontierProgram_Status_Done".Translate().Resolve()
                : "HD_Redwood_BulkGoal".Translate(targetProduct?.label ?? "?", deliveredCount, requiredCount).Resolve(),
            Notes = discountMaterial != null && !discountPurchased
                ? "HD_Redwood_BulkNoteOffer".Translate(discountMaterial.label, discountMaterialCount, discountPriceSilver).Resolve()
                : objective,
            Rewards = QuestPart_TaintedApparelDelivery.BuildRewardText(rewardSilver, company, rewardTrust, rewardItems),
        };

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref company, "company", TelegraphCompany.RedwoodSurplus);
            Scribe_References.Look(ref deliveryPoint, "deliveryPoint");
            Scribe_Defs.Look(ref targetProduct, "targetProduct");
            Scribe_Values.Look(ref requiredCount, "requiredCount", 50);
            Scribe_Values.Look(ref deliveredCount, "deliveredCount");
            Scribe_Defs.Look(ref discountMaterial, "discountMaterial");
            Scribe_Values.Look(ref discountMaterialCount, "discountMaterialCount", 250);
            Scribe_Values.Look(ref discountPriceSilver, "discountPriceSilver", 400);
            Scribe_Values.Look(ref discountPurchased, "discountPurchased");
            Scribe_Values.Look(ref rewardSilver, "rewardSilver", 300);
            Scribe_Values.Look(ref rewardTrust, "rewardTrust", 3f);
            Scribe_Collections.Look(ref rewardItems, "rewardItems", LookMode.Deep);
            Scribe_Values.Look(ref objective, "objective");
            Scribe_Values.Look(ref completed, "completed");
            if (rewardItems == null) rewardItems = new List<ThingDefCountClass>();
        }
    }

    public sealed class ChoiceLetter_DiscountedMaterials : ChoiceLetter
    {
        public override bool CanShowInLetterStack => base.CanShowInLetterStack && Part != null && !Part.discountPurchased && quest?.State == QuestState.Ongoing;

        private QuestPart_DiscountedBulkOrder Part =>
            quest?.PartsListForReading.OfType<QuestPart_DiscountedBulkOrder>().FirstOrDefault();

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                QuestPart_DiscountedBulkOrder part = Part;
                if (part != null && !part.discountPurchased)
                {
                    yield return new DiaOption("HD_Redwood_DiscountBuyBtn".Translate(part.discountMaterial?.label ?? "?", part.discountMaterialCount, part.discountPriceSilver))
                    {
                        action = () =>
                        {
                            if (part.TryBuyDiscountedMaterials())
                            {
                                Find.LetterStack.RemoveLetter(this);
                            }
                        },
                        resolveTree = true
                    };
                }

                yield return Option_Postpone;
            }
        }
    }

    // =========================================================================
    // WorldObject for Redwood Surplus drop-off points
    // =========================================================================

    public sealed class WorldObject_RedwoodDelivery : WorldObject
    {
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(caravan)) yield return opt;
            if (QuestPart_TaintedApparelDelivery.ForPoint(this) == null && QuestPart_DiscountedBulkOrder.ForPoint(this) == null) yield break;

            foreach (FloatMenuOption opt in CaravanArrivalAction_RedwoodDelivery.GetFloatMenuOptions(caravan, this))
            {
                yield return opt;
            }
        }

        public override IEnumerable<Gizmo> GetCaravanGizmos(Caravan caravan)
        {
            foreach (Gizmo g in base.GetCaravanGizmos(caravan)) yield return g;

            QuestPart_TaintedApparelDelivery tainted = QuestPart_TaintedApparelDelivery.ForPoint(this);
            if (tainted != null && tainted.Remaining > 0)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_Redwood_TaintedGizmo".Translate(tainted.Remaining),
                    defaultDesc = "HD_Redwood_TaintedGizmoDesc".Translate(tainted.deliveredCount, tainted.requiredCount),
                    icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/Trade", false),
                    action = () => tainted.TryDeliver(caravan)
                };
            }

            QuestPart_DiscountedBulkOrder bulk = QuestPart_DiscountedBulkOrder.ForPoint(this);
            if (bulk != null && bulk.Remaining > 0)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_Redwood_BulkGizmo".Translate(bulk.targetProduct?.label ?? "?", bulk.Remaining),
                    defaultDesc = "HD_Redwood_BulkGizmoDesc".Translate(bulk.targetProduct?.label ?? "?", bulk.deliveredCount, bulk.requiredCount),
                    icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/Trade", false),
                    action = () => bulk.TryDeliver(caravan)
                };
            }
        }
    }

    public sealed class CaravanArrivalAction_RedwoodDelivery : CaravanArrivalAction
    {
        private WorldObject_RedwoodDelivery point;

        public CaravanArrivalAction_RedwoodDelivery() { }
        public CaravanArrivalAction_RedwoodDelivery(WorldObject_RedwoodDelivery point) { this.point = point; }

        public override string Label => "HD_Redwood_DeliverAction".Translate();
        public override string ReportString => "HD_Redwood_DeliverReport".Translate();

        public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
        {
            FloatMenuAcceptanceReport baseReport = base.StillValid(caravan, destinationTile);
            if (!baseReport) return baseReport;
            return point != null && point.Spawned && point.Tile == destinationTile
                && (QuestPart_TaintedApparelDelivery.ForPoint(point) != null || QuestPart_DiscountedBulkOrder.ForPoint(point) != null);
        }

        public override void Arrived(Caravan caravan)
        {
            QuestPart_TaintedApparelDelivery.ForPoint(point)?.TryDeliver(caravan);
            QuestPart_DiscountedBulkOrder.ForPoint(point)?.TryDeliver(caravan);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref point, "point");
        }

        public static IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan, WorldObject_RedwoodDelivery point)
        {
            return CaravanArrivalActionUtility.GetFloatMenuOptions(
                () => point != null && point.Spawned
                    && (QuestPart_TaintedApparelDelivery.ForPoint(point) != null || QuestPart_DiscountedBulkOrder.ForPoint(point) != null),
                () => new CaravanArrivalAction_RedwoodDelivery(point),
                "HD_Redwood_DeliverAction".Translate(),
                caravan, point.Tile, point);
        }
    }
}
