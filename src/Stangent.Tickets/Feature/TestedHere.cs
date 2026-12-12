using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;

namespace Stangent.Tickets.Feature;

/// <summary>
/// D480 (2): how the code at the ticket's starting points is tested here. The test methods nearest the points in the
/// graph (following its lines backwards from each point's symbol, or every symbol of a point file), so the writer sees
/// the input forms this code already handles (S5: single episodes, season packs, bracketed names) instead of inventing
/// variations from the ticket's one example. Tests with data rows come first, then those sharing the most of the
/// ticket's own words, then the nearest; each is shown with its data rows (<c>[TestCase(…)]</c>, <c>[InlineData(…)]</c>, …) and its body,
/// capped; the next ones by name only.
/// </summary>
public static partial class TestedHere
{
    public const int Shown = 6, Named = 20, RowsEach = 20, BodyLines = 25, MaxChars = 14000;

    sealed record Found(Node Node, int Depth, List<string> Rows, List<string> Body, int Shared);

    /// <summary>The section for the writer's input, or null when the graph is missing or no test reaches the points.</summary>
    public static string? Markdown(StangentRepo repo, JsonObject bundle, string ticketText)
    {
        CodeGraph? graph;
        try { graph = GraphStore.Load(GraphStore.PathFor(repo)); }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
        return graph is null ? null : Markdown(repo.Root, graph, bundle, ticketText);
    }

    internal static string? Markdown(string root, CodeGraph graph, JsonObject bundle, string ticketText)
    {
        var found = Nearest(root, graph, Starts(graph, bundle), Words(ticketText));
        if (found.Count == 0) return null;
        var sb = new StringBuilder("# How this code is tested here (D480)\n\n");
        sb.Append("The tests nearest the starting points in the code graph, the ones closest to the ticket's own words first. They show the "
            + "input forms this code already handles. **Cover the new rule across these forms** (a whole season and a single episode, with and "
            + "without brackets, …), not only the ticket's example; a form that already works today is a guard, not a test (D477).\n\n");
        foreach (var f in found.Take(Shown))
        {
            if (sb.Length > MaxChars) break;
            sb.Append($"## `{f.Node.Name}` (`{f.Node.File}:{f.Node.Line}`)\n\n");
            var code = new StringBuilder();
            foreach (var r in f.Rows.Take(RowsEach)) code.Append(r).Append('\n');
            if (f.Rows.Count > RowsEach) code.Append($"// … {f.Rows.Count - RowsEach} more case(s)\n");
            foreach (var b in f.Body.Take(BodyLines)) code.Append(b).Append('\n');
            sb.Append(Untrusted.Block($"test code {f.Node.File}:{f.Node.Line}", code.ToString())).Append('\n');
        }
        var rest = found.Skip(Shown).Take(Named).ToList();
        if (rest.Count > 0)
            sb.Append("Other tests of this code: ").Append(string.Join(", ", rest.Select(f => $"`{f.Node.Name}` ({f.Rows.Count} case(s))"))).Append(".\n\n");
        return sb.ToString();
    }

    /// <summary>D483: the nearest existing tests (file and graph name, "Fixture.method"), for the fixer to run before it
    /// hands in; empty when the graph is missing or no test reaches the points.</summary>
    public static List<(string File, string Name)> NearestTests(StangentRepo repo, JsonObject bundle, string ticketText)
    {
        CodeGraph? graph;
        try { graph = GraphStore.Load(GraphStore.PathFor(repo)); }
        catch (Exception e) when (e is not OperationCanceledException) { return []; }
        return graph is null ? [] : [.. Nearest(repo.Root, graph, Starts(graph, bundle), Words(ticketText)).Select(f => (f.Node.File!, f.Node.Name))];
    }

    internal static List<(string File, string Name)> NearestTests(string root, CodeGraph graph, JsonObject bundle, string ticketText) =>
        [.. Nearest(root, graph, Starts(graph, bundle), Words(ticketText)).Select(f => (f.Node.File!, f.Node.Name))];

    /// <summary>The graph's points for the ticket's starting points: a symbol by its id, a file by every non-test symbol in it.</summary>
    static HashSet<string> Starts(CodeGraph graph, JsonObject bundle)
    {
        var starts = new HashSet<string>(StringComparer.Ordinal);
        var nodes = graph.AllNodes.DistinctBy(n => n.Id).ToList();
        var ids = nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var p in (bundle["points"] as JsonArray ?? []).OfType<JsonObject>())
        {
            var id = (string?)p["id"];
            if (id is null) continue;
            if (ids.Contains(id)) starts.Add(id);
            else if ((string?)p["kind"] == "file")
                foreach (var n in nodes.Where(n => n.File == id && !n.IsTest)) starts.Add(n.Id);
        }
        return starts;
    }

    static List<Found> Nearest(string root, CodeGraph graph, HashSet<string> starts, HashSet<string> words)
    {
        if (starts.Count == 0) return [];
        var incoming = graph.AllEdges.Where(e => EdgeKind.Propagating.Contains(e.Kind)).ToLookup(e => e.Target, StringComparer.Ordinal);
        var nodes = graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal);
        var depth = starts.ToDictionary(s => s, _ => 0, StringComparer.Ordinal);
        var queue = new Queue<string>(starts);
        var tests = new List<(Node Node, int Depth)>();
        while (queue.TryDequeue(out var id))
        {
            if (depth[id] >= 6) continue;
            foreach (var e in incoming[id])
                if (!depth.ContainsKey(e.Source))
                {
                    depth[e.Source] = depth[id] + 1;
                    if (nodes.TryGetValue(e.Source, out var n) && n.IsTest && n.Kind == NodeKind.Method && n.File is not null) tests.Add((n, depth[e.Source]));
                    else queue.Enqueue(e.Source);
                }
        }
        var files = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var found = new List<Found>();
        foreach (var (n, d) in tests)
        {
            var path = Path.Combine(root, n.File!);
            if (!files.TryGetValue(n.File!, out var lines))
            {
                try { lines = File.Exists(path) ? File.ReadAllLines(path) : []; }
                catch (IOException) { lines = []; }
                catch (UnauthorizedAccessException) { lines = []; }
                files[n.File!] = lines;
            }
            if (n.Line < 1 || n.Line > lines.Length) continue;
            // The method's span (the graph may start it at its first attribute), with any attributes just above it.
            var first = n.Line - 1;
            while (first > 0 && Attribute().IsMatch(lines[first - 1])) first--;
            var end = n.EndLine >= n.Line ? Math.Min(n.EndLine, lines.Length) : Math.Min(n.Line + BodyLines, lines.Length);
            var span = lines[first..end].Select(l => l.TrimEnd()).ToList();
            var rows = span.Where(l => DataRow().IsMatch(l)).ToList();
            var body = span.Where(l => !DataRow().IsMatch(l)).ToList();
            var text = string.Join("\n", span) + "\n" + n.Name;
            var shared = words.Count(w => text.Contains(w, StringComparison.OrdinalIgnoreCase));
            found.Add(new Found(n, d, rows, body, shared));
        }
        // Data rows show the forms best; then the ticket's own words; then the nearest.
        return [.. found.OrderByDescending(f => f.Rows.Count > 0).ThenByDescending(f => f.Shared).ThenBy(f => f.Depth).ThenByDescending(f => f.Rows.Count)
            .ThenBy(f => f.Node.File, StringComparer.Ordinal).ThenBy(f => f.Node.Line)];
    }

    /// <summary>The ticket's distinctive words: letters and digits, at least 3 long, the commonest English ones left out.</summary>
    static HashSet<string> Words(string text) =>
        [.. WordRx().Matches(text).Select(m => m.Value).Where(w => w.Length >= 3 && !Common.Contains(w.ToLowerInvariant())).Select(w => w.ToLowerInvariant())];

    static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "the", "and", "for", "with", "that", "this", "from", "are", "was", "were", "not", "but", "have", "has", "had", "when", "what",
        "which", "will", "would", "should", "can", "could", "into", "than", "then", "there", "their", "they", "you", "your", "our",
        "all", "any", "one", "its", "also", "some", "such", "only", "other", "more", "most", "very", "just", "like", "been", "being",
    };

    static string Fence(string file) => Path.GetExtension(file).TrimStart('.') switch { "cs" => "csharp", "ts" or "tsx" => "ts", "js" or "jsx" => "js", "py" => "python", var e => e };

    [GeneratedRegex(@"^\s*\[")]
    private static partial Regex Attribute();

    [GeneratedRegex(@"^\s*\[\s*(TestCase|InlineData|TestCaseSource|MemberData|ClassData|Values|DataRow)\b")]
    private static partial Regex DataRow();

    [GeneratedRegex(@"[\p{L}\p{N}][\p{L}\p{N}\-]*")]
    private static partial Regex WordRx();
}
