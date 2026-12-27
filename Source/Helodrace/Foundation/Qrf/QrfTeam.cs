using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace Helodrace.Foundation.Qrf
{
    /// <summary>Who may board, and moving the team between home and the operation.</summary>
    public static class QrfTeam
    {
        public static bool CanBoard(Pawn pawn) => pawn is { Spawned: true, Dead: false, Downed: false, InMentalState: false }
            && pawn.IsFreeNonSlaveColonist && !pawn.IsQuestLodger() && !pawn.WorkTagIsDisabled(WorkTags.Violent) && pawn.DevelopmentalStage.Adult()
            && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Moving) && pawn.GetLord() == null;

        public static IEnumerable<Pawn> Candidates(Map map) => map.mapPawns.FreeColonistsSpawned.Where(CanBoard)
            .OrderByDescending(p => p.skills?.GetSkill(SkillDefOf.Shooting)?.Level ?? 0);

        /// <summary>Puts <paramref name="pawn"/> near <paramref name="spot"/> on another map, wherever it is spawned now.</summary>
        public static void Move(Pawn pawn, Map map, IntVec3 spot, bool drafted)
        {
            if (pawn.carryTracker?.CarriedThing != null)
            {
                pawn.carryTracker.TryDropCarriedThing(pawn.Position, ThingPlaceMode.Near, out _);
            }

            if (pawn.drafter != null)
            {
                pawn.drafter.Drafted = false;
            }

            pawn.DeSpawn();
            GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(spot, map, 5), map);
            pawn.Notify_Teleported();
            if (drafted && pawn.drafter != null && !pawn.Downed)
            {
                pawn.drafter.Drafted = true;
            }
        }

        /// <summary>Everyone of the player on the map, taken out of the arms of whoever carries them.</summary>
        public static List<Pawn> PlayerPawnsOn(Map map)
        {
            foreach (Pawn carrier in map.mapPawns.AllPawnsSpawned.ToList())
            {
                if (carrier.carryTracker?.CarriedThing is Pawn or Corpse)
                {
                    carrier.carryTracker.TryDropCarriedThing(carrier.Position, ThingPlaceMode.Near, out _);
                }
            }

            return map.mapPawns.SpawnedPawnsInFaction(Faction.OfPlayer).ToList();
        }

        /// <summary>Brings pawns and bodies home; without any home map the living go on as a caravan from the site.</summary>
        public static void BringHome(List<Pawn> pawns, List<Corpse> bodies, Map home, PlanetTile tile)
        {
            if (home != null)
            {
                IntVec3 spot = DropCellFinder.TradeDropSpot(home);
                foreach (Pawn pawn in pawns)
                {
                    Move(pawn, home, spot, false);
                }

                foreach (Corpse body in bodies)
                {
                    body.DeSpawn();
                    GenPlace.TryPlaceThing(body, spot, home, ThingPlaceMode.Near);
                }

                return;
            }

            if (pawns.Count == 0)
            {
                return;
            }

            foreach (Pawn pawn in pawns)
            {
                pawn.DeSpawn();
            }

            Caravan caravan = CaravanMaker.MakeCaravan(pawns, Faction.OfPlayer, tile, true);
            foreach (Corpse body in bodies)
            {
                body.DeSpawn();
                CaravanInventoryUtility.GiveThing(caravan, body);
            }
        }
    }
}
