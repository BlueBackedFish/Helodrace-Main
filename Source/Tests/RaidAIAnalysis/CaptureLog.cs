using System.Text.Json;

namespace Helodrace.Tests.RaidAIAnalysis;

/// <summary>One pawn in one 10-tick sample of frames.jsonl.</summary>
public sealed class Sample
{
    public int rel, x, z, dx = -1, dz = -1, fx = -1, fz = -1, squad = -1;
    public bool alive = true, down, moving, blocked, drafted;
    public string job = "-", order = "-", stance = "-", toil = "-", hold = "";
    public float cover, suppression, radius;
}

/// <summary>One line of events.jsonl.</summary>
public sealed class Event
{
    public int rel, id = -1, iid = -1, squad = -1, fx, fz, tx = -1, tz = -1, seq;
    public string type, unit = "", decision = "", old = "", order = "", job = "", target = "", giver = "", by = "", cond = "", stage = "";
    public int duration;
    public float amount;
    public string text = "";
}

public sealed class PawnTrack
{
    public int id, squad = -1;
    public string name = "?", side = "raider", role = "-", weapon = "-";
    public bool hostile;
    public readonly List<Sample> samples = new();
    // Every cell the pawn entered: (tick, x, z).
    public readonly List<(int rel, int x, int z)> moves = new();
    public readonly List<Event> events = new();
}

/// <summary>A capture folder written by CombatRecorder, read back pawn by pawn.</summary>
public sealed class CaptureLog
{
    public const int SampleTicks = 10;
    public string dir = "";
    public double fps = 24, frameInterval = 5;
    public int endRel;
    // Captures made before the recorder logged video times and moves.
    public bool legacy;
    public readonly Dictionary<int, PawnTrack> pawns = new();
    public readonly List<Event> events = new();
    // (tick, center x, center z, half height in cells)
    public readonly List<(int rel, float x, float z, float size)> camera = new();
    public readonly List<(int rel, double t)> clock = new();

    public IEnumerable<PawnTrack> Fighters => pawns.Values.Where(p => p.side is "raider" or "colonist");

    public double VideoSec(int rel)
    {
        if (legacy || clock.Count == 0) return Math.Max(0, rel) / frameInterval / fps;
        int lo = 0, hi = clock.Count - 1;
        while (lo < hi) { int mid = (lo + hi + 1) / 2; if (clock[mid].rel <= rel) lo = mid; else hi = mid - 1; }
        return clock[lo].t + Math.Max(0, rel - clock[lo].rel) / frameInterval / fps;
    }

    public static string Time(double sec) => $"{(int)(sec / 60):00}:{sec % 60:00.0}";

    /// <summary>Whether a cell was in the 16:9 picture at a tick; null when the capture does not say.</summary>
    public bool? OnScreen(int rel, int x, int z)
    {
        if (camera.Count == 0) return null;
        var c = camera[0];
        foreach (var k in camera) { if (k.rel > rel) break; c = k; }
        return Math.Abs(x - c.x) <= c.size * 16 / 9 && Math.Abs(z - c.z) <= c.size;
    }

    public PawnTrack Pawn(int id) => pawns.TryGetValue(id, out var p) ? p : pawns[id] = new PawnTrack { id = id };

    public static CaptureLog Load(string dir)
    {
        var log = new CaptureLog { dir = dir };
        string meta = Path.Combine(dir, "meta.json");
        if (File.Exists(meta))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(meta));
            log.fps = Num(doc.RootElement, "fps", 24);
            log.frameInterval = Num(doc.RootElement, "frameInterval", 5);
        }
        foreach (string line in File.ReadLines(Path.Combine(dir, "frames.jsonl")))
            if (line.Length > 1) log.AddFrame(line);
        log.legacy = log.camera.Count == 0;
        int seq = 0;
        foreach (string line in File.ReadLines(Path.Combine(dir, "events.jsonl")))
            if (line.Length > 1) log.AddEvent(line, seq++);
        string moves = Path.Combine(dir, "moves.jsonl");
        if (File.Exists(moves))
        {
            foreach (string line in File.ReadLines(moves))
            {
                string[] f = line.Trim('\uFEFF', '[', ']', ' ').Split(',');
                if (f.Length == 4) log.Pawn(int.Parse(f[1])).moves.Add((int.Parse(f[0]), int.Parse(f[2]), int.Parse(f[3])));
            }
        }
        log.Finish();
        return log;
    }

    /// <summary>Derives cell changes from the samples for pawns without a move log, and squads for events.</summary>
    public void Finish()
    {
        foreach (PawnTrack p in pawns.Values)
        {
            p.squad = p.samples.Count > 0 ? p.samples.Max(s => s.squad) : p.squad;
            if (p.moves.Count == 0)
                foreach (Sample s in p.samples)
                    if (s.alive && (p.moves.Count == 0 || p.moves[^1].x != s.x || p.moves[^1].z != s.z)) p.moves.Add((s.rel, s.x, s.z));
            if (p.samples.Count > 0) endRel = Math.Max(endRel, p.samples[^1].rel);
        }
        foreach (Event e in events) if (e.id >= 0 && pawns.TryGetValue(e.id, out var p)) p.events.Add(e);
    }

    private static double Num(JsonElement e, string key, double other = 0) => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : other;
    private static int Int(JsonElement e, string key, int other = -1) => (int)Num(e, key, other);
    private static bool Bool(JsonElement e, string key, bool other = false) => e.TryGetProperty(key, out var v) ? v.ValueKind == JsonValueKind.True : other;
    private static string Str(JsonElement e, string key, string other = "") => e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : other;

    private void AddFrame(string line)
    {
        using var doc = JsonDocument.Parse(line.TrimStart('\uFEFF'));
        JsonElement root = doc.RootElement;
        int rel = Int(root, "rel", 0);
        if (root.TryGetProperty("cam", out var cam) && cam.GetArrayLength() == 3)
        {
            camera.Add((rel, cam[0].GetSingle(), cam[1].GetSingle(), cam[2].GetSingle()));
            clock.Add((rel, Num(root, "t")));
        }
        foreach (string group in new[] { "raiders", "colonists", "others" })
        {
            if (!root.TryGetProperty(group, out var list)) continue;
            foreach (JsonElement e in list.EnumerateArray())
            {
                PawnTrack p = Pawn(Int(e, "id"));
                p.name = Str(e, "n", p.name);
                p.side = group == "raiders" ? "raider" : group == "colonists" ? "colonist" : Str(e, "side", "other");
                if (group == "raiders") { p.role = Str(e, "r", "-").Replace("HD_RaidRole_", ""); p.hostile = true; }
                // The final sample repeats the last regular one on the same tick.
                if (p.samples.Count > 0 && p.samples[^1].rel == rel) continue;
                p.samples.Add(new Sample
                {
                    rel = rel, x = Int(e, "x"), z = Int(e, "z"), dx = Int(e, "dx"), dz = Int(e, "dz"), fx = Int(e, "fx"), fz = Int(e, "fz"), squad = Int(e, "sq"),
                    alive = Bool(e, "alive", true), down = Bool(e, "down"), moving = Bool(e, "mv"), blocked = Bool(e, "blk"), drafted = Bool(e, "drafted"),
                    job = Str(e, "job", "-"), order = Str(e, "ord", "-"), stance = Str(e, "st", "-"), toil = Str(e, "toil", "-"), hold = Str(e, "hold"),
                    cover = (float)Num(e, "cov"), suppression = (float)Num(e, "sup"), radius = (float)Num(e, "rad")
                });
            }
        }
    }

    private void AddEvent(string line, int seq)
    {
        using var doc = JsonDocument.Parse(line.TrimStart('\uFEFF'));
        JsonElement r = doc.RootElement;
        var e = new Event
        {
            seq = seq, rel = Int(r, "rel", 0), type = Str(r, "type"), id = Int(r, "id"), iid = Int(r, "iid"), squad = Int(r, "sq"), unit = Str(r, "unit"),
            decision = Str(r, "decision"), old = Str(r, "old"), order = Str(r, "order"), job = Str(r, "job"), target = Str(r, "target"), giver = Str(r, "giver"),
            by = Str(r, "by"), cond = Str(r, "cond"), stage = Str(r, "stage"), duration = Int(r, "dur", 0), amount = (float)Num(r, "dmg"),
            fx = Int(r, "fx"), fz = Int(r, "fz"), tx = Int(r, "tx"), tz = Int(r, "tz"), text = Str(r, "victim", Str(r, "pawn"))
        };
        if (e.squad < 0 && e.unit.Contains("Squad#") && int.TryParse(e.unit[(e.unit.IndexOf('#') + 1)..], out int sq)) e.squad = sq;
        if (e.type == "Spawn" && e.id >= 0)
        {
            PawnTrack p = Pawn(e.id);
            p.name = Str(r, "pawn", p.name);
            p.weapon = Str(r, "weapon", "-");
            p.hostile = Bool(r, "hostile");
            if (p.samples.Count == 0) p.side = Str(r, "side", p.side);
        }
        events.Add(e);
    }
}
