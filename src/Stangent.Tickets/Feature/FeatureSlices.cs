using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Pages;

namespace Stangent.Tickets.Feature;

/// <summary>
/// D426 (3): code, not an AI planner, groups a feature's approved acceptance tests into slices. One slice per acceptance
/// criterion and test target; unit and integration slices first, browser slices last (the screen sits on top); each
/// test in exactly one slice, checked. <c>waves</c> says which slices could run side by side: only those whose tests the
/// graph holds and whose reached code files are disjoint, and never a browser slice beside an earlier level's. The loop
/// runs them one after another on one branch (two fixers in one worktree at once would collide).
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
        var tests = record["tests"]!.AsArray().OfType<JsonObject>().ToList();
        var groups = tests.Select((t, i) => (t, i)).GroupBy(x => (Norm((string)x.t["criterion"]!), (string)x.t["target"]!))
            .Select(g => g.Select(x => x.t).ToList())
            .Select((g, order) => (Tests: g, Order: order))
            .OrderBy(g => Rank((string)g.Tests[0]["level"]!)).ThenBy(g => g.Order).ToList();

        var slices = new JsonArray();
        var reach = new List<List<string>?>();
        for (var s = 0; s < groups.Count; s++)
        {
            var g = groups[s].Tests;
            var files = graph is null ? null : Reach(graph, g);
            reach.Add(files);
            slices.Add(new JsonObject
            {
                ["n"] = s + 1, ["level"] = (string)g[0]["level"]!, ["target"] = (string)g[0]["target"]!, ["criterion"] = (string)g[0]["criterion"]!,
                ["tests"] = new JsonArray([.. g.Select(t => (JsonNode)(int)t["n"]!)]),
                ["files"] = files is null ? null : new JsonArray([.. files.Select(f => (JsonNode)f)]),
            });
        }
        // Every test in exactly one slice (D426 (3)).
        var placed = slices.SelectMany(x => x!["tests"]!.AsArray().Select(n => (int)n!)).ToList();
        var all = tests.Select(t => (int)t["n"]!).ToList();
        if (placed.Count != placed.Distinct().Count() || !placed.Order().SequenceEqual(all.Order()))
            throw new StangentException("bad_slices", $"The slices don't hold each acceptance test exactly once (a stangent bug): {string.Join(", ", placed)} for {string.Join(", ", all)}.", ExitCodes.Failed);

        var waves = new List<List<int>>();
        for (var s = 0; s < groups.Count; s++)
        {
            var last = waves.LastOrDefault();
            var level = (string)slices[s]!["level"]!;
            var joins = last is not null && reach[s] is { } mine
                && last.All(o => reach[o - 1] is { } theirs && !theirs.Intersect(mine, StringComparer.Ordinal).Any()
                    && (level == AcceptanceTests.Browser) == ((string)slices[o - 1]!["level"]! == AcceptanceTests.Browser));
            if (joins) last!.Add(s + 1);
            else waves.Add([s + 1]);
        }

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
