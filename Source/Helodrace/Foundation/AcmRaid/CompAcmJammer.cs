using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.Foundation
{
    public sealed class CompProperties_AcmJammer : CompProperties
    {
        /// <summary>Cells around the device that cannot be seen on the screen.</summary>
        public float radius = 7f;
        /// <summary>Ticks until the batteries are spent. 0 or less: they last.</summary>
        public int activeTicks;
        /// <summary>Ticks to spread to the full radius after set-up, and to shrink again at the end.</summary>
        public int spreadTicks = 300;

        public CompProperties_AcmJammer()
        {
            compClass = typeof(CompAcmJammer);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef)) yield return error;
            if (parentDef.category != ThingCategory.Building) yield return "CompProperties_AcmJammer only works on a building";
        }
    }

    /// <summary>
    /// A device that starts when it is put on the ground and hides everything around it on the screen, like a smoke pot.
    /// It runs until its batteries are spent or it is removed. The screen part is run by <see cref="MapComponent_AcmRaid"/>.
    /// </summary>
    public sealed class CompAcmJammer : ThingComp
    {
        private int startTick;
        /// <summary>Handle of the circle on screen; not saved.</summary>
        internal int Jam;

        public CompProperties_AcmJammer Props => (CompProperties_AcmJammer)props;

        private int Elapsed => GenTicks.TicksGame - startTick;

        public bool Running => parent.Spawned && (Props.activeTicks <= 0 || Elapsed < Props.activeTicks);

        public float CurrentRadius
        {
            get
            {
                if (!Running) return 0f;
                float spread = Math.Max(Props.spreadTicks, 1);
                float share = Math.Min(Elapsed / spread, 1f);
                if (Props.activeTicks > 0) share = Math.Min(share, (Props.activeTicks - Elapsed) / spread);
                return Props.radius * share;
            }
        }

        public static Thing CarriedBy(Pawn pawn)
        {
            ThingOwner<Thing> carried = pawn.inventory?.innerContainer;
            for (int i = 0; carried != null && i < carried.Count; i++)
                if (carried[i].TryGetComp<CompAcmJammer>() != null) return carried[i];
            return null;
        }

        public static bool CanStandOn(ThingDef def, IntVec3 cell, Map map)
            => cell.InBounds(map) && cell.Standable(map) && cell.GetEdifice(map) == null && cell.GetFirstItem(map) == null
                && cell.SupportsStructureType(map, def.terrainAffordanceNeeded);

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!respawningAfterLoad)
            {
                startTick = GenTicks.TicksGame;
                FleckMaker.ThrowMicroSparks(parent.DrawPos, parent.Map);
                FleckMaker.ThrowDustPuff(parent.Position, parent.Map, 1.2f);
            }
            parent.Map.GetComponent<MapComponent_AcmRaid>().Jammers.Add(this);
        }

        public override void PostDeSpawn(Map map, DestroyMode mode = DestroyMode.Vanish)
        {
            base.PostDeSpawn(map, mode);
            map.GetComponent<MapComponent_AcmRaid>().Jammers.Remove(this);
            AcmScreen.StopJam(Jam);
            Jam = 0;
        }

        public override string CompInspectStringExtra()
        {
            if (!Running) return "HD_AcmJammer_Spent".Translate();
            return Props.activeTicks <= 0 ? "HD_AcmJammer_Running".Translate()
                : "HD_AcmJammer_RunningFor".Translate((Props.activeTicks - Elapsed).ToStringTicksToPeriod());
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref startTick, "acmJammerStart");
        }
    }
}
