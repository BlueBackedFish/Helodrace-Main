using System;
using System.Collections.Generic;
using Helodrace.Ballistics;
using RimWorld;
using UnityEngine;
using Waylith.Math;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Verse;
using Verse.Sound;

namespace Helodrace
{
    /// <summary>
    /// MQ-1 Predator flown from a computer (<see cref="CompMq1GroundStation"/>). It flies in from the map edge to its
    /// orbit, can carry two AGM-114 Hellfire missiles, and leaves over the nearest edge when sent home or when its fuel
    /// runs low; the station then needs time to refuel it.
    /// </summary>
    public class PredatorUav : FixedWingUav
    {
        public const string FlyingDefName = "HD_MQ1_Flying";
        public const string HellfireProjectileDefName = "HD_AGM114_Proj";
        public const int MaxHellfires = 2;
        public const float HellfireMinimumRange = 10f;
        public const float HellfireMaximumRange = 32f;
        private const float HellfireFieldDegrees = 60f;
        private const string TexturePrefix = "Weapons/ModernWar/Drones/HD_MQ1_Hellfire";

        private static readonly DroneFlightProfile PredatorProfile = new DroneFlightProfile
        {
            CruiseSpeed = 0.35f,
            MaxSpeed = 0.45f,
            MinSpeed = 0.28f,
            Acceleration = 0.006f,
            Deceleration = 0.006f,
            MaxTurnDegreesPerTick = 2f,
            TurnRateChangePerTick = 0.25f,
            HeadingGain = 0.12f
        };

        private Thing station;
        private Faction faction;
        private int hellfires;
        private LocalTargetInfo strikeTarget = LocalTargetInfo.Invalid;

        protected override DroneFlightProfile Profile => PredatorProfile;
        protected override float OrbitRadius => 16f;
        protected override float RevealRadius => 18f;
        protected override float LiftCells => 2.5f;
        protected override float ShadowOffsetCells => 4f;
        protected override string ShadowTexPath => "Weapons/ModernWar/Drones/HD_MQ1_Shadow";
        protected override int MaxEnduranceTicks => 30000;
        protected override string BodyTexPath => TexturePrefix + Math.Clamp(hellfires, 0, MaxHellfires);
        protected override int ClimbTicks => 1;
        public override Faction OwnerFaction => faction;
        public int Hellfires => hellfires;

        /// <summary>Starts beyond the map edge on the line from the map centre through the orbit point.</summary>
        public void Enter(Thing groundStation, int loadedHellfires, IntVec3 center)
        {
            station = groundStation;
            faction = groundStation.Faction;
            hellfires = Math.Clamp(loadedHellfires, 0, MaxHellfires);
            Vector2 middle = MapSize * 0.5f;
            Vector2 outward = CellCenter(center) - middle;
            if (outward.LengthSquared() < 1f)
            {
                outward = new Vector2(0f, -1f);
            }

            Vector2 start = EdgePoint(middle, Vector2.Normalize(outward), 8f);
            BeginFlight(start, DroneFlightModel.HeadingOf(CellCenter(center) - start), PredatorProfile.CruiseSpeed, center);
        }

        /// <summary>Point on the ray from <paramref name="origin"/> that lies <paramref name="beyond"/> cells past the map edge.</summary>
        private Vector2 EdgePoint(Vector2 origin, Vector2 direction, float beyond)
        {
            Vector2 size = MapSize;
            float tx = direction.X > 1e-4f ? (size.X - origin.X) / direction.X : direction.X < -1e-4f ? -origin.X / direction.X : float.MaxValue;
            float tz = direction.Y > 1e-4f ? (size.Y - origin.Y) / direction.Y : direction.Y < -1e-4f ? -origin.Y / direction.Y : float.MaxValue;
            return origin + direction * (MathF.Min(tx, tz) + beyond);
        }

        public void DesignateStrike(LocalTargetInfo target)
        {
            if (!CanTakeCommands || hellfires <= 0 || Map == null || !target.Cell.InBounds(Map))
            {
                return;
            }

            strikeTarget = target;
            mode = UavMode.Strike;
        }

        public void ReturnToBase()
        {
            if (CanTakeCommands)
            {
                strikeTarget = LocalTargetInfo.Invalid;
                mode = UavMode.Leaving;
            }
        }

        protected override void OnOrbitSet()
        {
            strikeTarget = LocalTargetInfo.Invalid;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref station, "station");
            Scribe_References.Look(ref faction, "faction");
            Scribe_Values.Look(ref hellfires, "hellfires");
            Scribe_TargetInfo.Look(ref strikeTarget, "strikeTarget");
        }

        protected override void TickMode()
        {
            switch (mode)
            {
                case UavMode.Strike:
                    TickStrike();
                    break;
                case UavMode.Leaving:
                    TickLeaving();
                    break;
                default:
                    base.TickMode();
                    break;
            }
        }

        /// <summary>
        /// Lines up and fires one Hellfire between the minimum and maximum range with the target within the seeker's
        /// field off the nose. Inside the minimum range it holds its heading, passes and comes round again.
        /// </summary>
        private void TickStrike()
        {
            Thing thing = strikeTarget.Thing;
            if (!strikeTarget.IsValid || hellfires <= 0 || thing != null && (thing.Destroyed || !thing.Spawned || thing.Map != Map))
            {
                strikeTarget = LocalTargetInfo.Invalid;
                mode = UavMode.Orbit;
                return;
            }

            Vector2 aim = new Vector2(strikeTarget.CenterVector3.x, strikeTarget.CenterVector3.z);
            DroneFlightState state = FlightState;
            float range = Vector2.Distance(state.Position, aim);
            float desiredHeading = range < HellfireMinimumRange + 6f ? state.Heading : DroneFlightModel.HeadingToward(Profile, state, aim);
            Fly(desiredHeading, Profile.CruiseSpeed);

            float offNose = MathF.Abs(DroneFlightModel.DeltaAngle(heading, DroneFlightModel.HeadingOf(aim - FlatPosition)));
            range = Vector2.Distance(FlatPosition, aim);
            if (IsOverMap && range >= HellfireMinimumRange && range <= HellfireMaximumRange && offNose <= HellfireFieldDegrees)
            {
                FireHellfire();
            }
        }

        private void FireHellfire()
        {
            ThingDef projectileDef = DefDatabase<ThingDef>.GetNamedSilentFail(HellfireProjectileDefName);
            if (projectileDef == null)
            {
                Log.ErrorOnce("Helodrace: " + HellfireProjectileDefName + " ThingDef is missing.", 97160501);
                mode = UavMode.Orbit;
                return;
            }

            Projectile missile = (Projectile)GenSpawn.Spawn(projectileDef, Position, Map);
            UnityEngine.Vector3 origin = new Vector3(exactPosition.X, 0f, exactPosition.Z).ToGame();
            missile.Launch(this, origin, strikeTarget, strikeTarget, ProjectileHitFlags.IntendedTarget, false);
            hellfires--;
            SoundDef.Named("HD_DroneFlight_Start").PlayOneShot(new TargetInfo(Position, Map));
            strikeTarget = LocalTargetInfo.Invalid;
            mode = UavMode.Orbit;
        }

        /// <summary>Heads out over the nearest edge; once past the off-map margin it is back at base.</summary>
        private void TickLeaving()
        {
            Vector2 position = FlatPosition;
            Vector2 size = MapSize;
            float[] gaps = { position.X, size.X - position.X, position.Y, size.Y - position.Y };
            int nearest = Array.IndexOf(gaps, MathF.Min(MathF.Min(gaps[0], gaps[1]), MathF.Min(gaps[2], gaps[3])));
            float exitHeading = nearest switch { 0 => 270f, 1 => 90f, 2 => 180f, _ => 0f };
            Fly(exitHeading, Profile.MaxSpeed, mayLeave: true);

            float margin = DroneFlightModel.OffMapMargin(Profile) + 2f;
            position = FlatPosition;
            if (position.X < -margin || position.Y < -margin || position.X > size.X + margin || position.Y > size.Y + margin)
            {
                station?.TryGetComp<CompMq1GroundStation>()?.Notify_Recovered(this);
                Destroy(DestroyMode.Vanish);
            }
        }

        protected override void OnEnduranceSpent()
        {
            Messages.Message("HD_Mq1_EnduranceOut".Translate(), new TargetInfo(Position, Map), MessageTypeDefOf.NeutralEvent, false);
            strikeTarget = LocalTargetInfo.Invalid;
            mode = UavMode.Leaving;
        }

        public override IEnumerable<Gizmo> CommandGizmos()
        {
            foreach (Gizmo gizmo in base.CommandGizmos())
            {
                yield return gizmo;
            }

            if (OwnerFaction != Faction.OfPlayer || Destroyed || !Spawned)
            {
                yield break;
            }

            Command_Action strike = new Command_Action
            {
                defaultLabel = "HD_Mq1_Hellfire_Label".Translate(hellfires).ToString(),
                defaultDesc = "HD_Mq1_Hellfire_Desc".Translate(HellfireMinimumRange.ToString("0"), HellfireMaximumRange.ToString("0")).ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", false) ?? BaseContent.BadTex,
                action = BeginStrikeTargeting
            };
            if (!CanTakeCommands)
            {
                strike.Disable("HD_Uav_Busy".Translate());
            }
            else if (hellfires <= 0)
            {
                strike.Disable("HD_Mq1_NoHellfire".Translate());
            }

            yield return strike;

            yield return new Command_Action
            {
                defaultLabel = "HD_Mq1_Return_Label".Translate().ToString(),
                defaultDesc = "HD_Mq1_Return_Desc".Translate().ToString(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Halt", false) ?? BaseContent.BadTex,
                Disabled = !CanTakeCommands,
                disabledReason = "HD_Uav_Busy".Translate().ToString(),
                action = ReturnToBase
            };
        }

        private void BeginStrikeTargeting()
        {
            Map map = Map;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = true,
                canTargetBuildings = true,
                canTargetItems = false,
                validator = target => target.Cell.InBounds(map)
            }, target =>
            {
                if (Spawned && !Destroyed)
                {
                    DesignateStrike(target);
                }
            });
        }

        public override string GetInspectString()
        {
            return base.GetInspectString() + "\n" + "HD_Mq1_Hellfires".Translate(hellfires).ToString();
        }
    }

    public class CompProperties_Mq1GroundStation : CompProperties
    {
        /// <summary>Hellfire missiles are loaded from items lying within this many cells of the computer.</summary>
        public float loadRadius = 8f;
        /// <summary>Refuelling and turn-around after a sortie, ticks.</summary>
        public int turnaroundTicks = 10000;

        public CompProperties_Mq1GroundStation()
        {
            compClass = typeof(CompMq1GroundStation);
        }
    }

    /// <summary>
    /// The computer's MQ-1 ground control: launches a sortie (loading up to two Hellfire missiles kept near the
    /// computer), shows the drone's commands while it flies, and counts the turn-around after it is back.
    /// </summary>
    public class CompMq1GroundStation : ThingComp
    {
        public const string HellfireItemDefName = "HD_AGM114_Missile";

        private Thing activeUav;
        private int readyTick;

        private CompProperties_Mq1GroundStation Props => (CompProperties_Mq1GroundStation)props;
        private PredatorUav ActiveUav => activeUav is PredatorUav uav && !uav.Destroyed && uav.Spawned ? uav : null;
        private bool Powered => parent.TryGetComp<CompPowerTrader>()?.PowerOn != false;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref activeUav, "activeMq1");
            Scribe_Values.Look(ref readyTick, "mq1ReadyTick");
        }

        public void Notify_Recovered(PredatorUav uav)
        {
            if (activeUav == uav)
            {
                activeUav = null;
            }

            readyTick = Find.TickManager.TicksGame + Props.turnaroundTicks;
            Messages.Message("HD_Mq1_Returned".Translate(Props.turnaroundTicks.ToStringTicksToPeriod()), parent, MessageTypeDefOf.NeutralEvent, false);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }

            if (parent.Faction != Faction.OfPlayer)
            {
                yield break;
            }

            PredatorUav uav = ActiveUav;
            if (uav != null)
            {
                if (Powered)
                {
                    foreach (Gizmo gizmo in uav.CommandGizmos())
                    {
                        yield return gizmo;
                    }
                }

                yield break;
            }

            int waiting = readyTick - Find.TickManager.TicksGame;
            Command_Action launch = new Command_Action
            {
                defaultLabel = "HD_Mq1_Launch_Label".Translate().ToString(),
                defaultDesc = "HD_Mq1_Launch_Desc".Translate(Props.loadRadius.ToString("0"), PredatorUav.MaxHellfires).ToString(),
                icon = DefDatabase<ThingDef>.GetNamedSilentFail(PredatorUav.FlyingDefName)?.uiIcon ?? BaseContent.BadTex,
                action = BeginLaunch
            };
            if (!Powered)
            {
                launch.Disable("HD_Mq1_NoPower".Translate());
            }
            else if (waiting > 0)
            {
                launch.Disable("HD_Mq1_Turnaround".Translate(waiting.ToStringTicksToPeriod()));
            }

            yield return launch;
        }

        private void BeginLaunch()
        {
            Map map = parent.Map;
            Find.Targeter.BeginTargeting(new TargetingParameters
            {
                canTargetLocations = true,
                canTargetPawns = false,
                canTargetBuildings = false,
                canTargetItems = false,
                validator = target => target.Cell.InBounds(map)
            }, target => Launch(target.Cell));
        }

        private void Launch(IntVec3 center)
        {
            Map map = parent.Map;
            ThingDef flyingDef = DefDatabase<ThingDef>.GetNamedSilentFail(PredatorUav.FlyingDefName);
            if (map == null || flyingDef == null || ActiveUav != null || !Powered)
            {
                return;
            }

            int loaded = TakeHellfires(map, PredatorUav.MaxHellfires);
            IntVec3 edge = CellFinder.RandomEdgeCell(map);
            if (!(GenSpawn.Spawn(ThingMaker.MakeThing(flyingDef), edge, map) is PredatorUav uav))
            {
                return;
            }

            uav.Enter(parent, loaded, center);
            activeUav = uav;
            Messages.Message("HD_Mq1_Launched".Translate(loaded), uav, MessageTypeDefOf.NeutralEvent, false);
        }

        /// <summary>Takes up to <paramref name="count"/> Hellfire missiles from items near the computer.</summary>
        private int TakeHellfires(Map map, int count)
        {
            ThingDef missileDef = DefDatabase<ThingDef>.GetNamedSilentFail(HellfireItemDefName);
            if (missileDef == null)
            {
                return 0;
            }

            int taken = 0;
            int cells = GenRadial.NumCellsInRadius(Props.loadRadius);
            for (int i = 0; i < cells && taken < count; i++)
            {
                IntVec3 cell = parent.Position + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map))
                {
                    continue;
                }

                List<Thing> things = cell.GetThingList(map);
                for (int j = things.Count - 1; j >= 0 && taken < count; j--)
                {
                    Thing thing = things[j];
                    if (thing.def != missileDef || thing.IsForbidden(Faction.OfPlayer))
                    {
                        continue;
                    }

                    int take = Math.Min(count - taken, thing.stackCount);
                    thing.SplitOff(take).Destroy(DestroyMode.Vanish);
                    taken += take;
                }
            }

            return taken;
        }
    }
}
