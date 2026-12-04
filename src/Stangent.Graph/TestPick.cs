using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph.Impact;

namespace Stangent.Graph;

/// <summary>
/// Phase 5 layer 4 (D486, D519): the tests one change needs, picked by code. Coverage (<c>.stangent/coverage.json</c>) and the
/// graph describe the base; the diff's old side finds the changed points there. Level 1, targeted: test classes coverage saw
/// run a changed point. Level 2, related: classes that ran its direct callers, and, where coverage can't speak, the test
/// cases the impact walk reaches.
/// Level 3, the full suite, when a rule fires (build or package, migration or schema, startup or configuration, access check,
/// hub). A blind spot raises the level by one only where coverage can't speak and the graph is unsure. Contract
/// <c>test-pick</c> v1. Free, no AI.
/// </summary>
public static partial class TestPick
{
    public const string Contract = "test-pick";
    public const int Version = 1;
    /// <summary>D519 (4): a point with this many direct callers, or run by this share of the test classes, is a hub.</summary>
    public const int HubCallers = 20;
    public const double HubShare = 0.20;
    static readonly StringComparer O = StringComparer.Ordinal;

    /// <summary>One hunk of a diff, both sides: the old side's lines at the base, the new side's at the head, and the text.
    /// <see cref="Kinds"/> says, line by line, whether <see cref="Text"/>'s line was removed (<c>-</c>) or added (<c>+</c>).</summary>
    public sealed record Hunk(string? OldFile, int OldFrom, int OldCount, string? NewFile, int NewFrom, int NewCount, IReadOnlyList<string> Text, IReadOnlyList<char>? Kinds = null);

    /// <summary>A change read from git: both commits (no head: the working tree), its hunks and every file it changes, binary and
    /// untracked ones included, relative to the stangent root.</summary>
    public sealed record Change(string BaseSha, string? HeadSha, IReadOnlyList<Hunk> Hunks, IReadOnlyList<string> Files);

    /// <summary>Parses <c>git diff -U0 --no-renames</c>: every hunk with both sides' lines and its removed and added text.</summary>
    public static List<Hunk> Parse(string diff)
    {
        var result = new List<Hunk>();
        string? oldFile = null, newFile = null;
        Hunk? open = null;
        var text = new List<string>();
        var kinds = new List<char>();
        void Close() { if (open is not null) result.Add(open with { Text = [.. text], Kinds = [.. kinds] }); open = null; text.Clear(); kinds.Clear(); }
        foreach (var line in diff.Split('\n'))
        {
            if (line.StartsWith("diff --git ", StringComparison.Ordinal)) { Close(); oldFile = newFile = null; }
            else if (open is null && line.StartsWith("--- ", StringComparison.Ordinal)) oldFile = Side(line[4..], "a/");
            else if (open is null && line.StartsWith("+++ ", StringComparison.Ordinal)) newFile = Side(line[4..], "b/");
            else if (HunkRx().Match(line) is { Success: true } m)
            {
                Close();
                int N(Group g, int fallback) => g.Success ? int.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture) : fallback;
                open = new Hunk(oldFile, N(m.Groups[1], 0), N(m.Groups[2], 1), newFile, N(m.Groups[3], 0), N(m.Groups[4], 1), []);
            }
            else if (open is not null && (line.StartsWith('+') || line.StartsWith('-'))) { text.Add(line[1..]); kinds.Add(line[0]); }
        }
        Close();
        return result;
    }

    static string? Side(string path, string prefix)
    {
        // git ends the line with a tab when the path has a space (`--- a/My File.cs\t`).
        path = path.TrimEnd('\t', '\r');
        return path == "/dev/null" ? null : path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : path;
    }

    /// <summary>The pick for the change from where the head left <paramref name="baseRef"/> (their merge base) to the head (no
    /// head: the working tree), from the graph and coverage at the base. D586: like <c>pr review</c> (D555 (6)), so a base that
    /// moved on since the branch left it doesn't show its own new commits as the change, undone, and pick tests for them. No
    /// merge base (a shallow clone, unrelated histories): read from the base's tip, and <c>fromMergeBase</c> says so.</summary>
    public static JsonObject Run(string root, CodeGraph graph, TestCoverage? coverage, string baseRef, string? headRef)
    {
        var from = MergeBase(root, baseRef, headRef);
        var c = Read(root, from ?? baseRef, headRef);
        var result = Pick(root, graph, coverage, c.BaseSha, c.HeadSha, c.Hunks, c.Files);
        result["baseRef"] = baseRef;
        result["fromMergeBase"] = from is not null;
        return result;
    }

    /// <summary>The merge base of <paramref name="baseRef"/> and the head (the working tree: <c>HEAD</c>); null when git has
    /// none or the refs aren't revisions (<see cref="Read"/> then says why).</summary>
    public static string? MergeBase(string root, string baseRef, string? headRef)
    {
        static bool Bad(string r) => r.Length == 0 || r.StartsWith('-') || r.Contains(' ');
        if (Bad(baseRef) || headRef is { } h && Bad(h)) return null;
        return Git.Run(root, $"merge-base {baseRef} {headRef ?? "HEAD"}")?.Trim() is { Length: >= 40 } sha ? sha : null;
    }

    /// <summary>Reads <c>base..head</c> (no head: the working tree, untracked files included) from git.</summary>
    public static Change Read(string root, string baseRef, string? headRef)
    {
        if (baseRef.StartsWith('-') || baseRef.Contains(' ') || headRef is { } h0 && (h0.StartsWith('-') || h0.Contains(' ')))
            throw new StangentException("usage", "--base and --head take git revisions.", ExitCodes.Usage);
        var baseSha = Git.Run(root, $"rev-parse --verify {baseRef}^{{commit}}")?.Trim()
            ?? throw new StangentException("not_found", $"No commit '{baseRef}' in {root}.", ExitCodes.NotFound);
        string? headSha = null;
        if (headRef is not null)
            headSha = Git.Run(root, $"rev-parse --verify {headRef}^{{commit}}")?.Trim()
                ?? throw new StangentException("not_found", $"No commit '{headRef}' in {root}.", ExitCodes.NotFound);
        var range = headSha is null ? baseSha : $"{baseSha} {headSha}";
        // Paths unquoted (non-ASCII names as they are), relative to the git top: a stangent root below it keeps only its own.
        var diff = Git.Run(root, $"-c core.quotePath=false diff --no-color --no-ext-diff --no-renames -U0 {range}")
            ?? throw new StangentException("git_failed", $"git diff {range} failed in {root}.", ExitCodes.Failed);
        var prefix = Git.Run(root, "rev-parse --show-prefix")?.Trim() ?? "";
        string? Mine(string? path) => path is null ? null : prefix.Length == 0 ? path : path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : null;
        var hunks = Parse(diff).Select(h => h with { OldFile = Mine(h.OldFile), NewFile = Mine(h.NewFile) }).Where(h => h.OldFile is not null || h.NewFile is not null).ToList();
        // Every changed file, binary ones too (they have no hunks), and untracked files in the working tree.
        var named = (Git.Run(root, $"-c core.quotePath=false diff --name-only -z --no-renames {range}") ?? "").Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(Mine).OfType<string>();
        var added = headSha is null ? (Git.Run(root, "-c core.quotePath=false ls-files -z --others --exclude-standard") ?? "").Split('\0', StringSplitOptions.RemoveEmptyEntries) : [];
        return new Change(baseSha, headSha, hunks, [.. named.Concat(added).Distinct(O)]);
    }

    /// <summary>The pick from hunks already read, plus files changed without hunks (binary, untracked).</summary>
    public static JsonObject Pick(string root, CodeGraph graph, TestCoverage? coverage, string baseSha, string? headSha, IReadOnlyList<Hunk> hunks, IReadOnlyList<string> untracked)
    {
        var impact = new ImpactAnalyzer(graph);
        var nodes = graph.AllNodes.GroupBy(n => n.Id, O).ToDictionary(g => g.Key, g => g.First(), O);
        var blindOwners = graph.AllBlindSpots.Select(b => b.Owner).ToHashSet(O);
        var guessedInto = graph.AllEdges.Where(e => e.Label != Label.Certain).Select(e => e.Target).ToHashSet(O);
        var authOwners = graph.AllFacts.Where(f => f.Kind == "auth").Select(f => f.Owner).ToHashSet(O);
        // Direct callers: what calls the point, and what calls an interface or base method that dispatches to it (DI code calls
        // the interface; no test runs a line of it, so the implementation's callers are the interface's: fresh check).
        var calls = graph.AllEdges.Where(e => e.Kind == EdgeKind.Calls).ToLookup(e => e.Target, e => e.Source, O);
        var dispatchedFrom = graph.AllEdges.Where(e => e.Kind == EdgeKind.DispatchesTo).ToLookup(e => e.Target, e => e.Source, O);
        IEnumerable<string> CallersOf(string id) => calls[id].Concat(dispatchedFrom[id].SelectMany(m => calls[m])).Distinct(O);
        var derived = graph.AllEdges.Where(e => e.Kind == EdgeKind.Inherits).ToLookup(e => e.Target, e => e.Source, O);
        var classes = coverage?.Classes ?? [];
        var ranOf = classes.ToDictionary(c => c.Id, c => c.Ran, O);
        var suite = classes.Sum(c => c.Ran);
        var testDirs = classes.Select(c => Path.GetDirectoryName(c.Project)?.Replace('\\', '/') ?? "").Where(d => d.Length > 0).Distinct(O)
            .Select(d => d + "/").ToList();

        var files = hunks.Select(x => x.NewFile ?? x.OldFile).OfType<string>().Concat(untracked).Distinct(O).Order(O).ToList();
        var testFiles = nodes.Values.Where(n => n.IsTest && n.File is not null).Select(n => n.File!).ToHashSet(O);
        // Where the graph's lines no longer match the base (built at another commit), its points there can't be trusted.
        var stale = new HashSet<string>(O);
        if (graph.Commit.Length > 0 && graph.Commit != baseSha && hunks.Select(x => x.OldFile).OfType<string>().Distinct(O).ToList() is { Count: > 0 } olds)
            foreach (var f in (Git.Run(root, $"diff --name-only --no-renames {graph.Commit} {baseSha} -- {string.Join(' ', olds.Select(Quote))}") ?? string.Join('\n', olds)).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                stale.Add(f);
        var measured = new Dictionary<string, bool>(O);
        bool Measured(string file)
        {
            if (measured.TryGetValue(file, out var known)) return known;
            var ok = coverage is not null && coverage.Files.TryGetValue(file, out var then) && Git.Run(root, $"show {baseSha}:{Quote(file)}") is { } text && TestCoverage.Hash(text) == then;
            return measured[file] = ok;
        }
        HashSet<string> Ran(Node n)
        {
            var set = new HashSet<string>(O);
            // Coverage's lines are read only where its hash matches the base: elsewhere they may point at other code.
            if (coverage is null || n.File is null || !Measured(n.File)) return set;
            for (var line = n.Line; line <= Math.Max(n.Line, n.EndLine); line++) set.UnionWith(coverage.ClassesAt(n.File, line));
            return set;
        }

        var rules = new List<(string Rule, string Why, string At)>();
        var blind = new List<(string Why, string At)>();
        var targeted = new Dictionary<string, string>(O);   // class → why
        var related = new Dictionary<string, string>(O);
        var graphTests = new SortedSet<string>(O);          // test cases outside coverage (TypeScript, a class coverage never ran)
        var changed = new JsonArray();
        var points = new Dictionary<string, Node>(O);

        foreach (var file in files)
        {
            var mine = hunks.Where(x => (x.NewFile ?? x.OldFile) == file).ToList();
            var text = mine.SelectMany(x => x.Text).ToList();
            var name = Path.GetFileName(file);
            var rule = RuleOf(file);
            if (testDirs.Any(d => file.StartsWith(d, StringComparison.Ordinal)) || testFiles.Contains(file))
            {
                // A test project's own build file still changes what every test runs; a test named "Migration…" doesn't.
                if (rule is { Rule: "build or package" }) rules.Add((rule.Value.Rule, rule.Value.Why, file));
                if (!IsCode(file)) { changed.Add(new JsonObject { ["file"] = file, ["kind"] = "test" }); continue; }
                // Its own classes (the graph's at the base, and any named in its text at the head), every class deriving from
                // them (Sonarr's DbTest: 44 fixtures), and the test cases the impact walk reaches from its changed points (a
                // helper the tests call); matched to coverage's ids, which are the graph's (`Ns.Fixture`1`).
                var source = headSha is null ? ReadFile(root, file) : Git.Run(root, $"show {headSha}:{Quote(file)}");
                source ??= Git.Run(root, $"show {baseSha}:{Quote(file)}");
                var own = nodes.Values.Where(n => n.File == file && n.Kind == NodeKind.Type).Select(n => n.Id).ToList();
                var ids = new HashSet<string>(own.Select(TypeId).OfType<string>().Concat(ClassIds(source ?? "")), O);
                var todo = new Queue<string>(own);
                var seenTypes = new HashSet<string>(own, O);
                while (todo.Count > 0)
                    foreach (var d in derived[todo.Dequeue()])
                        if (seenTypes.Add(d)) { todo.Enqueue(d); if (TypeId(d) is { } did) ids.Add(did); }
                var testOld = mine.Select(x => x.OldFile).FirstOrDefault(f => f is not null);
                if (testOld is not null && !stale.Contains(testOld))
                {
                    var points0 = mine.Where(x => x.OldFile is not null)
                        .SelectMany(x => impact.AtLines(testOld, Math.Max(1, x.OldFrom), Math.Max(1, x.OldFrom + Math.Max(x.OldCount, 1) - 1))).DistinctBy(n => n.Id).ToList();
                    foreach (var t in impact.AffectedWithDepth(points0).Select(a => a.Node).Concat(points0).Where(n => n.IsTest))
                        if (ClassOf(t) is { } cls) ids.Add(cls);
                }
                var hit = ids.Where(ranOf.ContainsKey).ToList();
                foreach (var id in hit) targeted.TryAdd(id, $"its test file changed ({file})");
                // A class new at the head (not a graph type at the base, not abstract) can't be in coverage yet: it runs as itself.
                var fresh = ClassIds(source ?? "").Where(i => !ranOf.ContainsKey(i) && !own.Any(o => TypeId(o) == i)).ToList();
                foreach (var id in fresh) targeted.TryAdd(id, $"a test class coverage hasn't run yet ({file})");
                if (hit.Count == 0 && fresh.Count == 0)
                    blind.Add(($"a changed test file none of whose classes coverage ran ({Path.GetFileName(file)})", file));
                changed.Add(new JsonObject { ["file"] = file, ["kind"] = "test" });
                continue;
            }
            if (rule is { } fileRule) rules.Add((fileRule.Rule, fileRule.Why, file));
            if (!IsCode(file))
            {
                if (RuleOf(file) is null && !IsDocs(file)) blind.Add(($"a changed file no test or graph reads ({name})", file));
                changed.Add(new JsonObject { ["file"] = file, ["kind"] = IsDocs(file) ? "docs" : "other" });
                continue;
            }
            foreach (var line in text.Where(l => StartupLineRx().IsMatch(l)).Take(1)) rules.Add(("startup or configuration", "a changed line registers services", file));
            foreach (var line in text.Where(l => AccessLineRx().IsMatch(l)).Take(1)) rules.Add(("access check", $"a changed line decides access: {line.Trim()}", file));

            var oldFile = mine.Select(x => x.OldFile).FirstOrDefault(f => f is not null);
            var found = new List<Node>();
            if (oldFile is not null && !stale.Contains(oldFile))
                foreach (var x in mine.Where(x => x.OldFile is not null))
                    found.AddRange(impact.AtLines(oldFile, Math.Max(1, x.OldFrom), Math.Max(1, x.OldFrom + Math.Max(x.OldCount, 1) - 1)));
            // The graph was built at another commit and this file changed since (the base moved on after the branch left it,
            // D586 with D565's map of the base's tip): the changed lines can't be placed, so every point in the file counts as
            // changed. More tests than the lines need, never none: the fork trial's PR #1 ran no test this way (D606).
            var wholeFile = oldFile is not null && stale.Contains(oldFile);
            if (wholeFile)
            {
                var inFile = impact.InFile(oldFile!).ToList();
                found.AddRange(inFile.Any(n => n.Kind != NodeKind.Type) ? inFile.Where(n => n.Kind != NodeKind.Type) : inFile);
            }
            found = [.. found.DistinctBy(n => n.Id)];
            var fileMeasured = oldFile is not null && Measured(oldFile);
            var entry = new JsonObject { ["file"] = file, ["kind"] = "code", ["measured"] = fileMeasured };
            if (found.Count == 0 && fileMeasured && coverage is not null)
            {
                foreach (var c in classes.Where(c => c.Lines.ContainsKey(oldFile!))) targeted.TryAdd(c.Id, $"ran {name}, changed outside any method");
                changed.Add(entry);
                continue;
            }
            if (found.Count == 0)
            {
                blind.Add((oldFile is null ? $"a new code file the graph doesn't know yet ({name})"
                    : stale.Contains(oldFile) ? $"the graph was built at another commit and this file changed since ({name})"
                    : $"changed lines the graph has no point for ({name})", file));
                changed.Add(entry);
                continue;
            }
            entry["points"] = new JsonArray([.. found.Select(n => (JsonNode)n.Id)]);
            if (wholeFile)
            {
                entry["wholeFile"] = true;
                blind.Add(($"the graph was built at another commit and this file changed since ({name}): every point in it taken as changed", file));
            }
            changed.Add(entry);
            foreach (var n in found)
            {
                points[n.Id] = n;
                var ran = Ran(n);
                foreach (var c in ran) targeted.TryAdd(c, $"ran {Short(n)}");
                if (!fileMeasured)
                {
                    // Coverage can't speak here: the graph's reach stands in, and an unsure graph raises the level.
                    foreach (var t in impact.AffectedWithDepth([n]).Where(a => a.Node.IsTest)) AddGraphTest(t.Node, targeted, graphTests, ranOf, $"the graph reaches {Short(n)}");
                    if (blindOwners.Contains(n.Id) || guessedInto.Contains(n.Id))
                        blind.Add(($"{Short(n)} is in a file coverage didn't measure and the graph can't see all its callers", $"{n.File}:{n.Line}"));
                }
                if (authOwners.Contains(n.Id)) rules.Add(("access check", $"{Short(n)} carries an access rule", $"{n.File}:{n.Line}"));
                var direct = CallersOf(n.Id).Where(id => nodes.TryGetValue(id, out var cn) && !cn.IsTest).ToList();
                if (direct.Count >= HubCallers) rules.Add(("hub", $"{Short(n)} has {direct.Count} direct callers", $"{n.File}:{n.Line}"));
                else if (classes.Count > 0 && ran.Count >= HubShare * classes.Count) rules.Add(("hub", $"{Short(n)} is run by {ran.Count} of {classes.Count} test classes", $"{n.File}:{n.Line}"));
                foreach (var id in direct)
                    foreach (var c in Ran(nodes[id])) related.TryAdd(c, $"ran {Short(nodes[id])}, which calls {Short(n)}");
            }
        }
        foreach (var c in targeted.Keys) related.Remove(c);

        var distinctRules = rules.DistinctBy(r => (r.Rule, r.At)).ToList();
        var level = distinctRules.Count > 0 ? 3 : related.Count > 0 ? 2 : 1;
        var raised = false;
        if (level < 3 && blind.Count > 0) { level++; raised = true; }
        int Count(IEnumerable<string> ids) => ids.Sum(id => ranOf.GetValueOrDefault(id));
        var picked = level >= 3 ? suite : Count(targeted.Keys) + (level >= 2 ? Count(related.Keys) : 0);
        JsonArray List(Dictionary<string, string> d) => new([.. d.OrderBy(kv => kv.Key, O).Select(kv => (JsonNode)new JsonObject
        {
            ["class"] = kv.Key, ["tests"] = ranOf.TryGetValue(kv.Key, out var r) ? r : null, ["why"] = kv.Value,
        })]);

        return new JsonObject
        {
            ["contract"] = Contract, ["version"] = Version,
            ["base"] = baseSha, ["head"] = headSha ?? "working tree",
            ["coverage"] = coverage is null ? null : new JsonObject { ["commit"] = coverage.Commit, ["classes"] = classes.Count, ["tests"] = suite },
            ["graph"] = new JsonObject { ["commit"] = graph.Commit },
            ["level"] = level,
            ["run"] = level switch { 1 => "level 1: the targeted tests", 2 => "level 2: targeted and related tests", _ => "level 3: the full suite" },
            ["raisedByBlindSpots"] = raised,
            ["rules"] = new JsonArray([.. distinctRules.Select(r => (JsonNode)new JsonObject { ["rule"] = r.Rule, ["why"] = r.Why, ["at"] = r.At })]),
            ["blindSpots"] = new JsonArray([.. blind.DistinctBy(b => b.At + b.Why).Select(b => (JsonNode)new JsonObject { ["why"] = b.Why, ["at"] = b.At })]),
            ["changed"] = changed,
            ["targeted"] = List(targeted),
            ["related"] = List(related),
            ["graphTests"] = new JsonArray([.. graphTests.Select(t => (JsonNode)t)]),
            ["counts"] = new JsonObject
            {
                ["targeted"] = Count(targeted.Keys), ["related"] = Count(related.Keys), ["picked"] = picked, ["suite"] = suite,
                ["share"] = suite == 0 ? null : Math.Round((double)picked / suite, 4),
            },
            ["summary"] = Summary(level, raised, distinctRules, targeted.Count, related.Count, picked, suite, coverage is null,
                graphTests.Select(ClassOfId).OfType<string>().Where(c => !targeted.ContainsKey(c) && (level < 2 || !related.ContainsKey(c))).Distinct(O).Count()),
        };
    }

    static string Summary(int level, bool raised, List<(string Rule, string Why, string At)> rules, int t, int r, int picked, int suite, bool noCoverage, int fromGraph)
    {
        var why = level == 3 && rules.Count > 0 ? $" ({string.Join(", ", rules.Select(x => x.Rule).Distinct(O))})" : raised ? " (raised a level: a blind spot)" : "";
        var share = suite > 0 ? $", {picked} of {suite} tests ({100.0 * picked / suite:0.#}%)" : "";
        // D609: the classes of graphTests run too (Runs): counted, so this line agrees with `ci tests` and the review.
        var graph = level < 3 && fromGraph > 0 ? $", and {fromGraph} more test class(es) the graph reaches that coverage never ran" : "";
        return $"Run level {level}{why}: {t} targeted and {r} related test classes{graph}{share}." + (noCoverage ? " No .stangent/coverage.json: run `stangent tests coverage` at the base; the graph stood in." : "");
    }

    static void AddGraphTest(Node test, Dictionary<string, string> into, SortedSet<string> outside, Dictionary<string, int> ranOf, string why)
    {
        if (ClassOf(test) is { } cls && ranOf.ContainsKey(cls)) into.TryAdd(cls, why);
        else outside.Add(test.Id);
    }

    /// <summary>What a pick runs (<see cref="Runs(JsonObject)"/>): <c>all</c>, <c>some</c> or <c>none</c>; the classes for <c>some</c>;
    /// <see cref="FromGraph"/> of them only from <c>graphTests</c> (a case coverage never ran, or no coverage at all); the cases
    /// no class can name (a frontend test); <see cref="BlindAll"/> when the full suite is only because nothing was placed.</summary>
    public sealed record WhatRuns(string Run, IReadOnlyList<string> Classes, int FromGraph, IReadOnlyList<string> NotRun, bool BlindAll);

    /// <summary>
    /// D609: the one reading of a pick that says what runs, for <c>stangent ci tests</c> and the PR review alike, so the review's
    /// "Tests to run" is what CI runs (the fork trial: the review said "not known" while CI ran 263 classes, from
    /// <c>graphTests</c>, which the review's copy dropped). Level 3: the full suite. Else the targeted classes, the related ones
    /// at level 2, and the class of each C# case in <c>graphTests</c>. No class but blind spots: the full suite (D606, a pick's
    /// own uncertainty never skips a test). A class entry is the contract's object or, in the review's copy, its name.
    /// </summary>
    public static WhatRuns Runs(JsonObject pick)
    {
        var level = (int?)pick["level"] ?? 3;
        if (level >= 3) return new WhatRuns("all", [], 0, [], false);
        static string? Name(JsonNode? x) => x is JsonObject o ? (string?)o["class"] : x is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        var classes = new SortedSet<string>(O);
        foreach (var c in (pick["targeted"] as JsonArray ?? []).Select(Name).OfType<string>()) classes.Add(c);
        if (level >= 2) foreach (var c in (pick["related"] as JsonArray ?? []).Select(Name).OfType<string>()) classes.Add(c);
        var fromGraph = 0;
        var notRun = new List<string>();
        foreach (var id in (pick["graphTests"] as JsonArray ?? []).Select(t => (string?)t).OfType<string>())
            if (ClassOfId(id) is { } cls) { if (classes.Add(cls)) fromGraph++; }
            else notRun.Add(id);
        if (classes.Count == 0 && (pick["blindSpots"] as JsonArray)?.Count > 0) return new WhatRuns("all", [], 0, notRun, true);
        return new WhatRuns(classes.Count == 0 ? "none" : "some", [.. classes], fromGraph, notRun, false);
    }

    /// <summary>A C# test method's class (<c>App|M:Ns.Fixture.Should_x(System.Int32)</c> → <c>Ns.Fixture</c>), else null.</summary>
    public static string? ClassOf(Node test) => ClassOfId(test.Id);

    /// <summary><see cref="ClassOf"/> from the case's id alone, as a pick's <c>graphTests</c> lists it.</summary>
    public static string? ClassOfId(string id)
    {
        var at = id.IndexOf("|M:", StringComparison.Ordinal);
        if (at < 0) return null;
        var name = id[(at + 3)..].Split('(')[0];
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : null;
    }

    static string Short(Node n)
    {
        var name = n.Name.Split('(')[0];
        var parts = name.Split('.');
        return parts.Length >= 2 ? $"{parts[^2]}.{parts[^1]}" : name;
    }

    /// <summary>D519 (4)'s file rules: build or package, migration or schema, startup or configuration.</summary>
    public static (string Rule, string Why)? RuleOf(string file)
    {
        var name = Path.GetFileName(file);
        if (PackageRx().IsMatch(name)) return ("build or package", $"{name} changed");
        if (MigrationDirRx().IsMatch(file) || MigrationRx().IsMatch(name))
            return ("migration or schema", $"{name} changed");
        if (StartupFileRx().IsMatch(name)) return ("startup or configuration", $"{name} changed");
        return null;
    }

    static bool IsCode(string file) => CodeRx().IsMatch(file);
    static bool IsDocs(string file) => DocsRx().IsMatch(file);

    /// <summary>A type node's class id as coverage writes it: <c>App|T:Ns.Fixture`1</c> → <c>Ns.Fixture`1</c>.</summary>
    static string? TypeId(string id) => id.IndexOf("|T:", StringComparison.Ordinal) is var at and >= 0 ? id[(at + 3)..] : null;

    /// <summary>The runnable classes a C# test file declares (not abstract), with their namespace: <c>Ns.Fixture</c>. A text read,
    /// for classes new at the head; nested and generic ids come from the graph's types instead.</summary>
    public static IEnumerable<string> ClassIds(string source)
    {
        var ns = NamespaceRx().Match(source) is { Success: true } m ? m.Groups[1].Value + "." : "";
        return ClassRx().Matches(source).Where(c => !c.Value.Contains("abstract ", StringComparison.Ordinal)).Select(c => ns + c.Groups[1].Value).Distinct(O);
    }

    static string? ReadFile(string root, string file)
    {
        var path = Path.Combine(root, file);
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (IOException) { return null; }
    }

    /// <summary>A path for <see cref="Git.Run"/>, which splits its arguments without a shell: double quotes, as .NET reads them.</summary>
    static string Quote(string s) => "\"" + s.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    [GeneratedRegex(@"^@@ -(\d+)(?:,(\d+))? \+(\d+)(?:,(\d+))? @@")]
    private static partial Regex HunkRx();

    [GeneratedRegex(@"(?i)\.(csproj|fsproj|vbproj|props|targets|sln)$|^packages\.config$|^packages\.lock\.json$|^package(-lock)?\.json$|^(yarn|pnpm-lock)\.(lock|yaml)$|^global\.json$|^nuget\.config$")]
    private static partial Regex PackageRx();

    [GeneratedRegex(@"(?i)\.sql$|DbContext\w*\.cs$|ModelSnapshot\.cs$")]
    private static partial Regex MigrationRx();

    /// <summary>A migrations folder: Sonarr's <c>Datastore/Migration/</c>, EF's <c>Migrations/</c>, Kavita's <c>ManualMigrations/</c>.</summary>
    [GeneratedRegex(@"(?i)(^|/)\w*Migrations?/")]
    private static partial Regex MigrationDirRx();

    [GeneratedRegex(@"(?i)^(Program|Startup)\.cs$|^appsettings[\w.]*\.json$|\.config$|^config\.xml$")]
    private static partial Regex StartupFileRx();

    [GeneratedRegex(@"\bservices\.(Add|Configure|TryAdd)\w*\(|\.Add(Singleton|Scoped|Transient)\b|builder\.Services\b|\bcontainer\.Register\w*\(|\.AutoAddServices\(")]
    private static partial Regex StartupLineRx();

    [GeneratedRegex(@"\[(Authorize|AllowAnonymous)\b|\bPolicy\s*=|\bRoles\s*=|\bIsInRole\(|\bRequireRole\(|\bHasAccess\w*\(|\bClaimTypes\.|\.FindFirst(Value)?\(|\bAddPolicy\(")]
    private static partial Regex AccessLineRx();

    [GeneratedRegex(@"\.(cs|ts|tsx|js|jsx|mjs|py|cshtml|razor|html|vue|svelte)$", RegexOptions.IgnoreCase)]
    private static partial Regex CodeRx();

    [GeneratedRegex(@"(?i)\.(md|txt|png|jpe?g|gif|svg|ico|webp)$|^(docs?|\.github)/|(^|/)(LICENSE|CHANGELOG|README)")]
    private static partial Regex DocsRx();

    [GeneratedRegex(@"(?m)^\s*namespace\s+([\w.]+)")]
    private static partial Regex NamespaceRx();

    [GeneratedRegex(@"(?m)^\s*(?:\[[^\]]*\]\s*)*(?:public|internal)\s+(?:sealed\s+|abstract\s+|static\s+|partial\s+)*class\s+(\w+)")]
    private static partial Regex ClassRx();
}
