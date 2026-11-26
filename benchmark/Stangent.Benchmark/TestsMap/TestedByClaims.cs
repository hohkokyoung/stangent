using System.Text.Json.Nodes;
using Stangent.Flows;
using Stangent.Graph;

namespace Stangent.Benchmark.TestsMap;

/// <summary>
/// Phase 5 bar 1 (D493 (1)): every claim layer 1 makes, uncapped, for the harness to check against coverage runs. Builds the
/// flows from the clone's graph with the product's own code (<see cref="FlowBuilder"/>, which fills <see cref="TestedBy"/>),
/// and writes each early exit's file and line with every test class whose coverage run executed it (D495), the classes, plus every test case the graph holds
/// (id, project, file, line), for the recall sample.
/// </summary>
public static class TestedByClaims
{
    public static JsonObject Run(string clone)
    {
        var graph = GraphStore.Load(Path.Combine(clone, ".stangent", "graph.sqlite")) ?? throw new InvalidOperationException("no graph in " + clone);
        var set = FlowBuilder.Build(graph, clone);
        var exits = new JsonArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in set.Flows)
            foreach (var sc in f.Scenarios)
            {
                if (sc.Exit is not int x || x < 1 || x > f.Exits.Count) continue;
                var e = f.Exits[x - 1];
                // One row per exit place: shared code's exits appear in many flows with the same point and line.
                var key = $"{e.At.File}:{e.At.Line}|{e.Point}";
                if (!seen.Add(key)) continue;
                exits.Add(new JsonObject
                {
                    ["flow"] = f.Id, ["kind"] = e.Kind, ["what"] = e.What, ["point"] = e.Point, ["file"] = e.At.File, ["line"] = e.At.Line,
                    ["measured"] = sc.NotMeasured is null, ["why"] = sc.NotMeasured,
                    ["tests"] = new JsonArray([.. sc.TestedBy.Select(t => (JsonNode)t)]),
                });
            }
        var cases = TestedBy.Cases(graph, clone);
        var tests = new JsonArray([.. graph.AllNodes.DistinctBy(n => n.Id).Where(n => cases.Contains(n.Id))
            .OrderBy(n => n.Id, StringComparer.Ordinal)
            .Select(n => (JsonNode)new JsonObject { ["id"] = n.Id, ["name"] = n.Name, ["project"] = n.Project, ["file"] = n.File, ["line"] = n.Line })]);
        return new JsonObject
        {
            ["commit"] = graph.Commit, ["flows"] = set.Flows.Count, ["grain"] = "test-class",
            ["classes"] = new JsonArray([.. (TestCoverage.Load(clone)?.Classes ?? []).Select(c => (JsonNode)new JsonObject { ["id"] = c.Id, ["project"] = "project:" + c.Project })]),
            ["exits"] = exits, ["tests"] = tests,
        };
    }
}
