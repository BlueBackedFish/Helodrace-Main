using System;
using System.Collections.Generic;

namespace Helodrace.RaidAI
{
    /// <summary>
    /// Turns raid points into complete units. No game types, so the rules can be
    /// checked outside the game.
    /// </summary>
    public static class RaidForcePlanner
    {
        public readonly struct Candidate<T>
        {
            public readonly T Unit;
            public readonly float Cost;
            public readonly int Personnel;
            public Candidate(T unit, float cost, int personnel) { Unit = unit; Cost = cost; Personnel = personnel; }
        }

        public sealed class Plan<T>
        {
            public readonly List<T> Units = new List<T>();
            public float Points, Spent, Support;
            public int Personnel;
        }

        /// <summary>
        /// Repeatedly buys the most expensive complete unit that still fits. A single
        /// overrun of at most <paramref name="tolerance"/> × points is allowed once,
        /// so a raid slightly short of a full squad still gets the squad. Points left
        /// after the last unit become support points; they never buy partial units.
        /// </summary>
        public static Plan<T> Build<T>(IReadOnlyList<Candidate<T>> candidates, float points, float tolerance, int personnelCap)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (float.IsNaN(points) || float.IsInfinity(points)) throw new ArgumentOutOfRangeException(nameof(points));
            var plan = new Plan<T> { Points = Math.Max(0f, points) };
            var order = new List<Candidate<T>>();
            foreach (Candidate<T> candidate in candidates)
                if (candidate.Cost > 0f && candidate.Personnel > 0) order.Add(candidate);
            // Most expensive first; ties keep the given order.
            order.Sort((a, b) => b.Cost.CompareTo(a.Cost));
            float remaining = plan.Points;
            float overrun = plan.Points * Math.Max(0f, tolerance);
            while (true)
            {
                bool bought = false;
                foreach (Candidate<T> candidate in order)
                {
                    if (plan.Personnel + candidate.Personnel > personnelCap) continue;
                    if (candidate.Cost <= remaining)
                    {
                        remaining -= candidate.Cost;
                    }
                    else if (candidate.Cost <= remaining + overrun)
                    {
                        overrun = 0f;
                        remaining = 0f;
                    }
                    else continue;
                    plan.Units.Add(candidate.Unit);
                    plan.Spent += candidate.Cost;
                    plan.Personnel += candidate.Personnel;
                    bought = true;
                    break;
                }
                if (!bought || remaining <= 0f) break;
            }
            plan.Support = remaining;
            return plan;
        }

        /// <summary>The fewest points that still buy the cheapest unit.</summary>
        public static float MinimumPoints<T>(IReadOnlyList<Candidate<T>> candidates, float tolerance)
        {
            float cheapest = float.MaxValue;
            foreach (Candidate<T> candidate in candidates)
                if (candidate.Cost > 0f && candidate.Personnel > 0) cheapest = Math.Min(cheapest, candidate.Cost);
            return cheapest == float.MaxValue ? 0f : cheapest / (1f + Math.Max(0f, tolerance));
        }
    }
}
