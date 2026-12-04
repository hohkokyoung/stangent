using Stangent.Graph;

namespace Stangent.Flows;

/// <summary>
/// D485 (1), Phase 5 layer 1, from coverage (D495): which test classes run each scenario of a flow. Read from
/// <c>.stangent/coverage.json</c> (<c>stangent tests coverage</c>: each test class run once with line coverage). An early exit's
/// scenario is run by the classes whose run executed the exit's own line; the main path by those that executed a line of the
/// flow's own code (its start and every step that isn't a stop). A file the coverage run didn't instrument, or that changed
/// since, is "not measured", never guessed: the graph's walk back from an exit was wrong for 146 of 146 sampled claims on Sonarr
/// (D495), so there is no graph fallback. This is "runs", never "checks": D492's switch-off check says that (for a main path,
/// through its change steps, D522).
/// </summary>
public static partial class TestedBy
{
    public const string NoCoverage = "no coverage run yet (`stangent tests coverage`)";

    /// <summary>Fills each scenario's <see cref="Scenario.TestedBy"/> (test class ids, sorted) and, when it can't be read,
    /// <see cref="Scenario.NotMeasured"/>. D523 (4): a reader's <c>read-checks</c> counts like a switch-off <c>checks</c>, said so in
    /// <see cref="Scenario.ReadBy"/>; with a <paramref name="graph"/>, a read-only flow's main path takes the reader's verdicts on
    /// its server handler (<see cref="Handlers"/>).</summary>
    public static void Fill(IEnumerable<Flow> flows, string root, TestCoverage? coverage, TestChecks? checks = null, CodeGraph? graph = null)
    {
        var measured = new Dictionary<string, bool>(StringComparer.Ordinal);
        var hashes = new Dictionary<string, string?>(StringComparer.Ordinal);
        Dictionary<string, Node>? nodes = null;
        TestClasses? classes = null;
        foreach (var f in flows)
        {
            var main = MainLines(f);
            foreach (var sc in f.Scenarios)
            {
                sc.TestedBy.Clear();
                sc.NotMeasured = null;
                sc.Unmeasured = 0;
                sc.CheckedBy.Clear();
                sc.ReadBy.Clear();
                sc.Changes = 0;
                sc.ChangesChecked = 0;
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
                if (checks is null) continue;
                // The classes checking one place: by the switch-off check, else by reading (D523 (4)); code's verdict comes first. A
                // read verdict counts only with a graph and while D499's fingerprint holds (D528: the test may have changed since).
                List<string> CheckingAt(At a, Func<string, bool> runs)
                {
                    var code = checks.ChecksAt(root, a.File, a.Line, hashes).Where(runs).ToList();
                    if (graph is null) return code;
                    nodes ??= graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal);
                    classes ??= new TestClasses(graph, root, nodes);
                    var byReading = checks.ReadAt(root, a.File, a.Line, hashes)
                        .Where(v => runs(v.Class) && !code.Contains(v.Class) && v.Fingerprint == classes.ReadFingerprint(a.File, v.Class, coverage, Hash))
                        .Select(v => v.Class).ToList();
                    // Said "read, not seen failing" only where no class was seen failing there.
                    if (code.Count == 0) foreach (var c in byReading) sc.ReadBy.Add(new ReadCheck(c, a.ToString()));
                    return [.. code, .. byReading];
                }
                if (exit is not null)
                    sc.CheckedBy.AddRange(CheckingAt(exit.At, sc.TestedBy.Contains).Order(StringComparer.Ordinal));
                else if (ChangeSteps(f) is { Count: > 0 } steps)
                {
                    // D522: a main path checks only when each of its measured change steps fails some class switched off (or a
                    // reader found a test checking it, D523).
                    var changes = steps.Where(s => coverage.Measured(root, s.At.File, measured)).Select(s => s.At).ToList();
                    var by = changes.Select(a => CheckingAt(a, sc.TestedBy.Contains)).ToList();
                    sc.Changes = changes.Count;
                    sc.ChangesChecked = by.Count(b => b.Count > 0);
                    if (sc.Changes > 0 && sc.ChangesChecked == sc.Changes)
                        sc.CheckedBy.AddRange(by.SelectMany(b => b).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
                    else sc.ReadBy.Clear();
                }
                else if (graph is not null)
                {
                    // D523 (3): a read-only flow's main path has nothing to switch off; a reader's verdict sits on its server handler's
                    // first line, counted for a class that still ran the handler's end. A handler whose first line is also an exit
                    // (an expression body ending `?? throw`) is skipped: the place is the exit's (D528).
                    nodes ??= graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal);
                    foreach (var h in Handlers(f.Start.Point, f.Steps.Select(s => (s.What, s.Point)), nodes))
                    {
                        if (f.Exits.Any(e => e.At.File == h.File && e.At.Line == h.Line) || !coverage.Measured(root, h.File!, measured)) continue;
                        var path = Path.Combine(root, h.File!);
                        if (!File.Exists(path)) continue;
                        var ends = EndLines(h, File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'));
                        var ran = ends.SelectMany(l => coverage.ClassesAt(h.File!, l)).ToHashSet(StringComparer.Ordinal);
                        var at = new At(h.File!, h.Line, "");
                        sc.CheckedBy.AddRange(CheckingAt(at, ran.Contains).Where(c => !sc.CheckedBy.Contains(c) && checks.ChecksAt(root, at.File, at.Line, hashes).Contains(c) == false));
                    }
                    sc.CheckedBy.Sort(StringComparer.Ordinal);
                }
            }
        }

        string Hash(string file) => TestChecks.HashNow(root, file, hashes) ?? "";
    }

    /// <summary>
    /// D592 (2): with no coverage run here (a CI run builds flows from the map alone, D583), each scenario takes the
    /// <c>testedBy</c> the saved flow file (<c>specs/flows/index.json</c> and the file it names) had, when none of the files its
    /// lines sit on changed since the commit those flows were built at; otherwise it says it hasn't been measured since. Without
    /// this the bot PR (D588) would wipe every "tested by" a developer's coverage run saved. A saved index at a commit git doesn't
    /// have changes nothing.
    /// </summary>
    public static void Carry(IEnumerable<Flow> flows, string root)
    {
        if (LoadJson(Path.Combine(root, "specs", "flows", "index.json")) is not System.Text.Json.Nodes.JsonObject index
            || (string?)index["commit"] is not { Length: >= 7 } commit || Git.Run(root, $"cat-file -e {commit}^{{commit}}") is null) return;
        var files = (index["flows"]?.AsArray().OfType<System.Text.Json.Nodes.JsonObject>() ?? [])
            .Where(f => f["id"] is not null && f["file"] is not null).ToDictionary(f => (string)f["id"]!, f => (string)f["file"]!, StringComparer.Ordinal);
        // What changed since then: committed since, and the working tree (a local run). Paths are from the git top; the stangent
        // root may sit below it.
        var prefix = Git.Run(root, "rev-parse --show-prefix")?.Trim() ?? "";
        var changed = (Git.Run(root, $"-c core.quotePath=false diff --name-only --no-renames {commit}") ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => prefix.Length > 0 && p.StartsWith(prefix, StringComparison.Ordinal) ? p[prefix.Length..] : p).ToHashSet(StringComparer.Ordinal);
        foreach (var f in flows)
        {
            if (!files.TryGetValue(f.Id, out var file) || FlowFiles.Expand(LoadJson(Path.Combine(root, file)) as System.Text.Json.Nodes.JsonObject, root) is not { } saved) continue;
            var old = (saved["scenarios"]?.AsArray().OfType<System.Text.Json.Nodes.JsonObject>() ?? [])
                .Where(x => x["name"] is not null).GroupBy(x => (string)x["name"]!).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var main = MainLines(f);
            foreach (var sc in f.Scenarios.Where(sc => sc.NotMeasured == NoCoverage))
            {
                if (!old.TryGetValue(sc.Name, out var was) || was["testedBy"] is not System.Text.Json.Nodes.JsonObject tb) continue;
                var exit = sc.Exit is int x && x >= 1 && x <= f.Exits.Count ? f.Exits[x - 1] : null;
                var lines = exit is not null ? [exit.At] : main;
                var moved = lines.Any(a => changed.Contains(a.File));
                if ((bool?)tb["measured"] == true)
                {
                    if (moved) sc.NotMeasured = $"not measured since {Short(commit)}: its code changed, and this run had no coverage";
                    else { sc.Carried = (System.Text.Json.Nodes.JsonObject)tb.DeepClone(); sc.NotMeasured = null; }
                }
                else if (!moved && (string?)tb["why"] is { Length: > 0 } why) sc.NotMeasured = why;
            }
        }
    }

    static System.Text.Json.Nodes.JsonNode? LoadJson(string path)
    {
        try { return File.Exists(path) ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path)) : null; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>D523 (3): a flow's server handlers: its start when it is a C# method, and each C# action its requests run (a
    /// <c>runs …</c> step), from the graph; each a method node with its file and lines. The key of a read-only main path's
    /// reader verdict is a handler's file and first line.</summary>
    public static List<Node> Handlers(string? start, IEnumerable<(string What, string? Point)> steps, IReadOnlyDictionary<string, Node> nodes) =>
        [.. new[] { start }.Concat(steps.Where(s => s.What.StartsWith("runs ", StringComparison.Ordinal)).Select(s => s.Point))
            .OfType<string>().Where(p => p.Contains("|M:", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal)
            .Select(p => nodes.GetValueOrDefault(p)).OfType<Node>()
            .Where(n => n.File is { } file && file.EndsWith(".cs", StringComparison.Ordinal) && n.Line > 0 && n.EndLine >= n.Line)];

    /// <summary>D523 (3): a handler's own return lines and its last lines (the last line of code in its body and its closing brace),
    /// the lines whose coverage says a test ran it to its end. <paramref name="file"/> is the handler's file, line by line. A
    /// <c>return</c> inside a lambda in the body counts too (known, accepted).</summary>
    public static List<int> EndLines(Node handler, string[] file)
    {
        var result = new List<int>();
        var last = Math.Min(handler.EndLine, file.Length);
        for (var n = handler.Line; n <= last; n++)
            if (ReturnRx().IsMatch(file[n - 1])) result.Add(n);
        if (last >= handler.Line) result.Add(last);
        for (var n = last - 1; n > handler.Line; n--)
        {
            var t = file[n - 1].Trim();
            if (t.Length == 0 || t == "}" || t.StartsWith("//", StringComparison.Ordinal)) continue;
            result.Add(n);
            break;
        }
        return [.. result.Distinct().Order()];
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*return\b")]
    private static partial System.Text.RegularExpressions.Regex ReturnRx();

    static string Short(string commit) => commit.Length > 7 ? commit[..7] : commit;

    /// <summary>The flow's own code, by line: its start and the steps that aren't stops.</summary>
    internal static List<At> MainLines(Flow f)
    {
        var lines = new List<At> { f.Start.At };
        lines.AddRange(f.Steps.Where(s => s.End is null && s.Kind is not ("package" or "unknown")).Select(s => s.At));
        return [.. lines.Where(a => a.File.Length > 0).DistinctBy(a => (a.File, a.Line))];
    }

    /// <summary>D522: the flow's change steps in C# (a save, a message sent, work queued, a file written or deleted, a push, an
    /// outside call), one per place: what `stangent tests check` skips to switch a main path off.</summary>
    public static List<Step> ChangeSteps(Flow f) => [.. f.Steps
        .Where(s => s.At.File.EndsWith(".cs", StringComparison.Ordinal) && s.At.Line > 0 && IsChange(s.Kind, s.What))
        .DistinctBy(s => (s.At.File, s.At.Line))];

    /// <summary>D522: a change step's kind and sentence: a save, a message sent, work queued, a file, a push, an outside call.</summary>
    public static bool IsChange(string kind, string what) =>
        kind is "queue" or "file" or "push" or "outside-call" or "message" || (kind == "database" && what.StartsWith("saves", StringComparison.Ordinal));

    /// <summary>The graph's test cases (<see cref="Graph.TestCases.Find"/>).</summary>
    public static HashSet<string> Cases(CodeGraph graph, string root) => Graph.TestCases.Find(graph, root);

}
