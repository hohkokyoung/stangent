using Stangent.Graph;

namespace Stangent.Flows;

/// <summary>
/// D485 (1), Phase 5 layer 1, from coverage (D495): which test classes run each scenario of a flow. Read from
/// <c>.stangent/coverage.json</c> (<c>stangent tests coverage</c>: each test class run once with line coverage). An early exit's
/// scenario is run by the classes whose run executed the exit's own line; the main path by those that executed a line of the
/// flow's own code (its start and every step that isn't a stop). A file the coverage run didn't instrument, or that changed
/// since, is "not measured", never guessed: the graph's walk back from an exit was wrong for 146 of 146 sampled claims on Sonarr
/// (D495), so there is no graph fallback. This is "runs", never "checks": D492's switch-off check says that.
/// </summary>
public static class TestedBy
{
    public const string NoCoverage = "no coverage run yet (`stangent tests coverage`)";

    /// <summary>Fills each scenario's <see cref="Scenario.TestedBy"/> (test class ids, sorted) and, when it can't be read,
    /// <see cref="Scenario.NotMeasured"/>.</summary>
    public static void Fill(IEnumerable<Flow> flows, string root, TestCoverage? coverage, TestChecks? checks = null)
    {
        var measured = new Dictionary<string, bool>(StringComparer.Ordinal);
        var hashes = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var f in flows)
        {
            var main = MainLines(f);
            foreach (var sc in f.Scenarios)
            {
                sc.TestedBy.Clear();
                sc.NotMeasured = null;
                sc.Unmeasured = 0;
                sc.CheckedBy.Clear();
                if (coverage is null) { sc.NotMeasured = NoCoverage; continue; }
                var exit = sc.Exit is int x && x >= 1 && x <= f.Exits.Count ? f.Exits[x - 1] : null;
                var lines = exit is not null ? [exit.At] : main;
                var read = lines.Where(a => a.File.Length > 0 && coverage.Measured(root, a.File, measured)).ToList();
                sc.Unmeasured = lines.Count - read.Count;
                if (read.Count == 0)
                {
                    sc.NotMeasured = lines.Any(a => coverage.Files.ContainsKey(a.File))
                        ? $"changed since the coverage run at {Short(coverage.Commit)}"
                        : "not in the coverage run (no .NET test project instruments this code)";
                    continue;
                }
                // An exit written on its condition's own line (`if (x == null) return;`) ran only where every branch there was taken.
                var shared = exit is not null && exit.Conditions.Any(c => c.File == exit.At.File && c.Line == exit.At.Line);
                sc.TestedBy.AddRange(read.SelectMany(a => coverage.ClassesAt(a.File, a.Line, shared)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
                if (exit is not null && checks is not null)
                    sc.CheckedBy.AddRange(checks.ChecksAt(root, exit.At.File, exit.At.Line, hashes).Where(sc.TestedBy.Contains));
            }
        }
    }

    static string Short(string commit) => commit.Length > 7 ? commit[..7] : commit;

    /// <summary>The flow's own code, by line: its start and the steps that aren't stops.</summary>
    internal static List<At> MainLines(Flow f)
    {
        var lines = new List<At> { f.Start.At };
        lines.AddRange(f.Steps.Where(s => s.End is null && s.Kind is not ("package" or "unknown")).Select(s => s.At));
        return [.. lines.Where(a => a.File.Length > 0).DistinctBy(a => (a.File, a.Line))];
    }

    /// <summary>The graph's test cases (<see cref="Graph.TestCases.Find"/>).</summary>
    public static HashSet<string> Cases(CodeGraph graph, string root) => Graph.TestCases.Find(graph, root);

}
