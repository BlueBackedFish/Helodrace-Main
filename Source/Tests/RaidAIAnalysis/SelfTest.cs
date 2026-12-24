namespace Helodrace.Tests.RaidAIAnalysis;

/// <summary>Made-up movement for every detector: what must be found, and the look-alikes that must not.</summary>
public static class SelfTest
{
    private static int failed;

    public static int Run()
    {
        Check("path-stuck", Walker(s => { s.x = 5; s.moving = true; s.job = "Goto"; s.order = "Advance"; s.fx = 40; s.fz = 0; }), "path-stuck");
        Check("order-ignored", Walker(s => { s.x = 5; s.job = "Wait_Combat"; s.order = "Advance"; s.fx = 40; s.fz = 0; s.radius = 3; }), "order-ignored");
        Check("arrived is not ignored", Walker(s => { s.x = 5; s.job = "Wait_Combat"; s.order = "Advance"; s.fx = 6; s.fz = 0; s.radius = 3; }), "at-focus-idle");
        Check("no order", Walker(s => { s.x = 5; s.job = "Wait_Wander"; s.order = "None"; }), "no-order-idle");
        Check("no job", Walker(s => { s.x = 5; s.job = "-"; }), "no-job");
        Check("short hold is fine", Walker(s => { s.x = 5; s.job = "Wait_Combat"; s.order = "Hold"; s.fx = 5; s.fz = 0; }, 500));
        Check("long hold", Walker(s => { s.x = 5; s.job = "Wait_Combat"; s.order = "Hold"; s.fx = 5; s.fz = 0; }), "long-hold");
        Check("aiming is not idle", Walker(s => { s.x = 5; s.job = "Wait_Combat"; s.order = "Advance"; s.fx = 40; s.fz = 0; s.stance = "Stance_Warmup"; }));
        Check("downed is not idle", Walker(s => { s.x = 5; s.job = "-"; s.down = true; }));
        Check("pinned in cover", Walker(s => { s.x = 5; s.job = "Wait_Combat"; s.order = "Advance"; s.fx = 40; s.fz = 0; s.suppression = 0.8f; s.cover = 0.5f; }));
        Check("drone operator", Walker(s => { s.x = 5; s.job = "Wait_Combat"; s.order = "Hold"; s.fx = 5; s.fz = 0; s.hold = "drone"; }));
        Check("a colonist waits for the player", Walker(s => { s.x = 5; s.job = "Wait_Combat"; }, side: "colonist"));
        Check("steady walk", Walker(s => { s.x = s.rel / 15; s.moving = true; s.job = "Goto"; s.order = "Advance"; s.fx = 90; s.fz = 0; }));
        Check("reversal", Walker(s => { s.x = s.rel < 500 ? s.rel / 15 : 66 - s.rel / 15; s.moving = true; s.job = "Goto"; }), "reversal");
        Check("back and forth", Walker(s => { s.x = 5 + s.rel / 30 % 2; s.moving = true; s.job = "Goto"; }), "back-and-forth");
        Check("stutter", Walker(s => { s.x = s.rel / 60; s.moving = s.rel % 60 < 20; s.job = s.moving ? "Goto" : "Wait_Combat"; s.order = "Advance"; s.fx = 90; s.fz = 0; }), "stutter");

        CaptureLog far = Walker(s => { s.x = 5; s.job = "HD_SledgehammerBreach"; s.order = "Advance"; s.fx = 40; s.fz = 0; });
        far.events.Add(new Event { type = "Job", id = 1, job = "HD_SledgehammerBreach", tx = 30, tz = 0 });
        Check("breaching from afar", far, "target-out-of-reach");
        CaptureLog near = Walker(s => { s.x = 5; s.job = "HD_SledgehammerBreach"; s.order = "Advance"; s.fx = 40; s.fz = 0; });
        near.events.Add(new Event { type = "Job", id = 1, job = "HD_SledgehammerBreach", tx = 6, tz = 0 });
        Check("breaching at the wall", near);

        CaptureLog flip = Walker(s => { s.x = s.rel / 15; s.moving = true; s.job = "Goto"; });
        for (int i = 0; i < 6; i++) flip.events.Add(new Event { type = "Order", id = 1, rel = 100 + i * 50, order = i % 2 == 0 ? "Advance" : "Hold", fx = 30, fz = 0, seq = i });
        Check("order flip", flip, "order-flip");
        CaptureLog bounds = Walker(s => { s.x = s.rel / 15; s.moving = true; s.job = "Goto"; });
        for (int i = 0; i < 6; i++) bounds.events.Add(new Event { type = "Order", id = 1, rel = 100 + i * 50, order = i % 2 == 0 ? "Advance" : "Hold", fx = 30 + i * 6, fz = 0, seq = i });
        Check("bounding forward is not a flip", bounds);
        CaptureLog minds = Walker(s => { s.x = s.rel / 15; s.moving = true; s.job = "Goto"; });
        for (int i = 0; i < 5; i++) minds.events.Add(new Event { type = "Decision", unit = "Squad#1", squad = 1, rel = 100 + i * 100, decision = i % 2 == 0 ? "A" : "B", seq = i });
        Check("decision flip", minds, "decision-flip");
        CaptureLog churn = Walker(s => { s.x = s.rel / 15; s.moving = true; s.job = "Goto"; });
        for (int i = 0; i < 8; i++) churn.events.Add(new Event { type = "Job", id = 1, rel = 100 + i * 10, job = "Goto", old = "Wait", seq = i });
        Check("job churn", churn, "job-churn");

        // Three members of one squad stuck together are one issue.
        CaptureLog squad = new();
        for (int id = 1; id <= 3; id++) Add(squad, id, 1000, "raider", s => { s.x = 5 + s.squad; s.moving = true; s.job = "Goto"; });
        squad.Finish();
        List<Issue> merged = Detectors.Run(squad);
        Assert("a squad stuck together is one issue", merged.Count == 1 && merged[0].pawns.Count == 3, string.Join(",", merged.Select(i => i.kind)));

        CaptureLog lost = new();
        for (int id = 1; id <= 4; id++) { int far0 = id == 4 ? 40 : 0; Add(lost, id, 1000, "raider", s => { s.x = far0 + s.rel / 15; s.moving = true; s.job = "Goto"; }); }
        lost.Finish();
        Assert("straggler", Detectors.Run(lost).Select(i => i.kind + i.pawns[0].id).SequenceEqual(new[] { "straggler4" }), "");

        CaptureLog time = new() { fps = 24, frameInterval = 5 };
        time.clock.AddRange(new[] { (0, 0.0), (120, 1.0), (240, 2.0) });
        Assert("video time", Math.Abs(time.VideoSec(180) - 1.5) < 0.01, time.VideoSec(180).ToString());

        Console.WriteLine(failed == 0 ? "PASS" : $"FAIL {failed}");
        return failed == 0 ? 0 : 1;
    }

    private static void Add(CaptureLog log, int id, int ticks, string side, Action<Sample> at)
    {
        PawnTrack p = log.Pawn(id);
        p.name = "P" + id; p.side = side;
        for (int rel = 0; rel <= ticks; rel += CaptureLog.SampleTicks)
        {
            var s = new Sample { rel = rel, squad = 1, stance = "Stance_Mobile" };
            at(s);
            p.samples.Add(s);
        }
    }

    private static CaptureLog Walker(Action<Sample> at, int ticks = 1000, string side = "raider")
    {
        var log = new CaptureLog();
        Add(log, 1, ticks, side, at);
        return log;
    }

    private static void Check(string name, CaptureLog log, params string[] expected)
    {
        log.Finish();
        string[] kinds = Detectors.Run(log).Select(i => i.kind).Distinct().OrderBy(k => k).ToArray();
        Assert(name, kinds.SequenceEqual(expected.OrderBy(k => k)), $"expected [{string.Join(",", expected)}], found [{string.Join(",", kinds)}]");
    }

    private static void Assert(string name, bool ok, string detail)
    {
        if (!ok) failed++;
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}{(ok ? "" : ": " + detail)}");
    }
}
