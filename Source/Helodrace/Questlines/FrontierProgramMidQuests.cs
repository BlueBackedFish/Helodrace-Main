using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace.Questlines
{
    // =========================================================================
    // 1. Mid-Task: Courier ("묻지 마" / "No Questions Asked")
    //    Straw Boss drops a parcel at home; player delivers it to any
    //    non-hostile Mercantile Association settlement.
    // =========================================================================

    public sealed class QuestNode_Root_FrontierCourier : QuestNode_Root_FrontierProgram
    {
        public ThingDef parcelDef;
        public int parcelCount = 20;
        public int rewardSilver = 60;

        protected override bool TestRunInt(Slate slate) => base.TestRunInt(slate) && parcelDef != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            slate.Set("parcelList", $"{parcelDef.label} x{parcelCount}");

            if (home != null)
            {
                QuestGoods.Send(home, QuestGoods.Make(new[] { new ThingDefCountClass(parcelDef, parcelCount) }));
            }

            quest.AddPart(new QuestPart_FrontierCourier
            {
                stage = stage,
                parcelDef = parcelDef,
                requiredCount = parcelCount,
                rewardSilver = rewardSilver,
            });
        }
    }

    public sealed class QuestPart_FrontierCourier : QuestPart_FrontierProgramStatus
    {
        public ThingDef parcelDef;
        public int requiredCount = 20;
        public int deliveredCount;
        public int rewardSilver = 60;

        public static IEnumerable<QuestPart_FrontierCourier> ActiveParts() =>
            Find.QuestManager?.QuestsListForReading
                .Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_FrontierCourier>())
                ?? Enumerable.Empty<QuestPart_FrontierCourier>();

        public int Remaining => Math.Max(0, requiredCount - deliveredCount);

        public void TryDeliver(Caravan caravan, Settlement settlement)
        {
            if (caravan == null || settlement == null || quest.State != QuestState.Ongoing || Remaining <= 0)
            {
                return;
            }

            List<Thing> matching = CaravanInventoryUtility.AllInventoryItems(caravan)
                .Where(t => t.def == parcelDef)
                .ToList();

            int available = matching.Sum(t => t.stackCount);
            if (available <= 0)
            {
                Messages.Message("HD_FrontierProgram_Courier_Missing".Translate(parcelDef.label, Remaining),
                    caravan, MessageTypeDefOf.RejectInput, false);
                return;
            }

            int takeTotal = Math.Min(available, Remaining);
            int left = takeTotal;
            foreach (Thing item in matching)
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

            deliveredCount += takeTotal;

            if (deliveredCount >= requiredCount)
            {
                if (rewardSilver > 0)
                {
                    Thing silver = ThingMaker.MakeThing((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver));
                    silver.stackCount = rewardSilver;
                    CaravanInventoryUtility.GiveThing(caravan, silver);
                }

                Messages.Message("HD_FrontierProgram_Courier_Done".Translate(settlement.Label, rewardSilver),
                    caravan, MessageTypeDefOf.PositiveEvent, true);
                quest.End(QuestEndOutcome.Success, sendLetter: false);
                GameComponent_FrontierProgram.Current?.CompleteStep(stage);
            }
            else
            {
                Messages.Message("HD_FrontierProgram_Courier_Progress".Translate(deliveredCount, requiredCount, Remaining),
                    caravan, MessageTypeDefOf.PositiveEvent, false);
            }
        }

        protected override string Goals => "HD_FrontierProgram_Goal_Courier".Translate(
            parcelDef?.label ?? "?", deliveredCount, requiredCount).Resolve();

        protected override string Notes => "HD_FrontierProgram_Note_Courier".Translate().Resolve();

        protected override string ExtraReward => rewardSilver > 0
            ? "HD_Delivery_RewardSilver".Translate(rewardSilver).Resolve()
            : null;

        public override void ForceComplete()
        {
            deliveredCount = requiredCount;
            if (quest.State == QuestState.Ongoing)
            {
                quest.End(QuestEndOutcome.Success, sendLetter: false);
            }

            GameComponent_FrontierProgram.Current?.CompleteStep(stage);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref parcelDef, "parcelDef");
            Scribe_Values.Look(ref requiredCount, "requiredCount", 20);
            Scribe_Values.Look(ref deliveredCount, "deliveredCount");
            Scribe_Values.Look(ref rewardSilver, "rewardSilver", 60);
        }
    }

    [HarmonyPatch(typeof(Settlement), nameof(Settlement.GetCaravanGizmos))]
    public static class Patch_Settlement_FrontierCourierGizmo
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> gizmos, Settlement __instance, Caravan caravan)
        {
            foreach (Gizmo g in gizmos)
            {
                yield return g;
            }

            Faction low = GameComponent_HighContact.LowFaction;
            if (__instance == null || caravan == null || low == null || __instance.Faction != low || low.HostileTo(Faction.OfPlayer))
            {
                yield break;
            }

            foreach (QuestPart_FrontierCourier part in QuestPart_FrontierCourier.ActiveParts())
            {
                if (part.Remaining <= 0) continue;
                yield return new Command_Action
                {
                    defaultLabel = "HD_FrontierProgram_Courier_Gizmo".Translate(part.parcelDef?.label ?? "?", part.Remaining),
                    defaultDesc = "HD_FrontierProgram_Courier_GizmoDesc".Translate(__instance.Label, part.deliveredCount, part.requiredCount),
                    icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/Trade", false),
                    action = () => part.TryDeliver(caravan, __instance)
                };
            }
        }
    }

    // =========================================================================
    // 2. Mid-Task: Survey ("측량 말뚝" / "Survey Stakes")
    //    Spawns 2 nearby survey sites on the world map. Player visits both
    //    with a caravan to log geological/oil readings.
    // =========================================================================

    public sealed class QuestNode_Root_FrontierSurvey : QuestNode_Root_FrontierProgram
    {
        public int siteCount = 2;
        public IntRange tileDistance = new IntRange(3, 7);
        public int rewardSilver = 70;

        protected override bool TestRunInt(Slate slate) => base.TestRunInt(slate) && Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            slate.Set("siteCount", siteCount);

            List<WorldObject_SurveyPoint> sites = new List<WorldObject_SurveyPoint>();
            WorldObjectDef woDef = DefDatabase<WorldObjectDef>.GetNamed("HD_SurveyPoint");
            if (home != null && woDef != null)
            {
                for (int i = 0; i < siteCount; i++)
                {
                    if (HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, tileDistance, out PlanetTile tile))
                    {
                        WorldObject_SurveyPoint site = (WorldObject_SurveyPoint)WorldObjectMaker.MakeWorldObject(woDef);
                        site.Tile = tile;
                        site.SetFaction(GameComponent_HighContact.LowFaction);
                        Find.WorldObjects.Add(site);
                        sites.Add(site);
                    }
                }
            }

            quest.AddPart(new QuestPart_FrontierSurvey
            {
                stage = stage,
                sites = sites,
                totalSites = Math.Max(1, sites.Count),
                rewardSilver = rewardSilver,
            });
        }
    }

    public sealed class QuestPart_FrontierSurvey : QuestPart_FrontierProgramStatus
    {
        public List<WorldObject_SurveyPoint> sites = new List<WorldObject_SurveyPoint>();
        public int totalSites = 2;
        public int surveyedCount;
        public int rewardSilver = 70;

        public static QuestPart_FrontierSurvey ForSite(WorldObject_SurveyPoint site) =>
            Find.QuestManager?.QuestsListForReading
                .Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_FrontierSurvey>())
                .FirstOrDefault(p => p.sites != null && p.sites.Contains(site));

        public void SurveySite(Caravan caravan, WorldObject_SurveyPoint site)
        {
            if (caravan == null || site == null || quest.State != QuestState.Ongoing)
            {
                return;
            }

            sites.Remove(site);
            if (site.Spawned)
            {
                site.Destroy();
            }

            surveyedCount++;

            if (surveyedCount >= totalSites || sites.Count == 0)
            {
                if (rewardSilver > 0)
                {
                    Thing silver = ThingMaker.MakeThing((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver));
                    silver.stackCount = rewardSilver;
                    CaravanInventoryUtility.GiveThing(caravan, silver);
                }

                Messages.Message("HD_FrontierProgram_Survey_Done".Translate(rewardSilver),
                    caravan, MessageTypeDefOf.PositiveEvent, true);
                quest.End(QuestEndOutcome.Success, sendLetter: false);
                GameComponent_FrontierProgram.Current?.CompleteStep(stage);
            }
            else
            {
                Messages.Message("HD_FrontierProgram_Survey_Progress".Translate(surveyedCount, totalSites),
                    caravan, MessageTypeDefOf.PositiveEvent, false);
            }
        }

        protected override string Goals => "HD_FrontierProgram_Goal_Survey".Translate(surveyedCount, totalSites).Resolve();

        protected override string ExtraReward => rewardSilver > 0
            ? "HD_Delivery_RewardSilver".Translate(rewardSilver).Resolve()
            : null;

        public override void Cleanup()
        {
            base.Cleanup();
            if (sites != null)
            {
                foreach (WorldObject_SurveyPoint s in sites.ToList())
                {
                    if (s != null && s.Spawned) s.Destroy();
                }
            }
        }

        public override void ForceComplete()
        {
            surveyedCount = totalSites;
            Cleanup();
            if (quest.State == QuestState.Ongoing)
            {
                quest.End(QuestEndOutcome.Success, sendLetter: false);
            }

            GameComponent_FrontierProgram.Current?.CompleteStep(stage);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref sites, "sites", LookMode.Reference);
            Scribe_Values.Look(ref totalSites, "totalSites", 2);
            Scribe_Values.Look(ref surveyedCount, "surveyedCount");
            Scribe_Values.Look(ref rewardSilver, "rewardSilver", 70);
            if (sites == null) sites = new List<WorldObject_SurveyPoint>();
        }
    }

    public sealed class WorldObject_SurveyPoint : WorldObject
    {
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(caravan))
            {
                yield return opt;
            }

            QuestPart_FrontierSurvey part = QuestPart_FrontierSurvey.ForSite(this);
            if (part == null) yield break;

            foreach (FloatMenuOption opt in CaravanArrivalAction_SurveyPoint.GetFloatMenuOptions(caravan, this))
            {
                yield return opt;
            }
        }

        public override IEnumerable<Gizmo> GetCaravanGizmos(Caravan caravan)
        {
            foreach (Gizmo g in base.GetCaravanGizmos(caravan))
            {
                yield return g;
            }

            QuestPart_FrontierSurvey part = QuestPart_FrontierSurvey.ForSite(this);
            if (part == null) yield break;

            yield return new Command_Action
            {
                defaultLabel = "HD_FrontierProgram_Survey_Gizmo".Translate(),
                defaultDesc = "HD_FrontierProgram_Survey_GizmoDesc".Translate(),
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/ViewQuest", false),
                action = () => part.SurveySite(caravan, this)
            };
        }
    }

    public sealed class CaravanArrivalAction_SurveyPoint : CaravanArrivalAction
    {
        private WorldObject_SurveyPoint site;

        public CaravanArrivalAction_SurveyPoint() { }
        public CaravanArrivalAction_SurveyPoint(WorldObject_SurveyPoint site) { this.site = site; }

        public override string Label => "HD_FrontierProgram_Survey_Gizmo".Translate();
        public override string ReportString => "HD_FrontierProgram_Survey_Report".Translate();

        public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
        {
            FloatMenuAcceptanceReport baseReport = base.StillValid(caravan, destinationTile);
            if (!baseReport) return baseReport;
            return site != null && site.Spawned && site.Tile == destinationTile && QuestPart_FrontierSurvey.ForSite(site) != null;
        }

        public override void Arrived(Caravan caravan)
        {
            QuestPart_FrontierSurvey.ForSite(site)?.SurveySite(caravan, site);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref site, "site");
        }

        public static IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan, WorldObject_SurveyPoint site)
        {
            return CaravanArrivalActionUtility.GetFloatMenuOptions(
                () => site != null && site.Spawned && QuestPart_FrontierSurvey.ForSite(site) != null,
                () => new CaravanArrivalAction_SurveyPoint(site),
                "HD_FrontierProgram_Survey_Gizmo".Translate(),
                caravan, site.Tile, site);
        }
    }

    // =========================================================================
    // 3. Mid-Task: Relay Repair ("끊긴 전신선" / "Downed Line")
    //    Spawns 1 nearby downed telegraph relay station. Player brings
    //    components & steel by caravan to repair it.
    // =========================================================================

    public sealed class QuestNode_Root_FrontierRelayRepair : QuestNode_Root_FrontierProgram
    {
        public List<ThingDefCountClass> requiredMaterials = new List<ThingDefCountClass>();
        public IntRange tileDistance = new IntRange(3, 8);
        public int rewardSilver = 80;

        protected override bool TestRunInt(Slate slate) => base.TestRunInt(slate) && Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            slate.Set("materialsList", string.Join(", ", requiredMaterials.Select(m => $"{m.thingDef.label} x{m.count}")));

            WorldObject_RelayRepairPoint relay = null;
            WorldObjectDef woDef = DefDatabase<WorldObjectDef>.GetNamed("HD_RelayRepairPoint");
            if (home != null && woDef != null && HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, tileDistance, out PlanetTile tile))
            {
                relay = (WorldObject_RelayRepairPoint)WorldObjectMaker.MakeWorldObject(woDef);
                relay.Tile = tile;
                relay.SetFaction(GameComponent_HighContact.LowFaction);
                Find.WorldObjects.Add(relay);
            }

            quest.AddPart(new QuestPart_FrontierRelayRepair
            {
                stage = stage,
                relaySite = relay,
                requiredMaterials = requiredMaterials.ToList(),
                rewardSilver = rewardSilver,
            });
        }
    }

    public sealed class QuestPart_FrontierRelayRepair : QuestPart_FrontierProgramStatus
    {
        public WorldObject_RelayRepairPoint relaySite;
        public List<ThingDefCountClass> requiredMaterials = new List<ThingDefCountClass>();
        public int rewardSilver = 80;
        public bool repaired;

        public static QuestPart_FrontierRelayRepair ForSite(WorldObject_RelayRepairPoint site) =>
            Find.QuestManager?.QuestsListForReading
                .Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_FrontierRelayRepair>())
                .FirstOrDefault(p => p.relaySite == site);

        public void TryRepair(Caravan caravan)
        {
            if (repaired || caravan == null || quest.State != QuestState.Ongoing)
            {
                return;
            }

            List<string> missing = new List<string>();
            foreach (ThingDefCountClass req in requiredMaterials)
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
                Messages.Message("HD_Delivery_MissingGoods".Translate(string.Join(", ", missing)),
                    caravan, MessageTypeDefOf.RejectInput, false);
                return;
            }

            foreach (ThingDefCountClass req in requiredMaterials)
            {
                int left = req.count;
                foreach (Thing item in CaravanInventoryUtility.AllInventoryItems(caravan).Where(t => t.def == req.thingDef).ToList())
                {
                    if (left <= 0) break;
                    int take = Math.Min(left, item.stackCount);
                    if (take >= item.stackCount) item.Destroy(DestroyMode.Vanish);
                    else item.SplitOff(take).Destroy(DestroyMode.Vanish);
                    left -= take;
                }
            }

            repaired = true;
            if (relaySite != null && relaySite.Spawned)
            {
                relaySite.Destroy();
            }

            if (rewardSilver > 0)
            {
                Thing silver = ThingMaker.MakeThing((DefDatabase<ThingDef>.GetNamedSilentFail("HD_Money") ?? ThingDefOf.Silver));
                silver.stackCount = rewardSilver;
                CaravanInventoryUtility.GiveThing(caravan, silver);
            }

            Messages.Message("HD_FrontierProgram_Relay_Done".Translate(rewardSilver),
                caravan, MessageTypeDefOf.PositiveEvent, true);
            quest.End(QuestEndOutcome.Success, sendLetter: false);
            GameComponent_FrontierProgram.Current?.CompleteStep(stage);
        }

        protected override string Goals => "HD_FrontierProgram_Goal_RelayRepair".Translate(
            string.Join(", ", requiredMaterials.Select(m => $"{m.thingDef.label} x{m.count}"))).Resolve();

        protected override string ExtraReward => rewardSilver > 0
            ? "HD_Delivery_RewardSilver".Translate(rewardSilver).Resolve()
            : null;

        public override void Cleanup()
        {
            base.Cleanup();
            if (relaySite != null && relaySite.Spawned)
            {
                relaySite.Destroy();
            }
        }

        public override void ForceComplete()
        {
            repaired = true;
            Cleanup();
            if (quest.State == QuestState.Ongoing)
            {
                quest.End(QuestEndOutcome.Success, sendLetter: false);
            }

            GameComponent_FrontierProgram.Current?.CompleteStep(stage);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref relaySite, "relaySite");
            Scribe_Collections.Look(ref requiredMaterials, "requiredMaterials", LookMode.Deep);
            Scribe_Values.Look(ref rewardSilver, "rewardSilver", 80);
            Scribe_Values.Look(ref repaired, "repaired");
            if (requiredMaterials == null) requiredMaterials = new List<ThingDefCountClass>();
        }
    }

    public sealed class WorldObject_RelayRepairPoint : WorldObject
    {
        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan)
        {
            foreach (FloatMenuOption opt in base.GetFloatMenuOptions(caravan))
            {
                yield return opt;
            }

            if (QuestPart_FrontierRelayRepair.ForSite(this) == null) yield break;
            foreach (FloatMenuOption opt in CaravanArrivalAction_RelayRepair.GetFloatMenuOptions(caravan, this))
            {
                yield return opt;
            }
        }

        public override IEnumerable<Gizmo> GetCaravanGizmos(Caravan caravan)
        {
            foreach (Gizmo g in base.GetCaravanGizmos(caravan))
            {
                yield return g;
            }

            QuestPart_FrontierRelayRepair part = QuestPart_FrontierRelayRepair.ForSite(this);
            if (part == null) yield break;

            yield return new Command_Action
            {
                defaultLabel = "HD_FrontierProgram_Relay_Gizmo".Translate(),
                defaultDesc = "HD_FrontierProgram_Relay_GizmoDesc".Translate(),
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/ViewQuest", false),
                action = () => part.TryRepair(caravan)
            };
        }
    }

    public sealed class CaravanArrivalAction_RelayRepair : CaravanArrivalAction
    {
        private WorldObject_RelayRepairPoint site;

        public CaravanArrivalAction_RelayRepair() { }
        public CaravanArrivalAction_RelayRepair(WorldObject_RelayRepairPoint site) { this.site = site; }

        public override string Label => "HD_FrontierProgram_Relay_Gizmo".Translate();
        public override string ReportString => "HD_FrontierProgram_Relay_Report".Translate();

        public override FloatMenuAcceptanceReport StillValid(Caravan caravan, PlanetTile destinationTile)
        {
            FloatMenuAcceptanceReport baseReport = base.StillValid(caravan, destinationTile);
            if (!baseReport) return baseReport;
            return site != null && site.Spawned && site.Tile == destinationTile && QuestPart_FrontierRelayRepair.ForSite(site) != null;
        }

        public override void Arrived(Caravan caravan)
        {
            QuestPart_FrontierRelayRepair.ForSite(site)?.TryRepair(caravan);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref site, "site");
        }

        public static IEnumerable<FloatMenuOption> GetFloatMenuOptions(Caravan caravan, WorldObject_RelayRepairPoint site)
        {
            return CaravanArrivalActionUtility.GetFloatMenuOptions(
                () => site != null && site.Spawned && QuestPart_FrontierRelayRepair.ForSite(site) != null,
                () => new CaravanArrivalAction_RelayRepair(site),
                "HD_FrontierProgram_Relay_Gizmo".Translate(),
                caravan, site.Tile, site);
        }
    }

    // =========================================================================
    // 4. Converged Finale: Inspection ("실사단 방문" / "The Inspector")
    //    Short 2-day visit by 2 Mercantile Association inspectors.
    //    NO warning of danger in the quest text. Mid-visit, an Outlaw Gang
    //    (HD_OutlawGang) with an old grudge against the Association raids
    //    the settlement.
    // =========================================================================

    public sealed class QuestNode_Root_FrontierInspection : QuestNode_Root_FrontierProgram
    {
        public int visitDays = 2;
        public int inspectorCount = 2;

        protected override bool TestRunInt(Slate slate) => base.TestRunInt(slate) && Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            slate.Set("visitDays", visitDays);
            slate.Set("inspectorCount", inspectorCount);

            int now = Find.TickManager?.TicksGame ?? 0;
            int totalTicks = visitDays * GenDate.TicksPerDay;
            int raidDelay = Rand.Range(18, 28) * GenDate.TicksPerHour;
            if (raidDelay >= totalTicks - 6 * GenDate.TicksPerHour)
            {
                raidDelay = Math.Max(GenDate.TicksPerHour * 6, totalTicks / 2);
            }

            QuestPart_FrontierInspection part = new QuestPart_FrontierInspection
            {
                stage = stage,
                mapParent = home?.Parent,
                inspectorCount = inspectorCount,
                visitEndTick = now + totalTicks,
                raidTick = now + raidDelay,
            };
            quest.AddPart(part);
            part.SpawnInspectors(home);
        }
    }

    public sealed class QuestPart_FrontierInspection : QuestPart_FrontierProgramStatus
    {
        public MapParent mapParent;
        public int inspectorCount = 2;
        public int visitEndTick;
        public int raidTick;
        public bool raidFired;
        public bool finished;
        public List<Pawn> inspectors = new List<Pawn>();

        public void SpawnInspectors(Map map)
        {
            if (map == null || inspectors.Count > 0) return;
            Faction low = GameComponent_HighContact.LowFaction;
            if (low == null) return;

            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("HD_WW_HelodSettler") ?? low.def.basicMemberKind ?? PawnKindDefOf.Colonist;
            if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c), map, CellFinder.EdgeRoadChance_Neutral, out IntVec3 entry))
            {
                entry = DropCellFinder.TradeDropSpot(map);
            }

            IntVec3 chillSpot = DropCellFinder.TradeDropSpot(map);
            if (!chillSpot.IsValid) chillSpot = map.Center;

            for (int i = 0; i < inspectorCount; i++)
            {
                PawnGenerationRequest req = new PawnGenerationRequest(kind, low, PawnGenerationContext.NonPlayer, tile: map.Tile, forceGenerateNewPawn: true);
                Pawn p = PawnGenerator.GeneratePawn(req);
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 4), map);
                inspectors.Add(p);
            }

            if (inspectors.Count > 0)
            {
                LordMaker.MakeNewLord(low, new LordJob_VisitColony(low, chillSpot), map, inspectors);
            }
        }

        public override bool CheckDone()
        {
            if (finished || quest.State != QuestState.Ongoing || Find.TickManager == null) return false;

            int now = Find.TickManager.TicksGame;
            Map map = mapParent?.Map ?? Find.AnyPlayerHomeMap;

            // Fail if every inspector is dead.
            if (inspectors.Count > 0 && inspectors.All(p => p == null || p.Dead || p.Destroyed))
            {
                finished = true;
                Messages.Message("HD_FrontierProgram_Inspection_Failed".Translate(), MessageTypeDefOf.NegativeEvent, true);
                quest.End(QuestEndOutcome.Fail, sendLetter: false);
                return false;
            }

            // Mid-visit Outlaw Gang grudge raid.
            if (!raidFired && now >= raidTick && map != null)
            {
                raidFired = true;
                SpawnOutlawGrudgeRaid(map);
            }

            // Visit complete.
            if (now >= visitEndTick)
            {
                finished = true;
                SendInspectorsHome(map);
                quest.End(QuestEndOutcome.Success, sendLetter: false);
                return true;
            }

            return false;
        }

        private void SpawnOutlawGrudgeRaid(Map map)
        {
            Faction gangFaction = OutlawGangReplacement.GangFaction();
            if (gangFaction == null) return;

            int colonistCount = map.mapPawns.FreeColonistsSpawnedCount;
            int gangSize = Math.Max(4, Math.Min(7, colonistCount + 1));
            List<Pawn> gang = OutlawGangReplacement.Generate(gangFaction, map.Tile, gangSize);
            if (gang.NullOrEmpty()) return;

            if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c), map, CellFinder.EdgeRoadChance_Hostile, out IntVec3 entry))
            {
                entry = CellFinder.RandomEdgeCell(map);
            }

            foreach (Pawn p in gang)
            {
                GenSpawn.Spawn(p, CellFinder.RandomClosewalkCellNear(entry, map, 5), map);
            }

            LordMaker.MakeNewLord(gangFaction, new LordJob_AssaultColony(gangFaction), map, gang);

            Find.LetterStack?.ReceiveLetter(
                "HD_FrontierProgram_GrudgeRaid_Label".Translate(),
                "HD_FrontierProgram_GrudgeRaid_Text".Translate(gang.Count),
                LetterDefOf.ThreatBig,
                new TargetInfo(entry, map));
        }

        private void SendInspectorsHome(Map map)
        {
            if (map == null) return;
            List<Pawn> alive = inspectors.Where(p => p != null && !p.Dead && p.Spawned && p.Map == map).ToList();
            if (alive.Count == 0) return;

            Faction low = alive[0].Faction;
            foreach (Pawn p in alive)
            {
                p.GetLord()?.RemovePawn(p);
            }

            LordMaker.MakeNewLord(low, new LordJob_ExitMapBest(LocomotionUrgency.Jog, canDig: true, canDefendSelf: true), map, alive);
        }

        protected override string Goals
        {
            get
            {
                int left = Math.Max(0, visitEndTick - (Find.TickManager?.TicksGame ?? 0));
                int alive = inspectors.Count(p => p != null && !p.Dead && !p.Destroyed);
                return "HD_FrontierProgram_Goal_Inspection".Translate(alive, inspectorCount, left.ToStringTicksToPeriod()).Resolve();
            }
        }

        public override void ForceComplete()
        {
            finished = true;
            SendInspectorsHome(mapParent?.Map ?? Find.AnyPlayerHomeMap);
            if (quest.State == QuestState.Ongoing)
            {
                quest.End(QuestEndOutcome.Success, sendLetter: false);
            }

            GameComponent_FrontierProgram.Current?.CompleteStep(stage);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref mapParent, "mapParent");
            Scribe_Values.Look(ref inspectorCount, "inspectorCount", 2);
            Scribe_Values.Look(ref visitEndTick, "visitEndTick");
            Scribe_Values.Look(ref raidTick, "raidTick");
            Scribe_Values.Look(ref raidFired, "raidFired");
            Scribe_Values.Look(ref finished, "finished");
            Scribe_Collections.Look(ref inspectors, "inspectors", LookMode.Reference);
            if (inspectors == null) inspectors = new List<Pawn>();
        }
    }
}
