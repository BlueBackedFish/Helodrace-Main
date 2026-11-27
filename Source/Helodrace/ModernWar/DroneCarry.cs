using System;
using Verse;
using RimWorld;

namespace Helodrace
{
    /// <summary>What a pawn carries for its drones: packed drones, modules and rounds in the pack, and handing them back.</summary>
    public static class DroneCarry
    {
        /// <summary>A returned drone is caught by its operator within this many cells of where it comes down.</summary>
        public const float CatchDistance = 3f;

        public static int CountCarried(Pawn pawn, ThingDef def)
        {
            int total = 0;
            if (pawn?.inventory == null || def == null)
            {
                return 0;
            }

            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (thing.def == def)
                {
                    total += thing.stackCount;
                }
            }

            return total;
        }

        public static void TakeCarried(Pawn pawn, ThingDef def, int count)
        {
            ThingOwner<Thing> container = pawn.inventory.innerContainer;
            for (int i = container.Count - 1; i >= 0 && count > 0; i--)
            {
                Thing thing = container[i];
                if (thing.def != def)
                {
                    continue;
                }

                int take = Math.Min(count, thing.stackCount);
                container.Take(thing, take).Destroy(DestroyMode.Vanish);
                count -= take;
            }
        }

        /// <summary>The drone a pawn carries that can fly: a packed FPV drone, or an RQ-11 Raven.</summary>
        public static Thing CarriedDrone(Pawn pawn, bool fpv)
        {
            if (pawn?.inventory == null)
            {
                return null;
            }

            if (fpv)
            {
                return FpvLaunchMenu.CarriedFpv(pawn);
            }

            ThingDef ravenDef = DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.ItemDefName);
            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (thing.def == ravenDef)
                {
                    return thing;
                }
            }

            return null;
        }

        /// <summary>Gives a returned item to the operator when they are standing close, else sets it down near <paramref name="near"/>.</summary>
        public static void HandBack(Thing thing, Pawn pawn, Map map, IntVec3 near)
        {
            if (thing == null || map == null)
            {
                return;
            }

            bool caught = pawn != null && pawn.Spawned && pawn.Map == map && !pawn.Dead && !pawn.Downed && pawn.inventory != null
                && pawn.Position.InHorDistOf(near, CatchDistance);
            if (!(caught && pawn.inventory.innerContainer.TryAdd(thing)))
            {
                GenPlace.TryPlaceThing(thing, near, map, ThingPlaceMode.Near);
            }
        }

        public static void HandBack(ThingDef def, int count, Pawn pawn, Map map, IntVec3 near)
        {
            if (def == null || count <= 0)
            {
                return;
            }

            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            HandBack(thing, pawn, map, near);
        }
    }
}
