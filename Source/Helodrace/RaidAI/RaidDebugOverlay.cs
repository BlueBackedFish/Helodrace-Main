using System.Collections.Generic;
using Helodrace.Tactics;
using Verse;
using Color = Waylith.Math.Color;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// Debug view of the doctrine raid AI, under the mod setting or the shared developer View
    /// toggle "Raid tactical plan nodes": each force's control measures (objective red,
    /// support-by-fire yellow, assault position cyan, rally point green, the lifted fire line
    /// magenta), observed contacts (red crosses), every member's order line coloured by order,
    /// the recon radius of a flying squad drone, the fatal funnels, and decision labels over
    /// squads and members. Nothing runs while both are off.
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

        private static readonly Color BannerColor = new Color(1f, 1f, 1f, 1f);
        private static readonly Color WithdrawBannerColor = new Color(1f, 0.45f, 0.9f, 1f);
        private static readonly Color PawnLabelColor = new Color(0.85f, 0.95f, 1f, 1f);
        public const float SuppressionLabelLevel = 0.3f;
        private const float LabelRowHeight = 14f, PawnLabelWorldOffset = 0.75f;

        public MapComponent_RaidDebugOverlay(Map map) : base(map) { }

        /// <summary>The mod setting, or developer mode with the shared View toggle "Raid tactical plan nodes".</summary>
        public static bool Enabled => RaidSettings.RaidDebugOverlay || Prefs.DevMode && TacticalPlanOverlaySettings.drawTacticalPlanNodes;

        public override void MapComponentUpdate()
        {
            if (!Enabled || Find.CurrentMap != map) return;
            Draw();
        }

        // The GUI event and label calls are the game's MapComponentOnGUI/GenMapUI contract; positions are native.
        public override void MapComponentOnGUI()
        {
            if (!Enabled || Find.CurrentMap != map || UnityEngine.Event.current.type != UnityEngine.EventType.Repaint) return;
            DrawLabels();
        }

        /// <summary>
        /// One label pass: a two-line banner over every squad (force, mission, course of action,
        /// contacts, pressure and will; the unit's state and latest decision) and, zoomed in, a
        /// compact order/job/suppression line over each member. Developer text, not translated.
        /// Returns the number of labels drawn.
        /// </summary>
        public int DrawLabels()
        {
            GameComponent_RaidForces registry = GameComponent_RaidForces.Instance;
            if (registry == null) return 0;
            int drawn = 0;
            bool pawnLabels = Find.CameraDriver.CurrentZoom <= CameraZoomRange.Middle;
            IReadOnlyList<RaidForce> forces = registry.Forces;
            for (int f = 0; f < forces.Count; f++)
            {
                RaidForce force = forces[f];
                List<RaidUnit> units = force.Units;
                for (int u = 0; u < units.Count; u++)
                {
                    RaidUnit unit = units[u];
                    if ((unit.def.echelon != Echelon.Team || unit.parent == null) && DrawBanner(force, unit)) drawn++;
                    if (!pawnLabels) continue;
                    List<RaidMember> members = unit.members;
                    for (int m = 0; m < members.Count; m++)
                        if (OnMap(members[m])) { DrawPawnLabel(members[m]); drawn++; }
                }
            }
            return drawn;
        }

        private bool OnMap(RaidMember m) => m.pawn != null && m.pawn.Spawned && !m.pawn.Dead && m.pawn.Map == map;

        private bool DrawBanner(RaidForce force, RaidUnit unit)
        {
            long sx = 0, sz = 0;
            int n = 0, contacts = unit.Situation.contacts.Count;
            foreach (RaidMember m in unit.AllMembers)
            {
                if (!OnMap(m)) continue;
                sx += m.pawn.Position.x; sz += m.pawn.Position.z; n++;
            }
            if (n == 0) return false;
            for (int c = 0; c < unit.children.Count; c++) contacts += unit.children[c].Situation.contacts.Count;
            OperationPlan plan = force.Plan;
            string doctrine = RaidPlatoonBrain.IsMarine(force) ? "Marine" : "1945";
            string line1 = plan.withdrawing
                ? $"#{force.id} {doctrine} WITHDRAW C:{contacts} P:{plan.lastPressure:0.00}/W:{plan.lastWill:0.00}"
                : $"#{force.id} {doctrine} {plan.mission} [{plan.currentCoa}] C:{contacts} P:{plan.lastPressure:0.00}/W:{plan.lastWill:0.00}";
            if (!force.lastPlatoonDecision.NullOrEmpty()) line1 += " | " + force.lastPlatoonDecision;
            string line2 = $"Unit:{unit.def.label} {unit.number} ({unit.state}) | {(unit.lastDecision.NullOrEmpty() ? "-" : unit.lastDecision)}";
            if (unit.HasActiveStackUp) line2 += $" | Stack:{unit.StackUp.stage}";
            var centroid = new IntVec3((int)(sx / n), 0, (int)(sz / n));
            System.Numerics.Vector2 position = GenMapUI.LabelDrawPosFor(centroid).ToNative();
            position.Y -= LabelRowHeight * 3f;
            Color color = plan.withdrawing ? WithdrawBannerColor : BannerColor;
            GenMapUI.DrawThingLabel(position.ToGame(), line1, color.ToGame());
            position.Y += LabelRowHeight;
            GenMapUI.DrawThingLabel(position.ToGame(), line2, color.ToGame());
            return true;
        }

        private static void DrawPawnLabel(RaidMember member)
        {
            Pawn pawn = member.pawn;
            float suppression = SuppressionService.Level(pawn);
            string label = $"{member.order}{(member.funnelHold ? "F" : "")} | {pawn.CurJobDef?.defName ?? "-"}"
                + (suppression >= SuppressionLabelLevel ? $" S:{(int)(suppression * 100f)}%" : "");
            System.Numerics.Vector2 position = GenMapUI.LabelDrawPosFor(pawn, PawnLabelWorldOffset).ToNative();
            GenMapUI.DrawThingLabel(position.ToGame(), label, PawnLabelColor.ToGame());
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
                if (unit.HasActiveStackUp) DrawStackUp(unit.StackUp, altitude);
            }
        }

        public const float StackSlotRadius = 0.45f;

        // Stack slots as small cyan circles, the breach as an orange cross.
        private void DrawStackUp(StackUpState stack, float altitude)
        {
            List<IntVec3> slots = stack.slots;
            for (int s = 0; s < slots.Count; s++)
                if (slots[s].InBounds(map))
                    GenDraw.DrawCircleOutline(new Vector3(slots[s].x + .5f, altitude, slots[s].z + .5f).ToGame(), StackSlotRadius, SimpleColor.Cyan);
            if (stack.breachCell.IsValid && stack.breachCell.InBounds(map)) Cross(stack.breachCell, altitude, SimpleColor.Orange);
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
        private static void Cross(IntVec3 cell, float altitude, SimpleColor color = SimpleColor.Red)
        {
            var center = new Vector3(cell.x + .5f, altitude, cell.z + .5f);
            GenDraw.DrawLineBetween((center + new Vector3(-.4f, 0, -.4f)).ToGame(), (center + new Vector3(.4f, 0, .4f)).ToGame(), color, .08f);
            GenDraw.DrawLineBetween((center + new Vector3(-.4f, 0, .4f)).ToGame(), (center + new Vector3(.4f, 0, -.4f)).ToGame(), color, .08f);
        }
    }
}
