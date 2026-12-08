using System.Collections.Generic;
using Helodrace.Tactics;
using Verse;
using Color = Waylith.Math.Color;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// Developer view of the doctrine raid AI, under the shared View toggle "Raid tactical plan
    /// nodes": each force's control measures (objective red, support-by-fire yellow, assault
    /// position cyan, rally point green, the lifted fire line magenta), observed contacts (red
    /// crosses), every member's order line coloured by order, the recon radius of a flying
    /// squad drone and the fatal funnels. Nothing runs while the toggle is off.
    /// </summary>
    [DoctrineRaidAI]
    public sealed class MapComponent_RaidDebugOverlay : MapComponent
    {
        public const float MeasureRadius = 3f;
        private static readonly Color ObjectiveColor = new Color(1f, 0.15f, 0.15f, 1f);
        private static readonly Color SbfColor = new Color(1f, 0.92f, 0.1f, 1f);
        private static readonly Color AssaultColor = new Color(0.1f, 0.95f, 1f, 1f);
        private static readonly Color RallyColor = new Color(0.2f, 1f, 0.3f, 1f);
        private static readonly Color FunnelColor = new Color(1f, 0.45f, 0.1f, 0.55f);
        private static readonly Color DroneColor = new Color(0.55f, 0.8f, 1f, 0.6f);
        private static readonly Color RflColor = new Color(1f, 0.2f, 0.9f, 1f);
        // Contacts several units share are drawn once per frame. Main thread only.
        private readonly HashSet<IntVec3> drawnContacts = new HashSet<IntVec3>();

        public MapComponent_RaidDebugOverlay(Map map) : base(map) { }

        public static bool Enabled => Prefs.DevMode && TacticalPlanOverlaySettings.drawTacticalPlanNodes;

        public override void MapComponentUpdate()
        {
            if (!Enabled || Find.CurrentMap != map) return;
            Draw();
        }

        /// <summary>One draw pass over every live force on this map.</summary>
        public void Draw()
        {
            GameComponent_RaidForces registry = GameComponent_RaidForces.Instance;
            if (registry != null)
            {
                IReadOnlyList<RaidForce> forces = registry.Forces;
                for (int i = 0; i < forces.Count; i++)
                    if (OnThisMap(forces[i])) DrawForce(forces[i]);
            }
            MapComponent_RaidDanger danger = MapComponent_RaidDanger.For(map);
            if (danger == null) return;
            IReadOnlyList<FatalFunnel> funnels = danger.Funnels;
            for (int i = 0; i < funnels.Count; i++)
                if (funnels[i].cells.Count > 0) GenDraw.DrawFieldEdges(funnels[i].cells, FunnelColor.ToGame());
        }

        private bool OnThisMap(RaidForce force)
        {
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                List<RaidMember> members = units[u].members;
                for (int m = 0; m < members.Count; m++)
                    if (members[m].pawn != null && members[m].pawn.Spawned && members[m].pawn.Map == map) return true;
            }
            return false;
        }

        private void DrawForce(RaidForce force)
        {
            OperationPlan plan = force.Plan;
            Ring(plan.objectiveCell, MeasureRadius, ObjectiveColor);
            Ring(plan.sbfCell, MeasureRadius, SbfColor);
            Ring(plan.assaultPos, MeasureRadius, AssaultColor);
            Ring(plan.rallyPoint, MeasureRadius, RallyColor);
            if (plan.rflActive) Ring(plan.objectiveCell, RaidFireControl.LiftDistanceComms, RflColor);

            float altitude = AltitudeLayer.MetaOverlays.AltitudeFor();
            drawnContacts.Clear();
            List<RaidUnit> units = force.Units;
            for (int u = 0; u < units.Count; u++)
            {
                RaidUnit unit = units[u];
                List<ContactTrack> contacts = unit.Situation.contacts;
                for (int c = 0; c < contacts.Count; c++)
                {
                    IntVec3 cell = contacts[c].estimatedCell;
                    if (cell.IsValid && cell.InBounds(map) && drawnContacts.Add(cell)) Cross(cell, altitude);
                }
                List<RaidMember> members = unit.members;
                for (int m = 0; m < members.Count; m++)
                {
                    RaidMember member = members[m];
                    if (member.order == RaidOrder.None || !member.orderFocus.IsValid || member.pawn == null || !member.pawn.Spawned || member.pawn.Map != map) continue;
                    var focus = new Vector3(member.orderFocus.x + .5f, altitude, member.orderFocus.z + .5f);
                    GenDraw.DrawLineBetween(member.pawn.DrawPos, focus.ToGame(), OrderColor(member.order), .05f);
                }
                FpvDrone drone = unit.drones?.activeDrone;
                if (drone != null && drone.Spawned && drone.Map == map) Ring(drone.Position, RaidDrones.DroneReconRadius, DroneColor);
            }
        }

        public static SimpleColor OrderColor(RaidOrder order)
        {
            switch (order)
            {
                case RaidOrder.Hold: return SimpleColor.Green;
                case RaidOrder.Support: return SimpleColor.Yellow;
                case RaidOrder.Move: return SimpleColor.Cyan;
                case RaidOrder.Advance: return SimpleColor.Orange;
                case RaidOrder.Withdraw: return SimpleColor.Magenta;
                default: return SimpleColor.White;
            }
        }

        private void Ring(IntVec3 cell, float radius, Color color)
        {
            if (cell.IsValid && cell.InBounds(map)) GenDraw.DrawRadiusRing(cell, radius, color.ToGame());
        }

        // Two short strokes rather than a many-segment circle per contact.
        private static void Cross(IntVec3 cell, float altitude)
        {
            var center = new Vector3(cell.x + .5f, altitude, cell.z + .5f);
            GenDraw.DrawLineBetween((center + new Vector3(-.4f, 0, -.4f)).ToGame(), (center + new Vector3(.4f, 0, .4f)).ToGame(), SimpleColor.Red, .08f);
            GenDraw.DrawLineBetween((center + new Vector3(-.4f, 0, .4f)).ToGame(), (center + new Vector3(.4f, 0, -.4f)).ToGame(), SimpleColor.Red, .08f);
        }
    }
}
