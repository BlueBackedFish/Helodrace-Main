using Verse;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>
    /// Connects graph-assembled rifles (AN/PEQ-15 aiming lasers, M600 weapon lights, etc.) to the
    /// shared tactical laser/flashlight beam renderer and target dazzle tick. Emitter positions
    /// follow each part's canvas coordinates plus its resolved discrete rail shift (<see cref="GraphPartNode.shift"/>).
    /// </summary>
    public static class GraphWeaponTacticalLights
    {
        public static bool HasLaser(CompGraphModularWeapon comp)
        {
            if (comp?.Frame == null) return false;
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.laser != null) return true;
            return false;
        }

        public static bool HasFlashlight(CompGraphModularWeapon comp)
        {
            if (comp?.Frame == null) return false;
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.flashlight != null) return true;
            return false;
        }

        /// <summary>Projects lasers and weapon lights from every installed tactical part on <paramref name="comp"/>.</summary>
        public static void Draw(
            CompGraphModularWeapon comp,
            Vector3 drawLoc,
            float bodyAngle,
            bool flipped,
            Vector3 target,
            bool hasStanceTarget,
            bool recoilActive,
            Vector3 weaponDirection)
        {
            if (comp?.Frame == null) return;
            var pose = new GraphAimPose { origin = drawLoc, bodyAngle = bodyAngle, flipped = flipped };
            float altitude = AltitudeLayer.MoteOverhead.AltitudeFor();

            foreach (GraphPartNode node in comp.Assembly.Supported)
            {
                if (node.def.laser != null)
                {
                    Vector3 origin = EmitterWorld(comp, node, node.def.laserEmitter, pose, altitude);
                    if (!hasStanceTarget)
                        ModularWeaponLaserRenderer.DrawAimDirectionBeam(node.def.laser, origin, target);
                    else
                        ModularWeaponLaserRenderer.DrawBeam(node.def.laser, origin, target, recoilActive, weaponDirection);
                }
                if (hasStanceTarget && node.def.flashlight != null)
                {
                    Vector3 origin = EmitterWorld(comp, node, node.def.flashlightEmitter, pose, altitude);
                    ModularWeaponFlashlightRenderer.DrawBeam(node.def.flashlight, origin, target, recoilActive, weaponDirection);
                }
            }
        }

        /// <summary>Applies weapon-light dazzle hediffs to an aimed target pawn.</summary>
        public static void TickDazzle(Pawn pawn, CompGraphModularWeapon comp, Pawn victim)
        {
            if (comp?.Frame == null || pawn == null || victim == null) return;
            foreach (GraphPartNode node in comp.Assembly.Supported)
                if (node.def.flashlight != null)
                    Patch_EquipmentTrackerTick_ModularFlashlight.ApplyLight(node.def.flashlight, pawn, victim);
        }

        private static Vector3 EmitterWorld(
            CompGraphModularWeapon comp,
            GraphPartNode node,
            GraphPoint emitter,
            GraphAimPose pose,
            float altitude)
        {
            Vector2 canvas = (emitter != null ? emitter.Value : node.Center) + node.shift;
            Vector3 world = GraphWeaponWorldRenderer.CanvasToWorld(comp, canvas, pose);
            world.Y = altitude;
            return world;
        }
    }
}
