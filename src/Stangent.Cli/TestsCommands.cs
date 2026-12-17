using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Spec.Tests;
using Stangent.Tickets.Fix;
using Stangent.Tickets.Proof;

/// <summary><c>stangent tests …</c>: Phase 5, the app as a whole and its tests (D485–D495, phases/5-testing.md).</summary>
static class TestsCommands
{
    public static void Add(RootCommand root)
    {
        var tests = new Command("tests", "Phase 5: which tests run each part of the app (D485–D495).");
        root.Subcommands.Add(tests);

        var jobsOption = new Option<int>("--jobs") { Description = "Test classes run at once (default: half the processors).", DefaultValueFactory = _ => Math.Max(1, Environment.ProcessorCount / 2) };
        var maxOption = new Option<int?>("--max-classes") { Description = "Run only the first N test classes (a quick look; the file then covers only those)." };
        var onlyOption = new Option<string?>("--only") { Description = "Run only test classes whose name contains this text." };
        var coverage = new Command("coverage", "Run every C# test class once, alone, with line coverage, and write .stangent/coverage.json, which `flows build` reads for each scenario's testedBy (D495). Free, no AI; slow on a big suite.") { jobsOption, maxOption, onlyOption };
        coverage.SetAction(pr => Cli.Run(pr, "tests coverage", ctx =>
            CoverageRun.Run(ctx.Repo, Cli.LoadGraph(ctx), new CoverageRun.Options(pr.GetValue(jobsOption), pr.GetValue(maxOption), pr.GetValue(onlyOption)),
                line => Console.Error.WriteLine("stangent: " + line))));
        tests.Subcommands.Add(coverage);

        var checkJobs = new Option<int>("--jobs") { Description = "Scratch worktrees run at once (default 2: each builds the app).", DefaultValueFactory = _ => 2 };
        var checkOnly = new Option<string?>("--only") { Description = "Only exits whose file or flow id contains this text." };
        var checkMax = new Option<int?>("--max") { Description = "Only the first N exits." };
        var checkKind = new Option<string?>("--kind") { Description = "Only one kind of target: change (a main path's change steps, D522), rethrow (bare rethrows), or an exit kind such as throw or return." };
        var check = new Command("check", "For each exit a test class runs (layer 1), and each change step of a main path (D522), switch it off in a scratch worktree and run the class: it checks the path when it then fails (D492, D497). Writes specs/tests/checked.json; free, no AI; one build per exit.") { checkJobs, checkOnly, checkMax, checkKind };
        check.SetAction(pr => Cli.Run(pr, "tests check", ctx =>
            SwitchOff.Run(ctx.Repo, Cli.LoadGraph(ctx), new SwitchOff.Options(pr.GetValue(checkJobs), pr.GetValue(checkOnly), pr.GetValue(checkMax), pr.GetValue(checkKind)),
                line => Console.Error.WriteLine("stangent: " + line))));
        tests.Subcommands.Add(check);

        var pickBase = new Option<string>("--base") { Description = "The commit the change starts from; the graph and .stangent/coverage.json should describe it.", Required = true };
        var pickHead = new Option<string?>("--head") { Description = "The commit the change ends at (default: the working tree, untracked files included)." };
        var pick = new Command("pick", "The tests one change needs (D486, D519): level 1 the test classes coverage saw run a changed point, level 2 those that ran its callers and what the graph's impact walk reaches, level 3 the full suite when a rule fires (build or package, migration or schema, startup or configuration, access check, hub); a blind spot raises the level only where coverage can't speak. Contract test-pick v1. Free, no AI.") { pickBase, pickHead };
        pick.SetAction(pr => Cli.Run(pr, "tests pick", ctx =>
            Stangent.Graph.TestPick.Run(ctx.Repo.Root, Cli.LoadGraph(ctx), Stangent.Graph.TestCoverage.Load(ctx.Repo.Root), pr.GetValue(pickBase)!, pr.GetValue(pickHead))));
        tests.Subcommands.Add(pick);

        var mapOf = new Option<string?>("--of") { Description = "Also list the behaviours and edge cases, with their numbers, of one feature: an FSD section's id (S-0025), a feature's name (Email), or a part of the app by its number (3)." };
        var map = new Command("map", "Check the PM's answers still name what the app has, and give the map id and the numbers `tests answer` takes: every feature and part of the app, and with --of one's behaviours and edge cases (D506, D791). The dashboard's Tests tab shows the same. Takes away the test pages earlier versions wrote. Free, no AI.") { mapOf };
        map.SetAction(pr => Cli.Run(pr, "tests map", ctx => TestPages.Map(ctx.Repo.Root, pr.GetValue(mapOf))));
        tests.Subcommands.Add(map);

        var answerNumber = new Argument<string>("number") { Description = "A feature as `tests map` lists it (S-0025, or \"feature:Email\", D768), an area's number (3), a flow's (3.7), or an edge case (\"3.7 E6\", or \"3 E6\" for the area, or the AI's own \"3.7 X1\")." };
        var answerCall = new Argument<string>("call") { Description = "critical, important, not-needed or clear. For an edge case, critical or important: a real problem the app doesn't handle; not-needed: fine as it is (D774)." };
        var answerMap = new Option<string?>("--map") { Description = "The map id the numbers are from (`tests map`): an answer by an old number is refused." };
        var answerNote = new Option<string?>("--note") { Description = "For an edge case: what should happen instead, in the PM's words (\"should be once\")." };
        var answer = new Command("answer", "Record the PM's call on a feature, an area or one flow or an edge case (3.7 E6, or 3 E6 for the area, or the AI's own 3.7 X1): critical, important, not-needed or clear, in specs/tests/answers.yaml (D487, D506, D508, D634, D774), so nobody edits it; nothing is committed.") { answerNumber, answerCall, answerMap, answerNote };
        answer.SetAction(pr => Cli.Run(pr, "tests answer", ctx => TestPages.Answer(ctx.Repo.Root, pr.GetValue(answerNumber)!, pr.GetValue(answerCall)!, pr.GetValue(answerMap), pr.GetValue(answerNote))));
        tests.Subcommands.Add(answer);

        var wordsMap = new Option<string?>("--map") { Description = "The map id the numbers are from (`tests map`)." };
        var wordsArea = new Option<int[]>("--area") { Description = "An area by its number in `tests map`, besides those ranked critical or important (repeatable).", AllowMultipleArgumentsPerToken = false };
        var wordsSection = new Option<string[]>("--section") { Description = "Only this FSD section's behaviours, by its id in `tests map` (S-0025; \"<fsd> S-0025\" when two FSDs have it), whatever is ranked (D759; repeatable, not with --area).", AllowMultipleArgumentsPerToken = false };
        var wordsCost = new Option<string?>("--max-cost") { Description = "The cost cap in dollars for the AI step, or `none` for its own default (rule 9). Without it, nothing is paid: the behaviours waiting are counted." };
        var words = new Command("words", "Business words and edge cases for the dashboard's Tests tab (D507, D508): code picks each behaviour's start, changes and handled cases and the edge-case kinds the code leaves open; with --max-cost, `stangent-case-writer` words them and proposes at most one case per open kind, checked by `tests words-check`. Areas ranked critical or important, plus those named.") { wordsMap, wordsArea, wordsSection, wordsCost };
        words.SetAction(pr => Cli.Run(pr, "tests words", ctx =>
        {
            var (result, step) = TestWords.Run(ctx.Repo, pr.GetValue(wordsMap), pr.GetValue(wordsArea) ?? [], pr.GetValue(wordsCost), pr.GetValue(wordsSection) ?? []);
            if (step is null) return result;
            var json = SpecCommands.Finish(step, "tests words").AsObject();
            json["next"]!["limits"] = TestWords.DriverLimits(ctx.Repo);
            foreach (var (k, v) in result.ToList()) if (k != "next") json[k] = v?.DeepClone();
            return json;
        }));
        tests.Subcommands.Add(words);

        var usageOption = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the writer's call just run." };
        var wordsCheck = new Command("words-check", "Check `tests words`'s answer by code (D508): a line per picked item, one plain sentence with no code name its item lacks; a case only for an open kind, citing its fact, one per kind. Passing words go into specs/tests/words.json and the pages are rewritten; one retry, then a failing line keeps the code's label and a failing case is dropped.") { usageOption };
        wordsCheck.SetAction(pr => Cli.Run(pr, "tests words-check", ctx =>
        {
            var (result, step) = TestWords.Check(ctx.Repo, SpecCommands.ReadUsage(ctx, pr.GetValue(usageOption)));
            if (step.Status == "retry")
            {
                var retry = step.ToJson("tests words");
                retry["next"]!["limits"] = TestWords.DriverLimits(ctx.Repo);
                foreach (var (k, v) in result.ToList()) if (k != "next") retry[k] = v?.DeepClone();
                throw new CheckFailed("check_failed", "tests words: some words or cases failed the code check; the writer gets one retry with the errors.", retry);
            }
            var json = step.ToJson("tests words");
            foreach (var (k, v) in result.ToList()) if (k != "next") json[k] = v?.DeepClone();
            json["after"] = result["next"]?.DeepClone();
            return json;
        }));
        tests.Subcommands.Add(wordsCheck);

        var readMap = new Option<string?>("--map") { Description = "The map id the numbers are from (`tests map`)." };
        var readArea = new Option<int[]>("--area") { Description = "An area by its number in `tests map`, besides those ranked critical or important (repeatable).", AllowMultipleArgumentsPerToken = false };
        var readSection = new Option<string[]>("--section") { Description = "Only this FSD section's behaviours, by its id in `tests map` (S-0025; \"<fsd> S-0025\" when two FSDs have it), whatever is ranked (D759; repeatable, not with --area).", AllowMultipleArgumentsPerToken = false };
        var readCost = new Option<string?>("--max-cost") { Description = "The cost cap in dollars for the AI step, or `none` for its own default (rule 9). Without it, nothing is paid: the pairs waiting are counted per area." };
        var read = new Command("read", "Phase 5 layer 6b (D522, D523): for the partly tested paths code can't switch off (an exit or change step `cant-switch-off` or `doesnt-compile`, a read-only flow's main path), pick up to 5 test classes each that coverage saw run it; with --max-cost, `stangent-check-reader` reads whether each checks the path, one call per area, checked by `tests read-check`. Areas ranked critical or important, plus those named.") { readMap, readArea, readSection, readCost };
        read.SetAction(pr => Cli.Run(pr, "tests read", ctx =>
        {
            var (result, step) = TestRead.Run(ctx.Repo, Cli.LoadGraph(ctx), pr.GetValue(readMap), pr.GetValue(readArea) ?? [], pr.GetValue(readCost), pr.GetValue(readSection) ?? []);
            if (step is null) return result;
            var json = SpecCommands.Finish(step, "tests read").AsObject();
            json["next"]!["limits"] = TestRead.DriverLimits(ctx.Repo);
            foreach (var (k, v) in result.ToList()) if (k != "next") json[k] = v?.DeepClone();
            return json;
        }));
        tests.Subcommands.Add(read);

        var readUsage = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the reader's call just run." };
        var readCheck = new Command("read-check", "Check `tests read`'s answer for the current area by code (D523 (3)): a `checks` is kept only when its quoted line is inside a test method of that class, is an assert, and coverage shows the class running the path; a `doesnt` needs one reason. Kept verdicts (read-checks, read-doesnt) go into specs/tests/checked.json; one retry per area, then the next area.") { readUsage };
        readCheck.SetAction(pr => Cli.Run(pr, "tests read-check", ctx =>
        {
            var (result, step) = TestRead.Check(ctx.Repo, Cli.LoadGraph(ctx), SpecCommands.ReadUsage(ctx, pr.GetValue(readUsage)));
            if (step.Status == "retry")
            {
                var retry = step.ToJson("tests read");
                retry["next"]!["limits"] = TestRead.DriverLimits(ctx.Repo);
                foreach (var (k, v) in result.ToList()) if (k != "next") retry[k] = v?.DeepClone();
                throw new CheckFailed("check_failed", "tests read: some answers failed the code check; the reader gets one retry for this area with the errors.", retry);
            }
            var json = step.ToJson("tests read");
            if (step.Action == "read") json["next"]!["limits"] = TestRead.DriverLimits(ctx.Repo);
            foreach (var (k, v) in result.ToList()) if (k != "next") json[k] = v?.DeepClone();
            json["after"] = result["next"]?.DeepClone();
            return json;
        }));
        tests.Subcommands.Add(readCheck);

        var fillMap = new Option<string?>("--map") { Description = "The map id the numbers are from (`tests map`)." };
        var fillArea = new Option<int[]>("--area") { Description = "An area by its number in `tests map`, besides those ranked critical or important (repeatable).", AllowMultipleArgumentsPerToken = false };
        var fillSection = new Option<string[]>("--section") { Description = "Only this FSD section's behaviours, by its id in `tests map` (S-0025; \"<fsd> S-0025\" when two FSDs have it), whatever is ranked (D759; repeatable, not with --area).", AllowMultipleArgumentsPerToken = false };
        var fillMax = new Option<int?>("--max") { Description = $"Paths per area this run at most (default {TestFill.DefaultMax}), most important first." };
        var fillCost = new Option<string?>("--max-cost") { Description = "The cost cap in dollars for the AI step, or `none` for its own default (rule 9). Without it, nothing is paid: the paths are listed per area." };
        var fillReplace = new Option<bool>("--replace") { Description = "Start again the area or section named (or the only one with a run): removes its earlier fill branch and worktree." };
        var fill = new Command("fill", "Phase 5 layer 7 (D525): gap tests for the ❌ and 🟡 paths code can switch off, most important first (🔒, main paths, own exits, shared last; --max per area). With --max-cost, each area, or each FSD section whose rank or name picked it (D759), gets its own branch stangent/tests-<area or section> in a worktree (`fix start`'s, a clean checkout needed) and `stangent-test-writer` writes one test per path there, checked by `tests fill-check`; nothing is pushed. Paths code can't switch off are listed: no test written.") { fillMap, fillArea, fillSection, fillMax, fillCost, fillReplace };
        fill.SetAction(pr => Cli.Run(pr, "tests fill", ctx =>
        {
            var (result, step) = TestFill.Run(ctx.Repo, Cli.LoadGraph(ctx), pr.GetValue(fillMap), pr.GetValue(fillArea) ?? [], pr.GetValue(fillMax), pr.GetValue(fillCost), pr.GetValue(fillReplace), pr.GetValue(fillSection) ?? []);
            if (step is null) return result;
            var json = SpecCommands.Finish(step, "tests fill").AsObject();
            if (step.Action == "write") json["next"]!["limits"] = TestFill.DriverLimits(ctx.Repo);
            foreach (var (k, v) in result.ToList()) if (k != "next") json[k] = v?.DeepClone();
            return json;
        }));
        tests.Subcommands.Add(fill);

        var fillUsage = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the writer's call just run." };
        var fillCheck = new Command("fill-check", "Check the current area's gap tests by code in its worktree (D525 (4)): one listed path each, a file a test target runs, no existing test or file changed (D447), no mock in an integration file, passes three runs today, fails with its path switched off. One retry per area; then a failing test is dropped with its file, the kept ones committed on the area's branch with their `checks` verdicts in checked.json, and the next area follows.") { fillUsage };
        fillCheck.SetAction(pr => Cli.Run(pr, "tests fill-check", ctx =>
        {
            var (result, step) = TicketCommands.Async(() => TestFill.CheckAsync(ctx.Repo, SpecCommands.ReadUsage(ctx, pr.GetValue(fillUsage)), new ShellFillRunner(new ShellRunner())));
            if (step.Status == "retry")
            {
                var retry = step.ToJson("tests fill");
                retry["next"]!["limits"] = TestFill.DriverLimits(ctx.Repo);
                foreach (var (k, v) in result.ToList()) if (k != "next") retry[k] = v?.DeepClone();
                throw new CheckFailed("check_failed", "tests fill: some tests failed the code check; the writer gets one retry for this area with the errors.", retry);
            }
            var json = step.ToJson("tests fill");
            if (step.Action == "write") json["next"]!["limits"] = TestFill.DriverLimits(ctx.Repo);
            foreach (var (k, v) in result.ToList()) if (k != "next") json[k] = v?.DeepClone();
            json["after"] = result["next"]?.DeepClone();
            return json;
        }));
        tests.Subcommands.Add(fillCheck);
    }
}
