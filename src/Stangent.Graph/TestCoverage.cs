using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Stangent.Graph;

/// <summary>One test class's run with line coverage (D495): the repo lines it ran, by file.</summary>
public sealed record CoveredClass(string Id, string Project, int Ran, int Failed, IReadOnlyDictionary<string, SortedSet<int>> Lines)
{
    /// <summary>Lines run whose branches weren't all taken: an exit on the same line as its own condition may not have run.</summary>
    public IReadOnlyDictionary<string, SortedSet<int>> Partial { get; init; } = new Dictionary<string, SortedSet<int>>();
}

/// <summary>
/// D495, Phase 5 layer 1's source: <c>.stangent/coverage.json</c>, written by <c>stangent tests coverage</c> (each test class
/// run once with line coverage). Besides the lines, it keeps a hash of every file the run instrumented, so a reader can tell a
/// file measured as it is now from one changed since (or never instrumented), and say "not measured" rather than guess.
/// </summary>
public sealed class TestCoverage
{
    public const string Contract = "test-coverage";
    public const int Version = 1;

    public string Commit { get; init; } = "";
    /// <summary>Every file the run instrumented, repo-relative, with the SHA-256 of its text then.</summary>
    public SortedDictionary<string, string> Files { get; } = new(StringComparer.Ordinal);
    public List<CoveredClass> Classes { get; } = [];
    /// <summary>Test classes that didn't run, each with why (a build failure, no test matched, a timeout).</summary>
    public List<(string Id, string Reason)> NotRun { get; } = [];

    Dictionary<string, Dictionary<int, List<string>>>? byLine;

    public static string PathFor(string root) => Path.Combine(root, ".stangent", "coverage.json");

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n"))));

    /// <summary>Whether <paramref name="file"/> was instrumented and is unchanged since: its lines can be read as measured.</summary>
    public bool Measured(string root, string file, Dictionary<string, bool>? cache = null)
    {
        if (cache is not null && cache.TryGetValue(file, out var known)) return known;
        var ok = false;
        if (Files.TryGetValue(file, out var then))
        {
            var path = Path.Combine(root, file);
            try { ok = File.Exists(path) && Hash(File.ReadAllText(path)) == then; }
            catch (IOException) { ok = false; }
            catch (UnauthorizedAccessException) { ok = false; }
        }
        if (cache is not null) cache[file] = ok;
        return ok;
    }

    /// <summary>The test classes whose run executed <paramref name="file"/>:<paramref name="line"/>, sorted; with
    /// <paramref name="allBranches"/>, only those that also took every branch on it (an exit sharing its line with its condition).</summary>
    public IReadOnlyList<string> ClassesAt(string file, int line, bool allBranches = false)
    {
        byLine ??= Index();
        if (!byLine.TryGetValue(file, out var lines) || !lines.TryGetValue(line, out var classes)) return [];
        if (!allBranches) return classes;
        partialAt ??= Classes.Where(c => c.Partial.Count > 0).ToDictionary(c => c.Id, c => c.Partial, StringComparer.Ordinal);
        return [.. classes.Where(c => !(partialAt.TryGetValue(c, out var p) && p.TryGetValue(file, out var ls) && ls.Contains(line)))];
    }

    Dictionary<string, IReadOnlyDictionary<string, SortedSet<int>>>? partialAt;

    Dictionary<string, Dictionary<int, List<string>>> Index()
    {
        var index = new Dictionary<string, Dictionary<int, List<string>>>(StringComparer.Ordinal);
        foreach (var c in Classes.OrderBy(c => c.Id, StringComparer.Ordinal))
            foreach (var (file, lines) in c.Lines)
            {
                if (!index.TryGetValue(file, out var byNumber)) index[file] = byNumber = [];
                foreach (var l in lines)
                {
                    if (!byNumber.TryGetValue(l, out var list)) byNumber[l] = list = [];
                    list.Add(c.Id);
                }
            }
        return index;
    }

    public JsonObject ToJson() => new()
    {
        ["contract"] = Contract, ["version"] = Version, ["commit"] = Commit, ["grain"] = "test-class",
        ["files"] = new JsonObject([.. Files.Select(f => KeyValuePair.Create(f.Key, (JsonNode?)f.Value))]),
        ["classes"] = new JsonArray([.. Classes.OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => (JsonNode)new JsonObject
        {
            ["id"] = c.Id, ["project"] = c.Project, ["ran"] = c.Ran, ["failed"] = c.Failed,
            ["lines"] = new JsonObject([.. c.Lines.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l => KeyValuePair.Create(l.Key, (JsonNode?)Ranges(l.Value)))]),
            ["partial"] = new JsonObject([.. c.Partial.OrderBy(l => l.Key, StringComparer.Ordinal).Select(l => KeyValuePair.Create(l.Key, (JsonNode?)Ranges(l.Value)))]),
        })]),
        ["notRun"] = new JsonArray([.. NotRun.OrderBy(n => n.Id, StringComparer.Ordinal).Select(n => (JsonNode)new JsonObject { ["id"] = n.Id, ["reason"] = n.Reason })]),
    };

    public void Save(string root)
    {
        var path = PathFor(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, ToJson().ToJsonString() + "\n");
    }

    /// <summary>The coverage file, or null when there is none (or it isn't this contract's version).</summary>
    public static TestCoverage? Load(string root)
    {
        var path = PathFor(root);
        if (!File.Exists(path)) return null;
        JsonNode? json;
        try { json = JsonNode.Parse(File.ReadAllText(path)); }
        catch (JsonException) { return null; }
        if (json is null || (string?)json["contract"] != Contract || (int?)json["version"] != Version) return null;
        var cov = new TestCoverage { Commit = (string?)json["commit"] ?? "" };
        foreach (var (file, hash) in json["files"]?.AsObject() ?? []) cov.Files[file] = (string)hash!;
        foreach (var c in json["classes"]?.AsArray() ?? [])
        {
            var lines = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
            foreach (var (file, ranges) in c!["lines"]!.AsObject()) lines[file] = Parse((string)ranges!);
            var partial = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
            foreach (var (file, ranges) in c["partial"]?.AsObject() ?? []) partial[file] = Parse((string)ranges!);
            cov.Classes.Add(new CoveredClass((string)c["id"]!, (string)c["project"]!, (int)c["ran"]!, (int)c["failed"]!, lines) { Partial = partial });
        }
        foreach (var n in json["notRun"]?.AsArray() ?? []) cov.NotRun.Add(((string)n!["id"]!, (string)n["reason"]!));
        return cov;
    }

    /// <summary>"3-5,9": line numbers as ranges.</summary>
    public static string Ranges(IEnumerable<int> lines)
    {
        var sb = new StringBuilder();
        int? start = null, prev = null;
        foreach (var l in lines.Distinct().Order())
        {
            if (prev is not null && l == prev + 1) { prev = l; continue; }
            if (start is not null) Append();
            start = prev = l;
        }
        if (start is not null) Append();
        return sb.ToString();

        void Append()
        {
            if (sb.Length > 0) sb.Append(',');
            sb.Append(start == prev ? $"{start}" : $"{start}-{prev}");
        }
    }

    public static SortedSet<int> Parse(string ranges)
    {
        var set = new SortedSet<int>();
        foreach (var part in ranges.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var dash = part.IndexOf('-');
            if (dash < 0) { set.Add(int.Parse(part, System.Globalization.CultureInfo.InvariantCulture)); continue; }
            var a = int.Parse(part[..dash], System.Globalization.CultureInfo.InvariantCulture);
            var b = int.Parse(part[(dash + 1)..], System.Globalization.CultureInfo.InvariantCulture);
            for (var i = a; i <= b; i++) set.Add(i);
        }
        return set;
    }
}
