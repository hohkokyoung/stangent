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
    /// <summary><paramref name="MapRoot"/>: the checkout holding the map (D565, <see cref="PrMap"/>), whose flows the review reads;
    /// else the repo's own.
    /// <paramref name="OtherPrs"/>: the other open PRs to compare with (D564 (2); the CLI's read them from GitHub when posting);
    /// null, not checked, and <paramref name="OtherPrsWhy"/> says why.
    /// <paramref name="Kept"/>: the AI sections read back from the summary posted on the PR (D581 (2), <see cref="PrKept"/>);
    /// used when its change key is this change's, so a re-run or a re-review after a merge spends nothing.
    /// <paramref name="FreeOnly"/>: no AI step is prepared whatever the cap says (Phase 7's re-reviews after a merge, D581 (2)).</summary>
    public sealed record Options(ICommandRunner? Runner = null, string? MaxCost = null, string? MapRoot = null,
        Func<IReadOnlyList<PrOthers.Other>>? OtherPrs = null, string? OtherPrsWhy = null, JsonObject? Kept = null, bool FreeOnly = false);

    public static JsonObject Run(StangentRepo repo, CodeGraph graph, string baseRef, string? headRef, Options? options = null)
    {
        var root = repo.Root;
        // D555 (6): the change a PR shows is from where its branch left the base (GitHub's three-dot diff), not the base's tip:
        // a base that moved on since would otherwise show its own new commits as the change, undone.
        var from = TestPick.MergeBase(root, baseRef, headRef);
        var change = TestPick.Read(root, from ?? baseRef, headRef);
        var coverage = TestCoverage.Load(root);
        var pick = TestPick.Pick(root, graph, coverage, change.BaseSha, change.HeadSha, change.Hunks, change.Files);
        var impact = new ImpactAnalyzer(graph);
        var points = ChangedPoints(impact, graph, change);
        var map = TryMap(root);
        // D565: the flows come with the map, from its checkout of the base's tip; the PM's decisions stay the repo's own.
        var flows = FlowIndex.Load(options?.MapRoot ?? root);
        var touched = Touch(flows, change, points);
        // D565 (3): an input at another commit matters only when the PR's own files differ there (both sides of a rename).
        var prFiles = change.Files.Concat(change.Hunks.SelectMany(h => new[] { h.OldFile, h.NewFile }).OfType<string>()).Distinct(O).ToList();
        var (stale, staleInputs) = Stale(root, change.BaseSha, baseRef, prFiles,
            [new("map", graph.Commit), new("flows", flows.Exists ? flows.Commit ?? "" : ""), new("coverage", coverage?.Commit ?? "")]);
        if (coverage is null) stale.Add("no test coverage recorded (.stangent/coverage.json; `stangent tests coverage` on the base makes it): which tests run the changed code is a guess from the code map");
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
            ["staleInputs"] = staleInputs,
            // D565 (2): the `main` the change is laid on: the map's commit, named by the base when it is the base's tip.
            ["reviewedAgainst"] = graph.Commit.Length == 0 ? null : new JsonObject
            {
                // Named only when the base is a branch (`main`, `origin/main`), not a commit however written (`abc123^`).
                ["ref"] = Git.Run(root, $"rev-parse --verify --quiet {baseRef}^{{commit}}")?.Trim() == graph.Commit
                    && Git.Run(root, $"rev-parse --symbolic-full-name {baseRef}")?.Trim() is { } full && full.StartsWith("refs/", StringComparison.Ordinal) ? baseRef : null,
                ["commit"] = graph.Commit,
            },
        };
        result["touches"] = Touches(map, flows, touched);
        result["impact"] = Impact(graph, impact, flows, map, points, touched, root, change.Files);
        // D564 (2), D566: other open PRs on the same code, from the map and their diffs; named here only.
        var added = change.Hunks.SelectMany(h => h.Text.Where((_, i) => h.Kinds is { } k && i < k.Count && k[i] == '+')).ToList();
        // A GitHub failure here never fails the review: the section says it couldn't read them (fresh check).
        IReadOnlyList<PrOthers.Other>? others = null;
        var othersWhy = options?.OtherPrsWhy ?? "only when posting to a PR (--pr N --post)";
        try { others = options?.OtherPrs?.Invoke(); }
        catch (StangentException e) { othersWhy = $"couldn't read them from GitHub ({e.Message.Split(". ")[0].TrimEnd('.')})"; }
        result["otherPrs"] = PrOthers.Section(graph, points, prFilesForOthers(), added, others, othersWhy, PrOthers.Shifter(root, graph.Commit));
        List<string> prFilesForOthers() => [.. change.Hunks.Select(h => h.OldFile).OfType<string>().Concat(change.Files).Distinct(O)];
        // D581 (2): the AI sections of the summary already on the PR, when they were made for this same change (its diff from
        // the merge base): kept, and no AI step is prepared. An empty cap is "no cap chosen" (PrStandards.Choose), so a free-only
        // review never falls back to review.maxCost.
        var key = PrKept.KeyOf(change);
        result["changeKey"] = key;
        var kept = options?.Kept is { } k && (string?)k["key"] == key ? k : null;
        var maxCost = kept is not null ? "" : options?.FreeOnly == true ? PrStandards.Free : options?.MaxCost;
        // D561: what the change does, before → after, by AI under the cap; first, so a cap that runs out has explained it.
        var context = new PrExplain.Context(RunsWords(result["touches"]!.AsObject()), CallerWords(result["impact"]!.AsObject()),
            Rules(result["impact"]!["rulings"] as JsonObject));
        JsonObject? explainNext = null, secondNext = null;
        if (kept is not null) PrKept.Restore(kept, result);
        else
        {
            result["explain"] = PrExplain.Section(repo, change.BaseSha, change.HeadSha, maxCost, context, out explainNext);
            // D574: once explained, a blind second reader on the same input; once read, the two risk lists compared by the lines
            // they cite and a "prove it" check on each they disagree on; then the review's risks are the merged list.
            secondNext = SecondReading(repo, change, maxCost, context, result);
        }
        // D563 (2): each risk on a changed line of a flow the PM ranked critical is lifted within its kind.
        MarkCritical(result["explain"] as JsonObject, change, CriticalLines(map, flows, change, points, touched));
        // D571: each cite's side of the diff (R: a line the change adds, by its head number; L: one it removes), for the links.
        result["citeSides"] = CiteSides(result["explain"] as JsonObject, change);
        result["tests"] = Tests(pick, map, flows, touched, stale.Count > 0);
        // D563 (1): the test files the change adds or edits, a fact from the diff ("Tests added: none").
        var graphTests = graph.AllNodes.Where(n => n.IsTest && n.File is not null).Select(n => n.File!).ToHashSet(O);
        result["tests"]!["testFiles"] = new JsonArray([.. change.Hunks.Select(h => h.NewFile).OfType<string>().Distinct(O)
            .Where(f => TestFlags.IsTestFile(f, graphTests)).Order(O).Select(f => (JsonNode)f)]);
        result["tests"]!["marked"] = Marked(root, map, touched, change.Hunks.SelectMany(h => new[] { h.NewFile, h.OldFile }).OfType<string>());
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
        JsonObject? next = null;
        if (kept is not null) PrKept.RestoreStandards(kept, result, lineComments);
        else result["standards"] = PrStandards.Section(repo, change.BaseSha, change.HeadSha, maxCost, lineComments, out next);
        result["fixRuns"] = FixRuns.Find(root, change);
        result["lineComments"] = lineComments;
        result["summary"] = Summary(result);
        // D557, D561: an AI step under way, for plugin/scripts/pr-review-run.sh: the explainer's first, then the rules reviewer's.
        if ((explainNext ?? secondNext ?? next) is { } first) result["next"] = first;
        return result;
    }

    /// <summary>D574: the second reading (<c>secondRead</c>) and the check (<c>proof</c>), each only once the step before it is
    /// done; the next AI step when one is under way. The explainer's own risks stay as they were until the second reader's are
    /// in; from then on <c>explain.risks</c> is the merged list (who found each, and its check), and <c>explain.ruledOut</c>
    /// what the check proved wrong.</summary>
    static JsonObject? SecondReading(StangentRepo repo, TestPick.Change change, string? maxCost, PrExplain.Context context, JsonObject result)
    {
        if (result["explain"] is not JsonObject explain || (bool?)explain["explained"] != true || change.HeadSha is null) return null;
        var read = PrExplain.Read(repo, change.BaseSha, change.HeadSha, maxCost, context, out var readNext);
        result["secondRead"] = read;
        if (readNext is not null || (bool?)read["read"] != true) return readNext;
        var first = explain["risks"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var second = read["risks"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var unread = (read["notRead"] as JsonArray ?? []).OfType<JsonObject>().Select(n => (string)n["file"]!).ToHashSet(O);
        var pairs = PrRisks.Compare(first, second, c => Split(c) is { } x
            && change.Hunks.Any(h => h.NewFile == x.File && h.NewCount > 0 && h.NewFrom <= x.Line && x.Line < h.NewFrom + h.NewCount) ? 'R' : 'L', unread);
        var disputed = PrRisks.Disputed(pairs);
        JsonObject? proveNext = null;
        JsonObject proof = disputed.Count == 0
            ? new JsonObject { ["checked"] = false, ["why"] = "nothing to check: the two readers named the same risks at the same ratings, none data or broken" }
            : PrExplain.Prove(repo, change.BaseSha, change.HeadSha, maxCost, context, disputed, out proveNext);
        result["proof"] = proof;
        read["compared"] = new JsonObject
        {
            ["both"] = pairs.Count(p => p.Both && !p.RatedApart),
            ["bothRatedApart"] = pairs.Count(p => p.RatedApart),
            ["firstOnly"] = pairs.Count(p => p.Second is null),
            ["secondOnly"] = pairs.Count(p => p.First is null),
        };
        PrRisks.Apply(explain, pairs, proveNext is null ? proof : null);
        return proveNext;
    }

    /// <summary>At most this many rules go to the explainer (fresh check: a change on many flows listed every ruling).</summary>
    internal const int MaxRules = 20;

    /// <summary>D564 (3): the PM's rulings the change touches that state a rule to check it against: the PM's own sentence, else
    /// the document's words only when the PM ruled them right (`fsd-right`, `code-wrong`, `agree`, `confirmed`). A "code right",
    /// "accepted", "restated" or "keep" ruling with no PM words has none: its quote is the document's words the PM rejected
    /// (fresh check: Kavita's "The On Deck row shows up to 50 series.", ruled wrong, would have read as the rule). Not ruled
    /// yet, put off, "not a match", "no difference": none. Numbered R1, R2, … for the explainer, at most <see cref="MaxRules"/>.</summary>
    internal static List<PrExplain.Rule> Rules(JsonObject? rulings)
    {
        var rules = new List<PrExplain.Rule>();
        foreach (var i in rulings?["items"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            if (rules.Count == MaxRules) break;
            var ruling = (string?)i["ruling"];
            if (ruling is null or "" or "not-a-match" or "defer" or "not-a-difference") continue;
            var text = (string?)i["pmWords"] is { Length: > 0 } pm ? pm
                : ruling is "fsd-right" or "code-wrong" or "agree" or "confirmed" ? (string?)i["quote"] : null;
            if (text is not { Length: > 0 } || rules.Any(r => r.Text == text)) continue;
            rules.Add(new PrExplain.Rule($"R{rules.Count + 1}", text, RulingWords(ruling), (string?)i["doc"], (string?)i["section"]));
        }
        return rules;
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

    /// <summary>The start of a <see cref="Stale"/> line for an input made at a commit the repo doesn't have, or (coverage)
    /// before the PR's files last changed.</summary>
    internal const string StaleMap = "the code map was built at ", StaleCoverage = "test coverage was recorded at ", StaleFlows = "the app's flows were built at ";

    /// <summary>An input the review reads that was made at a commit: <c>map</c> (the code graph), <c>flows</c>, <c>coverage</c>.</summary>
    internal sealed record Input(string Name, string Commit);

    static readonly Dictionary<string, (string Noun, string Prefix, string[] Sections, string Off)> Inputs = new(O)
    {
        ["map"] = ("the code map", StaleMap, ["What could break", "Tests"], "who calls the changed code and which tests run it"),
        ["flows"] = ("the app's flows", StaleFlows, ["Where it runs", "Tests"], "where it runs"),
        ["coverage"] = ("test coverage", StaleCoverage, ["Tests"], "which tests run it"),
    };

    /// <summary>D565 (3): an input made at another commit than where the PR started (<paramref name="from"/>, its merge base)
    /// matters only when the PR's own files differ between the two. Inputs at the same commit go in one line. Each line says
    /// what may be off and, when <c>main</c> moved on over the PR's files, to rebase; <c>staleInputs</c> keeps the same as data
    /// for the review's ⚠ line: <c>inputs</c>, <c>commit</c>, <c>files</c>, <c>when</c> (<c>ahead</c>: the input is of a later
    /// <c>main</c>; <c>before</c>: recorded before the files last changed; <c>unknown</c>: a commit the repo doesn't have).</summary>
    internal static (List<string> Lines, JsonArray Inputs) Stale(string root, string from, string baseRef, IReadOnlyCollection<string> prFiles, IEnumerable<Input> inputs)
    {
        var lines = new List<string>();
        var data = new JsonArray();
        foreach (var group in inputs.Where(i => i.Commit.Length > 0 && i.Commit != from).GroupBy(i => i.Commit, O))
        {
            var names = group.Select(i => i.Name).Distinct(O).ToList();
            var nouns = And([.. names.Select(n => Inputs[n].Noun)]);
            var off = And([.. names.Select(n => Inputs[n].Off)]);
            var commit = group.Key;
            if (Git.Run(root, $"cat-file -e {commit}^{{commit}}") is null)
            {
                lines.Add($"{Inputs[names[0]].Prefix}{Short(commit)}, a commit this repo doesn't have{(names.Count > 1 ? $" ({nouns})" : "")}: {off} may be off");
                data.Add(StaleInput(names, commit, [], "unknown"));
                continue;
            }
            // As TestPick reads the PR's files: unquoted, relative to the stangent root (fresh check: `Données.cs`, `mono/app/`).
            var differ = Git.Run(root, $"-c core.quotePath=false diff --name-only -z --no-renames --relative {from} {commit}")?.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToHashSet(O) ?? [];
            var files = prFiles.Where(differ.Contains).Distinct(O).Order(O).ToList();
            if (files.Count == 0) continue;
            var named = Files(files);
            var again = names.Contains("coverage") ? $" (`stangent tests coverage` on `{baseRef}` records it again)" : "";
            // before: made before the PR started; ahead: on the base, after it (rebasing helps); elsewhere: off the base (it can't).
            var when = Git.Run(root, $"merge-base --is-ancestor {commit} {from}") is not null ? "before"
                : Git.Run(root, $"merge-base --is-ancestor {commit} {baseRef}") is not null ? "ahead" : "elsewhere";
            lines.Add(when switch
            {
                "before" => $"{Inputs[names[0]].Prefix}{Short(commit)}, before {named} last changed{(names.Count > 1 ? $" ({nouns})" : "")}: {off} may be off{again}",
                "ahead" => $"`{baseRef}` changed {named} since this PR started ({nouns} {(names.Count == 1 && names[0] != "flows" ? "is" : "are")} of `{baseRef}` at {Short(commit)}): {off} may be off until the PR is rebased; rebase and the review reruns",
                _ => $"{Inputs[names[0]].Prefix}{Short(commit)}, a commit not on `{baseRef}`, where {named} {(files.Count == 1 ? "differs" : "differ")}{(names.Count > 1 ? $" ({nouns})" : "")}: {off} may be off{again}",
            });
            data.Add(StaleInput(names, commit, files, when, baseRef));
        }
        return (lines, data);
    }

    static JsonObject StaleInput(List<string> names, string commit, List<string> files, string when, string? baseRef = null) => new()
    {
        ["inputs"] = new JsonArray([.. names.Select(n => (JsonNode)n)]), ["commit"] = commit,
        ["files"] = new JsonArray([.. files.Select(f => (JsonNode)f)]), ["when"] = when, ["baseRef"] = baseRef,
    };

    /// <summary>Files named in a ⚠: three, then a count of the rest (the JSON keeps them all).</summary>
    internal static string Files(IReadOnlyList<string> files) =>
        files.Count <= 3 ? And([.. files.Select(f => $"`{f}`")]) : $"{string.Join(", ", files.Take(3).Select(f => $"`{f}`"))} and {files.Count - 3} more files";

    /// <summary>The noun and the review's sections an input feeds, for the ⚠ line.</summary>
    internal static (string Noun, string[] Sections) InputWords(string name) => Inputs.TryGetValue(name, out var x) ? (x.Noun, x.Sections) : (name, []);

    /// <summary>D563 (2): the changed lines, each side apart, on a flow the PM ranked critical that the change touches itself
    /// (not through shared code; a shared flow takes the highest rank of the flows that run it, as in the tests' ⚠).</summary>
    static (HashSet<string> Old, HashSet<string> New) CriticalLines(TestPages.TestMap? map, FlowIndex index, TestPick.Change change, List<Point> points, List<Touched> touched)
    {
        var ranks = new Ranks(map, index);
        return CriticalLines([.. touched.Where(t => t.Through is null && ranks.Of(t.Flow.Id) == TestPages.Critical)], change, points);
    }

    /// <summary>The changed lines of <paramref name="critical"/>'s flows: the hunks over a changed point the flow runs (its
    /// start, a step) and over its changed exit and condition lines; the base side as <c>OldFile:l</c>, the head side as
    /// <c>NewFile:l</c>. A pure insertion is inside a point only when it comes after one of its lines but its last (fresh
    /// check: lines added after a method's closing line aren't that method's).</summary>
    internal static (HashSet<string> Old, HashSet<string> New) CriticalLines(IReadOnlyList<Touched> critical, TestPick.Change change, IReadOnlyList<Point> points)
    {
        var old = new HashSet<string>(O);
        var @new = new HashSet<string>(O);
        void AddHunk(TestPick.Hunk h)
        {
            if (h.OldFile is not null) for (var l = h.OldFrom; l < h.OldFrom + h.OldCount; l++) old.Add($"{h.OldFile}:{l}");
            if (h.NewFile is not null) for (var l = h.NewFrom; l < h.NewFrom + h.NewCount; l++) @new.Add($"{h.NewFile}:{l}");
        }
        static bool Over(TestPick.Hunk h, Node n)
        {
            var end = Math.Max(n.Line, n.EndLine);
            return h.OldCount == 0
                ? n.Line <= h.OldFrom && h.OldFrom < end
                : h.OldFrom <= end && n.Line <= h.OldFrom + h.OldCount - 1;
        }
        bool InSpan(Point p, string? at) => Split(at) is { } x && p.Node.File == x.File && p.Node.Line <= x.Line && x.Line <= Math.Max(p.Node.Line, p.Node.EndLine);
        foreach (var t in critical)
        {
            var f = t.Flow;
            foreach (var p in points.Where(p => p.Node.Id == f.Point || InSpan(p, f.StartAt) || f.Steps.Any(s => s.Point == p.Node.Id || InSpan(p, s.At))))
                foreach (var h in change.Hunks.Where(h => h.OldFile == p.Node.File && Over(h, p.Node)))
                    AddHunk(h);
            foreach (var at in t.Exits.SelectMany(e => e.ConditionAts.Prepend(e.At)))
                if (Split(at) is { } x)
                    foreach (var h in change.Hunks.Where(h => h.OldFile == x.File && h.OldCount > 0 && h.OldFrom <= x.Line && x.Line < h.OldFrom + h.OldCount))
                        AddHunk(h);
        }
        return (old, @new);
    }

    /// <summary>Whether a cite is one of the critical lines, read on the side the change shows it: a line the change adds by
    /// its head-side number, else a line it removes by its base-side number (a cite carries no side; an added line wins, as the
    /// explainer is told to cite <c>+</c> lines by their head number).</summary>
    internal static bool OnCritical(string cite, TestPick.Change change, (HashSet<string> Old, HashSet<string> New) critical)
    {
        if (Split(cite) is not { } x) return false;
        var added = change.Hunks.Any(h => h.NewFile == x.File && h.NewCount > 0 && h.NewFrom <= x.Line && x.Line < h.NewFrom + h.NewCount);
        return added ? critical.New.Contains(cite) : critical.Old.Contains(cite);
    }

    static JsonObject CiteSides(JsonObject? explain, TestPick.Change change)
    {
        var sides = new JsonObject();
        var cites = new[] { "changes", "risks", "rules", "ruledOut" }.SelectMany(k => explain?[k]?.AsArray().OfType<JsonObject>() ?? [])
            .SelectMany(i => i["cites"]?.AsArray().Select(c => (string?)c).OfType<string>() ?? []).Distinct(O);
        foreach (var c in cites)
            if (Split(c) is { } x)
                sides[c] = change.Hunks.Any(h => h.NewFile == x.File && h.NewCount > 0 && h.NewFrom <= x.Line && x.Line < h.NewFrom + h.NewCount) ? "R" : "L";
        return sides;
    }

    /// <summary>Each of the AI's risks that cites a critical line gets <c>onCriticalFlow</c> (D563 (2)).</summary>
    static void MarkCritical(JsonObject? explain, TestPick.Change change, (HashSet<string> Old, HashSet<string> New) critical)
    {
        foreach (var k in explain?["risks"]?.AsArray().OfType<JsonObject>() ?? [])
            k["onCriticalFlow"] = (k["cites"]?.AsArray() ?? []).Any(c => (string?)c is { } at && OnCritical(at, change, critical));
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
