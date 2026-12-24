using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Helodrace.ModernWar
{
    public sealed class ModularFlashlightTargetOverride
    {
        public List<PawnKindDef> pawnKinds;
        public HediffDef hediff;
        public float intensity = 1f;
        public float severityPerSecond;
        public bool requireExisting;

        public bool Matches(Pawn pawn)
        {
            return !pawnKinds.NullOrEmpty()
                && pawn?.kindDef != null
                && pawnKinds.Contains(pawn.kindDef);
        }
    }

    /// <summary>
    /// Legion-style weapon light data; the owning part gives the emitter position.
    /// Texture paths are optional; the renderer supplies procedural soft gradients when
    /// no texture is assigned.
    /// </summary>
    public sealed class ModularWeaponFlashlightProperties
    {
        public Color color = new Color(1f, 0.95f, 0.75f, 0.16f);
        public string coneTexPath;
        public float nearWidth = 0.15f;
        public float farWidth = 1.1f;
        public float lengthOvershoot;
        public string circleTexPath;
        public float circleRadius = 0.55f;
        public bool drawCircle = true;
        public float closeRange = 3.5f;
        public float closeRangeMinScale = 0.2f;
        public float maxRange = 24f;
        public HediffDef hediff;
        public float intensity = 1f;
        public List<ModularFlashlightTargetOverride> targetOverrides;
        public bool affectsMechanoids;
        public bool affectsAnimals = true;
    }

    /// <summary>
    /// A laser beam; the owning part gives the emitter position.
    /// </summary>
    public sealed class ModularWeaponLaserProperties
    {
        public Color color = new Color(1f, 0.12f, 0.12f, 0.8f);
        public float beamWidth = 0.018f;
        public float dotSize = 0.12f;
        public bool drawDot = true;
        public float maxLength = 80f;
    }

    public enum ModularSightKind
    {
        IronFront,
        IronRear,
        Holographic,
        Reflex,
        Scope,
        Magnifier,
        LowPowerVariableOptic,
        FireControl
    }
}
