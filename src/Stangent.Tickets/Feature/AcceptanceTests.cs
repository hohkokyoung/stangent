using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Feature;

/// <summary>
/// D426 (1, 2): a feature's acceptance tests, written first. <c>stangent feature tests</c> prepares the test writer's input
/// (the ticket, the FSD sections and rulings it touches through the bundle, the repo's test levels and their targets);
/// <c>stangent-test-writer</c> writes the tests; <c>check</c> checks each by code: its criterion word for word in the
/// ticket, its level one the repo has and its target that level's, no mock in an integration test, and each fails on
/// today's code on an assertion in its own file (not a compile error), the same line every run; code takes that line and
/// the failure's words from the run (D451), never the agent's copy.
/// A developer approves them (<c>feature approve</c>): from then on they're frozen, and the feature is built in slices.
/// </summary>
public static partial class AcceptanceTests
{
    public const string Schema = "acceptance-tests.v1.json";
    public const string Writer = "stangent-test-writer";
    public static readonly StepSpec Step = new("tests", Writer, "test-writer-output.v1.json", "test-writer.md");
    public const string Unit = "unit", Integration = "integration", Browser = "browser";
    public static readonly string[] Levels = [Unit, Integration, Browser];

    public static string File(TicketPaths paths) => Path.Combine(paths.Dir, "acceptance-tests.json");

    /// <summary>D474: a ticket with no acceptance criteria and fewer words than this must ask before tests are written.</summary>
    public const int ThinWords = 15;

    /// <summary>
    /// D474: the ticket's word count when it is too thin to write tests from without asking: no "Acceptance criteria" list
    /// and fewer than <see cref="ThinWords"/> words in its summary, description and comments (stangent's own posts left
    /// out). Null when it may be written from as it is.
    /// </summary>
    public static int? Thin(TicketPaths paths, JsonObject pulled)
    {
        var text = TicketText.From(FeatureAnswers.WithoutOwn(paths, pulled)).Quotable;
        if (ListedCriteria(text).Count > 0) return null;
        var words = Regex.Matches(text, @"\S+").Count;
        return words < ThinWords ? words : null;
    }
    public static JsonObject? Load(TicketPaths paths) => PageRun.LoadJson(File(paths)) as JsonObject;

    /// <summary>The approved, frozen tests; refused when they're missing or not approved yet.</summary>
    public static JsonObject LoadApproved(string root, string key)
    {
        var record = Load(new TicketPaths(root, key))
            ?? throw new StangentException("no_tests", $"{key} has no acceptance tests: run `stangent feature tests {key}` first (D426).", ExitCodes.NotFound);
        if ((string?)record["status"] == "questions")
            throw new StangentException("questions_open", $"{key} has no tests yet, only the test writer's questions: answer them with `stangent feature tests {key} --hint \"…\"` (D453).", ExitCodes.Usage);
        if ((string?)record["status"] != "approved")
            throw new StangentException("not_approved", $"{key}'s acceptance tests aren't approved yet: a developer reads them and runs `stangent feature approve {key}` (D426).", ExitCodes.Usage);
        return record;
    }

    // ---- levels ----

    /// <summary>
    /// The repo's test levels for this ticket (D426 (2)): the bug proof's targets (D76), each a unit target unless its
    /// project is an integration one, Playwright as browser; and every integration project, which the proof's ranking
    /// leaves out (it prefers the project referencing the code directly).
    /// </summary>
    public static List<(string Level, TestTarget Target)> Targets(StangentRepo repo, TicketContext ctx, JsonObject bundle)
    {
        var list = BugProof.Targets(repo, ctx, bundle).Select(t => (Level(repo, t), t)).ToList();
        foreach (var t in TestTargets.Integration(repo))
            if (!list.Any(x => x.t.Id == t.Id)) list.Add((Integration, t));
        return [.. list.OrderBy(x => Array.IndexOf(Levels, x.Item1)).ThenBy(x => x.t.Id, StringComparer.Ordinal)];
    }

    static string Level(StangentRepo repo, TestTarget t) =>
        t.Kind == TestTarget.Playwright ? Browser : TestTargets.IsIntegration(repo, t.Project) ? Integration : Unit;

    // ---- prepare ----

    public static RunStep Prepare(StangentRepo repo, TicketContext ctx, string key, string? hint)
    {
        var paths = new TicketPaths(repo.Root, key);
        var pulled = TicketPull.LoadOrFail(repo.Root, key);
        if ((bool)pulled["isBug"]!)
            throw new StangentException("is_a_bug", $"{key} is a bug: its proof is a failing test from `stangent ticket prove` (D75); acceptance tests are for features (D426).", ExitCodes.Usage);
        var bundle = TicketBundle.LoadOrFail(repo.Root, key);
        var record = Load(paths);
        if ((string?)record?["status"] == "approved" && hint is null)
            return new RunStep("current", "none", Warning: $"{key}'s acceptance tests are approved and frozen; pass --hint to write them again (approval is then needed again).");
        // D471: with no hint of the developer's own, the answers come from the ticket's comments in Jira, once all are in.
        JsonObject? fromJira = null;
        if ((string?)record?["status"] == "questions" && hint is null)
        {
            fromJira = FeatureAnswers.Read(repo, key, pulled);
            if ((string?)fromJira["state"] != "answered")
                return new RunStep("current", "none", Warning: $"{key}'s ticket was too thin to test: the test writer's questions wait for answers (`stangent feature show {key}`). In Jira: {(string)fromJira["summary"]!} Or pass them as --hint (D453, D471).");
            // G.2 (D688): the replies are commenters' words, not the developer's: fenced like the rest of the ticket.
            hint = Untrusted.Block($"ticket {key}, replies to your questions in its comments", (string)fromJira["hint"]!);
        }
        var targets = Targets(repo, ctx, bundle);
        if (targets.Count == 0)
            throw new StangentException("no_test_target", "No test project covers the code at the ticket's starting points, and tickets.app isn't set for Playwright (D76): no acceptance test can be written.", ExitCodes.Usage);
        if (targets.Any(t => t.Target.Kind == TestTarget.Playwright)) { AppSession.WriteConfig(repo); AppSession.WriteScript(repo, paths, []); }
        var asked = (string?)record?["status"] == "questions" ? record!["questions"] as JsonArray : null;
        var earlier = asked is null ? null : record!["earlier"] as JsonArray;
        // D474: with nothing of the developer's (no hint, no answers), a ticket this thin must ask, never guess. Tests already
        // written from answers in Jira have them in the ticket's comments: not asked again.
        var thin = hint is null && record?["answeredIn"] is null ? Thin(paths, pulled) : null;
        var input = Input(repo, pulled, bundle, targets, hint, asked, earlier, thin);
        var hash = CanonicalJson.Hash(input);
        if ((string?)record?["status"] == "written" && (string?)record["inputs"] == hash) return new RunStep("current", "none");
        AiPolicy.EnsureAllowed(repo.Config, "feature tests");
        return AiStep.Start(paths, Step, input, hash, new JsonObject
        {
            ["hint"] = hint,
            ["thin"] = thin,
            // D471: where the answers came from, kept with the tests they write.
            ["answeredIn"] = fromJira is null ? record?["answeredIn"]?.DeepClone() : new JsonObject
            {
                ["from"] = "jira",
                ["comments"] = new JsonArray([.. fromJira["answers"]!.AsArray().Select(a => (string)a!["comment"]!)
                    .Concat(fromJira["replies"]!.AsArray().Select(r => (string)r!["comment"]!)).Distinct(StringComparer.Ordinal).Select(c => (JsonNode)c)]),
                ["authors"] = new JsonArray([.. fromJira["answers"]!.AsArray().Select(a => (string)a!["author"]!)
                    .Concat(fromJira["replies"]!.AsArray().Select(r => (string)r!["author"]!)).Distinct(StringComparer.Ordinal).Select(c => (JsonNode)c)]),
            },
            ["targets"] = new JsonArray([.. targets.Select(t => (JsonNode)new JsonObject { ["level"] = t.Level, ["spec"] = t.Target.ToJson() })]),
            ["before"] = ExistingTests.Snapshot(repo.Root),   // D447 (a)
            // D453: the questions these answers are to, and earlier rounds, carried into a later round of questions.
            ["asked"] = asked?.DeepClone(), ["earlier"] = earlier?.DeepClone(),
            // D458 (3): the value path's places the writer was shown, each to be answered.
            ["places"] = new JsonArray([.. TicketBundle.Places(bundle).Select(p => (JsonNode)new JsonObject
            {
                ["id"] = (string)p["id"]!, ["node"] = (string)p["node"]!, ["name"] = (string)p["name"]!, ["file"] = (string?)p["file"],
                ["line"] = (int?)p["line"] ?? 0, ["how"] = (string)p["how"]!, ["leaves"] = p["leaves"]!.DeepClone(),
            })]),
        });
    }

    static string Input(StangentRepo repo, JsonObject pulled, JsonObject bundle, List<(string Level, TestTarget Target)> targets, string? hint, JsonArray? asked = null, JsonArray? earlier = null, int? thin = null)
    {
        var paths = new TicketPaths(repo.Root, (string)pulled["key"]!);
        var sb = AiStep.Header(Step);
        sb.Append($"# The feature ticket: {pulled["key"]}\n\n");
        sb.Append(TicketText.From(pulled).FencedProse);
        sb.Append("# Where the work starts, the FSD sections and the rulings (the bundle)\n\n").Append(TicketBundle.Markdown(bundle, forProof: true)).Append('\n');
        if (TestedHere.Markdown(repo, bundle, TicketText.From(FeatureAnswers.WithoutOwn(paths, pulled)).Quotable) is { } tested) sb.Append(tested);
        var report = paths.Relative(Path.Combine(AiStep.Work(paths, Step), "your-run"));
        var mtp = File_UsesMtp(repo.Root);
        sb.Append("# Test levels and targets\n\nWrite each test in one of these, in the folder given, as a file matching its patterns.\n\n");
        sb.Append("| level | target | write in | files | build | run a test |\n|---|---|---|---|---|---|\n");
        foreach (var (level, t) in targets)
        {
            var run = t.Kind == TestTarget.Playwright ? "run by stangent's check against the app it starts (not during your call)"
                : $"`{(t.Runner is "vitest" or "jest" ? $"cd {t.Dir} && " : "")}{t.TestCommand("<file>", "<test name>", report + (t.Runner == "dotnet" ? ".trx" : ".json"), !mtp)}`";
            sb.Append($"| {level} | `{t.Id}` | `{t.Dir}/` | {string.Join(", ", t.Patterns)} | {(t.BuildCommand is { } b ? $"`{b}`" : "none")} | {run} |\n");
        }
        var missing = Levels.Where(l => targets.All(t => t.Level != l)).ToList();
        if (missing.Count > 0) sb.Append($"\nThis repo has no {string.Join(" or ", missing)} level for this code: use the others, and say so in `notes`.\n");
        if (Skills.ProjectInstructions.Markdown(Skills.ProjectInstructions.Find(repo.Root), "your current folder") is { } own) sb.Append('\n').Append(own);
        var budget = repo.Config.Fix.TestBudget;
        sb.Append($"\n# Your limits\n\n- Write and edit files only in the targets' folders; never the code under test.\n- Run only the build and test commands above.\n");
        sb.Append($"- At most {budget.Turns} turns and ${budget.Usd:0.##}.\n");
        foreach (var (round, r) in (earlier ?? []).OfType<JsonObject>().Select((r, i) => (i + 1, r)))
        {
            sb.Append($"\n# Your earlier questions, round {round}, and the developer's answers (D453)\n\n");
            foreach (var q in r["questions"]!.AsArray().OfType<JsonObject>()) sb.Append($"{q["n"]}. {q["question"]} (you proposed: {q["proposed"]})\n");
            sb.Append($"\nThey answered:\n\n{r["answers"]}\n");
        }
        if (asked is { Count: > 0 })
        {
            sb.Append("\n# Your questions, which the developer answered below (D453)\n\n");
            foreach (var q in asked.OfType<JsonObject>()) sb.Append($"{q["n"]}. {q["question"]} (you proposed: {q["proposed"]})\n");
        }
        if (hint is not null) sb.Append($"\n# What the developer {(asked is { Count: > 0 } ? "answered" : "asked for")}\n\n{hint}\n");
        if (thin is { } words)
            sb.Append($"\n# This ticket is too thin to write tests from (D474)\n\nIt has no acceptance criteria and {words} word(s), under {ThinWords}. Don't write tests: "
                + "answer `questions` (at most 3, each with your proposed answer and the ticket's words it's about), and write nothing. Code refuses tests on this ticket until "
                + "the developer or PM has answered. Give `cannot` only if no test here could show it.\n");
        return sb.ToString();
    }

    static bool File_UsesMtp(string root)
    {
        var global = Path.Combine(root, "global.json");
        return System.IO.File.Exists(global) && System.IO.File.ReadAllText(global).Contains("Microsoft.Testing.Platform", StringComparison.Ordinal);
    }

    /// <summary>The limits the driver runs the test writer under (D60): read only inside the repo (a Read rule also bounds
    /// Grep and Glob, as the file finder's does), edit only in the targets' folders, run only their build and test
    /// commands, its turn and dollar caps (what's left after a first try).</summary>
    public static JsonObject DriverLimits(StangentRepo repo, string key)
    {
        var paths = new TicketPaths(repo.Root, key);
        var state = AiStep.State(paths, Step);
        var targets = state["targets"]!.AsArray().Select(t => TestTarget.FromJson(t!["spec"]!)).ToList();
        // D449: nothing outside the repo, so a benchmark's hidden key or the project's history elsewhere on the machine
        // stays out of reach.
        var tools = new List<string> { $"Read({ClaudeRules.Absolute(repo.Root)}/**)" };
        foreach (var t in targets)
        {
            tools.AddRange(t.EditRules(repo.Root));
            if (t.Kind != TestTarget.Playwright) tools.AddRange(BugProof.Commands(paths, t).Select(c => $"Bash({c}:*)"));
            if (t.Runner is "vitest" or "jest") tools.Add($"Bash(cd {t.Dir})");
        }
        var budget = repo.Config.Fix.TestBudget;
        var spent = Usage.FromJson(state["usage"]).CostUsd;
        var turns = (int?)state["turns"] ?? 0;
        return new JsonObject
        {
            ["allowedTools"] = new JsonArray([.. tools.Distinct().Select(x => (JsonNode)x)]),
            ["permissionMode"] = "dontAsk", ["maxTurns"] = Math.Max(1, budget.Turns - turns), ["env"] = AgentEnv.Limits(repo),
            ["sandbox"] = AgentSandbox.Limits(AgentSandbox.CheckoutDenies(repo.Root), targets.Select(t => t.Runner)),
            ["restore"] = TestTarget.RestoreAll(targets, repo.Root),
            ["maxBudgetUsd"] = Usage.Budget(budget.Usd - spent), ["multiTurn"] = true,
        };
    }

    // ---- check ----

    /// <summary>
    /// Code's checks on the tests (D426 (1, 2), D18), in order: the schema; each criterion word for word in the ticket and,
    /// when the ticket lists its acceptance criteria, every listed one shown by a test; each level one of the repo's and
    /// its target that level's, the file allowed by the target; no mock in an integration test file; then each test run
    /// on today's code, failing on an assertion in its file, one line every run, with a message that isn't the test's own
    /// words. That line and the message's words are recorded from the run (D451). One retry with the errors; then the
    /// step is recorded as failed.
    /// </summary>
    /// <param name="graphWithTests">D463 (2): the graph rebuilt with the new tests, for the reach check before approval;
    /// null skips it (it runs again at <c>feature slices</c>).</param>
    public static async Task<RunStep> CheckAsync(StangentRepo repo, string key, JsonNode? claudeResult, ICommandRunner runner, CancellationToken ct = default,
        Func<CancellationToken, Task<CodeGraph?>>? graphWithTests = null)
    {
        var paths = new TicketPaths(repo.Root, key);
        var state = AiStep.State(paths, Step);
        var usage = claudeResult is JsonObject r ? Usage.FromClaudeResult(r) : null;
        if (claudeResult is JsonObject cr) state["turns"] = ((int?)state["turns"] ?? 0) + (cr["rounds"] is JsonValue v && v.TryGetValue<int>(out var n) ? n : (int?)cr["num_turns"] ?? 0);
        var (output, errors) = AiStep.Read(paths, Step, state, usage);
        if (output is not null && (string)output["outcome"]! == "cannot")
        {
            AiStep.Finish(paths, Step, state, "done", "the test writer says no test can be written");
            return new RunStep("recorded", "none", Errors: [(string?)output["reason"] ?? "no reason given"]);
        }
        var targets = state["targets"]!.AsArray().Select(t => ((string)t!["level"]!, TestTarget.FromJson(t["spec"]!))).ToList();
        var pulled = TicketPull.LoadOrFail(repo.Root, key);
        if (output is not null && (string)output["outcome"]! == "questions") return Questions(repo, paths, state, output, pulled);
        var tests = output?["tests"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        // D477: tests of what must keep working, which pass today; beside the acceptance tests, never instead of them.
        var guards = output?["guards"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        if (output is not null && tests.Count == 0)
            errors.Add(guards.Count > 0 ? "outcome is tests-written, but no acceptance test is listed: guards show only what already works, so list at least one test of what the ticket adds (D477)" : "outcome is tests-written, but no test is listed");
        // D474: a ticket this thin gets questions first; its tests wait for the answers.
        if (output is not null && (int?)state["thin"] is { } thin)
            errors.Insert(0, $"this ticket has no acceptance criteria and only {thin} word(s) (under {ThinWords}, D474): don't write tests from a guess. Answer `questions` instead: at most 3, each with your proposed answer and the ticket's words it's about, and leave the test files as they were");
        // D471: stangent's own posted comments (the questions) are not the ticket's words to quote.
        if (errors.Count == 0) errors.AddRange(Static(repo, TicketText.From(FeatureAnswers.WithoutOwn(paths, pulled)).Quotable, tests, targets, guards));
        // D458 (3): every place the value may go is answered, by a test of the writer's or a line on why it doesn't matter.
        if (output is not null) errors.AddRange(PlaceAnswers(state["places"] as JsonArray, output["places"] as JsonArray, tests, guards));
        // D447 (a): its own new tests only; never an existing test or file.
        if (output is not null) errors.AddRange(ExistingTests.Problems(repo, state["before"] as JsonObject, [.. tests.Concat(guards).Select(t => TestTarget.Normalize((string)t["testFile"]!))]));

        var runs = new List<List<JsonObject>>();
        var found = new List<(JsonObject? Assertion, string? Shows)>();   // D451: from each test's runs
        var setAside = new JsonArray();   // D480 (1)
        var baseline = new JsonObject();
        if (errors.Count == 0)
        {
            var dir = Path.Combine(AiStep.Work(paths, Step), "runs");
            var runnable = tests.Concat(guards).ToList();
            runs = [.. runnable.Select(_ => new List<JsonObject>())];
            foreach (var group in runnable.Select((t, i) => (t, i)).GroupBy(x => (string)x.t["target"]!))
            {
                var target = targets.First(t => t.Item2.Id == group.Key).Item2;
                var list = group.Select(x => new BugProof.TestToRun((string)x.t["testFile"]!, (string)x.t["testName"]!, BugProof.AnyLine)).ToList();
                List<List<JsonObject>> results;
                try { results = await BugProof.RunTests(repo, Path.Combine(dir, Safe(group.Key)), target, list, runner, target.Kind == TestTarget.Playwright ? BugProof.PlaywrightRuns : 1, ct); }
                catch (StangentException e) { errors.Add($"`{group.Key}` couldn't run: {e.Message}"); continue; }
                var k = 0;
                foreach (var (t, i) in group) runs[i] = results[k++];
                if (target.Kind != TestTarget.Playwright && results.SelectMany(x => x).All(x => (string)x["result"]! != "compile-error"))
                {
                    var names = runnable.Select(t => (string)t["testName"]!).ToList();
                    var failing = await BugProof.FailingTests(repo, Path.Combine(dir, Safe(group.Key)), target, runner, ct);
                    // Unknown is never "nothing failing" (D352): without a baseline every old failure would read as new later.
                    if (failing is null) { errors.Add($"the full run of `{group.Key}` gave no results (it timed out or left no report), so what already fails there isn't known"); continue; }
                    baseline[group.Key] = new JsonArray([.. failing.Where(f => !names.Any(nm => BugProof.SameTest(f, nm))).Select(f => (JsonNode)f)]);
                }
            }
            for (var i = 0; i < tests.Count; i++)
            {
                var (problems, assertion, shows) = Failure(repo, tests[i], runs[i], i);
                errors.AddRange(problems);
                found.Add((assertion, shows));
            }
            for (var g = 0; g < guards.Count; g++) errors.AddRange(GuardPasses(guards[g], runs[tests.Count + g], g));
            // D480 (1): on the last attempt, a test whose only problem is passing today is set aside and listed, not fatal.
            if ((bool?)state["retryUsed"] == true)
                (tests, runs, found, setAside) = SetAside(tests, runs, found, errors, output!, TicketText.From(FeatureAnswers.WithoutOwn(paths, pulled)).Quotable);
            // D463 (2): a unit test named for a value-path place must reach it in the graph rebuilt with the tests, as
            // `feature slices` checks it (D458 (3)), but here, where the writer's retry can still fix it.
            if (errors.Count == 0 && graphWithTests is not null)
                errors.AddRange(await ReachProblems(state, output!, tests, graphWithTests, ct));
        }

        if (errors.Count > 0)
        {
            if (AiStep.Retry(paths, Step, state, errors) is { } retry) return retry;
            AiStep.Finish(paths, Step, state, "failed", string.Join("; ", errors.Take(3)));
            return new RunStep("failed", "none", Errors: errors);
        }

        var levels = new JsonObject();
        foreach (var l in Levels) levels[l] = new JsonArray([.. targets.Where(t => t.Item1 == l).Select(t => (JsonNode)t.Item2.Id)]);
        var record = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = paths.Key, ["commit"] = BugProof.Commit(repo.Root, null),
            ["approvedBy"] = null, ["approvedOn"] = null, ["levels"] = levels,
            ["missing"] = new JsonArray([.. Levels.Where(l => targets.All(t => t.Item1 != l)).Select(l => (JsonNode)l)]),
            ["tests"] = new JsonArray([.. tests.Select((t, i) => (JsonNode)new JsonObject
            {
                ["n"] = i + 1, ["criterion"] = (string)t["criterion"]!, ["level"] = (string)t["level"]!, ["target"] = (string)t["target"]!,
                ["targetSpec"] = targets.First(x => x.Item2.Id == (string)t["target"]!).Item2.ToJson(),
                ["testFile"] = TestTarget.Normalize((string)t["testFile"]!), ["testName"] = (string)t["testName"]!, ["assertion"] = found[i].Assertion!,
                ["shows"] = found[i].Shows!, ["why"] = (string)t["why"]!, ["oneCase"] = (string?)t["oneCase"],
                ["runs"] = new JsonArray([.. runs[i].Select(x => (JsonNode)BugProof.Stored(x))]),
                ["hash"] = BugProof.TestHash(repo.Root, TestTarget.Normalize((string)t["testFile"]!)),
            })]),
            ["baseline"] = baseline, ["usage"] = state["usage"]!.DeepClone(), ["inputs"] = (string)state["inputs"]!,
        };
        if (guards.Count > 0)
            record["guards"] = new JsonArray([.. guards.Select((t, g) => (JsonNode)new JsonObject
            {
                ["n"] = tests.Count + g + 1, ["keeps"] = ((string)t["keeps"]!).Trim(), ["level"] = (string)t["level"]!, ["target"] = (string)t["target"]!,
                ["targetSpec"] = targets.First(x => x.Item2.Id == (string)t["target"]!).Item2.ToJson(),
                ["testFile"] = TestTarget.Normalize((string)t["testFile"]!), ["testName"] = (string)t["testName"]!, ["why"] = (string)t["why"]!,
                ["runs"] = new JsonArray([.. runs[tests.Count + g].Select(x => (JsonNode)BugProof.Stored(x))]),
                ["hash"] = BugProof.TestHash(repo.Root, TestTarget.Normalize((string)t["testFile"]!)),
            })]);
        if (Answered(state["places"] as JsonArray, output!["places"] as JsonArray, tests, guards) is { Count: > 0 } answered) record["places"] = answered;
        if (state["answeredIn"] is JsonObject answeredIn) record["answeredIn"] = answeredIn.DeepClone();
        if (setAside.Count > 0) record["setAside"] = setAside;
        foreach (var t in record["tests"]!.AsArray().OfType<JsonObject>().Where(t => t["oneCase"] is null)) t.Remove("oneCase");
        Save(repo, paths, record, "written", StateActor.Code("stangent feature check"), "the tests passed code's checks");
        AiStep.Finish(paths, Step, state, "done", "tests checked");
        return new RunStep("recorded", "none");
    }

    static string Safe(string id) => Regex.Replace(id, @"[^A-Za-z0-9._-]", "_");

    /// <summary>The checks that need no run.</summary>
    internal static List<string> Static(StangentRepo repo, string ticket, List<JsonObject> tests, List<(string Level, TestTarget Target)> targets, List<JsonObject>? guards = null)
    {
        guards ??= [];
        var errors = new List<string>();
        for (var i = 0; i < tests.Count; i++)
        {
            var t = tests[i];
            var at = $"tests[{i}] `{t["testName"]}`";
            if (!Quotes.InText((string)t["criterion"]!, ticket)) errors.Add($"{at}: the criterion isn't in the ticket word for word (or is under 4 words and not a whole line)");
            Placement(repo, at, t, targets, errors);
        }
        // D477: a guard says in a line what keeps working, and sits where its target runs, as a test does.
        for (var g = 0; g < guards.Count; g++)
        {
            var t = guards[g];
            var at = $"guards[{g}] `{t["testName"]}`";
            if (((string?)t["keeps"])?.Trim() is not { Length: >= 10 } keeps || keeps.Contains('\n')) errors.Add($"{at}: `keeps` says in one line what must keep working (at least 10 characters)");
            Placement(repo, at, t, targets, errors);
        }
        var names = tests.Concat(guards).GroupBy(t => ((string)t["testFile"]!, (string)t["testName"]!)).Where(g => g.Count() > 1).Select(g => g.Key.Item2).ToList();
        foreach (var name in names) errors.Add($"the test `{name}` is listed twice: a test shows one criterion, or guards one thing (D477)");
        // D454: two tests per criterion (its example and a close variation), or the writer's reason one is enough.
        foreach (var g in tests.GroupBy(t => Norm((string)t["criterion"]!)))
            if (g.Select(t => (string)t["testName"]!).Distinct(StringComparer.Ordinal).Count() < 2 && !g.Any(t => ((string?)t["oneCase"])?.Trim().Length > 0))
            {
                var c = (string)g.First()["criterion"]!;
                errors.Add($"the criterion \"{(c.Length > 120 ? c[..117] + "…" : c)}\" has one test: add a close variation its words also cover (the same rule on a neighbouring input: with and without brackets, a season and an episode), or say in `oneCase` why one case is enough (D454)");
            }
        foreach (var c in ListedCriteria(ticket))
            if (!tests.Any(t => Same(c, (string)t["criterion"]!)))
                errors.Add($"the ticket's acceptance criterion \"{(c.Length > 120 ? c[..117] + "…" : c)}\" has no test");
        return errors;
    }

    /// <summary>A test's or a guard's level, target and file: the target is in the input at that level, runs the file, and
    /// the file exists; an integration test or guard doesn't mock (D426 (2)).</summary>
    static void Placement(StangentRepo repo, string at, JsonObject t, List<(string Level, TestTarget Target)> targets, List<string> errors)
    {
        var level = (string)t["level"]!;
        var target = targets.FirstOrDefault(x => x.Target.Id == (string)t["target"]!);
        if (target.Target is null) { errors.Add($"{at}: no target `{t["target"]}` in the input"); return; }
        if (target.Level != level)
            errors.Add($"{at}: `{target.Target.Id}` is the {target.Level} level, not {level}"
                + (level == Integration && targets.All(x => x.Level != Integration) ? "; this repo has no integration level for this code, so use unit or browser" : ""));
        var file = TestTarget.Normalize((string)t["testFile"]!);
        if (!target.Target.Allows(file)) { errors.Add($"{at}: `{file}` isn't a file `{target.Target.Id}` runs (its folder `{target.Target.Dir}/`, {string.Join(", ", target.Target.Patterns)})"); return; }
        var full = Path.Combine(repo.Root, file);
        if (!System.IO.File.Exists(full)) { errors.Add($"{at}: `{file}` doesn't exist"); return; }
        // D451: no assertion line to check: code takes it from the run, as it takes the failure's words.
        if (level == Integration && Mocks(System.IO.File.ReadAllText(full)) is { Count: > 0 } mocks)
            errors.Add($"{at}: an integration test runs against the real endpoint and storage, but `{file}` mocks or fakes: {string.Join("; ", mocks.Take(3))} (D426 (2)); test the real thing, or make it a unit test");
    }

    /// <summary>
    /// D477: a guard shows what works today and must keep working, so every run of it on today's code passes. One that
    /// fails shows something missing: that's an acceptance test, with its criterion.
    /// </summary>
    static List<string> GuardPasses(JsonObject t, List<JsonObject> runs, int g)
    {
        var at = $"guards[{g}] `{t["testName"]}`";
        if (runs.Count == 0) return [$"{at}: it didn't run"];
        if (runs.FirstOrDefault(r => (string)r["result"]! == "compile-error") is { } ce)
            return [$"{at}: it doesn't compile on today's code: {(string?)ce["message"]}. A guard runs against what exists today"];
        if (runs.FirstOrDefault(r => (string)r["result"]! is "failed-on-assertion" or "failed") is { } f)
            return [$"{at}: it fails on today's code ({(string?)f["message"]}), so it shows something missing, not something that keeps working: make it an acceptance test under `tests`, with the ticket's words it shows, or fix the guard (D477)"];
        if (runs.FirstOrDefault(r => (string)r["result"]! != "passed") is { } off)
            return [$"{at}: it didn't pass on today's code ({off["result"]}): {(string?)off["message"]}. A guard must run and pass on this machine"];
        return [];
    }

    /// <summary>
    /// D458 (3): each place of the value path the writer was shown is answered once, by the name of one of its tests (the test
    /// that shows what the ticket's change does there) or by one line on why that place doesn't matter. A place left out, an
    /// unknown place, a place answered twice, a test that isn't the writer's, or both or neither is refused.
    /// </summary>
    internal static List<string> PlaceAnswers(JsonArray? places, JsonArray? answers, List<JsonObject> tests, List<JsonObject>? guards = null)
    {
        guards ??= [];
        var errors = new List<string>();
        var list = places?.OfType<JsonObject>().ToList() ?? [];
        var ids = list.Select(p => (string)p["id"]!).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var given = answers?.OfType<JsonObject>().ToList() ?? [];
        for (var i = 0; i < given.Count; i++)
        {
            var a = given[i];
            var id = (string)a["place"]!;
            var at = $"places[{i}] ({id})";
            if (!ids.Contains(id)) { errors.Add($"{at}: there's no place {id} under \"Where the value goes\" in your input"); continue; }
            if (!seen.Add(id)) { errors.Add($"{at}: answered twice; answer each place once"); continue; }
            var test = (string?)a["test"];
            var why = ((string?)a["notNeeded"])?.Trim();
            if (test is null == why is null)
                errors.Add($"{at}: give either `test` (the test of yours that shows it) or `notNeeded` (one line on why it doesn't matter), not {(test is null ? "neither" : "both")}");
            else if (test is not null && tests.Count(t => (string)t["testName"]! == test) is var n and not 1)
            {
                // D481: a place that doesn't change may be answered by the guard that shows it keeps working.
                if (n == 0 && guards.Count(t => (string)t["testName"]! == test) == 1) continue;
                errors.Add(n > 0 ? $"{at}: `{test}` names {n} of your tests (in different files); give each its own name"
                    : $"{at}: `{test}` isn't one of the tests you list");
            }
            else if (why is not null && why.Contains('\n'))
                errors.Add($"{at}: `notNeeded` is one line");
            else if (why is not null && why.Length < 10)
                errors.Add($"{at}: `notNeeded` says in a line why the place doesn't matter (at least 10 characters)");
        }
        foreach (var p in list.Where(p => !seen.Contains((string)p["id"]!)))
            errors.Add($"the place {p["id"]} `{p["name"]}` ({p["how"]}{(p["leaves"] is JsonArray { Count: > 0 } l ? $"; leaves the app: {l[0]}" : "")}) isn't answered: name the test of yours that shows what the ticket's change does there, or say in `notNeeded`, in one line, why that place doesn't matter to this ticket (D458)");
        return errors;
    }

    /// <summary>The record's <c>places</c> (D458 (3)): each place with its answer, the test by its number.</summary>
    static JsonArray Answered(JsonArray? places, JsonArray? answers, List<JsonObject> tests, List<JsonObject>? guards = null)
    {
        guards ??= [];
        var byId = (answers?.OfType<JsonObject>() ?? []).GroupBy(a => (string)a["place"]!).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var result = new JsonArray();
        foreach (var p in places?.OfType<JsonObject>() ?? [])
        {
            var o = (JsonObject)p.DeepClone();
            if (byId.TryGetValue((string)p["id"]!, out var a))
            {
                var name = (string?)a["test"];
                if (name is not null && tests.FindIndex(t => (string)t["testName"]! == name) is var i and >= 0) o["test"] = i + 1;
                // D481: the guard showing this place keeps working, by its number (after the tests').
                else if (name is not null && guards.FindIndex(t => (string)t["testName"]! == name) is var g and >= 0) o["guard"] = tests.Count + g + 1;
                else o["notNeeded"] = ((string?)a["notNeeded"])?.Trim();
            }
            result.Add(o);
        }
        return result;
    }

    /// <summary>D463 (2): the places a unit test is named for but doesn't reach in the graph that holds the tests.</summary>
    static async Task<List<string>> ReachProblems(JsonObject state, JsonObject output, List<JsonObject> tests, Func<CancellationToken, Task<CodeGraph?>> graphWithTests, CancellationToken ct)
    {
        var places = Answered(state["places"] as JsonArray, output["places"] as JsonArray, tests);
        if (!places.OfType<JsonObject>().Any(p => (int?)p["test"] is int n && n >= 1 && (string?)tests[n - 1]["level"] == Unit)) return [];
        CodeGraph? graph = null;
        try { graph = await graphWithTests(ct); } catch (Exception e) when (e is not OperationCanceledException) { }
        var record = new JsonObject
        {
            ["tests"] = new JsonArray([.. tests.Select((t, i) => (JsonNode)new JsonObject
            {
                ["n"] = i + 1, ["level"] = (string)t["level"]!, ["testFile"] = TestTarget.Normalize((string)t["testFile"]!), ["testName"] = (string)t["testName"]!,
            })]),
            ["places"] = places,
        };
        var (_, refused) = FeatureSlices.PlaceReach(graph, record);
        return [.. refused.Select(r => $"the place {r}: the graph, rebuilt with your tests, shows that unit test never reaching it (it follows a unit test's calls into the code); test the place itself, or answer `notNeeded` with why it doesn't matter to this ticket (D458, D463)")];
    }

    /// <summary>Each place's answer in words, by place id, for the developer and the fixer (D458 (3)).</summary>
    public static Dictionary<string, string> PlaceWords(JsonObject record)
    {
        var tests = record["tests"]!.AsArray().OfType<JsonObject>().ToDictionary(t => (int)t["n"]!);
        var words = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in (record["places"] as JsonArray ?? []).OfType<JsonObject>())
            words[(string)p["id"]!] = (int?)p["test"] is { } n && tests.TryGetValue(n, out var t) ? $"test {n} `{t["testName"]}`"
                : (int?)p["guard"] is { } g && Guards(record).FirstOrDefault(x => (int)x["n"]! == g) is { } gt ? $"keeps working, shown by guard {g} `{gt["testName"]}`"
                : (string?)p["notNeeded"] is { } why ? $"not needed: {why}" : "_not answered_";
        return words;
    }

    /// <summary>Lines of an integration test file that mock or fake (D426 (2)): Moq, Sonarr's AutoMoq <c>Mocker</c>, NSubstitute,
    /// FakeItEasy, an in-memory database, a faked HTTP handler; Jest's and Vitest's module mocks, nock, msw, sinon stubs.</summary>
    public static List<string> Mocks(string text)
    {
        var found = new List<string>();
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
            if (MockLine().Match(lines[i]) is { Success: true } m)
                found.Add($"line {i + 1}: `{m.Value.Trim()}`");
        return found;
    }

    [GeneratedRegex(@"\bMock<|Mock\.Of\b|\bMocker\.|Substitute\.For\b|\bA\.Fake\b|UseInMemoryDatabase|:\s*HttpMessageHandler\b|MockHttpMessageHandler|\bjest\.mock\(|\bvi\.mock\(|\bnock\(|\bsetupServer\(|\bsinon\.stub\(")]
    private static partial Regex MockLine();

    /// <summary>The items under an "Acceptance criteria" heading or label, when the ticket has one: each must have a test.</summary>
    public static List<string> ListedCriteria(string ticket)
    {
        var lines = ticket.Replace("\r\n", "\n").Split('\n');
        var start = Array.FindIndex(lines, l => CriteriaHeading().IsMatch(l.Trim()));
        if (start < 0) return [];
        var items = new List<string>();
        for (var i = start + 1; i < lines.Length; i++)
        {
            var l = lines[i].Trim();
            if (l.Length == 0) { if (items.Count > 0 && (i + 1 >= lines.Length || !ListItem().IsMatch(lines[i + 1].Trim()))) break; continue; }
            if (ListItem().Match(l) is { Success: true } m) items.Add(l[m.Length..].Trim());
            else if (items.Count > 0) break;
        }
        return items;
    }

    [GeneratedRegex(@"^#*\s*\**\s*acceptance criteria\s*\**\s*:?\s*\**$", RegexOptions.IgnoreCase)]
    private static partial Regex CriteriaHeading();

    [GeneratedRegex(@"^([-*+]|\d+[.)]|\[[ xX]\])\s+(\[[ xX]\]\s+)?")]
    private static partial Regex ListItem();

    static string Norm(string s) => Regex.Replace(Quotes.Normalize(s).ToLowerInvariant(), @"\s+", " ").Trim();

    static bool Same(string listed, string criterion)
    {
        static string N(string s) => Regex.Replace(Quotes.Normalize(s).ToLowerInvariant(), @"[^\p{L}\p{N} ]", "").Trim();
        var (a, b) = (N(listed), N(criterion));
        return a.Length > 0 && b.Length > 0 && (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal));
    }

    /// <summary>
    /// D480 (1): the writer's last attempt. Each test whose one problem is <see cref="PassesToday"/> is taken out of the
    /// tests (its problem with it) and listed with why, unless it answers a place of the value path or would leave a
    /// criterion the ticket lists with no test, or no test at all: then its problem stays, as before. The test's code stays
    /// in its file: it passes today, so a later full run that sees it fail shows the change broke it.
    /// </summary>
    static (List<JsonObject>, List<List<JsonObject>>, List<(JsonObject?, string?)>, JsonArray) SetAside(List<JsonObject> tests, List<List<JsonObject>> runs,
        List<(JsonObject? Assertion, string? Shows)> found, List<string> errors, JsonObject output, string ticket)
    {
        var aside = new JsonArray();
        var named = (output["places"] as JsonArray ?? []).OfType<JsonObject>().Select(p => (string?)p["test"]).OfType<string>().ToHashSet(StringComparer.Ordinal);
        string Problem(int i) => $"tests[{i}] `{tests[i]["testName"]}`: {PassesToday}";
        var drop = Enumerable.Range(0, tests.Count)
            .Where(i => errors.Count(e => e.StartsWith($"tests[{i}] `", StringComparison.Ordinal)) == 1 && errors.Contains(Problem(i)) && !named.Contains((string)tests[i]["testName"]!))
            .ToHashSet();
        if (drop.Count == 0 || drop.Count == tests.Count) return (tests, runs, found, aside);
        var kept = Enumerable.Range(0, tests.Count).Where(i => !drop.Contains(i)).ToList();
        if (ListedCriteria(ticket).Any(c => tests.Where((t, i) => Same(c, (string)t["criterion"]!)).Any() && !kept.Any(i => Same(c, (string)tests[i]["criterion"]!))))
            return (tests, runs, found, aside);
        foreach (var i in drop.Order())
        {
            errors.Remove(Problem(i));
            aside.Add(new JsonObject
            {
                ["criterion"] = (string)tests[i]["criterion"]!, ["testFile"] = TestTarget.Normalize((string)tests[i]["testFile"]!), ["testName"] = (string)tests[i]["testName"]!,
                ["why"] = "it passes on today's code, so it shows nothing missing",
            });
        }
        // Errors name tests by index: renumber what's left to the kept tests' new places.
        var at = kept.Select((old, now) => (old, now)).ToDictionary(x => x.old, x => x.now);
        for (var e = 0; e < errors.Count; e++)
            errors[e] = System.Text.RegularExpressions.Regex.Replace(errors[e], @"^tests\[(\d+)\]", m => at.TryGetValue(int.Parse(m.Groups[1].Value), out var n) ? $"tests[{n}]" : m.Value);
        return ([.. kept.Select(i => tests[i])], [.. kept.Select(i => runs[i]).Concat(runs.Skip(tests.Count))], [.. kept.Select(i => found[i])], aside);
    }

    /// <summary>A test that passes on today's code: drop it, or it's a guard (D477); on the last attempt it's set aside (D480).</summary>
    const string PassesToday = "it passes on today's code, so it doesn't show anything missing: drop it, or, if it shows something that must keep working, list it under `guards` instead (D477)";

    /// <summary>
    /// A test on today's code must fail on an assertion in its own file, on the same line every run (D426 (1)). Code then
    /// takes that line and the words of the failure from the runs (D451: the agent no longer copies them), and checks the
    /// words as D95 does: not words written in the test itself, which say nothing about what the code did.
    /// </summary>
    static (List<string> Errors, JsonObject? Assertion, string? Shows) Failure(StangentRepo repo, JsonObject t, List<JsonObject> runs, int i)
    {
        var at = $"tests[{i}] `{t["testName"]}`";
        (List<string>, JsonObject?, string?) No(string why) => ([$"{at}: {why}"], null, null);
        if (runs.Count == 0) return No("it didn't run");
        if (runs.Any(r => (string)r["result"]! == "compile-error"))
            return No($"it doesn't compile on today's code: {(string?)runs[0]["message"]}. Write it against what exists today (an endpoint by its URL, a screen by its address, an existing class), so it fails on the missing behaviour (D426 (1))");
        if (runs.Any(r => (string)r["result"]! == "passed")) return No(PassesToday);
        var testFile = TestTarget.Normalize((string)t["testFile"]!);
        var off = runs.FirstOrDefault(r => (string)r["result"]! != "failed-on-assertion");
        if (off is not null) return No($"it didn't fail on an assertion in `{testFile}` ({off["result"]}): {(string?)off["message"]}");
        var lines = runs.Select(r => (int)r["line"]!).Distinct().ToList();
        if (lines.Count > 1) return No($"it failed on a different assertion from run to run (lines {string.Join(", ", lines)} of `{testFile}`), so what it shows isn't settled");
        var file = Path.Combine(repo.Root, testFile);
        var source = System.IO.File.Exists(file) ? System.IO.File.ReadAllLines(file) : [];
        if (lines[0] > source.Length) return No($"it failed at line {lines[0]}, past the end of `{testFile}`");
        var words = BugProof.FailureWords(runs);
        if (words is null) return No($"its failure message is empty or differs from run to run: {(string?)runs[0]["message"]}");
        if (BugProof.ShowsProblem(words, runs, string.Join("\n", source)) is not null)
            return No($"its failure message, \"{words}\", is words written in the test itself (an `Assert.Fail`, or its own message), so it shows nothing about what the code did today: assert on what the code returns or does");
        return ([], new JsonObject { ["line"] = lines[0], ["text"] = source[lines[0] - 1].Trim() }, words);
    }

    /// <summary>
    /// D453: the ticket is too thin to say what should happen, so the writer asks instead of guessing. Code checks the
    /// form: each question's quote word for word in the ticket, and no tracked file changed (a question writes no test).
    /// Passing, the record holds the questions with no tests, status <c>questions</c>, until the developer's answers come
    /// back as a hint.
    /// </summary>
    static RunStep Questions(StangentRepo repo, TicketPaths paths, JsonObject state, JsonObject output, JsonObject pulled)
    {
        var asked = output["questions"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var errors = new List<string>();
        if (asked.Count == 0) errors.Add("outcome is questions, but no question is listed");
        if (output["tests"] is JsonArray { Count: > 0 } || output["guards"] is JsonArray { Count: > 0 }) errors.Add("outcome is questions, but tests are listed too: ask and write nothing, or write the tests");
        var quotable = TicketText.From(FeatureAnswers.WithoutOwn(paths, pulled)).Quotable;
        for (var i = 0; i < asked.Count; i++)
            if (!Quotes.InText((string)asked[i]["quote"]!, quotable))
                errors.Add($"questions[{i}]: its quote \"{asked[i]["quote"]}\" isn't in the ticket word for word (or is under 4 words and not a whole line)");
        errors.AddRange(ExistingTests.Problems(repo, state["before"] as JsonObject, []).Select(e => e + " (a question writes no test: leave the files as they were)"));
        if (errors.Count > 0)
        {
            if (AiStep.Retry(paths, Step, state, errors) is { } retry) return retry;
            AiStep.Finish(paths, Step, state, "failed", string.Join("; ", errors.Take(3)));
            return new RunStep("failed", "none", Errors: errors);
        }
        var record = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = paths.Key, ["commit"] = BugProof.Commit(repo.Root, null),
            ["approvedBy"] = null, ["approvedOn"] = null, ["tests"] = new JsonArray(), ["baseline"] = new JsonObject(),
            ["questions"] = new JsonArray([.. asked.Select((q, i) => (JsonNode)new JsonObject
            {
                ["n"] = i + 1, ["question"] = (string)q["question"]!, ["proposed"] = (string)q["proposed"]!, ["quote"] = (string)q["quote"]!,
            })]),
            ["usage"] = state["usage"]!.DeepClone(), ["inputs"] = (string)state["inputs"]!,
        };
        // Answered questions asked again: the earlier rounds stay with the record, so the next answers don't lose them.
        var earlier = state["earlier"]?.AsArray().DeepClone().AsArray() ?? [];
        if (state["asked"] is JsonArray { Count: > 0 } before && (string?)state["hint"] is { Length: > 0 } answers)
            earlier.Add(new JsonObject { ["questions"] = before.DeepClone(), ["answers"] = answers });
        if (earlier.Count > 0) record["earlier"] = earlier;
        Save(repo, paths, record, "questions", StateActor.Code("stangent feature check"), "the ticket is too thin to test: the writer asks the developer");
        // D471: the questions as a comment for the ticket, written by code; a person posts it (D74).
        var draft = FeatureAnswers.WriteDraft(repo, paths, record["questions"]!.AsArray());
        AiStep.Finish(paths, Step, state, "done", "questions for the developer");
        return new RunStep("recorded", "none", Warning: $"the test writer asks {asked.Count} question(s) before writing tests: post them to the ticket "
            + $"(`stangent ticket post {paths.Key} {FeatureAnswers.Kind}`, the draft in {paths.Relative(TicketDrafts.JsonPath(paths, FeatureAnswers.Kind, (string)draft["tone"]!))[..^5]}.md) and pull once they're answered, "
            + $"or answer them yourself with `feature tests {paths.Key} --hint \"<answers>\"` (D453, D471)");
    }

    /// <summary>The record's <c>status</c> moves through the state module (D114) to <paramref name="to"/>, then it's written.</summary>
    static void Save(StangentRepo repo, TicketPaths paths, JsonObject record, string to, StateActor who, string reason)
    {
        StateChanges.Apply(repo.Root, record, StateKinds.AcceptanceTests, paths.Key, to, who, reason, Load(paths) ?? new JsonObject());
        var errors = SchemaRegistry.Embedded.Validate(Schema, record.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_tests", "The acceptance tests record broke its contract (a stangent bug).", ExitCodes.Failed, errors);
        Quotes.WriteAtomic(File(paths), CanonicalJson.Serialize(record));
    }

    // ---- approve ----

    /// <summary>
    /// A developer approves the tests (D426 (1), D18: code can't tell whether they capture what was wanted). Each test file
    /// must read as it did when checked: an edit since needs the check again. From here the tests are frozen.
    /// </summary>
    public static JsonObject Approve(StangentRepo repo, string key, string who, TimeProvider? clock = null)
    {
        var paths = new TicketPaths(repo.Root, key);
        var record = Load(paths) ?? throw new StangentException("no_tests", $"{key} has no acceptance tests: run `stangent feature tests {key}` first.", ExitCodes.NotFound);
        if ((string)record["status"]! == "approved") return record;
        if ((string)record["status"]! == "questions")
            throw new StangentException("questions_open", $"{key} has no tests yet, only the test writer's questions: answer them with `stangent feature tests {key} --hint \"…\"` first (D453).", ExitCodes.Usage);
        var edited = record["tests"]!.AsArray().OfType<JsonObject>().Concat(Guards(record))
            .Where(t => !System.IO.File.Exists(Path.Combine(repo.Root, (string)t["testFile"]!)) || BugProof.TestHash(repo.Root, (string)t["testFile"]!) != (string)t["hash"]!)
            .Select(t => (string)t["testFile"]!).Distinct().ToList();
        if (edited.Count > 0)
            throw new StangentException("tests_changed", $"Changed since code checked them: {string.Join(", ", edited)}. Run `stangent feature tests {key} --hint \"…\"` again, or put them back.", ExitCodes.Usage, edited);
        record["approvedBy"] = who;
        record["approvedOn"] = (clock ?? TimeProvider.System).GetUtcNow().ToString("yyyy-MM-dd");
        Save(repo, paths, record, "approved", StateActor.Person(who), "a developer approved the acceptance tests");
        return record;
    }

    /// <summary>D477: the record's guards, none when it has none.</summary>
    public static IEnumerable<JsonObject> Guards(JsonObject record) => (record["guards"] as JsonArray ?? []).OfType<JsonObject>();

    /// <summary>A plain-words list of the tests, for the developer reading them before approval (the plugin's walk).</summary>
    public static string Markdown(JsonObject record)
    {
        var sb = new StringBuilder($"# Acceptance tests for {record["key"]} ({record["status"]})\n\n");
        if (record["questions"] is JsonArray { Count: > 0 } questions)
        {
            sb.Append($"The ticket is too thin to test, so the test writer asks before writing any (D453). Post them to the ticket (`stangent ticket post {record["key"]} {FeatureAnswers.Kind}`) for the developer or PM to answer there, then pull (D471); or answer each here, or say \"yes to all\" to take its proposed answers.\n\n");
            foreach (var q in questions.OfType<JsonObject>())
                sb.Append($"{q["n"]}. {q["question"]}\n   - **Proposed:** {q["proposed"]}\n   - **About:** \"{q["quote"]}\"\n");
            return sb.ToString();
        }
        if (record["answeredIn"] is JsonObject jira)
            sb.Append($"Written from the answers in the ticket's Jira comments {string.Join(", ", jira["comments"]!.AsArray().Select(c => (string)c!))}, by {string.Join(", ", jira["authors"]!.AsArray().Select(c => (string)c!))} (D471).\n\n");
        if (record["missing"] is JsonArray { Count: > 0 } missing) sb.Append($"No {string.Join(" or ", missing.Select(m => (string)m!))} level here for this code.\n\n");
        if (record["places"] is JsonArray { Count: > 0 } places)
        {
            // D458 (3): where the value the ticket starts from may go, and how the tests answer each place.
            sb.Append("## Where the value goes (D458)\n\nThe places the graph says the value may reach (🟡: it records calls, not which argument carries what), each answered by the test writer. Check that the places this feature must change have a test.\n\n");
            var words = PlaceWords(record);
            foreach (var p in places.OfType<JsonObject>())
                sb.Append($"- **{p["id"]}** `{p["name"]}`{(p["file"] is null ? "" : $" (`{p["file"]}:{p["line"]}`)")}: {p["how"]}"
                    + $"{(p["leaves"] is JsonArray { Count: > 0 } l ? $"; leaves the app here: {string.Join("; ", l.Select(x => (string)x!))}" : "")}. **Answer:** {words[(string)p["id"]!]}\n");
            sb.Append('\n');
        }
        foreach (var t in record["tests"]!.AsArray().OfType<JsonObject>())
        {
            sb.Append($"## {t["n"]}. {t["level"]}: `{t["testName"]}`\n\n");
            sb.Append($"- **Shows:** \"{t["criterion"]}\"\n- **Where:** `{t["testFile"]}` line {t["assertion"]!["line"]}: `{t["assertion"]!["text"]}`\n");
            sb.Append($"- **Why this level:** {t["why"]}\n- **Fails today with:** \"{t["shows"]}\"\n");
            if ((string?)t["oneCase"] is { Length: > 0 } one) sb.Append($"- **The only test of this criterion, because:** {one}\n");
            sb.Append('\n');
        }
        if (record["setAside"] is JsonArray { Count: > 0 } aside)
        {
            sb.Append("## Set aside (D480)\n\nThe test writer listed these too, but they pass on today's code, so they show nothing missing. Their code is still in the file. If one shows what the ticket asks, ask for it to be written again so it fails today.\n\n");
            foreach (var t in aside.OfType<JsonObject>()) sb.Append($"- `{t["testName"]}` in `{t["testFile"]}`, for \"{t["criterion"]}\": {t["why"]}\n");
            sb.Append('\n');
        }
        if (Guards(record).Any())
        {
            sb.Append("## Guards: what must keep working (D477)\n\nThese pass on today's code and must keep passing while the feature is built; they show nothing new.\n\n");
            foreach (var t in Guards(record))
                sb.Append($"### {t["n"]}. guard, {t["level"]}: `{t["testName"]}`\n\n- **Keeps:** {t["keeps"]}\n- **Where:** `{t["testFile"]}`\n- **Why this level:** {t["why"]}\n- **Today:** passes\n\n");
        }
        return sb.ToString();
    }
}
