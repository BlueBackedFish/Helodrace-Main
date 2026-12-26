using System.Collections.Generic;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    public enum GraphGasState
    {
        None,
        ShortStroke,
        Nominal,
        OverGassed,
    }

    public sealed class GraphReliabilityFactor
    {
        public string label;
        public float multiplier;
    }

    /// <summary>
    /// Experimental cycling model for the part graph. Gas drive at the port (barrel and gas
    /// setting) is balanced against the recoiling mass (buffer); too little short-strokes the
    /// carrier, too much batters it. Loose fits and part quality multiply the chance that a
    /// cycle completes. The model is active only while a factor flags a fault; a sound setup
    /// always cycles. Results are shown in the modding window only.
    /// </summary>
    public sealed class GraphWeaponPerformance
    {
        public const float MinGasSetting = 0.5f, MaxGasSetting = 1.6f;
        public const float NominalLow = 0.9f, NominalHigh = 1.3f;

        public readonly List<string> missingSlots = new List<string>();
        public readonly List<GraphReliabilityFactor> factors = new List<GraphReliabilityFactor>();
        public bool HasGas { get; private set; }
        /// <summary>A blowback bolt is installed: the action cycles without gas at the frame's rate.</summary>
        public bool Blowback { get; private set; }
        /// <summary>An open-bolt action is installed: rests cocked back when drafted and slams forward to fire.</summary>
        public bool OpenBolt { get; private set; }
        /// <summary>The action loads itself after each shot (a working gas system or a blowback bolt).</summary>
        public bool SelfLoading => HasGas || Blowback;
        public float GasBalance { get; private set; }
        public GraphGasState GasState { get; private set; }
        public float RoundsPerMinute { get; private set; }
        public float CycleChance { get; private set; } = 1f;
        public float MassKg { get; private set; }
        public int Burst { get; private set; } = 1;
        public int Capacity { get; private set; }
        public bool CaliberMismatch { get; private set; }
        public bool CanFire => missingSlots.Count == 0 && !CaliberMismatch;

        /// <summary>True when the setup has a loose fit, a poor part or an unbalanced gas system, which is when stoppages can happen.</summary>
        public bool HasFault => factors.Count > 0;

        /// <summary>Average rounds between stoppages.</summary>
        public float RoundsPerStoppage => CycleChance >= 1f ? float.PositiveInfinity : 1f / (1f - CycleChance);

        /// <summary>True when an installed part (an adjustable gas block) lets the gas setting be changed.</summary>
        public static bool GasAdjustable(GraphWeaponAssembly assembly)
        {
            foreach (GraphPartNode node in assembly.Supported)
                if (node.def.adjustableGas) return true;
            return false;
        }

        /// <summary>The gas setting the parts allow: the chosen one with an adjustable gas block, else the factory setting.</summary>
        public static float EffectiveGasSetting(GraphWeaponAssembly assembly, float gasSetting)
            => GasAdjustable(assembly) ? gasSetting : 1f;

        public static GraphWeaponPerformance Evaluate(GraphWeaponFrameDef frame, GraphWeaponAssembly assembly, float gasSetting)
        {
            gasSetting = EffectiveGasSetting(assembly, gasSetting);
            var result = new GraphWeaponPerformance();
            foreach (GraphWeaponPartDef required in frame.defaultParts)
                if (required.required && assembly.InSlot(required.slot) == null && !result.missingSlots.Contains(required.slot))
                    result.missingSlots.Add(required.slot);

            float drive = 0f, buffer = 0f, quality = 1f;
            float frameBoreMm = frame.cartridge != null ? frame.cartridge.boreMm : 5.56f;
            float barrelBoreMm = frameBoreMm;
            bool boltPresent = false;
            float boltBoreMm = frameBoreMm;
            List<float> boltAlsoFits = null;
            GraphWeaponPartDef magazinePart = null;
            foreach (GraphPartNode node in assembly.Supported)
            {
                GraphWeaponPartDef part = node.def;
                result.MassKg += part.massKg;
                if (part.gasDrive > 0f) drive = part.gasDrive;
                if (part.bufferMass > 0f) buffer = part.bufferMass;
                if (part.gasSystem) result.HasGas = true;
                if (part.blowback) result.Blowback = true;
                if (part.openBolt) result.OpenBolt = true;
                if (part.Fills("trigger_group")) result.Burst = part.burst;
                if (part.slot == "magazine" || part.capacity > 0) magazinePart = part;
                if (part.Fills("barrel") && part.cartridge != null) barrelBoreMm = part.cartridge.boreMm;
                if (part.Fills("bolt"))
                {
                    boltPresent = true;
                    boltBoreMm = part.cartridge != null ? part.cartridge.boreMm : frameBoreMm;
                    boltAlsoFits = part.boltAlsoFitsMm;
                }
                quality *= part.reliability;
                foreach (GraphLinkState link in node.links)
                    if (link.loose)
                        result.Add("HDG_Reliability_LooseFit".Translate(part.LabelCap, link.provider.def.LabelCap),
                            1f - link.link.loosePenalty);
            }
            bool barrelBigBore = barrelBoreMm >= 10.5f;
            if (magazinePart != null) result.Capacity = magazinePart.CapacityFor(barrelBigBore);
            bool magMismatch = false;
            if (magazinePart != null)
            {
                if (magazinePart.cartridge != null)
                    magMismatch = Mathf.Abs(magazinePart.cartridge.boreMm - barrelBoreMm) > 0.5f;
                else if (frameBoreMm < 6.5f && barrelBoreMm > 6.5f && barrelBoreMm < 10.5f)
                    magMismatch = true; // 9mm barrel cannot feed from a standard 5.56/.458 STANAG/PMAG
            }
            bool boltFits = Mathf.Abs(boltBoreMm - barrelBoreMm) <= 0.5f || boltAlsoFits?.Exists(bore => Mathf.Abs(bore - barrelBoreMm) <= 0.5f) == true;
            if ((boltPresent && !boltFits) || magMismatch)
            {
                result.CaliberMismatch = true;
                result.Add("HDG_Reliability_CaliberMismatch".Translate(), 0f);
            }
            if (quality < 0.9999f) result.Add("HDG_Reliability_PartQuality".Translate(), quality);
            GraphGripStyleDef grip = GraphWeaponSetup.EvaluateGrip(assembly).style;
            if (grip != null && grip.cycleChanceFactor < 0.9999f)
                result.Add("HDG_Reliability_Grip".Translate(grip.LabelCap), grip.cycleChanceFactor);
            result.HasGas &= drive > 0f && buffer > 0f;

            float factory = FactoryBalance(frame);
            if (result.HasGas)
            {
                float balance = drive * gasSetting / buffer;
                result.GasBalance = balance;
                if (balance < NominalLow)
                {
                    result.GasState = GraphGasState.ShortStroke;
                    float x = (NominalLow - balance) / 0.25f;
                    result.Add("HDG_Reliability_ShortStroke".Translate(), 1f - Mathf.Min(0.95f, 0.35f * x * x));
                }
                else if (balance > NominalHigh)
                {
                    result.GasState = GraphGasState.OverGassed;
                    float x = (balance - NominalHigh) / 0.3f;
                    result.Add("HDG_Reliability_OverGas".Translate(), 1f - Mathf.Min(0.6f, 0.04f * x * x));
                }
                else result.GasState = GraphGasState.Nominal;
                float speed = factory > 0f ? Mathf.Sqrt(balance / factory) : 1f;
                result.RoundsPerMinute = frame.roundsPerMinute * Mathf.Clamp(speed, 0.6f, 1.4f);
            }
            else if (result.Blowback) result.RoundsPerMinute = frame.roundsPerMinute;

            // A sound setup never stops; the reliability model only applies once a factor flags a fault.
            if (result.HasFault)
            {
                float chance = frame.baseReliability;
                foreach (GraphReliabilityFactor factor in result.factors) chance *= factor.multiplier;
                result.CycleChance = Mathf.Clamp01(chance);
            }
            return result;
        }

        private void Add(string label, float multiplier)
            => factors.Add(new GraphReliabilityFactor { label = label, multiplier = multiplier });

        internal static float FactoryBalance(GraphWeaponFrameDef frame)
        {
            float drive = 0f, buffer = 0f;
            foreach (GraphWeaponPartDef part in frame.defaultParts)
            {
                if (part.gasDrive > 0f) drive = part.gasDrive;
                if (part.bufferMass > 0f) buffer = part.bufferMass;
            }
            return buffer > 0f ? drive / buffer : 0f;
        }
    }
}
