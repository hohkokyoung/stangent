using System.Text.RegularExpressions;
using Stangent.Graph;

namespace Stangent.Flows;

/// <summary>
/// D485 (1), Phase 5 layer 1: which tests reach each scenario of a flow, by code, from the graph. A test reaches a point when
/// the graph's lines lead from the test to it (followed backwards from the point, as <c>graph impact</c>'s "tests that cover it"
/// and D480's nearest tests are). An early exit's scenario is reached through the exit's own point; the main path through the
/// flow's own code: its start and every step that isn't a stop (a hub, a database, a package, a depth or unknown end), so a
/// test of shared code doesn't claim every flow that passes through it. This is "runs", never "checks": a test that reaches the
/// method may not take the exit's branch, and nothing here asserts anything (D492's switch-off check says that).
/// </summary>
public static partial class TestedBy
{
    /// <summary>How far back from a point a test may sit.</summary>
    public const int MaxDepth = 8;

    /// <summary>Fills each scenario's <see cref="Scenario.TestedBy"/> with the ids of the tests that reach it, sorted.</summary>
    public static void Fill(CodeGraph graph, IEnumerable<Flow> flows, string root)
    {
        var cases = Cases(graph, root);
        var incoming = graph.AllEdges.Where(e => EdgeKind.Propagating.Contains(e.Kind)).ToLookup(e => e.Target, StringComparer.Ordinal);
        var nodes = graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal);
        var memo = new Dictionary<string, string[]>(StringComparer.Ordinal);

        string[] Reach(string point)
        {
            if (memo.TryGetValue(point, out var known)) return known;
            var depth = new Dictionary<string, int>(StringComparer.Ordinal) { [point] = 0 };
            var queue = new Queue<string>([point]);
            var tests = new SortedSet<string>(StringComparer.Ordinal);
            while (queue.TryDequeue(out var id))
            {
                if (depth[id] >= MaxDepth) continue;
                foreach (var e in incoming[id])
                {
                    if (depth.ContainsKey(e.Source)) continue;
                    depth[e.Source] = depth[id] + 1;
                    // A test case is a test; other test code (a helper, a fake, a setup method) is followed past to the cases that use it.
                    if (cases.Contains(e.Source)) tests.Add(e.Source);
                    else queue.Enqueue(e.Source);
                }
            }
            return memo[point] = [.. tests];
        }

        foreach (var f in flows)
        {
            var main = MainPoints(f);
            foreach (var sc in f.Scenarios)
            {
                sc.TestedBy.Clear();
                IEnumerable<string> points = sc.Exit is int x && x >= 1 && x <= f.Exits.Count ? [f.Exits[x - 1].Point] : main;
                sc.TestedBy.AddRange(points.Where(p => !string.IsNullOrEmpty(p)).SelectMany(Reach).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
            }
        }
    }

    /// <summary>
    /// The graph's test cases: <c>isTest</c> marks every method of a test project (D238), helpers too, so a case is told by its
    /// own mark: a C# method carrying a test attribute on its own lines or just above them (xUnit, NUnit, MSTest), a TypeScript
    /// <c>it</c>/<c>test</c> case (named <c>Suite › case</c>), a Python <c>test_…</c> function.
    /// </summary>
    public static HashSet<string> Cases(CodeGraph graph, string root)
    {
        var cases = new HashSet<string>(StringComparer.Ordinal);
        var files = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var n in graph.AllNodes.DistinctBy(n => n.Id).Where(n => n.IsTest && n.Kind == NodeKind.Method && n.File is not null))
        {
            if (n.Name.Contains(" › ", StringComparison.Ordinal)) { cases.Add(n.Id); continue; }
            if (n.File!.EndsWith(".py", StringComparison.Ordinal)) { if (n.Name.Split('.')[^1].StartsWith("test_", StringComparison.Ordinal)) cases.Add(n.Id); continue; }
            if (!n.File.EndsWith(".cs", StringComparison.Ordinal)) continue;
            if (!files.TryGetValue(n.File, out var lines))
            {
                var path = Path.Combine(root, n.File);
                try { lines = File.Exists(path) ? File.ReadAllLines(path) : []; }
                catch (IOException) { lines = []; }
                catch (UnauthorizedAccessException) { lines = []; }
                files[n.File] = lines;
            }
            if (n.Line < 1 || n.Line > lines.Length) continue;
            // The graph may start a method at its first attribute: look from there to the line naming the method, and up
            // through the attribute lines just above.
            var name = n.Name.Split('.')[^1];
            var first = n.Line - 1;
            // Blank, comment and #if lines between the attributes and the method don't end them (fresh check).
            while (first > 0 && (AttributeLine().IsMatch(lines[first - 1]) || Between().IsMatch(lines[first - 1]))) first--;
            var last = n.Line - 1;
            while (last < lines.Length - 1 && last < n.Line + 20 && !lines[last].Contains(name + "(", StringComparison.Ordinal) && !lines[last].Contains(name + "<", StringComparison.Ordinal)) last++;
            for (var i = first; i <= last; i++)
                if (TestAttribute().IsMatch(lines[i])) { cases.Add(n.Id); break; }
        }
        return cases;
    }

    [GeneratedRegex(@"^\s*\[")]
    private static partial Regex AttributeLine();

    [GeneratedRegex(@"^\s*(?:$|//|#)")]
    private static partial Regex Between();

    // A test attribute first or later in its list: `[Test]`, `[TestCase("a")]`, `[Category("x"), Test]` (fresh check).
    [GeneratedRegex(@"[\[,]\s*(?:[\w.]+\.)?(?:Fact|Theory|Test|TestCase|TestCaseSource|TestMethod|DataTestMethod)(?:Attribute)?\s*[\](,]")]
    private static partial Regex TestAttribute();

    /// <summary>The flow's own code: its start and the points of its steps that aren't stops.</summary>
    internal static List<string> MainPoints(Flow f)
    {
        var points = new List<string> { f.Start.Point };
        points.AddRange(f.Steps.Where(s => s.Point is not null && s.End is null && s.Kind is not ("package" or "unknown")).Select(s => s.Point!));
        return [.. points.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.Ordinal)];
    }
}
