using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace Helodrace
{
    public class CompProperties_DroneTablet : CompProperties
    {
        public CompProperties_DroneTablet()
        {
            compClass = typeof(CompDroneTablet);
        }
    }

    /// <summary>
    /// Military tablet: the wearer throws a drone they carry (an RQ-11 Raven, or a packed FPV drone with a module chosen
    /// from the modules they also carry) and flies it from the tablet.
    /// </summary>
    public class CompDroneTablet : ThingComp
    {
        private Thing activeRaven;
        private Thing activeFpv;

        private Pawn Wearer => (parent.ParentHolder as Pawn_ApparelTracker)?.pawn;
        // The drone this tablet threw, wherever it is now: over a map, or in the world on an expedition.
        private RavenUav ActiveRaven => activeRaven is RavenUav raven && !raven.Destroyed ? raven : null;
        private FpvDrone ActiveFpv => activeFpv is FpvDrone fpv && !fpv.Destroyed ? fpv : null;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref activeRaven, "activeRaven");
            Scribe_References.Look(ref activeFpv, "activeFpv");
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra())
            {
                yield return gizmo;
            }

            Pawn wearer = Wearer;
            if (wearer == null || wearer.Faction != Faction.OfPlayer || !wearer.Spawned)
            {
                yield break;
            }

            RavenUav raven = ActiveRaven;
            if (raven != null && raven.Spawned && raven.Map == wearer.Map)
            {
                foreach (Gizmo gizmo in raven.CommandGizmos())
                {
                    yield return gizmo;
                }
            }
            else if (raven != null)
            {
                yield return FindGizmo(raven, "RQ-11");
            }
            else
            {
                Thing carried = CarriedRaven(wearer);
                Command_Action launch = new Command_Action
                {
                    defaultLabel = "HD_Raven_Launch_Label".Translate().ToString(),
                    defaultDesc = "HD_Raven_Launch_Desc".Translate().ToString(),
                    icon = carried?.def.uiIcon ?? DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.ItemDefName)?.uiIcon ?? BaseContent.BadTex,
                    action = () => BeginLaunch(wearer)
                };
                if (carried == null)
                {
                    launch.Disable("HD_Raven_NoneCarried".Translate());
                }
                else if (wearer.Downed || wearer.InMentalState)
                {
                    launch.Disable("HD_Raven_CannotThrow".Translate());
                }

                yield return launch;
            }

            FpvDrone fpv = ActiveFpv;
            if (fpv != null && fpv.Spawned && fpv.Map == wearer.Map)
            {
                foreach (Gizmo gizmo in fpv.CommandGizmos())
                {
                    yield return gizmo;
                }
            }
            else if (fpv != null)
            {
                yield return FindGizmo(fpv, "FPV");
            }
            else
            {
                MinifiedThing packed = CarriedFpv(wearer);
                Command_Action launch = new Command_Action
                {
                    defaultLabel = "HD_FpvLaunch_Label".Translate().ToString(),
                    defaultDesc = "HD_FpvLaunch_Desc".Translate().ToString(),
                    icon = packed?.InnerThing?.def.uiIcon ?? DefDatabase<ThingDef>.GetNamedSilentFail("HD_FPVDrone")?.uiIcon ?? BaseContent.BadTex,
                    action = () => BeginFpvLaunch(wearer)
                };
                if (packed == null)
                {
                    launch.Disable("HD_FpvLaunch_NoneCarried".Translate());
                }
                else if (wearer.Downed || wearer.InMentalState)
                {
                    launch.Disable("HD_Raven_CannotThrow".Translate());
                }

                yield return launch;
            }
        }

        /// <summary>The drone is away on an expedition: its commands are on it, over its map; this takes the view there.</summary>
        private static Gizmo FindGizmo(Thing drone, string name)
        {
            return new Command_Action
            {
                defaultLabel = "HD_Drone_Find_Label".Translate(name).ToString(),
                defaultDesc = "HD_Drone_Find_Desc".Translate().ToString(),
                icon = drone.def.uiIcon ?? BaseContent.BadTex,
                action = () =>
                {
                    GlobalTargetInfo where = DroneExpedition.LocationOf(drone);
                    if (where.IsValid)
                    {
                        CameraJumper.TryJump(where);
                    }
                }
            };
        }

        // ---- RQ-11 ----------------------------------------------------------------------------------------------

        /// <summary>An RQ-11 in the wearer's inventory.</summary>
        private static Thing CarriedRaven(Pawn wearer)
        {
            ThingDef ravenDef = DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.ItemDefName);
            if (ravenDef == null || wearer.inventory == null)
            {
                return null;
            }

            foreach (Thing thing in wearer.inventory.innerContainer)
            {
                if (thing.def == ravenDef)
                {
                    return thing;
                }
            }

            return null;
        }

        private void BeginLaunch(Pawn wearer)
        {
            Map map = wearer.Map;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target => target.Cell.InBounds(map)
            }, target =>
            {
                Thing carried = CarriedRaven(wearer);
                ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(RavenUav.FlyingDefName);
                if (carried == null || flyingDef == null || ActiveRaven != null || !wearer.Spawned || wearer.Downed)
                {
                    Messages.Message("HD_Raven_NoneCarried".Translate(), wearer, MessageTypeDefOf.RejectInput, false);
                    return;
                }

                // Thrown by hand from where the operator stands.
                IntVec3 cell = wearer.Position;
                Thing raven = carried.stackCount > 1 ? carried.SplitOff(1) : carried;
                wearer.inventory.innerContainer.Remove(raven);
                if (!(GenSpawn.Spawn(ThingMaker.MakeThing(flyingDef), cell, map) is RavenUav flying))
                {
                    wearer.inventory.innerContainer.TryAdd(raven);
                    return;
                }

                flying.Launch(raven, wearer, parent, target.Cell);
                activeRaven = flying;
                SoundDef.Named("HD_DroneFlight_Start").PlayOneShot(new TargetInfo(cell, map));
            });
        }

        // ---- FPV ------------------------------------------------------------------------------------------------

        private static MinifiedThing CarriedFpv(Pawn wearer) => FpvLaunchMenu.CarriedFpv(wearer);

        private void BeginFpvLaunch(Pawn wearer)
        {
            FpvLaunchMenu.Begin(wearer, true, (module, fiber, round) => BeginFpvTargeting(wearer, module, fiber, round));
        }

        private void BeginFpvTargeting(Pawn wearer, FpvModule module, bool fiber, ThingDef round)
        {
            Map map = wearer.Map;
            bool things = FpvModules.IsWarhead(module) || module == FpvModule.MortarDrop && round != null;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetBuildings = things,
                canTargetItems = false,
                canTargetPawns = things,
                validator = target => target.Cell.InBounds(map)
            }, target =>
            {
                MinifiedThing packed = CarriedFpv(wearer);
                if (packed == null || ActiveFpv != null || !wearer.Spawned || wearer.Downed)
                {
                    Messages.Message("HD_FpvLaunch_NoneCarried".Translate(), wearer, MessageTypeDefOf.RejectInput, false);
                    return;
                }

                FpvDrone drone = FpvDrone.LaunchFromItem(wearer, packed, module, fiber, round, target);
                if (drone == null)
                {
                    Messages.Message("HD_FpvLaunch_Failed".Translate(), wearer, MessageTypeDefOf.RejectInput, false);
                    return;
                }

                activeFpv = drone;
            });
        }
    }

    /// <summary>
    /// Choosing what a pawn's packed FPV drone flies with: the module from those the pawn carries, then the mortar
    /// round of a drop release (asked only when more than one kind is carried), then a fiber spool if one is carried.
    /// </summary>
    public static class FpvLaunchMenu
    {
        public static MinifiedThing CarriedFpv(Pawn pawn)
        {
            if (pawn?.inventory == null)
            {
                return null;
            }

            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (thing is MinifiedThing packed && packed.InnerThing is Building_FpvDrone)
                {
                    return packed;
                }
            }

            return null;
        }

        public static void Begin(Pawn pawn, bool allowFiber, System.Action<FpvModule, bool, ThingDef> chosen)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>
            {
                new FloatMenuOption(FpvModules.Label(FpvModule.None), () => ChooseRound(pawn, FpvModule.None, allowFiber, chosen))
            };
            foreach (FpvModule module in FpvModules.Fittable)
            {
                int carried = DroneCarry.CountCarried(pawn, FpvModules.ItemDef(module));
                string label = "HD_FpvLaunch_ModuleOption".Translate(FpvModules.Label(module), carried).ToString();
                if (carried <= 0)
                {
                    options.Add(new FloatMenuOption(label, null));
                }
                else if (module == FpvModule.MortarDrop && CarriedRounds(pawn).Count == 0)
                {
                    options.Add(new FloatMenuOption("HD_FpvLaunch_ModuleNoRound".Translate(FpvModules.Label(module)).ToString(), null));
                }
                else
                {
                    FpvModule picked = module;
                    options.Add(new FloatMenuOption(label, () => ChooseRound(pawn, picked, allowFiber, chosen)));
                }
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static List<ThingDef> CarriedRounds(Pawn pawn)
        {
            List<ThingDef> rounds = new List<ThingDef>();
            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (FpvModules.IsDropRound(thing.def) && !rounds.Contains(thing.def))
                {
                    rounds.Add(thing.def);
                }
            }

            return rounds;
        }

        private static void ChooseRound(Pawn pawn, FpvModule module, bool allowFiber, System.Action<FpvModule, bool, ThingDef> chosen)
        {
            if (module != FpvModule.MortarDrop)
            {
                ChooseFiber(pawn, module, null, allowFiber, chosen);
                return;
            }

            List<ThingDef> rounds = CarriedRounds(pawn);
            if (rounds.Count == 1)
            {
                ChooseFiber(pawn, module, rounds[0], allowFiber, chosen);
                return;
            }

            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (ThingDef round in rounds)
            {
                ThingDef picked = round;
                options.Add(new FloatMenuOption("HD_FpvLaunch_RoundOption".Translate(round.LabelCap, DroneCarry.CountCarried(pawn, round)).ToString(),
                    () => ChooseFiber(pawn, module, picked, allowFiber, chosen)));
            }

            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static void ChooseFiber(Pawn pawn, FpvModule module, ThingDef round, bool allowFiber, System.Action<FpvModule, bool, ThingDef> chosen)
        {
            ThingDef spoolDef = DefDatabase<ThingDef>.GetNamedSilentFail(FpvModules.FiberSpoolDefName);
            if (!allowFiber || spoolDef == null || DroneCarry.CountCarried(pawn, spoolDef) <= 0)
            {
                chosen(module, false, round);
                return;
            }

            Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
            {
                new FloatMenuOption("HD_FpvLaunch_Fiber_Fit".Translate().ToString(), () => chosen(module, true, round)),
                new FloatMenuOption("HD_FpvLaunch_Fiber_Skip".Translate().ToString(), () => chosen(module, false, round))
            }));
        }
    }
}
