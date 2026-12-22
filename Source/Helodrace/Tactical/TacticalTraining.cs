using RimWorld;
using Verse;

namespace Helodrace.Tactical
{
    [DefOf]
    public static class TacticalTrainingDefOf
    {
        public static HediffDef HD_CQBTraining_LOW;
        public static HediffDef HD_CQBTraining_HIGH;
        public static HediffDef HD_TCCCTraining_LOW;
        public static HediffDef HD_TCCCTraining_HIGH;
        static TacticalTrainingDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(TacticalTrainingDefOf));
    }

    public static class TacticalTraining
    {
        private static bool Has(Pawn pawn, HediffDef def) => pawn?.health?.hediffSet?.HasHediff(def) == true;

        public static bool HasCqbLow(Pawn pawn) => Has(pawn, TacticalTrainingDefOf.HD_CQBTraining_LOW) || HasCqbHigh(pawn);
        public static bool HasCqbHigh(Pawn pawn) => Has(pawn, TacticalTrainingDefOf.HD_CQBTraining_HIGH);
        public static bool HasTcccLow(Pawn pawn) => Has(pawn, TacticalTrainingDefOf.HD_TCCCTraining_LOW) || HasTcccHigh(pawn);
        public static bool HasTcccHigh(Pawn pawn) => Has(pawn, TacticalTrainingDefOf.HD_TCCCTraining_HIGH);
    }
}
