using System;
using System.Collections.Generic;
using System.Numerics;

namespace Helodrace.Ballistics
{
    /// <summary>Core hardness class of a small-arms projectile. Selects per-material coefficients.</summary>
    public enum PenetratorClass
    {
        /// <summary>Lead or copper core (FMJ, OTM, monolithic copper).</summary>
        Soft,
        /// <summary>Mild steel core or steel tip (M855, 12.7 mm ball).</summary>
        MildSteel,
        /// <summary>Hardened steel core (M855A1, M80A1, 12.7 mm API).</summary>
        HardSteel,
        /// <summary>Tungsten or tungsten-carbide core (M995, M993, SLAP).</summary>
        Tungsten
    }

    public enum ArmorMaterialFamily
    {
        Metal,
        Ceramic,
        Fiber
    }

    /// <summary>
    /// Compiled material response for kinetic small-arms impacts. Density is a measured property [physical];
    /// every per-class coefficient is a calibrated game value [game] until a sourced value replaces it.
    /// </summary>
    public sealed class KineticMaterial
    {
        public const int ClassCount = 4;

        public readonly string Id;
        public readonly ArmorMaterialFamily Family;
        public readonly float DensityKgM3;
        private readonly float[] limitCoefficient;
        private readonly float[] erosion;
        private readonly float[] mushroom;
        /// <summary>Relative standard deviation of the ballistic limit (lot and shot scatter).</summary>
        public readonly float Scatter;
        /// <summary>Fraction of the incoming wound converted to blunt trauma when this layer stops the round.</summary>
        public readonly float TraumaTransfer;
        /// <summary>Durability loss per joule absorbed (before the item's own material coefficient).</summary>
        public readonly float WearPerJoule;
        /// <summary>Obliquity (degrees) at which half the rounds glance off a curved or metal face; 0 = never. [game]</summary>
        public readonly float RicochetCriticalDegrees;
        /// <summary>Width (degrees) of the logistic transition around the critical angle. [game]</summary>
        public readonly float RicochetWidthDegrees;
        /// <summary>Share of the tangential velocity kept by a glancing round (friction). [game]</summary>
        public readonly float RicochetTangentialRetention;
        /// <summary>Share of the normal velocity returned by a glancing round (restitution). [game]</summary>
        public readonly float RicochetNormalRestitution;

        public KineticMaterial(string id, ArmorMaterialFamily family, float densityKgM3,
            float[] limitCoefficient, float[] erosion, float[] mushroom,
            float scatter, float traumaTransfer, float wearPerJoule,
            float ricochetCriticalDegrees = 0f, float ricochetWidthDegrees = 4f,
            float ricochetTangentialRetention = 0.8f, float ricochetNormalRestitution = 0.1f)
        {
            RicochetCriticalDegrees = ricochetCriticalDegrees;
            RicochetWidthDegrees = ricochetWidthDegrees;
            RicochetTangentialRetention = ricochetTangentialRetention;
            RicochetNormalRestitution = ricochetNormalRestitution;
            Id = id ?? string.Empty;
            Family = family;
            DensityKgM3 = densityKgM3;
            this.limitCoefficient = Copy(limitCoefficient, 0f);
            this.erosion = Copy(erosion, 0f);
            this.mushroom = Copy(mushroom, 1f);
            Scatter = scatter;
            TraumaTransfer = traumaTransfer;
            WearPerJoule = wearPerJoule;
        }

        public float LimitCoefficient(PenetratorClass penetrator) => limitCoefficient[(int)penetrator];
        public float Erosion(PenetratorClass penetrator) => erosion[(int)penetrator];
        public float Mushroom(PenetratorClass penetrator) => mushroom[(int)penetrator];

        public IEnumerable<string> Validate()
        {
            if (!(DensityKgM3 > 0f)) yield return Id + ": density must be positive";
            for (int i = 0; i < ClassCount; i++)
            {
                if (!(limitCoefficient[i] > 0f)) yield return Id + ": ballistic limit coefficient must be positive";
                if (!(erosion[i] >= 0f && erosion[i] < 1f)) yield return Id + ": erosion must be in [0, 1)";
                if (!(mushroom[i] >= 1f)) yield return Id + ": mushroom factor must be at least 1";
            }
            if (!(Scatter >= 0f && Scatter < 0.4f)) yield return Id + ": scatter must be in [0, 0.4)";
            if (!(TraumaTransfer >= 0f && TraumaTransfer <= 1f)) yield return Id + ": trauma transfer must be in [0, 1]";
            if (!(WearPerJoule >= 0f)) yield return Id + ": wear per joule must not be negative";
            if (!(RicochetCriticalDegrees >= 0f && RicochetCriticalDegrees < 90f)) yield return Id + ": ricochet critical angle must be in [0, 90)";
            if (RicochetCriticalDegrees > 0f && !(RicochetWidthDegrees > 0f)) yield return Id + ": ricochet width must be positive";
            if (!(RicochetTangentialRetention >= 0f && RicochetTangentialRetention <= 1f)) yield return Id + ": tangential retention must be in [0, 1]";
            if (!(RicochetNormalRestitution >= 0f && RicochetNormalRestitution <= 1f)) yield return Id + ": normal restitution must be in [0, 1]";
        }

        private static float[] Copy(float[] values, float fallback)
        {
            var copy = new float[ClassCount];
            for (int i = 0; i < ClassCount; i++)
                copy[i] = values != null && i < values.Length ? values[i] : fallback;
            return copy;
        }
    }

    public readonly struct KineticLayer
    {
        public readonly KineticMaterial Material;
        public readonly float ThicknessM;

        public KineticLayer(KineticMaterial material, float thicknessM)
        {
            Material = material;
            ThicknessM = thicknessM;
        }
    }

    public struct KineticLayerResult
    {
        public bool Perforated;
        public float Obliquity;
        public float LosArealDensity;
        public float LimitVelocity;
        public float SampledLimitVelocity;
        public float VelocityIn;
        public float VelocityOut;
        public float AbsorbedJ;
        public PenetratorState Out;
    }

    public struct KineticLayupResult
    {
        public bool Perforated;
        /// <summary>Index of the layer that stopped the round, or -1.</summary>
        public int StoppingLayer;
        public float AbsorbedJ;
        public float EnergyIn;
        public float EnergyOut;
        public PenetratorState Out;
    }

    /// <summary>
    /// Kinetic small-arms penetration of one armor layer.
    ///   ballistic limit  V50 = k(material, class) * sqrt(AD_LOS * A_p / m_p)          [physical form, game k]
    ///   perforation      v > V50 * (1 + scatter * z),  z ~ N(0, 1) clamped to +-2.5    [game scatter]
    ///   residual         v_r = sqrt(v^2 - V_bl^2)  (Lambert-Jonas with p = 2)          [physical approximation]
    ///   ceramic face     erodes the core (mass) and flattens it (presented area)       [game]
    /// The square-root form is the energy balance of a projectile spending its energy on an areal-density
    /// cylinder of its own presented area; it is the same dimensionless group (AD * A_p / m_p) that the Cunniff
    /// scaling uses for fibre armour. The coefficient is calibrated, not derived.
    /// </summary>
    public static class KineticBulletModel
    {
        public const float MaxScatterSigmas = 2.5f;

        public static float PresentedArea(float diameterM) => MathF.PI * 0.25f * diameterM * diameterM;

        /// <summary>Areal density along the shot line, kg/m^2. [physical] Effectiveness is the damage-state factor.</summary>
        public static float LosArealDensity(KineticMaterial material, float thicknessM, float obliquity, float effectiveness) =>
            material.DensityKgM3 * BallisticGeometry.LineOfSightThickness(thicknessM, obliquity) * Math.Clamp(effectiveness, 0f, 1f);

        public static float LimitVelocity(KineticMaterial material, PenetratorClass penetrator, float losArealDensity,
            float massKg, float diameterM)
        {
            if (massKg <= 0f || diameterM <= 0f || losArealDensity <= 0f) return 0f;
            return material.LimitCoefficient(penetrator) * MathF.Sqrt(losArealDensity * PresentedArea(diameterM) / massKg);
        }

        /// <summary>
        /// Thickness (m) of the material at normal incidence whose ballistic limit equals the given speed: the
        /// inverse of <see cref="LimitVelocity"/>. With RHA this is the round's RHA-equivalent penetration, the
        /// unit other armour systems (Combat Extended) use. [physical, within the V50 model]
        /// </summary>
        public static float EquivalentThickness(KineticMaterial material, PenetratorClass penetrator, float speed,
            float massKg, float diameterM)
        {
            float k = material.LimitCoefficient(penetrator);
            if (speed <= 0f || massKg <= 0f || diameterM <= 0f || k <= 0f) return 0f;
            float ratio = speed / k;
            return ratio * ratio * massKg / (PresentedArea(diameterM) * material.DensityKgM3);
        }

        /// <summary>Speed that exactly reaches the ballistic limit of the given thickness at normal incidence.</summary>
        public static float SpeedForThickness(KineticMaterial material, PenetratorClass penetrator, float thicknessM,
            float massKg, float diameterM) =>
            LimitVelocity(material, penetrator, material.DensityKgM3 * thicknessM, massKg, diameterM);

        /// <summary>
        /// Probability that a round at velocity v perforates a layer of limit V50. Matches the sampling in
        /// <see cref="ResolveLayer"/>: z is clamped (not truncated), so beyond +-2.5 sigma the outcome is certain.
        /// </summary>
        public static float PerforationProbability(float velocity, float limitVelocity, float scatter)
        {
            if (limitVelocity <= 0f) return 1f;
            if (scatter <= 0f) return velocity > limitVelocity ? 1f : 0f;
            float z = (velocity / limitVelocity - 1f) / scatter;
            if (z > MaxScatterSigmas) return 1f;
            if (z <= -MaxScatterSigmas) return 0f;
            return NormalCdf(z);
        }

        public static KineticLayerResult ResolveLayer(in PenetratorState penetrator, PenetratorClass penetratorClass,
            KineticMaterial material, float thicknessM, float obliquity, float effectiveness, ref BallisticRng rng)
        {
            var result = new KineticLayerResult
            {
                Obliquity = obliquity,
                VelocityIn = penetrator.Speed,
                Out = penetrator
            };
            float energyIn = penetrator.KineticEnergyJ;
            result.LosArealDensity = LosArealDensity(material, thicknessM, obliquity, effectiveness);
            result.LimitVelocity = LimitVelocity(material, penetratorClass, result.LosArealDensity,
                penetrator.MassKg, penetrator.DiameterM);
            float z = Math.Clamp(rng.NextGaussian(), -MaxScatterSigmas, MaxScatterSigmas);
            result.SampledLimitVelocity = MathF.Max(0f, result.LimitVelocity * (1f + material.Scatter * z));
            float velocity = result.VelocityIn;
            if (velocity <= result.SampledLimitVelocity || penetrator.IsSpent)
            {
                result.Perforated = false;
                result.VelocityOut = 0f;
                result.AbsorbedJ = energyIn;
                result.Out.Velocity = Vector3.Zero;
                result.Out.Condition = PenetratorCondition.Spent;
                return result;
            }

            float residual = MathF.Sqrt(velocity * velocity - result.SampledLimitVelocity * result.SampledLimitVelocity);
            PenetratorState output = penetrator;
            output.Velocity = penetrator.Direction * residual;
            if (material.Family == ArmorMaterialFamily.Ceramic)
            {
                output.MassKg *= 1f - material.Erosion(penetratorClass);
                output.DiameterM *= material.Mushroom(penetratorClass);
                output.Condition = penetratorClass == PenetratorClass.Soft ? PenetratorCondition.Deformed : PenetratorCondition.Eroded;
            }
            result.Perforated = true;
            result.VelocityOut = residual;
            result.Out = output;
            result.AbsorbedJ = MathF.Max(0f, energyIn - output.KineticEnergyJ);
            return result;
        }

        /// <summary>
        /// A layup met at one obliquity (flat plate or one curved panel). Each layer rolls its own stream so the
        /// result of an outer layer does not shift the rolls of inner layers.
        /// </summary>
        public static KineticLayupResult ResolveLayup(in PenetratorState penetrator, PenetratorClass penetratorClass,
            IReadOnlyList<KineticLayer> layers, float obliquity, float effectiveness, ulong seed,
            ImpactTrace trace = null, string label = null)
        {
            var result = new KineticLayupResult
            {
                Perforated = true,
                StoppingLayer = -1,
                EnergyIn = penetrator.KineticEnergyJ,
                Out = penetrator
            };
            PenetratorState current = penetrator;
            for (int i = 0; i < layers.Count; i++)
            {
                KineticLayer layer = layers[i];
                var rng = BallisticSeed.Stream(seed, (label ?? string.Empty) + "#" + i);
                KineticLayerResult step = ResolveLayer(current, penetratorClass, layer.Material, layer.ThicknessM,
                    obliquity, effectiveness, ref rng);
                result.AbsorbedJ += step.AbsorbedJ;
                if (trace != null)
                {
                    string prefix = (label ?? "layer") + "." + i + "." + layer.Material.Id + ".";
                    trace.Value(prefix + "obliquityDeg", step.Obliquity * BallisticGeometry.RadToDeg, EvidenceGrade.Physical);
                    trace.Value(prefix + "losArealDensity", step.LosArealDensity, EvidenceGrade.Physical);
                    trace.Value(prefix + "v50", step.LimitVelocity, EvidenceGrade.Game);
                    trace.Value(prefix + "vLimitSample", step.SampledLimitVelocity, EvidenceGrade.Game);
                    trace.Value(prefix + "vIn", step.VelocityIn, EvidenceGrade.Physical);
                    trace.Value(prefix + "vOut", step.VelocityOut, EvidenceGrade.Physical);
                }
                current = step.Out;
                if (!step.Perforated)
                {
                    result.Perforated = false;
                    result.StoppingLayer = i;
                    break;
                }
            }
            result.Out = current;
            result.EnergyOut = result.Perforated ? current.KineticEnergyJ : 0f;
            return result;
        }

        /// <summary>
        /// Probability that a round glances off a face at the given obliquity: logistic around the material's
        /// critical angle. [game] Velocity and core hardness are not modelled: no sourced data is wired in.
        /// </summary>
        public static float RicochetProbability(KineticMaterial material, float obliquity)
        {
            if (material.RicochetCriticalDegrees <= 0f) return 0f;
            float x = (obliquity * BallisticGeometry.RadToDeg - material.RicochetCriticalDegrees) / material.RicochetWidthDegrees;
            return 1f / (1f + MathF.Exp(-x));
        }

        /// <summary>
        /// Strike-face ricochet. The glancing round keeps its tangential velocity times the friction retention
        /// and returns a small share of its normal velocity [physical form, game coefficients]. Velocity and
        /// normal must be in the same frame.
        /// </summary>
        public static bool TryRicochet(in PenetratorState penetrator, Vector3 outwardNormal, KineticMaterial material,
            ref BallisticRng rng, out PenetratorState after, out float absorbedJ, out float probability)
        {
            after = penetrator;
            absorbedJ = 0f;
            probability = 0f;
            if (!BallisticGeometry.TryObliquity(penetrator.Velocity, outwardNormal, out float obliquity)) return false;
            probability = RicochetProbability(material, obliquity);
            if (probability <= 0f || rng.NextFloat() >= probability) return false;
            Vector3 n = Vector3.Normalize(outwardNormal);
            Vector3 normalPart = Vector3.Dot(penetrator.Velocity, n) * n;
            Vector3 tangentPart = penetrator.Velocity - normalPart;
            after.Velocity = tangentPart * material.RicochetTangentialRetention - normalPart * material.RicochetNormalRestitution;
            after.Condition = PenetratorCondition.Deformed;
            absorbedJ = MathF.Max(0f, penetrator.KineticEnergyJ - after.KineticEnergyJ);
            return true;
        }

        /// <summary>
        /// Wound multiplier after armour. [game] g(E_out / E_in) = sqrt(E_out / E_in): g(1) = 1, so an unarmoured
        /// hit keeps the cartridge's balance damage, and the product over layers equals g over the whole stack.
        /// </summary>
        public static float WoundFactor(float energyIn, float energyOut)
        {
            if (energyIn <= 0f) return 0f;
            return MathF.Sqrt(Math.Clamp(energyOut / energyIn, 0f, 1f));
        }

        /// <summary>
        /// Armour penetration handed to layers that still use the vanilla roll, scaled like the existing
        /// distance model (velocity^1.2). [game]
        /// </summary>
        public static float VanillaPenetrationFactor(float velocityIn, float velocityOut)
        {
            if (velocityIn <= 0f) return 0f;
            return MathF.Pow(Math.Clamp(velocityOut / velocityIn, 0f, 1f), 1.2f);
        }

        /// <summary>Standard normal CDF, Abramowitz-Stegun 7.1.26 (|error| &lt; 1.5e-7).</summary>
        public static float NormalCdf(float x)
        {
            double z = Math.Abs(x) / Math.Sqrt(2.0);
            double t = 1.0 / (1.0 + 0.3275911 * z);
            double erf = 1.0 - (((((1.061405429 * t - 1.453152027) * t) + 1.421413741) * t - 0.284496736) * t
                + 0.254829592) * t * Math.Exp(-z * z);
            return (float)(x >= 0 ? 0.5 * (1.0 + erf) : 0.5 * (1.0 - erf));
        }

        /// <summary>
        /// Lowest speed that perforates the whole layup at normal incidence without scatter: each layer's V50 is
        /// met in turn with the Lambert-Jonas residual, and ceramic faces erode and flatten the core as in
        /// <see cref="ResolveLayer"/>. [physical form, game coefficients]
        /// </summary>
        public static float LayupLimitVelocity(IReadOnlyList<KineticLayer> layers, PenetratorClass penetratorClass,
            float massKg, float diameterM)
        {
            if (layers == null || layers.Count == 0 || massKg <= 0f || diameterM <= 0f) return 0f;
            float low = 0f, high = 200f;
            while (!PerforatesAtNormal(layers, penetratorClass, massKg, diameterM, high))
            {
                high *= 2f;
                if (high > 1e6f) return high;
            }
            for (int i = 0; i < 48; i++)
            {
                float mid = 0.5f * (low + high);
                if (PerforatesAtNormal(layers, penetratorClass, massKg, diameterM, mid)) high = mid;
                else low = mid;
            }
            return high;
        }

        private static bool PerforatesAtNormal(IReadOnlyList<KineticLayer> layers, PenetratorClass penetratorClass,
            float massKg, float diameterM, float speed)
        {
            float mass = massKg, diameter = diameterM, velocity = speed;
            for (int i = 0; i < layers.Count; i++)
            {
                KineticMaterial material = layers[i].Material;
                float limit = LimitVelocity(material, penetratorClass,
                    LosArealDensity(material, layers[i].ThicknessM, 0f, 1f), mass, diameter);
                if (velocity <= limit) return false;
                velocity = MathF.Sqrt(velocity * velocity - limit * limit);
                if (material.Family == ArmorMaterialFamily.Ceramic)
                {
                    mass *= 1f - material.Erosion(penetratorClass);
                    diameter *= material.Mushroom(penetratorClass);
                }
            }
            return true;
        }

        /// <summary>
        /// Remaining damage and penetration as another armour system should see them when a share it did not judge
        /// (Helodrace's layers) must not count as blocked: remaining + removed, never above the hit's own values.
        /// Combat Extended derives its partial-penetration blunt from (hit − remaining). [game]
        /// </summary>
        public static void ExcludeRemovedShare(float hitDamage, float hitPenetration, float removedDamage,
            float removedPenetration, ref float remainingDamage, ref float remainingPenetration)
        {
            remainingDamage = Math.Min(hitDamage, remainingDamage + Math.Max(0f, removedDamage));
            remainingPenetration = Math.Min(hitPenetration, remainingPenetration + Math.Max(0f, removedPenetration));
        }

        /// <summary>
        /// RHA thickness (m) with the same ballistic limit as the layup against the given round: the layup's
        /// rating in Combat Extended's unit. Used for display and AI only; hits still resolve the layup. [game]
        /// </summary>
        public static float LayupEquivalentThickness(IReadOnlyList<KineticLayer> layers, KineticMaterial rha,
            PenetratorClass penetratorClass, float massKg, float diameterM) =>
            rha == null ? 0f : EquivalentThickness(rha, penetratorClass,
                LayupLimitVelocity(layers, penetratorClass, massKg, diameterM), massKg, diameterM);
    }

    /// <summary>Body coverage of a protective item in the body-part frame. Azimuth 0 = front, +90 = right.</summary>
    public readonly struct CoverageRegion
    {
        public readonly float[] DirectionCenters;
        public readonly float HalfArcDegrees;
        public readonly float HeightMin;
        public readonly float HeightMax;

        public CoverageRegion(float[] directionCenters, float arcDegrees, float heightMin, float heightMax)
        {
            DirectionCenters = directionCenters;
            HalfArcDegrees = Math.Clamp(arcDegrees, 0f, 360f) * 0.5f;
            HeightMin = heightMin;
            HeightMax = heightMax;
        }

        public bool Directional => DirectionCenters != null && DirectionCenters.Length > 0;

        /// <summary>True when the point is covered; centerIndex selects the plate (front/back) that covers it.</summary>
        public bool Contains(float azimuthDegrees, float heightFraction, out int centerIndex)
        {
            centerIndex = -1;
            if (heightFraction < HeightMin || heightFraction > HeightMax) return false;
            if (!Directional)
            {
                return true;
            }
            float best = float.MaxValue;
            for (int i = 0; i < DirectionCenters.Length; i++)
            {
                float delta = MathF.Abs(BallisticGeometry.DeltaDegrees(DirectionCenters[i], azimuthDegrees));
                if (delta <= HalfArcDegrees && delta < best)
                {
                    best = delta;
                    centerIndex = i;
                }
            }
            return centerIndex >= 0;
        }
    }

    /// <summary>
    /// Helmet shell coverage on the head (height -1 chin .. 1 crown, azimuth 0 = face). The shell covers the head
    /// above <see cref="HeightMin"/> except the open face window. [game]
    /// </summary>
    public readonly struct ShellCoverage
    {
        public readonly float HeightMin;
        public readonly float FaceHalfWidthDegrees;
        public readonly float FaceTopHeight;

        public ShellCoverage(float heightMin, float faceHalfWidthDegrees, float faceTopHeight)
        {
            HeightMin = heightMin;
            FaceHalfWidthDegrees = faceHalfWidthDegrees;
            FaceTopHeight = faceTopHeight;
        }

        public bool Contains(float azimuthDegrees, float heightFraction)
        {
            if (heightFraction < HeightMin) return false;
            bool faceWindow = MathF.Abs(BallisticGeometry.DeltaDegrees(0f, azimuthDegrees)) <= FaceHalfWidthDegrees
                && heightFraction < FaceTopHeight;
            return !faceWindow;
        }
    }

    /// <summary>Impact point on a body part, in the part's local frame (+Z = the way the pawn faces).</summary>
    public readonly struct BodyHit
    {
        public readonly Vector3 LocalPoint;
        public readonly Vector3 LocalNormal;
        public readonly Vector3 LocalTravel;
        public readonly float AzimuthDegrees;
        public readonly float HeightFraction;
        public readonly float SurfaceObliquity;

        public BodyHit(Vector3 localPoint, Vector3 localNormal, Vector3 localTravel, float azimuth, float height, float obliquity)
        {
            LocalPoint = localPoint;
            LocalNormal = localNormal;
            LocalTravel = localTravel;
            AzimuthDegrees = azimuth;
            HeightFraction = height;
            SurfaceObliquity = obliquity;
        }

        /// <summary>Obliquity against a flat plate facing the given body azimuth (plate carriers, shields).</summary>
        public float PlateObliquity(float plateFacingDegrees)
        {
            Vector3 normal = BallisticGeometry.PlateNormal(plateFacingDegrees, 0f);
            return BallisticGeometry.TryObliquity(LocalTravel, normal, out float obliquity) ? obliquity : MathF.PI * 0.5f;
        }
    }

    public static class BodyHitGeometry
    {
        /// <summary>Approximate half-extents (x width, y height, z depth), metres. [game]</summary>
        public static readonly Vector3 Torso = new Vector3(0.17f, 0.30f, 0.11f);
        public static readonly Vector3 Head = new Vector3(0.08f, 0.11f, 0.10f);
        public static readonly Vector3 Neck = new Vector3(0.06f, 0.05f, 0.06f);
        public static readonly Vector3 Limb = new Vector3(0.05f, 0.22f, 0.05f);

        /// <summary>Samples where a parallel beam with the given local travel meets an ellipsoidal part. [physical]</summary>
        public static BodyHit Sample(Vector3 radii, Vector3 localTravel, ref BallisticRng rng)
        {
            float u = rng.NextFloat();
            float v = rng.NextFloat();
            SurfaceImpact impact = BallisticGeometry.SampleEllipsoidImpact(Vector3.Zero, radii, localTravel, u, v);
            float azimuth = MathF.Atan2(impact.Point.X, impact.Point.Z) * BallisticGeometry.RadToDeg;
            float height = radii.Y > 0f ? Math.Clamp(impact.Point.Y / radii.Y, -1f, 1f) : 0f;
            return new BodyHit(impact.Point, impact.OutwardNormal, Vector3.Normalize(localTravel), azimuth, height, impact.Obliquity);
        }

        /// <summary>
        /// Like <see cref="Sample"/>, but the impact height is known (another flight model tracked the round's
        /// altitude). The point lies on the part's horizontal section at that height fraction, on the side the
        /// round arrives from; its position around that section is drawn uniformly. [game] Falls back to
        /// <see cref="Sample"/> when no arriving side exists at that height.
        /// </summary>
        public static BodyHit SampleAtHeight(Vector3 radii, Vector3 localTravel, float heightFraction, ref BallisticRng rng)
        {
            float h = Math.Clamp(heightFraction, -1f, 1f);
            float v = rng.NextFloat();
            Vector3 scaled = Vector3.Normalize(localTravel / radii);
            float ring = MathF.Sqrt(MathF.Max(0f, 1f - h * h));
            float horizontal = ring * MathF.Sqrt(scaled.X * scaled.X + scaled.Z * scaled.Z);
            // Facing condition on the unit sphere: dot(point, travel) < 0, i.e. horizontal cos(phi - psi) < -h sy.
            float limit;
            if (horizontal < 1e-6f)
            {
                if (h * scaled.Y >= 0f) return Sample(radii, localTravel, ref rng);
                limit = MathF.PI;
            }
            else
            {
                float c = -h * scaled.Y / horizontal;
                if (c <= -1f) return Sample(radii, localTravel, ref rng);
                limit = c >= 1f ? MathF.PI : MathF.PI - MathF.Acos(c);
            }
            float psi = MathF.Atan2(scaled.Z, scaled.X);
            float phi = psi + MathF.PI + (2f * v - 1f) * limit * 0.999f;
            var unitHit = new Vector3(ring * MathF.Cos(phi), h, ring * MathF.Sin(phi));
            Vector3 point = unitHit * radii;
            Vector3 normal = Vector3.Normalize(unitHit / radii);
            BallisticGeometry.TryObliquity(localTravel, normal, out float obliquity);
            float azimuth = MathF.Atan2(point.X, point.Z) * BallisticGeometry.RadToDeg;
            return new BodyHit(point, normal, Vector3.Normalize(localTravel), azimuth, h, obliquity);
        }
    }
}
