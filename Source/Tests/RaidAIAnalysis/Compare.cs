using System.Text.Json;

namespace Helodrace.Tests.RaidAIAnalysis;

/// <summary>
/// How far a fight taken up from a snapshot follows the one it came out of: when the first raider stands elsewhere or does something else and
/// how far apart the same raiders are on average some time after the snapshot. One line for bench.md.
/// </summary>
public static class Compare
{
    private static readonly int[] Marks = { 60, 180, 300, 600, 1200 };

    public static string Run(string original, string replay)
    {
        var a = Positions(original);
        var b = Positions(replay);
        if (a.Count == 0 || b.Count == 0) return "no frames to compare";
        int start = b.Keys.Min(), first = -1;
        var apart = new List<string>();
        string who = "";
        int mark = 0;
        foreach (int rel in b.Keys.Where(a.ContainsKey).OrderBy(r => r))
        {
            var both = b[rel].Keys.Where(a[rel].ContainsKey).ToList();
            if (both.Count == 0) continue;
            double mean = both.Average(id => Math.Sqrt(Math.Pow(a[rel][id].x - b[rel][id].x, 2) + Math.Pow(a[rel][id].z - b[rel][id].z, 2)));
            if (first < 0 && both.Where(id => a[rel][id] != b[rel][id]).ToList() is { Count: > 0 } other)
            {
                first = rel - start;
                who = $" ({other.Count} of {both.Count}: {string.Join(", ", other.Take(3).Select(id => $"{id} {a[rel][id]} -> {b[rel][id]}"))})";
            }
            // The frames of two runs are not taken at the same phase.
            while (mark < Marks.Length && rel - start >= Marks[mark]) apart.Add($"+{Marks[mark++]}: {mean:0.0}");
        }
        return $"t+{start}: random state the same until {SameUntil(original, replay, start)}; first difference {(first < 0 ? "never" : "+" + first + who)}; mean distance in cells {string.Join(", ", apart)}";
    }

    private static string SameUntil(string original, string replay, int start)
    {
        string x = Path.Combine(original, "random.txt"), y = Path.Combine(replay, "random.txt");
        if (!File.Exists(x) || !File.Exists(y)) return "?";
        var known = File.ReadLines(x).Select(l => l.Split(' ')).Where(p => p[0] != "-1").ToDictionary(p => p[0], p => p[1]);
        foreach (string[] p in File.ReadLines(y).Select(l => l.Split(' ')))
            if (known.TryGetValue(p[0], out string? state) && state != p[1]) return $"+{int.Parse(p[0]) - start}";
        return "the end";
    }

    private static Dictionary<int, Dictionary<int, (int x, int z, string job)>> Positions(string dir)
    {
        var result = new Dictionary<int, Dictionary<int, (int x, int z, string job)>>();
        foreach (string line in File.ReadLines(Path.Combine(dir, "frames.jsonl")))
        {
            using var doc = JsonDocument.Parse(line);
            var at = new Dictionary<int, (int x, int z, string job)>();
            foreach (JsonElement r in doc.RootElement.GetProperty("raiders").EnumerateArray())
                if (r.GetProperty("alive").GetBoolean()) at[r.GetProperty("id").GetInt32()] = (r.GetProperty("x").GetInt32(), r.GetProperty("z").GetInt32(), r.GetProperty("job").GetString() ?? "-");
            result[doc.RootElement.GetProperty("rel").GetInt32()] = at;
        }
        return result;
    }
}
