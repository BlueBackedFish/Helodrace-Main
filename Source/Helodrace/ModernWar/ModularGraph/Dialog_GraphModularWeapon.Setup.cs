using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Verse;
using Color = Waylith.Math.Color;
using Rect = Waylith.Math.Rect;
using Vector2 = System.Numerics.Vector2;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>The setup lines of the stats panel: the rifle's role, its sharpshooter fire mode and the support-hand hold.</summary>
    public sealed partial class Dialog_GraphModularWeapon
    {
        private static readonly Color HandMarker = new Color(0.55f, 0.95f, 0.6f);
        private static readonly Color BipodHandMarker = new Color(1f, 0.82f, 0.35f);

        private GraphGripResult previewGrip;
        private GraphWeaponRoleDef previewRole;
        private bool handMarkerHovered;

        /// <summary>Draws the support-hand marker on the rifle (toggled by clicking the hold line).</summary>
        public bool ShowSupportHand { get; set; }

        /// <summary>The hold and role the hovered tile would leave the rifle with, or null.</summary>
        public GraphGripResult PreviewGrip => previewGrip;
        public GraphWeaponRoleDef PreviewRole => previewRole;

        /// <summary>The role a rifle would take with <paramref name="scores"/>: the current pick if still offered, else the top.</summary>
        private GraphWeaponRoleDef RoleAfter(GraphRoleResult scores)
            => comp.RoleChoice != null && scores.candidates.Contains(comp.RoleChoice) ? comp.RoleChoice : scores.role;

        private void UpdatePreviewSetup(GraphWeaponAssembly assembly)
        {
            if (assembly == null)
            {
                previewGrip = null;
                previewRole = null;
                return;
            }
            previewGrip = GraphWeaponSetup.EvaluateGrip(assembly);
            previewRole = RoleAfter(GraphWeaponSetup.EvaluateRole(assembly, previewGrip));
        }

        private void DrawSetup(ref float y, float w)
        {
            Heading(ref y, w, "HDG_Setup_Heading".Translate());
            GraphGripResult grip = comp.Grip;
            GraphRoleResult scores = comp.RoleScores;
            GraphWeaponRoleDef role = comp.Role;

            // Role, with a picker when several roles score close together.
            bool choose = scores.candidates.Count > 1;
            const float pickWidth = 90f;
            Rect roleRow = new Rect(0f, y, w, StatRowHeight);
            string roleText = "HDG_Setup_Role".Translate(role?.LabelCap ?? "-").ToString()
                + (comp.RoleChoice != null ? " " + "HDG_Setup_RoleChosen".Translate().ToString() : "");
            Widgets.Label(new Rect(0f, y, w - (choose ? pickWidth + 4f : 0f), StatRowHeight).ToGame(),
                roleText + ChangeArrow(role, previewRole));
            if (choose && Widgets.ButtonText(new Rect(w - pickWidth, y, pickWidth, StatRowHeight - 2f).ToGame(),
                    "HDG_Setup_ChooseRole".Translate(scores.candidates.Count)))
                OpenRoleMenu();
            TooltipHandler.TipRegion(roleRow.ToGame(), RoleTooltip(scores, role));
            y += StatRowHeight;

            if (role?.fireMode != null)
            {
                Rect modeRow = new Rect(0f, y, w, StatRowHeight);
                Line(ref y, w, "HDG_Setup_FireMode".Translate(role.fireMode.LabelCap));
                TooltipHandler.TipRegion(modeRow.ToGame(), comp.ModeDescription);
            }

            // The hold; clicking it pins the hand marker on the rifle.
            Rect gripRow = new Rect(0f, y, w, StatRowHeight);
            var flags = new List<string>();
            if (grip.thumbSwitch != null) flags.Add("HDG_Setup_ThumbSwitch".Translate(grip.thumbSwitch.label));
            if (grip.bareRail) flags.Add("HDG_Setup_BareRail".Translate());
            string gripText = "HDG_Setup_Grip".Translate(grip.style?.LabelCap ?? "-").ToString()
                + (flags.Count > 0 ? " (" + string.Join(", ", flags) + ")" : "");
            if (ShowSupportHand) Widgets.DrawBoxSolid(gripRow.ToGame(), new Color(0.2f, 0.3f, 0.22f).ToGame());
            Widgets.Label(gripRow.ToGame(), gripText + ChangeArrow(grip.style, previewGrip?.style));
            handMarkerHovered = Mouse.IsOver(gripRow.ToGame());
            if (handMarkerHovered) Widgets.DrawHighlight(gripRow.ToGame());
            if (Widgets.ButtonInvisible(gripRow.ToGame())) ShowSupportHand = !ShowSupportHand;
            TooltipHandler.TipRegion(gripRow.ToGame(), GripTooltip(grip));
            y += StatRowHeight;
            if (grip.stationaryStyle != null)
                Line(ref y, w, "HDG_Setup_StationaryGrip".Translate(grip.stationaryStyle.LabelCap));
            y += 6f;
        }

        /// <summary>" → new" in the hover colour when the hovered tile changes the value.</summary>
        private static string ChangeArrow(Def current, Def next)
            => next == null || next == current ? "" : "  → " + next.LabelCap.ToString().Colorize(HoverTint.ToGame());

        private string RoleTooltip(GraphRoleResult scores, GraphWeaponRoleDef role)
        {
            var text = new StringBuilder();
            if (role != null) text.AppendLine(role.LabelCap + ": " + role.description);
            if (scores.reasons.Count > 0)
            {
                text.AppendLine();
                text.AppendLine("HDG_Setup_RoleReasons".Translate());
                foreach (KeyValuePair<GraphRoleFactor, float> reason in scores.reasons.Take(3))
                    text.AppendLine("  - " + GraphWeaponSetup.Describe(reason.Key, scores) + " (+" + reason.Value.ToString("0.#") + ")");
            }
            text.AppendLine();
            text.AppendLine("HDG_Setup_RoleScores".Translate());
            foreach (KeyValuePair<GraphWeaponRoleDef, float> score in scores.scores.OrderByDescending(kv => kv.Value))
                text.AppendLine("  " + score.Key.LabelCap + ": " + score.Value.ToString("0.0")
                    + (scores.candidates.Contains(score.Key) && scores.candidates.Count > 1 ? " *" : ""));
            if (scores.candidates.Count > 1) text.AppendLine("HDG_Setup_RoleCandidates".Translate());
            return text.ToString().TrimEnd();
        }

        private static string GripTooltip(GraphGripResult grip)
        {
            var text = new StringBuilder();
            if (grip.style != null) text.AppendLine(grip.style.LabelCap + ": " + grip.style.description);
            if (grip.thumbSwitch != null) text.AppendLine().AppendLine("HDG_Setup_ThumbSwitchDesc".Translate(grip.thumbSwitch.label));
            if (grip.bareRail) text.AppendLine().AppendLine("HDG_Setup_BareRailDesc".Translate());
            if (grip.stationaryStyle != null)
                text.AppendLine().AppendLine(grip.stationaryStyle.LabelCap + ": " + grip.stationaryStyle.description);
            text.AppendLine().Append("HDG_Setup_GripMarkerHint".Translate());
            return text.ToString();
        }

        /// <summary>The candidate roles and "automatic", as the role picker offers them.</summary>
        public List<GraphWeaponRoleDef> RoleMenuChoices()
        {
            var choices = new List<GraphWeaponRoleDef> { null };
            choices.AddRange(comp.RoleScores.candidates);
            return choices;
        }

        /// <summary>Picks a role as the role picker does (null: automatic).</summary>
        public bool ChooseRole(GraphWeaponRoleDef role) => comp.SetRoleChoice(role);

        private void OpenRoleMenu()
        {
            GraphRoleResult scores = comp.RoleScores;
            var options = new List<FloatMenuOption>();
            foreach (GraphWeaponRoleDef role in RoleMenuChoices())
            {
                GraphWeaponRoleDef picked = role;
                string label = role == null
                    ? "HDG_Setup_RoleAuto".Translate(scores.role?.LabelCap ?? "-").ToString()
                    : role.LabelCap + " — " + (role.fireMode?.LabelCap ?? "") + " (" + scores.ScoreOf(role).ToString("0.0") + ")";
                if (role != null && comp.Role == role && (comp.RoleChoice != null || role == scores.role && comp.RoleChoice == null))
                    label += " ✓";
                options.Add(new FloatMenuOption(label, () => ChooseRole(picked)));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        /// <summary>Lines for a catalog tile: how the change would alter the hold and the role.</summary>
        private string SetupChangeText(List<GraphWeaponPartDef> next, IReadOnlyDictionary<string, int> nextSteps)
        {
            if (next == null) return null;
            GraphWeaponAssembly assembly = GraphWeaponAssembly.Solve(next, nextSteps ?? comp.PartSteps);
            GraphGripResult grip = GraphWeaponSetup.EvaluateGrip(assembly);
            GraphWeaponRoleDef role = RoleAfter(GraphWeaponSetup.EvaluateRole(assembly, grip));
            string text = "";
            if (grip.style != comp.Grip.style && grip.style != null && comp.Grip.style != null)
                text += "\n" + "HDG_Setup_GripChange".Translate(comp.Grip.style.label, grip.style.label);
            if (role != comp.Role && role != null && comp.Role != null)
                text += "\n" + "HDG_Setup_RoleChange".Translate(comp.Role.label, role.label);
            return text.Length == 0 ? null : "\n" + text;
        }

        /// <summary>The support hand on the rifle: a ring where it holds, and the bipod hold in its own colour.</summary>
        private void DrawSupportHandOverlay()
        {
            if (exploded || !(ShowSupportHand || handMarkerHovered)) return;
            GraphGripResult grip = comp.Grip;
            if (grip.supportHand.HasValue) DrawHandRing(ToScreen(grip.supportHand.Value), HandMarker);
            if (grip.stationaryHand.HasValue) DrawHandRing(ToScreen(grip.stationaryHand.Value), BipodHandMarker);
        }

        private void DrawHandRing(Vector2 center, Color color)
        {
            float radius = Mathf.Clamp(60f * viewScale, 7f, 26f);
            const int segments = 16;
            Vector2 last = center + new Vector2(radius, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector2 point = center + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                Widgets.DrawLine(last.ToGame(), point.ToGame(), color.ToGame(), 2f);
                last = point;
            }
            Widgets.DrawBoxSolid(new Rect(center.X - 2f, center.Y - 2f, 4f, 4f).ToGame(), color.ToGame());
        }
    }
}
