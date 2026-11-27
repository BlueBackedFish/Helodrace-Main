using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Texture2D = UnityEngine.Texture2D;

namespace Helodrace
{
    /// <summary>
    /// Drones on the world map: a caravan whose pawns carry an RQ-11 Raven or a packed FPV drone can send one to scout an
    /// adjacent tile (<see cref="DroneRecon"/>). While the drone is away the caravan cannot move; it waits for it.
    /// </summary>
    [HarmonyPatch(typeof(Caravan), nameof(Caravan.GetGizmos))]
    public static class CaravanDroneGizmos
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Caravan __instance)
        {
            foreach (Gizmo gizmo in __result)
            {
                yield return gizmo;
            }

            if (__instance.IsPlayerControlled)
            {
                yield return Gizmo(__instance);
            }
        }

        private static Gizmo Gizmo(Caravan caravan)
        {
            Command_Action command = new Command_Action
            {
                defaultLabel = "HD_CaravanDrone_Label".Translate().ToString(),
                defaultDesc = "HD_CaravanDrone_Desc".Translate(DroneRecon.TripTicks.ToStringTicksToPeriod()).ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/LaunchReport", false) ?? BaseContent.BadTex,
                action = () => ChooseDrone(caravan)
            };
            if (DroneRecon.IsReconActive(caravan))
            {
                command.Disable("HD_CaravanDrone_Away".Translate());
            }
            else if (Carriers(caravan).Count == 0)
            {
                command.Disable("HD_CaravanDrone_None".Translate());
            }

            return command;
        }

        private static List<(Pawn pawn, bool fpv)> Carriers(Caravan caravan)
        {
            List<(Pawn, bool)> carriers = new List<(Pawn, bool)>();
            foreach (Pawn pawn in caravan.PawnsListForReading)
            {
                if (pawn.inventory == null || pawn.Downed || pawn.Dead)
                {
                    continue;
                }

                if (DroneRecon.CarriedDrone(pawn, false) != null)
                {
                    carriers.Add((pawn, false));
                }

                if (DroneRecon.CarriedDrone(pawn, true) != null)
                {
                    carriers.Add((pawn, true));
                }
            }

            return carriers;
        }

        private static void ChooseDrone(Caravan caravan)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach ((Pawn pawn, bool fpv) in Carriers(caravan))
            {
                Pawn carrier = pawn;
                bool isFpv = fpv;
                string name = isFpv ? DroneRecon.CarriedDrone(carrier, true).LabelNoCount : DroneRecon.CarriedDrone(carrier, false).LabelNoCount;
                string label = "HD_CaravanDrone_Option".Translate(name, carrier.LabelShortCap).ToString();
                options.Add(new FloatMenuOption(label, () =>
                {
                    if (isFpv)
                    {
                        FpvLaunchMenu.Begin(carrier, false, (module, _, round) => ChooseTile(caravan, carrier, true, module, round));
                    }
                    else
                    {
                        ChooseTile(caravan, carrier, false, FpvModule.None, null);
                    }
                }));
            }

            if (options.Count > 0)
            {
                Find.WindowStack.Add(new FloatMenu(options));
            }
        }

        private static void ChooseTile(Caravan caravan, Pawn pawn, bool fpv, FpvModule module, ThingDef round)
        {
            DroneRecon.BeginTargeting(caravan.Tile, DroneRecon.TripTicks, tile =>
            {
                if (!DroneRecon.DepartFromCaravan(caravan, pawn, fpv, module, round, tile))
                {
                    Messages.Message("HD_CaravanDrone_Failed".Translate(), caravan, MessageTypeDefOf.RejectInput, false);
                }
            });
        }
    }

    /// <summary>A caravan waiting for its drone does not move: no path can be started until the drone is back.</summary>
    [HarmonyPatch(typeof(Caravan_PathFollower), nameof(Caravan_PathFollower.StartPath))]
    public static class CaravanDroneStopsPath
    {
        public static bool Prefix(Caravan ___caravan)
        {
            if (!DroneRecon.IsReconActive(___caravan))
            {
                return true;
            }

            Messages.Message("HD_CaravanDrone_Waiting".Translate(), ___caravan, MessageTypeDefOf.RejectInput, false);
            return false;
        }
    }
}
