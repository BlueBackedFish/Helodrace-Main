using RimWorld;
using System.Collections.Generic;
using System.Numerics;
using Waylith.Math;
using Color = Waylith.Math.Color;
using Verse;

namespace Helodrace
{
    [DefOf]
    public static class HelodGasFleckDefOf
    {
        public static FleckDef HD_WhitePhosphorusSpark;
        public static FleckDef HD_WhitePhosphorusEmber;

        static HelodGasFleckDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(HelodGasFleckDefOf));
        }
    }

    /// <summary>
    /// Sparks and embers shed by burning white phosphorus (<see cref="WhitePhosphorusBurningFragment"/>). The smoke
    /// itself is an ordinary screening gas with no worker.
    /// </summary>
    public static class WhitePhosphorusEmbers
    {
        public static void SpawnDriftingFleck(
            IntVec3 cell,
            Map map,
            FleckDef fleckDef,
            float scale,
            Color emissionColor)
        {
            if (fleckDef == null)
            {
                return;
            }

            Vector3 position = cell.ToVector3Shifted().ToNative();
            position.X += Rand.Range(-0.38f, 0.38f);
            position.Z += Rand.Range(-0.38f, 0.38f);
            float angle = Rand.Range(0f, 360f);
            Vector3 driftDirection = SpatialMath.RotateAroundY(Vector3.UnitZ, angle);
            FleckCreationData data = FleckMaker.GetDataStatic(position.ToGame(), map, fleckDef, scale);
            data.instanceColor = emissionColor.ToGame();
            data.rotation = Rand.Range(0f, 360f);
            data.rotationRate = Rand.Range(-14f, 14f);
            data.velocity = (driftDirection * Rand.Range(0.025f, 0.065f)).ToGame();
            data.velocitySpeed = Rand.Range(0.45f, 0.85f);
            data.orbitSpeed = Rand.Range(0.025f, 0.065f);
            data.airTimeLeft = Rand.Range(0f, Mathf.PI * 2f);
            map.flecks.CreateFleck(data);
        }
    }

    public struct FleckWhitePhosphorusParticle : IFleck
    {
        private FleckStatic baseData;
        private Vector3 origin;
        private Vector3 driftVelocity;
        private Vector3 swayDirection;
        private float swayFrequency;
        private float swayAmplitude;
        private float swayPhase;
        private float age;

        public void Setup(FleckCreationData creationData)
        {
            baseData.Setup(creationData);
            origin = baseData.position.worldPosition.ToNative();
            driftVelocity = creationData.velocity?.ToNative() ?? Vector3.Zero;
            driftVelocity.Y = 0f;
            Vector3 direction = driftVelocity.LengthSquared() > 0.0001f
                ? driftVelocity.normalized
                : Vector3.UnitZ;
            swayDirection = new Vector3(-direction.Z, 0f, direction.X);
            swayFrequency = Mathf.Max(0.1f, creationData.velocitySpeed);
            swayAmplitude = Mathf.Max(0f, creationData.orbitSpeed);
            swayPhase = creationData.airTimeLeft ?? 0f;
            age = 0f;
            // The streak (HD_Spark_Short) points the way the particle moves (SparkHeading); a dot ember keeps its spin.
            if (Directional) baseData.exactRotation = SparkHeading.Of(Velocity(0f), baseData.exactRotation);
        }

        private bool Directional => baseData.def?.graphicData?.texPath?.StartsWith("Effects/Spark/") == true;

        /// <summary>On-screen velocity at <paramref name="at"/> seconds: the drift plus the sway.</summary>
        private Vector3 Velocity(float at)
            => driftVelocity + swayDirection * (Mathf.Cos(swayPhase + at * swayFrequency * Mathf.PI * 2f)
                * swayAmplitude * swayFrequency * Mathf.PI * 2f);

        public bool TimeInterval(float deltaTime, Map map)
        {
            age += deltaTime;
            float sway = Mathf.Sin(swayPhase + age * swayFrequency * Mathf.PI * 2f)
                * swayAmplitude;
            baseData.position.worldPosition = (origin + driftVelocity * age + swayDirection * sway).ToGame();
            bool alive = baseData.TimeInterval(deltaTime, map);
            if (Directional) baseData.exactRotation = SparkHeading.Of(Velocity(age), baseData.exactRotation);
            return alive;
        }

        public void Draw(DrawBatch drawBatch)
        {
            baseData.Draw(drawBatch);
        }

        public UnityEngine.Vector3 GetPosition()
        {
            return baseData.GetPosition();
        }
    }

    public sealed class FleckSystemWhitePhosphorusParticle
        : FleckSystemBase<FleckWhitePhosphorusParticle>
    {
        public FleckSystemWhitePhosphorusParticle(FleckManager manager)
            : base(manager)
        {
        }
    }
}
