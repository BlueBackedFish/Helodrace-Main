using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Helodrace
{
    // Authoring/balance inputs, deliberately independent from projectile render speed.
    public sealed class BulletBallisticsExtension : DefModExtension
    {
        public float projectileMassGrams = 4f;
        public float referenceVelocityMetersPerSecond = 900f;
        public float referenceBarrelInches = 16f;
        public float velocityHalfDistance = 55f;
        // Protection-system inputs (Docs/Ballistic_Protection_System.md). Zero diameter keeps the vanilla armor roll.
        public float diameterMillimeters;
        public Helodrace.Ballistics.PenetratorClass penetratorClass;
        // Vehicle armour (design doc 4.2, phase 5): KineticBullet = small-arms model, KineticHardCore = AP shot
        // (De Marre), KineticLongRod = Lanz-Odermatt with the penetrator material's sourced fit.
        public Helodrace.Ballistics.PenetrationMechanism mechanism = Helodrace.Ballistics.PenetrationMechanism.KineticBullet;
        public float penetratorLengthMillimeters;
        public Helodrace.Ballistics.ArmorMaterialDef penetratorMaterial;

        public bool HasPhysics => diameterMillimeters > 0f;

        public override IEnumerable<string> ConfigErrors()
        {
            if (!(projectileMassGrams > 0f)) yield return "Ballistic projectile mass must be positive.";
            if (!(referenceVelocityMetersPerSecond > 0f)) yield return "Ballistic reference velocity must be positive.";
            if (!(referenceBarrelInches > 0f)) yield return "Ballistic reference barrel must be positive.";
            if (!(velocityHalfDistance > 0f)) yield return "Ballistic velocity half-distance must be positive.";
            if (diameterMillimeters < 0f) yield return "Ballistic penetrator diameter must not be negative.";
            if (mechanism == Helodrace.Ballistics.PenetrationMechanism.KineticLongRod &&
                (penetratorMaterial?.longRodPerforation == null || penetratorLengthMillimeters <= 0f))
                yield return "Long-rod rounds need penetratorLengthMillimeters and a penetratorMaterial with longRodPerforation.";
        }
    }

    public static class BulletBallisticsRules
    {
        public static float RetainedVelocity(float muzzleFactor, float distance, float halfDistance)
            => Math.Max(0f, muzzleFactor) * (float)Math.Pow(0.5,
                Math.Max(0f, distance) / Math.Max(1f, halfDistance));
    }

    public class Projectile_BallisticBullet : Bullet
    {
        protected float TravelDistance => SpatialMath.HorizontalLength(ExactPosition.ToNative() - origin.ToNative());
        protected internal float ImpactVelocityFactor => BulletBallisticsRules.RetainedVelocity(1f, TravelDistance,
            def.GetModExtension<BulletBallisticsExtension>()?.velocityHalfDistance ?? 55f);
    }
}
