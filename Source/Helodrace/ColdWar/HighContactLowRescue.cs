using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.BaseGen;
using RimWorld.Planet;
using RimWorld.QuestGen;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace Helodrace
{
    public enum HighContactLowRescueResult
    {
        Pending,
        /// <summary>Freed and gone off the map.</summary>
        Rescued,
        /// <summary>The site expired, or the rescue team left it without the contact.</summary>
        Failed,
        Died,
        /// <summary>Killed by the player.</summary>
        Killed
    }

    /// <summary>
    /// Step 4 / 2C, Missing Person: the Vesenica contact is held in a cell at an outlaw gang hideout. The contact is a
    /// pawn of the HIGH faction kept prisoner by the gang's faction (<see cref="HelodOutlawGangDef.gangFaction"/>); the
    /// site itself has no faction. Built like the vanilla prisoner rescue site, with the pawn carried in the site part's
    /// things until the map is generated.
    /// </summary>
    public sealed class QuestNode_Root_HighContactLowRescue : QuestNode
    {
        public SitePartDef sitePart;
        public IntRange timeoutDays = new IntRange(12, 28);
        public IntRange tileDistance = new IntRange(3, 10);

        private bool TryFindTile(out PlanetTile tile)
        {
            tile = PlanetTile.Invalid;
            Map home = Find.AnyPlayerHomeMap;
            return home != null && TileFinder.TryFindNewSiteTile(out tile, home.Tile, tileDistance.min, tileDistance.max);
        }

        protected override bool TestRunInt(Slate slate) =>
            slate.Get<bool>(HighContactRoute_Low.AllowedFlag) && sitePart != null && OutlawGangReplacement.GangFaction() != null
            && GameComponent_HighContact.HighFaction != null && TryFindTile(out _);

        protected override void RunInt()
        {
            Quest quest = QuestGen.quest;
            Slate slate = QuestGen.slate;
            Faction gang = OutlawGangReplacement.GangFaction();
            Faction high = GameComponent_HighContact.HighFaction;
            if (gang == null || high == null || !TryFindTile(out PlanetTile tile))
            {
                Log.Error("[Helodrace] HIGH contact LOW rescue passed its test run but could not be set up.");
                return;
            }

            Pawn contact = GenerateContact(high, gang, tile);
            Site site = QuestGen_Sites.GenerateSite(new[] { new SitePartDefWithParams(sitePart, new SitePartParams()) }, tile, null,
                false, null, WorldObjectDefOf.Site);
            SitePart part = site.parts[0];
            part.things = new ThingOwner<Pawn>(part, true, LookMode.Deep);
            part.things.TryAdd(contact);

            slate.Set("site", site);
            slate.Set("contact", contact);
            slate.Set("gangFaction", gang);
            string accepted = slate.Get<string>("inSignal");
            quest.AddPart(new QuestPart_SpawnWorldObject { worldObject = site, inSignal = accepted });

            string expired = QuestGen.GenerateNewSignal("HighContactLowRescueExpired");
            quest.WorldObjectTimeout(site, timeoutDays.RandomInRange * GenDate.TicksPerDay, accepted,
                QuestGenUtility.HardcodedSignalWithQuestID("site.MapGenerated"), false, new List<string> { expired });

            string rescued = QuestGen.GenerateNewSignal("HighContactLowRescued");
            string failed = QuestGen.GenerateNewSignal("HighContactLowRescueFailed");
            quest.AddPart(new QuestPart_HighContactLowRescue
            {
                inSignalEnable = accepted, contact = contact, site = site, highFaction = high,
                outSignalRescued = rescued, outSignalFailed = failed,
            });
            quest.End(QuestEndOutcome.Success, inSignal: rescued);
            quest.End(QuestEndOutcome.Fail, inSignal: failed);
            quest.End(QuestEndOutcome.Fail, inSignal: expired);
        }

        private static Pawn GenerateContact(Faction high, Faction gang, PlanetTile tile)
        {
            PawnKindDef kind = high.def.basicMemberKind ?? PawnKindDefOf.Villager;
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, high, PawnGenerationContext.NonPlayer, tile,
                forceGenerateNewPawn: true, canGeneratePawnRelations: false));
            pawn.equipment?.DestroyAllEquipment();
            pawn.inventory?.DestroyAll();
            pawn.guest.SetGuestStatus(gang, GuestStatus.Prisoner);
            return pawn;
        }
    }

    /// <summary>
    /// Watches the contact: freed by a colonist (<see cref="Free"/>) the contact joins the player for the escape and is
    /// gone the moment it leaves the map. Fails when the team leaves the site or the map closes without the contact,
    /// and records whether a death was the player's doing.
    /// </summary>
    public sealed class QuestPart_HighContactLowRescue : QuestPartActivable
    {
        private const int CheckInterval = 250;

        public Pawn contact;
        public Site site;
        public Faction highFaction;
        public string outSignalRescued;
        public string outSignalFailed;
        public HighContactLowRescueResult result;
        public bool freed;
        private bool mapSeen;
        private bool teamSeen;

        public static QuestPart_HighContactLowRescue ActiveFor(Pawn pawn)
        {
            if (pawn == null)
            {
                return null;
            }

            foreach (Quest quest in Find.QuestManager.QuestsListForReading)
            {
                if (quest.State != QuestState.Ongoing)
                {
                    continue;
                }

                foreach (QuestPart part in quest.PartsListForReading)
                {
                    if (part is QuestPart_HighContactLowRescue rescue && rescue.contact == pawn && rescue.State == QuestPartState.Enabled
                        && rescue.result == HighContactLowRescueResult.Pending)
                    {
                        return rescue;
                    }
                }
            }

            return null;
        }

        public bool CanBeFreed => !freed && contact is { Spawned: true, Dead: false } && contact.IsPrisoner && contact.HostFaction != Faction.OfPlayer;

        /// <summary>A colonist has opened the cell: the contact comes along under the player's control.</summary>
        public void Free(Pawn rescuer)
        {
            if (!CanBeFreed)
            {
                return;
            }

            freed = true;
            contact.guest.SetGuestStatus(null);
            if (contact.Faction != Faction.OfPlayer)
            {
                contact.SetFaction(Faction.OfPlayer);
            }

            contact.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            Messages.Message("HD_HighContactLow_Freed".Translate(contact.LabelShort, rescuer?.LabelShort ?? "?"), contact,
                MessageTypeDefOf.PositiveEvent, false);
        }

        public override void QuestPartTick()
        {
            base.QuestPartTick();
            if (State == QuestPartState.Enabled && result == HighContactLowRescueResult.Pending && Find.TickManager.TicksGame % CheckInterval == 0)
            {
                Check();
            }
        }

        private void Check()
        {
            if (contact == null || (contact.Destroyed && !contact.Dead))
            {
                Finish(HighContactLowRescueResult.Failed);
                return;
            }

            if (contact.Dead)
            {
                return;
            }

            if (freed)
            {
                if (contact.MapHeld == null)
                {
                    SendAway();
                    Finish(HighContactLowRescueResult.Rescued);
                }

                return;
            }

            if (site != null && site.HasMap)
            {
                mapSeen = true;
                Map map = site.Map;
                if (map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).Any(p => p.RaceProps.Humanlike))
                {
                    teamSeen = true;
                }
                else if (teamSeen)
                {
                    Finish(HighContactLowRescueResult.Failed);
                }
            }
            else if (mapSeen || site == null || site.Destroyed)
            {
                Finish(HighContactLowRescueResult.Failed);
            }
        }

        /// <summary>The contact has left the map with the rescuers and goes home: never a colonist.</summary>
        private void SendAway()
        {
            Caravan caravan = contact.GetCaravan();
            if (caravan != null)
            {
                caravan.RemovePawn(contact);
            }
            else
            {
                contact.holdingOwner?.Remove(contact);
            }

            if (highFaction != null && contact.Faction != highFaction)
            {
                contact.SetFaction(highFaction);
            }

            if (!contact.IsWorldPawn())
            {
                Find.WorldPawns.PassToWorld(contact, PawnDiscardDecideMode.Discard);
            }
        }

        public override void Notify_PawnKilled(Pawn pawn, DamageInfo? dinfo)
        {
            base.Notify_PawnKilled(pawn, dinfo);
            if (pawn != contact || State != QuestPartState.Enabled || result != HighContactLowRescueResult.Pending)
            {
                return;
            }

            bool byPlayer = dinfo?.Instigator?.Faction == Faction.OfPlayer;
            Finish(byPlayer ? HighContactLowRescueResult.Killed : HighContactLowRescueResult.Died);
        }

        private void Finish(HighContactLowRescueResult outcome)
        {
            result = outcome;
            Complete();
            Find.SignalManager.SendSignal(new Signal(outcome == HighContactLowRescueResult.Rescued ? outSignalRescued : outSignalFailed));
        }

        public override void Cleanup()
        {
            base.Cleanup();
            if (site != null && site.Spawned && !site.Destroyed && !site.HasMap)
            {
                site.Destroy();
            }
        }

        public override IEnumerable<GlobalTargetInfo> QuestLookTargets
        {
            get
            {
                foreach (GlobalTargetInfo target in base.QuestLookTargets)
                {
                    yield return target;
                }

                if (contact is { Spawned: true })
                {
                    yield return contact;
                }
                else if (site is { Spawned: true })
                {
                    yield return site;
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref contact, "contact");
            Scribe_References.Look(ref site, "site");
            Scribe_References.Look(ref highFaction, "highFaction");
            Scribe_Values.Look(ref outSignalRescued, "outSignalRescued");
            Scribe_Values.Look(ref outSignalFailed, "outSignalFailed");
            Scribe_Values.Look(ref result, "result", HighContactLowRescueResult.Pending);
            Scribe_Values.Look(ref freed, "freed");
            Scribe_Values.Look(ref mapSeen, "mapSeen");
            Scribe_Values.Look(ref teamSeen, "teamSeen");
        }
    }

    /// <summary>The hideout: a prison cell with the contact inside, guarded by the outlaw gang (vanilla GenStep_PrisonerWillingToJoin layout).</summary>
    public sealed class GenStep_HighContactLowHideout : GenStep_Scatterer
    {
        private const int CellSize = 8;

        public override int SeedPart => 735218406;

        protected override bool CanScatterAt(IntVec3 c, Map map) =>
            base.CanScatterAt(c, map) && c.Standable(map) && !c.Roofed(map)
            && map.reachability.CanReachMapEdge(c, TraverseParms.For(TraverseMode.PassDoors));

        protected override void ScatterAt(IntVec3 loc, Map map, GenStepParams parms, int count = 1)
        {
            Faction gang = OutlawGangReplacement.GangFaction();
            CellRect rect = CellRect.CenteredOn(loc, CellSize, CellSize).ClipInsideMap(map);
            SitePart part = parms.sitePart;
            Pawn contact = part?.things != null && part.things.Any ? part.things.Take(part.things[0]) as Pawn : null;

            ResolveParams cell = default;
            cell.rect = rect;
            cell.faction = gang;
            BaseGen.globalSettings.map = map;
            BaseGen.symbolStack.Push("prisonCell", cell);
            BaseGen.Generate();

            if (contact != null)
            {
                CellRect inside = rect.ContractedBy(1);
                ResolveParams spawn = default;
                spawn.rect = rect;
                spawn.faction = gang;
                spawn.singlePawnToSpawn = contact;
                spawn.singlePawnSpawnCellExtraPredicate = c => inside.Contains(c);
                spawn.postThingSpawn = t => MapGenerator.rootsToUnfog.Add(t.Position);
                BaseGen.globalSettings.map = map;
                BaseGen.symbolStack.Push("pawn", spawn);
                BaseGen.Generate();
            }

            if (gang != null)
            {
                SpawnGang(map, rect, gang);
            }

            MapGenerator.SetVar("RectOfInterest", rect);
            map.fogGrid.Refog(rect.ContractedBy(1));
        }

        private static void SpawnGang(Map map, CellRect rect, Faction gang)
        {
            List<Pawn> spawned = new List<Pawn>();
            foreach (Pawn pawn in OutlawGangReplacement.Generate(gang, map.Tile))
            {
                if (CellFinder.TryFindRandomCellNear(rect.CenterCell, map, 12,
                        c => c.Standable(map) && !rect.ExpandedBy(1).Contains(c) && map.reachability.CanReach(c, rect.CenterCell,
                            PathEndMode.OnCell, TraverseParms.For(TraverseMode.PassDoors)), out IntVec3 at))
                {
                    GenSpawn.Spawn(pawn, at, map);
                    spawned.Add(pawn);
                }
                else
                {
                    Find.WorldPawns.PassToWorld(pawn, PawnDiscardDecideMode.Discard);
                }
            }

            if (spawned.Count > 0)
            {
                LordMaker.MakeNewLord(gang, new LordJob_DefendPoint(rect.CenterCell, 8f, 16f, false, true), map, spawned);
            }
        }
    }

    public sealed class FloatMenuOptionProvider_HighContactLowFree : FloatMenuOptionProvider
    {
        public const string JobName = "HD_HighContactLow_FreeContact";

        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => false;
        protected override bool RequiresManipulation => true;

        protected override FloatMenuOption GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
        {
            QuestPart_HighContactLowRescue rescue = QuestPart_HighContactLowRescue.ActiveFor(clickedPawn);
            if (rescue == null || !rescue.CanBeFreed)
            {
                return null;
            }

            Pawn actor = context.FirstSelectedPawn;
            string label = "HD_HighContactLow_FreeContact".Translate(clickedPawn.LabelShort);
            if (!actor.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
            {
                return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
            }

            return new FloatMenuOption(label, () =>
                actor.jobs.TryTakeOrderedJob(JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed(JobName), clickedPawn), JobTag.Misc));
        }
    }

    public sealed class JobDriver_HighContactLowFree : JobDriver
    {
        private Pawn Contact => (Pawn)job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.Do(() => QuestPart_HighContactLowRescue.ActiveFor(Contact)?.Free(pawn));
        }
    }
}
