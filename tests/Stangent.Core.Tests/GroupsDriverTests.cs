namespace Stangent.Core.Tests;

/// <summary>D761's driver, <c>plugin/scripts/groups-run.sh</c>: no cost choice, no call; with one, <c>groups decide</c> →
/// the AI with no tools → <c>groups decide-check</c>, until nothing is left. Fake claude and stangent only (D112).</summary>
public sealed class GroupsDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/groups-run.sh";
    const string Step = """{"ok":true,"result":{"status":"prepared","next":{"action":"decide","agent":"stangent-grouper","prompt":"Input: .stangent/groups/decide/input.md\nWrite your JSON to: .stangent/groups/decide/output.json","output":".stangent/groups/decide/output.json","schema":"groups-output.v1.json","limits":{"tools":"","permissionMode":"dontAsk","maxTurns":4,"maxBudgetUsd":1}},"summary":"1 of 1 behaviours prepared for the AI."}}""";
    const string Done = """{"ok":true,"result":{"status":"checked","next":{"action":"none"},"summary":"1 of 1 behaviours placed by the AI."}}""";

    readonly DriverRig rig = new();

    public GroupsDriverTests() => rig.Put(".stangent/groups/decide/input.md", "BEHAVIOURS-TO-PLACE");
    public void Dispose() => rig.Dispose();

    void Fake() => rig.Stangent($$"""
        "groups decide --max-cost "*) echo '{{Step}}' ;;
        "groups decide-check --usage "*) echo '{{Done}}' ;;
        """);

    [Fact]
    public void No_cost_choice_makes_no_call()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Env["STANGENT_MAX_COST"] = "";
        Fake();
        var run = rig.Run(Driver);
        Assert.Equal(2, run.Exit);
        Assert.Empty(rig.ClaudeCalls());
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("stangent groups decide", StringComparison.Ordinal));
    }

    [Fact]
    public void The_ai_runs_with_no_tools_and_its_answer_is_checked()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        var run = rig.Run(Driver, "--max-cost", "1");
        Assert.Equal(0, run.Exit);
        var claude = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--tools  ", claude + " ");   // an empty tool list: it reads nothing
        Assert.Contains("--max-turns 4", claude);
        Assert.Contains("BEHAVIOURS-TO-PLACE", rig.ClaudeStdin);
        Assert.Equal(["stangent groups decide --max-cost 1"], rig.StangentCalls().Where(c => c.StartsWith("stangent groups decide ", StringComparison.Ordinal)));
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent groups decide-check --usage ", StringComparison.Ordinal));
        Assert.Contains("decided\tgroups\tdecide\t1 of 1 behaviours placed by the AI.", run.Out);
    }
}
