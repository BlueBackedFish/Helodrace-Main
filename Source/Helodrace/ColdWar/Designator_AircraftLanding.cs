using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Marks, one after another, where each aircraft of a Vesenica order lands (Docs/Vesenica_Intranet.md 5): the
    /// aircraft's footprint as a ghost, rotatable, on open unroofed ground clear of buildings and of the spots already
    /// marked. When the last spot is marked the order is placed through <c>onDone</c>; leaving earlier cancels it.
    /// </summary>
    public sealed class Designator_AircraftLanding : Designator_Place
    {
        private readonly List<ThingDef> aircraft;
        private readonly List<VesenicaLanding> chosen = new List<VesenicaLanding>();
        private readonly Action<List<VesenicaLanding>> onDone;
        private bool finished;

        public Designator_AircraftLanding(List<ThingDef> aircraft, Action<List<VesenicaLanding>> onDone)
        {
            this.aircraft = aircraft;
            this.onDone = onDone;
            useMouseIcon = true;
            Refresh();
        }

        private ThingDef Current => aircraft[Math.Min(chosen.Count, aircraft.Count - 1)];

        public override BuildableDef PlacingDef => Current;
        public override ThingStyleDef ThingStyleDefForPreview => null;
        public override ThingDef StuffDef => null;

        private void Refresh()
        {
            defaultLabel = "HD_Shop_LandingSpot".Translate(Current.LabelCap, chosen.Count + 1, aircraft.Count);
            defaultDesc = "HD_Shop_LandingSpotDesc".Translate();
            icon = Current.uiIcon;
        }

        public override AcceptanceReport CanDesignateCell(IntVec3 c)
        {
            Map map = Map;
            if (map == null || !c.InBounds(map))
            {
                return false;
            }

            CellRect rect = GenAdj.OccupiedRect(c, placingRot, Current.Size);
            foreach (IntVec3 cell in rect)
            {
                if (!cell.InBounds(map) || map.fogGrid.IsFogged(cell))
                {
                    return "HD_Shop_LandingBadSpot".Translate();
                }
            }

            if (!SnowGoose.PadFree(map, c, placingRot, Current.Size))
            {
                return "HD_Shop_LandingBadSpot".Translate();
            }

            foreach (VesenicaLanding landing in chosen)
            {
                if (landing.Rect.Overlaps(rect))
                {
                    return "HD_Shop_LandingOverlap".Translate();
                }
            }

            return true;
        }

        public override void DesignateSingleCell(IntVec3 c)
        {
            chosen.Add(new VesenicaLanding { def = Current, cell = c, rotation = placingRot });
            if (chosen.Count < aircraft.Count)
            {
                Refresh();
                return;
            }

            finished = true;
            Find.DesignatorManager.Deselect();
            onDone(new List<VesenicaLanding>(chosen));
        }

        public override void SelectedUpdate()
        {
            base.SelectedUpdate();
            foreach (VesenicaLanding landing in chosen)
            {
                GhostDrawer.DrawGhostThing(landing.cell, landing.rotation, landing.def, null, CanPlaceColor, AltitudeLayer.Blueprint);
            }
        }

        public override void Deselected()
        {
            base.Deselected();
            if (!finished)
            {
                Messages.Message("HD_Shop_LandingCancelled".Translate(), MessageTypeDefOf.RejectInput, false);
            }
        }
    }
}
