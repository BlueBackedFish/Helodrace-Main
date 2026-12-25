using System.Collections.Generic;
using Verse;

namespace Helodrace.ModernWar.ModularGraph
{
    /// <summary>The geometric test behind a grip style (see <see cref="GraphWeaponSetup"/>).</summary>
    public enum GraphGripRule
    {
        /// <summary>A bipod is fitted and set down: the support hand squeezes the stock.</summary>
        Bipod,
        /// <summary>No room on the handguard and no magazine well to cup: the hand holds the magazine.</summary>
        Magazine,
        /// <summary>No room on the handguard: the hand cups the magazine well.</summary>
        Magwell,
        /// <summary>A vertical grip at the front of the handguard, held behind as a stop.</summary>
        ForwardVertical,
        /// <summary>A handstop with room behind it for the hand.</summary>
        Handstop,
        /// <summary>An angled foregrip.</summary>
        Angled,
        /// <summary>A vertical foregrip held round its post.</summary>
        Vertical,
        /// <summary>The hand reaches to the front of a rail handguard, thumb over the top.</summary>
        CClamp,
        /// <summary>The hand cradles the handguard from below.</summary>
        Underhand,
    }

    /// <summary>
    /// One way the support hand holds a graph rifle. Styles are tried in <see cref="order"/>; the first whose
    /// rule matches is the rifle's grip. A stationary style replaces it only while the rifle is set down.
    /// </summary>
    public class GraphGripStyleDef : Def
    {
        public GraphGripRule rule;
        public int order;
        /// <summary>Applies only while firing set down (bipod), alongside the everyday grip.</summary>
        public bool stationary;
        /// <summary>What the hold adds to the rifle's handling, in the stat converter's authoring points.</summary>
        public ModularWeaponInternalStats stats;
        /// <summary>Added on top when the thumb of this hold lies on a light or laser switch.</summary>
        public ModularWeaponInternalStats thumbSwitchStats;
        /// <summary>Chance a cycle completes with this hold; below 1 the reliability model applies.</summary>
        public float cycleChanceFactor = 1f;
        /// <summary>
        /// Size of the support hand as drawn, against an ordinary hold: a hold that wraps the handguard with the back of
        /// the hand turned out (C-clamp) shows the whole hand over the handguard.
        /// </summary>
        public float handScale = 1f;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (stationary != (rule == GraphGripRule.Bipod)) yield return "only the bipod rule is stationary";
            if (cycleChanceFactor <= 0f || cycleChanceFactor > 1f) yield return "cycleChanceFactor must be in (0, 1]";
            if (handScale <= 0f) yield return "handScale must be positive";
        }
    }

    /// <summary>The sight line a rifle is built around, for role scoring.</summary>
    public enum GraphOpticClass
    {
        Iron,
        /// <summary>Unmagnified reflex or holographic sight.</summary>
        RedDot,
        /// <summary>A scope, variable optic or fire control.</summary>
        Magnified,
        /// <summary>A reflex or holographic sight with a magnifier behind it: either at the flip of a mount.</summary>
        DotMagnifier,
    }

    /// <summary>What the trigger group does per pull, for role scoring.</summary>
    public enum GraphTriggerClass
    {
        Semi,
        Burst,
        Auto,
    }

    public enum GraphRoleFactorKind
    {
        /// <summary>Barrel length in inches.</summary>
        BarrelInches,
        /// <summary>Rounds in the fitted magazine.</summary>
        Capacity,
        /// <summary>The sight line is one of <see cref="GraphRoleFactor.optics"/>.</summary>
        Optic,
        /// <summary>The trigger group is one of <see cref="GraphRoleFactor.triggers"/>.</summary>
        Trigger,
        /// <summary>The everyday grip is one of <see cref="GraphRoleFactor.grips"/>.</summary>
        Grip,
        /// <summary>A suppressor is fitted.</summary>
        Suppressed,
        /// <summary>A bipod is fitted.</summary>
        Bipod,
    }

    /// <summary>
    /// One scored trait of a role. Measured kinds rise from 0 at <see cref="from"/> to 1 at <see cref="to"/>
    /// (falling when <see cref="from"/> is the larger); with <see cref="soft"/> set they are 1 between the two
    /// and fade to 0 over <see cref="soft"/> outside. Match kinds score 1 or 0. The role adds weight × score.
    /// </summary>
    public sealed class GraphRoleFactor
    {
        public GraphRoleFactorKind kind;
        public float weight = 1f;
        public float from;
        public float to;
        public float soft;
        public List<GraphOpticClass> optics = new List<GraphOpticClass>();
        public List<GraphTriggerClass> triggers = new List<GraphTriggerClass>();
        public List<GraphGripStyleDef> grips = new List<GraphGripStyleDef>();

        public bool Measured => kind == GraphRoleFactorKind.BarrelInches || kind == GraphRoleFactorKind.Capacity;

        public float Measure(float value)
        {
            if (soft > 0f)
            {
                float low = System.Math.Min(from, to), high = System.Math.Max(from, to);
                float outside = value < low ? low - value : value > high ? value - high : 0f;
                return System.Math.Max(0f, 1f - outside / soft);
            }
            if (to == from) return value >= to ? 1f : 0f;
            return System.Math.Clamp((value - from) / (to - from), 0f, 1f);
        }
    }

    /// <summary>
    /// What a graph rifle is built to do (designated marksman, carbine, close quarters, squad support).
    /// The roles are scored from the assembled parts; the highest is the rifle's role, and roles within
    /// <see cref="GraphWeaponSetup.ChoiceMargin"/> of it are offered to the player instead.
    /// </summary>
    public class GraphWeaponRoleDef : Def
    {
        public int order;
        public List<GraphRoleFactor> factors = new List<GraphRoleFactor>();
        /// <summary>The role taken when nothing scores (a bare receiver).</summary>
        public bool fallback;
        /// <summary>How the rifle fires in the sharpshooter mode while it has this role.</summary>
        public GraphFireModeDef fireMode;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (factors.Count == 0) yield return "no factors";
            foreach (GraphRoleFactor factor in factors)
            {
                if (factor.weight <= 0f) yield return factor.kind + " needs a positive weight";
                if (factor.Measured && factor.from == factor.to && factor.soft <= 0f) yield return factor.kind + " needs from and to";
                if (factor.kind == GraphRoleFactorKind.Optic && factor.optics.Count == 0) yield return "Optic factor lists no optics";
                if (factor.kind == GraphRoleFactorKind.Trigger && factor.triggers.Count == 0) yield return "Trigger factor lists no triggers";
                if (factor.kind == GraphRoleFactorKind.Grip && factor.grips.Count == 0) yield return "Grip factor lists no grips";
            }
            if (fireMode == null) yield return "no fireMode";
        }
    }

    /// <summary>
    /// The sharpshooter mode of a graph rifle with a given role: how the trigger is worked and the shot taken.
    /// The rifle's own stats stay; the mode multiplies them while it is on and ready.
    /// </summary>
    public class GraphFireModeDef : Def
    {
        /// <summary>Shots per trigger pull in the mode; 0 keeps the trigger group's burst, scaled by <see cref="burstShotsFactor"/>.</summary>
        public int burstShots;
        public float burstShotsFactor = 1f;
        /// <summary>Fewest shots per pull when the burst is scaled.</summary>
        public int minBurstShots = 1;
        public float burstIntervalFactor = 1f;
        public float warmupFactor = 1f;
        public float cooldownFactor = 1f;
        public float rangeFactor = 1f;
        /// <summary>Hit chance multiplier.</summary>
        public float accuracyFactor = 1f;
        /// <summary>Ticks standing still before the mode can fire; 0 fires at once.</summary>
        public int preparationTicks;
        /// <summary>With a bipod: ticks to set it down, if longer than <see cref="preparationTicks"/>.</summary>
        public int bipodPreparationTicks;
        /// <summary>With a bipod: hit chance multiplier in place of <see cref="accuracyFactor"/> (0 keeps it).</summary>
        public float bipodAccuracyFactor;
        /// <summary>Fired without the sights: the rifle is drawn at the hip instead of the shoulder.</summary>
        public bool fromHip;
        /// <summary>Shot from a rest once the shooter settles: lying down, or with the rifle laid on cover (<see cref="SupportedFire"/>).</summary>
        public bool supportedFire;
        /// <summary>"Defensive": the squad AI turns the mode on at a held post.</summary>
        public List<string> aiModeTags = new List<string>();

        public bool DefensiveAI => aiModeTags.Contains("Defensive");

        /// <summary>Shots per pull for a trigger group that fires <paramref name="burst"/>.</summary>
        public int BurstShots(int burst)
            => burstShots > 0 ? burstShots : System.Math.Max(minBurstShots, (int)System.Math.Round(burst * burstShotsFactor));

        public int PreparationTicks(bool bipod) => bipod ? System.Math.Max(preparationTicks, bipodPreparationTicks) : preparationTicks;

        public float AccuracyFactor(bool bipod) => bipod && bipodAccuracyFactor > 0f ? bipodAccuracyFactor : accuracyFactor;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (burstShots < 0 || burstShotsFactor <= 0f || minBurstShots < 1) yield return "bad burst settings";
            if (burstIntervalFactor <= 0f || warmupFactor <= 0f || cooldownFactor <= 0f || rangeFactor <= 0f || accuracyFactor <= 0f)
                yield return "factors must be positive";
            if (supportedFire && (fromHip || PreparationTicks(true) <= 0)) yield return "supportedFire needs a preparation time and the sights";
            if (preparationTicks < 0 || bipodPreparationTicks < 0 || bipodAccuracyFactor < 0f) yield return "negative bipod or preparation value";
        }
    }
}
