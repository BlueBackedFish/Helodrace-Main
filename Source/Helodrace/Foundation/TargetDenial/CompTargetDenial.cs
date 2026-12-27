using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace.Foundation
{
    public sealed class CompProperties_TargetDenial : CompProperties
    {
        /// <summary>Ticks the device works before it has to recharge. 0 or less: it never has to.</summary>
        public int activeTicks;

        /// <summary>Ticks off between two active periods. 0 or less: the device works without a break.</summary>
        public int rechargeTicks;

        /// <summary>False lets a downed wearer be tended, captured or finished off as usual.</summary>
        public bool worksWhenDowned;

        /// <summary>False limits the device to wearers outside the player's faction.</summary>
        public bool worksForPlayer = true;

        public CompProperties_TargetDenial()
        {
            compClass = typeof(CompTargetDenial);
        }

        public override IEnumerable<string> ConfigErrors(ThingDef parentDef)
        {
            foreach (string error in base.ConfigErrors(parentDef))
            {
                yield return error;
            }
            if (!parentDef.IsApparel)
            {
                yield return "CompProperties_TargetDenial only works on apparel";
            }
        }
    }

    /// <summary>
    /// The worn device. It only knows whether it is running; what that forbids is decided by <see cref="TargetDenial"/>.
    /// </summary>
    public sealed class CompTargetDenial : ThingComp
    {
        private bool switchedOn = true;
        private int cycleStartTick;

        public CompProperties_TargetDenial Props => (CompProperties_TargetDenial)props;

        public Pawn Wearer => (parent as Apparel)?.Wearer;

        public bool Running
        {
            get
            {
                Pawn wearer = Wearer;
                return switchedOn && wearer != null && wearer.Spawned && !wearer.Dead
                    && (Props.worksWhenDowned || !wearer.Downed)
                    && (Props.worksForPlayer || wearer.Faction?.IsPlayer != true)
                    && InActivePeriod;
            }
        }

        private bool InActivePeriod
        {
            get
            {
                if (Props.activeTicks <= 0 || Props.rechargeTicks <= 0)
                {
                    return true;
                }
                int elapsed = Find.TickManager.TicksGame - cycleStartTick;
                return elapsed % (Props.activeTicks + Props.rechargeTicks) < Props.activeTicks;
            }
        }

        public override void Notify_Equipped(Pawn pawn)
        {
            base.Notify_Equipped(pawn);
            // A set the player had switched off must work again for whoever picks it up.
            switchedOn = true;
            cycleStartTick = Find.TickManager.TicksGame;
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra())
            {
                yield return gizmo;
            }
            if (Wearer?.Faction?.IsPlayer != true || !Props.worksForPlayer)
            {
                yield break;
            }
            yield return new Command_Toggle
            {
                defaultLabel = "HD_TargetDenial_Toggle".Translate().ToString(),
                defaultDesc = "HD_TargetDenial_ToggleDesc".Translate().ToString(),
                icon = parent.def.uiIcon ?? BaseContent.BadTex,
                isActive = () => switchedOn,
                toggleAction = () => switchedOn = !switchedOn
            };
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref switchedOn, "targetDenialOn", true);
            Scribe_Values.Look(ref cycleStartTick, "targetDenialCycleStart", 0);
        }
    }
}
