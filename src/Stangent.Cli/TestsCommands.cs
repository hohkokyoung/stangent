using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Spec.Tests;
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
        var check = new Command("check", "For each exit a test class runs (layer 1), switch the exit's condition off in a scratch worktree and run the class: it checks the exit when it then fails (D492, D497). Writes specs/tests/checked.json; free, no AI; one build per exit.") { checkJobs, checkOnly, checkMax };
        check.SetAction(pr => Cli.Run(pr, "tests check", ctx =>
            SwitchOff.Run(ctx.Repo, Cli.LoadGraph(ctx), new SwitchOff.Options(pr.GetValue(checkJobs), pr.GetValue(checkOnly), pr.GetValue(checkMax)),
                line => Console.Error.WriteLine("stangent: " + line))));
        tests.Subcommands.Add(check);

        var pickBase = new Option<string>("--base") { Description = "The commit the change starts from; the graph and .stangent/coverage.json should describe it.", Required = true };
        var pickHead = new Option<string?>("--head") { Description = "The commit the change ends at (default: the working tree, untracked files included)." };
        var pick = new Command("pick", "The tests one change needs (D486, D519): level 1 the test classes coverage saw run a changed point, level 2 those that ran its callers and what the graph's impact walk reaches, level 3 the full suite when a rule fires (build or package, migration or schema, startup or configuration, access check, hub); a blind spot raises the level only where coverage can't speak. Contract test-pick v1. Free, no AI.") { pickBase, pickHead };
        pick.SetAction(pr => Cli.Run(pr, "tests pick", ctx =>
            Stangent.Graph.TestPick.Run(ctx.Repo.Root, Cli.LoadGraph(ctx), Stangent.Graph.TestCoverage.Load(ctx.Repo.Root), pr.GetValue(pickBase)!, pr.GetValue(pickHead))));
        tests.Subcommands.Add(pick);

        var map = new Command("map","Write the PM's test pages, specs/tests/index.md and one page per area, from the committed flow files, checked.json, the truth maps and answers.yaml (D487, D488, D506): each path ✅ checks, 🟡 runs, ❌ none or ⚪ not measured, the security list on top. Free, no AI.");
        map.SetAction(pr => Cli.Run(pr, "tests map", ctx => TestPages.Write(ctx.Repo.Root)));
        tests.Subcommands.Add(map);

        var answerNumber = new Argument<string>("number") { Description = "An area's number on the index (3), a flow's on its area page (3.7), or an edge case (\"3.7 E6\", or \"3 E6\" for the area)." };
        var answerCall = new Argument<string>("call") { Description = "critical, important, not-needed or clear; for an edge case gap, fine or clear." };
        var answerMap = new Option<string?>("--map") { Description = "The map id the pages the PM read are numbered for: an answer by an old number is refused." };
        var answerNote = new Option<string?>("--note") { Description = "For an edge case: what should happen instead, in the PM's words (\"should be once\")." };
        var answer = new Command("answer", "Record the PM's call on an area or one flow (critical, important, not-needed, clear), or on an edge case (3.7 E6, or 3 E6 for the area: gap, fine, clear), in specs/tests/answers.yaml (D487, D506, D508), so nobody edits it; nothing is committed. Then run `tests map`.") { answerNumber, answerCall, answerMap, answerNote };
        answer.SetAction(pr => Cli.Run(pr, "tests answer", ctx => TestPages.Answer(ctx.Repo.Root, pr.GetValue(answerNumber)!, pr.GetValue(answerCall)!, pr.GetValue(answerMap), pr.GetValue(answerNote))));
        tests.Subcommands.Add(answer);

        var wordsMap = new Option<string?>("--map") { Description = "The map id the pages are numbered for (top of the index)." };
        var wordsArea = new Option<int[]>("--area") { Description = "An area by its number on the index, besides those ranked critical or important (repeatable).", AllowMultipleArgumentsPerToken = false };
        var wordsCost = new Option<string?>("--max-cost") { Description = "The cost cap in dollars for the AI step, or `none` for its own default (rule 9). Without it, nothing is paid: the behaviours waiting are counted." };
        var words = new Command("words", "Business words and edge cases for the PM's test pages (D507, D508): code picks each behaviour's start, changes and handled cases and the edge-case kinds the code leaves open; with --max-cost, `stangent-case-writer` words them and proposes at most one case per open kind, checked by `tests words-check`. Areas ranked critical or important, plus those named.") { wordsMap, wordsArea, wordsCost };
        words.SetAction(pr => Cli.Run(pr, "tests words", ctx =>
        {
            var (result, step) = TestWords.Run(ctx.Repo, pr.GetValue(wordsMap), pr.GetValue(wordsArea) ?? [], pr.GetValue(wordsCost));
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
    }
}
