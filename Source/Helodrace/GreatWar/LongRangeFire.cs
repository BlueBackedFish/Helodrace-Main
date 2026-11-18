using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Sound;

namespace Helodrace
{
    // Off-map indirect fire from a player mortar or howitzer onto another
    // loaded encounter map. The gun keeps its own crew, loaded shell, warmup
    // and cooldown; only the impact moves to the other map. Time-on-target
    // plans one round per gun so every round lands on the same tick.
    public class CompProperties_LongRangeFire : CompProperties
    {
        // World-tile range for continuous long-range fire.
        public float rangeTiles = 2f;
        // World-tile range for time-on-target missions (shorter than rangeTiles).
        public float totRangeTiles = 1f;
        // Multiplier on the gun's own forced-miss radius.
        public float errorMultiplier = 2f;
        // Shell flight between maps: base + per world tile.
        public int flightTicksBase = 120;
        public int flightTicksPerTile = 600;

        public CompProperties_LongRangeFire()
        {
            compClass = typeof(CompLongRangeFire);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef))
            {
                yield return error;
            }
            if (totRangeTiles > rangeTiles)
            {
                yield return "totRangeTiles must not exceed rangeTiles";
            }
            if (!typeof(Building_TurretGun).IsAssignableFrom(parentDef.thingClass))
            {
                yield return "CompLongRangeFire requires a Building_TurretGun";
            }
        }
    }

    public class CompLongRangeFire : ThingComp
    {
        private static readonly MethodInfo ResetCurrentTargetMethod =
            AccessTools.Method(typeof(Building_TurretGun), "ResetCurrentTarget");
        private static readonly MethodInfo ResetForcedTargetMethod =
            AccessTools.Method(typeof(Building_TurretGun), "ResetForcedTarget");
        private static readonly MethodInfo BurstCooldownTimeMethod =
            AccessTools.Method(typeof(Building_TurretGun), "BurstCooldownTime");

        private Map targetMap;
        private IntVec3 targetCell = IntVec3.Invalid;
        private bool timeOnTarget;
        private int totFireTick = -1;
        private int totImpactTick = -1;
        private bool totWarmupNotified;
        private int warmupEndTick = -1;
        private int nextShotTick;
        private int roundsFired;

        public CompProperties_LongRangeFire Props => (CompProperties_LongRangeFire)props;
        public Building_TurretGun Turret => parent as Building_TurretGun;
        public bool HasMission => targetMap != null;

        public bool InRange(Map map, bool tot)
        {
            float distance = LongRangeFireUtility.DistanceTiles(parent.Map, map);
            return distance >= 0f && distance <= (tot ? Props.totRangeTiles : Props.rangeTiles);
        }

        public float ScatterRadius =>
            (Turret?.AttackVerb?.verbProps?.ForcedMissRadius ?? 0f) * Props.errorMultiplier;

        public int FlightTicks(Map map) => Props.flightTicksBase
            + Mathf.RoundToInt(Props.flightTicksPerTile
                * Mathf.Max(0f, LongRangeFireUtility.DistanceTiles(parent.Map, map)));

        public int WarmupTicks()
        {
            float seconds = parent.def.building?.turretBurstWarmupTime.max ?? 0f;
            CompMultiCrewTurret crew = parent.TryGetComp<CompMultiCrewTurret>();
            if (crew != null)
            {
                seconds *= crew.WarmupMultiplier;
            }
            return Mathf.Max(1, seconds.SecondsToTicks());
        }

        private int CooldownTicks()
        {
            float seconds = BurstCooldownTimeMethod != null && Turret != null
                ? (float)BurstCooldownTimeMethod.Invoke(Turret, null)
                : parent.def.building?.turretBurstCooldownTime ?? 0f;
            return Mathf.Max(1, seconds.SecondsToTicks());
        }

        public ThingDef LoadedProjectile =>
            Turret?.gun?.TryGetComp<CompChangeableProjectile>()?.Projectile;

        // Null when the gun can fire a round right now.
        public string NotReadyReason()
        {
            Building_TurretGun turret = Turret;
            if (turret == null || !turret.Spawned)
            {
                return "HD_LongRangeFire_NotReady".Translate();
            }
            CompMannable mannable = turret.TryGetComp<CompMannable>();
            if (mannable != null && !mannable.MannedNow)
            {
                return "HD_LongRangeFire_NotManned".Translate();
            }
            Verb verb = turret.AttackVerb;
            if (verb == null || turret.AllComps.Any(comp => !comp.CompAllowVerbCast(verb)))
            {
                return "HD_LongRangeFire_NoCrew".Translate();
            }
            CompPowerTrader power = turret.TryGetComp<CompPowerTrader>();
            if (power != null && !power.PowerOn)
            {
                return "HD_LongRangeFire_NotReady".Translate();
            }
            if (LoadedProjectile == null)
            {
                return "HD_LongRangeFire_NotLoaded".Translate();
            }
            return null;
        }

        public void StartContinuous(Map map, IntVec3 cell)
        {
            ClearMission();
            targetMap = map;
            targetCell = cell;
            nextShotTick = Find.TickManager.TicksGame;
            StopLocalEngagement();
        }

        public void StartTimeOnTarget(Map map, IntVec3 cell, int fireTick, int impactTick)
        {
            ClearMission();
            targetMap = map;
            targetCell = cell;
            timeOnTarget = true;
            totFireTick = fireTick;
            totImpactTick = impactTick;
            StopLocalEngagement();
        }

        public void ClearMission()
        {
            targetMap = null;
            targetCell = IntVec3.Invalid;
            timeOnTarget = false;
            totFireTick = -1;
            totImpactTick = -1;
            totWarmupNotified = false;
            warmupEndTick = -1;
            roundsFired = 0;
        }

        private void StopLocalEngagement()
        {
            if (Turret == null)
            {
                return;
            }
            ResetForcedTargetMethod?.Invoke(Turret, null);
            ResetCurrentTargetMethod?.Invoke(Turret, null);
        }

        public override void CompTick()
        {
            base.CompTick();
            if (targetMap == null || !parent.Spawned)
            {
                return;
            }
            if (!Find.Maps.Contains(targetMap))
            {
                Messages.Message("HD_LongRangeFire_TargetLost".Translate(parent.LabelShort),
                    parent, MessageTypeDefOf.NeutralEvent, false);
                ClearMission();
                return;
            }

            int now = Find.TickManager.TicksGame;
            if (timeOnTarget)
            {
                if (!totWarmupNotified && now >= totFireTick - WarmupTicks())
                {
                    totWarmupNotified = true;
                    parent.TryGetComp<CompM2A2HowitzerGraphic>()?.NotifyWarmupStarted(
                        Mathf.Max(1, totFireTick - now));
                }
                if (now < totFireTick)
                {
                    return;
                }
                string reason = NotReadyReason();
                if (reason != null)
                {
                    Messages.Message("HD_LongRangeFire_TotAborted".Translate(parent.LabelShort, reason),
                        parent, MessageTypeDefOf.NegativeEvent, false);
                }
                else
                {
                    Fire(totImpactTick);
                }
                ClearMission();
                return;
            }

            if (now < nextShotTick)
            {
                return;
            }
            if (NotReadyReason() != null)
            {
                warmupEndTick = -1;
                return;
            }
            if (warmupEndTick < 0)
            {
                int warmup = WarmupTicks();
                warmupEndTick = now + warmup;
                parent.TryGetComp<CompM2A2HowitzerGraphic>()?.NotifyWarmupStarted(warmup);
                return;
            }
            if (now < warmupEndTick)
            {
                return;
            }
            Fire(-1);
            roundsFired++;
            warmupEndTick = -1;
            nextShotTick = now + CooldownTicks();
        }

        private void Fire(int impactTick)
        {
            Building_TurretGun turret = Turret;
            CompChangeableProjectile loader = turret.gun.TryGetComp<CompChangeableProjectile>();
            ThingDef projectile = loader.Projectile;
            Map map = parent.Map;
            int now = Find.TickManager.TicksGame;

            IntVec3 impact = LongRangeFireUtility.ScatterCell(targetCell, targetMap, ScatterRadius);
            IntVec3 edge = LongRangeFireUtility.IncomingEdgeCell(targetMap, map);
            int arrival = impactTick >= 0
                ? impactTick - LongRangeFireUtility.EdgeTravelTicks(projectile, edge, impact)
                : now + FlightTicks(targetMap);
            CompMannable mannable = turret.TryGetComp<CompMannable>();
            GameComponent_HDLongRangeFire.Instance?.Queue(new LongRangeShell(
                targetMap, impact, edge, projectile, turret, turret.gun,
                mannable?.ManningPawn, Mathf.Max(now + 1, arrival), impactTick));
            loader.Notify_ProjectileLaunched();

            VerbProperties verbProps = turret.AttackVerb?.verbProps;
            verbProps?.soundCast?.PlayOneShot(new TargetInfo(parent.Position, map));
            if (verbProps != null && verbProps.muzzleFlashScale > 0.01f)
            {
                FleckMaker.Static(parent.Position, map, FleckDefOf.ShotFlash, verbProps.muzzleFlashScale);
            }
            parent.TryGetComp<CompM2A2HowitzerGraphic>()?.NotifyShotFired();
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }
            if (parent.Faction != Faction.OfPlayer || !parent.Spawned)
            {
                yield break;
            }

            yield return new Command_HDLongRangeFire(this, false);
            yield return new Command_HDLongRangeFire(this, true);
            if (HasMission)
            {
                yield return new Command_Action
                {
                    defaultLabel = "HD_LongRangeFire_Cancel".Translate(),
                    defaultDesc = "HD_LongRangeFire_CancelDesc".Translate(),
                    icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/Cancel"),
                    action = ClearMission
                };
            }
        }

        public override string CompInspectStringExtra()
        {
            if (targetMap == null)
            {
                return null;
            }
            string mapLabel = LongRangeFireUtility.MapLabel(targetMap);
            if (timeOnTarget)
            {
                int now = Find.TickManager.TicksGame;
                return "HD_LongRangeFire_InspectTot".Translate(
                    mapLabel,
                    Mathf.Max(0, totFireTick - now).ToStringSecondsFromTicks(),
                    Mathf.Max(0, totImpactTick - now).ToStringSecondsFromTicks());
            }
            string text = "HD_LongRangeFire_InspectContinuous".Translate(mapLabel, roundsFired);
            string reason = NotReadyReason();
            return reason != null ? text + " (" + reason + ")" : text;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref targetMap, "hdLongRangeTargetMap");
            Scribe_Values.Look(ref targetCell, "hdLongRangeTargetCell", IntVec3.Invalid);
            Scribe_Values.Look(ref timeOnTarget, "hdLongRangeTot");
            Scribe_Values.Look(ref totFireTick, "hdLongRangeTotFireTick", -1);
            Scribe_Values.Look(ref totImpactTick, "hdLongRangeTotImpactTick", -1);
            Scribe_Values.Look(ref totWarmupNotified, "hdLongRangeTotWarmupNotified");
            Scribe_Values.Look(ref warmupEndTick, "hdLongRangeWarmupEndTick", -1);
            Scribe_Values.Look(ref nextShotTick, "hdLongRangeNextShotTick");
            Scribe_Values.Look(ref roundsFired, "hdLongRangeRoundsFired");
        }
    }

    // Groups across every selected long-range gun so one click plans the
    // whole battery instead of starting a targeting session per gun.
    public class Command_HDLongRangeFire : Command
    {
        private readonly bool timeOnTarget;
        private readonly List<CompLongRangeFire> guns = new List<CompLongRangeFire>();

        public Command_HDLongRangeFire(CompLongRangeFire gun, bool timeOnTarget)
        {
            this.timeOnTarget = timeOnTarget;
            guns.Add(gun);
            CompProperties_LongRangeFire props = gun.Props;
            if (timeOnTarget)
            {
                defaultLabel = "HD_LongRangeFire_TotLabel".Translate();
                defaultDesc = "HD_LongRangeFire_TotDesc".Translate(
                    props.totRangeTiles.ToString("0.#"), gun.ScatterRadius.ToString("0.#"));
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/Attack", false)
                    ?? BaseContent.BadTex;
            }
            else
            {
                defaultLabel = "HD_LongRangeFire_Label".Translate();
                defaultDesc = "HD_LongRangeFire_Desc".Translate(
                    props.rangeTiles.ToString("0.#"), gun.ScatterRadius.ToString("0.#"));
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/LaunchReport", false)
                    ?? BaseContent.BadTex;
            }
            if (!LongRangeFireUtility.TargetMaps(gun.parent.Map).Any(map => gun.InRange(map, timeOnTarget)))
            {
                Disable("HD_LongRangeFire_NoMaps".Translate());
            }
        }

        public override bool GroupsWith(Gizmo other) =>
            other is Command_HDLongRangeFire command && command.timeOnTarget == timeOnTarget;

        public override void MergeWith(Gizmo other)
        {
            base.MergeWith(other);
            if (other is Command_HDLongRangeFire command)
            {
                foreach (CompLongRangeFire gun in command.guns)
                {
                    if (!guns.Contains(gun))
                    {
                        guns.Add(gun);
                    }
                }
                if (disabled && !command.disabled)
                {
                    disabled = false;
                    disabledReason = null;
                }
            }
        }

        public override void ProcessInput(UnityEngine.Event ev)
        {
            base.ProcessInput(ev);
            LongRangeFireUtility.BeginOrder(guns, timeOnTarget);
        }
    }

    public static class LongRangeFireUtility
    {
        private const int TotPlanningMarginTicks = 60;

        public static IEnumerable<Map> TargetMaps(Map from)
        {
            if (from == null)
            {
                yield break;
            }
            foreach (Map map in Find.Maps)
            {
                if (map != from && !map.IsPlayerHome && !map.IsPocketMap && DistanceTiles(from, map) >= 0f)
                {
                    yield return map;
                }
            }
        }

        // Negative when the maps are not on the same world layer.
        public static float DistanceTiles(Map from, Map to)
        {
            if (from == null || to == null || !from.Tile.Valid || !to.Tile.Valid
                || from.Tile.Layer != to.Tile.Layer)
            {
                return -1f;
            }
            return Find.WorldGrid.ApproxDistanceInTiles(from.Tile, to.Tile);
        }

        public static string MapLabel(Map map) =>
            map.Parent?.LabelCap ?? map.ToString();

        public static IntVec3 ScatterCell(IntVec3 center, Map map, float radius)
        {
            int cells = Mathf.Clamp(GenRadial.NumCellsInRadius(radius), 1, GenRadial.RadialPattern.Length);
            return (center + GenRadial.RadialPattern[Rand.Range(0, cells)]).ClampInsideMap(map);
        }

        public static IntVec3 IncomingEdgeCell(Map target, Map source) =>
            MapComponent_HelodMortarSupport.IncomingEdgeCell(
                Find.WorldGrid.GetTileCenter(target.Tile).ToNative(),
                Find.WorldGrid.GetTileCenter(source.Tile).ToNative(),
                target.Size);

        public static int EdgeTravelTicks(ThingDef projectile, IntVec3 edge, IntVec3 impact)
        {
            float speed = projectile?.projectile?.SpeedTilesPerTick ?? 0f;
            return speed > 0f ? Mathf.CeilToInt((edge - impact).LengthHorizontal / speed) : 0;
        }

        public static void BeginOrder(List<CompLongRangeFire> selected, bool tot)
        {
            Map gunMap = selected.FirstOrDefault(gun => gun.parent.Spawned)?.parent.Map;
            List<CompLongRangeFire> guns = selected
                .Where(gun => gun.parent.Spawned && gun.parent.Map == gunMap)
                .ToList();
            if (guns.Count == 0)
            {
                return;
            }

            var options = new List<FloatMenuOption>();
            foreach (Map map in TargetMaps(gunMap))
            {
                List<CompLongRangeFire> inRange = guns.Where(gun => gun.InRange(map, tot)).ToList();
                string label = "HD_LongRangeFire_MapOption".Translate(
                    MapLabel(map), DistanceTiles(gunMap, map).ToString("0.#"), inRange.Count, guns.Count);
                if (inRange.Count == 0)
                {
                    options.Add(new FloatMenuOption(
                        label + ": " + "HD_LongRangeFire_OutOfRange".Translate(), null));
                    continue;
                }
                Map capturedMap = map;
                options.Add(new FloatMenuOption(label, () => BeginCellTargeting(inRange, capturedMap, tot)));
            }
            if (options.Count == 0)
            {
                Messages.Message("HD_LongRangeFire_NoMaps".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static void BeginCellTargeting(List<CompLongRangeFire> guns, Map target, bool tot)
        {
            float ring = guns.Max(gun => gun.ScatterRadius);
            Find.Targeter.StopTargeting();
            Current.Game.CurrentMap = target;
            CameraJumper.TryJump(new TargetInfo(target.Center, target));
            Find.Targeter.BeginTargeting(
                new TargetingParameters
                {
                    canTargetLocations = true,
                    validator = t => t.Cell.InBounds(target) && !t.Cell.Fogged(target)
                },
                t => Order(guns, target, t.Cell, tot),
                highlightAction: t =>
                {
                    if (t.Cell.InBounds(target))
                    {
                        GenDraw.DrawRadiusRing(t.Cell, ring);
                    }
                },
                targetValidator: null,
                caster: null,
                actionWhenFinished: null,
                mouseAttachment: null,
                playSoundOnAction: true,
                onGuiAction: null,
                onUpdateAction: null);
        }

        public static void Order(List<CompLongRangeFire> guns, Map target, IntVec3 cell, bool tot)
        {
            guns = guns.Where(gun => gun.parent.Spawned && gun.InRange(target, tot)).ToList();
            if (!cell.InBounds(target) || cell.Fogged(target) || guns.Count == 0)
            {
                return;
            }
            if (!tot)
            {
                foreach (CompLongRangeFire gun in guns)
                {
                    gun.StartContinuous(target, cell);
                }
                Messages.Message("HD_LongRangeFire_Ordered".Translate(guns.Count, MapLabel(target)),
                    new TargetInfo(cell, target), MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            // Every gun must be crewed and loaded when the plan is made so
            // its fire time can be fixed now.
            var ready = new List<CompLongRangeFire>();
            foreach (CompLongRangeFire gun in guns)
            {
                string reason = gun.NotReadyReason();
                if (reason != null)
                {
                    Messages.Message("HD_LongRangeFire_TotExcluded".Translate(gun.parent.LabelShort, reason),
                        gun.parent, MessageTypeDefOf.RejectInput, false);
                    continue;
                }
                ready.Add(gun);
            }
            if (ready.Count == 0)
            {
                return;
            }

            int now = Find.TickManager.TicksGame;
            IntVec3 edge = IncomingEdgeCell(target, ready[0].parent.Map);
            var leadTicks = new Dictionary<CompLongRangeFire, int>();
            int impactTick = now;
            foreach (CompLongRangeFire gun in ready)
            {
                int lead = gun.FlightTicks(target) + EdgeTravelTicks(gun.LoadedProjectile, edge, cell);
                leadTicks[gun] = lead;
                impactTick = Mathf.Max(impactTick, now + gun.WarmupTicks() + lead);
            }
            impactTick += TotPlanningMarginTicks;
            foreach (CompLongRangeFire gun in ready)
            {
                gun.StartTimeOnTarget(target, cell, impactTick - leadTicks[gun], impactTick);
            }
            Messages.Message("HD_LongRangeFire_TotOrdered".Translate(
                    ready.Count, MapLabel(target), (impactTick - now).ToStringSecondsFromTicks()),
                new TargetInfo(cell, target), MessageTypeDefOf.NeutralEvent, false);
        }
    }

    public class LongRangeShell : IExposable
    {
        public Map map;
        public IntVec3 impact;
        public IntVec3 edge;
        public ThingDef projectile;
        public Thing launcher;
        public Thing equipment;
        public Pawn gunner;
        public int arrivalTick;
        // Time-on-target impact tick; -1 for ordinary rounds.
        public int impactTick = -1;

        public LongRangeShell() { }

        public LongRangeShell(Map map, IntVec3 impact, IntVec3 edge, ThingDef projectile,
            Thing launcher, Thing equipment, Pawn gunner, int arrivalTick, int impactTick)
        {
            this.map = map;
            this.impact = impact;
            this.edge = edge;
            this.projectile = projectile;
            this.launcher = launcher;
            this.equipment = equipment;
            this.gunner = gunner;
            this.arrivalTick = arrivalTick;
            this.impactTick = impactTick;
        }

        public void ExposeData()
        {
            Scribe_References.Look(ref map, "map");
            Scribe_Values.Look(ref impact, "impact");
            Scribe_Values.Look(ref edge, "edge");
            Scribe_Defs.Look(ref projectile, "projectile");
            Scribe_References.Look(ref launcher, "launcher");
            Scribe_References.Look(ref equipment, "equipment");
            Scribe_References.Look(ref gunner, "gunner");
            Scribe_Values.Look(ref arrivalTick, "arrivalTick");
            Scribe_Values.Look(ref impactTick, "impactTick", -1);
        }
    }

    // Shells in flight between maps. Held at game level because the source
    // and target maps tick independently and either may unload mid-flight.
    public class GameComponent_HDLongRangeFire : GameComponent
    {
        private static readonly AccessTools.FieldRef<Projectile, int> TicksToImpact =
            AccessTools.FieldRefAccess<Projectile, int>("ticksToImpact");

        private List<LongRangeShell> shells = new List<LongRangeShell>();

        public static GameComponent_HDLongRangeFire Instance =>
            Current.Game?.GetComponent<GameComponent_HDLongRangeFire>();

        public GameComponent_HDLongRangeFire(Game game) { }

        public void Queue(LongRangeShell shell) => shells.Add(shell);

        public override void GameComponentTick()
        {
            if (shells.Count == 0)
            {
                return;
            }
            int now = Find.TickManager.TicksGame;
            for (int i = shells.Count - 1; i >= 0; i--)
            {
                LongRangeShell shell = shells[i];
                if (shell.map == null || !Find.Maps.Contains(shell.map) || shell.projectile == null)
                {
                    shells.RemoveAt(i);
                    continue;
                }
                if (now < shell.arrivalTick)
                {
                    continue;
                }
                shells.RemoveAt(i);
                Launch(shell);
            }
        }

        private static void Launch(LongRangeShell shell)
        {
            if (HelodMortarSupportCombatBridge.TryLaunchProjectile(
                    shell.projectile, shell.gunner, shell.edge, shell.impact, shell.map))
            {
                return;
            }
            Thing launcher = shell.launcher != null && !shell.launcher.Destroyed ? shell.launcher : null;
            Thing equipment = shell.equipment != null && !shell.equipment.Destroyed ? shell.equipment : null;
            var projectile = (Projectile)GenSpawn.Spawn(shell.projectile, shell.edge, shell.map);
            projectile.Launch(
                launcher,
                shell.edge.ToVector3Shifted(),
                shell.impact,
                shell.impact,
                ProjectileHitFlags.All,
                false,
                equipment,
                null);
            // The on-map flight estimate can be a few ticks off; pin a
            // time-on-target round to its planned impact tick.
            if (shell.impactTick >= 0)
            {
                TicksToImpact(projectile) = Mathf.Max(1, shell.impactTick - Find.TickManager.TicksGame);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref shells, "hdLongRangeShells", LookMode.Deep);
            if (shells == null)
            {
                shells = new List<LongRangeShell>();
            }
            shells.RemoveAll(shell => shell == null);
        }
    }

    // While a long-range mission is active the gun does not engage local
    // targets with the shell it is holding for the mission.
    [HarmonyPatch(typeof(Building_TurretGun), nameof(Building_TurretGun.TryStartShootSomething))]
    public static class Patch_BuildingTurretGun_TryStartShootSomething_LongRangeFire
    {
        [HarmonyPriority(Priority.First)]
        public static bool Prefix(Building_TurretGun __instance) =>
            __instance?.TryGetComp<CompLongRangeFire>()?.HasMission != true;
    }

    [HarmonyPatch(typeof(Building_TurretGun), nameof(Building_TurretGun.OrderAttack))]
    public static class Patch_BuildingTurretGun_OrderAttack_LongRangeFire
    {
        public static void Prefix(Building_TurretGun __instance, LocalTargetInfo targ)
        {
            if (targ.IsValid)
            {
                __instance?.TryGetComp<CompLongRangeFire>()?.ClearMission();
            }
        }
    }
}
