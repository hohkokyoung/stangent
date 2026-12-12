using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Graph;
using Stangent.Graph.Impact;
using Stangent.Spec.Pages;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Fix;

/// <summary>
/// The minimal fix loop (Phase 4, D343–D350): one fix agent per ticket, every check run by code.
/// <c>fix start</c> makes the branch and worktree with the bug proof's test committed first; <c>fix prepare</c> writes the
/// fixer's input and limits; <c>fix check</c> runs the five checks in order (plan, files, build, tests, test reach) and
/// gives one retry; after them the <c>standards</c> check's reviewer runs and <c>fix standards</c> checks its findings (D442,
/// D446); <c>fix report</c> writes <c>report.md</c> and <c>agent-run.json</c>. Nothing here pushes (D347).
/// </summary>
public static partial class FixLoop
{
    public const string Agent = "stangent-fixer";
    public const string OutputSchema = "fixer-output.v1.json";
    public const string PlanSchema = "task-plan.v1.json";
    public const string RunSchema = "agent-run.v1.json";
    public const string RunSchemaV2 = "agent-run.v2.json";
    public static readonly string[] Contexts = ["files", "ticket", "bundle"];
    public static readonly string[] CheckNames = ["plan", "files", "style", "build", "tests", "test-reach", "second-look", "standards"];
    /// <summary>How much of a check's output goes back to the fixer on its retry.</summary>
    const int RetryChars = 4000;

    /// <summary>Rebuilds the code graph in the worktree (D350 step 4); null or a throw means it couldn't be.</summary>
    public delegate Task<CodeGraph?> GraphRebuild(StangentRepo worktree, CancellationToken ct);

    public static JsonObject? Load(FixPaths paths) => PageRun.LoadJson(paths.State) as JsonObject;

    static JsonObject LoadOrFail(FixPaths paths) => Load(paths)
        ?? throw new StangentException("no_fix", $"{paths.Key} has no fix run. Start one with `stangent fix start {paths.Key}`.", ExitCodes.NotFound);

    static void Save(FixPaths paths, JsonObject state)
    {
        Directory.CreateDirectory(paths.Dir);
        File.WriteAllText(paths.State, CanonicalJson.Serialize(state));
    }

    // ---- start ----

    /// <summary>
    /// The ticket's branch <c>stangent/fix-&lt;KEY&gt;</c> in a worktree at <c>.stangent/fix/&lt;KEY&gt;/worktree</c>, from
    /// <paramref name="baseRef"/> (HEAD when null), with the bug proof's test committed first (D346, D350). Refuses a
    /// ticket with no reproduced proof (it's recorded, so <c>fix report</c> says "no failing test"), a base with changes
    /// beyond the proof's test, and a run that already exists unless <paramref name="replace"/>.
    /// </summary>
    public static JsonObject Start(StangentRepo repo, string key, string? baseRef, bool replace)
    {
        var paths = new FixPaths(repo.Root, key);
        var tpaths = new TicketPaths(repo.Root, key);
        var proof = BugProof.Load(tpaths);
        var reproduced = proof?["attempts"]?.AsArray().OfType<JsonObject>().LastOrDefault(a => (string?)a["outcome"] == "reproduced");
        if (proof is null || (string?)proof["outcome"] != "reproduced" || reproduced is null)
        {
            var why = proof is null
                ? $"{key} has no bug proof: run `stangent ticket prove {key}` first; the loop starts from the proof's failing test (D346, D350)"
                : $"{key}'s bug proof is {(string?)proof["outcome"]}: there is no failing test to start from, so the ticket goes to the developer (D346)";
            if (!Directory.Exists(paths.Worktree))
            {
                Move(repo, paths, (string?)Load(paths)?["stop"]?["reason"], "no-failing-test", why);
                Save(paths, new JsonObject
                {
                    ["key"] = paths.Key, ["branch"] = paths.Branch, ["base"] = baseRef ?? "HEAD", ["baseCommit"] = "",
                    ["context"] = null, ["proofCostUsd"] = ProofCost(proof), ["capUsd"] = repo.Config.Fix.TicketUsd,
                    ["calls"] = new JsonArray(), ["checks"] = new JsonArray(), ["commits"] = new JsonArray(),
                    ["stop"] = new JsonObject { ["reason"] = "no-failing-test", ["detail"] = why },
                });
            }
            throw new StangentException("no_failing_test", why + ".", ExitCodes.Usage);
        }
        if (!Git.Run(repo.Root, "rev-parse", "--is-inside-work-tree").Ok)
            throw new StangentException("not_git", $"{repo.Root} isn't in a git repo: the fix loop works on its own branch (D347).", ExitCodes.Usage);
        var prefix = Git.Must(repo.Root, "rev-parse", "--show-prefix").Trim();
        var testFile = (string)reproduced["testFile"]!;
        var baseCommit = Git.Run(repo.Root, "rev-parse", "--verify", "--quiet", (baseRef ?? "HEAD") + "^{commit}") is { Ok: true } b ? b.Out.Trim()
            : throw new StangentException("bad_base", $"'{baseRef ?? "HEAD"}' isn't a commit here.", ExitCodes.Usage);

        // A dirty base: a tracked file changed, but the proof's test (the reproducer wrote it here), stangent's own folder
        // and the local files. Untracked files never reach the worktree, so they aren't dirt (an untracked stangent.yaml,
        // page output): they're named in a warning instead (D353).
        var local = repo.Config.Fix.LocalFiles.Select(p => TestTarget.Normalize(p).TrimEnd('/')).Where(p => p.Length > 0).ToHashSet(StringComparer.Ordinal);
        var untracked = Git.Must(repo.Root, "ls-files", "--others", "--exclude-standard", "--full-name", "-z")
            .Split('\0', StringSplitOptions.RemoveEmptyEntries).Select(p => Strip(prefix, p)).ToHashSet(StringComparer.Ordinal);
        bool Ours(string p) => p == testFile || IsStangent(p) || Under(p, local);
        var dirty = Git.Changed(repo.Root).Select(p => Strip(prefix, p)).Where(p => !Ours(p) && !untracked.Contains(p)).Order(StringComparer.Ordinal).ToList();
        var leftOut = untracked.Where(p => !Ours(p) && p != StangentRepo.ConfigFile).Order(StringComparer.Ordinal).ToList();
        if (dirty.Count > 0)
            throw new StangentException("dirty_base", $"The checkout has changes beyond the proof's test ({string.Join(", ", dirty.Take(5))}{(dirty.Count > 5 ? ", …" : "")}): commit or put them aside first, so the fix starts from a known commit.", ExitCodes.Usage, dirty);

        var previous = (string?)Load(paths)?["stop"]?["reason"];
        var branchExists = Git.Run(repo.Root, "rev-parse", "--verify", "--quiet", "refs/heads/" + paths.Branch).Ok;
        string? kept = null;
        if (Directory.Exists(paths.Worktree) || branchExists || File.Exists(paths.State))
        {
            if (!replace)
                throw new StangentException("fix_exists", $"{key} already has a fix run (branch {paths.Branch}, {paths.Relative(paths.Dir)}). Pass --replace to start again: it removes that worktree and branch, and keeps the run's records under .stangent/runs/.", ExitCodes.Usage);
            if (Directory.Exists(paths.Worktree)) Git.Run(repo.Root, "worktree", "remove", "--force", paths.Worktree);
            Git.Run(repo.Root, "worktree", "prune");
            if (branchExists) Git.Must(repo.Root, "branch", "-D", paths.Branch);
            kept = Stangent.Core.RunShelf.Clear(paths.Dir);   // AU.2: the earlier run's records are kept, not deleted
        }
        Directory.CreateDirectory(paths.Dir);
        Git.Must(repo.Root, "worktree", "add", "-q", "-b", paths.Branch, paths.Worktree, baseCommit);
        var wtRoot = WorktreeRoot(paths, prefix);

        // The proof's test, committed first (D346, D350): from the checkout, where the reproducer wrote it.
        var source = Path.Combine(repo.Root, testFile);
        var target = Path.Combine(wtRoot, testFile);
        string? testCommit = null;
        if (File.Exists(source))
        {
            var text = File.ReadAllBytes(source);
            if (!File.Exists(target) || !File.ReadAllBytes(target).AsSpan().SequenceEqual(text))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, text);
                Git.Must(paths.Worktree, "add", "-f", "--", prefix + testFile);   // -f: under an ignored folder too (e2e/, D354)
                testCommit = Git.Commit(paths.Worktree, $"test: reproduce {paths.Key}\n\nThe bug proof's failing test (stangent ticket prove), committed before any fix (D346).");
            }
        }
        else if (!File.Exists(target))
        {
            Git.Run(repo.Root, "worktree", "remove", "--force", paths.Worktree);
            Git.Run(repo.Root, "branch", "-D", paths.Branch);
            throw new StangentException("no_test_file", $"The proof's test {testFile} is neither in the checkout nor at {baseCommit[..7]}.", ExitCodes.NotFound);
        }

        // What stangent needs in the worktree, git-ignored or left out of every check: its settings (when the repo doesn't
        // track them), the proof (for --verify, with the repo's path in its commands moved to the worktree) and the graph
        // (so the rebuild is incremental).
        var copied = new JsonArray();
        var yaml = Path.Combine(wtRoot, StangentRepo.ConfigFile);
        if (!File.Exists(yaml)) { File.Copy(Path.Combine(repo.Root, StangentRepo.ConfigFile), yaml); copied.Add(StangentRepo.ConfigFile); }
        // A local file or folder as the checkout has it (D351, D356): an SDK pin over the committed global.json, the app's
        // build scripts.
        foreach (var f in local.Order(StringComparer.Ordinal))
        {
            if (f == testFile || IsStangent(f) || f.Split('/').Contains("..")) continue;
            var from = Path.Combine(repo.Root, f);
            if (Directory.Exists(from)) CopyFolder(from, Path.Combine(wtRoot, f));
            else if (File.Exists(from))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(wtRoot, f))!);
                File.Copy(from, Path.Combine(wtRoot, f), overwrite: true);
            }
            else continue;
            if (!copied.Any(c => (string?)c == f)) copied.Add(f);
        }
        var wtTickets = new TicketPaths(wtRoot, key);
        Directory.CreateDirectory(wtTickets.Dir);
        var moved = proof.DeepClone().AsObject();
        foreach (var a in moved["attempts"]!.AsArray().OfType<JsonObject>())
            if (a["targetSpec"] is JsonObject spec && (string?)spec["args"] is { Length: > 0 } args)
                spec["args"] = args.Replace(repo.Root.TrimEnd('/'), wtRoot.TrimEnd('/'), StringComparison.Ordinal);
        moved.Remove("verification");
        File.WriteAllText(BugProof.File(wtTickets), CanonicalJson.Serialize(moved));
        var graph = GraphStore.PathFor(repo);
        if (File.Exists(graph)) File.Copy(graph, Path.Combine(wtRoot, ".stangent", "graph.sqlite"), overwrite: true);

        var warnings = new JsonArray();
        var proofCommit = ((string?)reproduced["commit"] ?? "").Replace("-dirty", "");
        if (proofCommit.Length > 0 && !baseCommit.StartsWith(proofCommit, StringComparison.Ordinal) && !proofCommit.StartsWith(baseCommit, StringComparison.Ordinal))
            warnings.Add($"the proof was made at {proofCommit[..Math.Min(7, proofCommit.Length)]}, the base is {baseCommit[..7]}: the test may fail differently here");
        if (!Git.Run(repo.Root, "check-ignore", "-q", ".stangent/fix/x").Ok)
            warnings.Add("`.stangent/fix/` isn't git-ignored here: add it to .gitignore, or the worktree shows as untracked");
        if (leftOut.Count > 0)
            warnings.Add($"{leftOut.Count} untracked file(s) left out of the worktree ({string.Join(", ", leftOut.Take(5))}{(leftOut.Count > 5 ? ", …" : "")}): commit one the fix needs, or list it in fix.localFiles");

        var state = new JsonObject
        {
            ["key"] = paths.Key, ["branch"] = paths.Branch, ["base"] = baseRef ?? "HEAD", ["baseCommit"] = baseCommit,
            ["worktree"] = paths.Relative(paths.Worktree), ["prefix"] = prefix,
            ["testFile"] = testFile, ["testName"] = (string)reproduced["testName"]!,
            ["failedBefore"] = (string?)reproduced["runs"]?[0]?["message"] ?? "",
            ["proofCommit"] = proofCommit, ["proofCostUsd"] = ProofCost(proof),
            ["testCommit"] = testCommit ?? baseCommit, ["copied"] = copied,
            ["capUsd"] = repo.Config.Fix.TicketUsd, ["callUsd"] = repo.Config.Fix.CallBudget.Usd, ["callTurns"] = repo.Config.Fix.CallBudget.Turns,
            // AU.1 (D699): the ticket version the fix starts from, kept even if the ticket is pulled again mid-fix.
            ["ticketVersion"] = TicketPull.CurrentVersion(repo.Root, paths.Key),
            ["context"] = null, ["round"] = 0, ["calls"] = new JsonArray(), ["checks"] = new JsonArray(),
            ["commits"] = testCommit is null ? new JsonArray() : new JsonArray(testCommit),
            ["stop"] = new JsonObject { ["reason"] = "in-progress", ["detail"] = "started" },
        };
        Move(repo, paths, previous, "in-progress", replace && previous is not null ? "started again (--replace)" + (kept is null ? "" : $"; the earlier run is kept at {paths.Relative(kept)}") : "started");
        Save(paths, state);
        return new JsonObject
        {
            ["key"] = paths.Key, ["branch"] = paths.Branch, ["worktree"] = paths.Relative(paths.Worktree), ["baseCommit"] = baseCommit,
            ["testFile"] = testFile, ["testCommit"] = testCommit, ["proofCostUsd"] = ProofCost(proof), ["warnings"] = warnings,
            ["earlierRun"] = kept is null ? null : paths.Relative(kept),
            ["next"] = new JsonObject { ["action"] = "prepare", ["command"] = $"stangent fix prepare {paths.Key} --context bundle" },
        };
    }

    /// <summary>The run's lifecycle through the state module (D114): an ended run starts again only through in-progress.</summary>
    static void Move(StangentRepo repo, FixPaths paths, string? from, string to, string reason)
    {
        if (from == to && to != "in-progress") return;
        if (from is not null and not "in-progress" && to != "in-progress")
        {
            StateChanges.Move(repo.Root, StateKinds.FixRun, paths.Key, from, "in-progress", StateActor.Code("fix start"), reason);
            from = "in-progress";
        }
        StateChanges.Move(repo.Root, StateKinds.FixRun, paths.Key, from, to, StateActor.Code(to == "in-progress" ? "fix start" : "fix check"), reason);
    }

    static double ProofCost(JsonObject? proof) =>
        Math.Round((proof?["attempts"]?.AsArray() ?? []).OfType<JsonObject>().Sum(a => Usage.FromJson(a["usage"]).CostUsd), 6);

    static string WorktreeRoot(FixPaths paths, string prefix) => prefix.Length == 0 ? paths.Worktree : Path.Combine(paths.Worktree, prefix.TrimEnd('/'));

    static string WorktreeRoot(FixPaths paths, JsonObject state) => WorktreeRoot(paths, (string?)state["prefix"] ?? "");

    static string Strip(string prefix, string gitPath) => prefix.Length == 0 ? gitPath : gitPath.StartsWith(prefix, StringComparison.Ordinal) ? gitPath[prefix.Length..] : "../" + gitPath;

    /// <summary>The path is one of these, or inside one of these folders.</summary>
    static bool Under(string path, IEnumerable<string> roots) => roots.Any(r => path == r || path.StartsWith(r + "/", StringComparison.Ordinal));

    static void CopyFolder(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    static bool IsStangent(string path) => path == ".stangent" || path.StartsWith(".stangent/", StringComparison.Ordinal);

    // ---- prepare ----

    /// <summary>The fixer's input (D345's two sides: <c>ticket</c> or <c>bundle</c>) and the limits the driver runs it under.</summary>
    public static JsonObject Prepare(StangentRepo repo, string key, string context)
    {
        if (!Contexts.Contains(context))
            throw new StangentException("usage", $"--context is files, ticket or bundle, not '{context}'.", ExitCodes.Usage);
        var paths = FixPaths.For(repo.Root, key);
        var state = LoadOrFail(paths);
        if ((string?)state["stop"]?["reason"] != "in-progress") return Step(repo, paths, state, (string)state["stop"]!["reason"]!);
        // A feature (D426 (3)): each slice is prepared once, after the one before it passed.
        if (IsFeature(state) ? (int?)state["round"] is not 0 : state["calls"]!.AsArray().Count > 0)
            throw new StangentException("already_run", $"{key}'s fixer has run already{(IsFeature(state) ? $" on slice {state["slice"]}" : "")}. Start again with `stangent fix start {key}{(IsFeature(state) ? " --feature" : "")} --replace`.", ExitCodes.Usage);
        if (context != "ticket") TicketBundle.LoadOrFail(repo.Root, key);
        AiPolicy.EnsureAllowed(repo.Config, "fix prepare");
        state["context"] = context;
        state["round"] = 1;
        if (Left(state) < 0.01) return Stop(repo, paths, state, "cap-hit", $"the ticket's ${(double)state["capUsd"]!:0.##} is spent (the {(IsFeature(state) ? "acceptance tests" : "proof")} took ${(double)state["proofCostUsd"]!:0.##})");
        WriteInput(repo, paths, state, null);
        Save(paths, state);
        return Step(repo, paths, state, "prepared");
    }

    static double Spent(JsonObject state) => (double)state["proofCostUsd"]! + CallsUsd(state);

    static double Left(JsonObject state) => IsFeature(state)
        ? Math.Min((double)state["capUsd"]! - Spent(state), SliceLeft(state))
        : (double)state["capUsd"]! - Spent(state);

    static void WriteInput(StangentRepo repo, FixPaths paths, JsonObject state, string? retry)
    {
        var key = paths.Key;
        var wtRoot = WorktreeRoot(paths, state);
        var pulled = TicketPull.LoadOrFail(repo.Root, key);
        var sb = new StringBuilder("# Instructions\n\n").Append(AiStep.Instructions("fixer.md"));
        sb.Append("\n# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(OutputSchema).TrimEnd('\n')).Append("\n```\n\n");
        sb.Append($"# The ticket: {key}\n\n");
        if (pulled["bug"] is JsonObject bug) sb.Append(TicketPull.FencedBug(bug, key));
        sb.Append('\n');
        sb.Append(TicketText.From(pulled).FencedProse);
        // D458 (2): where the ticket's value goes, by default too; on a feature, with the acceptance tests' answer for each place.
        var answers = IsFeature(state) ? ValueAnswers(repo.Root, key) : null;
        if ((string?)state["context"] == "bundle")
            sb.Append("# The ticket bundle\n\n").Append(TicketBundle.Markdown(TicketBundle.LoadOrFail(repo.Root, key), valueAnswers: answers)).Append('\n');
        else if ((string?)state["context"] == "files")
        {
            // D345 failed for the whole bundle (B fixed the same 12 for 27% more tokens): the finder's files only, D357.
            var files = TicketBundle.LoadOrFail(repo.Root, key)["points"]!.AsArray().OfType<JsonObject>()
                .Where(p => (string?)p["kind"] == StartingPoint.File).Select(p => (string)p["id"]!).Distinct(StringComparer.Ordinal).ToList();
            sb.Append("# Where the work likely starts\n\n");
            if (files.Count == 0) sb.Append("_The file finder named no file for this ticket._\n\n");
            else
            {
                sb.Append("The file finder's guess from the ticket, not checked; the cause may be elsewhere.\n\n");
                foreach (var file in files) sb.Append($"- `{file}`\n");
                sb.Append('\n');
            }
            var bundle = TicketBundle.LoadOrFail(repo.Root, key);
            if (TicketBundle.Places(bundle).Count > 0)
            {
                var md = new StringBuilder();
                ValuePath.Markdown(md, (JsonObject)bundle["valuePath"]!, answers);
                sb.Append(md.ToString()[1..]);   // "# Where the value goes": a top-level part of the input, as the others
            }
        }

        if (IsFeature(state)) SliceInput(sb, wtRoot, state);
        else
        {
            var testFile = (string)state["testFile"]!;
            var testPath = Path.Combine(wtRoot, testFile);
            sb.Append($"# The failing test\n\n`{state["testName"]}` in `{testFile}`, committed on this branch before you started. **Don't edit it.**\n\n");
            if (File.Exists(testPath)) sb.Append(Untrusted.Block($"test file {testFile}", File.ReadAllText(testPath))).Append('\n');
            sb.Append("How it failed on the unchanged code:\n\n").Append(Untrusted.Block("test output on the unchanged code", (string?)state["failedBefore"])).Append('\n');
        }

        if (Skills.ProjectInstructions.Markdown(Skills.ProjectInstructions.Find(wtRoot), "your current folder") is { } own) sb.Append(own);

        var targets = Targets(paths, state);
        // D483: the existing tests nearest the change, to run before handing in (a broken one costs the retry otherwise).
        if (NearbyTests(repo, key, pulled, state, targets) is { } nearby) sb.Append(nearby);
        sb.Append("# Where you work\n\nYour current folder is the worktree: edit the repo's source there and nowhere else.\n\n");
        sb.Append("| what | command |\n|---|---|\n");
        foreach (var build in targets.Select(t => t.BuildCommand).OfType<string>().Distinct(StringComparer.Ordinal)) sb.Append($"| build | `{build}` |\n");
        foreach (var c in targets.SelectMany(TestCommands).Distinct(StringComparer.Ordinal)) sb.Append($"| run tests | `{c} …` |\n");
        sb.Append($"\n# Your limits\n\n- At most {CallTurns(state)} turns and ${CallBudget(state):0.##} for this call; stopping at the cap stops the ticket (D348).\n");
        sb.Append($"- Edit only files in your current folder; never the {(IsFeature(state) ? "acceptance tests" : "failing test")}, `.stangent/`, `.git/` or `stangent.yaml`.\n");
        sb.Append("- Run only the commands above. Don't commit, push or open a pull request.\n");
        if (retry is not null) sb.Append("\n# Your previous attempt (retry)\n\nYour edits are still in the worktree. The checks that failed:\n\n").Append(retry).Append('\n');
        Directory.CreateDirectory(paths.Work);
        File.WriteAllText(paths.Input, sb.ToString());
    }

    /// <summary>D458 (3): a feature's answer for each place of the value path, in words, with whether the graph shows the
    /// test reaching it (from the slices); null without approved tests that answer places.</summary>
    static Dictionary<string, string>? ValueAnswers(string root, string key)
    {
        var tpaths = new TicketPaths(root, key);
        if (Feature.AcceptanceTests.Load(tpaths) is not { } record || record["places"] is not JsonArray { Count: > 0 }) return null;
        var words = Feature.AcceptanceTests.PlaceWords(record);
        foreach (var p in (Feature.FeatureSlices.Load(tpaths)?["places"] as JsonArray ?? []).OfType<JsonObject>())
            if (words.ContainsKey((string)p["id"]!))
                words[(string)p["id"]!] += (string?)p["reach"] switch
                {
                    "reaches" => " (the graph shows the test reaching it)",
                    "not-shown" => " (the graph doesn't show the test reaching it)",
                    _ => "",
                };
        return words;
    }

    static string Fence(string file) => Path.GetExtension(file) switch { ".cs" => "csharp", ".ts" => "ts", ".tsx" => "tsx", ".js" => "js", ".py" => "python", _ => "" };

    static int CallTurns(JsonObject state) => (int)state["callTurns"]!;

    /// <summary>A call's cap: its own $1, never more than what's left of the ticket's $3 (D348).</summary>
    static double CallBudget(JsonObject state) => Usage.Budget(Math.Min((double)state["callUsd"]!, Left(state)));

    /// <summary>The proof's test target as the worktree's copy of the proof has it (the repo's path moved there).</summary>
    static TestTarget? Target(FixPaths paths, JsonObject state)
    {
        if (IsFeature(state)) return SliceTarget(state);
        var proof = BugProof.Load(new TicketPaths(WorktreeRoot(paths, state), paths.Key));
        var latest = proof?["attempts"]?.AsArray().OfType<JsonObject>().LastOrDefault(a => (string?)a["outcome"] == "reproduced");
        return latest?["targetSpec"] is JsonObject spec ? TestTarget.FromJson(spec) : null;
    }

    /// <summary>D452: every test target this round's tests run in, in order: a bug's proof target, or each distinct target
    /// of the current slice's tests (a feature's one slice may hold unit, integration and browser tests).</summary>
    static List<TestTarget> Targets(FixPaths paths, JsonObject state)
    {
        if (!IsFeature(state)) return Target(paths, state) is { } t ? [t] : [];
        return [.. CurrentTests(state).Select(x => TestJson(state, x.N)["targetSpec"]!).DistinctBy(j => (string?)j["id"])
            .Select(TestTarget.FromJson)];
    }

    /// <summary>
    /// D483: the existing test fixtures nearest the ticket's starting points (the graph, as the test writer's "How this code
    /// is tested here", D480), the frozen tests left out, grouped by fixture, with a command per target the fixer may run.
    /// Null when there are none in a target it runs.
    /// </summary>
    internal static string? NearbyTests(StangentRepo repo, string key, JsonObject pulled, JsonObject state, List<TestTarget> targets,
        List<(string File, string Name)>? found = null)
    {
        if (found is null)
        {
            JsonObject bundle;
            try { bundle = TicketBundle.LoadOrFail(repo.Root, key); }
            catch (StangentException) { return null; }
            found = Stangent.Tickets.Feature.TestedHere.NearestTests(repo, bundle, TicketText.From(pulled).Quotable);
        }
        var frozen = ProofTests(state).Select(t => t.File).ToHashSet(StringComparer.Ordinal);
        var mtp = File.Exists(Path.Combine(repo.Root, "global.json")) && File.ReadAllText(Path.Combine(repo.Root, "global.json")).Contains("Microsoft.Testing.Platform", StringComparison.Ordinal);
        var lines = new List<string>();
        foreach (var t in targets)
        {
            var fixtures = found.Where(f => !frozen.Contains(f.File) && t.Allows(f.File))
                .Select(f => (f.File, Fixture: f.Name.Split('.')[0])).DistinctBy(f => f.Fixture).Take(12).ToList();
            if (fixtures.Count == 0) continue;
            var command = t.Runner switch
            {
                "dotnet" when mtp => $"dotnet test --project {Quote(t.Project!)} " + string.Join(" ", fixtures.Select(f => $"--filter-class \"*.{f.Fixture}\"")),
                "dotnet" => $"dotnet test {Quote(t.Project!)} --filter \"" + string.Join("|", fixtures.Select(f => $"FullyQualifiedName~.{f.Fixture}.")) + "\"",
                "vitest" => $"cd {t.Dir} && npx vitest run " + string.Join(" ", fixtures.Select(f => Quote(Path.GetRelativePath(t.Dir, f.File).Replace('\\', '/')))),
                "jest" => $"cd {t.Dir} && npx jest " + string.Join(" ", fixtures.Select(f => Quote(Path.GetRelativePath(t.Dir, f.File).Replace('\\', '/')))),
                _ => null,
            };
            if (command is null) continue;
            lines.Add($"- `{t.Id}`: {string.Join(", ", fixtures.Select(f => $"`{f.Fixture}`"))}\n\n  ```bash\n  {command}\n  ```");
        }
        if (lines.Count == 0) return null;
        return "# Existing tests near your change (D483)\n\nThe repo's own tests nearest the code you're changing, from the code graph. **Run them before you hand in, "
            + "and keep them passing**: code's check then runs every test in the target, and a test your change breaks costs your one retry.\n\n"
            + string.Join("\n", lines) + "\n\n";
    }

    static IEnumerable<string> TestCommands(TestTarget? t)
    {
        if (t is null) yield break;
        switch (t.Runner)
        {
            case "dotnet":
                yield return $"dotnet test {Quote(t.Project!)}";
                yield return $"dotnet test --project {Quote(t.Project!)}";
                break;
            case "vitest": yield return "npx vitest run"; break;
            case "jest": yield return "npx jest"; break;
        }
    }

    static string Quote(string s) => "'" + s.Replace("'", "'\\''") + "'";

    /// <summary>The fixer's limits (D60, D89, D348): read and edit inside the worktree only, never stangent's folder, git's,
    /// the proof's test or a copied stangent.yaml; only the target's build and test commands; its turn and dollar caps.
    /// Paths absolute (D89). Its plan comes back as structured output, so it never reads or writes stangent's files.</summary>
    public static JsonObject Limits(FixPaths paths, JsonObject state)
    {
        var wt = ClaudeRules.Absolute(WorktreeRoot(paths, state));
        var gitRoot = ClaudeRules.Absolute(paths.Worktree);
        var allowed = new List<string> { $"Read({wt}/**)", $"Edit({wt}/**)" };
        foreach (var target in Targets(paths, state))
        {
            if (target.BuildCommand is { } build) allowed.Add($"Bash({build}:*)");
            allowed.AddRange(TestCommands(target).Select(c => $"Bash({c}:*)"));
            if (target.Runner is "vitest" or "jest") allowed.Add($"Bash(cd {target.Dir})");
        }
        allowed = [.. allowed.Distinct(StringComparer.Ordinal)];
        var denied = new List<string>
        {
            $"Read({wt}/.stangent/**)", $"Edit({wt}/.stangent/**)", $"Read({gitRoot}/.git/**)", $"Edit({gitRoot}/.git/**)", $"Edit({gitRoot}/.git)",
        };
        denied.AddRange(ProofTests(state).Select(t => t.File).Distinct().Select(f => $"Edit({wt}/{f})"));
        denied.Add($"Edit({wt}/{StangentRepo.ConfigFile})");
        // D430: the repo's own instructions and skills are the developers', read but never edited.
        denied.AddRange(Skills.ProjectInstructions.Protected(Skills.ProjectInstructions.Find(WorktreeRoot(paths, state))).Select(p => $"Edit({wt}/{p})"));
        foreach (var c in state["copied"]!.AsArray().Select(c => (string)c!).Where(c => c != StangentRepo.ConfigFile))
        {
            denied.Add($"Edit({wt}/{c})");
            if (Directory.Exists(Path.Combine(WorktreeRoot(paths, state), c))) denied.Add($"Edit({wt}/{c}/**)");
        }
        return new JsonObject
        {
            ["cwd"] = WorktreeRoot(paths, state),
            ["tools"] = "Read,Grep,Glob,Edit,Write,Bash",
            ["allowedTools"] = new JsonArray([.. allowed.Distinct().Select(x => (JsonNode)x)]),
            ["disallowedTools"] = new JsonArray([.. denied.Select(x => (JsonNode)x)]),
            ["permissionMode"] = "dontAsk", ["maxTurns"] = CallTurns(state), ["maxBudgetUsd"] = CallBudget(state), ["multiTurn"] = true,
            ["env"] = AgentEnv.Limits(StangentRepo.Discover(paths.Root)),
            ["sandbox"] = AgentSandbox.Limits(AgentSandbox.WorktreeDenies(WorktreeRoot(paths, state)), Targets(paths, state).Select(t => t.Runner)),
            ["restore"] = TestTarget.RestoreAll(Targets(paths, state), WorktreeRoot(paths, state)),
        };
    }

    /// <summary>What the driver reads: run the fixer (<c>run</c>), or nothing more (<c>none</c>) and why.</summary>
    static JsonObject Step(StangentRepo repo, FixPaths paths, JsonObject state, string status)
    {
        var running = (string?)state["stop"]?["reason"] == "in-progress";
        var next = running
            ? new JsonObject
            {
                ["action"] = "run", ["agent"] = Agent, ["schema"] = OutputSchema,
                ["input"] = paths.Relative(paths.Input), ["output"] = paths.Relative(paths.Output),
                ["limits"] = Limits(paths, state),
            }
            : new JsonObject { ["action"] = "none", ["command"] = $"stangent fix report {paths.Key}" };
        return new JsonObject
        {
            ["key"] = paths.Key, ["status"] = status, ["round"] = (int?)state["round"] ?? 0, ["branch"] = paths.Branch,
            ["stop"] = state["stop"]!.DeepClone(), ["spentUsd"] = Math.Round(Spent(state), 4), ["capUsd"] = state["capUsd"]!.DeepClone(), ["next"] = next,
            ["slice"] = IsFeature(state) ? (int?)state["slice"] : null,
        };
    }

    static JsonObject Stop(StangentRepo repo, FixPaths paths, JsonObject state, string reason, string detail)
    {
        // What the fixer edited stays on the branch (D348), committed so the branch holds it.
        if (Directory.Exists(paths.Worktree) && Edited(paths, state).Count > 0)
            CommitEdits(paths, state, reason == "fixed" ? (IsFeature(state) ? $"feat: {paths.Key} slice {state["slice"]}" : $"fix: {paths.Key}") : $"wip: {paths.Key} (stopped: {reason})", detail);
        Move(repo, paths, (string?)state["stop"]?["reason"], reason, detail);
        state["stop"] = new JsonObject { ["reason"] = reason, ["detail"] = detail };
        Save(paths, state);
        return Step(repo, paths, state, reason);
    }

    /// <summary>D543 (2): the commit trailer naming the ticket the fix agent's commit is for.</summary>
    public const string Trailer = "Stangent-Fix";

    /// <summary>AU.8 (D699): the trailers naming the run that made the commit (the driver's id, so the run log and the kept
    /// records find it) and the ticket version the fix started from.</summary>
    public const string RunTrailer = "Stangent-Run", VersionTrailer = "Stangent-Ticket-Version";

    static string Trailers(FixPaths paths, JsonObject state)
    {
        var lines = new List<string> { $"{Trailer}: {paths.Key}" };
        if (Environment.GetEnvironmentVariable("STANGENT_RUN_ID") is { Length: > 0 } run) lines.Add($"{RunTrailer}: {run}");
        if ((string?)state["ticketVersion"] is { Length: > 0 } version) lines.Add($"{VersionTrailer}: {version}");
        return string.Join("\n", lines);
    }

    static void CommitEdits(FixPaths paths, JsonObject state, string subject, string detail)
    {
        var prefix = (string?)state["prefix"] ?? "";
        // An excluded path that git already ignores is left out: git refuses an ignored path named in a pathspec, and
        // `add -A` skips it anyway (a repo that git-ignores stangent.yaml, D355).
        var specs = new List<string> { "add", "-A", "--", prefix.Length == 0 ? "." : prefix };
        specs.AddRange(new[] { ".stangent" }.Concat(state["copied"]!.AsArray().Select(c => (string)c!))
            .Where(p => !Git.Run(paths.Worktree, "check-ignore", "-q", "--no-index", prefix + p).Ok)
            .Select(p => $":(exclude){prefix}{p}"));
        Git.Must(paths.Worktree, [.. specs]);
        if (Git.Run(paths.Worktree, "diff", "--cached", "--quiet").Ok) return;
        // D543 (2): the trailer tells Phase 6's PR review, wherever it runs, that the fix agent made this commit.
        var sha = Git.Commit(paths.Worktree, $"{subject}\n\n{detail}\n\nEdited by stangent-fixer and checked by stangent fix check (D343). Not pushed (D347).\n\n{Trailers(paths, state)}");
        state["commits"]!.AsArray().Add(sha);
    }

    /// <summary>Files edited on the branch since the proof's test was committed, relative to the stangent root: the test,
    /// stangent's folder and copied settings left out.</summary>
    static List<string> Edited(FixPaths paths, JsonObject state)
    {
        var prefix = (string?)state["prefix"] ?? "";
        var copied = state["copied"]!.AsArray().Select(c => (string)c!).ToHashSet(StringComparer.Ordinal);
        var committed = Git.Must(paths.Worktree, "diff", "--name-only", (string)state["testCommit"]!, "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return [.. Git.Changed(paths.Worktree).Concat(committed).Select(p => Strip(prefix, p))
            .Where(p => !IsStangent(p) && !Under(p, copied)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    // ---- check ----

    sealed record CheckResult(string Name, string Result, string Summary, string Output)
    {
        public bool Failed => Result == "failed";
    }

    /// <summary>
    /// The fixer's call just ended: its cost and turns are recorded, then code runs the checks in order, stopping at the
    /// first that fails (D343, D346, D350): <b>plan</b> (points in the base graph, quotes word for word, tests real),
    /// <b>files</b> (each edit planned or in a planned file's reach), <b>build</b>, <b>tests</b> (the proof's
    /// <c>--verify</c>: only <c>passed</c> passes), <b>test reach</b> (the graph rebuilt in the worktree; the proof's test
    /// among a planned point's tests, else not checked). One retry with the failures; then the ticket stops.
    /// </summary>
    public static async Task<JsonObject> CheckAsync(StangentRepo repo, string key, JsonNode? claudeResult, ICommandRunner runner, GraphRebuild rebuild, CancellationToken ct = default)
    {
        var paths = FixPaths.For(repo.Root, key);
        var state = LoadOrFail(paths);
        if ((string?)state["stop"]?["reason"] != "in-progress") return Step(repo, paths, state, (string)state["stop"]!["reason"]!);
        if ((int?)state["round"] is not (1 or 2))
            throw new StangentException("not_prepared", $"Run `stangent fix prepare {key}` first.", ExitCodes.Usage);
        if (state["standards"] is JsonObject)
            throw new StangentException("review_due", $"{key}'s standards reviewer runs next: record its call with `stangent fix standards {key} --usage <result>`.", ExitCodes.Usage);
        if (state["look"] is JsonObject)
            throw new StangentException("look_due", $"{key}'s second look runs next: record its call with `stangent fix look {key} --usage <result>` (D461).", ExitCodes.Usage);
        // The caps are enforced from the call's own result (D81, D104), so it's required.
        if (claudeResult is not JsonObject result)
            throw new StangentException("usage", "fix check needs --usage <Claude Code's JSON result, with the driver's rounds>: the ticket's turn and dollar caps are enforced from it (D348).", ExitCodes.Usage);
        var round = (int)state["round"]!;
        var usage = Usage.FromClaudeResult(result);
        var subtype = (string?)result["subtype"];
        var turns = result["rounds"] is JsonValue r && r.TryGetValue<int>(out var n) ? n : (int?)result["num_turns"] ?? 0;
        state["calls"]!.AsArray().Add(new JsonObject
        {
            ["call"] = state["calls"]!.AsArray().Count + 1, ["turns"] = turns, ["costUsd"] = usage.CostUsd,
            ["inputTokens"] = usage.InputTokens + usage.CacheReadTokens + usage.CacheWriteTokens, ["outputTokens"] = usage.OutputTokens,
            ["ended"] = subtype, ["model"] = usage.Run is { Model: not RunSettings.UnknownValue } rs ? rs.Model : usage.Model,
            ["effort"] = usage.Run is { Effort: not RunSettings.UnknownValue } re ? re.Effort : null,
        });

        if (subtype is { } s && (s.Contains("max_turns", StringComparison.Ordinal) || s.Contains("budget", StringComparison.Ordinal)))
            return Stop(repo, paths, state, "cap-hit", $"the fixer's call {round} stopped at its cap ({s}: {turns} turns, ${usage.CostUsd:0.##})");
        if (IsFeature(state) && SliceLeft(state) < -0.005)
            return Stop(repo, paths, state, "cap-hit", $"slice {state["slice"]}'s ${(double)state["sliceCapUsd"]!:0.##} is spent");
        if (Spent(state) > (double)state["capUsd"]! + 0.005)
            return Stop(repo, paths, state, "cap-hit", $"the ticket's ${(double)state["capUsd"]!:0.##} is spent (${Spent(state):0.##})");

        var output = File.Exists(paths.Output) ? File.ReadAllText(paths.Output) : "";
        JsonObject? plan = null;
        try { plan = output.Trim().Length > 0 ? JsonNode.Parse(output) as JsonObject : null; } catch (JsonException) { }
        // D447 (c): the fixer says the test is wrong. Code checks the claim's form as check 1; it passes → the ticket
        // stops for a person, nothing kept; it fails → a failed plan check, retried as any other.
        if (plan is not null && plan.ContainsKey("testWrong"))
        {
            var (check, disputed) = CheckTestWrong(repo, paths, state, output, plan);
            Directory.CreateDirectory(paths.Checks);
            RecordCheck(paths, state, round, 1, check);
            if (disputed is null) return await Finish(repo, paths, state, round, check, check, null, output, runner, ct);
            WritePlan(repo, paths, state, plan, []);
            state["testDisputed"] = disputed;
            return Stop(repo, paths, state, "test-disputed", Disputed(disputed));
        }
        if (plan is not null && plan["changes"] is JsonArray { Count: 0 } && (string?)plan["gaveUp"] is { Length: > 0 } gaveUp && Edited(paths, state).Count == 0)
        {
            WritePlan(repo, paths, state, plan, []);
            return Stop(repo, paths, state, "gave-up", gaveUp);
        }

        var checks = await RunChecks(repo, paths, state, output, plan, runner, rebuild, ct);
        Directory.CreateDirectory(paths.Checks);
        for (var i = 0; i < checks.Count; i++) RecordCheck(paths, state, round, i + 1, checks[i]);

        var failed = checks.FirstOrDefault(c => c.Failed);
        if (failed is null)
        {
            // D461: every code check passed, so the fixer takes a second look at the value path's other places first.
            var look = BeginLook(repo, paths, state, round, checks.Count + 1);
            if (look is null)
            {
                Save(paths, state);
                return LookStep(repo, paths, state, "look");
            }
            RecordCheck(paths, state, round, checks.Count + 1, look);
            return await AfterChecks(repo, paths, state, round, checks.Count + 2, checks[^1], output, runner, ct);
        }
        return await Finish(repo, paths, state, round, failed, checks[^1], null, output, runner, ct);
    }

    /// <summary>The code checks in order, stopping at the first that fails: plan, files, style, build, tests, test reach.</summary>
    static async Task<List<CheckResult>> RunChecks(StangentRepo repo, FixPaths paths, JsonObject state, string output, JsonObject? plan,
        ICommandRunner runner, GraphRebuild rebuild, CancellationToken ct)
    {
        var checks = new List<CheckResult>();
        var reach = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var points = new List<(string File, string? Id)>();
        var c1 = CheckPlan(repo, paths, state, output, plan, reach, points);
        checks.Add(c1);
        if (!c1.Failed) WritePlan(repo, paths, state, plan!, points.Select(p => (p.File, p.Id, reach.GetValueOrDefault(p.File) ?? [])).ToList());
        if (!c1.Failed) checks.Add(CheckFiles(paths, state, plan!, reach));
        if (!checks[^1].Failed) checks.Add(await CheckStyle(repo, paths, state, runner, ct));
        if (!checks[^1].Failed) checks.Add(await CheckBuild(paths, state, runner, ct));
        if (!checks[^1].Failed) checks.Add(await CheckTests(repo, paths, state, points, runner, ct));
        if (!checks[^1].Failed) checks.Add(await CheckReach(paths, state, points, rebuild, ct));
        return checks;
    }

    /// <summary>The code checks (and the second look) passed: the standards check, then the end of the round.</summary>
    static async Task<JsonObject> AfterChecks(StangentRepo repo, FixPaths paths, JsonObject state, int round, int index, CheckResult reached,
        string output, ICommandRunner runner, CancellationToken ct)
    {
        // D442 (1): the change is checked against the repo's rules; the reviewer runs next.
        var standards = BeginStandards(repo, paths, state, round, index);
        if (standards is null)
        {
            Save(paths, state);
            return ReviewStep(repo, paths, state, "review");
        }
        RecordCheck(paths, state, round, index, standards);
        return await Finish(repo, paths, state, round, standards.Failed ? standards : null, reached, standards, output, runner, ct);
    }

    /// <summary>The round's checks are done: the next slice, fixed, the one retry with the failure, or the end.
    /// <paramref name="reached"/> is test reach's result when every check passed.</summary>
    static async Task<JsonObject> Finish(StangentRepo repo, FixPaths paths, JsonObject state, int round, CheckResult? failed, CheckResult reached,
        CheckResult? standards, string output, ICommandRunner runner, CancellationToken ct)
    {
        if (failed is null && IsFeature(state) && await NextSlice(repo, paths, state, Passed(reached, standards), runner, ct) is { } next) return next;
        if (failed is null)
        {
            var skippedNote = IsFeature(state) && state["skipped"] is JsonArray { Count: > 0 } sk ? $"; slice(s) {string.Join(", ", sk.Select(x => (int)x!))} already passed with no edit" : "";
            return Stop(repo, paths, state, "fixed", Passed(reached, standards) + skippedNote);
        }
        if (round == 2)
            return Stop(repo, paths, state, "check-failed", $"the {failed.Name} check failed after the retry: {failed.Summary}");
        if (Left(state) < 0.01)
            return Stop(repo, paths, state, "cap-hit", $"the {failed.Name} check failed and nothing is left of the ticket's ${(double)state["capUsd"]!:0.##} for the retry");
        state["round"] = 2;
        WriteInput(repo, paths, state, $"- **{failed.Name}**: {failed.Summary}\n\n{Untrusted.Block($"output of {failed.Name}", Tail(failed.Output, RetryChars))}\nYour plan was:\n\n```json\n{Tail(output, RetryChars)}\n```\n");
        if (File.Exists(paths.Output)) File.Delete(paths.Output);
        Save(paths, state);
        return Step(repo, paths, state, "retry");
    }

    static string Tail(string text, int chars) => text.Length <= chars ? text : "…" + text[^chars..];

    static void WritePlan(StangentRepo repo, FixPaths paths, JsonObject state, JsonObject plan, List<(string File, string? Id, List<string> Reach)> resolved)
    {
        var changes = new JsonArray();
        var list = plan["changes"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        for (var i = 0; i < list.Count && i < resolved.Count; i++)
            changes.Add(new JsonObject
            {
                ["file"] = resolved[i].File, ["point"] = resolved[i].Id, ["why"] = list[i]["why"]!.DeepClone(),
                ["reach"] = new JsonArray([.. resolved[i].Reach.Select(x => (JsonNode)x)]),
            });
        var taskPlan = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = paths.Key, ["baseCommit"] = (string)state["baseCommit"]!,
            ["test"] = new JsonObject { ["file"] = state["testFile"]!.DeepClone(), ["name"] = state["testName"]!.DeepClone(), ["failedBefore"] = state["failedBefore"]!.DeepClone() },
            ["changes"] = changes, ["gaveUp"] = (string?)plan["gaveUp"],
        };
        var errors = SchemaRegistry.Embedded.Validate(PlanSchema, taskPlan.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_plan", "The task plan broke its contract (a stangent bug).", ExitCodes.Failed, errors);
        File.WriteAllText(paths.Plan, CanonicalJson.Serialize(taskPlan));
        state["plan"] = paths.Relative(paths.Plan);
    }

    /// <summary>Check 1 (D344): the schema; every point in the graph at the base, in its file; every quote word for word
    /// (<see cref="Quotes.InText"/>, as <c>fsd review</c>); a test name a real test. Fills each planned file's reach
    /// from the base graph, as <c>graph impact --file</c> walks it.</summary>
    static CheckResult CheckPlan(StangentRepo repo, FixPaths paths, JsonObject state, string output, JsonObject? plan,
        Dictionary<string, List<string>> reach, List<(string File, string? Id)> points)
    {
        if (plan is null) return new("plan", "failed", "no plan came back (no JSON object as the structured output)", output);
        var schema = SchemaRegistry.Embedded.ValidateDeep(OutputSchema, plan.ToJsonString());
        if (schema.Count > 0) return new("plan", "failed", $"the plan doesn't match {OutputSchema}: {schema[0]}", string.Join('\n', schema));
        var graph = GraphStore.Load(GraphStore.PathFor(repo));
        if (graph is null) return new("plan", "failed", "no code graph at the base: run `stangent graph build`", "");
        var analyzer = new ImpactAnalyzer(graph);
        var errors = new List<string>();
        var notes = new List<string>();
        if (graph.Commit is { Length: > 0 } gc && !((string)state["baseCommit"]!).StartsWith(gc, StringComparison.Ordinal) && !gc.StartsWith((string)state["baseCommit"]!, StringComparison.Ordinal))
            notes.Add($"note: the graph was built at {gc[..Math.Min(7, gc.Length)]}, the base is {((string)state["baseCommit"]!)[..7]}");
        var pulled = TicketPull.LoadOrFail(repo.Root, paths.Key);
        var ticketText = TicketText.From(pulled).Quotable;
        var bundle = (string?)state["context"] == "bundle" ? TicketBundle.LoadOrFail(repo.Root, paths.Key) : null;
        var testFile = (string)state["testFile"]!;
        var testName = (string)state["testName"]!;
        var baseCommit = (string)state["baseCommit"]!;
        var prefix = (string?)state["prefix"] ?? "";
        var changes = plan["changes"]!.AsArray().OfType<JsonObject>().ToList();
        if (changes.Count == 0) errors.Add("the plan names no change (and no gaveUp)");
        for (var i = 0; i < changes.Count; i++)
        {
            var c = changes[i];
            var at = $"changes[{i}]";
            var file = TestTarget.Normalize((string)c["file"]!);
            string? id = null;
            if (file.StartsWith('/') || file.Split('/').Contains("..") || IsStangent(file) || file.StartsWith(".git/", StringComparison.Ordinal))
                errors.Add($"{at}: `{file}` isn't a path inside the repo's source");
            else if (ProofTests(state).Any(t => t.File == file))
                errors.Add($"{at}: `{file}` is {(IsFeature(state) ? "an acceptance test" : "the proof's test")}, which the fix may not change");
            else if (Git.Run(repo.Root, "cat-file", "-e", $"{baseCommit}:{prefix}{file}").Ok)
            {
                var point = (string?)c["point"];
                if (point is null) errors.Add($"{at}: `{file}` exists at the base, so the change names its point (the method or type changed)");
                else
                {
                    var found = analyzer.Find(point) is { } exact ? [exact] : analyzer.Resolve(point);
                    var inFile = found.Where(f => f.File == file).ToList();
                    if (inFile.Count == 0)
                        errors.Add(found.Count == 0 ? $"{at}: no point `{point}` in the code graph at the base"
                            : $"{at}: `{point}` is in {string.Join(", ", found.Select(f => f.File ?? "?").Distinct().Take(3))}, not in `{file}`");
                    else id = inFile[0].Id;
                }
                var starts = analyzer.InFile(file);
                // Code only: a test that reaches the change isn't the fix's to edit (fresh check, D352).
                if (starts.Any(n => n.IsTest)) errors.Add($"{at}: `{file}` holds tests; the fix may not change existing tests");
                reach[file] = [.. analyzer.Affected(starts).Where(a => !a.Node.IsTest).Select(a => a.Node.File).OfType<string>().Where(f => f != file).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            }
            else reach.TryAdd(file, []);   // a new file: no point yet, and nothing reaches it
            points.Add((file, id));

            var why = (JsonObject)c["why"]!;
            var kind = (string)why["kind"]!;
            var extra = why.Select(p => p.Key).Where(k => k != "kind" && k != (kind == "test" ? "test" : "quote") && !(kind == "fsd" && k == "section")).ToList();
            if (extra.Count > 0) errors.Add($"{at}.why: one reason only; `{kind}` takes no {string.Join(", ", extra)}");
            switch (kind)
            {
                case "ticket" or "fsd":
                    if (QuoteError(why, kind, ticketText, bundle) is { } bad) errors.Add($"{at}.why: {bad}");
                    break;
                case "test":
                    var name = (string?)why["test"];
                    if (name is null || !ProofTests(state).Any(t => RealTest(graph, name, t.Name))) errors.Add($"{at}.why: `{name}` isn't a test in the code graph or the proof's test");
                    break;
            }
        }
        var summary = errors.Count == 0 ? $"{changes.Count} change(s): every point and quote checks out" : $"{errors.Count} problem(s): {errors[0]}";
        return new("plan", errors.Count == 0 ? "passed" : "failed", summary, string.Join('\n', notes.Concat(errors.Count == 0 ? changes.Select((c, i) => $"{points[i].File} · {points[i].Id ?? "(new file)"}") : errors)));
    }

    static string Short(string s) => s.Length <= 80 ? s : s[..77] + "…";

    /// <summary>A ticket or FSD reason's quote, checked word for word (D344, <see cref="Quotes.InText"/>); null when it
    /// checks out. Shared by check 1 and the <c>testWrong</c> claim (D447 (c)).</summary>
    static string? QuoteError(JsonObject why, string kind, string ticketText, JsonObject? bundle)
    {
        if (kind == "ticket")
            return (string?)why["quote"] is not { } q ? "a ticket reason quotes the ticket"
                : Quotes.InText(q, ticketText) ? null : $"\"{Short(q)}\" isn't in the ticket word for word (or is under 4 words and not a whole line)";
        if (bundle is null) return "an FSD reason needs the bundle, and this run has --context ticket";
        var section = (bundle["sections"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(s => (string?)s["id"] == (string?)why["section"]);
        if (section is null) return $"no FSD section `{why["section"]}` in the bundle";
        return (string?)why["quote"] is not { } fq || !Quotes.InText(fq, (string)section["text"]!) ? $"the quote isn't in section `{why["section"]}` word for word" : null;
    }

    static bool RealTest(CodeGraph graph, string name, string proofTest) =>
        BugProof.SameTest(name, proofTest) || BugProof.SameTest(proofTest, name)
        || graph.AllNodes.Any(n => n.IsTest && n.Kind == NodeKind.Method && (MethodName(n.Id) == name || n.Name == name || BugProof.SameTest(name, MethodName(n.Id))));

    /// <summary>A method's graph id as a full name: <c>Shop.Tests|M:Shop.Tests.A.B(System.Int32)</c> → <c>Shop.Tests.A.B</c>.</summary>
    static string MethodName(string id)
    {
        var at = id.IndexOf("M:", StringComparison.Ordinal);
        var name = at < 0 ? id : id[(at + 2)..];
        return name.Contains('(') ? name[..name.IndexOf('(')] : name;
    }

    /// <summary>Check 2 (D344): every edited file is planned or in a planned file's reach; the others are listed and fail it.</summary>
    static CheckResult CheckFiles(FixPaths paths, JsonObject state, JsonObject plan, Dictionary<string, List<string>> reach)
    {
        var frozen = ProofTests(state).Select(t => t.File).ToHashSet(StringComparer.Ordinal);
        var edited = Edited(paths, state);
        state["edited"] = new JsonArray([.. edited.Where(f => !frozen.Contains(f)).Select(f => (JsonNode)f)]);
        if (edited.FirstOrDefault(frozen.Contains) is { } touched)
            return new("files", "failed", IsFeature(state) ? $"the acceptance test file `{touched}` was edited; they're frozen once approved (D426)" : $"the proof's test `{touched}` was edited; the fix may not change it", string.Join('\n', edited));
        var fixes = edited.ToList();
        if (fixes.Count == 0) return new("files", "failed", "nothing was edited", "");
        var allowed = reach.Keys.Concat(reach.Values.SelectMany(v => v)).ToHashSet(StringComparer.Ordinal);
        var outside = fixes.Where(f => !allowed.Contains(f)).ToList();
        state["outsideReach"] = new JsonArray([.. outside.Select(f => (JsonNode)f)]);
        var lines = fixes.Select(f => $"{(outside.Contains(f) ? "outside" : reach.ContainsKey(f) ? "planned" : "in reach")}  {f}");
        return outside.Count == 0
            ? new("files", "passed", $"{fixes.Count} file(s) edited, each planned or in a planned file's reach", string.Join('\n', lines))
            : new("files", "failed", $"{outside.Count} edited file(s) in neither the plan nor its reach: {string.Join(", ", outside.Take(5))}", string.Join('\n', lines));
    }

    /// <summary>The style check (D431): the repo's own linters on the edited files, failing only problems the fix added.</summary>
    static async Task<CheckResult> CheckStyle(StangentRepo repo, FixPaths paths, JsonObject state, ICommandRunner runner, CancellationToken ct)
    {
        var edited = state["edited"]!.AsArray().Select(e => (string)e!).ToList();
        var o = await StyleCheck.RunAsync(repo.Root, WorktreeRoot(paths, state), (string?)state["prefix"] ?? "", (string)state["baseCommit"]!,
            edited, Path.Combine(paths.Work, "style"), runner, ct);
        return new("style", o.Result, o.Summary, o.Output);
    }

    /// <summary>Check 3: the proof target's build command, in the worktree.</summary>
    static async Task<CheckResult> CheckBuild(FixPaths paths, JsonObject state, ICommandRunner runner, CancellationToken ct)
    {
        // D452: a feature's one slice may span several targets; each one's build runs, in order, the first failure failing.
        var builds = Targets(paths, state).Select(t => t.BuildCommand).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        if (builds.Count == 0) return new("build", "skipped", "the proof's test target has no build command; the tests check builds what it runs", "");
        var outputs = new List<string>();
        foreach (var build in builds)
        {
            var r = await runner.RunAsync(build, WorktreeRoot(paths, state), BugProof.CommandTimeout, null, ct);
            if (r.TimedOut) return new("build", "failed", $"`{build}` timed out", Tail(r.Output, 20_000));
            if (r.ExitCode != 0) return new("build", "failed", $"`{build}` failed (exit {r.ExitCode})", Tail(r.Output, 20_000));
            outputs.Add(Tail(r.Output, 4000));
        }
        return new("build", "passed", $"{string.Join(", ", builds.Select(b => $"`{b}`"))} built", string.Join("\n", outputs));
    }

    /// <summary>Check 4 (D105, D350): the proof's <c>--verify</c> in the worktree; only <c>passed</c> passes. For a
    /// Playwright proof (D425) the other tests are the browser specs near the change: the proof's own spec file plus every
    /// spec opening a screen that the base graph says reaches a planned point, or any point in an edited file the plan
    /// names no point in (a reach file).</summary>
    static async Task<CheckResult> CheckTests(StangentRepo repo, FixPaths paths, JsonObject state, List<(string File, string? Id)> points, ICommandRunner runner, CancellationToken ct)
    {
        if (IsFeature(state)) return await CheckSliceTests(repo, paths, state, points, runner, ct);
        var wt = StangentRepo.Discover(WorktreeRoot(paths, state));
        List<string>? nearby = null;
        if (Target(paths, state)?.Kind == TestTarget.Playwright)
        {
            var graph = GraphStore.Load(GraphStore.PathFor(repo));
            var testFile = (string)state["testFile"]!;
            nearby = graph is null ? [] : NearbySpecs.From(graph, NearbySpecs.Starts(graph, points.Select(p => p.Id).OfType<string>(), Edited(paths, state).Where(f => f != testFile)), wt);
        }
        JsonObject proof;
        try { proof = await BugProof.VerifyAsync(wt, paths.Key, runner, ct, nearby); }
        catch (StangentException e) { return new("tests", "failed", $"--verify couldn't run: {e.Message}", e.Message); }
        var v = proof["verification"]!.AsObject();
        var result = (string)v["result"]!;
        var output = CanonicalJson.Serialize(v);
        // D343: "the other tests still pass" only when a full run said so; unknown is never a pass (fresh check, D352).
        if (result == "passed" && (bool?)v["othersChecked"] != true)
            return new("tests", "failed", nearby is null
                ? "the test passes, but the other tests in its project weren't checked (the full run timed out or gave no results)"
                : "the test passes, but no browser spec near the change ran, the proof's own file included, so the other tests weren't checked (D425)", output);
        return result == "passed" && (bool?)v["testChanged"] != true
            ? new("tests", "passed", (string)v["reason"]!, output)
            : new("tests", "failed", $"{result}: {(string)v["reason"]!}", output);
    }

    /// <summary>Check 5 (D346 step 3, D350): the graph rebuilt in the worktree; the proof's test must be among the tests
    /// that reach a planned point. A graph that can't be rebuilt, or a plan with only new files, is not checked, never passed.</summary>
    static async Task<CheckResult> CheckReach(FixPaths paths, JsonObject state, List<(string File, string? Id)> points, GraphRebuild rebuild, CancellationToken ct)
    {
        if (points.All(p => p.Id is null)) return new("test-reach", "not-checked", "the plan changes only new files: no point to reach", "");
        CodeGraph? graph;
        try { graph = await rebuild(StangentRepo.Discover(WorktreeRoot(paths, state)), ct); }
        catch (Exception e) when (e is not OperationCanceledException) { return new("test-reach", "not-checked", $"the graph couldn't be rebuilt in the worktree: {Short(e.Message)}", e.ToString()); }
        if (graph is null) return new("test-reach", "not-checked", "the graph couldn't be rebuilt in the worktree", "");
        var analyzer = new ImpactAnalyzer(graph);
        var mine = CurrentTests(state);
        var lines = new List<string>();
        foreach (var (file, id) in points.Where(p => p.Id is not null))
        {
            var starts = analyzer.Find(id!) is { } n ? [n] : analyzer.InFile(file).ToList();
            var tests = analyzer.Affected(starts).Where(a => a.Node.IsTest).Select(a => a.Node).ToList();
            var hit = tests.FirstOrDefault(t => mine.Any(m => t.File == m.File && (t.Name.Split('.')[^1] == m.Name.Split('.')[^1] || MethodName(t.Id).EndsWith("." + m.Name.Split('.')[^1], StringComparison.Ordinal))));
            var what = IsFeature(state) ? "a test of this slice" : "the proof's test";
            lines.Add($"{id}: {tests.Count} test(s){(hit is null ? "" : $", {what} among them ({hit.Id})")}");
            if (hit is not null) return new("test-reach", "passed", $"{what} reaches the planned point {analyzer.Find(id!)?.Name ?? id}", string.Join('\n', lines));
        }
        // D428: a browser spec is linked to the screens it opens, never to code points, so for a Playwright proof the test
        // reaches a planned point when it opens a screen that point reaches. Weaker than a point-level hit, and said so.
        if (Targets(paths, state).Any(t => t.Kind == TestTarget.Playwright))
            foreach (var (file, id) in points.Where(p => p.Id is not null))
            {
                var starts = analyzer.Find(id!) is { } n ? [n] : analyzer.InFile(file).ToList();
                foreach (var t in mine)
                {
                    string? text = null;
                    try { text = File.ReadAllText(Path.Combine(WorktreeRoot(paths, state), t.File)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    if (NearbySpecs.OpenedScreens(graph, starts, t.File, text) is { Count: > 0 } screens)
                    {
                        lines.Add($"{id}: {t.File} opens {string.Join(", ", screens)}, which the point reaches");
                        return new("test-reach", "passed", $"{(IsFeature(state) ? "a spec of this slice" : "the proof's spec")} opens {screens[0]}, which the planned point {analyzer.Find(id!)?.Name ?? id} reaches (screen-level: browser specs aren't linked to code points)", string.Join('\n', lines));
                    }
                }
            }
        return new("test-reach", "failed", $"{(IsFeature(state) ? "no test of this slice" : "the proof's test")} reaches none of the planned points in the rebuilt graph: the plan may name the wrong place, or the test passes for another reason", string.Join('\n', lines));
    }

    // ---- report ----

    /// <summary><c>report.md</c> and <c>agent-run.json</c> (D349): why it stopped, the plan, each check, the last failed
    /// check's output, the branch. Returns the agent-run record.</summary>
    public static JsonObject Report(StangentRepo repo, string key)
    {
        var paths = FixPaths.For(repo.Root, key);
        var state = LoadOrFail(paths);
        var calls = state["calls"]!.AsArray().OfType<JsonObject>().ToList();
        var steps = new JsonArray();
        // The proof's turns aren't kept on its record; its cost is, and counts toward the ticket's cap (D348).
        if ((double?)state["proofCostUsd"] is > 0)
            steps.Add(new JsonObject { ["name"] = IsFeature(state) ? "tests" : "proof", ["turns"] = null, ["costUsd"] = (double)state["proofCostUsd"]! });
        foreach (var c in calls)
            steps.Add(new JsonObject
            {
                ["name"] = "fixer", ["call"] = (int)c["call"]!, ["turns"] = (int)c["turns"]!, ["costUsd"] = (double)c["costUsd"]!,
                ["inputTokens"] = (long)c["inputTokens"]!, ["outputTokens"] = (long)c["outputTokens"]!, ["ended"] = (string?)c["ended"],
            });
        // D461: the second look's calls (the fixer's own), counted toward the cap like its other calls.
        foreach (var c in (state["looks"] as JsonArray ?? []).OfType<JsonObject>())
            steps.Add(new JsonObject
            {
                ["name"] = "look", ["call"] = (int)c["call"]!, ["turns"] = (int)c["turns"]!, ["costUsd"] = (double)c["costUsd"]!,
                ["inputTokens"] = (long)c["inputTokens"]!, ["outputTokens"] = (long)c["outputTokens"]!, ["ended"] = (string?)c["ended"],
            });
        // D442 (1): the standards check's reviewer calls, counted toward the cap like the fixer's.
        foreach (var c in (state["reviews"] as JsonArray ?? []).OfType<JsonObject>())
            steps.Add(new JsonObject
            {
                ["name"] = "reviewer", ["call"] = (int)c["call"]!, ["turns"] = (int)c["turns"]!, ["costUsd"] = (double)c["costUsd"]!,
                ["inputTokens"] = (long)c["inputTokens"]!, ["outputTokens"] = (long)c["outputTokens"]!, ["ended"] = (string?)c["ended"],
            });
        var run = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = paths.Key, ["branch"] = paths.Branch, ["base"] = (string?)state["base"] ?? "HEAD",
            ["baseCommit"] = (string)state["baseCommit"]!, ["worktree"] = (string?)state["worktree"], ["context"] = (string?)state["context"],
            ["ticketVersion"] = (string?)state["ticketVersion"],
            ["model"] = calls.Select(c => (string?)c["model"]).LastOrDefault(m => m is not null),
            ["effort"] = calls.Select(c => (string?)c["effort"]).LastOrDefault(m => m is not null),
            ["steps"] = steps,
            ["checks"] = new JsonArray([.. state["checks"]!.AsArray().Select(c => c!.DeepClone())]),
            ["standards"] = (state["standardsRuns"] as JsonArray)?.DeepClone() ?? new JsonArray(),
            ["looks"] = (state["lookRuns"] as JsonArray)?.DeepClone() ?? new JsonArray(),
            ["stop"] = state["stop"]!.DeepClone(),
            ["plan"] = (string?)state["plan"],
            ["outsideReach"] = (state["outsideReach"] as JsonArray)?.DeepClone() ?? new JsonArray(),
            ["sameCodeElsewhere"] = (string?)state["stop"]?["reason"] == "fixed" ? SameCodeElsewhere(paths, state) : new JsonArray(),
            ["edited"] = (state["edited"] as JsonArray)?.DeepClone() ?? new JsonArray(),
            ["commits"] = state["commits"]!.DeepClone(),
            ["costUsd"] = Math.Round(Spent(state), 6), ["capUsd"] = (double)state["capUsd"]!,
        };
        if (state["testDisputed"] is JsonObject disputed) run["testDisputed"] = disputed.DeepClone();   // only on a disputed run (D448)
        if (IsFeature(state)) FeatureRun(state, run);
        var errors = SchemaRegistry.Embedded.Validate(IsFeature(state) ? RunSchemaV2 : RunSchema, run.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_report", "The agent-run record broke its contract (a stangent bug).", ExitCodes.Failed, errors);
        File.WriteAllText(paths.AgentRun, CanonicalJson.Serialize(run));
        File.WriteAllText(paths.Report, Markdown(repo, paths, run));
        return run;
    }

    /// <summary>
    /// D359, D360: a green fix can leave the same flaw in a second place the test doesn't reach (SONB-15: one validator
    /// fixed, its twin not). Each line the fixer replaced that still appears, word for word, somewhere in the repo's tracked
    /// files (the proof's test left out). Code, no AI; a note for the developer, never a failed check.
    /// </summary>
    static JsonArray SameCodeElsewhere(FixPaths paths, JsonObject state)
    {
        var found = new JsonArray();
        if (!Directory.Exists(paths.Worktree) || (string?)state["testCommit"] is not { Length: > 0 } from) return found;
        var prefix = (string?)state["prefix"] ?? "";
        var diff = Git.Run(paths.Worktree, "diff", "-U0", "--no-color", from, "HEAD", "--", prefix.Length == 0 ? "." : prefix, $":(exclude){prefix}.stangent");
        if (!diff.Ok) return found;
        var lines = diff.Out.Split('\n');
        var added = lines.Where(l => l.StartsWith('+') && !l.StartsWith("+++")).Select(l => l[1..].Trim()).ToHashSet(StringComparer.Ordinal);
        var removed = lines.Where(l => l.StartsWith('-') && !l.StartsWith("---")).Select(l => l[1..].Trim())
            .Where(l => l.Length >= 15 && l.Any(char.IsLetter) && !added.Contains(l) && !l.StartsWith("//") && !l.StartsWith('*') && !l.StartsWith("using "))
            .Distinct(StringComparer.Ordinal).Take(20);
        var testFile = (string)state["testFile"]!;
        foreach (var line in removed)
        {
            var grep = Git.Run(paths.Worktree, "grep", "-n", "-F", "--full-name", "-I", "-e", line);
            if (!grep.Ok) continue;   // exit 1: nowhere
            var places = grep.Out.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(g => g.Split(':', 3)).Where(g => g.Length == 3).Select(g => (File: Strip(prefix, g[0]), Line: g[1]))
                .Where(g => g.File != testFile && !IsStangent(g.File)).Select(g => $"{g.File}:{g.Line}").Take(10).ToList();
            if (places.Count > 0) found.Add(new JsonObject { ["line"] = line, ["places"] = new JsonArray([.. places.Select(p => (JsonNode)p)]) });
            if (found.Count >= 10) break;
        }
        return found;
    }

    static string Markdown(StangentRepo repo, FixPaths paths, JsonObject run)
    {
        var stop = (string)run["stop"]!["reason"]!;
        var detail = (string)run["stop"]!["detail"]!;
        var sb = new StringBuilder();
        sb.Append(stop == "fixed" ? $"# {paths.Key} · fixed\n\n{detail}.\n\n" : $"# {paths.Key} · stopped: {StopWords(stop)}\n\n{detail}.\n\n");
        var edited = run["edited"]!.AsArray().Count;
        if ((string)run["baseCommit"]! is { Length: > 0 } baseCommit)
            sb.Append($"- **Branch:** `{run["branch"]}` from `{baseCommit[..7]}`{(edited > 0 || run["commits"]!.AsArray().Count > 0 ? "" : " (no edits)")}; never pushed, no pull request (D347).\n");
        if ((string?)run["worktree"] is { } wt) sb.Append($"- **Worktree:** `{wt}`\n");
        if ((string?)run["context"] is { } ctx) sb.Append($"- **Given:** {ctx switch { "bundle" => "the ticket, the code, the failing test and the ticket bundle", "files" => "the ticket, the code, the failing test and the finder's files", _ => "the ticket, the code and the failing test" }} (`--context {ctx}`)\n");
        if ((string?)run["ticketVersion"] is { } tv) sb.Append($"- **Ticket version:** `{tv}` (`stangent ticket history {paths.Key}` shows what changed since)\n");
        // D702: the failing test came from the ticket's own words, with no ruling behind it yet.
        if (BugProof.Load(new TicketPaths(repo.Root, paths.Key))?["attempts"]?.AsArray().OfType<JsonObject>().LastOrDefault(a => (string?)a["outcome"] == "reproduced") is { } proved
            && (bool?)proved["temporaryTruth"] == true)
            sb.Append($"- **No ruling yet:** the failing test was written from the ticket's own words, the temporary truth until the PM rules (D702). Ask with `stangent ticket draft {paths.Key} --kind questions`; a later ruling that disagrees shows on the PR review.\n");
        if ((string?)run["model"] is { } model) sb.Append($"- **Model:** {model}{((string?)run["effort"] is { } e ? $", {e} effort" : "")}\n");
        var proof = run["steps"]!.AsArray().OfType<JsonObject>().Where(s => (string)s["name"]! == "proof").Sum(s => (double)s["costUsd"]!);
        var reviewerCalls = run["steps"]!.AsArray().Count(s => (string)s!["name"]! == "reviewer");
        sb.Append($"- **Cost:** ${(double)run["costUsd"]!:0.00} of the ticket's ${(double)run["capUsd"]!:0.##} (the proof ${proof:0.00}); {run["steps"]!.AsArray().Count(s => (string)s!["name"]! == "fixer")} fixer call(s){(reviewerCalls > 0 ? $", {reviewerCalls} reviewer call(s) for the standards check" : "")}\n\n");

        if (PageRun.LoadJson(paths.Plan) is JsonObject plan)
        {
            sb.Append("## Plan\n\n");
            var changes = plan["changes"]!.AsArray().OfType<JsonObject>().ToList();
            if (changes.Count == 0) sb.Append(run["testDisputed"] is JsonObject ? "No edits: the fixer says the test is wrong (below).\n" : $"No edits: {(string?)plan["gaveUp"]}\n");
            foreach (var c in changes)
            {
                var why = c["why"]!;
                var reason = (string)why["kind"]! switch
                {
                    "ticket" => $"ticket \"{why["quote"]}\"",
                    "fsd" => $"FSD {why["section"]} \"{why["quote"]}\"",
                    _ => $"failing test `{why["test"]}`",
                };
                var reach = c["reach"]!.AsArray().Select(x => (string)x!).ToList();
                sb.Append($"- `{c["file"]}`{((string?)c["point"] is { } p ? $" · `{p}`" : " (new)")} · why: {reason} · reaches: {(reach.Count == 0 ? "nothing else" : string.Join(", ", reach.Take(8).Select(x => $"`{x}`")) + (reach.Count > 8 ? $" and {reach.Count - 8} more" : ""))}\n");
            }
            sb.Append('\n');
        }
        var checks = run["checks"]!.AsArray().OfType<JsonObject>().ToList();
        if (checks.Count > 0)
        {
            sb.Append("## Checks\n\n| round | check | result | what it found |\n|---|---|---|---|\n");
            foreach (var c in checks)
                sb.Append($"| {c["round"]} | {c["name"]} | {Mark((string)c["result"]!)} | {((string)c["summary"]!).Replace("|", "\\|").Replace("\n", " ")} |\n");
            sb.Append('\n');
            if (checks.LastOrDefault(c => (string)c["result"]! == "failed") is { } last && (string?)last["output"] is { } file
                && File.Exists(Path.Combine(repo.Root, file)))
                sb.Append($"## Last failed check: {last["name"]} (round {last["round"]})\n\n{Untrusted.Block($"output of {last["name"]}", Tail(File.ReadAllText(Path.Combine(repo.Root, file)).TrimEnd('\n'), 6000))}\n");
        }
        TestDisputed(sb, run);
        Standards(sb, run);
        var outside = run["outsideReach"]!.AsArray().Select(x => (string)x!).ToList();
        if (edited > 0)
        {
            sb.Append("## Edited files\n\n");
            foreach (var f in run["edited"]!.AsArray().Select(x => (string)x!))
                sb.Append($"- `{f}`{(outside.Contains(f) ? " · **outside the plan's reach**" : "")}\n");
            sb.Append('\n');
        }
        var same = (run["sameCodeElsewhere"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        if (same.Count > 0)
        {
            sb.Append("## Same code elsewhere, not changed\n\nThe fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).\n\n");
            foreach (var s in same)
                sb.Append($"- `{((string)s["line"]!).Replace("`", "'")}` · {string.Join(", ", s["places"]!.AsArray().Select(p => $"`{p}`"))}\n");
            sb.Append('\n');
        }
        // D686: what the fixer's commands could see, from the record the driver wrote beside the run.
        if (AgentEnv.ReportSection(Path.Combine(paths.Dir, AgentEnv.RecordFile)) is { } env) sb.Append('\n').Append(env).Append('\n');
        sb.Append(stop switch
        {
            "fixed" => $"Next: a person reads the diff (`git diff {((string)run["baseCommit"]!)[..Math.Min(7, ((string)run["baseCommit"]!).Length)]}..{run["branch"]}`), then pushes and opens the pull request; stangent doesn't (D18, D347).\n",
            "no-failing-test" => "Next: the ticket goes to the developer with no fix tried (D346).\n",
            "test-disputed" => "Next: a person reads the test's line against the quote and decides (D447). Test wrong: the person changes it (or proves the ticket again) and starts the fix again with `--replace`. Test right: the code is wrong, and the ticket goes to the developer. No agent changes the test.\n",
            "in-progress" => "Next: the run isn't finished; `stangent fix check` records the fixer's call.\n",
            _ => "Next: the ticket goes back to a person, with the branch as it is (D343).\n",
        });
        return sb.ToString();
    }

    /// <summary>The report's claim that the test is wrong (D447 (c)): what the fixer said, what code checked, and that
    /// only a person decides.</summary>
    static void TestDisputed(StringBuilder sb, JsonObject run)
    {
        if (run["testDisputed"] is not JsonObject d) return;
        sb.Append("## The test is disputed (D447)\n\n")
          .Append("The fixer made no fix: it says the test is wrong, not the code. That is the fixer's claim (an AI's), not a finding. ")
          .Append("Code checked only its form: no edits kept, the test is the one this run had to turn green, the line is in its file, and the quote is word for word. ")
          .Append("Whether the test is wrong is a person's call; until a person confirms it, the failing test means the code is wrong.\n\n")
          .Append($"- **Test:** `{d["test"]}`\n")
          .Append($"- **Line:** `{d["file"]}:{d["line"]}` · `{((string?)d["lineText"] ?? "").Replace("`", "'")}`\n")
          .Append($"- **Why (the fixer's words):** {d["why"]}\n")
          .Append($"- **What's right, quoted from {Source(d)}:** \"{d["quote"]}\"\n\n");
    }

    /// <summary>The report's standards section (D442 (2)): who judged, what code checked, and each review's findings.</summary>
    static void Standards(StringBuilder sb, JsonObject run)
    {
        var reviews = (run["standards"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var last = run["checks"]!.AsArray().OfType<JsonObject>().LastOrDefault(c => (string?)c["name"] == "standards");
        if (reviews.Count == 0 && last is null) return;
        sb.Append("## Standards (D442)\n\n");
        if (reviews.Count == 0)
        {
            // No reviewer ran: skipped, not checked, or failed by code alone (a rule file edited).
            sb.Append((string)last!["result"]! switch { "skipped" => "Not run", "not-checked" => "Not checked", _ => "Failed, with no review" })
              .Append($": {last["summary"]}.\n\n");
            return;
        }
        var files = reviews.SelectMany(r => r["ruleFiles"]!.AsArray().Select(f => (string)f!)).Distinct(StringComparer.Ordinal).ToList();
        sb.Append($"The change was checked against the repo's {files.Count} committed rule file(s): {string.Join(", ", files.Select(f => $"`{f}`"))}. ")
          .Append("Whether a line breaks a rule is the reviewer agent's judgment (`stangent-skill-reviewer`, an AI); code checked each finding it kept: ")
          .Append("the rule quoted word for word from a rule file, the line one the change adds and holding the quoted code. A kept finding fails the check and goes back to the fixer.\n\n");
        foreach (var r in reviews)
        {
            var findings = r["findings"]!.AsArray().OfType<JsonObject>().ToList();
            var where = (int?)r["slice"] is { } slice ? $"Slice {slice}, round {r["round"]}" : $"Round {r["round"]}";
            sb.Append((string)r["result"]! switch
            {
                "failed" => $"- **{where}:** {findings.Count} rule break(s)\n",
                "passed" => $"- **{where}:** no rule broken\n",
                _ => $"- **{where}:** not checked (the reviewer gave no answer that passed code's check)\n",
            });
            foreach (var f in findings)
                sb.Append($"  - `{f["at"]}` breaks \"{f["rule"]}\" (`{f["ruleFile"]}`): {f["why"]}\n");
            foreach (var d in r["dropped"]!.AsArray())
                sb.Append($"  - dropped by code's check: {d}\n");
        }
        sb.Append('\n');
    }

    static string StopWords(string reason) => reason switch
    {
        "no-failing-test" => "no failing test",
        "gave-up" => "the fixer found no fix it could make here",
        "cap-hit" => "cap hit",
        "check-failed" => "a check failed after the retry",
        "test-disputed" => "the fixer says the test is wrong, for a person to confirm",
        "in-progress" => "not finished",
        _ => reason,
    };

    static string Mark(string result) => result switch { "passed" => "✅ passed", "failed" => "❌ failed", "not-checked" => "⚪ not checked", _ => "➖ skipped" };
}
