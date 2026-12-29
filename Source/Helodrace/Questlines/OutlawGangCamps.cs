using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Questlines
{
    /// <summary>
    /// Periodically spawns temporary nearby outlaw gang camps (HD_OutlawGangCamp) lasting 14 days,
    /// capped at 1-2 active camps. Spawn chance rises significantly while any combat quest
    /// (such as Field Trials or Combat-category questlines) is active so the player has reliable
    /// targets nearby without waiting for random home raids.
    /// </summary>
    public sealed class GameComponent_OutlawGangCamps : GameComponent
    {
        public const string CampSitePartDefName = "HD_OutlawGangCamp";
        public const int CheckIntervalTicks = GenDate.TicksPerDay / 2; // Every 12 hours
        public const int CampDurationDays = 14;
        public const int MaxCampsDuringCombat = 2;
        public const int MaxCampsAmbient = 1;
        public const float CombatQuestSpawnChance = 0.55f;
        public const float AmbientSpawnChance = 0.08f;

        private int nextCheckTick;

        public GameComponent_OutlawGangCamps(Game game) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref nextCheckTick, "outlawCampNextCheckTick", 0);
        }

        public override void GameComponentTick()
        {
            if (Find.TickManager == null) return;
            int now = Find.TickManager.TicksGame;
            if (nextCheckTick <= 0)
            {
                nextCheckTick = now + CheckIntervalTicks;
                return;
            }

            if (now < nextCheckTick) return;
            nextCheckTick = now + CheckIntervalTicks;

            TrySpawnCamp();
        }

        private void TrySpawnCamp()
        {
            Map home = Find.AnyPlayerHomeMap;
            if (home == null) return;

            SitePartDef campDef = DefDatabase<SitePartDef>.GetNamedSilentFail(CampSitePartDefName);
            if (campDef == null || OutlawGangReplacement.GangFaction() == null) return;

            int activeCamps = CountActiveCamps(campDef);
            bool combatActive = HasActiveCombatQuest();
            int cap = combatActive ? MaxCampsDuringCombat : MaxCampsAmbient;
            if (activeCamps >= cap) return;

            float chance = combatActive ? CombatQuestSpawnChance : AmbientSpawnChance;
            if (!Rand.Chance(chance)) return;

            if (!HighContactSiteLayout.TryFindOpenSiteTile(home.Tile, new IntRange(4, 9), out PlanetTile tile))
            {
                return;
            }

            Site site = SiteMaker.MakeSite(campDef, tile, faction: null, ifHostileThenMustRemainHostile: false);
            if (site == null) return;

            site.GetComponent<TimeoutComp>()?.StartTimeout(CampDurationDays * GenDate.TicksPerDay);
            Find.WorldObjects.Add(site);

            Find.LetterStack?.ReceiveLetter(
                "HD_OutlawCamp_SpottedLabel".Translate(),
                "HD_OutlawCamp_SpottedText".Translate(CampDurationDays),
                LetterDefOf.NeutralEvent,
                new GlobalTargetInfo(site));
        }

        private static int CountActiveCamps(SitePartDef campDef)
        {
            List<Site> sites = Find.WorldObjects?.Sites;
            if (sites == null) return 0;
            int count = 0;
            for (int i = 0; i < sites.Count; i++)
            {
                Site s = sites[i];
                if (s != null && !s.Destroyed && s.parts != null && s.parts.Any(p => p.def == campDef))
                {
                    count++;
                }
            }

            return count;
        }

        public static bool HasActiveCombatQuest()
        {
            GameComponent_Questlines ql = GameComponent_Questlines.Current;
            if (ql != null)
            {
                foreach (QuestlineDef def in DefDatabase<QuestlineDef>.AllDefsListForReading)
                {
                    if (def == null) continue;
                    if (string.Equals(def.category, "Combat", StringComparison.OrdinalIgnoreCase)
                        && ql.GetState(def) == QuestlineState.Active)
                    {
                        return true;
                    }
                }
            }

            if (Find.QuestManager != null)
            {
                foreach (Quest q in Find.QuestManager.QuestsListForReading)
                {
                    if (q == null || q.State != QuestState.Ongoing) continue;
                    if (q.PartsListForReading.Any(p => p is QuestPart_WeaponTrial))
                    {
                        return true;
                    }
                }
            }

            GameComponent_FrontierProgram fp = GameComponent_FrontierProgram.Current;
            if (fp != null && (fp.IsStepActive(FrontierProgramStage.WeaponTrial) || fp.IsStepActive(FrontierProgramStage.FireMission)))
            {
                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Map generator for HD_OutlawGangCamp: builds a small frontier outlaw camp with timber cabins,
    /// sandbag cover, a campfire, and 4-6 HD_OutlawGang fighters defending the yard.
    /// </summary>
    public sealed class GenStep_OutlawGangCamp : GenStep
    {
        public IntRange gangCount = new IntRange(4, 6);
        public ThingDef wallStuff;
        public TerrainDef floor;

        public override int SeedPart => 741928351;

        public override void Generate(Map map, GenStepParams parms)
        {
            Faction gangFaction = OutlawGangReplacement.GangFaction();
            if (map == null || gangFaction == null) return;

            IntVec3 center = map.Center;
            ThingDef stuff = wallStuff ?? ThingDefOf.WoodLog;
            TerrainDef floorDef = floor ?? TerrainDefOf.WoodPlankFloor;

            // Build two small shacks flanking the central yard
            BuildShack(map, new CellRect(center.x - 10, center.z - 4, 6, 8), stuff, floorDef, doorEast: true);
            BuildShack(map, new CellRect(center.x + 5, center.z - 4, 6, 8), stuff, floorDef, doorEast: false);

            // Sandbag lines north & south of the yard
            for (int dx = -3; dx <= 3; dx++)
            {
                TrySpawn(map, ThingDefOf.Sandbags, new IntVec3(center.x + dx, 0, center.z + 6), ThingDefOf.Cloth);
                TrySpawn(map, ThingDefOf.Sandbags, new IntVec3(center.x + dx, 0, center.z - 6), ThingDefOf.Cloth);
            }

            TrySpawn(map, ThingDefOf.Campfire, center, null);

            int count = Math.Max(3, gangCount.RandomInRange);
            List<Pawn> gang = OutlawGangReplacement.Generate(gangFaction, map.Tile, count);
            List<Pawn> spawned = new List<Pawn>();
            foreach (Pawn p in gang)
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(center, map, 8);
                if (cell.IsValid && cell.Standable(map))
                {
                    GenSpawn.Spawn(p, cell, map);
                    spawned.Add(p);
                }
            }

            if (spawned.Count > 0)
            {
                LordMaker.MakeNewLord(gangFaction, new LordJob_DefendPoint(center, wanderRadius: 14f), map, spawned);
            }
        }

        private static void BuildShack(Map map, CellRect rect, ThingDef wallStuff, TerrainDef floorDef, bool doorEast)
        {
            rect = rect.ClipInsideMap(map);
            IntVec3 doorCell = new IntVec3(doorEast ? rect.maxX : rect.minX, 0, rect.CenterCell.z);
            foreach (IntVec3 c in rect)
            {
                foreach (Thing t in c.GetThingList(map).ToList())
                {
                    if (t.def.destroyable && t.def.category != ThingCategory.Pawn)
                    {
                        t.Destroy(DestroyMode.Vanish);
                    }
                }

                map.terrainGrid.SetTerrain(c, floorDef);
                if (rect.IsOnEdge(c))
                {
                    if (c == doorCell)
                    {
                        TrySpawn(map, ThingDefOf.Door, c, wallStuff);
                    }
                    else
                    {
                        TrySpawn(map, ThingDefOf.Wall, c, wallStuff);
                    }
                }
            }
        }

        private static void TrySpawn(Map map, ThingDef def, IntVec3 pos, ThingDef stuff)
        {
            if (def == null || !pos.InBounds(map)) return;
            foreach (Thing t in pos.GetThingList(map).ToList())
            {
                if (t.def.destroyable && t.def.category != ThingCategory.Pawn)
                {
                    t.Destroy(DestroyMode.Vanish);
                }
            }

            Thing thing = ThingMaker.MakeThing(def, def.MadeFromStuff ? (stuff ?? GenStuff.DefaultStuffFor(def)) : null);
            GenSpawn.Spawn(thing, pos, map);
        }
    }
}
