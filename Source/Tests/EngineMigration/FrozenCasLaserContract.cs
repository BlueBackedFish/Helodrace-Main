// Frozen laser-operator contract for FrozenCasFlight/FrozenCasVisuals: before laser spots, the SCR-300 caller had to
// hold the designator and see the aim cell. Main now resolves laser guidance from LaserDesignation spots.
using Verse;

namespace Helodrace.Tests.Frozen
{
    internal static class FrozenLaserContract
    {
        public const int LaserBlinkIntervalTicks = 30;

        public static bool TryGetLaserDesignatorOperator(Pawn caller, Map map, IntVec3 target, out Pawn designatorPawn,
            out HelodCasLaserDesignatorExtension designator)
        {
            designatorPawn = null;
            designator = null;
            if (map == null || !target.InBounds(map) || target.Fogged(map) || caller == null)
            {
                return false;
            }
            if (caller.Spawned && caller.Map == map && !caller.Dead && !caller.Downed
                && LaserDesignation.TryGetBestLaserDesignatorThing(caller, out _, out HelodCasLaserDesignatorExtension best)
                && SCR300RadioUtility.HasLineOfSight(caller, map, target))
            {
                designatorPawn = caller;
                designator = best;
            }
            return designatorPawn != null;
        }
    }
}
