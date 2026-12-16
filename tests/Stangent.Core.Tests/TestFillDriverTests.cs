namespace Stangent.Core.Tests;

/// <summary>D525's driver, <c>plugin/scripts/tests-fill-run.sh</c>: no cost choice, no call; with one, <c>tests fill</c> → the test
/// writer in the area's worktree with the step's tools and turns → <c>tests fill-check</c>, one call per area, until nothing is
/// left. Fake claude and stangent only (D112).</summary>
public sealed class TestFillDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/tests-fill-run.sh";
    readonly DriverRig rig = new();
    readonly string worktree;

    public TestFillDriverTests()
    {
        rig.Put(".stangent/tests-fill/want-to-read/input.md", "AREA-WANT-PATHS");
        rig.Put(".stangent/tests-fill/other/input.md", "AREA-OTHER-PATHS");
        worktree = Path.GetDirectoryName(rig.Put(".stangent/tests-fill/want-to-read/worktree/README", "x"))!;
    }

    public void Dispose() => rig.Dispose();

    string Step(string slug, string status) =>
        $$$"""{"ok":true,"result":{"status":"{{{status}}}","next":{"action":"write","agent":"stangent-test-writer","prompt":"Input: .stangent/tests-fill/{{{slug}}}/input.md\nWrite your JSON to: .stangent/tests-fill/{{{slug}}}/output.json","output":".stangent/tests-fill/{{{slug}}}/output.json","schema":"tests-fill-output.v1.json","limits":{"cwd":"{{{worktree}}}","tools":"Read,Glob,Grep,Edit,Write,Bash","allowedTools":["Read(/wt/**)","Bash(dotnet test tests/T.csproj:*)"],"disallowedTools":["Edit(/wt/.stangent/**)"],"permissionMode":"dontAsk","maxTurns":80,"maxBudgetUsd":4}},"summary":"prepared"}}""";

    const string Done = """{"ok":true,"result":{"status":"checked","next":{"action":"none"},"summary":"2 of 2 areas done: 3 gap tests kept (pass today, fail switched off), 1 dropped, 0 given up"}}""";

    void Fake() => rig.Stangent($$$"""
        "tests fill --map abc --area 7 --max 4 --max-cost "*) echo '{{{Step("want-to-read", "prepared")}}}' ;;
        "tests fill --map abc --section S-0003 --max-cost "*) echo '{{{Step("want-to-read", "prepared")}}}' ;;
        "tests fill-check --usage "*)
          if [ -f "$FAKE_DIR/area-done" ]; then echo '{{{Done}}}'; else touch "$FAKE_DIR/area-done"; echo '{{{Step("other", "prepared")}}}'; fi ;;
        """);

    [Fact]
    public void No_cost_choice_makes_no_call()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Env["STANGENT_MAX_COST"] = "";
        Fake();
        var run = rig.Run(Driver, "--map", "abc", "--area", "7");
        Assert.Equal(2, run.Exit);
        Assert.Empty(rig.ClaudeCalls());
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("stangent tests fill", StringComparison.Ordinal));
    }

    [Fact]
    public void A_section_named_is_passed_on()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        Assert.Equal(0, rig.Run(Driver, "--max-cost", "4", "--map", "abc", "--section", "S-0003").Exit);
        Assert.Contains("stangent tests fill --map abc --section S-0003 --max-cost 4", rig.StangentCalls());
    }

    [Fact]
    public void The_writer_runs_in_the_area_worktree_once_per_area_and_each_answer_is_checked()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        var run = rig.Run(Driver, "--max-cost", "4", "--map", "abc", "--area", "7", "--max", "4");
        Assert.Equal(0, run.Exit);
        var claude = rig.ClaudeCalls();
        Assert.Equal(2, claude.Count);
        Assert.All(claude, c =>
        {
            Assert.Contains("--tools Read,Glob,Grep,Edit,Write,Bash ", c);
            Assert.Contains("--allowedTools Read(/wt/**) Bash(dotnet test tests/T.csproj:*)", c);
            Assert.Contains("--disallowedTools Edit(/wt/.stangent/**)", c);
            Assert.Contains("--max-turns 80", c);
            Assert.Contains("stangent-test-writer in gap mode", c);
        });
        Assert.Contains($"claude-cwd {rig.RealPath(worktree)}", rig.Calls());
        Assert.Contains("AREA-OTHER-PATHS", rig.ClaudeStdin);
        Assert.Equal(2, rig.StangentCalls().Count(c => c.StartsWith("stangent tests fill-check --usage ", StringComparison.Ordinal)));
        Assert.Contains("filled\ttests\tfill\t2 of 2 areas done", run.Out);
    }
}
