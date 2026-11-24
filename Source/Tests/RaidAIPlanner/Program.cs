using System;
using System.Collections.Generic;
using Helodrace.RaidAI;

// Point-to-unit rules of the doctrine raid AI, with the real unit costs.
static class Program
{
    static int failures;
    static void Check(bool ok, string text) { Console.WriteLine((ok ? "PASS: " : "FAIL: ") + text); if (!ok) failures++; }
    static RaidForcePlanner.Candidate<string> C(string n, float cost, int people) => new(n, cost, people);

    static int Main()
    {
        var low = new List<RaidForcePlanner.Candidate<string>> { C("squad", 1000, 12), C("platoon", 3400, 41) };
        var high = new List<RaidForcePlanner.Candidate<string>> { C("squad", 1960, 12), C("platoon", 6500, 40) };
        const float tol = 0.1f;

        var p = RaidForcePlanner.Build(low, 1500, tol, 41);
        Check(p.Units.Count == 1 && p.Units[0] == "squad" && p.Support == 500, "1500pt 1945: one squad, 500 support");
        p = RaidForcePlanner.Build(low, 950, tol, 41);
        Check(p.Units.Count == 1 && p.Spent == 1000 && p.Support == 0, "950pt 1945: overrun buys one squad, no support");
        p = RaidForcePlanner.Build(low, 900, tol, 41);
        Check(p.Units.Count == 0 && p.Support == 900, "900pt 1945: no partial squad, all support");
        p = RaidForcePlanner.Build(low, 3200, tol, 41);
        Check(p.Units.Count == 1 && p.Units[0] == "platoon" && p.Support == 0, "3200pt 1945: overrun buys the platoon");
        p = RaidForcePlanner.Build(low, 3000, tol, 41);
        Check(p.Units.Count == 3 && p.Units.TrueForAll(u => u == "squad") && p.Personnel == 36, "3000pt 1945: three squads (36)");
        p = RaidForcePlanner.Build(low, 9000, tol, 41);
        Check(p.Units.Count == 1 && p.Units[0] == "platoon" && p.Support == 5600, "9000pt 1945 one-platoon cap: platoon + 5600 support");
        p = RaidForcePlanner.Build(low, 9000, tol, int.MaxValue);
        Check(p.Units.Count == 5 && p.Personnel == 41 * 2 + 36 && p.Support == 0, "9000pt 1945 no cap: 2 platoons + 3 squads (last by the one-time overrun)");
        p = RaidForcePlanner.Build(low, 1000 * 4.5f, tol, 41);
        Check(p.Units.Count == 1 && p.Units[0] == "platoon", "4500pt 1945 cap: platoon first");

        p = RaidForcePlanner.Build(high, 2000, tol, 40);
        Check(p.Units.Count == 1 && p.Units[0] == "squad" && Math.Abs(p.Support - 40) < 0.01f, "2000pt modern: squad + 40 support");
        p = RaidForcePlanner.Build(high, 1800, tol, 40);
        Check(p.Units.Count == 1 && p.Support == 0, "1800pt modern: overrun buys squad");
        p = RaidForcePlanner.Build(high, 5000, tol, 40);
        Check(p.Units.Count == 2 && p.Personnel == 24 && Math.Abs(p.Support - 1080) < 0.01f, "5000pt modern: two squads + 1080 support");
        p = RaidForcePlanner.Build(high, 20000, tol, 40);
        Check(p.Units.Count == 1 && p.Units[0] == "platoon" && p.Support == 13500, "20000pt modern cap: platoon + 13500 support");

        Check(Math.Abs(RaidForcePlanner.MinimumPoints(low, tol) - 1000 / 1.1f) < 0.01f, "1945 minimum points = squad / 1.1");
        Check(Math.Abs(RaidForcePlanner.MinimumPoints(high, tol) - 1960 / 1.1f) < 0.01f, "modern minimum points = squad / 1.1");
        p = RaidForcePlanner.Build(low, RaidForcePlanner.MinimumPoints(low, tol), tol, 41);
        Check(p.Units.Count == 1, "minimum points always buy one unit");
        p = RaidForcePlanner.Build(low, 0, tol, 41);
        Check(p.Units.Count == 0 && p.Support == 0, "0pt: nothing");
        Console.WriteLine(failures == 0 ? "COMPLETE" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
