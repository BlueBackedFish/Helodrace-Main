using System.Collections.Generic;
using RimWorld;
using Verse;

namespace Helodrace
{
    /// <summary>A job driver that lands visible blows and knows when.</summary>
    public interface IVisibleStrikes
    {
        /// <summary>Ticks since the nearest blow, negative before it; false while there is none to swing for.</summary>
        bool TryGetTicksFromStrike(out int ticks);
    }

    /// <summary>How a kind of special work shows on a Helod while it stands at the job.</summary>
    public sealed class HelodWorkMotionDef : HelodMotionDef
    {
        public List<JobDef> jobs;
        /// <summary>For drivers with IVisibleStrikes, and for crews of a turret, whose shots strike.</summary>
        public HelodStrike strike;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors()) yield return error;
            if (jobs.NullOrEmpty()) yield return "no jobs";
            string problem = strike?.Error();
            if (problem != null) yield return problem;
        }
    }

    /// <summary>Shared by ears, tail, body and face. May be called from parallel pre-draw.</summary>
    public static class HelodWorkMotions
    {
        private static readonly object TableLock = new object();
        // Indexed by JobDef.index; null for ordinary jobs.
        private static HelodWorkMotionDef[] table;

        /// <summary>The special work this pawn is doing right now, or null. Walking to it does not count.</summary>
        public static HelodWorkMotionDef For(Pawn pawn)
        {
            JobDef job = pawn.CurJobDef;
            if (job == null || !HelodRace.IsHelod(pawn)) return null;
            HelodWorkMotionDef[] byJob = table ?? BuildTable();
            HelodWorkMotionDef work = job.index < byJob.Length ? byJob[job.index] : null;
            return work == null || pawn.pather?.MovingNow == true ? null : work;
        }

        /// <summary>The blow or passing moment of the work at this tick; zeroes and null between them.</summary>
        public static void Moment(Pawn pawn, HelodWorkMotionDef work, int now, out float bend, out float ears,
            out bool oneEar, out HelodConditionFace face)
        {
            bend = ears = 0f;
            oneEar = false;
            face = null;
            if (work == null) return;
            if (work.strike != null && TryGetTicksFromStrike(pawn, now, out int ticks))
            {
                bend = work.strike.BendAt(ticks);
                ears = work.strike.EarsAt(ticks);
                face = work.strike.FaceAt(ticks);
                return;
            }
            HelodConditionFaceEvent moment = work.ActiveEvent(now, pawn.thingIDNumber, out float progress);
            if (moment == null) return;
            float beat = moment.BeatAt(progress);
            bend = beat * moment.bend;
            ears = beat * moment.ears;
            oneEar = moment.oneEar;
            face = moment.face;
        }

        private static bool TryGetTicksFromStrike(Pawn pawn, int now, out int ticks)
        {
            if (pawn.jobs?.curDriver is IVisibleStrikes striker) return striker.TryGetTicksFromStrike(out ticks);
            Verb gun = (pawn.CurJob?.targetA.Thing as Building_Turret)?.AttackVerb;
            ticks = gun == null ? 0 : now - gun.LastShotTick;
            return gun != null;
        }

        private static HelodWorkMotionDef[] BuildTable()
        {
            lock (TableLock)
            {
                if (table != null) return table;
                List<JobDef> jobs = DefDatabase<JobDef>.AllDefsListForReading;
                int size = 0;
                for (int i = 0; i < jobs.Count; i++)
                    if (jobs[i].index >= size) size = jobs[i].index + 1;
                var built = new HelodWorkMotionDef[size];
                foreach (HelodWorkMotionDef work in DefDatabase<HelodWorkMotionDef>.AllDefsListForReading)
                    if (work.jobs != null)
                        foreach (JobDef job in work.jobs)
                            if (job != null) built[job.index] = work;
                table = built;
                return built;
            }
        }
    }
}
