using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Tickets.Ci;
using Stangent.Tickets.Review;

namespace Stangent.Tickets.Release;

/// <summary>
/// D628, D646, D647 (5): a ticket released without the ticket it was built on, rewritten by <c>stangent-release-adapter</c>
/// onto the target's code in a scratch worktree of the release branch where the build stopped (a conflict's fifth choice, or
/// <c>release build --rewrite</c>). Code checks four things: it touches only the ticket's files or the paths a left-out commit
/// moved them from; it builds; every test of the full suite passes (one run); the test classes in the ticket's own changed test
/// files run and pass. A passed rewrite is shown beside the original; <c>release continue --rewrite</c> takes it.
/// </summary>
public static partial class ReleaseRewrite
{
    static readonly StringComparer O = StringComparer.Ordinal;

    /// <summary>The ticket being rewritten and its picks from the stopped one on.</summary>
    internal static (string Key, List<int> Picks) Scope(JsonObject state)
    {
        var stopped = state["stopped"]!.AsObject();
        var key = (string?)stopped["ticket"] ?? stopped["tickets"]!.AsArray().Select(t => (string)t!).FirstOrDefault()
            ?? throw new StangentException("no_ticket", "The stopped commit names no ticket: there is no ticket's change to rewrite. Fix it by hand or drop it.", ExitCodes.Usage);
        var from = (int)stopped["pick"]!;
        var picks = state["picks"]!.AsArray().OfType<JsonObject>().ToList();
        // The stopped commit, and the ticket's later commits that name it alone: one shared with another ticket is that ticket's
        // too, so it is picked as it is, never folded into the rewrite (fresh check).
        return (key, [from, .. Enumerable.Range(from + 1, picks.Count - from - 1).Where(i => (string)picks[i]["status"]! == ReleaseBuild.Pending
            && ReleaseBuild.Tickets(picks[i]) is [var only] && only == key)]);
    }

    internal static string Scratch(string root, JsonObject state) => Path.Combine(ReleaseBuild.Dir(root, (string)state["slug"]!), "rewrite");

    /// <summary>
    /// D628 (2): the rewrite's input, and its scratch worktree of the release branch as it stands where the build stopped (the
    /// target's code and the release's commits so far): the ticket's commits to bring over, the left-out commits under them, the
    /// files it may change.
    /// </summary>
    internal static (string Input, JsonObject Meta) Input(StangentRepo repo, JsonObject state)
    {
        var root = repo.Root;
        var top = ReleaseBuild.Top(root, state);
        var (key, mine) = Scope(state);
        if (mine.Count == 0) throw new StangentException("no_ticket", $"{key} has no commit left to bring over at this stop.", ExitCodes.Usage);
        var picks = state["picks"]!.AsArray().OfType<JsonObject>().ToList();
        var origins = mine.Select(i => ReleaseBuild.Origin(picks[i])).ToList();
        var (allowed, leftOut) = Allowed(root, top, state, origins);
        var scratch = Scratch(root, state);
        if (Directory.Exists(scratch))
        {
            ReleaseGit.Run(root, ["worktree", "remove", "--force", scratch]);
            if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
            ReleaseGit.Run(root, ["worktree", "prune"]);
        }
        var head = ReleaseBuild.Head(top);
        var made = ReleaseGit.Exec(root, ["worktree", "add", "-q", "--detach", scratch, head]);
        if (made.Code != 0) throw new StangentException("git_failed", $"git worktree add for the rewrite failed: {made.Err.Trim()}", ExitCodes.Failed);

        var stopped = state["stopped"]!.AsObject();
        var target = (string)state["target"]!["ref"]!;
        var title = state["tickets"]!.AsArray().OfType<JsonObject>().FirstOrDefault(t => (string)t["key"]! == key)?["title"];
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions("release-adapter.md"));
        sb.Append($"\n# The ticket\n\n**{key}**{(title is null ? "" : $" \"{title}\"")}, going to `{target}` in `{state["branch"]}`. ");
        sb.Append((string?)stopped["kind"] == "rewrite"
            ? $"It is released without {stopped["needs"]}, which it was built on: {stopped["why"]}.\n"
            : $"Its commit `{stopped["short"]}` didn't apply on the release branch: it clashed with {ReleaseConflict.WithWords((string)stopped["with"]!, target)}.\n");
        sb.Append("\n# Its change: the commits to bring over\n\nEach file's lines: `+` added, numbered on the new side; `-` removed, numbered on the old side; ` ` unchanged.\n\n");
        var original = new StringBuilder();
        foreach (var c in origins)
        {
            var text = ReleaseAi.CommitDiff(top, c);
            original.Append(text);
            sb.Append($"## Commit `{ReleaseBuild.Short(c)}` \"{ReleaseGit.Run(top, ["log", "-1", "--format=%s", c])?.Trim()}\"\n\n");
            PrExplain.Files(sb, PrExplain.Parse(text));
        }
        sb.Append("# What it was built on, left out of this release\n\n");
        if (leftOut.Count == 0) sb.Append("No left-out commit changed these files: read the target's code in your folder.\n\n");
        var budget = 60_000;
        foreach (var c in leftOut)
        {
            var text = ReleaseAi.CommitDiff(top, c);
            if (text.Length > budget) { sb.Append($"## Commit `{ReleaseBuild.Short(c)}`: too big to show here; it is on the source branch.\n\n"); continue; }
            budget -= text.Length;
            sb.Append($"## Commit `{ReleaseBuild.Short(c)}` \"{ReleaseGit.Run(top, ["log", "-1", "--format=%s", c])?.Trim()}\"\n\n");
            PrExplain.Files(sb, PrExplain.Parse(text));
        }
        sb.Append("# The files you may change\n\n");
        foreach (var f in allowed.Order(O)) sb.Append($"- `{f}`\n");
        sb.Append("\n# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(ReleaseAi.AdapterSchema).TrimEnd('\n')).Append("\n```\n");
        var meta = new JsonObject
        {
            ["branch"] = (string)state["branch"]!, ["ticket"] = key, ["needs"] = Needs(state, stopped), ["pick"] = (int)stopped["pick"]!, ["stop"] = (int?)stopped["stop"], ["head"] = head, ["scratch"] = scratch,
            ["prefix"] = (string)state["prefix"]!,
            ["from"] = new JsonArray([.. origins.Select(c => (JsonNode)c)]),
            ["allowed"] = new JsonArray([.. allowed.Order(O).Select(f => (JsonNode)f)]),
            ["ticketFiles"] = new JsonArray([.. origins.SelectMany(c => ReleaseBuild.Files(top, c)).Distinct(O).Select(f => (JsonNode)f)]),
            ["original"] = original.ToString(),
        };
        return (sb.ToString(), meta);
    }

    /// <summary>D628 (2): the ticket's files (each path its commits touch, renames' both sides) and every path a commit the release
    /// leaves out moved one of them from, followed back through each move. Paths are from the repo's top.</summary>
    static (HashSet<string> Allowed, List<string> LeftOut) Allowed(string root, string top, JsonObject state, List<string> origins)
    {
        var allowed = origins.SelectMany(c => ReleaseBuild.Files(top, c)).ToHashSet(O);
        var taken = state["picks"]!.AsArray().OfType<JsonObject>().Where(p => (string)p["status"]! != ReleaseBuild.Dropped)
            .Select(ReleaseBuild.Origin).ToHashSet(O);
        var source = (string)state["source"]!["commit"]!;
        var head = ReleaseBuild.Head(top);
        var lacking = (ReleaseGit.Run(top, ["rev-list", "--no-merges", source, "^" + head]) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(c => !taken.Contains(c) && !origins.Contains(c)).ToList();
        var leftOut = new List<string>();
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var c in lacking)
            {
                var lines = (ReleaseGit.Run(top, ["diff-tree", "-r", "-M", "--name-status", "--no-commit-id", "--root", c]) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
                foreach (var l in lines)
                {
                    var parts = l.Split('\t');
                    if (parts.Length == 3 && parts[0].StartsWith('R') && allowed.Contains(parts[2]) && allowed.Add(parts[1])) grew = true;
                    if (parts.Skip(1).Any(allowed.Contains) && !leftOut.Contains(c)) leftOut.Add(c);
                }
            }
        }
        // The source's order, oldest first.
        leftOut.Reverse();
        return (allowed, leftOut);
    }

    /// <summary>The four checks (D628 (2), D646) on the scratch copy as the adapter left it; a failed check is a problem the retry
    /// gets. The result: each check, the rewrite's diff and the original's, the adapter's summary.</summary>
    internal static ReleaseAi.Outcome Checked(StangentRepo repo, JsonObject step, JsonObject output, ReleaseBuild.Hooks h)
    {
        var meta = step["meta"]!.AsObject();
        var scratch = (string)meta["scratch"]!;
        var problems = new List<string>();
        var checks = new JsonArray();
        void Add(string check, string result, string detail)
        {
            checks.Add(new JsonObject { ["check"] = check, ["result"] = result, ["detail"] = detail });
            if (result == "failed") problems.Add($"{check}: {detail}");
        }
        if (!Directory.Exists(scratch)) throw new StangentException("not_prepared", "The rewrite's scratch copy is gone: prepare the rewrite again.", ExitCodes.Usage);
        if ((bool?)output["possible"] == false) return NotPossible(step, output);
        Stage(scratch);
        // The tree checked: what the adapter left, before any build or test writes in the folder. The accept takes exactly it.
        var tree = ReleaseGit.Run(scratch, ["write-tree"])?.Trim() ?? throw new StangentException("git_failed", "git write-tree failed in the rewrite's scratch copy.", ExitCodes.Failed);
        var touched = Changed(scratch, (string)meta["head"]!, tree);
        var allowed = meta["allowed"]!.AsArray().Select(f => (string)f!).ToHashSet(O);
        var outside = touched.Where(f => !allowed.Contains(f)).ToList();
        if (touched.Count == 0) Add("files", "failed", "the rewrite changes nothing");
        else if (outside.Count > 0) Add("files", "failed", $"changes files that aren't {meta["ticket"]}'s or where a left-out commit moved them from: {string.Join(", ", outside)}");
        else Add("files", "passed", $"{touched.Count} file(s), each {meta["ticket"]}'s or where a left-out commit moved it from");
        var diff = ReleaseGit.Run(scratch, ["diff", "--no-color", "--no-ext-diff", "-M", (string)meta["head"]!, tree]) ?? "";

        // Builds, and the full suite: one run (D646). A run that failed to build ran no test.
        var wt = Path.Combine(scratch, (string)meta["prefix"]!);
        var suite = ReleaseBuild.SuiteIn(repo, wt, (string)meta["head"]!, h);
        var builds = (bool)suite["passed"]! || !CiTests.BuildFailed((string?)suite["output"] ?? "");
        Add("builds", builds ? "passed" : "failed", builds ? "it builds" : "it doesn't build: " + Tail((string?)suite["output"]));
        var failedTests = suite["failed"]?.AsArray().Select(f => (string)f!).ToList() ?? [];
        if ((bool)suite["passed"]!) Add("suite", "passed", (string)suite["summary"]!);
        else Add("suite", "failed", (string)suite["summary"]! + (failedTests.Count > 0 ? $" Failing: {string.Join(", ", failedTests.Take(10))}." : ""));

        // The ticket's own tests: the classes in the test files it changes, as the rewrite has them, run by name. A test file the
        // ticket adds or changes that the rewrite deletes fails the check (fresh check: it read as "no test").
        var original = OriginalTests(scratch, meta);
        var gone = original.Where(f => !File.Exists(Path.Combine(scratch, f))).ToList();
        var testFiles = original.Concat(touched).Distinct(O).Where(IsTest)
            .Select(f => (Path: f, Full: Path.Combine(scratch, f))).Where(f => File.Exists(f.Full)).Select(f => (f.Path, File.ReadAllText(f.Full))).ToList();
        var filter = OwnTestFilter(testFiles);
        if (gone.Count > 0) Add("ownTests", "failed", $"the rewrite lacks test file(s) {meta["ticket"]} adds or changes: {string.Join(", ", gone)}");
        else if (testFiles.Count == 0) Add("ownTests", "none", $"{meta["ticket"]} adds or changes no test");
        else if (filter is null) Add("ownTests", "suite", $"no .NET test class to run by name in {string.Join(", ", testFiles.Select(f => f.Path))}: the full suite ran them");
        else if (CiTests.UsesTestingPlatform(wt))
            Add("ownTests", "suite", "this repo runs its tests on Microsoft.Testing.Platform, whose filter Stangent doesn't write yet: the full suite ran them");
        else if (!builds) Add("ownTests", "failed", "not run: it doesn't build");
        else
        {
            var command = repo.Config.Ci.TestCommand;
            var trx = Path.Combine(wt, ".stangent", "ci", "own-trx");
            if (Directory.Exists(trx)) Directory.Delete(trx, recursive: true);
            Directory.CreateDirectory(trx);
            var run = h.Runner.RunAsync($"{command} --filter {CiTests.Quote(filter)} --results-directory {CiTests.Quote(trx)} --logger trx", wt, CiTests.Timeout).GetAwaiter().GetResult();
            var (counts, failed) = CiTests.Results(trx, run.Output);
            if (run.ExitCode == 0 && counts is { Total: > 0 } c) Add("ownTests", "passed", $"{c.Passed} test(s) in {string.Join(", ", testFiles.Select(f => f.Path))} passed");
            else Add("ownTests", "failed", counts is { Total: 0 } || counts is null && run.ExitCode == 0
                ? "no test ran by its classes' names"
                : $"failing: {(failed.Count > 0 ? string.Join(", ", failed.Take(10)) : $"exit {run.ExitCode}")}");
        }
        // The folder back to the tree checked, so a retry starts from the adapter's own edits and nothing the tests wrote.
        ReleaseGit.Run(scratch, ["read-tree", "--reset", "-u", tree]);
        ReleaseGit.Run(scratch, ["clean", "-fdq"]);
        var passed = problems.Count == 0;
        var result = new JsonObject
        {
            ["rewrite"] = new JsonObject
            {
                ["ticket"] = (string)meta["ticket"]!, ["result"] = passed ? "passed" : "failed", ["checks"] = checks, ["tree"] = tree,
                ["summary"] = PrExplain.Flat((string)output["summary"]!),
                ["touched"] = new JsonArray([.. touched.Select(f => (JsonNode)f)]),
                ["diff"] = diff, ["original"] = (string)meta["original"]!,
            },
        };
        return new ReleaseAi.Outcome(result, problems, [], passed ? "The rewrite passed code's four checks: read it beside the original, then accept or reject it."
            : $"The rewrite failed {problems.Count} check(s); it isn't offered.");
    }

    /// <summary>
    /// RL.3: the adapter answered that the ticket can't be written on the target without the left-out ticket's own change (bar 5b:
    /// a stub of the class it creates, a comment for a feature it brings). Nothing is built or run, nothing is offered, and no retry
    /// is given: it is an answer, not a failure. Whatever it left in the scratch copy is thrown away. The stop then says to hold
    /// the ticket back or add the other one.
    /// </summary>
    static ReleaseAi.Outcome NotPossible(JsonObject step, JsonObject output)
    {
        var meta = step["meta"]!.AsObject();
        var scratch = (string)meta["scratch"]!;
        ReleaseGit.Run(scratch, ["reset", "-q", "--hard", (string)meta["head"]!]);
        ReleaseGit.Run(scratch, ["clean", "-fdq"]);
        var key = (string)meta["ticket"]!;
        var needs = (string?)meta["needs"] ?? "the ticket it was built on";
        var result = new JsonObject
        {
            ["rewrite"] = new JsonObject
            {
                ["ticket"] = key, ["result"] = "notPossible", ["checks"] = new JsonArray(), ["tree"] = null,
                ["summary"] = PrExplain.Flat((string)output["summary"]!), ["touched"] = new JsonArray(), ["diff"] = "", ["original"] = (string)meta["original"]!,
            },
        };
        return new ReleaseAi.Outcome(result, [], [], $"The adapter says {key} can't be rewritten without {needs}; it isn't offered: hold {key} back or add {needs} to the release.");
    }

    /// <summary>Who the stopped ticket needs, by key: the finding's at a rewrite stop, else the tickets of the left-out commits its
    /// clashes were written on, leaving out the ticket itself and any already in the release; null when none is named.</summary>
    internal static string? Needs(JsonObject state, JsonObject stopped)
    {
        var keys = NeedsKeys(state, stopped);
        return keys.Count == 0 ? null : string.Join(", ", keys);
    }

    internal static List<string> NeedsKeys(JsonObject state, JsonObject stopped)
    {
        var self = (string?)stopped["ticket"] ?? (stopped["tickets"] as JsonArray ?? []).Select(t => (string)t!).FirstOrDefault();
        var inRelease = state["tickets"]!.AsArray().OfType<JsonObject>().Where(t => (bool)t["in"]!).Select(t => (string)t["key"]!).ToHashSet(O);
        IEnumerable<string> keys = (string?)stopped["kind"] == "rewrite"
            ? [.. ((string?)stopped["needs"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)]
            : (stopped["files"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(f => (f["clashes"] as JsonArray ?? []).OfType<JsonObject>())
                .SelectMany(x => (x["leftOut"]?["tickets"] as JsonArray ?? []).Select(t => (string)t!));
        return [.. keys.Where(k => k != self && !inRelease.Contains(k)).Distinct(O).Order(O)];
    }

    /// <summary>The paths <paramref name="tree"/> changes against <paramref name="head"/>, each side of a rename.</summary>
    static List<string> Changed(string git, string head, string tree) =>
        [.. (ReleaseGit.Run(git, ["diff", "--no-renames", "--name-only", head, tree]) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>The paths <paramref name="tree"/> changes that aren't in <paramref name="allowed"/>.</summary>
    internal static List<string> Outside(string git, string head, string tree, IEnumerable<string> allowed)
    {
        var ok = allowed.ToHashSet(O);
        return [.. Changed(git, head, tree).Where(f => !ok.Contains(f))];
    }

    /// <summary>The test files among the ticket's own changed files, as its commits leave them (not the ones they delete).</summary>
    static List<string> OriginalTests(string git, JsonObject meta) =>
        [.. meta["from"]!.AsArray().Select(c => (string)c!)
            .SelectMany(c => (ReleaseGit.Run(git, ["diff-tree", "-r", "--no-commit-id", "--name-only", "--diff-filter=AMR", "--root", c]) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            .Where(IsTest).Distinct(O)];

    /// <summary>Every change of the scratch copy staged, Stangent's own folder never (a test run writes there).</summary>
    static void Stage(string scratch) => ReleaseGit.Run(scratch, ["add", "-A", "--", ".", ":(exclude).stangent", ":(exclude)**/.stangent/**"]);

    static string Tail(string? output) => output is null ? "(no output)" : output.Length > 600 ? "…" + output[^600..].Trim() : output.Trim();

    /// <summary>The checked rewrite, into the build's stop, for the person to read and accept or reject.</summary>
    internal static void ToBuild(StangentRepo repo, JsonObject step, JsonObject result, double spentUsd)
    {
        var meta = step["meta"]!.AsObject();
        var state = ReleaseBuild.Load(repo.Root, (string)meta["branch"]!);
        if (state["stopped"] is not JsonObject stopped || (int?)stopped["stop"] != (int?)meta["stop"]) return;
        var r = result["rewrite"]!.AsObject();
        stopped["rewrite"] = new JsonObject
        {
            ["ticket"] = r["ticket"]!.DeepClone(), ["result"] = r["result"]!.DeepClone(), ["checks"] = r["checks"]!.DeepClone(),
            ["tree"] = r["tree"]?.DeepClone(), ["allowed"] = meta["allowed"]!.DeepClone(),
            ["summary"] = r["summary"]!.DeepClone(), ["from"] = meta["from"]!.DeepClone(), ["head"] = meta["head"]!.DeepClone(),
            ["scratch"] = meta["scratch"]!.DeepClone(), ["spentUsd"] = Math.Round(spentUsd, 6),
        };
        ReleaseBuild.Save(repo.Root, state);
    }

    internal static void RemoveScratch(string root, JsonObject state)
    {
        var scratch = Scratch(root, state);
        if (!Directory.Exists(scratch)) return;
        ReleaseGit.Run(root, ["worktree", "remove", "--force", scratch]);
        if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
        ReleaseGit.Run(root, ["worktree", "prune"]);
    }

    /// <summary>A test file by its path: a folder or file named for tests (<c>Shop.Test/</c>, <c>PriceServiceFixture.cs</c> under
    /// one, <c>price.test.ts</c>, <c>test_price.py</c>).</summary>
    internal static bool IsTest(string path)
    {
        var p = path.Replace('\\', '/');
        var name = p[(p.LastIndexOf('/') + 1)..];
        return TestFolder().IsMatch(p) || name.Contains(".test.", StringComparison.OrdinalIgnoreCase) || name.Contains(".spec.", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("test_", StringComparison.Ordinal) || Path.GetFileNameWithoutExtension(name).EndsWith("Tests", StringComparison.Ordinal)
            || Path.GetFileNameWithoutExtension(name).EndsWith("Test", StringComparison.Ordinal);
    }

    /// <summary>
    /// The ticket's own tests (D628 (2)): each top-level class in its changed C# test files, by its full name
    /// (<c>FullyQualifiedName~Ns.Class.</c>, as <c>ci tests</c> names them). Null when there is none: the full suite stands for them.
    /// </summary>
    public static string? OwnTestFilter(IEnumerable<(string Path, string Text)> files)
    {
        var names = new List<string>();
        foreach (var (path, text) in files)
        {
            if (!path.EndsWith(".cs", StringComparison.Ordinal) || !IsTest(path)) continue;
            var ns = Namespace().Match(text) is { Success: true } m ? m.Groups[1].Value + "." : "";
            var depth = 0;
            var nsBlock = BlockNamespace().IsMatch(text);
            foreach (var line in text.Split('\n'))
            {
                var c = TopClass().Match(line);
                // A class at the file's top level: brace depth 0, or 1 inside a block-scoped namespace.
                if (c.Success && depth == (nsBlock ? 1 : 0)) names.Add(ns + c.Groups[1].Value);
                depth += line.Count(ch => ch == '{') - line.Count(ch => ch == '}');
            }
        }
        return names.Count == 0 ? null : string.Join("|", names.Distinct(O).Select(n => "FullyQualifiedName~" + n + "."));
    }

    [GeneratedRegex(@"(?i)(^|/)[^/]*tests?[^/]*/")]
    private static partial Regex TestFolder();

    [GeneratedRegex(@"^\s*namespace\s+([\w.]+)", RegexOptions.Multiline)]
    private static partial Regex Namespace();

    [GeneratedRegex(@"^\s*namespace\s+[\w.]+\s*(\{|$)", RegexOptions.Multiline)]
    private static partial Regex BlockNamespace();

    [GeneratedRegex(@"^\s*(?:(?:public|internal|sealed|static|abstract|partial)\s+)*class\s+(\w+)")]
    private static partial Regex TopClass();
}
