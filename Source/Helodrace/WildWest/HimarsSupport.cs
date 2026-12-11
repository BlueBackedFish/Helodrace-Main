using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// A munition the HIMARS launchers of a forward base can fire (Docs/Cluster_Munitions_and_White_Phosphorus.md,
    /// "HIMARS 지원"). One launcher carries one pod: <see cref="roundsPerPod"/> rockets, or one ATACMS missile.
    /// </summary>
    public class HimarsMunitionDef : Def
    {
        public HelodForwardBaseService service = HelodForwardBaseService.HimarsSupport;
        public ThingDef projectile;
        public int roundsPerPod = 6;
        /// <summary>Price of one round, Sthaler, billed on a reimbursed contract.</summary>
        public float costPerRound = 100f;
        /// <summary>Aim points of a salvo spread over a disc of radius <c>patternSpacing * sqrt(rounds - 1)</c>, cells.</summary>
        public float patternSpacing = 3f;
        /// <summary>Miss distance of one round from its aim point, cells.</summary>
        public float scatter = 1.5f;
        /// <summary>Reach of one round around its aim point, for the targeting ring, cells.</summary>
        public float effectRadius = 6f;

        public static IEnumerable<HimarsMunitionDef> For(HelodForwardBaseService service)
            => DefDatabase<HimarsMunitionDef>.AllDefsListForReading.Where(d => d.service == service);

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (projectile?.projectile == null) yield return "HIMARS munition needs a projectile.";
            if (roundsPerPod < 1) yield return "HIMARS munition needs at least one round per pod.";
            if (!HelodForwardBaseServiceUtility.IsHimars(service)) yield return "HIMARS munition needs a HIMARS service.";
        }
    }

    public static class HelodHimarsSupportUtility
    {
        /// <summary>Ticks between the rounds of one launcher (a ripple of six in five seconds).</summary>
        public const int RippleTicks = 60;
        /// <summary>Ticks between launchers starting their ripple.</summary>
        public const int LauncherStaggerTicks = 12;

        /// <summary>Launchers a salvo needs: one per full or part pod (6 rockets -> 1, 11 -> 2).</summary>
        public static int LaunchersFor(int rounds, int roundsPerPod)
            => (Math.Max(1, rounds) + Math.Max(1, roundsPerPod) - 1) / Math.Max(1, roundsPerPod);

        /// <summary>Round counts offered: every count up to twelve, then whole pods of six.</summary>
        public static IEnumerable<int> RoundChoices(int most)
        {
            for (int rounds = 1; rounds <= Math.Min(most, 12); rounds++) yield return rounds;
            for (int rounds = 18; rounds <= most; rounds += 6) yield return rounds;
        }

        public static float PatternRadius(HimarsMunitionDef munition, int rounds)
            => munition.patternSpacing * (float)Math.Sqrt(Math.Max(0, rounds - 1));

        public static string Unavailable(Map map, HelodForwardBase forwardBase, HelodForwardBaseService service)
        {
            if (!HelodMortarSupportUtility.CanUseBase(map, forwardBase, service))
                return "HD_MortarSupport_Unavailable".Translate().ToString();
            int reload = forwardBase.HimarsReloadTicksLeft;
            return reload > 0 ? "HD_Himars_Reloading".Translate(reload.ToStringTicksToPeriod()).ToString() : null;
        }

        public static void BeginTargeting(Map map, HelodForwardBase forwardBase, HelodForwardBaseService service,
            HimarsMunitionDef munition, int rounds, CompTelegraphTable telegraphComp = null, Pawn radioOperator = null)
        {
            if (radioOperator != null && SCR300RadioUtility.IsBlackout(map))
            {
                Messages.Message("HD_SCR300_SolarFlare".Translate(), MessageTypeDefOf.RejectInput);
                return;
            }
            string unavailable = munition == null ? "HD_MortarSupport_Unavailable".Translate().ToString()
                : Unavailable(map, forwardBase, service);
            if (unavailable != null)
            {
                Messages.Message(unavailable, MessageTypeDefOf.RejectInput);
                return;
            }
            Find.WorldTargeter.StopTargeting();
            Find.World.renderer.wantedMode = WorldRenderMode.None;
            Current.Game.CurrentMap = map;
            Find.TickManager.CurTimeSpeed = TimeSpeed.Paused;
            CameraJumper.TryJump(new TargetInfo(map.Center, map));
            float pattern = PatternRadius(munition, rounds);
            float ring = pattern + munition.effectRadius;
            void Draw(LocalTargetInfo target)
            {
                if (!target.Cell.InBounds(map)) return;
                if (pattern > 0f) GenDraw.DrawRadiusRing(target.Cell, Math.Min(pattern, GenRadial.MaxRadialPatternRadius));
                GenDraw.DrawRadiusRing(target.Cell, Math.Min(ring, GenRadial.MaxRadialPatternRadius));
            }
            Find.Targeter.BeginTargeting(new TargetingParameters
                {
                    canTargetLocations = true,
                    validator = t => t.Cell.InBounds(map) && !t.Cell.Fogged(map)
                        && SCR300RadioUtility.HasLineOfSight(radioOperator, map, t.Cell)
                },
                target => TryCall(map, target.Cell, forwardBase, service, munition, rounds, telegraphComp, radioOperator),
                Draw);
            MapComponent_PersistentTargetingOverlay.Set(map, Draw);
        }

        public static bool TryCall(Map map, IntVec3 cell, HelodForwardBase forwardBase, HelodForwardBaseService service,
            HimarsMunitionDef munition, int rounds, CompTelegraphTable telegraphComp = null, Pawn radioOperator = null)
        {
            if (radioOperator != null && SCR300RadioUtility.IsBlackout(map))
            {
                Messages.Message("HD_SCR300_SolarFlare".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }
            if (!SCR300RadioUtility.HasLineOfSight(radioOperator, map, cell))
            {
                Messages.Message("HD_SCR300_TargetNotVisible".Translate(), MessageTypeDefOf.RejectInput);
                return false;
            }
            if (munition?.projectile == null || !cell.InBounds(map)) return false;
            string unavailable = Unavailable(map, forwardBase, service)
                ?? telegraphComp?.TransmissionFailure(forwardBase?.Faction);
            if (unavailable != null)
            {
                Messages.Message(unavailable, MessageTypeDefOf.RejectInput);
                return false;
            }
            int most = HelodForwardBaseServiceUtility.HimarsLaunchers(forwardBase.BaseKind) * munition.roundsPerPod;
            rounds = Math.Clamp(rounds, 1, most);
            if (!forwardBase.TryConsumeAmmunitionSupport(service, munition.costPerRound * rounds, out string reason))
            {
                Messages.Message(reason ?? "HD_MortarSupport_Unavailable".Translate().ToString(), MessageTypeDefOf.RejectInput);
                return false;
            }
            forwardBase.StartHimarsReload();
            map.GetComponent<MapComponent_HelodHimarsSupport>().QueueSalvo(cell, munition, rounds, forwardBase, radioOperator);
            telegraphComp?.TryTransmit();
            Messages.Message("HD_Himars_Called".Translate(rounds, munition.LabelCap,
                LaunchersFor(rounds, munition.roundsPerPod)), MessageTypeDefOf.NeutralEvent);
            return true;
        }
    }

    /// <summary>HIMARS salvos on their way: every launcher ripples its pod, the launchers a few ticks apart.</summary>
    public class MapComponent_HelodHimarsSupport : MapComponent
    {
        private List<HimarsSalvo> salvos = new List<HimarsSalvo>();

        public MapComponent_HelodHimarsSupport(Map map) : base(map) { }

        public IReadOnlyList<HimarsSalvo> Salvos => salvos;

        public void QueueSalvo(IntVec3 center, HimarsMunitionDef munition, int rounds, HelodForwardBase forwardBase,
            Pawn caller, int delayTicks = 120)
        {
            IntVec3 edge = forwardBase != null && forwardBase.Tile.Valid && map.Tile.Valid
                ? MapComponent_HelodMortarSupport.IncomingEdgeCell(Find.WorldGrid.GetTileCenter(map.Tile).ToNative(),
                    Find.WorldGrid.GetTileCenter(forwardBase.Tile).ToNative(), map.Size)
                : CellFinder.RandomEdgeCell(map);
            salvos.Add(new HimarsSalvo(center, munition, rounds, edge, Find.TickManager.TicksGame + delayTicks, caller));
            map.GetComponent<Helodrace.Tactics.MapComponent_TacticalCommands>()?.NotifySupportRequested(caller, center);
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            int now = Find.TickManager.TicksGame;
            for (int i = salvos.Count - 1; i >= 0; i--)
            {
                HimarsSalvo salvo = salvos[i];
                if (salvo.Munition?.projectile == null)
                {
                    salvos.RemoveAt(i);
                    continue;
                }
                salvo.Fire(map, now);
                if (salvo.Finished) salvos.RemoveAt(i);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref salvos, "helodHimarsSalvos", LookMode.Deep);
            if (salvos == null) salvos = new List<HimarsSalvo>();
        }
    }

    public class HimarsSalvo : IExposable
    {
        private IntVec3 center;
        private HimarsMunitionDef munition;
        private int rounds;
        private IntVec3 edgeCell;
        private int startTick;
        private float patternRotation;
        private Pawn caller;
        private List<int> firedByLauncher = new List<int>();

        public HimarsMunitionDef Munition => munition;
        public int Rounds => rounds;
        public int Launchers => HelodHimarsSupportUtility.LaunchersFor(rounds, munition?.roundsPerPod ?? 1);
        public int Fired => firedByLauncher.Sum();
        public bool Finished => Fired >= rounds;

        public HimarsSalvo() { }

        public HimarsSalvo(IntVec3 center, HimarsMunitionDef munition, int rounds, IntVec3 edgeCell, int startTick, Pawn caller)
        {
            this.center = center;
            this.munition = munition;
            this.rounds = rounds;
            this.edgeCell = edgeCell;
            this.startTick = startTick;
            this.caller = caller;
            patternRotation = Rand.Range(0f, 360f);
            for (int i = 0; i < Launchers; i++) firedByLauncher.Add(0);
        }

        /// <summary>Rounds loaded on launcher <paramref name="launcher"/>: full pods first, the rest on the last one.</summary>
        private int RoundsOn(int launcher) => Math.Min(munition.roundsPerPod, rounds - launcher * munition.roundsPerPod);

        public void Fire(Map map, int now)
        {
            for (int launcher = 0; launcher < firedByLauncher.Count; launcher++)
            {
                while (firedByLauncher[launcher] < RoundsOn(launcher)
                    && startTick + launcher * HelodHimarsSupportUtility.LauncherStaggerTicks
                        + firedByLauncher[launcher] * HelodHimarsSupportUtility.RippleTicks <= now)
                {
                    LaunchRound(map, launcher * munition.roundsPerPod + firedByLauncher[launcher]);
                    firedByLauncher[launcher]++;
                }
            }
        }

        private void LaunchRound(Map map, int index)
        {
            float radius = HelodHimarsSupportUtility.PatternRadius(munition, rounds) * (float)Math.Sqrt((index + 0.5f) / rounds);
            float angle = (patternRotation + index * 137.50777f) * (float)(Math.PI / 180.0);
            float x = center.x + (float)Math.Cos(angle) * radius;
            float z = center.z + (float)Math.Sin(angle) * radius;
            System.Numerics.Vector2 miss = Helodrace.Ballistics.ClusterWarheadModel.ScatterPoint(munition.scatter, Rand.Value, Rand.Value);
            IntVec3 impact = new IntVec3(
                Math.Clamp((int)Math.Round(x + miss.X), 0, map.Size.x - 1), 0,
                Math.Clamp((int)Math.Round(z + miss.Y), 0, map.Size.z - 1));
            if (HelodMortarSupportCombatBridge.TryLaunchProjectile(munition.projectile, caller, edgeCell, impact, map)) return;
            var projectile = (Projectile)GenSpawn.Spawn(munition.projectile, edgeCell, map);
            projectile.Launch(caller, edgeCell.ToVector3Shifted(), impact, impact, ProjectileHitFlags.All);
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref center, "center");
            Scribe_Defs.Look(ref munition, "munition");
            Scribe_Values.Look(ref rounds, "rounds");
            Scribe_Values.Look(ref edgeCell, "edgeCell");
            Scribe_Values.Look(ref startTick, "startTick");
            Scribe_Values.Look(ref patternRotation, "patternRotation");
            Scribe_References.Look(ref caller, "caller");
            Scribe_Collections.Look(ref firedByLauncher, "firedByLauncher", LookMode.Value);
            if (firedByLauncher == null) firedByLauncher = new List<int>();
        }
    }
}
