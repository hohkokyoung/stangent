namespace Stangent.Core.Tests;

/// <summary>D508's driver, <c>plugin/scripts/tests-words-run.sh</c>: no cost choice, no call; with one, <c>tests words</c> → the
/// writer with read-only tools (D512) → <c>tests words-check</c>, until nothing is left. Fake claude and stangent only (D112).</summary>
public sealed class TestWordsDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/tests-words-run.sh";
    const string Step = """{"ok":true,"result":{"status":"prepared","next":{"action":"words","agent":"stangent-case-writer","prompt":"Input: .stangent/tests/words/input.md\nWrite your JSON to: .stangent/tests/words/output.json","output":".stangent/tests/words/output.json","schema":"tests-words-output.v2.json","limits":{"root":"//repo","tools":"Read,Grep,Glob","allowedTools":["Read(//repo/**)"],"disallowedTools":["Read(//repo/.stangent/**)","Read(//repo/.git/**)"],"permissionMode":"dontAsk","maxTurns":40,"maxBudgetUsd":1}},"summary":"2 of 2 behaviours prepared for the writer."}}""";
    const string Done = """{"ok":true,"result":{"status":"checked","next":{"action":"none"},"summary":"2 behaviours in business words"}}""";

    readonly DriverRig rig = new();

    public TestWordsDriverTests() => rig.Put(".stangent/tests/words/input.md", "BEHAVIOURS-TO-WORD");
    public void Dispose() => rig.Dispose();

    void Fake() => rig.Stangent($$"""
        "tests words --map abc --area 7 --area 2 --max-cost "*) echo '{{Step}}' ;;
        "tests words --map abc --section shop S-0003 --max-cost "*) echo '{{Step}}' ;;
        "tests words-check --usage "*) echo '{{Done}}' ;;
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
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("stangent tests words", StringComparison.Ordinal));
    }

    /// <summary>D759: one FSD section, its id with the FSD's name in front passed on as one value.</summary>
    [Fact]
    public void A_section_named_is_passed_on_whole()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        Assert.Equal(0, rig.Run(Driver, "--max-cost", "1", "--map", "abc", "--section", "shop S-0003").Exit);
        Assert.Contains("stangent tests words --map abc --section shop S-0003 --max-cost 1", rig.StangentCalls());
    }

    [Fact]
    public void The_writer_reads_the_repo_with_read_only_tools_and_its_answer_is_checked()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        var run = rig.Run(Driver, "--max-cost", "1", "--map", "abc", "--area", "7", "--area", "2");
        Assert.Equal(0, run.Exit);
        var claude = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--tools Read,Grep,Glob ", claude);
        Assert.Contains("--allowedTools Read(//repo/**)", claude);
        Assert.Contains("--disallowedTools Read(//repo/.stangent/**) Read(//repo/.git/**)", claude);
        Assert.Contains("--max-turns 40", claude);
        Assert.Contains("BEHAVIOURS-TO-WORD", rig.ClaudeStdin);
        Assert.Equal(["stangent tests words --map abc --area 7 --area 2 --max-cost 1"], rig.StangentCalls().Where(c => c.StartsWith("stangent tests words ", StringComparison.Ordinal)));
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent tests words-check --usage ", StringComparison.Ordinal));
        Assert.Contains("worded\ttests\twords\t2 behaviours in business words", run.Out);
    }
}
