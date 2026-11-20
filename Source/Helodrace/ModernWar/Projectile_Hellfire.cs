using Helodrace.Ballistics;
using Verse;

namespace Helodrace
{
    /// <summary>How an AGM-114 finds its target.</summary>
    public sealed class HellfireExtension : DefModExtension
    {
        /// <summary>
        /// True (AGM-114K): semi-active laser homing on the spot the firing aircraft lases; guidance ends when that
        /// aircraft is gone. False (AGM-114L): its own millimetre-wave radar, fire and forget.
        /// </summary>
        public bool semiActiveLaser;
    }

    /// <summary>AGM-114 Hellfire: the guided missile airframe with laser or radar homing (HellfireExtension).</summary>
    public class Projectile_Hellfire : Projectile_GuidedMissile
    {
        protected override void BeforeGuidance()
        {
            base.BeforeGuidance();
            if (!GuidanceActive || def.GetModExtension<HellfireExtension>()?.semiActiveLaser != true)
            {
                return;
            }

            Thing designator = Launcher;
            if (designator == null || designator.Destroyed || !designator.Spawned || designator.Map != Map)
            {
                LoseGuidance();
            }
        }
    }
}
