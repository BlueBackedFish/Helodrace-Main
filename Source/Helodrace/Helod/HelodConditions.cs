using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using LudeonTK;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>Something that shows on a Helod's ears, tail, face and body. Purely cosmetic: it never changes stats.</summary>
    public abstract class HelodMotionDef : Def
    {
        public AppendageModifier appendages;
        public BodyModifier body;
        public HelodConditionFace face;
        /// <summary>The first active event is drawn over the face.</summary>
        public List<HelodConditionFaceEvent> faceEvents;

        public bool HasFace => face != null || !faceEvents.NullOrEmpty();

        /// <summary>The passing moment this pawn is in, or null, and how far through it is (0..1).</summary>
        public HelodConditionFaceEvent ActiveEvent(int tick, int seed, out float progress)
        {
            if (faceEvents != null)
                for (int i = 0; i < faceEvents.Count; i++)
                {
                    progress = faceEvents[i].ProgressAt(tick, seed, i);
                    if (progress >= 0f) return faceEvents[i];
                }
            progress = -1f;
            return null;
        }

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            string problem = appendages?.Error();
            if (problem != null) yield return problem;
            problem = body?.Error();
            if (problem != null) yield return problem;
            if (faceEvents == null) yield break;
            foreach (HelodConditionFaceEvent faceEvent in faceEvents)
            {
                problem = faceEvent.Error();
                if (problem != null) yield return problem;
            }
        }
    }

    /// <summary>A visible phase of a disease or drug. Within a slot the highest priority match wins.</summary>
    public sealed class HelodConditionDef : HelodMotionDef
    {
        public HelodConditionSlot slot;
        public List<HediffDef> hediffs;
        public HelodConditionCriteria criteria = new HelodConditionCriteria();
        /// <summary>When set, the pawn must also be in one of these mental states.</summary>
        public List<MentalStateDef> mentalStates;
        /// <summary>When set, this need must also be below maxNeedLevel (0..1).</summary>
        public NeedDef need;
        public float maxNeedLevel = 1f;
        /// <summary>Also decides whether the disease or the drug sets the face.</summary>
        public int priority;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (hediffs.NullOrEmpty()) yield return "no hediffs";
            string problem = criteria == null ? "criteria is null" : criteria.Error();
            if (problem != null) yield return problem;
            if (need == null && maxNeedLevel != 1f) yield return "maxNeedLevel without a need";
        }
    }

    /// <summary>
    /// The one place that decides which conditions a Helod shows, so ears, face and body agree.
    /// May be called from parallel pre-draw.
    /// </summary>
    public static class HelodConditions
    {
        private const int IntervalTicks = 15;

        private sealed class State
        {
            public int Tick = int.MinValue;
            public HelodConditionDef Disease, Drug;
        }

        private static readonly ConditionalWeakTable<Pawn, State> States = new ConditionalWeakTable<Pawn, State>();
        private static readonly ConditionalWeakTable<Pawn, State>.CreateValueCallback NewState = _ => new State();
        private static readonly object TableLock = new object();
        // Indexed by HediffDef.index; null where no condition uses the hediff.
        private static HelodConditionDef[][] table;

        public static void Get(Pawn pawn, out HelodConditionDef disease, out HelodConditionDef drug)
        {
            disease = drug = null;
            if (pawn == null || pawn.Dead || !HelodRace.IsHelod(pawn)) return;
            int now = Find.TickManager?.TicksGame ?? 0;
            State state = States.GetValue(pawn, NewState);
            lock (state)
            {
                // The second test covers an earlier save loaded in the same session.
                if (state.Tick == int.MinValue || now < state.Tick || now - state.Tick >= IntervalTicks)
                {
                    Evaluate(pawn, state);
                    state.Tick = now;
                }
                disease = state.Disease;
                drug = state.Drug;
            }
        }

        /// <summary>The condition whose expression the face shows, or null.</summary>
        public static HelodConditionDef FaceFor(Pawn pawn)
        {
            Get(pawn, out HelodConditionDef disease, out HelodConditionDef drug);
            return Leading(disease, drug);
        }

        /// <summary>Which of the two sets the face, and with it the passing moments of face, ears and body.</summary>
        internal static HelodConditionDef Leading(HelodConditionDef disease, HelodConditionDef drug)
        {
            if (disease != null && !disease.HasFace) disease = null;
            if (drug != null && !drug.HasFace) drug = null;
            if (disease == null || drug == null) return disease ?? drug;
            return disease.priority >= drug.priority ? disease : drug;
        }

        private static void Evaluate(Pawn pawn, State state)
        {
            state.Disease = state.Drug = null;
            List<Hediff> hediffs = pawn.health?.hediffSet?.hediffs;
            if (hediffs == null) return;
            HelodConditionDef[][] byHediff = table ?? BuildTable();
            MentalStateDef mental = pawn.MentalStateDef;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff hediff = hediffs[i];
                // Undiscovered illnesses must not give themselves away.
                if (hediff.def.index >= byHediff.Length || !hediff.Visible) continue;
                HelodConditionDef[] candidates = byHediff[hediff.def.index];
                if (candidates == null) continue;
                for (int c = 0; c < candidates.Length; c++)
                {
                    HelodConditionDef candidate = candidates[c];
                    if (!candidate.criteria.Matches(hediff.CurStageIndex, hediff.Severity, hediff.ageTicks)) continue;
                    if (candidate.mentalStates != null && (mental == null || !candidate.mentalStates.Contains(mental))) continue;
                    if (candidate.need != null && !(pawn.needs?.TryGetNeed(candidate.need)?.CurLevelPercentage < candidate.maxNeedLevel)) continue;
                    if (candidate.slot == HelodConditionSlot.Disease) state.Disease = Higher(state.Disease, candidate);
                    else state.Drug = Higher(state.Drug, candidate);
                }
            }
        }

        // Def order breaks ties, so the result does not depend on the order of the hediffs.
        private static HelodConditionDef Higher(HelodConditionDef a, HelodConditionDef b)
        {
            if (a == null) return b;
            if (a.priority != b.priority) return a.priority > b.priority ? a : b;
            return a.index <= b.index ? a : b;
        }

        private static HelodConditionDef[][] BuildTable()
        {
            lock (TableLock)
            {
                if (table != null) return table;
                List<HediffDef> hediffs = DefDatabase<HediffDef>.AllDefsListForReading;
                int size = 0;
                for (int i = 0; i < hediffs.Count; i++)
                    if (hediffs[i].index >= size) size = hediffs[i].index + 1;
                var lists = new List<HelodConditionDef>[size];
                foreach (HelodConditionDef condition in DefDatabase<HelodConditionDef>.AllDefsListForReading)
                {
                    if (condition.hediffs == null || condition.criteria == null) continue;
                    foreach (HediffDef hediff in condition.hediffs)
                        if (hediff != null) (lists[hediff.index] ??= new List<HelodConditionDef>()).Add(condition);
                }
                var built = new HelodConditionDef[size][];
                for (int i = 0; i < size; i++) built[i] = lists[i]?.ToArray();
                table = built;
                return built;
            }
        }

        [DebugAction("Helodrace", "Log visible condition of selected Helods", allowedGameStates = AllowedGameStates.PlayingOnMap)]
        private static void LogSelected()
        {
            var text = new StringBuilder();
            foreach (object selected in Find.Selector.SelectedObjects)
            {
                if (!(selected is Pawn pawn) || !HelodRace.IsHelod(pawn)) continue;
                Get(pawn, out HelodConditionDef disease, out HelodConditionDef drug);
                text.AppendLine(pawn.LabelShort + ": mood " + HelodAppendageAnimation.CurrentMood(pawn)
                    + ", job " + (pawn.CurJobDef?.defName ?? "none")
                    + ", disease " + (disease?.defName ?? "none") + ", drug " + (drug?.defName ?? "none"));
            }
            Log.Message(text.Length == 0 ? "No Helod selected." : text.ToString().TrimEnd());
        }
    }
}
