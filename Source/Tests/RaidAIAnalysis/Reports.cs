using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Helodrace.Tests.RaidAIAnalysis;

public static class Reports
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly UTF8Encoding Utf8 = new(false);

    public const int ClipPadTicks = 90, ClipMaxTicks = 900;

    /// <summary>analysis.md, analysis.json, timeline/*.txt and clips.tsv in the capture folder.</summary>
    public static void Write(CaptureLog log, List<Issue> issues, int maxClips)
    {
        var clips = Clips(log, issues, maxClips);
        File.WriteAllText(Path.Combine(log.dir, "analysis.json"), JsonSerializer.Serialize(issues.Select((i, n) => new
        {
            n = n + 1, i.kind, name = Detectors.Kinds[i.kind].name, i.start, i.end, video = Math.Round(log.VideoSec(i.start), 2), squad = i.squad,
            pawns = i.pawns.Select(p => new { p.id, p.name, p.role }), i.x, i.z, i.order, i.job, i.detail, i.pawnTicks, i.hits, score = Math.Round(i.score, 1),
            i.signature, i.why, i.resolved, i.onScreen, clip = clips.TryGetValue(i, out string c) ? c : null
        }), Json), Utf8);
        File.WriteAllText(Path.Combine(log.dir, "analysis.md"), Markdown(log, issues, clips), Utf8);
        Timelines(log, issues);
    }

    // ffmpeg input: clip file, start second, length.
    private static Dictionary<Issue, string> Clips(CaptureLog log, List<Issue> issues, int max)
    {
        var clips = new Dictionary<Issue, string>();
        var sb = new StringBuilder();
        for (int n = 0; n < issues.Count && clips.Count < max; n++)
        {
            Issue i = issues[n];
            // Nothing to see when the camera looked elsewhere; the replay still shows it.
            if (i.onScreen == false) continue;
            int from = Math.Max(0, i.start - ClipPadTicks), to = Math.Min(log.endRel, Math.Min(i.end, i.start + ClipMaxTicks) + ClipPadTicks);
            double a = log.VideoSec(from), b = log.VideoSec(to);
            if (b - a < 0.2) continue;
            string name = $"{n + 1:00}_{i.kind}_t{i.start}.mp4";
            clips[i] = "clips/" + name;
            sb.Append(name).Append('\t').Append(a.ToString("0.###", CultureInfo.InvariantCulture)).Append('\t').Append((b - a).ToString("0.###", CultureInfo.InvariantCulture)).Append('\n');
        }
        File.WriteAllText(Path.Combine(log.dir, "clips.tsv"), sb.ToString(), Utf8);
        return clips;
    }

    private static string Names(Issue i) => string.Join(", ", i.pawns.Take(4).Select(p => p.name)) + (i.pawns.Count > 4 ? $" 외 {i.pawns.Count - 4}명" : "");

    private static string Markdown(CaptureLog log, List<Issue> issues, Dictionary<Issue, string> clips)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# 전투 움직임 분석").AppendLine();
        sb.AppendLine($"- **기록**: {log.endRel}틱, 영상 {CaptureLog.Time(log.VideoSec(log.endRel))}, 전투원 {log.Fighters.Count()}명, 전체 폰 {log.pawns.Count}명");
        if (log.legacy) sb.AppendLine("- **구형 기록**: 이동 로그·판단 호출 경로·카메라 위치가 없어 원인이 덜 자세하다.");
        sb.AppendLine($"- **의심 구간**: {issues.Count}건").AppendLine();
        sb.AppendLine("| 종류 | 건수 | 폰·초 | 멈춘 동안 피격 |").AppendLine("|---|---|---|---|");
        foreach (var g in issues.GroupBy(i => i.kind).OrderByDescending(g => g.Sum(i => i.score)))
            sb.AppendLine($"| {Detectors.Kinds[g.Key].name} (`{g.Key}`) | {g.Count()} | {g.Sum(i => i.pawnTicks) / 60.0:0} | {g.Sum(i => i.hits)} |");
        sb.AppendLine().AppendLine("## 의심 구간 (점수순)");
        for (int n = 0; n < issues.Count; n++)
        {
            Issue i = issues[n];
            sb.AppendLine().AppendLine($"### {n + 1}. {Detectors.Kinds[i.kind].name} — 영상 {CaptureLog.Time(log.VideoSec(i.start))}~{CaptureLog.Time(log.VideoSec(i.end))}");
            sb.AppendLine($"- **언제**: t+{i.start}..{i.end} ({(i.end - i.start) / 60.0:0.0}초), 점수 {i.score:0}{(i.onScreen == false ? ", **화면 밖** (`replay.html`로 확인)" : "")}");
            sb.AppendLine($"- **누가**: {(i.squad >= 0 ? $"분대 {i.squad}, " : "")}{i.pawns.Count}명 ({Names(i)}), 위치 ({i.x},{i.z}), 명령 {i.order}, 작업 `{i.job}`{(i.detail == "" ? "" : ", " + i.detail)}{(i.hits > 0 ? $", **그동안 {i.hits}회 피격**" : "")}");
            foreach (string w in i.why) sb.AppendLine("- " + w);
            if (i.resolved != "") sb.AppendLine($"- **끝난 이유**: {i.resolved}");
            if (clips.TryGetValue(i, out string clip)) sb.AppendLine($"- **영상**: [{clip}]({clip})");
        }
        return sb.ToString();
    }

    // ---- What each pawn did, when, and on whose decision ----

    private static void Timelines(CaptureLog log, List<Issue> issues)
    {
        string dir = Path.Combine(log.dir, "timeline");
        Directory.CreateDirectory(dir);
        foreach (string old in Directory.GetFiles(dir, "*.txt")) File.Delete(old);
        foreach (PawnTrack p in log.pawns.Values)
        {
            string safe = string.Concat(p.name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            File.WriteAllText(Path.Combine(dir, $"{p.side}_{safe}_{p.id}.txt"), Timeline(log, p, issues), Utf8);
        }
    }

    public static string Timeline(CaptureLog log, PawnTrack p, List<Issue> issues)
    {
        // Within a tick: decisions, orders and jobs in the order they were logged, then movement, then findings.
        var lines = new List<(int rel, int rank, int seq, string text)>();
        foreach (Event e in p.events)
        {
            string by = string.IsNullOrEmpty(e.by) ? "" : "  ← " + e.by;
            string text = e.type switch
            {
                "Order" => $"명령  {e.old}→{e.order}{(e.order == "None" ? "" : $" @({e.fx},{e.fz})")}{by}",
                "Job" => $"작업  {e.job}→{e.target}  [{e.giver}]",
                "JobEnd" => $"작업끝 {e.job} {e.cond} ({e.duration}틱){by}",
                "PathFail" => $"경로실패 →({e.fx},{e.fz})",
                "Shot" => $"사격  →({e.tx},{e.tz})",
                "Hit" => $"피격  {e.amount:0.#} 피해",
                "Down" => "쓰러짐", "Dead" => "사망", "Gone" => "맵에서 사라짐",
                "Spawn" => $"등장  {p.role} {p.weapon}",
                _ => null
            };
            if (text != null) lines.Add((e.rel, 0, e.seq, text));
        }
        if (p.side == "raider")
            foreach (Event e in log.events)
                if (e.type == "Decision" && (e.squad == p.squad || e.unit.StartsWith("Force#")))
                    lines.Add((e.rel, 0, e.seq, $"판단  {e.unit}: {e.decision}{(string.IsNullOrEmpty(e.by) ? "" : "  ← " + e.by)}"));
        // A walk is a run of cell changes at most a second apart.
        for (int i = 0; i < p.moves.Count;)
        {
            int j = i;
            while (j + 1 < p.moves.Count && p.moves[j + 1].rel - p.moves[j].rel <= 60) j++;
            var a = p.moves[Math.Max(0, i - 1)]; var b = p.moves[j];
            int began = p.moves[i].rel, steps = j - i + (i > 0 ? 1 : 0);
            if (steps > 0) lines.Add((began, 1, i, $"이동  ({a.x},{a.z})→({b.x},{b.z}) {steps}칸, {b.rel - began}틱"));
            int until = j + 1 < p.moves.Count ? p.moves[j + 1].rel : log.endRel;
            if (until - b.rel > 60) lines.Add((b.rel, 2, j, $"정지  ({b.x},{b.z}) {until - b.rel}틱"));
            i = j + 1;
        }
        for (int n = 0; n < issues.Count; n++)
            if (issues[n].pawns.Contains(p)) lines.Add((issues[n].start, 3, n, $">>> 의심 {n + 1}: {Detectors.Kinds[issues[n].kind].name} (~t+{issues[n].end})"));
        var sb = new StringBuilder();
        sb.AppendLine($"{p.name} #{p.id}  {p.side}  {p.role}  {(p.squad >= 0 ? "분대 " + p.squad : "")}  {p.weapon}");
        foreach (var l in lines.OrderBy(l => l.rel).ThenBy(l => l.rank).ThenBy(l => l.seq))
            sb.AppendLine($"{CaptureLog.Time(log.VideoSec(l.rel))}  t+{l.rel,-5} {l.text}");
        return sb.ToString();
    }

    // ---- Runs of a suite against the last ones ----

    private const string HistoryHeader = "suite\tcommit\tscenario\tkind\tcount\tpawnSeconds\thits";

    /// <summary>Writes issues.md for the suite and adds its counts to history.tsv in the archive root.</summary>
    public static void Suite(string suiteDir, string commit)
    {
        suiteDir = Path.GetFullPath(suiteDir).TrimEnd('\\', '/');
        string suite = Path.GetFileName(suiteDir), history = Path.Combine(Path.GetDirectoryName(suiteDir), "history.tsv");
        var past = File.Exists(history) ? File.ReadAllLines(history).Skip(1).Select(l => l.Split('\t')).Where(f => f.Length == 7 && f[0] != suite).ToList() : new List<string[]>();
        var added = new List<string[]>();
        var sb = new StringBuilder();
        sb.AppendLine($"# 움직임 분석 모음: {suite}").AppendLine();
        sb.AppendLine("같은 상황의 직전 촬영과 비교한 건수다. 전투는 매번 다르게 흐르므로 한두 건 차이는 변화로 보지 않는다.").AppendLine();
        sb.AppendLine("| 촬영 | 종류 | 건수 (직전) | 폰·초 (직전) | 피격 |").AppendLine("|---|---|---|---|---|");
        var patterns = new List<(string run, string signature, string name, int ticks, int n)>();
        foreach (string run in Directory.GetDirectories(suiteDir).OrderBy(d => d))
        {
            string file = Path.Combine(run, "analysis.json"), name = Path.GetFileName(run);
            if (!File.Exists(file)) continue;
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var issues = doc.RootElement.EnumerateArray().Select(e => (kind: e.GetProperty("kind").GetString(), ticks: e.GetProperty("pawnTicks").GetInt32(),
                hits: e.GetProperty("hits").GetInt32(), signature: e.GetProperty("signature").GetString(), n: e.GetProperty("n").GetInt32())).ToList();
            string last = past.LastOrDefault(f => f[2] == name)?[0];
            foreach (string kind in Detectors.Kinds.Keys)
            {
                var now = issues.Where(i => i.kind == kind).ToList();
                string[] before = past.LastOrDefault(f => f[0] == last && f[2] == name && f[3] == kind);
                string seconds = (now.Sum(i => i.ticks) / 60.0).ToString("0", CultureInfo.InvariantCulture);
                // Zeros are kept: they show that the run was looked at and had none.
                added.Add(new[] { suite, commit, name, kind, now.Count.ToString(), seconds, now.Sum(i => i.hits).ToString() });
                if (now.Count > 0 || before != null && before[4] != "0")
                    sb.AppendLine($"| [{name}]({name}/analysis.md) | {Detectors.Kinds[kind].name} | {now.Count} ({before?[4] ?? "-"}) | {seconds} ({before?[5] ?? "-"}) | {now.Sum(i => i.hits)} |");
            }
            foreach (var i in issues) patterns.Add((name, i.signature, Detectors.Kinds[i.kind].name, i.ticks, i.n));
        }
        sb.AppendLine().AppendLine("## 되풀이된 양상").AppendLine().AppendLine("| 종류 | 명령 | 작업 | 명령한 코드 | 건수 | 폰·초 | 위치 |").AppendLine("|---|---|---|---|---|---|---|");
        foreach (var g in patterns.GroupBy(p => p.signature).OrderByDescending(g => g.Sum(p => p.ticks)).Take(25))
        {
            string[] f = g.Key.Split('|');
            sb.AppendLine($"| {g.First().name} | {f[1]} | `{f[2]}` | {(f[3] == "" ? "-" : $"`{f[3]}`")} | {g.Count()} | {g.Sum(p => p.ticks) / 60.0:0} | {string.Join(", ", g.Take(4).Select(p => $"{p.run} #{p.n}"))} |");
        }
        File.WriteAllText(Path.Combine(suiteDir, "issues.md"), sb.ToString(), Utf8);
        File.WriteAllLines(history, new[] { HistoryHeader }.Concat(past.Concat(added).Select(f => string.Join('\t', f))), Utf8);
    }
}
