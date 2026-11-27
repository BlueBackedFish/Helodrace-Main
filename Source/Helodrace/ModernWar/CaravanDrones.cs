using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Texture2D = UnityEngine.Texture2D;

namespace Helodrace
{
    /// <summary>
    /// Drones on the world map: a caravan whose pawns carry an RQ-11 Raven or a packed FPV drone can send one on an
    /// expedition (<see cref="DroneExpedition"/>) to a place on a tile right next to the caravan's. The drone flies over that
    /// place's map like any expedition and flies back to the caravan, which waits for it and cannot move meanwhile.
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
                defaultDesc = "HD_CaravanDrone_Desc".Translate(DroneExpedition.TransitTicksPerTile.ToStringTicksToPeriod()).ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/FormCaravan", false) ?? BaseContent.BadTex,
                action = () => ChooseDrone(caravan)
            };
            if (DroneExpedition.IsDroneAway(caravan))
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

                if (DroneCarry.CarriedDrone(pawn, false) != null)
                {
                    carriers.Add((pawn, false));
                }

                if (DroneCarry.CarriedDrone(pawn, true) != null)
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
                string name = DroneCarry.CarriedDrone(carrier, isFpv).LabelNoCount;
                string label = "HD_CaravanDrone_Option".Translate(name, carrier.LabelShortCap).ToString();
                options.Add(new FloatMenuOption(label, () =>
                {
                    if (isFpv)
                    {
                        FpvLaunchMenu.Begin(carrier, false, (module, _, round) => ChoosePlace(caravan, carrier, true, module, round));
                    }
                    else
                    {
                        ChoosePlace(caravan, carrier, false, FpvModule.None, null);
                    }
                }));
            }

            if (options.Count > 0)
            {
                Find.WindowStack.Add(new FloatMenu(options));
            }
        }

        private static float Speed(bool fpv) => fpv ? FpvDrone.CruiseSpeedValue : RavenUav.CruiseSpeedValue;

        private static int Battery(bool fpv) => fpv ? FpvDrone.BatteryValue : RavenUav.EnduranceValue;

        /// <summary>Battery an expedition from the caravan's tile to a place takes: there, a look round, and back.</summary>
        private static int TripTicks(bool fpv, PlanetTile here, MapParent target) =>
            DroneExpedition.TransitTicks(here, target.Tile) * 2 + DroneExpedition.SmallDroneLoiterTicks
            + DroneExpedition.TicksFromCentreToLeave(target.Map, Speed(fpv)) + DroneExpedition.SmallDroneReserveTicks;

        private static string Reject(Caravan caravan, bool fpv, MapParent target)
        {
            string place = DroneExpedition.PlaceReason(caravan.Tile, null, true, target);
            if (place != null)
            {
                return place;
            }

            int needed = TripTicks(fpv, caravan.Tile, target);
            return needed > Battery(fpv)
                ? "HD_Mq1_Expedition_OutOfRange".Translate(needed.ToStringTicksToPeriod(), Battery(fpv).ToStringTicksToPeriod()).ToString()
                : null;
        }

        private static void ChoosePlace(Caravan caravan, Pawn pawn, bool fpv, FpvModule module, ThingDef round)
        {
            DroneExpedition.BeginWorldTargeting(caravan.Tile, target => Reject(caravan, fpv, target), target =>
            {
                string kind = target.HasMap ? "HD_Mq1_Expedition_EnterOpen".Translate() : "HD_Mq1_Expedition_Preload".Translate();
                return kind + "\n" + "HD_Mq1_Expedition_Flight".Translate(
                    DroneExpedition.TransitTicks(caravan.Tile, target.Tile).ToStringTicksToPeriod(), Battery(fpv).ToStringTicksToPeriod());
            }, target =>
            {
                if (!Launch(caravan, pawn, fpv, module, round, target))
                {
                    Messages.Message("HD_CaravanDrone_Failed".Translate(), caravan, MessageTypeDefOf.RejectInput, false);
                    return false;
                }

                return true;
            });
        }

        /// <summary>Takes the drone out of the pawn's pack and sends it from the caravan's tile; the caravan stops.</summary>
        private static bool Launch(Caravan caravan, Pawn pawn, bool fpv, FpvModule module, ThingDef round, MapParent target)
        {
            if (DroneExpedition.IsDroneAway(caravan) || Reject(caravan, fpv, target) != null)
            {
                return false;
            }

            IExpeditionAircraft uav;
            if (fpv)
            {
                uav = FpvDrone.PrepareFromCaravan(pawn, module, round, caravan);
            }
            else
            {
                Thing item = DroneCarry.CarriedDrone(pawn, false);
                ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.FlyingDefName);
                if (item == null || flyingDef == null)
                {
                    return false;
                }

                Thing raven = item.stackCount > 1 ? item.SplitOff(1) : item;
                pawn.inventory.innerContainer.Remove(raven);
                RavenUav flying = (RavenUav)ThingMaker.MakeThing(flyingDef);
                flying.PrepareFromCaravan(raven, pawn, caravan);
                uav = flying;
            }

            if (uav == null)
            {
                return false;
            }

            caravan.pather.StopDead();
            return DroneExpedition.DepartFromCaravan(uav, caravan, target);
        }
    }

    /// <summary>A caravan waiting for its drone does not move: no path can be started until the drone is back.</summary>
    [HarmonyPatch(typeof(Caravan_PathFollower), nameof(Caravan_PathFollower.StartPath))]
    public static class CaravanDroneStopsPath
    {
        public static bool Prefix(Caravan ___caravan)
        {
            if (!DroneExpedition.IsDroneAway(___caravan))
            {
                return true;
            }

            Messages.Message("HD_CaravanDrone_Waiting".Translate(), ___caravan, MessageTypeDefOf.RejectInput, false);
            return false;
        }
    }
}
