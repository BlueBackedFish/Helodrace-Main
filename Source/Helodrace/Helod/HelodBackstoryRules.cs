using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>
    /// Origin-specific lifecycle rules attached to Helod <see cref="BackstoryDef"/> records:
    /// relativistic travel delay (480-510 years) for Ground cluster arrivals and optional
    /// post-separation cryptosleep aging (+20-260 years within the 300-year margin).
    /// </summary>
    public sealed class HelodBackstoryExtension : DefModExtension
    {
        public bool relativisticGroundOrigin;
        public bool accidentCryptosleepFirstGen;
        public int minBiologicalAge;
    }

    /// <summary>
    /// Somebody who came from Ground as an adult was a child there too. The game rolls the two halves separately, so the
    /// childhood is rolled again when the adulthood turns out to be from Ground.
    /// </summary>
    [HarmonyPatch(typeof(PawnBioAndNameGenerator), nameof(PawnBioAndNameGenerator.FillBackstorySlotShuffled))]
    public static class Patch_HelodGroundChildhood
    {
        public static void Postfix(Pawn pawn, BackstorySlot slot)
        {
            BackstoryDef adulthood = pawn.story.Adulthood;
            if (slot != BackstorySlot.Adulthood || !IsGround(adulthood) || IsGround(pawn.story.Childhood)) return;
            pawn.story.Childhood = DefDatabase<BackstoryDef>.AllDefs.Where(b => b.slot == BackstorySlot.Childhood && b.shuffleable && IsGround(b)
                && !adulthood.requiredWorkTags.OverlapsWithOnAnyWorkType(b.workDisables)).RandomElement();
        }

        public static bool IsGround(BackstoryDef backstory) =>
            backstory?.spawnCategories?.Contains(Patch_HelodBackstoryAge.GroundClusterCategory) == true;
    }

    [HarmonyPatch(typeof(PawnGenerator), nameof(PawnGenerator.GeneratePawn),
        new[] { typeof(PawnGenerationRequest) })]
    public static class Patch_HelodBackstoryAge
    {
        internal const string GroundClusterCategory = "HD_Helod_GroundCluster";
        private const int RelativisticMinYears = 480;
        private const int RelativisticMaxYearsInclusive = 510;
        private const int SeparatedCryptosleepMinYears = 20;
        private const int SeparatedCryptosleepMaxYearsInclusive = 260;
        private const int LocalChronologicalMarginYears = 300;

        public static void Postfix(Pawn __result, PawnGenerationRequest request)
        {
            if (__result == null || !HelodRace.IsHelod(__result) || __result.ageTracker == null
                || __result.story == null || __result.DevelopmentalStage.Newborn())
            {
                return;
            }

            BackstoryDef childhood = __result.story.Childhood;
            BackstoryDef adulthood = __result.story.Adulthood;
            HelodBackstoryExtension childExt = childhood?.GetModExtension<HelodBackstoryExtension>();
            HelodBackstoryExtension adultExt = adulthood?.GetModExtension<HelodBackstoryExtension>();

            int minBio = System.Math.Max(childExt?.minBiologicalAge ?? 0, adultExt?.minBiologicalAge ?? 0);
            if (minBio > 0 && __result.ageTracker.AgeBiologicalYears < minBio)
            {
                __result.ageTracker.AgeBiologicalTicks = (long)minBio * GenDate.TicksPerYear;
            }

            bool isAccidentCryptosleep = (childExt?.accidentCryptosleepFirstGen ?? false)
                || (adultExt?.accidentCryptosleepFirstGen ?? false);
            bool isRelativisticGround = (childExt?.relativisticGroundOrigin ?? false)
                || (adultExt?.relativisticGroundOrigin ?? false)
                || Patch_HelodGroundChildhood.IsGround(childhood)
                || Patch_HelodGroundChildhood.IsGround(adulthood);

            long bioTicks = __result.ageTracker.AgeBiologicalTicks;
            if (isAccidentCryptosleep)
            {
                int transitYears = Rand.RangeInclusive(RelativisticMinYears, RelativisticMaxYearsInclusive);
                int cryoYears = Rand.RangeInclusive(SeparatedCryptosleepMinYears, SeparatedCryptosleepMaxYearsInclusive);
                __result.ageTracker.AgeChronologicalTicks = bioTicks + (long)(transitYears + cryoYears) * GenDate.TicksPerYear;
                return;
            }

            if (isRelativisticGround)
            {
                int transitYears = Rand.RangeInclusive(RelativisticMinYears, RelativisticMaxYearsInclusive);
                __result.ageTracker.AgeChronologicalTicks = bioTicks + (long)transitYears * GenDate.TicksPerYear;
                return;
            }

            // Local generations cannot predate the 300-year settlement margin.
            long maxLocalChrono = bioTicks + (long)LocalChronologicalMarginYears * GenDate.TicksPerYear;
            if (__result.ageTracker.AgeChronologicalTicks > maxLocalChrono)
            {
                __result.ageTracker.AgeChronologicalTicks = maxLocalChrono;
            }
            else if (__result.ageTracker.AgeChronologicalTicks < bioTicks)
            {
                __result.ageTracker.AgeChronologicalTicks = bioTicks;
            }
        }
    }
}
