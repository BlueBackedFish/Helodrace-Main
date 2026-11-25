using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Long-range artillery a faction calls onto attackers of its settlements (Docs/HighFaction_Contact.md, "베세니카
    /// 정착지 포격 지원"). Read by <see cref="MapComponent_SettlementFireSupport"/>.
    /// </summary>
    public class SettlementFireSupportExtension : DefModExtension
    {
        /// <summary>Shell item fired (its <c>projectileWhenLoaded</c> is what flies).</summary>
        public ThingDef shell;
        /// <summary>From the first sight of attackers to the first fire mission, ticks.</summary>
        public int firstMissionDelayTicks = 1250;
        /// <summary>Between fire missions, ticks.</summary>
        public int missionIntervalTicks = 2500;
        /// <summary>From the call to the first shell, ticks.</summary>
        public int callDelayTicks = 600;
        public int volleys = 3;
        public int shellsPerVolley = 2;
        public int volleyIntervalTicks = 180;
        public float scatterRadius = 7f;
        /// <summary>No pawn friendly to the faction may stand this close to the aim point, cells.</summary>
        public float friendlySafeDistance = 30f;
        /// <summary>No building of the faction may stand this close to the aim point, cells.</summary>
        public float buildingSafeDistance = 12f;
        /// <summary>Attackers within this radius of a candidate count toward choosing it, cells.</summary>
        public float clusterRadius = 8f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (shell?.projectileWhenLoaded == null)
            {
                yield return "SettlementFireSupportExtension needs a shell with projectileWhenLoaded";
            }

            if (missionIntervalTicks <= 0 || volleys <= 0 || shellsPerVolley <= 0 || friendlySafeDistance < 0f || buildingSafeDistance < 0f)
            {
                yield return "SettlementFireSupportExtension needs positive mission counts and non-negative safe distances";
            }
        }
    }

    /// <summary>
    /// On a settlement map of a faction with <see cref="SettlementFireSupportExtension"/> that is hostile to the player:
    /// once attackers are on the map it calls fire missions at intervals onto the densest group of them, but only at
    /// points with none of its own people within the safe distance and none of its buildings close by. The shells come
    /// in over the edge facing the faction's nearest other settlement.
    /// </summary>
    public class MapComponent_SettlementFireSupport : MapComponent
    {
        private const int CheckIntervalTicks = 250;

        private int firstSightTick = -1;
        private int nextMissionTick = -1;
        private bool letterSent;

        public MapComponent_SettlementFireSupport(Map map) : base(map) { }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref firstSightTick, "firstSightTick", -1);
            Scribe_Values.Look(ref nextMissionTick, "nextMissionTick", -1);
            Scribe_Values.Look(ref letterSent, "letterSent");
        }

        public override void MapComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % CheckIntervalTicks != 0 || !(map.Parent is Settlement settlement))
            {
                return;
            }

            Faction faction = settlement.Faction;
            SettlementFireSupportExtension support = faction?.def?.GetModExtension<SettlementFireSupportExtension>();
            if (support?.shell?.projectileWhenLoaded == null || faction.defeated || !faction.HostileTo(Faction.OfPlayer))
            {
                return;
            }

            List<Pawn> attackers = map.mapPawns.AllPawnsSpawned
                .Where(p => !p.Downed && p.HostileTo(faction) && (p.Faction == Faction.OfPlayer || p.HostFaction == Faction.OfPlayer))
                .ToList();
            if (attackers.Count == 0)
            {
                return;
            }

            if (firstSightTick < 0)
            {
                firstSightTick = now;
                nextMissionTick = now + support.firstMissionDelayTicks;
            }

            if (now < nextMissionTick)
            {
                return;
            }

            nextMissionTick = now + support.missionIntervalTicks;
            if (TryChooseTarget(faction, support, attackers, out IntVec3 target))
            {
                CallFireMission(settlement, faction, support, target);
            }
        }

        /// <summary>The attacker with the most attackers around it among those it is safe to shell; false if none is.</summary>
        public bool TryChooseTarget(Faction faction, SettlementFireSupportExtension support, List<Pawn> attackers, out IntVec3 target)
        {
            target = IntVec3.Invalid;
            // Its own people and those of factions at peace with it, standing or down; wild animals do not count.
            List<Pawn> friends = map.mapPawns.AllPawnsSpawned.Where(p => p.Faction != null && p.Faction != Faction.OfPlayer
                && (p.Faction == faction || !p.Faction.HostileTo(faction))).ToList();
            List<Building> buildings = map.listerBuildings.allBuildingsNonColonist.Where(b => b.Faction == faction).ToList();
            float friendSq = support.friendlySafeDistance * support.friendlySafeDistance;
            float buildingSq = support.buildingSafeDistance * support.buildingSafeDistance;
            float clusterSq = support.clusterRadius * support.clusterRadius;
            int best = 0;
            foreach (Pawn attacker in attackers)
            {
                IntVec3 cell = attacker.Position;
                // A thick roof stops the shell; a fogged cell is one no observer can see.
                if (cell.GetRoof(map)?.isThickRoof == true
                    || friends.Any(p => (p.Position - cell).LengthHorizontalSquared < friendSq)
                    || buildings.Any(b => (b.Position - cell).LengthHorizontalSquared < buildingSq))
                {
                    continue;
                }

                int around = attackers.Count(p => (p.Position - cell).LengthHorizontalSquared <= clusterSq);
                if (around > best)
                {
                    best = around;
                    target = cell;
                }
            }

            return target.IsValid;
        }

        private void CallFireMission(Settlement settlement, Faction faction, SettlementFireSupportExtension support, IntVec3 target)
        {
            MapComponent_HelodMortarSupport barrage = map.GetComponent<MapComponent_HelodMortarSupport>();
            if (barrage == null)
            {
                return;
            }

            barrage.QueueBarrage(target, support.shell, BatteryTile(settlement, faction), support.callDelayTicks,
                support.volleys, support.shellsPerVolley, support.volleyIntervalTicks, support.scatterRadius);
            if (!letterSent)
            {
                letterSent = true;
                Find.LetterStack.ReceiveLetter("HD_SettlementFireSupport_Label".Translate(),
                    "HD_SettlementFireSupport_Text".Translate(faction.Name, support.shell.label),
                    LetterDefOf.ThreatBig, new LookTargets(target, map), faction);
            }
            else
            {
                Messages.Message("HD_SettlementFireSupport_Message".Translate(faction.Name), new TargetInfo(target, map),
                    MessageTypeDefOf.ThreatBig, false);
            }
        }

        /// <summary>The faction's nearest other settlement, where its guns stand; invalid (random edge) if it has none.</summary>
        private static PlanetTile BatteryTile(Settlement here, Faction faction)
        {
            Settlement nearest = null;
            float bestDistance = float.MaxValue;
            foreach (Settlement other in Find.WorldObjects.Settlements)
            {
                if (other == here || other.Faction != faction || other.Tile.Layer != here.Tile.Layer)
                {
                    continue;
                }

                float distance = Find.WorldGrid.ApproxDistanceInTiles(here.Tile, other.Tile);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    nearest = other;
                }
            }

            return nearest?.Tile ?? PlanetTile.Invalid;
        }
    }
}
