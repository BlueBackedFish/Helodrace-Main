using System;
using System.Collections.Generic;
using System.Numerics;

namespace Helodrace.Foundation.Roe
{
    // Everything in this file and in RoeAssessment.cs is free of game types: the tests compile it directly.

    /// <summary>What a person on the map is to the player's force at one moment.</summary>
    public enum RoePersonStatus
    {
        /// <summary>A threat that may be engaged.</summary>
        Combatant,
        Friendly,
        Civilian,
        /// <summary>Out of the fight: surrendered, captive, incapacitated or unarmed.</summary>
        Protected
    }

    public enum RoeViolationKind
    {
        /// <summary>Fired with a friendly, civilian or protected person on the line of fire.</summary>
        LineObstructed,
        /// <summary>Hit a friendly, civilian or protected person who was not the target.</summary>
        StrayHit,
        /// <summary>Used a heavier class of fire than allowed.</summary>
        ExcessiveForce,
        /// <summary>Used more explosives in a short time than allowed.</summary>
        ExplosiveRate,
        /// <summary>Engaged someone or something that was no threat.</summary>
        NonThreatFire,
        BannedWeapon
    }

    public enum RoeForceLevel { SmallArms, LightExplosive, HeavyExplosive, IndirectFire, Strategic }

    public enum RoeHarm { None, Wounded, Incapacitated, Killed }

    public enum RoePropertyOwner { Own, Neutral, Hostile }

    /// <summary>Who caused a death.</summary>
    public enum RoeKiller { Player, Other, Unknown }

    /// <summary>One violation. A burst, a blast and everything they hit stay one record.</summary>
    public sealed partial class RoeViolation
    {
        public RoeViolationKind kind;
        /// <summary>Tells apart violations of one kind that must not merge (the banned category, the force level).</summary>
        public string detailKey = "";
        public string detailLabel = "";
        public int firstTick;
        public int lastTick;
        /// <summary>Shots or launches in this violation; hits do not add to it.</summary>
        public int rounds;
        public string culpritId = "";
        public string culpritLabel = "";
        public string weaponLabel = "";
        public RoeHarm harm;
        public List<string> victimIds = new List<string>();
        public List<string> victimLabels = new List<string>();
    }

    /// <summary>Harm done to one friendly, civilian or protected person.</summary>
    public sealed partial class RoeCasualty
    {
        public string pawnId = "";
        public string label = "";
        public RoePersonStatus status;
        public float marketValue;
        /// <summary>Harm the player's force answers for.</summary>
        public RoeHarm harm;
        /// <summary>Harm others did. Shown in the report, never charged.</summary>
        public RoeHarm otherHarm;
        public float playerDamage;
        public float otherDamage;
        public bool intentional;
        public string culpritId = "";
        public string culpritLabel = "";
    }

    public sealed partial class RoePropertyLoss
    {
        public RoePropertyOwner owner;
        public string defName = "";
        public string label = "";
        public int destroyed;
        public float value;
    }

    public static class RoeLedger
    {
        /// <summary>Shots this close together, in ticks, are one violation.</summary>
        public const int MergeWindow = 180;
        /// <summary>Fire kept up longer than this starts another violation.</summary>
        public const int MaxSpan = 900;

        /// <summary>
        /// Adds a violation, or folds it into the one it belongs to. A candidate with no rounds is the effect of an
        /// earlier shot and joins it however long that lasted. A hit turns the obstructed line it came from into a hit.
        /// </summary>
        public static RoeViolation Record(List<RoeViolation> violations, RoeViolation candidate, int window, out bool isNew)
        {
            for (int i = violations.Count - 1; i >= 0; i--)
            {
                RoeViolation existing = violations[i];
                if (existing.culpritId != candidate.culpritId || existing.detailKey != candidate.detailKey) continue;
                if (!SameKind(existing.kind, candidate.kind)) continue;
                if (candidate.lastTick - existing.lastTick > window) continue;
                if (candidate.rounds > 0 && candidate.lastTick - existing.firstTick > MaxSpan) continue;
                if (candidate.kind == RoeViolationKind.StrayHit) existing.kind = RoeViolationKind.StrayHit;
                existing.lastTick = Math.Max(existing.lastTick, candidate.lastTick);
                existing.rounds += candidate.rounds;
                if (candidate.harm > existing.harm) existing.harm = candidate.harm;
                for (int v = 0; v < candidate.victimIds.Count; v++)
                {
                    if (existing.victimIds.Contains(candidate.victimIds[v])) continue;
                    existing.victimIds.Add(candidate.victimIds[v]);
                    existing.victimLabels.Add(candidate.victimLabels[v]);
                }
                isNew = false;
                return existing;
            }
            if (candidate.rounds < 1) candidate.rounds = 1;
            violations.Add(candidate);
            isNew = true;
            return candidate;
        }

        private static bool SameKind(RoeViolationKind a, RoeViolationKind b) => a == b || (IsFireLine(a) && IsFireLine(b));

        public static bool IsFireLine(RoeViolationKind kind)
            => kind == RoeViolationKind.LineObstructed || kind == RoeViolationKind.StrayHit;

        /// <summary>Drops shots older than the window, adds this one and tells whether the limit is now passed.</summary>
        public static bool CountExplosive(List<int> ticks, int now, int window, int limit)
        {
            ticks.RemoveAll(tick => now - tick >= window);
            ticks.Add(now);
            return limit > 0 && ticks.Count > limit;
        }

        public static void ApplyDamage(RoeCasualty casualty, float amount, bool byPlayer, bool incapacitated)
        {
            RoeHarm harm = incapacitated ? RoeHarm.Incapacitated : RoeHarm.Wounded;
            if (byPlayer)
            {
                casualty.playerDamage += Math.Max(0f, amount);
                if (harm > casualty.harm) casualty.harm = harm;
            }
            else
            {
                casualty.otherDamage += Math.Max(0f, amount);
                if (harm > casualty.otherHarm) casualty.otherHarm = harm;
            }
        }

        /// <summary>
        /// Settles a death once. With no known killer (blood loss, infection) it goes to the side that did more damage.
        /// </summary>
        public static void ApplyDeath(RoeCasualty casualty, RoeKiller killer)
        {
            if (casualty.harm == RoeHarm.Killed || casualty.otherHarm == RoeHarm.Killed) return;
            bool player = killer == RoeKiller.Player
                || (killer == RoeKiller.Unknown && casualty.playerDamage > 0f && casualty.playerDamage >= casualty.otherDamage);
            if (player) casualty.harm = RoeHarm.Killed;
            else casualty.otherHarm = RoeHarm.Killed;
        }
    }

    public static class RoeFireLine
    {
        /// <summary>
        /// Whether a person stands on the line from muzzle to target: past the distance at which a round clears
        /// someone beside the shooter, before the target, and within the half width of the line.
        /// </summary>
        public static bool Blocks(Vector2 muzzle, Vector2 target, Vector2 person, float clearDistance, float halfWidth)
        {
            Vector2 line = target - muzzle;
            float length = line.Length();
            if (length < 0.01f) return false;
            Vector2 direction = line / length;
            Vector2 offset = person - muzzle;
            float along = Vector2.Dot(offset, direction);
            if (along <= clearDistance || along >= length - 0.5f) return false;
            return Math.Abs(offset.X * direction.Y - offset.Y * direction.X) <= halfWidth;
        }
    }

    public static class RoeForce
    {
        public static RoeForceLevel Classify(float explosionRadius, bool overhead, bool support, float lightExplosiveRadius)
        {
            if (explosionRadius <= 0f) return RoeForceLevel.SmallArms;
            if (overhead || support) return RoeForceLevel.IndirectFire;
            return explosionRadius <= lightExplosiveRadius ? RoeForceLevel.LightExplosive : RoeForceLevel.HeavyExplosive;
        }
    }
}
