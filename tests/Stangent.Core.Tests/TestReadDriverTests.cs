namespace Stangent.Core.Tests;

/// <summary>D523 (3)'s driver, <c>plugin/scripts/tests-read-run.sh</c>: no cost choice, no call; with one, <c>tests read</c> → the
/// reader with read-only tools and 30 turns → <c>tests read-check</c>, one call per area, until nothing is left. Fake claude and
/// stangent only (D112).</summary>
public sealed class TestReadDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/tests-read-run.sh";
    const string Limits = """limits":{"root":"//repo","tools":"Read,Grep,Glob","allowedTools":["Read(//repo/**)"],"disallowedTools":["Read(//repo/.stangent/**)","Read(//repo/.git/**)"],"permissionMode":"dontAsk","maxTurns":30,"maxBudgetUsd":1}""";
    const string Step = """{"ok":true,"result":{"status":"prepared","next":{"action":"read","agent":"stangent-check-reader","prompt":"Input: .stangent/tests/read/area-7/input.md\nWrite your JSON to: .stangent/tests/read/area-7/output.json","output":".stangent/tests/read/area-7/output.json","schema":"tests-read-output.v1.json",""" + "\"" + Limits + """},"summary":"8 pairs on 4 paths in 2 areas prepared for the reader, one call per area."}}""";
    const string NextArea = """{"ok":true,"result":{"status":"prepared","next":{"action":"read","agent":"stangent-check-reader","prompt":"Input: .stangent/tests/read/area-2/input.md\nWrite your JSON to: .stangent/tests/read/area-2/output.json","output":".stangent/tests/read/area-2/output.json","schema":"tests-read-output.v1.json",""" + "\"" + Limits + """},"summary":"1 of 2 areas read"}}""";
    const string Done = """{"ok":true,"result":{"status":"checked","next":{"action":"none"},"summary":"2 of 2 areas read: 3 pairs a test was read to check, 4 not"}}""";

    readonly DriverRig rig = new();

    public TestReadDriverTests()
    {
        rig.Put(".stangent/tests/read/area-7/input.md", "AREA-SEVEN-PAIRS");
        rig.Put(".stangent/tests/read/area-2/input.md", "AREA-TWO-PAIRS");
    }

    public void Dispose() => rig.Dispose();

    void Fake() => rig.Stangent($$$"""
        "tests read --map abc --area 7 --area 2 --max-cost "*) echo '{{{Step}}}' ;;
        "tests read-check --usage "*)
          if [ -f "$FAKE_DIR/area-done" ]; then echo '{{{Done}}}'; else touch "$FAKE_DIR/area-done"; echo '{{{NextArea}}}'; fi ;;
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
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("stangent tests read", StringComparison.Ordinal));
    }

    [Fact]
    public void The_reader_reads_each_area_in_its_own_call_with_read_only_tools_and_each_answer_is_checked()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        var run = rig.Run(Driver, "--max-cost", "1", "--map", "abc", "--area", "7", "--area", "2");
        Assert.Equal(0, run.Exit);
        var claude = rig.ClaudeCalls();
        Assert.Equal(2, claude.Count);
        Assert.All(claude, c =>
        {
            Assert.Contains("--tools Read,Grep,Glob ", c);
            Assert.Contains("--allowedTools Read(//repo/**)", c);
            Assert.Contains("--disallowedTools Read(//repo/.stangent/**) Read(//repo/.git/**)", c);
            Assert.Contains("--max-turns 30", c);
            Assert.Contains("stangent-check-reader", c);
        });
        Assert.Contains("AREA-TWO-PAIRS", rig.ClaudeStdin);   // the last call read the second area
        Assert.Equal(["stangent tests read --map abc --area 7 --area 2 --max-cost 1"], rig.StangentCalls().Where(c => c.StartsWith("stangent tests read ", StringComparison.Ordinal)));
        Assert.Equal(2, rig.StangentCalls().Count(c => c.StartsWith("stangent tests read-check --usage ", StringComparison.Ordinal)));
        Assert.Contains("read\ttests\tread\t2 of 2 areas read", run.Out);
    }
}
