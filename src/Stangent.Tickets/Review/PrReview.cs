using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Graph.Impact;
using Stangent.Spec.Tests;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Review;

/// <summary>
/// Phase 6 layer 1 (D539–D545, <c>phases/6-pr.md</c>): the review of one change for a senior, built by code from what earlier
/// phases keep. What it touches (areas and flows), its impact (untouched callers, where a changed value goes, the PM's rulings
/// it touches), the tests (<c>tests pick</c>'s level, ⚠ on a changed path of a critical flow no test checks), changed test
/// expectations (D447 (b)), the repo's linters, and the fix agent's run when one made it. Contract <c>pr-review</c> v1; a
/// Markdown view; posted by layer 2 (<see cref="PrPost"/>); the AI standards check under a cap is layer 3 (<see cref="PrStandards"/>);
/// what the change does, before → after, by AI under the same cap is D561 (<see cref="PrExplain"/>). It points at risk; it never says whether
/// the code is right and never blocks.
/// </summary>
public static partial class PrReview
{
    public const string Contract = "pr-review";
    public const int Version = 1;
    /// <summary>D545 (1): the impact list's lines before the rest becomes a count.</summary>
    public const int ImpactLines = 10;
    /// <summary>D545 (2): the places a changed value's walk lists.</summary>
    public const int ValuePlaces = 10;
    static readonly StringComparer O = StringComparer.Ordinal;

    /// <summary>Inputs that aren't the repo's own files: the linters' runner, so tests can stand in for node and dotnet; the AI
    /// standards check's cap (<c>--max-cost</c>; else <c>review.maxCost</c>, D542 (2)).</summary>
    public sealed record Options(ICommandRunner? Runner = null, string? MaxCost = null);

    public static JsonObject Run(StangentRepo repo, CodeGraph graph, string baseRef, string? headRef, Options? options = null)
    {
        var root = repo.Root;
        // D555 (6): the change a PR shows is from where its branch left the base (GitHub's three-dot diff), not the base's tip:
        // a base that moved on since would otherwise show its own new commits as the change, undone.
        var from = MergeBase(root, baseRef, headRef);
        var change = TestPick.Read(root, from ?? baseRef, headRef);
        var coverage = TestCoverage.Load(root);
        var pick = TestPick.Pick(root, graph, coverage, change.BaseSha, change.HeadSha, change.Hunks, change.Files);
        var impact = new ImpactAnalyzer(graph);
        var points = ChangedPoints(impact, graph, change);
        var map = TryMap(root);
        var flows = FlowIndex.Load(root);
        var touched = Touch(flows, change, points);
        var stale = Stale(change.BaseSha, coverage, flows, graph);
        // No merge base (a shallow clone, unrelated histories): read from the base's tip, and say so (fresh check).
        if (from is null && Git.Run(root, $"rev-parse --verify {baseRef}^{{commit}}") is not null)
            stale.Add($"no merge base of {baseRef} and the head (a shallow clone?): the change is read from {baseRef}'s tip, so commits the base gained since may show as the change, undone");

        var result = new JsonObject
        {
            ["contract"] = Contract, ["version"] = Version,
            ["base"] = change.BaseSha, ["head"] = change.HeadSha ?? "working tree",
            ["baseRef"] = baseRef,
            ["files"] = new JsonArray([.. change.Files.Select(f => (JsonNode)f)]),
            ["stale"] = new JsonArray([.. stale.Select(s => (JsonNode)s)]),
        };
        result["touches"] = Touches(map, flows, touched);
        result["impact"] = Impact(graph, impact, flows, map, points, touched, root, change.Files);
        // D561: what the change does, before → after, by AI under the cap; first, so a cap that runs out has explained it.
        var context = new PrExplain.Context(RunsWords(result["touches"]!.AsObject()), CallerWords(result["impact"]!.AsObject()));
        result["explain"] = PrExplain.Section(repo, change.BaseSha, change.HeadSha, options?.MaxCost, context, out var explainNext);
        result["tests"] = Tests(pick, map, flows, touched, stale.Count > 0);
        var lineComments = new JsonArray();
        foreach (var w in result["tests"]!["warnings"]!.AsArray().OfType<JsonObject>())
            if ((string?)w["at"] is { } at && NewSide(change, at) is { } newAt)
                lineComments.Add(Comment("untested-critical", newAt, $"⚠ Critical behaviour changed with no real test: {w["area"]} › {w["flow"]}, \"{w["path"]}\". {MarkWords((string)w["mark"]!)}. Ask for a test, or accept the risk.", $"{w["flowId"]} {w["path"]}"));
        var flags = TestFlags.Find(root, graph, change);
        foreach (var f in flags) lineComments.Add(f.ToComment());
        result["testChanges"] = new JsonArray([.. flags.Select(f => (JsonNode)f.ToJson())]);
        var lint = Linters(root, change, options?.Runner);
        foreach (var f in lint.Findings) lineComments.Add(Comment("linter", f.At, $"{f.Tool} {f.Rule}: {f.Message} (a problem this change adds, found by the repo's own linter).", $"{f.Tool} {f.Rule} {f.Message}"));
        result["linters"] = new JsonObject { ["result"] = lint.Result, ["summary"] = lint.Summary };
        result["standards"] = PrStandards.Section(repo, change.BaseSha, change.HeadSha, options?.MaxCost, lineComments, out var next);
        result["fixRuns"] = FixRuns.Find(root, change);
        result["lineComments"] = lineComments;
        result["summary"] = Summary(result);
        // D557, D561: an AI step under way, for plugin/scripts/pr-review-run.sh: the explainer's first, then the rules reviewer's.
        if ((explainNext ?? next) is { } first) result["next"] = first;
        return result;
    }

    /// <summary>The merge base of <paramref name="baseRef"/> and the head (the working tree: <c>HEAD</c>); null when git has
    /// none or the refs aren't revisions (<see cref="TestPick.Read"/> then says why).</summary>
    static string? MergeBase(string root, string baseRef, string? headRef)
    {
        static bool Bad(string r) => r.Length == 0 || r.StartsWith('-') || r.Contains(' ');
        if (Bad(baseRef) || headRef is { } h && Bad(h)) return null;
        return Git.Run(root, $"merge-base {baseRef} {headRef ?? "HEAD"}")?.Trim() is { Length: >= 40 } sha ? sha : null;
    }

    // ---- changed points ---------------------------------------------------------------------------------------------------

    /// <summary>A changed graph point at the base and the old-side lines of it the change touches.</summary>
    public sealed record Point(Node Node, IReadOnlySet<int> Lines);

    /// <summary>Every point at the base a hunk's old side touches (a pure insertion: the point holding the line before it).</summary>
    static List<Point> ChangedPoints(ImpactAnalyzer impact, CodeGraph graph, TestPick.Change change)
    {
        var byId = new Dictionary<string, (Node Node, HashSet<int> Lines)>(O);
        foreach (var h in change.Hunks.Where(h => h.OldFile is not null))
        {
            var from = Math.Max(1, h.OldFrom);
            var to = Math.Max(from, h.OldFrom + Math.Max(h.OldCount, 1) - 1);
            foreach (var n in impact.AtLines(h.OldFile!, from, to).Where(n => n.Kind is not NodeKind.Type and not NodeKind.File and not NodeKind.Project))
            {
                var e = byId.TryGetValue(n.Id, out var x) ? x : byId[n.Id] = (n, new HashSet<int>());
                for (var l = from; l <= to; l++) e.Lines.Add(l);
            }
        }
        return [.. byId.Values.Select(v => new Point(v.Node, v.Lines)).OrderBy(p => p.Node.File, O).ThenBy(p => p.Node.Line)];
    }

    /// <summary>The old-side lines a change removes or replaces, per file (insertions mark none: no line of the base changed).</summary>
    internal static Dictionary<string, HashSet<int>> OldLines(TestPick.Change change)
    {
        var lines = new Dictionary<string, HashSet<int>>(O);
        foreach (var h in change.Hunks.Where(h => h.OldFile is not null && h.OldCount > 0))
        {
            var set = lines.TryGetValue(h.OldFile!, out var s) ? s : lines[h.OldFile!] = [];
            for (var l = h.OldFrom; l < h.OldFrom + h.OldCount; l++) set.Add(l);
        }
        return lines;
    }

    /// <summary>A base <c>path:line</c> moved to the head's numbering, for a comment on the diff's new side: the line a replacing
    /// hunk puts there, else the line shifted by the hunks above it. Null when the line was deleted with nothing in its place.</summary>
    internal static string? NewSide(TestPick.Change change, string at)
    {
        var colon = at.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(at[(colon + 1)..], out var line)) return null;
        var file = at[..colon];
        var shift = 0;
        foreach (var h in change.Hunks.Where(h => h.OldFile == file).OrderBy(h => h.OldFrom))
        {
            if (h.OldCount > 0 && line >= h.OldFrom && line < h.OldFrom + h.OldCount)
                return h.NewCount == 0 || h.NewFile is null ? null : $"{h.NewFile}:{h.NewFrom + Math.Min(line - h.OldFrom, h.NewCount - 1)}";
            var end = h.OldCount == 0 ? h.OldFrom : h.OldFrom + h.OldCount - 1;
            if (end < line) shift += h.NewCount - h.OldCount;
        }
        return $"{file}:{line + shift}";
    }

    static TestPages.TestMap? TryMap(string root)
    {
        try { return File.Exists(Path.Combine(root, "specs", "flows", "index.json")) ? TestPages.Load(root) : null; }
        catch (StangentException) { return null; }
    }

    /// <summary>D540 (6): what doesn't describe the PR's base, so its ⚠ list is unsure; each says which parts of the review it may
    /// throw off (bar 4's retry, D561: a note that said only which commit read as housekeeping).</summary>
    static List<string> Stale(string baseSha, TestCoverage? coverage, FlowIndex flows, CodeGraph graph)
    {
        var stale = new List<string>();
        if (graph.Commit.Length > 0 && graph.Commit != baseSha)
            stale.Add($"the code map was built at {Short(graph.Commit)}, not at this change's base {Short(baseSha)}: who calls the changed code, where its values go and which tests run it may be off");
        if (coverage is null) stale.Add("no test coverage recorded (.stangent/coverage.json; `stangent tests coverage` at the base makes it): which tests run the changed code is a guess from the code map");
        else if (coverage.Commit.Length > 0 && coverage.Commit != baseSha)
            stale.Add($"test coverage was recorded at {Short(coverage.Commit)}, not at this change's base {Short(baseSha)}: which tests run the changed code may be off");
        if (flows.Exists && flows.Commit is { Length: > 0 } fc && fc != baseSha)
            stale.Add($"the app's flows were built at {Short(fc)}, not at this change's base {Short(baseSha)}: where it runs may be off");
        return stale;
    }

    static string Short(string sha) => sha.Length > 10 ? sha[..10] : sha;

    internal static JsonObject Comment(string kind, string at, string body, string key) => new()
    {
        ["kind"] = kind, ["at"] = at, ["body"] = body,
        // D539 (4): a re-run never posts the same line finding twice; keyed by kind, rule and the line's text, not its number.
        ["key"] = $"{kind}:{TestCoverage.Hash(key)[..12]}",
    };

    static string MarkWords(string mark) => mark switch
    {
        "none" => "No test reaches it (❌)",
        "runs" => "Tests run it, but none fails when it breaks (runs only)",
        _ => mark,
    };
}
