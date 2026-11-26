using System.CommandLine;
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
    }
}
