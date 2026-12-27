using System;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;

namespace Helodrace.Foundation
{
    /// <summary>Holds the running engagement, saves it, and ends it when its map or the player's pawns are gone.</summary>
    public sealed class GameComponent_FocusMap : GameComponent
    {
        private const int CheckInterval = 60;
        /// <summary>How long an engagement may wait for its first player pawn.</summary>
        private const int ArrivalGraceTicks = 2500;

        private static readonly AccessTools.FieldRef<TickManager, TickList>[] tickLists =
        {
            AccessTools.FieldRefAccess<TickManager, TickList>("tickListNormal"),
            AccessTools.FieldRefAccess<TickManager, TickList>("tickListRare"),
            AccessTools.FieldRefAccess<TickManager, TickList>("tickListLong")
        };
        private static readonly AccessTools.FieldRef<TickManager, TimeSpeed> curTimeSpeed =
            AccessTools.FieldRefAccess<TickManager, TimeSpeed>("curTimeSpeed");
        private static readonly AccessTools.FieldRef<TickManager, TimeSpeed> prePauseTimeSpeed =
            AccessTools.FieldRefAccess<TickManager, TimeSpeed>("prePauseTimeSpeed");
        private static readonly AccessTools.FieldRef<QuestPartActivable, int> enableTick =
            AccessTools.FieldRefAccess<QuestPartActivable, int>("enableTick");
        private static readonly AccessTools.FieldRef<TimeoutComp, int> timeoutEndTick =
            AccessTools.FieldRefAccess<TimeoutComp, int>("timeoutEndTick");
        private static readonly AccessTools.FieldRef<EnterCooldownComp, int> cooldownEndTick =
            AccessTools.FieldRefAccess<EnterCooldownComp, int>("endTick");
        private static readonly AccessTools.FieldRef<IncidentQueue, List<QueuedIncident>> queuedIncidents =
            AccessTools.FieldRefAccess<IncidentQueue, List<QueuedIncident>>("queuedIncidents");
        private static readonly AccessTools.FieldRef<QueuedIncident, int> fireTick =
            AccessTools.FieldRefAccess<QueuedIncident, int>("fireTick");

        /// <summary>Read on every thing registration and map tick, so it is a plain field.</summary>
        internal static Map ActiveMap;
        internal static bool PauseAllowed = true;
        internal static Quest RunningQuest;
        internal static int StoodSince;
        /// <summary>The date at which the engagement began.</summary>
        internal static int CalendarStart;
        internal static int NeedsSlowdown = 1;

        /// <summary>Things taken out of the tick lists. Not saved: loading registers everything again and
        /// <see cref="FinalizeInit"/> takes it out once more.</summary>
        private static readonly HashSet<Thing> held = new HashSet<Thing>();

        private Map map;
        private Map previousMap;
        private Quest ownerQuest;
        private bool allowPause = true;
        private bool restoreView = true;
        private bool playerSeen;
        private bool playerMissing;
        private int startedTick = -1;
        private int startedDate;
        private int needsSlowdown = 1;
        private TimeSpeed previousSpeed = TimeSpeed.Normal;

        public GameComponent_FocusMap(Game game)
        {
            // A new or loaded game never inherits the engagement of the one before it.
            ActiveMap = null;
            RunningQuest = null;
            PauseAllowed = true;
            held.Clear();
        }

        public Quest OwnerQuest => ownerQuest;

        internal void Begin(Map focus, FocusMapOptions options)
        {
            TickManager ticks = Find.TickManager;
            previousMap = Find.CurrentMap;
            CameraJumper.TryHideWorld();
            Current.Game.CurrentMap = focus;

            map = focus;
            ownerQuest = options.ownerQuest;
            allowPause = options.allowPause;
            restoreView = options.restoreView;
            playerSeen = playerMissing = false;
            startedTick = ticks.TicksGame;
            startedDate = ticks.TicksAbs;
            needsSlowdown = Math.Max(1, options.needsSlowdown);
            previousSpeed = ticks.CurTimeSpeed == TimeSpeed.Paused ? prePauseTimeSpeed(ticks) : ticks.CurTimeSpeed;
            if (previousSpeed == TimeSpeed.Paused)
            {
                previousSpeed = TimeSpeed.Normal;
            }

            Engage();
            prePauseTimeSpeed(ticks) = TimeSpeed.Normal;
            if (curTimeSpeed(ticks) > TimeSpeed.Normal || !allowPause)
            {
                curTimeSpeed(ticks) = TimeSpeed.Normal;
            }
        }

        private void Engage()
        {
            ActiveMap = map;
            PauseAllowed = allowPause;
            RunningQuest = ownerQuest;
            StoodSince = startedTick;
            CalendarStart = startedDate;
            NeedsSlowdown = needsSlowdown;
            held.Clear();
            foreach (AccessTools.FieldRef<TickManager, TickList> list in tickLists)
            {
                list(Find.TickManager).RemoveWhere(thing =>
                {
                    if (!FocusMap.IsFrozen(thing.Map))
                    {
                        return false;
                    }

                    held.Add(thing);
                    return true;
                });
            }
        }

        internal static void Hold(Thing thing) => held.Add(thing);

        internal static bool Drop(Thing thing) => held.Remove(thing);

        internal void Release()
        {
            TickManager ticks = Find.TickManager;
            try
            {
                ShiftDeadlines(ticks.TicksGame);
            }
            catch (Exception e)
            {
                Log.Error("[Helodrace] Focus map could not move every deadline: " + e);
            }

            Map view = restoreView && previousMap != null && Find.Maps.Contains(previousMap) ? previousMap : null;
            Thing[] things = new Thing[held.Count];
            held.CopyTo(things);
            held.Clear();
            ActiveMap = null;
            RunningQuest = null;
            PauseAllowed = true;
            map = previousMap = null;
            ownerQuest = null;

            foreach (Thing thing in things)
            {
                if (thing.Spawned && !thing.Destroyed)
                {
                    ticks.RegisterAllTickabilityFor(thing);
                }
            }

            prePauseTimeSpeed(ticks) = previousSpeed;
            if (curTimeSpeed(ticks) != TimeSpeed.Paused)
            {
                curTimeSpeed(ticks) = previousSpeed;
            }

            if (view != null && Find.CurrentMap != view)
            {
                Current.Game.CurrentMap = view;
                Find.CameraDriver.JumpToCurrentMapLoc(view.Center);
            }
        }

        /// <summary>
        /// The game clock ran on, so everything that stood still and stores a tick on that clock is moved by the time
        /// it stood still. Counters that go up or down on their own tick need nothing.
        /// </summary>
        private void ShiftDeadlines(int now)
        {
            int Stood(int since) => Math.Max(0, now - Math.Max(since, startedTick));
            int elapsed = Stood(startedTick);
            if (elapsed == 0)
            {
                return;
            }

            foreach (QueuedIncident incident in queuedIncidents(Find.Storyteller.incidentQueue))
            {
                fireTick(incident) += elapsed;
            }

            foreach (Quest quest in Find.QuestManager.QuestsListForReading)
            {
                if (quest == ownerQuest || quest.Historical)
                {
                    continue;
                }

                if (quest.acceptanceExpireTick >= 0)
                {
                    quest.acceptanceExpireTick += Stood(quest.appearanceTick);
                }

                foreach (QuestPart part in quest.PartsListForReading)
                {
                    if (part is QuestPartActivable { State: QuestPartState.Enabled } activable)
                    {
                        enableTick(activable) += Stood(enableTick(activable));
                    }
                }
            }

            foreach (WorldObject worldObject in Find.WorldObjects.AllWorldObjects)
            {
                if (worldObject is MapParent { HasMap: true } parent && !FocusMap.IsFrozen(parent.Map))
                {
                    continue;
                }

                if (worldObject.GetComponent<TimeoutComp>() is { Active: true } timeout)
                {
                    timeoutEndTick(timeout) += elapsed;
                }

                if (worldObject.GetComponent<EnterCooldownComp>() is { } cooldown && cooldownEndTick(cooldown) > startedTick)
                {
                    cooldownEndTick(cooldown) += elapsed;
                }
            }

            ShiftConditions(Find.World.gameConditionManager);
            foreach (Map other in Find.Maps)
            {
                if (!FocusMap.IsFrozen(other))
                {
                    continue;
                }

                ShiftConditions(other.gameConditionManager);
                foreach (Pawn pawn in other.mapPawns.AllPawnsSpawned)
                {
                    if (pawn.CurJob is { startTick: >= 0 } job)
                    {
                        job.startTick += Stood(job.startTick);
                    }
                }
            }

            void ShiftConditions(GameConditionManager manager)
            {
                foreach (GameCondition condition in manager.ActiveConditions)
                {
                    condition.startTick += Stood(condition.startTick);
                }
            }
        }

        public override void GameComponentTick()
        {
            if (map != null && Find.TickManager.TicksGame % CheckInterval == 0)
            {
                Check();
            }
        }

        // Also runs while paused, so a missing map never waits for a tick.
        public override void GameComponentUpdate()
        {
            if (map != null && !Find.Maps.Contains(map))
            {
                FocusMap.End(FocusMapEndReason.MapRemoved);
            }
        }

        private void Check()
        {
            if (PlayerPresent())
            {
                playerSeen = true;
                playerMissing = false;
                return;
            }

            // Two checks in a row: a pawn may be between holders for a tick.
            bool wait = playerSeen ? !playerMissing : Find.TickManager.TicksGame - startedTick < ArrivalGraceTicks;
            playerMissing = true;
            if (!wait)
            {
                FocusMap.End(FocusMapEndReason.PlayerPawnsGone);
            }
        }

        private static bool PlayerPresent()
        {
            foreach (Map candidate in Find.Maps)
            {
                if (FocusMap.IsFrozen(candidate))
                {
                    continue;
                }

                foreach (Pawn pawn in candidate.mapPawns.PawnsInFaction(Faction.OfPlayer))
                {
                    if (!pawn.Dead && (pawn.RaceProps.Humanlike || pawn.IsColonyMechPlayerControlled))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public override void FinalizeInit()
        {
            if (map != null && Find.Maps.Contains(map))
            {
                Engage();
                if (Find.CurrentMap != map)
                {
                    Current.Game.CurrentMap = map;
                }
            }
            else
            {
                map = null;
            }
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref map, "map");
            Scribe_References.Look(ref previousMap, "previousMap");
            Scribe_References.Look(ref ownerQuest, "ownerQuest");
            Scribe_Values.Look(ref allowPause, "allowPause", true);
            Scribe_Values.Look(ref restoreView, "restoreView", true);
            Scribe_Values.Look(ref playerSeen, "playerSeen");
            Scribe_Values.Look(ref playerMissing, "playerMissing");
            Scribe_Values.Look(ref startedTick, "startedTick", -1);
            Scribe_Values.Look(ref startedDate, "startedDate");
            Scribe_Values.Look(ref needsSlowdown, "needsSlowdown", 1);
            Scribe_Values.Look(ref previousSpeed, "previousSpeed", TimeSpeed.Normal);
        }
    }
}
