namespace Helodrace.Tests.RaidAIAnalysis;

/// <summary>One suspicious stretch of one squad (or of one pawn without a squad).</summary>
public sealed class Issue
{
    public string kind, detail = "";
    public int start, end, squad = -1, x, z, pawnTicks, hits;
    public float cover;
    public readonly List<PawnTrack> pawns = new();
    public string order = "-", job = "-", signature = "", orderBy = "";
    public double score;
    public readonly List<string> why = new();
    public string resolved = "";
    public bool? onScreen;
}

/// <summary>Finds pawns that stop or move unnaturally. Thresholds are in ticks (60 = one second) and cells.</summary>
public static class Detectors
{
    public const int PathStuck = 90, NoJob = 90, OrderIgnored = 120, NoOrder = 180, AtFocus = 240, LongHold = 600;
    public const int QuietAfterShot = 120, MergeGap = 60;
    // SuppressionService.PinnedLevel.
    public const float Pinned = 0.7f;

    // How strongly each kind points at a fault, times pawn-seconds.
    public static readonly Dictionary<string, (double weight, string name)> Kinds = new()
    {
        ["path-stuck"] = (3, "경로가 있는데 제자리"),
        ["no-job"] = (3, "할 일 없이 정지"),
        ["order-ignored"] = (3, "이동 명령을 받고도 정지"),
        ["target-out-of-reach"] = (3, "대상에서 떨어진 채 공격·돌파 작업으로 정지"),
        ["no-order-idle"] = (2, "명령 없이 정지"),
        ["at-focus-idle"] = (1.5, "목표 도착 뒤 다음 명령 없이 정지"),
        ["long-hold"] = (0.5, "장시간 대기·지원"),
        ["back-and-forth"] = (3, "같은 칸 왕복"),
        ["reversal"] = (2, "가던 길을 되돌아감"),
        ["stutter"] = (2, "가다 서다 반복"),
        ["order-flip"] = (2, "명령이 되풀이해 뒤집힘"),
        ["decision-flip"] = (2, "분대 판단이 되풀이해 뒤집힘"),
        ["job-churn"] = (2, "짧은 시간에 작업 반복 교체"),
        ["straggler"] = (1, "분대에서 떨어짐")
    };

    private static readonly HashSet<string> Idle = new()
    {
        "-", "Goto", "GotoWander", "Wait", "Wait_Combat", "Wait_Wander", "Wait_MaintainPosture", "Wait_AsleepDormancy", "AttackStatic"
    };
    private static readonly HashSet<string> Contact = new() { "AttackMelee", "Mine", "HD_SledgehammerBreach" };

    public static List<Issue> Run(CaptureLog log)
    {
        var found = new List<Issue>();
        foreach (PawnTrack p in log.Fighters)
        {
            Stalls(log, p, found);
            Oscillation(p, found);
            Reversals(p, found);
            Stutter(p, found);
            JobChurn(p, found);
            if (p.side == "raider") OrderFlips(p, found);
        }
        Stragglers(log, found);
        List<Issue> merged = Merge(found);
        DecisionFlips(log, merged);
        foreach (Issue i in merged) Explain(log, i);
        return merged.OrderByDescending(i => i.score).ToList();
    }

    private static double Dist(double ax, double az, double bx, double bz) => Math.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private static Issue New(string kind, PawnTrack p, int start, int end, int x, int z, string order, string job)
    {
        var i = new Issue { kind = kind, squad = p.squad, start = start, end = end, x = x, z = z, pawnTicks = Math.Max(1, end - start), order = order, job = job };
        i.pawns.Add(p);
        return i;
    }

    // ---- Standing still ----

    /// <summary>Why a pawn standing in this sample is not doing anything useful, or null when it is.</summary>
    private static string StallCause(PawnTrack p, Sample s, bool still, int lastShot, Event job)
    {
        if (!still || !s.alive || s.down) return null;
        if (s.stance is "Stance_Warmup" or "Stance_Cooldown" || s.rel - lastShot < QuietAfterShot) return null;
        if (s.moving) return "path-stuck";
        if (Contact.Contains(s.job))
            return job != null && job.job == s.job && job.tx >= 0 && Dist(s.x, s.z, job.tx, job.tz) > 3 ? "target-out-of-reach" : null;
        if (!Idle.Contains(s.job)) return null;
        if (s.job == "-") return "no-job";
        // Where a colonist waits is the player's choice.
        if (p.side != "raider") return null;
        // A drone operator at his post and a pawn pinned down in cover stand there by design.
        if (s.hold == "drone" || s.suppression >= Pinned && s.cover >= 0.2f) return null;
        if (s.order is "Hold" or "Support" || s.hold != "") return "long-hold";
        if (s.order is "Advance" or "Move" or "Withdraw")
            return s.fx >= 0 && Dist(s.x, s.z, s.fx, s.fz) > Math.Max(s.radius, 3f) + 1.5f ? "order-ignored" : "at-focus-idle";
        return "no-order-idle";
    }

    private static int Threshold(string cause) => cause switch
    {
        "path-stuck" => PathStuck, "no-job" => NoJob, "order-ignored" => OrderIgnored, "target-out-of-reach" => OrderIgnored,
        "no-order-idle" => NoOrder, "at-focus-idle" => AtFocus, _ => LongHold
    };

    private static void Stalls(CaptureLog log, PawnTrack p, List<Issue> found)
    {
        List<Event> shots = p.events.Where(e => e.type == "Shot").ToList(), jobs = p.events.Where(e => e.type == "Job").ToList();
        int shot = 0, job = -1, lastShot = -99999;
        string cause = null;
        int from = 0, move = 0;
        for (int i = 0; i <= p.samples.Count; i++)
        {
            string now = null;
            if (i < p.samples.Count && i > 0)
            {
                Sample s = p.samples[i];
                while (shot < shots.Count && shots[shot].rel <= s.rel) lastShot = shots[shot++].rel;
                while (job + 1 < jobs.Count && jobs[job + 1].rel <= s.rel) job++;
                // Any cell change since the last sample, also one that came back, is movement.
                bool moved = false;
                while (move < p.moves.Count && p.moves[move].rel <= s.rel) { if (p.moves[move].rel > p.samples[i - 1].rel) moved = true; move++; }
                now = StallCause(p, s, !moved, lastShot, job >= 0 ? jobs[job] : null);
            }
            if (now == cause) continue;
            if (cause != null)
            {
                Sample a = p.samples[from], b = p.samples[i - 1];
                if (b.rel - a.rel >= Threshold(cause))
                {
                    Sample mid = p.samples[(from + i - 1) / 2];
                    Issue issue = New(cause, p, a.rel, b.rel, a.x, a.z, mid.order, mid.job);
                    issue.cover = p.samples.Skip(from).Take(i - from).Average(s => s.cover);
                    if (cause == "path-stuck" && p.samples.Skip(from).Take(i - from).Count(s => s.blocked) * 2 > i - from) issue.detail = "앞 칸을 다른 폰이 막음";
                    if (cause == "long-hold" && mid.hold != "") issue.detail = mid.hold + " 정지";
                    found.Add(issue);
                }
            }
            cause = now;
            from = i;
        }
    }

    // ---- Moving back and forth ----

    public const int OscillationWindow = 240, OscillationReturns = 3;

    /// <summary>A pawn that steps back into the cell it just left, several times over.</summary>
    private static void Oscillation(PawnTrack p, List<Issue> found)
    {
        var returns = new List<int>();
        for (int i = 2; i < p.moves.Count; i++)
            if (p.moves[i].x == p.moves[i - 2].x && p.moves[i].z == p.moves[i - 2].z && p.moves[i].rel - p.moves[i - 2].rel <= OscillationWindow) returns.Add(i);
        for (int i = 0; i < returns.Count;)
        {
            int j = i;
            while (j + 1 < returns.Count && p.moves[returns[j + 1]].rel - p.moves[returns[j]].rel <= OscillationWindow) j++;
            if (j - i + 1 >= OscillationReturns)
            {
                var a = p.moves[returns[i] - 2]; var b = p.moves[returns[j]];
                Sample s = At(p, a.rel);
                Issue issue = New("back-and-forth", p, a.rel, b.rel, a.x, a.z, s?.order ?? "-", s?.job ?? "-");
                issue.detail = $"{j - i + 1}회 되돌아옴";
                found.Add(issue);
            }
            i = j + 1;
        }
    }

    public const int LegTicks = 90, ReversalRepeat = 240;
    public const double LegCells = 4, ReversalCosine = -0.7;

    /// <summary>Walking 4+ cells in 90 ticks and then 4+ cells back.</summary>
    private static void Reversals(PawnTrack p, List<Issue> found)
    {
        int last = -99999;
        for (int i = 9; i + 9 < p.samples.Count; i++)
        {
            Sample a = p.samples[i - 9], m = p.samples[i], b = p.samples[i + 9];
            if (!a.alive || !m.alive || !b.alive || a.down || m.down || b.down || m.rel - last < ReversalRepeat) continue;
            double ax = m.x - a.x, az = m.z - a.z, bx = b.x - m.x, bz = b.z - m.z, la = Math.Sqrt(ax * ax + az * az), lb = Math.Sqrt(bx * bx + bz * bz);
            if (la < LegCells || lb < LegCells || (ax * bx + az * bz) / (la * lb) > ReversalCosine) continue;
            last = m.rel;
            Issue issue = New("reversal", p, a.rel, b.rel, m.x, m.z, m.order, m.job);
            issue.detail = $"({a.x},{a.z})→({m.x},{m.z})→({b.x},{b.z})";
            found.Add(issue);
        }
    }

    public const int StutterStop = 20, StutterStopMax = 119, StutterWindow = 480, StutterStops = 4;

    /// <summary>Short halts of 20 to 119 ticks between steps, several in a row, without a shot.</summary>
    private static void Stutter(PawnTrack p, List<Issue> found)
    {
        List<int> shots = p.events.Where(e => e.type is "Shot" or "Hit").Select(e => e.rel).ToList();
        var stops = new List<(int from, int to)>();
        for (int i = 1; i < p.moves.Count; i++)
        {
            int from = p.moves[i - 1].rel, to = p.moves[i].rel, halted = 0;
            if (to - from < StutterStop + 10 || to - from > StutterStopMax + 20) continue;
            foreach (Sample s in p.samples) if (s.rel >= from && s.rel <= to && !s.moving && !s.down && Idle.Contains(s.job) && s.stance == "Stance_Mobile") halted += CaptureLog.SampleTicks;
            if (halted >= StutterStop && !shots.Any(t => t >= from - 60 && t <= to)) stops.Add((from, to));
        }
        for (int i = 0; i < stops.Count;)
        {
            int j = i;
            while (j + 1 < stops.Count && stops[j + 1].from - stops[Math.Max(i, j + 2 - StutterStops)].from <= StutterWindow) j++;
            if (j - i + 1 >= StutterStops)
            {
                Sample s = At(p, stops[i].from);
                Issue issue = New("stutter", p, stops[i].from, stops[j].to, s?.x ?? 0, s?.z ?? 0, s?.order ?? "-", s?.job ?? "-");
                issue.detail = $"짧은 정지 {j - i + 1}회";
                found.Add(issue);
            }
            i = j + 1;
        }
    }

    // ---- Changing its mind ----

    public const int FlipWindow = 360;

    private static bool SameOrder(Event a, Event b) => a.order == b.order && (a.order == "None" || Dist(a.fx, a.fz, b.fx, b.fz) <= 3);

    /// <summary>Orders A, B, A, B: the same two orders taking turns.</summary>
    private static void OrderFlips(PawnTrack p, List<Issue> found)
    {
        List<Event> orders = p.events.Where(e => e.type == "Order").ToList();
        for (int i = 0; i + 3 < orders.Count; i++)
        {
            if (SameOrder(orders[i], orders[i + 1]) || !SameOrder(orders[i], orders[i + 2]) || !SameOrder(orders[i + 1], orders[i + 3])
                || orders[i + 3].rel - orders[i].rel > FlipWindow) continue;
            int j = i + 3;
            while (j + 1 < orders.Count && SameOrder(orders[j - 1], orders[j + 1]) && orders[j + 1].rel - orders[j - 2].rel <= FlipWindow) j++;
            Sample s = At(p, orders[i].rel);
            Issue issue = New("order-flip", p, orders[i].rel, orders[j].rel, s?.x ?? 0, s?.z ?? 0, orders[i].order, s?.job ?? "-");
            issue.detail = $"{orders[i].order}↔{orders[i + 1].order} {j - i + 1}회 ({Short(orders[i].by)} / {Short(orders[i + 1].by)})";
            found.Add(issue);
            i = j;
        }
    }

    public const int DecisionWindow = 900;

    private static void DecisionFlips(CaptureLog log, List<Issue> merged)
    {
        foreach (var unit in log.events.Where(e => e.type == "Decision").GroupBy(e => e.unit))
        {
            // The same decision repeated is not a change of mind.
            var d = new List<Event>();
            foreach (Event e in unit) if (d.Count == 0 || d[^1].decision != e.decision) d.Add(e);
            for (int i = 0; i + 3 < d.Count; i++)
            {
                if (d[i].decision != d[i + 2].decision || d[i + 1].decision != d[i + 3].decision || d[i + 3].rel - d[i].rel > DecisionWindow) continue;
                int j = i + 3;
                while (j + 1 < d.Count && d[j + 1].decision == d[j - 1].decision && d[j + 1].rel - d[j - 2].rel <= DecisionWindow) j++;
                var issue = new Issue
                {
                    kind = "decision-flip", start = d[i].rel, end = d[j].rel, squad = d[i].squad, pawnTicks = d[j].rel - d[i].rel + 1,
                    detail = $"{unit.Key}: `{d[i].decision}`↔`{d[i + 1].decision}` {j - i + 1}회"
                };
                Sample at = null;
                foreach (PawnTrack p in log.Fighters)
                    if (p.side == "raider" && p.squad == d[i].squad && At(p, d[i].rel) is { alive: true, down: false } s) { issue.pawns.Add(p); at ??= s; }
                if (at != null) { issue.x = at.x; issue.z = at.z; }
                merged.Add(issue);
                i = j;
            }
        }
    }

    public const int ChurnWindow = 120, ChurnStarts = 6;

    private static void JobChurn(PawnTrack p, List<Issue> found)
    {
        // One combat wait after another is holding, not churning.
        List<Event> jobs = p.events.Where(e => e.type == "Job" && !(e.job == "Wait_Combat" && e.old == "Wait_Combat")).ToList();
        for (int i = 0; i + ChurnStarts <= jobs.Count; i++)
        {
            if (jobs[i + ChurnStarts - 1].rel - jobs[i].rel > ChurnWindow) continue;
            int j = i + ChurnStarts - 1;
            while (j + 1 < jobs.Count && jobs[j + 1].rel - jobs[j + 2 - ChurnStarts].rel <= ChurnWindow) j++;
            Sample s = At(p, jobs[i].rel);
            Issue issue = New("job-churn", p, jobs[i].rel, jobs[j].rel, s?.x ?? 0, s?.z ?? 0, s?.order ?? "-", jobs[i].job);
            issue.detail = $"작업 시작 {j - i + 1}회: " + string.Join(", ", jobs.Skip(i).Take(j - i + 1).GroupBy(e => e.job).OrderByDescending(g => g.Count()).Take(3).Select(g => $"{g.Key}×{g.Count()}"));
            found.Add(issue);
            i = j;
        }
    }

    public const double StragglerCells = 25;
    public const int StragglerTicks = 300;

    /// <summary>Far from the middle (median) of the squad for a while; a drone operator at his post is meant to be.</summary>
    private static void Stragglers(CaptureLog log, List<Issue> found)
    {
        foreach (var squad in log.Fighters.Where(p => p.side == "raider" && p.squad >= 0).GroupBy(p => p.squad))
        {
            var centers = new Dictionary<int, (double x, double z)>();
            foreach (var g in squad.SelectMany(p => p.samples).Where(s => s.alive && !s.down).GroupBy(s => s.rel))
            {
                List<Sample> list = g.ToList();
                if (list.Count >= 3) centers[g.Key] = (Median(list.Select(s => s.x)), Median(list.Select(s => s.z)));
            }
            foreach (PawnTrack p in squad)
            {
                Sample from = null, prev = null;
                double far = 0;
                foreach (Sample s in p.samples.Append(null))
                {
                    double d = s != null && s.alive && !s.down && s.hold != "drone" && centers.TryGetValue(s.rel, out var c) ? Dist(s.x, s.z, c.x, c.z) : 0;
                    if (d > StragglerCells) { from ??= s; far = Math.Max(far, d); }
                    else if (from != null)
                    {
                        if (prev.rel - from.rel >= StragglerTicks)
                        {
                            Issue issue = New("straggler", p, from.rel, prev.rel, from.x, from.z, from.order, from.job);
                            issue.detail = $"최대 {far:0}칸";
                            found.Add(issue);
                        }
                        from = null;
                        far = 0;
                    }
                    prev = s;
                }
            }
        }
    }

    private static double Median(IEnumerable<int> values) { List<int> v = values.OrderBy(x => x).ToList(); return v[v.Count / 2]; }

    // ---- Merging and explaining ----

    /// <summary>The same thing happening to several members of a squad at once is one issue.</summary>
    private static List<Issue> Merge(List<Issue> found)
    {
        var merged = new List<Issue>();
        foreach (Issue i in found.OrderBy(i => i.start))
        {
            Issue into = merged.LastOrDefault(m => m.kind == i.kind && m.squad == i.squad && i.squad >= 0 && m.order == i.order && i.start <= m.end + MergeGap
                && Dist(m.x, m.z, i.x, i.z) <= 20);
            if (into == null) { merged.Add(i); continue; }
            into.end = Math.Max(into.end, i.end);
            into.pawnTicks += i.pawnTicks;
            into.cover = Math.Min(into.cover, i.cover);
            if (into.detail == "") into.detail = i.detail;
            foreach (PawnTrack p in i.pawns) if (!into.pawns.Contains(p)) into.pawns.Add(p);
        }
        return merged;
    }

    public static Sample At(PawnTrack p, int rel) => p.samples.LastOrDefault(s => s.rel <= rel) ?? p.samples.FirstOrDefault();

    /// <summary>The nearest code that decided, without what called it.</summary>
    public static string Short(string by) => string.IsNullOrEmpty(by) ? "?" : by.Split(" < ")[0];

    private static void Explain(CaptureLog log, Issue i)
    {
        var ids = i.pawns.Select(p => p.id).ToHashSet();
        i.hits = log.events.Count(e => e.type == "Hit" && ids.Contains(e.id) && e.rel >= i.start && e.rel <= i.end);
        var (weight, _) = Kinds[i.kind];
        i.score = weight * i.pawnTicks / 60.0 * (1 + i.hits);
        int mid = (i.start + i.end) / 2;
        PawnTrack lead = i.pawns.FirstOrDefault();
        i.onScreen = lead == null ? null : At(lead, mid) is { } at ? log.OnScreen(mid, at.x, at.z) : null;

        Event decision = log.events.LastOrDefault(e => e.type == "Decision" && e.rel <= i.start + 10 && (e.squad == i.squad && i.squad >= 0 || e.unit.StartsWith("Force#") && lead?.side == "raider"));
        if (decision != null) i.why.Add($"직전 판단 t+{decision.rel} `{decision.decision}`{By(decision)}");
        if (lead != null)
        {
            Event order = lead.events.LastOrDefault(e => e.type == "Order" && e.rel <= i.start + 10);
            if (order != null) { i.why.Add($"직전 명령 t+{order.rel} {order.old}→{order.order}{(order.order == "None" ? "" : $"@({order.fx},{order.fz})")}{By(order)}"); i.orderBy = Short(order.by); }
            Event job = lead.events.LastOrDefault(e => e.type == "Job" && e.rel <= i.start + 10);
            if (job != null) i.why.Add($"진행 작업 t+{job.rel} `{job.job}`→{job.target} ({job.giver})");
            Event ended = lead.events.LastOrDefault(e => e.type == "JobEnd" && e.rel <= i.start + 10);
            if (ended != null) i.why.Add($"앞 작업 종료 t+{ended.rel} `{ended.job}` {ended.cond}{By(ended)}");
            int fails = lead.events.Count(e => e.type == "PathFail" && e.rel >= i.start - 10 && e.rel <= i.end);
            if (fails > 0) i.why.Add($"경로 실패 {fails}회");
            string toil = At(lead, mid)?.toil ?? "-";
            if (toil != "-") i.why.Add($"작업 단계 `{toil}`");
            Event after = i.end >= log.endRel - 10 ? null
                : lead.events.FirstOrDefault(e => e.type is "Order" or "Hit" or "Shot" && e.rel >= i.end - 10 && e.rel <= i.end + 20)
                ?? lead.events.FirstOrDefault(e => e.type is "Job" && e.rel >= i.end - 10 && e.rel <= i.end + 20);
            i.resolved = i.end >= log.endRel - 10 ? "녹화 끝까지 계속" : after == null ? "" : after.type switch
            {
                "Order" => $"새 명령 {after.order}{By(after)}", "Hit" => "피격", "Shot" => "사격 시작", _ => $"새 작업 `{after.job}` ({after.giver})"
            };
        }
        // What stays the same when the same fault shows up in another run.
        i.signature = string.Join("|", i.kind, i.order, i.job, i.orderBy);
    }

    private static string By(Event e) => string.IsNullOrEmpty(e.by) ? "" : $" ← {e.by}";
}
