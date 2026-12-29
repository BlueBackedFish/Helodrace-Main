using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helodrace.Economy;
using Helodrace.Economy.ProductionContracts;
using RimWorld;
using RimWorld.Planet;
using RimWorld.QuestGen;
using UnityEngine;
using Verse;

namespace Helodrace.Questlines
{
    public enum OilRigGuardState
    {
        AwaitingDispatch,
        OnDuty,
        EncounterActive,
        ReadyToReturn,
        Done
    }

    /// <summary>
    /// Continental Petroleum drilling-site guard assignment: lend colonists for a few days.
    /// When <see cref="hasRaid"/> is true, an encounter map opens mid-shift and the player directly commands the guards.
    /// </summary>
    public sealed class QuestNode_Root_OilRigGuard : QuestNode
    {
        public TelegraphCompany company = TelegraphCompany.ContinentalPetroleum;
        public int requiredColonists = 2;
        public float durationDays = 4f;
        public bool hasRaid;
        public bool heavyRig;
        public bool isOilRig = true;
        public string siteStyle = "OilRig";
        public bool protectAlliedSite;
        public float raidTriggerDay = 2f;
        public float raidPoints = 450f;
        public int raidWaves = 1;
        public int rewardSilver = 300;
        public float rewardTrust = 10f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        [MustTranslate] public string objective;

        protected override bool TestRunInt(Slate slate) => Find.AnyPlayerHomeMap != null;

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Map home = slate.Get<Map>("map") ?? Find.AnyPlayerHomeMap;
            slate.Set("colonistCount", requiredColonists);
            slate.Set("durationDays", durationDays.ToString("0.#"));

            string accepted = slate.Get<string>("inSignal");
            QuestPart_OilRigGuard part = new QuestPart_OilRigGuard
            {
                inSignalEnable = accepted,
                company = company,
                homeMapParent = home?.Parent,
                requiredColonists = requiredColonists,
                durationTicks = Math.Max(GenDate.TicksPerDay, Mathf.RoundToInt(durationDays * GenDate.TicksPerDay)),
                hasRaid = hasRaid,
                heavyRig = heavyRig,
                isOilRig = isOilRig,
                siteStyle = siteStyle,
                protectAlliedSite = protectAlliedSite,
                raidTriggerTicks = Math.Max(GenDate.TicksPerHour * 6, Mathf.RoundToInt(raidTriggerDay * GenDate.TicksPerDay)),
                raidPoints = raidPoints,
                raidWaves = Math.Max(1, raidWaves),
                rewardSilver = rewardSilver,
                rewardTrust = rewardTrust,
                rewardItems = rewardItems.ToList(),
                objective = objective,
            };
            quest.AddPart(part);
        }
    }

    public sealed class QuestPart_OilRigGuard : QuestPartActivable, IQuestBriefSource, IForceCompletable
    {
        private const int CheckInterval = 120;
        private const int WaveIntervalTicks = 5000;
        private const int AutoReturnDelayTicks = GenDate.TicksPerHour * 12;

        public TelegraphCompany company = TelegraphCompany.ContinentalPetroleum;
        public MapParent homeMapParent;
        public int requiredColonists = 2;
        public int durationTicks = GenDate.TicksPerDay * 4;
        public bool hasRaid;
        public bool heavyRig;
        public bool isOilRig = true;
        public string siteStyle = "OilRig";
        public bool protectAlliedSite;
        public int raidTriggerTicks = GenDate.TicksPerDay * 2;
        public float raidPoints = 450f;
        public int raidWaves = 1;
        public int rewardSilver = 300;
        public float rewardTrust = 10f;
        public List<ThingDefCountClass> rewardItems = new List<ThingDefCountClass>();
        public string objective;

        public OilRigGuardState guardState = OilRigGuardState.AwaitingDispatch;
        public List<Pawn> lentColonists = new List<Pawn>();
        public int dispatchTick = -1;
        public int encounterStartTick = -1;
        public int nextWaveTick = -1;
        public int wavesSpawned;
        public int autoReturnTick = -1;
        public Site encounterSite;
        public Faction raidFaction;
        public List<int> originalGearIds = new List<int>();

        public static bool IsProtectedAlliedMap(Map map) =>
            map != null && Find.QuestManager != null && Find.QuestManager.QuestsListForReading
                .Where(q => q.State == QuestState.Ongoing)
                .SelectMany(q => q.PartsListForReading.OfType<QuestPart_OilRigGuard>())
                .Any(p => p.protectAlliedSite && p.encounterSite is { HasMap: true } && p.encounterSite.Map == map);

        public Map HomeMap => homeMapParent?.Map ?? Find.AnyPlayerHomeMap;

        public string ActionLabel => guardState switch
        {
            OilRigGuardState.AwaitingDispatch when quest.State == QuestState.Ongoing =>
                "HD_OilRigGuard_DispatchButton".Translate(requiredColonists).Resolve(),
            OilRigGuardState.EncounterActive when encounterSite is { HasMap: true } =>
                "HD_OilRigGuard_JumpButton".Translate().Resolve(),
            OilRigGuardState.ReadyToReturn when quest.State == QuestState.Ongoing =>
                "HD_OilRigGuard_ReturnButton".Translate().Resolve(),
            _ => null
        };

        public void InvokeAction()
        {
            if (guardState == OilRigGuardState.AwaitingDispatch)
            {
                OpenDispatchDialog();
            }
            else if (guardState == OilRigGuardState.EncounterActive)
            {
                JumpToEncounter();
            }
            else if (guardState == OilRigGuardState.ReadyToReturn)
            {
                ReturnColonistsAndComplete();
            }
        }

        public void OpenDispatchDialog()
        {
            if (guardState != OilRigGuardState.AwaitingDispatch || quest.State != QuestState.Ongoing)
            {
                return;
            }

            Map map = HomeMap;
            if (map == null)
            {
                return;
            }

            Find.WindowStack.Add(new Dialog_SelectOilRigGuards(this, map));
        }

        public void Dispatch(List<Pawn> selected)
        {
            if (guardState != OilRigGuardState.AwaitingDispatch || selected == null || selected.Count < requiredColonists)
            {
                return;
            }

            lentColonists.Clear();
            originalGearIds.Clear();
            foreach (Pawn pawn in selected)
            {
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                {
                    continue;
                }

                RecordOwnedGear(pawn);
                if (pawn.Spawned)
                {
                    homeMapParent ??= pawn.Map?.Parent;
                    pawn.DeSpawn(DestroyMode.Vanish);
                }

                if (!pawn.IsWorldPawn())
                {
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.KeepForever);
                }

                lentColonists.Add(pawn);
            }

            if (lentColonists.Count == 0)
            {
                return;
            }

            dispatchTick = Find.TickManager.TicksGame;
            guardState = OilRigGuardState.OnDuty;
            Messages.Message("HD_OilRigGuard_Dispatched".Translate(lentColonists.Count, (durationTicks / (float)GenDate.TicksPerDay).ToString("0.#")),
                MessageTypeDefOf.PositiveEvent, false);
        }

        public void JumpToEncounter()
        {
            if (encounterSite is not { HasMap: true })
            {
                return;
            }

            Pawn focus = lentColonists.FirstOrDefault(p => p != null && p.Spawned && p.Map == encounterSite.Map);
            if (focus != null)
            {
                CameraJumper.TryJumpAndSelect(focus);
            }
            else
            {
                CameraJumper.TryJump(new GlobalTargetInfo(encounterSite.Map.Center, encounterSite.Map));
            }
        }

        protected override void Enable(SignalArgs receivedArgs)
        {
            base.Enable(receivedArgs);
            if (guardState == OilRigGuardState.AwaitingDispatch)
            {
                SendGuardLetter("HD_OilRigGuard_ReadyLabel".Translate(quest.name),
                    "HD_OilRigGuard_ReadyText".Translate(requiredColonists, (durationTicks / (float)GenDate.TicksPerDay).ToString("0.#")),
                    LetterDefOf.PositiveEvent);
            }
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State != QuestPartState.Enabled || Find.TickManager == null || Find.TickManager.TicksGame % CheckInterval != 0)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (guardState == OilRigGuardState.OnDuty)
            {
                int elapsed = now - dispatchTick;
                if (hasRaid && elapsed >= raidTriggerTicks)
                {
                    StartEncounter(now);
                }
                else if (!hasRaid && elapsed >= durationTicks)
                {
                    ReturnColonistsAndComplete();
                }
            }
            else if (guardState == OilRigGuardState.EncounterActive)
            {
                TickEncounter(now);
            }
            else if (guardState == OilRigGuardState.ReadyToReturn)
            {
                if (autoReturnTick > 0 && now >= autoReturnTick)
                {
                    ReturnColonistsAndComplete();
                }
            }
        }

        private void StartEncounter(int now)
        {
            Map home = HomeMap;
            if (home == null)
            {
                ReturnColonistsAndComplete();
                return;
            }

            raidFaction = Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: false)
                ?? Find.FactionManager.RandomEnemyFaction(allowNonHumanlike: true);
            if (raidFaction == null || !HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, new IntRange(2, 6), out PlanetTile tile))
            {
                // Fallback: finish peacefully if no valid tile or enemy faction exists.
                ReturnColonistsAndComplete();
                return;
            }

            encounterSite = SiteMaker.MakeSite(Enumerable.Empty<SitePartDef>(), tile, raidFaction, ifHostileThenMustRemainHostile: false);
            encounterSite.customLabel = ResolveSiteLabel();
            Find.WorldObjects.Add(encounterSite);

            Map map = GetOrGenerateMapUtility.GetOrGenerateMap(encounterSite.Tile, new IntVec3(110, 1, 110), null);
            if (map == null)
            {
                CleanupEncounterSite();
                ReturnColonistsAndComplete();
                return;
            }

            IntVec3 center = map.Center;
            BuildDrillingCompound(map, center, heavyRig, isOilRig, siteStyle);
            if (protectAlliedSite)
            {
                SpawnAlliedDefenders(map, center);
            }

            foreach (Pawn pawn in lentColonists.ToList())
            {
                if (pawn == null || pawn.Dead || pawn.Destroyed)
                {
                    continue;
                }

                IntVec3 spawnCell = CellFinder.RandomClosewalkCellNear(center, map, 6, c => c.Standable(map));
                if (!spawnCell.IsValid)
                {
                    spawnCell = center;
                }

                GenSpawn.Spawn(pawn, spawnCell, map);
                if (pawn.drafter != null)
                {
                    pawn.drafter.Drafted = true;
                }
            }

            guardState = OilRigGuardState.EncounterActive;
            encounterStartTick = now;
            wavesSpawned = 0;

            float wave1Points = raidWaves > 1 ? raidPoints * 0.55f : raidPoints;
            SpawnRaidWave(map, wave1Points);
            wavesSpawned = 1;
            nextWaveTick = raidWaves > 1 ? now + WaveIntervalTicks : -1;

            SendGuardLetter("HD_OilRigGuard_RaidLabel".Translate(quest.name),
                "HD_OilRigGuard_RaidText".Translate(raidFaction.Name, raidWaves > 1 ? "HD_OilRigGuard_RaidWavesNote".Translate().Resolve() : string.Empty),
                LetterDefOf.ThreatBig);
        }

        private void SpawnRaidWave(Map map, float points)
        {
            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = raidFaction,
                points = Math.Max(150f, points),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn,
                forced = true,
                silent = false,
            };
            IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
        }

        private void TickEncounter(int now)
        {
            if (encounterSite == null || encounterSite.Destroyed || !encounterSite.HasMap)
            {
                FailGuardMission();
                return;
            }

            Map map = encounterSite.Map;
            if (wavesSpawned < raidWaves && nextWaveTick > 0 && now >= nextWaveTick)
            {
                SpawnRaidWave(map, raidPoints * 0.65f);
                wavesSpawned++;
                nextWaveTick = wavesSpawned < raidWaves ? now + WaveIntervalTicks : -1;
                Messages.Message("HD_OilRigGuard_NextWave".Translate(), new LookTargets(new GlobalTargetInfo(map.Center, map)), MessageTypeDefOf.ThreatBig);
                return;
            }

            bool anyAlive = lentColonists.Any(p => p != null && !p.Dead && !p.Destroyed);
            if (!anyAlive)
            {
                FailGuardMission();
                return;
            }

            // Wait at least 300 ticks after the last wave so raiders have fully entered before checking victory.
            if (wavesSpawned >= raidWaves && now >= encounterStartTick + 300 && !GenHostility.AnyHostileActiveThreatToPlayer(map, countDormantPawnsAsHostile: false))
            {
                guardState = OilRigGuardState.ReadyToReturn;
                autoReturnTick = now + AutoReturnDelayTicks;
                SendGuardLetter("HD_OilRigGuard_SecuredLabel".Translate(quest.name),
                    "HD_OilRigGuard_SecuredText".Translate(),
                    LetterDefOf.PositiveEvent);
            }
        }

        public void ReturnColonistsAndComplete()
        {
            if (guardState == OilRigGuardState.Done)
            {
                return;
            }

            guardState = OilRigGuardState.Done;
            Map home = HomeMap;
            if (home != null)
            {
                IntVec3 dropSpot = DropCellFinder.TradeDropSpot(home);
                foreach (Pawn pawn in lentColonists.ToList())
                {
                    if (pawn == null || pawn.Dead || pawn.Destroyed)
                    {
                        continue;
                    }

                    if (protectAlliedSite)
                    {
                        StripUnownedLoot(pawn);
                    }

                    if (pawn.Spawned)
                    {
                        pawn.DeSpawn(DestroyMode.Vanish);
                    }

                    IntVec3 cell = CellFinder.RandomClosewalkCellNear(dropSpot, home, 6, c => c.Standable(home));
                    if (!cell.IsValid)
                    {
                        cell = dropSpot;
                    }

                    GenSpawn.Spawn(pawn, cell, home);
                }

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

            CleanupEncounterSite();
            GameComponent_CompanyRelations.Current?.AdjustBaseTrust(company, rewardTrust);
            Complete();
            quest.End(QuestEndOutcome.Success, sendLetter: true);
        }

        private void FailGuardMission()
        {
            if (guardState == OilRigGuardState.Done)
            {
                return;
            }

            guardState = OilRigGuardState.Done;
            CleanupEncounterSite();
            Complete();
            quest.End(QuestEndOutcome.Fail, sendLetter: true);
        }

        private void CleanupEncounterSite()
        {
            if (encounterSite != null && !encounterSite.Destroyed)
            {
                if (encounterSite.HasMap)
                {
                    Current.Game.DeinitAndRemoveMap(encounterSite.Map, notifyPlayer: false);
                }

                encounterSite.Destroy();
            }

            encounterSite = null;
        }

        private void SendGuardLetter(string label, string text, LetterDef def)
        {
            LetterDef letterDef = DefDatabase<LetterDef>.GetNamedSilentFail("HD_OilRigGuardLetter") ?? def;
            ChoiceLetter letter = LetterMaker.MakeLetter(label, text, letterDef, GameComponent_HighContact.LowFaction, quest);
            letter.title = label;
            Find.LetterStack.ReceiveLetter(letter);
        }

        private string ResolveSiteLabel() => siteStyle switch
        {
            "CaravanEscort" => "HD_Harrington_EscortSiteLabel".Translate().Resolve(),
            "AlliedSettlement" => "HD_Harrington_SettlementSiteLabel".Translate().Resolve(),
            _ => (isOilRig ? "HD_OilRigGuard_SiteLabel" : "HD_DebtGuard_SiteLabel").Translate().Resolve(),
        };

        private void RecordOwnedGear(Pawn pawn)
        {
            if (pawn.equipment != null)
            {
                foreach (ThingWithComps eq in pawn.equipment.AllEquipmentListForReading)
                {
                    originalGearIds.Add(eq.thingIDNumber);
                }
            }

            if (pawn.apparel != null)
            {
                foreach (Apparel ap in pawn.apparel.WornApparel)
                {
                    originalGearIds.Add(ap.thingIDNumber);
                }
            }

            if (pawn.inventory?.innerContainer != null)
            {
                foreach (Thing item in pawn.inventory.innerContainer)
                {
                    originalGearIds.Add(item.thingIDNumber);
                }
            }
        }

        private void StripUnownedLoot(Pawn pawn)
        {
            if (originalGearIds == null || originalGearIds.Count == 0)
            {
                return;
            }

            HashSet<int> allowed = new HashSet<int>(originalGearIds);
            if (pawn.inventory?.innerContainer != null)
            {
                foreach (Thing item in pawn.inventory.innerContainer.ToList())
                {
                    if (!allowed.Contains(item.thingIDNumber))
                    {
                        pawn.inventory.innerContainer.Remove(item);
                        item.Destroy(DestroyMode.Vanish);
                    }
                }
            }

            if (pawn.equipment != null)
            {
                foreach (ThingWithComps eq in pawn.equipment.AllEquipmentListForReading.ToList())
                {
                    if (!allowed.Contains(eq.thingIDNumber))
                    {
                        pawn.equipment.DestroyEquipment(eq);
                    }
                }
            }

            if (pawn.apparel != null)
            {
                foreach (Apparel ap in pawn.apparel.WornApparel.ToList())
                {
                    if (!allowed.Contains(ap.thingIDNumber))
                    {
                        pawn.apparel.Remove(ap);
                        ap.Destroy(DestroyMode.Vanish);
                    }
                }
            }
        }

        private static void SpawnAlliedDefenders(Map map, IntVec3 center)
        {
            Faction ally = GameComponent_HighContact.LowFaction;
            if (ally == null || ally.HostileTo(Faction.OfPlayer))
            {
                return;
            }

            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("HD_WW_HelodSettler") ?? PawnKindDefOf.Colonist;
            List<Pawn> guards = new List<Pawn>();
            for (int i = 0; i < 3; i++)
            {
                Pawn p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, ally, PawnGenerationContext.NonPlayer, map.Tile));
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(center, map, 8, c => c.Standable(map));
                GenSpawn.Spawn(p, cell.IsValid ? cell : center, map);
                guards.Add(p);
            }

            if (guards.Count > 0)
            {
                Verse.AI.Group.LordMaker.MakeNewLord(ally, new Verse.AI.Group.LordJob_DefendPoint(center, 18f), map, guards);
            }
        }

        private static void BuildDrillingCompound(Map map, IntVec3 center, bool heavy, bool isOilRig, string style)
        {
            // Clear trees/rocks in a pad around the compound.
            int half = style == "AlliedSettlement" ? 15 : 11;
            CellRect pad = CellRect.CenteredOn(center, half, half).ClipInsideMap(map);
            foreach (IntVec3 c in pad)
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    if (t.def.destroyable && (t.def.plant != null || t.def.mineable || t.def.IsFilth))
                    {
                        t.Destroy(DestroyMode.Vanish);
                    }
                }

                if (c.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Light))
                {
                    map.terrainGrid.SetTerrain(c, TerrainDefOf.PackedDirt);
                }
            }

            if (style == "AlliedSettlement")
            {
                // Allied Helod Mercantile Association outpost: two buildings + perimeter sandbags.
                BuildShack(map, center + new IntVec3(-6, 0, 0), 3);
                BuildShack(map, center + new IntVec3(6, 0, 0), 3);
            }
            else if (style == "CaravanEscort")
            {
                // Roadside caravan camp: campfire + sandbag circle.
                TrySpawnBuilding(map, ThingDefOf.Campfire, center, null);
            }
            else if (isOilRig)
            {
                ThingDef rigDef = DefDatabase<ThingDef>.GetNamedSilentFail(heavy ? "HD_RotaryDrill" : "HD_CableToolRig");
                if (rigDef != null)
                {
                    TrySpawnBuilding(map, rigDef, center, null);
                }

                if (heavy)
                {
                    ThingDef pumpDef = DefDatabase<ThingDef>.GetNamedSilentFail("HD_MetalPumpJack");
                    if (pumpDef != null)
                    {
                        TrySpawnBuilding(map, pumpDef, center + new IntVec3(7, 0, 0), null);
                    }
                }
            }
            else
            {
                BuildShack(map, center, 3);
            }

            // Defensive sandbag clusters on four sides.
            ThingDef sandbags = ThingDefOf.Sandbags;
            ThingDef cloth = ThingDefOf.Cloth;
            for (int d = -2; d <= 2; d++)
            {
                TrySpawnBuilding(map, sandbags, center + new IntVec3(d, 0, 7), cloth);
                TrySpawnBuilding(map, sandbags, center + new IntVec3(d, 0, -7), cloth);
                TrySpawnBuilding(map, sandbags, center + new IntVec3(7, 0, d), cloth);
                TrySpawnBuilding(map, sandbags, center + new IntVec3(-7, 0, d), cloth);
            }

            // Small emergency supply stash (industrial medicine + packaged survival meals).
            IntVec3 stash = center + new IntVec3(-4, 0, -4);
            if (stash.InBounds(map) && stash.Standable(map))
            {
                Thing meds = ThingMaker.MakeThing(ThingDefOf.MedicineIndustrial);
                meds.stackCount = 4;
                GenSpawn.Spawn(meds, stash, map);
            }

            IntVec3 torchSpot = center + new IntVec3(-3, 0, 3);
            TrySpawnBuilding(map, ThingDefOf.TorchLamp, torchSpot, null);
        }

        private static void BuildShack(Map map, IntVec3 origin, int radius)
        {
            ThingDef wall = ThingDefOf.Wall;
            ThingDef wood = ThingDefOf.WoodLog;
            for (int dx = -radius; dx <= radius; dx++)
            {
                for (int dz = -radius; dz <= radius; dz++)
                {
                    if (Math.Abs(dx) != radius && Math.Abs(dz) != radius) continue;
                    if (dx == 0 && dz == -radius)
                    {
                        TrySpawnBuilding(map, ThingDefOf.Door, origin + new IntVec3(dx, 0, dz), wood);
                    }
                    else
                    {
                        TrySpawnBuilding(map, wall, origin + new IntVec3(dx, 0, dz), wood);
                    }
                }
            }
        }

        private static void TrySpawnBuilding(Map map, ThingDef def, IntVec3 pos, ThingDef stuff)
        {
            if (def == null || !pos.InBounds(map))
            {
                return;
            }

            if (def.MadeFromStuff && stuff == null)
            {
                stuff = GenStuff.DefaultStuffFor(def);
            }

            CellRect occupied = GenAdj.OccupiedRect(pos, Rot4.North, def.size);
            if (!occupied.InBounds(map))
            {
                return;
            }

            foreach (IntVec3 c in occupied)
            {
                foreach (Thing existing in c.GetThingList(map).ToList())
                {
                    if (existing.def.category == ThingCategory.Building && existing.def.destroyable)
                    {
                        existing.Destroy(DestroyMode.Vanish);
                    }
                }
            }

            Thing building = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff : null);
            building.SetFactionDirect(GameComponent_HighContact.LowFaction);
            GenSpawn.Spawn(building, pos, map, Rot4.North);
        }

        public void ForceComplete() => ReturnColonistsAndComplete();

        public override string DescriptionPart => Brief.Format();

        public QuestBrief Brief
        {
            get
            {
                string statusLine = guardState switch
                {
                    OilRigGuardState.AwaitingDispatch => "HD_OilRigGuard_Status_Awaiting".Translate(requiredColonists).Resolve(),
                    OilRigGuardState.OnDuty => "HD_OilRigGuard_Status_OnDuty".Translate(
                        lentColonists.Count,
                        Math.Max(0, durationTicks - (Find.TickManager.TicksGame - dispatchTick)).ToStringTicksToPeriod()).Resolve(),
                    OilRigGuardState.EncounterActive => "HD_OilRigGuard_Status_Encounter".Translate().Resolve(),
                    OilRigGuardState.ReadyToReturn => "HD_OilRigGuard_Status_ReadyReturn".Translate().Resolve(),
                    _ => "HD_FrontierProgram_Status_Done".Translate().Resolve()
                };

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
                    Goals = objective + "\n" + statusLine,
                    Notes = protectAlliedSite
                        ? "HD_Harrington_Note_ProtectedSite".Translate().Resolve()
                        : (hasRaid ? "HD_OilRigGuard_Note_Raid".Translate().Resolve() : "HD_OilRigGuard_Note_Quiet".Translate().Resolve()),
                    Rewards = string.Join("\n", rewardLines),
                };
            }
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (guardState != OilRigGuardState.Done && lentColonists.Count > 0)
            {
                Map home = HomeMap;
                if (home != null)
                {
                    IntVec3 spot = DropCellFinder.TradeDropSpot(home);
                    foreach (Pawn pawn in lentColonists)
                    {
                        if (pawn != null && !pawn.Dead && !pawn.Destroyed && !pawn.Spawned)
                        {
                            IntVec3 cell = CellFinder.RandomClosewalkCellNear(spot, home, 6, c => c.Standable(home));
                            GenSpawn.Spawn(pawn, cell.IsValid ? cell : spot, home);
                        }
                    }
                }
            }

            CleanupEncounterSite();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref company, "company", TelegraphCompany.ContinentalPetroleum);
            Scribe_References.Look(ref homeMapParent, "homeMapParent");
            Scribe_Values.Look(ref requiredColonists, "requiredColonists", 2);
            Scribe_Values.Look(ref durationTicks, "durationTicks", GenDate.TicksPerDay * 4);
            Scribe_Values.Look(ref hasRaid, "hasRaid");
            Scribe_Values.Look(ref heavyRig, "heavyRig");
            Scribe_Values.Look(ref isOilRig, "isOilRig", true);
            Scribe_Values.Look(ref siteStyle, "siteStyle", "OilRig");
            Scribe_Values.Look(ref protectAlliedSite, "protectAlliedSite");
            Scribe_Values.Look(ref raidTriggerTicks, "raidTriggerTicks", GenDate.TicksPerDay * 2);
            Scribe_Values.Look(ref raidPoints, "raidPoints", 450f);
            Scribe_Values.Look(ref raidWaves, "raidWaves", 1);
            Scribe_Values.Look(ref rewardSilver, "rewardSilver", 300);
            Scribe_Values.Look(ref rewardTrust, "rewardTrust", 10f);
            Scribe_Collections.Look(ref rewardItems, "rewardItems", LookMode.Deep);
            Scribe_Values.Look(ref objective, "objective");
            Scribe_Values.Look(ref guardState, "guardState", OilRigGuardState.AwaitingDispatch);
            Scribe_Collections.Look(ref lentColonists, "lentColonists", LookMode.Reference);
            Scribe_Values.Look(ref dispatchTick, "dispatchTick", -1);
            Scribe_Values.Look(ref encounterStartTick, "encounterStartTick", -1);
            Scribe_Values.Look(ref nextWaveTick, "nextWaveTick", -1);
            Scribe_Values.Look(ref wavesSpawned, "wavesSpawned");
            Scribe_Values.Look(ref autoReturnTick, "autoReturnTick", -1);
            Scribe_References.Look(ref encounterSite, "encounterSite");
            Scribe_References.Look(ref raidFaction, "raidFaction");
            Scribe_Collections.Look(ref originalGearIds, "originalGearIds", LookMode.Value);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                rewardItems ??= new List<ThingDefCountClass>();
                lentColonists ??= new List<Pawn>();
                lentColonists.RemoveAll(p => p == null);
                originalGearIds ??= new List<int>();
            }
        }
    }

    /// <summary>Interactive letter for dispatching guards, jumping to an active drilling-site raid, or returning home.</summary>
    public sealed class ChoiceLetter_OilRigGuard : ChoiceLetter
    {
        private QuestPart_OilRigGuard Guard => quest?.PartsListForReading.OfType<QuestPart_OilRigGuard>().FirstOrDefault();

        public override bool CanShowInLetterStack => base.CanShowInLetterStack && Guard != null && Guard.guardState != OilRigGuardState.Done;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                QuestPart_OilRigGuard guard = Guard;
                if (ArchivedOnly || guard == null || guard.ActionLabel == null)
                {
                    yield return Option_Close;
                    yield break;
                }

                yield return new DiaOption(guard.ActionLabel) { resolveTree = true, action = guard.InvokeAction };
                yield return Option_ViewInQuestsTab(postpone: true);
                yield return Option_Postpone;
            }
        }
    }

    /// <summary>Colonist picker for lending guards to Continental Petroleum.</summary>
    public sealed class Dialog_SelectOilRigGuards : Window
    {
        private readonly QuestPart_OilRigGuard guard;
        private readonly List<Pawn> candidates;
        private readonly HashSet<Pawn> selected = new HashSet<Pawn>();
        private Vector2 scrollPos;

        public override Vector2 InitialSize => new Vector2(540f, 520f);

        public Dialog_SelectOilRigGuards(QuestPart_OilRigGuard guard, Map map)
        {
            this.guard = guard;
            candidates = map.mapPawns.FreeColonistsSpawned
                .Where(p => !p.Downed && !p.InMentalState && !p.WorkTagIsDisabled(WorkTags.Violent))
                .OrderByDescending(p => p.skills?.GetSkill(SkillDefOf.Shooting)?.Level ?? 0)
                .ToList();
            forcePause = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            closeOnClickedOutside = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 32f), "HD_OilRigGuard_DialogTitle".Translate(guard.requiredColonists));

            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(0f, 34f, inRect.width, 24f),
                "HD_OilRigGuard_DialogCount".Translate(selected.Count, guard.requiredColonists));

            Rect listOut = new Rect(0f, 64f, inRect.width, inRect.height - 116f);
            float rowH = 34f;
            Rect listView = new Rect(0f, 0f, listOut.width - 16f, Math.Max(listOut.height, candidates.Count * rowH));
            Widgets.BeginScrollView(listOut, ref scrollPos, listView);
            for (int i = 0; i < candidates.Count; i++)
            {
                Pawn pawn = candidates[i];
                Rect row = new Rect(0f, i * rowH, listView.width, rowH - 2f);
                if (i % 2 == 1)
                {
                    Widgets.DrawLightHighlight(row);
                }

                bool isChecked = selected.Contains(pawn);
                int shoot = pawn.skills?.GetSkill(SkillDefOf.Shooting)?.Level ?? 0;
                int melee = pawn.skills?.GetSkill(SkillDefOf.Melee)?.Level ?? 0;
                string weapon = pawn.equipment?.Primary?.LabelCap ?? "-";
                string label = $"{pawn.LabelShortCap}  (S:{shoot} / M:{melee})  [{weapon}]";
                bool next = isChecked;
                Widgets.CheckboxLabeled(row.ContractedBy(4f, 0f), label, ref next);
                if (next != isChecked)
                {
                    if (next && selected.Count < guard.requiredColonists)
                    {
                        selected.Add(pawn);
                    }
                    else if (!next)
                    {
                        selected.Remove(pawn);
                    }
                }
            }

            Widgets.EndScrollView();

            if (candidates.Count < guard.requiredColonists)
            {
                GUI.color = Color.yellow;
                Widgets.Label(new Rect(0f, inRect.height - 46f, inRect.width - 220f, 36f),
                    "HD_OilRigGuard_NotEnoughColonists".Translate(guard.requiredColonists));
                GUI.color = Color.white;
            }

            Rect cancelRect = new Rect(inRect.width - 210f, inRect.height - 38f, 96f, 34f);
            if (Widgets.ButtonText(cancelRect, "Cancel".Translate()))
            {
                Close();
            }

            Rect okRect = new Rect(inRect.width - 106f, inRect.height - 38f, 106f, 34f);
            bool canConfirm = selected.Count == guard.requiredColonists;
            if (!canConfirm)
            {
                GUI.color = Color.gray;
            }

            if (Widgets.ButtonText(okRect, "HD_OilRigGuard_Confirm".Translate()) && canConfirm)
            {
                guard.Dispatch(selected.ToList());
                Close();
            }

            GUI.color = Color.white;
        }
    }

    /// <summary>Prevents claiming, deconstructing, or uninstalling allied settlement structures during defense missions.</summary>
    [HarmonyPatch(typeof(Designator_Claim), nameof(Designator_Claim.CanDesignateThing))]
    public static class Patch_ProtectedAlliedSite_BlockClaim
    {
        public static void Postfix(Thing t, ref AcceptanceReport __result)
        {
            if (__result.Accepted && t?.Map != null && QuestPart_OilRigGuard.IsProtectedAlliedMap(t.Map))
            {
                __result = "HD_Harrington_CannotTouchAllied".Translate();
            }
        }
    }

    [HarmonyPatch(typeof(Designator_Deconstruct), nameof(Designator_Deconstruct.CanDesignateThing))]
    public static class Patch_ProtectedAlliedSite_BlockDeconstruct
    {
        public static void Postfix(Thing t, ref AcceptanceReport __result)
        {
            if (__result.Accepted && t?.Map != null && QuestPart_OilRigGuard.IsProtectedAlliedMap(t.Map))
            {
                __result = "HD_Harrington_CannotTouchAllied".Translate();
            }
        }
    }

    [HarmonyPatch(typeof(Designator_Uninstall), nameof(Designator_Uninstall.CanDesignateThing))]
    public static class Patch_ProtectedAlliedSite_BlockUninstall
    {
        public static void Postfix(Thing t, ref AcceptanceReport __result)
        {
            if (__result.Accepted && t?.Map != null && QuestPart_OilRigGuard.IsProtectedAlliedMap(t.Map))
            {
                __result = "HD_Harrington_CannotTouchAllied".Translate();
            }
        }
    }
}
