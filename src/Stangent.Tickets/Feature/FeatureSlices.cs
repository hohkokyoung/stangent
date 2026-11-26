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
        // D458 (3): each answered place's test reaches it in the graph that now holds the tests.
        var (places, refused) = PlaceReach(graph, record);
        if (refused.Count > 0)
            throw new StangentException("place_not_reached", $"{refused.Count} place(s) of the value path aren't reached by the unit test named for them: {string.Join("; ", refused)}. "
                + $"Write the tests again with `stangent feature tests {key} --hint \"…\"` (a test that reaches the place, or a line on why it doesn't matter), then approve again (D458).", ExitCodes.Usage, refused);

        var result = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = paths.Key, ["testsHash"] = TestsHash(record), ["slices"] = slices,
            ["waves"] = new JsonArray([.. waves.Select(w => (JsonNode)new JsonArray([.. w.Select(n => (JsonNode)n)]))]),
        };
        if (places.Count > 0) result["places"] = places;
        var errors = SchemaRegistry.Embedded.Validate(Schema, result.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_slices", "The slices broke their contract (a stangent bug).", ExitCodes.Failed, errors);
        Quotes.WriteAtomic(File(paths), CanonicalJson.Serialize(result));
        return result;
    }

    /// <summary>The approved tests the slices were built from: each test's number, file, name and file hash; a guard's
    /// too, marked (D477), so a record with none hashes as before.</summary>
    public static string TestsHash(JsonObject record) => CanonicalJson.Hash(string.Join("\n", record["tests"]!.AsArray().OfType<JsonObject>()
        .Select(t => $"{(int)t["n"]!}|{t["testFile"]}|{t["testName"]}|{t["hash"]}")
        .Concat(AcceptanceTests.Guards(record).Select(t => $"guard {(int)t["n"]!}|{t["testFile"]}|{t["testName"]}|{t["hash"]}"))));

    static string Norm(string s) => Regex.Replace(Quotes.Normalize(s).ToLowerInvariant(), @"\s+", " ").Trim();

    /// <summary>
    /// The code files a slice's tests reach, following the graph's lines forward from each test (what it calls, uses,
    /// routes to …). Null when a test isn't in the graph: its reach is unknown, so the slice runs on its own.
    /// </summary>
    public static List<string>? Reach(CodeGraph graph, IReadOnlyList<JsonObject> tests)
    {
        var (outgoing, nodes) = Index(graph);
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var t in tests)
        {
            if (TestNode(nodes, t) is not { } start) return null;
            foreach (var n in Reached(outgoing, nodes, start).Where(n => !n.IsTest && n.File is not null)) files.Add(n.File!);
        }
        return [.. files];
    }

    static (ILookup<string, Edge> Outgoing, Dictionary<string, Node> Nodes) Index(CodeGraph graph) =>
        (graph.AllEdges.Where(e => EdgeKind.Propagating.Contains(e.Kind)).ToLookup(e => e.Source, StringComparer.Ordinal),
         graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal));

    /// <summary>The graph's point for an acceptance test: a test method in its file, by its full or last name.</summary>
    static Node? TestNode(Dictionary<string, Node> nodes, JsonObject t)
    {
        var file = (string)t["testFile"]!;
        var last = ((string)t["testName"]!).Split('.')[^1];
        return nodes.Values.Where(n => n.IsTest && n.File == file && n.Kind == NodeKind.Method && (n.Name.Split('.')[^1] == last || n.Name == (string)t["testName"]!))
            .OrderBy(n => n.Id, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>Every point the test reaches, following the graph's lines forward from it (what it calls, uses, routes to …).</summary>
    static List<Node> Reached(ILookup<string, Edge> outgoing, Dictionary<string, Node> nodes, Node start)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { start.Id };
        var reached = new List<Node>();
        var queue = new Queue<string>([start.Id]);
        while (queue.TryDequeue(out var id))
            foreach (var e in outgoing[id])
                if (seen.Add(e.Target) && nodes.TryGetValue(e.Target, out var n))
                {
                    reached.Add(n);
                    queue.Enqueue(e.Target);
                }
        return reached;
    }

    /// <summary>
    /// D458 (3): for each place of the value path an approved test answers, whether the graph (rebuilt with the tests)
    /// shows the test reaching it. A unit test that doesn't is refused: the graph follows a unit test's calls into the code,
    /// so a place it never gets to isn't one the test shows. An integration or browser test reaches the code over HTTP or
    /// through the screen, which the lines from a test don't follow, so its "not shown" is recorded, not refused; a test
    /// the graph doesn't hold is unknown.
    /// </summary>
    internal static (JsonArray Places, List<string> Refused) PlaceReach(CodeGraph? graph, JsonObject record)
    {
        var result = new JsonArray();
        var refused = new List<string>();
        var answered = (record["places"] as JsonArray ?? []).OfType<JsonObject>().Where(p => p["test"] is not null).ToList();
        if (answered.Count == 0) return (result, refused);
        var index = graph is null ? default : Index(graph);
        var tests = record["tests"]!.AsArray().OfType<JsonObject>().ToDictionary(t => (int)t["n"]!);
        var reachCache = new Dictionary<int, HashSet<string>?>();
        foreach (var p in answered)
        {
            var n = (int)p["test"]!;
            var t = tests[n];
            if (!reachCache.TryGetValue(n, out var reached))
                reachCache[n] = reached = graph is null || TestNode(index.Nodes, t) is not { } start ? null
                    : [.. Reached(index.Outgoing, index.Nodes, start).Select(x => x.Id)];
            var reach = reached is null ? "unknown" : reached.Contains((string)p["node"]!) ? "reaches" : "not-shown";
            if (reach == "not-shown" && (string)t["level"]! == AcceptanceTests.Unit)
                refused.Add($"{p["id"]} `{p["name"]}` by test {n} `{t["testName"]}`");
            result.Add(new JsonObject { ["id"] = (string)p["id"]!, ["name"] = (string)p["name"]!, ["test"] = n, ["reach"] = reach });
        }
        return (result, refused);
    }
}
