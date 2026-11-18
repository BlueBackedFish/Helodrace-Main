using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.Sound;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace
{
    // Off-map indirect fire from a player mortar or howitzer onto another
    // loaded encounter map. The crew first re-lays the mount so the target
    // world tile sits at the centre of its traverse, then the barrel turns
    // onto that bearing, then the gun fires with its own crew, loaded shell,
    // warmup and cooldown. Time-on-target plans one round per gun once the
    // whole battery is laid, so every round lands on the same tick. MRSI
    // plans several rounds per gun on different arcs that land together;
    // how many depends on the gun's rate of fire.
    public enum LongRangeFireMode
    {
        Continuous,
        TimeOnTarget,
        Mrsi
    }

    public class CompProperties_LongRangeFire : CompProperties
    {
        // World-tile range for continuous fire and time on target.
        public float rangeTiles = 2f;
        // World-tile range for MRSI (shorter than rangeTiles: near maximum
        // range only one usable arc is left).
        public float mrsiRangeTiles = 1f;
        // Flight-time spread between the highest and lowest usable arc.
        // Rounds = 1 + window / round interval (the gun's cooldown).
        public int mrsiWindowTicks = 1200;
        public int mrsiMaxRounds = 3;
        // Ready rounds stacked within this radius of the gun are loaded
        // between MRSI rounds.
        public float readyAmmoRadius = 2.9f;
        // Multiplier on the gun's own forced-miss radius.
        public float errorMultiplier = 2f;
        // Shell flight between maps: base + per world tile.
        public int flightTicksBase = 120;
        public int flightTicksPerTile = 600;
        // Barrel traverse rate once the mount is laid.
        public float barrelTraverseDegreesPerSecond = 6f;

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
            if (mrsiRangeTiles > rangeTiles)
            {
                yield return "mrsiRangeTiles must not exceed rangeTiles";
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

        private const float MountToleranceDegrees = 0.5f;
        private const float BarrelToleranceDegrees = 0.1f;

        private Map targetMap;
        private IntVec3 targetCell = IntVec3.Invalid;
        private float aimHeading = float.NaN;
        private bool timeOnTarget;
        private int totBatteryId = -1;
        private int totFireTick = -1;
        private int totImpactTick = -1;
        private bool totWarmupNotified;
        private bool mrsi;
        private int salvoRounds = 1;
        private int salvoInterval;
        private int salvoRoundsDone;
        private int warmupEndTick = -1;
        private int nextShotTick;
        private int roundsFired;

        public CompProperties_LongRangeFire Props => (CompProperties_LongRangeFire)props;
        public Building_TurretGun Turret => parent as Building_TurretGun;
        public bool HasMission => targetMap != null;
        public bool HoldsAim => targetMap != null && !float.IsNaN(aimHeading);
        public float AimHeading => aimHeading;
        public int TotBatteryId => timeOnTarget ? totBatteryId : -1;
        public bool TotPlanned => timeOnTarget && totFireTick >= 0;
        public bool IsMrsi => timeOnTarget && mrsi;
        public int SalvoRounds => salvoRounds;
        public int SalvoInterval => salvoInterval;
        public int SalvoRoundsDone => salvoRoundsDone;
        public int LastFireTick { get; private set; } = -1;
        private CompTurretMount Mount => parent.GetComp<CompTurretMount>();

        // The legs or trails point at the target world tile.
        public bool Laid
        {
            get
            {
                CompTurretMount mount = Mount;
                return mount == null || (!mount.RelayPending && System.Math.Abs(
                    TurretTraverseUtility.DeltaAngle(mount.MountAngle, aimHeading)) <= MountToleranceDegrees);
            }
        }

        // The barrel is on the bearing to the target world tile.
        public bool Aimed => Turret?.Top == null || System.Math.Abs(
            TurretTraverseUtility.DeltaAngle(Turret.Top.CurRotation, aimHeading)) <= BarrelToleranceDegrees;

        public bool ReadyForTot => HoldsAim && Laid && Aimed && NotReadyReason() == null;

        public float RangeTiles(LongRangeFireMode mode) =>
            mode == LongRangeFireMode.Mrsi ? Props.mrsiRangeTiles : Props.rangeTiles;

        public bool InRange(Map map, LongRangeFireMode mode)
        {
            float distance = LongRangeFireUtility.DistanceTiles(parent.Map, map);
            return distance >= 0f && distance <= RangeTiles(mode);
        }

        // Rounds one gun can put in the air before the first lands: the
        // spread between its highest and lowest arc over its round interval.
        public int MrsiRoundsByRate() => Mathf.Clamp(
            1 + Props.mrsiWindowTicks / CooldownTicks(), 1, Mathf.Max(1, Props.mrsiMaxRounds));

        private IEnumerable<Thing> ReadyRounds()
        {
            CompChangeableProjectile loader = Turret?.gun?.TryGetComp<CompChangeableProjectile>();
            if (loader == null || !parent.Spawned)
            {
                yield break;
            }
            Map map = parent.Map;
            int cells = GenRadial.NumCellsInRadius(Props.readyAmmoRadius);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 cell = parent.Position + GenRadial.RadialPattern[i];
                if (!cell.InBounds(map))
                {
                    continue;
                }
                foreach (Thing thing in cell.GetThingList(map))
                {
                    if (thing.def.category == ThingCategory.Item && thing.def.projectileWhenLoaded != null
                        && !thing.IsForbidden(Faction.OfPlayer) && loader.allowedShellsSettings.AllowedToAccept(thing))
                    {
                        yield return thing;
                    }
                }
            }
        }

        public int ReadyRoundCount() => ReadyRounds().Sum(thing => thing.stackCount);

        // MRSI rounds this gun can fire now: its rate of fire, limited by the
        // loaded shell plus the ready rounds beside it.
        public int MrsiRoundsAvailable() =>
            Mathf.Min(MrsiRoundsByRate(), (LoadedProjectile != null ? 1 : 0) + ReadyRoundCount());

        // The loader hands the next ready round into the gun.
        private bool LoadReadyRound()
        {
            CompChangeableProjectile loader = Turret?.gun?.TryGetComp<CompChangeableProjectile>();
            Thing round = ReadyRounds().FirstOrDefault();
            if (loader == null || round == null)
            {
                return false;
            }
            ThingDef shell = round.def;
            round.SplitOff(1).Destroy();
            loader.LoadShell(shell, 1);
            return true;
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

        public int CooldownTicks()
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
            if (TurretTraverseUtility.Switching(turret))
            {
                return "HD_LongRangeFire_MountLifted".Translate();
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
            aimHeading = LongRangeFireUtility.BearingDegrees(parent.Map, map);
            nextShotTick = Find.TickManager.TicksGame;
            StopLocalEngagement();
        }

        // A time-on-target (one round) or MRSI (several rounds) salvo that
        // waits for the rest of its battery before the fire times are fixed.
        public void StartSalvo(Map map, IntVec3 cell, int batteryId, bool mrsiSalvo, int rounds)
        {
            ClearMission();
            targetMap = map;
            targetCell = cell;
            aimHeading = LongRangeFireUtility.BearingDegrees(parent.Map, map);
            timeOnTarget = true;
            totBatteryId = batteryId;
            mrsi = mrsiSalvo;
            salvoRounds = Mathf.Max(1, rounds);
            StopLocalEngagement();
        }

        // Round k fires at firstFireTick + k * interval; all land at impactTick.
        public void SetTotTimes(int firstFireTick, int impactTick, int interval, int rounds)
        {
            totFireTick = firstFireTick;
            totImpactTick = impactTick;
            salvoInterval = interval;
            salvoRounds = Mathf.Max(1, rounds);
        }

        private int NextSalvoFireTick => totFireTick + salvoRoundsDone * salvoInterval;

        public void ClearMission()
        {
            targetMap = null;
            targetCell = IntVec3.Invalid;
            aimHeading = float.NaN;
            timeOnTarget = false;
            totBatteryId = -1;
            totFireTick = -1;
            totImpactTick = -1;
            totWarmupNotified = false;
            mrsi = false;
            salvoRounds = 1;
            salvoInterval = 0;
            salvoRoundsDone = 0;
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
            if (!LayAndAim())
            {
                warmupEndTick = -1;
                if (TotPlanned && now >= NextSalvoFireTick)
                {
                    Messages.Message("HD_LongRangeFire_TotAborted".Translate(parent.LabelShort,
                        "HD_LongRangeFire_NotAimed".Translate()), parent, MessageTypeDefOf.NegativeEvent, false);
                    ClearMission();
                }
                return;
            }
            if (timeOnTarget)
            {
                if (totFireTick < 0)
                {
                    return; // waiting for the rest of the battery to lay
                }
                if (!totWarmupNotified && now >= totFireTick - WarmupTicks())
                {
                    totWarmupNotified = true;
                    parent.TryGetComp<CompM2A2HowitzerGraphic>()?.NotifyWarmupStarted(
                        Mathf.Max(1, totFireTick - now));
                }
                if (now < NextSalvoFireTick)
                {
                    return;
                }
                if (salvoRoundsDone > 0 && LoadedProjectile == null)
                {
                    LoadReadyRound();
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
                salvoRoundsDone++;
                if (salvoRoundsDone >= salvoRounds)
                {
                    ClearMission();
                }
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

        // Re-lays the mount onto the target bearing first, then turns the
        // barrel onto it. True once both are on the bearing.
        private bool LayAndAim()
        {
            CompTurretMount mount = Mount;
            if (!Laid)
            {
                if (!mount.RelayPending || System.Math.Abs(
                    TurretTraverseUtility.DeltaAngle(mount.PendingAngle, aimHeading)) > MountToleranceDegrees)
                {
                    mount.RequestRelay(aimHeading);
                }
                return false;
            }
            TurretTop top = Turret?.Top;
            if (top == null || Aimed)
            {
                return true;
            }
            // Someone has to be at the gun to traverse it; a missing shell does not stop it.
            CompMannable mannable = parent.TryGetComp<CompMannable>();
            if ((mannable != null && !mannable.MannedNow) || TurretTraverseUtility.Switching(parent))
            {
                return false;
            }
            float step = Props.barrelTraverseDegreesPerSecond / GenTicks.TicksPerRealSecond;
            float delta = TurretTraverseUtility.DeltaAngle(top.CurRotation, aimHeading);
            top.CurRotation = System.Math.Abs(delta) <= step
                ? TurretTraverseUtility.Normalize(aimHeading)
                : TurretTraverseUtility.Normalize(top.CurRotation + System.Math.Sign(delta) * step);
            return Aimed;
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
            LastFireTick = now;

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

            yield return new Command_HDLongRangeFire(this, LongRangeFireMode.Continuous);
            yield return new Command_HDLongRangeFire(this, LongRangeFireMode.TimeOnTarget);
            yield return new Command_HDLongRangeFire(this, LongRangeFireMode.Mrsi);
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
            if (!Laid)
            {
                return "HD_LongRangeFire_InspectLaying".Translate(mapLabel, aimHeading.ToString("0"));
            }
            if (!Aimed)
            {
                return "HD_LongRangeFire_InspectAiming".Translate(mapLabel, aimHeading.ToString("0"));
            }
            if (timeOnTarget && totFireTick < 0)
            {
                return "HD_LongRangeFire_InspectTotWaiting".Translate(mapLabel);
            }
            if (timeOnTarget && mrsi)
            {
                int now = Find.TickManager.TicksGame;
                return "HD_LongRangeFire_InspectMrsi".Translate(
                    mapLabel,
                    salvoRoundsDone,
                    salvoRounds,
                    Mathf.Max(0, NextSalvoFireTick - now).ToStringSecondsFromTicks(),
                    Mathf.Max(0, totImpactTick - now).ToStringSecondsFromTicks());
            }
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
            Scribe_Values.Look(ref aimHeading, "hdLongRangeAimHeading", float.NaN);
            Scribe_Values.Look(ref timeOnTarget, "hdLongRangeTot");
            Scribe_Values.Look(ref totBatteryId, "hdLongRangeTotBattery", -1);
            Scribe_Values.Look(ref totFireTick, "hdLongRangeTotFireTick", -1);
            Scribe_Values.Look(ref totImpactTick, "hdLongRangeTotImpactTick", -1);
            Scribe_Values.Look(ref totWarmupNotified, "hdLongRangeTotWarmupNotified");
            Scribe_Values.Look(ref mrsi, "hdLongRangeMrsi");
            Scribe_Values.Look(ref salvoRounds, "hdLongRangeSalvoRounds", 1);
            Scribe_Values.Look(ref salvoInterval, "hdLongRangeSalvoInterval");
            Scribe_Values.Look(ref salvoRoundsDone, "hdLongRangeSalvoRoundsDone");
            Scribe_Values.Look(ref warmupEndTick, "hdLongRangeWarmupEndTick", -1);
            Scribe_Values.Look(ref nextShotTick, "hdLongRangeNextShotTick");
            Scribe_Values.Look(ref roundsFired, "hdLongRangeRoundsFired");
        }
    }

    // Groups across every selected long-range gun so one click plans the
    // whole battery instead of starting a targeting session per gun.
    public class Command_HDLongRangeFire : Command
    {
        private readonly LongRangeFireMode mode;
        private readonly List<CompLongRangeFire> guns = new List<CompLongRangeFire>();

        public Command_HDLongRangeFire(CompLongRangeFire gun, LongRangeFireMode mode)
        {
            this.mode = mode;
            guns.Add(gun);
            CompProperties_LongRangeFire props = gun.Props;
            if (mode == LongRangeFireMode.TimeOnTarget)
            {
                defaultLabel = "HD_LongRangeFire_TotLabel".Translate();
                defaultDesc = "HD_LongRangeFire_TotDesc".Translate(
                    props.rangeTiles.ToString("0.#"), gun.ScatterRadius.ToString("0.#"));
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/Attack", false)
                    ?? BaseContent.BadTex;
            }
            else if (mode == LongRangeFireMode.Mrsi)
            {
                int rounds = gun.MrsiRoundsByRate();
                defaultLabel = "HD_LongRangeFire_MrsiLabel".Translate();
                defaultDesc = "HD_LongRangeFire_MrsiDesc".Translate(
                    props.mrsiRangeTiles.ToString("0.#"), gun.ScatterRadius.ToString("0.#"), rounds,
                    gun.CooldownTicks().ToStringSecondsFromTicks(), props.readyAmmoRadius.ToString("0"));
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/FireAtWill", false)
                    ?? BaseContent.BadTex;
                if (rounds < 2)
                {
                    Disable("HD_LongRangeFire_MrsiRateTooLow".Translate());
                }
            }
            else
            {
                defaultLabel = "HD_LongRangeFire_Label".Translate();
                defaultDesc = "HD_LongRangeFire_Desc".Translate(
                    props.rangeTiles.ToString("0.#"), gun.ScatterRadius.ToString("0.#"));
                icon = ContentFinder<UnityEngine.Texture2D>.Get("UI/Commands/LaunchReport", false)
                    ?? BaseContent.BadTex;
            }
            if (!disabled && !LongRangeFireUtility.TargetMaps(gun.parent.Map).Any(map => gun.InRange(map, mode)))
            {
                Disable("HD_LongRangeFire_NoMaps".Translate());
            }
        }

        public override bool GroupsWith(Gizmo other) =>
            other is Command_HDLongRangeFire command && command.mode == mode;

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
            LongRangeFireUtility.BeginOrder(guns, mode);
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

        // Map heading (0 north, 90 east) on the source map that points at the
        // target map's world tile, in the same local frame as the incoming-shell edge.
        public static float BearingDegrees(Map from, Map to)
        {
            Vector3 origin = Vector3.Normalize(Find.WorldGrid.GetTileCenter(from.Tile).ToNative());
            Vector3 target = Vector3.Normalize(Find.WorldGrid.GetTileCenter(to.Tile).ToNative());
            Vector3 toward = target - origin;
            toward -= origin * Vector3.Dot(toward, origin);
            Vector3 east = Vector3.Cross(Vector3.UnitY, origin);
            east = east.LengthSquared() < 0.0001f ? Vector3.UnitX : Vector3.Normalize(east);
            Vector3 north = Vector3.Cross(origin, east);
            var flat = new Vector3(Vector3.Dot(toward, east), 0f, Vector3.Dot(toward, north));
            return TurretTraverseUtility.Normalize(TurretTraverseUtility.Heading(flat));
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

        public static void BeginOrder(List<CompLongRangeFire> selected, LongRangeFireMode mode)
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
                List<CompLongRangeFire> inRange = guns.Where(gun => gun.InRange(map, mode)).ToList();
                string label = "HD_LongRangeFire_MapOption".Translate(
                    MapLabel(map), DistanceTiles(gunMap, map).ToString("0.#"), inRange.Count, guns.Count);
                if (inRange.Count == 0)
                {
                    options.Add(new FloatMenuOption(
                        label + ": " + "HD_LongRangeFire_OutOfRange".Translate(), null));
                    continue;
                }
                Map capturedMap = map;
                options.Add(new FloatMenuOption(label, () => BeginCellTargeting(inRange, capturedMap, mode)));
            }
            if (options.Count == 0)
            {
                Messages.Message("HD_LongRangeFire_NoMaps".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private static void BeginCellTargeting(List<CompLongRangeFire> guns, Map target, LongRangeFireMode mode)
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
                t => Order(guns, target, t.Cell, mode),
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

        public static void Order(List<CompLongRangeFire> guns, Map target, IntVec3 cell, LongRangeFireMode mode)
        {
            guns = guns.Where(gun => gun.parent.Spawned && gun.InRange(target, mode)).ToList();
            if (!cell.InBounds(target) || cell.Fogged(target) || guns.Count == 0)
            {
                return;
            }
            if (mode == LongRangeFireMode.Continuous)
            {
                foreach (CompLongRangeFire gun in guns)
                {
                    gun.StartContinuous(target, cell);
                }
                Messages.Message("HD_LongRangeFire_Ordered".Translate(guns.Count, MapLabel(target)),
                    new TargetInfo(cell, target), MessageTypeDefOf.NeutralEvent, false);
                return;
            }

            // Every gun must be crewed and loaded when ordered. The fire
            // times are fixed once the whole battery is laid and aimed.
            var ready = new List<CompLongRangeFire>();
            foreach (CompLongRangeFire gun in guns)
            {
                string reason = gun.NotReadyReason();
                if (reason == null && mode == LongRangeFireMode.Mrsi && gun.MrsiRoundsAvailable() < 2)
                {
                    reason = gun.MrsiRoundsByRate() < 2
                        ? "HD_LongRangeFire_MrsiRateTooLow".Translate()
                        : "HD_LongRangeFire_MrsiNoReadyRounds".Translate();
                }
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
            bool mrsi = mode == LongRangeFireMode.Mrsi;
            GameComponent_HDLongRangeFire.Instance.AddBattery(ready, target, cell, mrsi);
            if (mrsi)
            {
                Messages.Message("HD_LongRangeFire_MrsiOrdered".Translate(ready.Count, MapLabel(target),
                        ready.Sum(gun => gun.SalvoRounds)),
                    new TargetInfo(cell, target), MessageTypeDefOf.NeutralEvent, false);
                return;
            }
            Messages.Message("HD_LongRangeFire_TotOrdered".Translate(ready.Count, MapLabel(target)),
                new TargetInfo(cell, target), MessageTypeDefOf.NeutralEvent, false);
        }

        // Fixes the fire ticks of a laid battery so all rounds land together.
        public static int PlanTimeOnTarget(List<CompLongRangeFire> battery, Map target, IntVec3 cell)
        {
            int now = Find.TickManager.TicksGame;
            IntVec3 edge = IncomingEdgeCell(target, battery[0].parent.Map);
            var leadTicks = new Dictionary<CompLongRangeFire, int>();
            var rounds = new Dictionary<CompLongRangeFire, int>();
            var intervals = new Dictionary<CompLongRangeFire, int>();
            int impactTick = now;
            foreach (CompLongRangeFire gun in battery)
            {
                // The last round flies the lowest usable arc (the normal
                // flight); each earlier round flies a higher, longer arc.
                int lead = gun.FlightTicks(target) + EdgeTravelTicks(gun.LoadedProjectile, edge, cell);
                int count = gun.IsMrsi ? Mathf.Clamp(gun.MrsiRoundsAvailable(), 1, gun.SalvoRounds) : 1;
                int interval = gun.CooldownTicks();
                leadTicks[gun] = lead;
                rounds[gun] = count;
                intervals[gun] = interval;
                impactTick = Mathf.Max(impactTick, now + gun.WarmupTicks() + (count - 1) * interval + lead);
            }
            impactTick += TotPlanningMarginTicks;
            foreach (CompLongRangeFire gun in battery)
            {
                int first = impactTick - leadTicks[gun] - (rounds[gun] - 1) * intervals[gun];
                gun.SetTotTimes(first, impactTick, intervals[gun], rounds[gun]);
            }
            return impactTick;
        }
    }

    // Guns ordered into one time-on-target mission. They wait until every
    // one is laid and aimed before the fire times are fixed.
    public class TotBattery : IExposable
    {
        public int id;
        public List<Thing> guns = new List<Thing>();
        public Map target;
        public IntVec3 cell;

        public void ExposeData()
        {
            Scribe_Values.Look(ref id, "id");
            Scribe_Collections.Look(ref guns, "guns", LookMode.Reference);
            Scribe_References.Look(ref target, "target");
            Scribe_Values.Look(ref cell, "cell");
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
        private List<TotBattery> batteries = new List<TotBattery>();
        private int nextBatteryId = 1;

        public static GameComponent_HDLongRangeFire Instance =>
            Current.Game?.GetComponent<GameComponent_HDLongRangeFire>();

        public GameComponent_HDLongRangeFire(Game game) { }

        public void Queue(LongRangeShell shell) => shells.Add(shell);

        public void AddBattery(List<CompLongRangeFire> guns, Map target, IntVec3 cell, bool mrsi)
        {
            var battery = new TotBattery
            {
                id = nextBatteryId++,
                guns = guns.Select(gun => (Thing)gun.parent).ToList(),
                target = target,
                cell = cell
            };
            foreach (CompLongRangeFire gun in guns)
            {
                gun.StartSalvo(target, cell, battery.id, mrsi, mrsi ? gun.MrsiRoundsAvailable() : 1);
            }
            batteries.Add(battery);
        }

        private void TickBatteries()
        {
            for (int i = batteries.Count - 1; i >= 0; i--)
            {
                TotBattery battery = batteries[i];
                List<CompLongRangeFire> guns = battery.guns
                    .Select(thing => thing?.TryGetComp<CompLongRangeFire>())
                    .Where(gun => gun != null && gun.parent.Spawned && gun.TotBatteryId == battery.id)
                    .ToList();
                if (guns.Count == 0 || battery.target == null || !Find.Maps.Contains(battery.target))
                {
                    batteries.RemoveAt(i);
                    continue;
                }
                if (!guns.All(gun => gun.ReadyForTot))
                {
                    continue;
                }
                int impactTick = LongRangeFireUtility.PlanTimeOnTarget(guns, battery.target, battery.cell);
                batteries.RemoveAt(i);
                Messages.Message("HD_LongRangeFire_TotPlanned".Translate(guns.Count,
                        LongRangeFireUtility.MapLabel(battery.target),
                        (impactTick - Find.TickManager.TicksGame).ToStringSecondsFromTicks()),
                    new TargetInfo(battery.cell, battery.target), MessageTypeDefOf.NeutralEvent, false);
            }
        }

        public override void GameComponentTick()
        {
            if (batteries.Count > 0)
            {
                TickBatteries();
            }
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
            Scribe_Collections.Look(ref batteries, "hdLongRangeTotBatteries", LookMode.Deep);
            Scribe_Values.Look(ref nextBatteryId, "hdLongRangeNextBatteryId", 1);
            shells ??= new List<LongRangeShell>();
            batteries ??= new List<TotBattery>();
            shells.RemoveAll(shell => shell == null);
            batteries.RemoveAll(battery => battery == null);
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

    // The barrel holds the long-range bearing instead of idling round.
    [HarmonyPatch(typeof(TurretTop), nameof(TurretTop.TurretTopTick))]
    public static class Patch_TurretTop_TurretTopTick_LongRangeFire
    {
        private static readonly AccessTools.FieldRef<TurretTop, Building_Turret> ParentTurret =
            AccessTools.FieldRefAccess<TurretTop, Building_Turret>("parentTurret");

        public static bool Prefix(TurretTop __instance) =>
            (ParentTurret(__instance) as ThingWithComps)?.GetComp<CompLongRangeFire>()?.HoldsAim != true;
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
