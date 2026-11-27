using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;

namespace Stangent.Spec.Tests;

/// <summary>
/// D512 (3), D513 (2)–(3): what code checks of the lines the case writer cites. A line's quote, the files on a flow's way
/// (the flow file's, its linked flows' and the graph's from its points), and the guards a case must not cite against itself.
/// </summary>
public static partial class TestCases
{
    public const int MinQuote = 10, QuoteSlack = 2, WayHops = 3;

    /// <summary>Why <paramref name="at"/> (<c>path:line</c>) doesn't hold <paramref name="quote"/> within two lines, or null.</summary>
    public static string? CiteProblem(string at, string quote, Func<string, string[]?> read)
    {
        if (SplitAt(at) is not { } p) return "not path:line";
        var path = p.File;
        if (path.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(path) || path.StartsWith(".stangent/", StringComparison.Ordinal) || path.StartsWith(".git/", StringComparison.Ordinal))
            return "not a path in the repo";
        if (read(path) is not { } lines) return $"no file {path} in the repo";
        if (p.Line < 1 || p.Line > lines.Length) return $"{path} has {lines.Length} lines";
        var want = Squash(quote);
        if (want.Length < MinQuote) return $"the quote is {want.Length} characters; quote at least {MinQuote} of the line";
        for (var d = 0; d <= QuoteSlack; d++)
            foreach (var n in d == 0 ? [p.Line] : new[] { p.Line - d, p.Line + d })
                if (n >= 1 && n <= lines.Length && Squash(lines[n - 1]).Contains(want, StringComparison.Ordinal)) return null;
        for (var d = QuoteSlack + 1; d <= 6; d++)
            foreach (var n in new[] { p.Line - d, p.Line + d })
                if (n >= 1 && n <= lines.Length && Squash(lines[n - 1]).Contains(want, StringComparison.Ordinal))
                    return $"line {p.Line} doesn't hold the quote; line {n} does";
        var have = lines[p.Line - 1].Trim();
        return $"line {p.Line} doesn't hold the quote (it reads `{(have.Length > 120 ? have[..120] + "…" : have)}`)";
    }

    /// <summary>The line a citation names, whitespace squashed, or null.</summary>
    public static string? LineAt(string at, Func<string, string[]?> read) =>
        SplitAt(at) is { } p && read(p.File) is { } lines && p.Line >= 1 && p.Line <= lines.Length ? lines[p.Line - 1] : null;

    public static (string File, int Line)? SplitAt(string? at)
    {
        if (at is null) return null;
        var c = at.LastIndexOf(':');
        if (c <= 0 || !int.TryParse(at[(c + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n)) return null;
        var path = at[..c].Replace('\\', '/');
        if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
        return (path, n);
    }

    static string Squash(string s) => WhitespaceRx().Replace(s.Trim(), " ");

    /// <summary>D513 (2): whether <paramref name="line"/> is a guard code knows for kind <paramref name="kind"/>: a case citing one
    /// among the lines it looked at contradicts itself.</summary>
    public static bool IsKnownGuard(int kind, string line) => kind switch
    {
        1 => DedupeLine(line),
        2 => InputGuardRx().IsMatch(line),
        3 => TestPages.DecidesAccess(line) || PrivacyRx().IsMatch(line) || AccessGuardRx().IsMatch(line),
        4 => RoleRx().IsMatch(line) || line.Contains("Forbid(", StringComparison.Ordinal),
        5 => NotFoundRx().IsMatch(line),
        6 => BusyRx().IsMatch(line) || DedupeLine(line) || SerialRx().IsMatch(line),
        _ => false,
    };

    static bool DedupeLine(string line) => DuplicateRx().IsMatch(line) || UpsertRx().IsMatch(line)
        || SourceLines.IsFilter(line);

    /// <summary>D513 (3): the files on a flow's way: those its flow file cites, those its linked flows' files cite, and the
    /// files of graph nodes within <see cref="WayHops"/> calls or dispatches of its steps' points (when there is a graph).</summary>
    public sealed class Way(string root, CodeGraph? graph)
    {
        readonly Dictionary<string, string>? index = LoadIndex(root);
        ILookup<string, string>? outs;
        Dictionary<string, string?>? fileOf;

        static Dictionary<string, string>? LoadIndex(string root)
        {
            var path = Path.Combine(root, "specs", "flows", "index.json");
            if (!File.Exists(path) || JsonNode.Parse(File.ReadAllText(path)) is not JsonObject o) return null;
            return (o["flows"] as JsonArray ?? []).OfType<JsonObject>().Where(f => (string?)f["id"] is not null && (string?)f["file"] is not null)
                .GroupBy(f => (string)f["id"]!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => (string)g.First()["file"]!, StringComparer.Ordinal);
        }

        static JsonObject? Read(string root, string rel)
        {
            var path = Path.Combine(root, rel);
            try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null; }
            catch (System.Text.Json.JsonException) { return null; }
        }

        /// <summary>The way's files for the flow at <paramref name="flowFile"/>.</summary>
        public HashSet<string> Files(string flowFile)
        {
            var files = new HashSet<string>(StringComparer.Ordinal);
            if (Read(root, flowFile) is not { } flow) return files;
            var points = new List<string>();
            Cited(flow, files, points);
            foreach (var l in (flow["links"] as JsonArray ?? []).OfType<JsonObject>())
                if ((string?)l["flow"] is { } id && index?.GetValueOrDefault(id) is { } f && Read(root, f) is { } linked)
                    Cited(linked, files, points);
            if (graph is not null)
            {
                outs ??= graph.AllEdges.Where(e => e.Kind is EdgeKind.Calls or EdgeKind.DispatchesTo).ToLookup(e => e.Source, e => e.Target, StringComparer.Ordinal);
                fileOf ??= graph.AllNodes.GroupBy(n => n.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().File, StringComparer.Ordinal);
                var seen = new HashSet<string>(points, StringComparer.Ordinal);
                var frontier = points.Distinct(StringComparer.Ordinal).ToList();
                for (var hop = 0; hop < WayHops && frontier.Count > 0; hop++)
                {
                    var next = new List<string>();
                    foreach (var n in frontier)
                        foreach (var t in outs[n])
                            if (seen.Add(t)) next.Add(t);
                    frontier = next;
                }
                foreach (var n in seen)
                    if (fileOf.GetValueOrDefault(n) is { Length: > 0 } f) files.Add(f.Replace('\\', '/'));
            }
            return files;
        }

        static void Cited(JsonObject flow, HashSet<string> files, List<string> points)
        {
            void Add(string? at) { if (SplitAt(at) is { } p) files.Add(p.File); }
            Add((string?)(flow["start"] as JsonObject)?["at"]);
            Add((string?)(flow["actor"] as JsonObject)?["at"]);
            if ((string?)(flow["start"] as JsonObject)?["point"] is { Length: > 0 } sp) points.Add(sp);
            foreach (var key in new[] { "steps", "exits", "checks", "links" })
                foreach (var x in (flow[key] as JsonArray ?? []).OfType<JsonObject>())
                {
                    Add((string?)x["at"]);
                    foreach (var c in (x["conditions"] as JsonArray ?? []).OfType<JsonObject>()) Add((string?)c["at"]);
                    if ((string?)x["point"] is { Length: > 0 } pt) points.Add(pt);
                }
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRx();

    [GeneratedRegex(@"NotEmpty|NotNull\b|MaximumLength|MinimumLength|MaxLength|StringLength|\[Required|IsNullOrWhiteSpace|IsNullOrEmpty|ValidationException|Argument(?:Null|OutOfRange)?Exception|InvalidSearchTerm|\.Matches\(")]
    private static partial Regex InputGuardRx();

    [GeneratedRegex(@"HasAccess|CanAccess|Forbid\(")]
    private static partial Regex AccessGuardRx();

    [GeneratedRegex(@"IsUnique|AddOrUpdate|Upsert|InsertOrUpdate")]
    private static partial Regex UpsertRx();

    [GeneratedRegex(@"\block\s*\(|SemaphoreSlim|debounce|exhaustMap|throttle")]
    private static partial Regex SerialRx();
}
