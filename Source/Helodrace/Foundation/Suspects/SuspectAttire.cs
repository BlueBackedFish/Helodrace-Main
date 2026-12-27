using System;
using System.Collections.Generic;

namespace Helodrace.Foundation.Suspects
{
    /// <summary>One worn item as the suspect sees it. Engine-free.</summary>
    public struct AttirePiece
    {
        public bool Torso, Legs, Head, Eyes, Mouth;
        /// <summary>How official it looks, 0..1.</summary>
        public float Uniform;
        public float SharpArmor;
        /// <summary>Marked as protective gear whatever its armour value (shields, carriers).</summary>
        public bool Protective;
        /// <summary>0..1 hit points.</summary>
        public float Condition;
    }

    public struct AttireReading { public float Uniform, BodyArmor, Helmet, FaceCover; }

    public sealed class AttireRules
    {
        public float torsoShare = 0.70f, legsShare = 0.30f, undressed = -0.50f;
        public float fullBodyArmor = 0.80f, fullHelmet = 0.60f, minimumHelmet = 0.20f, minimumBodyArmor = 0.15f, protectiveGear = 0.80f;
        public float eyesShare = 0.50f, mouthShare = 0.50f;
        // Below this share of hit points, clothing starts to look like rags.
        public float shabbyBelow = 0.50f, ragsFactor = 0.40f;
    }

    public static class SuspectAttire
    {
        public static AttireReading Read(IEnumerable<AttirePiece> pieces, AttireRules rules)
        {
            float torso = 0f, legs = 0f, armor = 0f, helmet = 0f, eyes = 0f, mouth = 0f;
            bool covered = false;
            foreach (AttirePiece piece in pieces)
            {
                float condition = rules.shabbyBelow <= 0f || piece.Condition >= rules.shabbyBelow ? 1f
                    : rules.ragsFactor + (1f - rules.ragsFactor) * MathF.Max(0f, piece.Condition) / rules.shabbyBelow;
                float uniform = SuspectCompliance.Clamp01(piece.Uniform) * condition;
                if (piece.Torso)
                {
                    covered = true;
                    torso = MathF.Max(torso, uniform);
                    if (piece.SharpArmor >= rules.minimumBodyArmor)
                        armor = MathF.Max(armor, SuspectCompliance.Clamp01(piece.SharpArmor / rules.fullBodyArmor));
                    if (piece.Protective) armor = MathF.Max(armor, rules.protectiveGear);
                }
                if (piece.Legs) legs = MathF.Max(legs, uniform);
                if (piece.Head && piece.SharpArmor >= rules.minimumHelmet)
                    helmet = MathF.Max(helmet, SuspectCompliance.Clamp01(piece.SharpArmor / rules.fullHelmet));
                if (piece.Eyes) eyes = rules.eyesShare;
                if (piece.Mouth) mouth = rules.mouthShare;
            }
            return new AttireReading
            {
                Uniform = covered ? torso * rules.torsoShare + legs * rules.legsShare : rules.undressed,
                BodyArmor = armor, Helmet = helmet, FaceCover = SuspectCompliance.Clamp01(eyes + mouth)
            };
        }
    }
}
