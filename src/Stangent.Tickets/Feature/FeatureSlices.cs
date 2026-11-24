using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Pages;

namespace Stangent.Tickets.Feature;

/// <summary>
/// D426 (3), D452: code, not an AI planner, puts a feature's approved acceptance tests into slices. **One slice per
/// feature** (D450 measured slicing against one slice and the frozen bar kept one): every test, unit and integration
/// before browser, its level the highest of theirs, every criterion; its fixer gets each target's commands. Each test in
/// exactly one slice, checked. The loop still runs a <c>slices.json</c> of several slices in order (a harness writes one);
/// code cuts a feature again only once a measured feature needs it (D343).
/// </summary>
public static class FeatureSlices
{
    public const string Schema = "feature-slices.v1.json";

    public static string File(TicketPaths paths) => Path.Combine(paths.Dir, "slices.json");
    public static JsonObject? Load(TicketPaths paths) => PageRun.LoadJson(File(paths)) as JsonObject;

    static int Rank(string level) => Array.IndexOf(AcceptanceTests.Levels, level);

    /// <param name="graph">The graph with the acceptance tests in it (built after they were written), for the waves; null
    /// gives every slice its own wave.</param>
    public static JsonObject Build(StangentRepo repo, string key, CodeGraph? graph)
    {
        var paths = new TicketPaths(repo.Root, key);
        var record = AcceptanceTests.LoadApproved(repo.Root, key);
        var tests = record["tests"]!.AsArray().OfType<JsonObject>().Select((t, i) => (t, i))
            .OrderBy(x => Rank((string)x.t["level"]!)).ThenBy(x => x.i).Select(x => x.t).ToList();
        if (tests.Count == 0)
            throw new StangentException("no_tests", $"{key}'s approved record lists no acceptance test, so there is nothing to slice (a stangent bug: an empty list is refused when written).", ExitCodes.Failed);
        var files = graph is null ? null : Reach(graph, tests);
        var slices = new JsonArray(new JsonObject
        {
            ["n"] = 1, ["level"] = (string)tests.MaxBy(t => Rank((string)t["level"]!))!["level"]!, ["target"] = (string)tests[0]["target"]!,
            ["criterion"] = string.Join("; ", tests.Select(t => (string)t["criterion"]!).DistinctBy(Norm)),
            ["tests"] = new JsonArray([.. tests.Select(t => (JsonNode)(int)t["n"]!)]),
            ["files"] = files is null ? null : new JsonArray([.. files.Select(f => (JsonNode)f)]),
        });
        // Every test in exactly one slice (D426 (3)).
        var placed = slices.SelectMany(x => x!["tests"]!.AsArray().Select(n => (int)n!)).ToList();
        var all = tests.Select(t => (int)t["n"]!).ToList();
        if (placed.Count != placed.Distinct().Count() || !placed.Order().SequenceEqual(all.Order()))
            throw new StangentException("bad_slices", $"The slices don't hold each acceptance test exactly once (a stangent bug): {string.Join(", ", placed)} for {string.Join(", ", all)}.", ExitCodes.Failed);
        var waves = new List<List<int>> { new() { 1 } };

        var result = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = paths.Key, ["testsHash"] = TestsHash(record), ["slices"] = slices,
            ["waves"] = new JsonArray([.. waves.Select(w => (JsonNode)new JsonArray([.. w.Select(n => (JsonNode)n)]))]),
        };
        var errors = SchemaRegistry.Embedded.Validate(Schema, result.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_slices", "The slices broke their contract (a stangent bug).", ExitCodes.Failed, errors);
        Quotes.WriteAtomic(File(paths), CanonicalJson.Serialize(result));
        return result;
    }

    /// <summary>The approved tests the slices were built from: each test's number, file, name and file hash.</summary>
    public static string TestsHash(JsonObject record) => CanonicalJson.Hash(string.Join("\n", record["tests"]!.AsArray().OfType<JsonObject>()
        .Select(t => $"{(int)t["n"]!}|{t["testFile"]}|{t["testName"]}|{t["hash"]}")));

    static string Norm(string s) => Regex.Replace(Quotes.Normalize(s).ToLowerInvariant(), @"\s+", " ").Trim();

    /// <summary>
    /// The code files a slice's tests reach, following the graph's lines forward from each test (what it calls, uses,
    /// routes to …). Null when a test isn't in the graph: its reach is unknown, so the slice runs on its own.
    /// </summary>
    public static List<string>? Reach(CodeGraph graph, IReadOnlyList<JsonObject> tests)
    {
        var outgoing = graph.AllEdges.Where(e => EdgeKind.Propagating.Contains(e.Kind)).ToLookup(e => e.Source, StringComparer.Ordinal);
        var nodes = graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal);
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in tests)
        {
            var file = (string)t["testFile"]!;
            var last = ((string)t["testName"]!).Split('.')[^1];
            var start = nodes.Values.FirstOrDefault(n => n.IsTest && n.File == file && n.Kind == NodeKind.Method
                && (n.Name.Split('.')[^1] == last || n.Name == (string)t["testName"]!));
            if (start is null) return null;
            var seen = new HashSet<string>(StringComparer.Ordinal) { start.Id };
            var queue = new Queue<string>([start.Id]);
            while (queue.TryDequeue(out var id))
                foreach (var e in outgoing[id])
                    if (seen.Add(e.Target) && nodes.TryGetValue(e.Target, out var n))
                    {
                        if (!n.IsTest && n.File is { } f) files.Add(f);
                        queue.Enqueue(e.Target);
                    }
        }
        return [.. files];
    }
}
