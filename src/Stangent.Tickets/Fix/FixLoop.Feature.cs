using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Tickets.Feature;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Fix;

/// <summary>
/// D426 (3): a feature through the same loop, test-first, slice by slice. <c>fix start --feature</c> commits the approved
/// acceptance tests on <c>stangent/feature-&lt;KEY&gt;</c>; each slice is then prepared, built by the fixer and checked
/// by checks 1–5 and the standards check (D442, D446) like a bug: its own tests must pass, every earlier slice's still pass, nothing else newly fails in a full
/// run of each of the feature's test targets, and a browser slice's nearby specs pass (D425). A slice that passes is
/// committed and the next is prepared; one that fails after its retry stops the feature.
/// </summary>
public static partial class FixLoop
{
    static bool IsFeature(JsonObject state) => (string?)state["mode"] == "feature";

    /// <param name="Guard">D477: a guard, which passed today and must keep passing; in no slice, and it has no failing line.</param>
    sealed record ProofTest(int N, string File, string Name, int Line, string Level, string Target, bool Guard = false);

    static ProofTest Test(JsonObject t) => (bool?)t["guard"] == true
        ? new((int)t["n"]!, (string)t["testFile"]!, (string)t["testName"]!, 0, (string)t["level"]!, (string)t["target"]!, Guard: true)
        : new((int)t["n"]!, (string)t["testFile"]!, (string)t["testName"]!, (int)t["assertion"]!["line"]!, (string)t["level"]!, (string)t["target"]!);

    /// <summary>The tests the loop may not change: the proof's test, or every acceptance test of a feature and its guards (frozen, D426, D477).</summary>
    static List<ProofTest> ProofTests(JsonObject state) => IsFeature(state)
        ? [.. state["tests"]!.AsArray().OfType<JsonObject>().Select(Test)]
        : [new(1, (string)state["testFile"]!, (string)state["testName"]!, 0, "", "")];

    static JsonObject Slice(JsonObject state, int n) => state["slices"]!.AsArray().OfType<JsonObject>().First(s => (int)s["n"]! == n);

    static List<int> SliceTests(JsonObject state, int n) => [.. Slice(state, n)["tests"]!.AsArray().Select(x => (int)x!)];

    /// <summary>The tests this round must turn green: a bug's proof test, or the current slice's.</summary>
    static List<ProofTest> CurrentTests(JsonObject state)
    {
        if (!IsFeature(state)) return ProofTests(state);
        var ns = SliceTests(state, (int)state["slice"]!);
        return [.. ProofTests(state).Where(t => ns.Contains(t.N))];
    }

    static JsonObject TestJson(JsonObject state, int n) => state["tests"]!.AsArray().OfType<JsonObject>().First(t => (int)t["n"]! == n);

    static TestTarget SliceTarget(JsonObject state) => TestTarget.FromJson(TestJson(state, SliceTests(state, (int)state["slice"]!)[0])["targetSpec"]!);

    static void SliceInput(StringBuilder sb, string wtRoot, JsonObject state)
    {
        var n = (int)state["slice"]!;
        var slices = state["slices"]!.AsArray().Count;
        var slice = Slice(state, n);
        sb.Append($"# The feature, slice {n} of {slices}\n\nThe feature is built test-first, one slice at a time (D426). This slice's ")
          .Append(CurrentTests(state).Select(t => t.Level).Distinct().Count() > 1 ? "acceptance tests show: " : $"{slice["level"]} acceptance test(s) show: ")
          .Append($"\"{slice["criterion"]}\". They were written and approved before you started, ")
          .Append("and are committed on this branch. **Make them pass. Don't edit any acceptance test.**\n\n");
        foreach (var t in CurrentTests(state))
        {
            var json = TestJson(state, t.N);
            var path = Path.Combine(wtRoot, t.File);
            sb.Append($"## `{t.Name}` in `{t.File}`\n\n");
            if (File.Exists(path)) sb.Append(Untrusted.Block($"test file {t.File}", File.ReadAllText(path))).Append('\n');
            sb.Append("How it fails on today's code:\n\n").Append(Untrusted.Block($"output of {t.Name}", (string?)json["runs"]?[0]?["message"])).Append('\n');
        }
        var done = state["done"]?.AsArray().Select(x => (int)x!).ToList() ?? [];
        if (done.Count > 0)
            sb.Append($"Slices {string.Join(", ", done)} are built already: their tests must keep passing.\n\n");
        var guards = ProofTests(state).Where(t => t.Guard).ToList();
        if (guards.Count > 0)
        {
            sb.Append("These guard tests pass on today's code and must keep passing (D477); they're frozen too, and every slice's check runs them:\n\n");
            foreach (var g in guards) sb.Append($"- `{g.Name}` in `{g.File}`: {TestJson(state, g.N)["keeps"]}\n");
            sb.Append('\n');
        }
        var later = state["slices"]!.AsArray().OfType<JsonObject>().Where(s => (int)s["n"]! > n).ToList();
        if (later.Count > 0)
            sb.Append("Later slices (not yours; their tests failing now is expected): ")
              .Append(string.Join("; ", later.Select(s => $"{s["n"]}: {s["level"]}, \"{s["criterion"]}\""))).Append(".\n\n");
    }

    // ---- start ----

    /// <summary>
    /// D426 (3): the feature's branch <c>stangent/feature-&lt;KEY&gt;</c> in a worktree at <c>.stangent/feature/&lt;KEY&gt;/worktree</c>,
    /// with every approved acceptance test committed first, frozen. Needs the tests approved and the slices built.
    /// </summary>
    public static JsonObject StartFeature(StangentRepo repo, string key, string? baseRef, bool replace)
    {
        var paths = new FixPaths(repo.Root, key, feature: true);
        var tpaths = new TicketPaths(repo.Root, key);
        var record = AcceptanceTests.LoadApproved(repo.Root, key);
        var slices = FeatureSlices.Load(tpaths)
            ?? throw new StangentException("no_slices", $"{key} has no slices yet: run `stangent feature slices {key}` (D426 (3)).", ExitCodes.Usage);
        // The slices must be of these approved tests, each in exactly one (D426 (3)): tests written and approved again
        // since leave the slices stale.
        var placed = slices["slices"]!.AsArray().SelectMany(x => x!["tests"]!.AsArray().Select(n => (int)n!)).ToList();
        var approvedNs = record["tests"]!.AsArray().Select(t => (int)t!["n"]!).ToList();
        if ((string?)slices["testsHash"] != FeatureSlices.TestsHash(record) || placed.Count != placed.Distinct().Count() || !placed.Order().SequenceEqual(approvedNs.Order()))
            throw new StangentException("stale_slices", $"{key}'s slices weren't built from the approved tests as they are now: run `stangent feature slices {key}` again.", ExitCodes.Usage);
        if (!Git.Run(repo.Root, "rev-parse", "--is-inside-work-tree").Ok)
            throw new StangentException("not_git", $"{repo.Root} isn't in a git repo: the loop works on its own branch (D347).", ExitCodes.Usage);
        var prefix = Git.Must(repo.Root, "rev-parse", "--show-prefix").Trim();
        // D477: the guards beside the acceptance tests, marked, committed and frozen with them.
        var guardCount = AcceptanceTests.Guards(record).Count();
        var tests = record["tests"]!.AsArray().OfType<JsonObject>()
            .Concat(AcceptanceTests.Guards(record).Select(g => { var c = (JsonObject)g.DeepClone(); c["guard"] = true; return c; })).ToList();
        var files = tests.Select(t => (string)t["testFile"]!).Distinct(StringComparer.Ordinal).ToList();
        foreach (var t in tests)
            if (!File.Exists(Path.Combine(repo.Root, (string)t["testFile"]!)) || BugProof.TestHash(repo.Root, (string)t["testFile"]!) != (string)t["hash"]!)
                throw new StangentException("tests_changed", $"`{t["testFile"]}` changed since it was approved: approve the tests again (D426: they're frozen).", ExitCodes.Usage);
        var baseCommit = Git.Run(repo.Root, "rev-parse", "--verify", "--quiet", (baseRef ?? "HEAD") + "^{commit}") is { Ok: true } b ? b.Out.Trim()
            : throw new StangentException("bad_base", $"'{baseRef ?? "HEAD"}' isn't a commit here.", ExitCodes.Usage);

        var local = repo.Config.Fix.LocalFiles.Select(p => TestTarget.Normalize(p).TrimEnd('/')).Where(p => p.Length > 0).ToHashSet(StringComparer.Ordinal);
        var untracked = Git.Must(repo.Root, "ls-files", "--others", "--exclude-standard", "--full-name", "-z")
            .Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(p => Strip(prefix, p)).ToHashSet(StringComparer.Ordinal);
        bool Ours(string p) => files.Contains(p) || IsStangent(p) || Under(p, local);
        var dirty = Git.Changed(repo.Root).Select(p => Strip(prefix, p)).Where(p => !Ours(p) && !untracked.Contains(p)).Order(StringComparer.Ordinal).ToList();
        if (dirty.Count > 0)
            throw new StangentException("dirty_base", $"The checkout has changes beyond the acceptance tests ({string.Join(", ", dirty.Take(5))}{(dirty.Count > 5 ? ", …" : "")}): commit or put them aside first.", ExitCodes.Usage, dirty);

        var previous = (string?)Load(paths)?["stop"]?["reason"];
        var branchExists = Git.Run(repo.Root, "rev-parse", "--verify", "--quiet", "refs/heads/" + paths.Branch).Ok;
        string? kept = null;
        if (Directory.Exists(paths.Worktree) || branchExists || File.Exists(paths.State))
        {
            if (!replace)
                throw new StangentException("fix_exists", $"{key} already has a feature run (branch {paths.Branch}). Pass --replace to start again: it removes that worktree and branch, and keeps the run's records under .stangent/runs/.", ExitCodes.Usage);
            if (Directory.Exists(paths.Worktree)) Git.Run(repo.Root, "worktree", "remove", "--force", paths.Worktree);
            Git.Run(repo.Root, "worktree", "prune");
            if (branchExists) Git.Must(repo.Root, "branch", "-D", paths.Branch);
            kept = Stangent.Core.RunShelf.Clear(paths.Dir);   // AU.2: the earlier run's records are kept, not deleted
        }
        Directory.CreateDirectory(paths.Dir);
        Git.Must(repo.Root, "worktree", "add", "-q", "-b", paths.Branch, paths.Worktree, baseCommit);
        var wtRoot = WorktreeRoot(paths, prefix);

        foreach (var f in files)
        {
            var target = Path.Combine(wtRoot, f);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, File.ReadAllBytes(Path.Combine(repo.Root, f)));
            Git.Must(paths.Worktree, "add", "-f", "--", prefix + f);
        }
        var testCommit = Git.Run(paths.Worktree, "diff", "--cached", "--quiet").Ok ? null
            : Git.Commit(paths.Worktree, $"test: acceptance tests for {paths.Key}\n\nWritten first by stangent-test-writer, checked by code, approved by {record["approvedBy"]} (D426). Frozen: the feature is built until they pass.");

        var copied = new JsonArray();
        var yaml = Path.Combine(wtRoot, StangentRepo.ConfigFile);
        if (!File.Exists(yaml)) { File.Copy(Path.Combine(repo.Root, StangentRepo.ConfigFile), yaml); copied.Add(StangentRepo.ConfigFile); }
        foreach (var f in local.Order(StringComparer.Ordinal))
        {
            if (files.Contains(f) || IsStangent(f) || f.Split('/').Contains("..")) continue;
            var from = Path.Combine(repo.Root, f);
            if (Directory.Exists(from)) CopyFolder(from, Path.Combine(wtRoot, f));
            else if (File.Exists(from)) { Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(wtRoot, f))!); File.Copy(from, Path.Combine(wtRoot, f), overwrite: true); }
            else continue;
            copied.Add(f);
        }
        var graph = GraphStore.PathFor(repo);
        if (File.Exists(graph)) { Directory.CreateDirectory(Path.Combine(wtRoot, ".stangent")); File.Copy(graph, Path.Combine(wtRoot, ".stangent", "graph.sqlite"), overwrite: true); }

        // The targets as the worktree has them: the repo's path in build arguments moved there.
        var moved = new JsonArray();
        foreach (var t in tests)
        {
            var c = t.DeepClone().AsObject();
            if (c["targetSpec"] is JsonObject spec && (string?)spec["args"] is { Length: > 0 } args)
                spec["args"] = args.Replace(repo.Root.TrimEnd('/'), wtRoot.TrimEnd('/'), StringComparison.Ordinal);
            moved.Add(c);
        }
        var first = slices["slices"]!.AsArray().OfType<JsonObject>().First();
        var firstTest = moved.OfType<JsonObject>().First(t => (int)t["n"]! == (int)first["tests"]![0]!);
        var testsCost = Math.Round(Usage.FromJson(record["usage"]).CostUsd, 6);
        var count = slices["slices"]!.AsArray().Count;
        var state = new JsonObject
        {
            ["mode"] = "feature", ["key"] = paths.Key, ["branch"] = paths.Branch, ["base"] = baseRef ?? "HEAD", ["baseCommit"] = baseCommit,
            ["worktree"] = paths.Relative(paths.Worktree), ["prefix"] = prefix,
            ["tests"] = moved, ["slices"] = slices["slices"]!.DeepClone(), ["slice"] = 1, ["done"] = new JsonArray(),
            ["baseline"] = record["baseline"]!.DeepClone(),
            ["testFile"] = (string)firstTest["testFile"]!, ["testName"] = (string)firstTest["testName"]!,
            ["failedBefore"] = (string?)firstTest["runs"]?[0]?["message"] ?? "",
            ["proofCommit"] = ((string)record["commit"]!).Replace("-dirty", ""), ["proofCostUsd"] = testsCost,
            ["testCommit"] = testCommit ?? baseCommit, ["copied"] = copied,
            // Each slice gets the ticket's cap (D348's $3), the acceptance tests' cost counted once.
            ["capUsd"] = Math.Round(repo.Config.Fix.TicketUsd * count, 2), ["sliceCapUsd"] = repo.Config.Fix.TicketUsd, ["sliceSpentFrom"] = 0.0, ["callUsd"] = repo.Config.Fix.CallBudget.Usd, ["callTurns"] = repo.Config.Fix.CallBudget.Turns,
            ["context"] = null, ["round"] = 0, ["calls"] = new JsonArray(), ["checks"] = new JsonArray(),
            ["commits"] = testCommit is null ? new JsonArray() : new JsonArray(testCommit),
            ["stop"] = new JsonObject { ["reason"] = "in-progress", ["detail"] = "started" },
        };
        Move(repo, paths, previous, "in-progress", replace && previous is not null ? "started again (--replace)" + (kept is null ? "" : $"; the earlier run is kept at {paths.Relative(kept)}") : "started");
        Save(paths, state);
        return new JsonObject
        {
            ["key"] = paths.Key, ["branch"] = paths.Branch, ["worktree"] = paths.Relative(paths.Worktree), ["baseCommit"] = baseCommit,
            ["tests"] = tests.Count - guardCount, ["guards"] = guardCount, ["slices"] = count, ["testCommit"] = testCommit, ["testsCostUsd"] = testsCost, ["warnings"] = new JsonArray(),
            ["earlierRun"] = kept is null ? null : paths.Relative(kept),
            ["next"] = new JsonObject { ["action"] = "prepare", ["command"] = $"stangent fix prepare {paths.Key}" },
        };
    }

    // ---- check 4 for a slice ----

    /// <summary>
    /// Check 4 for a slice (D426 (3), D425): the slice's tests and every earlier slice's pass (a browser test every one of
    /// its three runs), the acceptance tests frozen; a full run of each of the feature's unit and integration targets shows
    /// nothing newly failing (the baseline from when the tests were written, and the acceptance tests themselves, left
    /// out); a browser slice's own spec files and the specs near the change pass, once more for a flake. A full run that
    /// gives no results is "not checked", which fails (D352).
    /// </summary>
    static async Task<CheckResult> CheckSliceTests(StangentRepo repo, FixPaths paths, JsonObject state, List<(string File, string? Id)> points, ICommandRunner runner, CancellationToken ct)
    {
        var wt = StangentRepo.Discover(WorktreeRoot(paths, state));
        var runsDir = Path.Combine(paths.Dir, "runs", $"slice-{state["slice"]}-round-{state["round"]}");
        var n = (int)state["slice"]!;
        var done = state["done"]!.AsArray().Select(x => (int)x!).ToList();
        var due = done.Append(n).SelectMany(s => SliceTests(state, s)).ToHashSet();
        var all = ProofTests(state);
        due.UnionWith(all.Where(t => t.Guard).Select(t => t.N));   // D477: every guard, every slice
        var lines = new List<string>();
        var problems = new List<string>();
        foreach (var t in all.Where(t => File.Exists(Path.Combine(wt.Root, t.File)) && BugProof.TestHash(wt.Root, t.File) != (string)TestJson(state, t.N)["hash"]!))
            problems.Add($"`{t.File}` was edited: the acceptance tests are frozen (D426)");
        var specs = new List<JsonObject>();
        try
        {
            foreach (var group in all.Where(t => due.Contains(t.N)).GroupBy(t => t.Target))
            {
                var target = TestTarget.FromJson(TestJson(state, group.First().N)["targetSpec"]!);
                var list = group.Select(t => new BugProof.TestToRun(t.File, t.Name, t.Guard ? BugProof.AnyLine : SpanIn(wt.Root, t.File, t.Line))).ToList();
                Func<Task>? whileUp = null;
                if (target.Kind == TestTarget.Playwright)
                {
                    var graph = GraphStore.Load(GraphStore.PathFor(repo));
                    var near = graph is null ? [] : NearbySpecs.From(graph, NearbySpecs.Starts(graph, points.Select(p => p.Id).OfType<string>(), Edited(paths, state)), wt);
                    var own = group.Select(t => t.File).Distinct(StringComparer.Ordinal).ToList();
                    var set = own.Concat(near.Where(s => !own.Contains(s))).ToList();
                    // Every acceptance test is judged on its own (or is a later slice's, failing by design): left out of the set.
                    whileUp = async () => specs.AddRange(await BugProof.RunSpecs(wt, Path.Combine(runsDir, "specs"), target, set, own,
                        (spec, name) => all.Any(a => a.File == spec && BugProof.SameTest(name, a.Name)), runner, ct));
                }
                var results = await BugProof.RunTests(wt, Path.Combine(runsDir, Safe(group.Key)), target, list, runner, target.Kind == TestTarget.Playwright ? BugProof.PlaywrightRuns : 1, ct, whileUp);
                for (var i = 0; i < list.Count; i++)
                {
                    var t = group.ElementAt(i);
                    var bad = results[i].FirstOrDefault(r => (string)r["result"]! != "passed");
                    var whose = t.Guard ? "the guard" : done.Any(s => SliceTests(state, s).Contains(t.N)) ? "an earlier slice's test" : "this slice's test";
                    lines.Add($"{(bad is null ? "passed" : (string)bad["result"]!)}  {t.Name} ({whose})");
                    if (bad is not null) problems.Add($"{whose} `{t.Name}` {bad["result"]}: {Short((string?)bad["message"] ?? "")}"
                        + (t.Guard ? $" (it passed before the feature and must keep passing: {TestJson(state, t.N)["keeps"]}, D477)" : ""));
                }
            }
        }
        catch (StangentException e) { return new("tests", "failed", $"the tests couldn't run: {e.Message}", e.Message); }
        foreach (var s in specs)
        {
            lines.Add($"{s["result"]}  {s["spec"]} (browser spec, {s["why"]})");
            if ((string)s["result"]! == "failed") problems.Add($"the browser spec `{s["spec"]}` failed twice: {string.Join(", ", s["failing"]!.AsArray().Select(f => (string)f!))}");
        }
        if (specs.Count > 0 && specs.All(s => (string)s["result"]! == "not-run"))
            problems.Add("no browser spec near the change ran, the slice's own included, so the other browser tests weren't checked (D425)");

        // The rest of each unit and integration target: nothing newly failing.
        var baseline = state["baseline"] as JsonObject ?? [];
        if (problems.Count == 0)
            foreach (var targetId in all.Select(t => t.Target).Distinct(StringComparer.Ordinal))
            {
                var target = TestTarget.FromJson(TestJson(state, all.First(t => t.Target == targetId).N)["targetSpec"]!);
                if (target.Kind == TestTarget.Playwright) continue;
                var failing = await BugProof.FailingTests(wt, Path.Combine(runsDir, Safe(targetId)), target, runner, ct);
                if (failing is null) { problems.Add($"the other tests in `{targetId}` weren't checked (the full run timed out or gave no results)"); continue; }
                var known = (baseline[targetId]?.AsArray() ?? []).Select(x => (string)x!).ToHashSet(StringComparer.Ordinal);
                var fresh = failing.Where(f => !known.Contains(f) && !all.Any(a => BugProof.SameTest(f, a.Name))).ToList();
                lines.Add($"full run of {targetId}: {(fresh.Count == 0 ? "nothing new failing" : $"{fresh.Count} newly failing")}");
                if (fresh.Count > 0) problems.Add($"{fresh.Count} test(s) newly failing in `{targetId}`: {string.Join(", ", fresh.Take(5))}");
            }
        var output = string.Join('\n', lines.Concat(problems.Select(p => "problem: " + p)));
        return problems.Count == 0
            ? new("tests", "passed", $"slice {n}'s tests pass{(done.Count > 0 ? ", the earlier slices' still pass" : "")} and nothing else newly fails", output)
            : new("tests", "failed", $"{problems.Count} problem(s): {problems[0]}", output);
    }

    static string Safe(string id) => System.Text.RegularExpressions.Regex.Replace(id, @"[^A-Za-z0-9._-]", "_");

    static (int From, int To) SpanIn(string root, string file, int line)
    {
        var path = Path.Combine(root, file);
        var lines = File.Exists(path) ? File.ReadAllLines(path) : [];
        return lines.Length >= line ? BugProof.Span(lines, line) : (line, line);
    }

    /// <summary>What's left of the current slice's own cap (each slice gets <c>fix.ticketUsd</c>, D427 (15)).</summary>
    static double SliceLeft(JsonObject state) =>
        (double)state["sliceCapUsd"]! - (CallsUsd(state) - (double)state["sliceSpentFrom"]!);

    /// <summary>
    /// Every check passed on a slice: it's committed, and the next one is prepared, or null for the last (the feature is
    /// then fixed as a bug would be). A later slice whose tests already pass (an earlier slice's code covered it) is run by
    /// code, marked done and skipped, with no fixer call: there's nothing for it to edit.
    /// </summary>
    static async Task<JsonObject?> NextSlice(StangentRepo repo, FixPaths paths, JsonObject state, string passed, ICommandRunner runner, CancellationToken ct)
    {
        var n = (int)state["slice"]!;
        state["done"]!.AsArray().Add(n);
        var slices = state["slices"]!.AsArray().OfType<JsonObject>().Select(s => (int)s["n"]!).Order().ToList();
        var detail = $"slice {n}: {passed}";
        if (Edited(paths, state).Count > 0) CommitEdits(paths, state, $"feat: {paths.Key} slice {n}", detail);
        var skipped = new List<int>();
        int next;
        while ((next = slices.FirstOrDefault(s => s > n)) != 0)
        {
            state["slice"] = next;
            if (!await SliceAlreadyGreen(paths, state, runner, ct)) break;
            state["done"]!.AsArray().Add(next);
            skipped.Add(next);
            n = next;
        }
        if (skipped.Count > 0) state["skipped"] = new JsonArray([.. (state["skipped"]?.AsArray().Select(x => (int)x!) ?? []).Concat(skipped).Select(x => (JsonNode)x)]);
        if (next == 0)
        {
            if (skipped.Count > 0) detail += $"; slice(s) {string.Join(", ", skipped)} already passed with no edit";
            state["stop"] = new JsonObject { ["reason"] = "in-progress", ["detail"] = detail };
            return null;
        }
        state["round"] = 0;
        state["testCommit"] = Git.Must(paths.Worktree, "rev-parse", "HEAD").Trim();
        state["sliceSpentFrom"] = CallsUsd(state);
        var first = TestJson(state, SliceTests(state, next)[0]);
        state["testFile"] = (string)first["testFile"]!;
        state["testName"] = (string)first["testName"]!;
        state["failedBefore"] = (string?)first["runs"]?[0]?["message"] ?? "";
        state["stop"] = new JsonObject { ["reason"] = "in-progress", ["detail"] = detail + (skipped.Count > 0 ? $"; slice(s) {string.Join(", ", skipped)} already passed with no edit" : "") };
        if (File.Exists(paths.Output)) File.Delete(paths.Output);
        Save(paths, state);
        var step = Step(repo, paths, state, "slice-done");
        step["next"] = new JsonObject { ["action"] = "prepare", ["command"] = $"stangent fix prepare {paths.Key}", ["slice"] = next };
        return step;
    }

    /// <summary>The current slice's own tests, run by code before any fixer: every run passing means nothing is left to build.</summary>
    static async Task<bool> SliceAlreadyGreen(FixPaths paths, JsonObject state, ICommandRunner runner, CancellationToken ct)
    {
        var wt = StangentRepo.Discover(WorktreeRoot(paths, state));
        var runsDir = Path.Combine(paths.Dir, "runs", $"slice-{state["slice"]}-before");
        try
        {
            foreach (var group in CurrentTests(state).GroupBy(t => t.Target))
            {
                var target = TestTarget.FromJson(TestJson(state, group.First().N)["targetSpec"]!);
                var list = group.Select(t => new BugProof.TestToRun(t.File, t.Name, SpanIn(wt.Root, t.File, t.Line))).ToList();
                var results = await BugProof.RunTests(wt, Path.Combine(runsDir, Safe(group.Key)), target, list, runner, target.Kind == TestTarget.Playwright ? BugProof.PlaywrightRuns : 1, ct);
                if (results.SelectMany(r => r).Any(r => (string)r["result"]! != "passed")) return false;
            }
        }
        catch (StangentException) { return false; }
        return true;
    }

    /// <summary>agent-run v2's feature fields (D426).</summary>
    static void FeatureRun(JsonObject state, JsonObject run)
    {
        run["schemaVersion"] = 2;
        run["mode"] = "feature";
        var done = state["done"]!.AsArray().Select(x => (int)x!).ToHashSet();
        run["slices"] = new JsonArray([.. state["slices"]!.AsArray().OfType<JsonObject>().Select(s => (JsonNode)new JsonObject
        {
            ["n"] = (int)s["n"]!, ["level"] = (string?)s["level"], ["criterion"] = (string?)s["criterion"],
            ["tests"] = s["tests"]!.DeepClone(), ["done"] = done.Contains((int)s["n"]!),
        })]);
    }
}
