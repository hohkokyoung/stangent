namespace Stangent.Core.Tests;

/// <summary>D802's driver, <c>plugin/scripts/fsd-sentences-run.sh</c>, and the search call it shares with the FSD review's. Fake claude
/// and stangent only (D112).</summary>
public sealed class FsdSentencesDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/fsd-sentences-run.sh";
    const string Listed = """{"ok":true,"result":{"lines":[{"id":"S-1-a","standing":"to-ask"},{"id":"S-1-b","standing":"finding"},{"id":"S-1-c","standing":"to-ask"},{"id":"S-1-d","standing":"not-asked"}],"calls":[["S-1-a","S-1-c"],["S-1-e"]]}}""";
    const string ListedOne = """{"ok":true,"result":{"lines":[],"calls":[["S-1-a"]]}}""";
    const string Merged = """{"ok":true,"result":{"sentences":2}}""";
    const string Recorded = """{"ok":true,"result":{"status":"recorded","next":{"action":"none"}}}""";

    readonly DriverRig rig = new();

    public FsdSentencesDriverTests()
    {
        foreach (var line in new[] { "S-1-a", "S-1-b", "S-1-c" })
            foreach (var kind in new[] { "sentences", "sentences-trial" })
            {
                rig.Put($".stangent/fsd/shop/{kind}/{line}/input.md", "SENTENCE-TO-CHECK in {{FSD_FILE}}");
                rig.Put($".stangent/fsd/shop/{kind}/{line}/fsd.md", "THE FSD");
            }
    }
    public void Dispose() => rig.Dispose();

    static string Step(string line, string kind = "sentences") =>
        $$$$$"""{"ok":true,"result":{"status":"prepared","next":{"action":"sentence","agent":"stangent-sentence-checker","prompt":"Input: .stangent/fsd/shop/{{{{{kind}}}}}/{{{{{line}}}}}/input.md\nFSD: .stangent/fsd/shop/{{{{{kind}}}}}/{{{{{line}}}}}/fsd.md\nWrite your JSON to: .stangent/fsd/shop/{{{{{kind}}}}}/{{{{{line}}}}}/output.json","output":".stangent/fsd/shop/{{{{{kind}}}}}/{{{{{line}}}}}/output.json","limits":{"root":"//repo","tools":"Read,Grep,Glob,Write","allowedTools":["Read(//repo/**)"],"disallowedTools":["Read(//repo/specs/**)"],"permissionMode":"dontAsk","maxTurns":12,"maxBudgetUsd":0.5}}}}""";

    void Fake() => rig.Stangent($$"""
        "fsd sentences shop --line S-1-a --trial"*) echo '{{ListedOne}}' ;;
        "fsd sentences shop"*) echo '{{Listed}}' ;;
        "fsd sentence shop S-1-a --trial"*) printf '%s\n' '{{Step("S-1-a", "sentences-trial")}}' ;;
        "fsd sentence shop S-1-a S-1-c"*) printf '%s\n' '{{Step("S-1-a")}}' ;;
        "fsd sentence shop S-1-e"*) printf '%s\n' '{{Step("S-1-c")}}' ;;
        "fsd sentence-check shop "*) echo '{{Recorded}}' ;;
        "fsd sentences-merge shop"*) echo '{{Merged}}' ;;
        """);

    [Fact]
    public void No_cost_choice_makes_no_call()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Env["STANGENT_MAX_COST"] = "";
        Fake();
        Assert.Equal(2, rig.Run(Driver, "shop").Exit);
        Assert.Empty(rig.ClaudeCalls());
    }

    [Fact]
    public void It_makes_the_calls_code_grouped_read_only_and_merges_them()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        var run = rig.Run(Driver, "--max-cost", "5", "--jobs", "1", "shop");
        Assert.True(run.Exit == 0, run.Out + run.Err);
        Assert.Contains("to ask: 3 sentence(s) in 2 call(s)", run.Err);
        Assert.Equal(2, rig.ClaudeCalls().Count);
        Assert.All(rig.ClaudeCalls(), c => { Assert.Contains("--tools Read,Grep,Glob,Write", c); Assert.Contains("--max-turns 12", c); Assert.Contains("Read(//repo/specs/**)", c); });
        Assert.Contains("SENTENCE-TO-CHECK in /", rig.ClaudeStdin);
        Assert.DoesNotContain(rig.StangentCalls(), c => c.Contains("S-1-b") || c.Contains("S-1-d"));
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent fsd sentence-check shop S-1-a S-1-c --usage ", StringComparison.Ordinal));
        Assert.Contains("recorded\tshop\tS-1-a,S-1-c", run.Out);
        Assert.Contains("merged\tshop\tmerge", run.Out);
    }

    [Fact]
    public void Sentences_left_with_no_answer_are_said_and_the_run_does_not_end_as_all_done()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Stangent($$$"""
            "fsd sentences shop"*) echo '{{{ListedOne}}}' ;;
            "fsd sentence shop S-1-a"*) printf '%s\n' '{{{Step("S-1-a")}}}' ;;
            "fsd sentence-check shop "*) echo '{"ok":true,"result":{"status":"partial","next":{"action":"none"},"errors":["not accepted: S-1-a: it has no answer"]}}' ;;
            "fsd sentences-merge shop"*) echo '{{{Merged}}}' ;;
            """);
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        var run = rig.Run(Driver, "--max-cost", "5", "shop");
        Assert.Equal(1, run.Exit);
        Assert.Contains("partial\tshop\tS-1-a", run.Out);
        Assert.Contains("it has no answer", run.Err);
        Assert.Contains("merged\tshop", run.Out);
    }

    [Fact]
    public void A_trial_names_its_lines_and_is_never_merged()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        Assert.Equal(2, rig.Run(Driver, "--max-cost", "5", "--trial", "shop").Exit);
        Assert.Empty(rig.ClaudeCalls());
        var run = rig.Run(Driver, "--max-cost", "5", "--trial", "--line", "S-1-a", "shop");
        Assert.True(run.Exit == 0, run.Out + run.Err);
        Assert.Single(rig.ClaudeCalls());
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent fsd sentence-check shop S-1-a --trial --usage ", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.StangentCalls(), c => c.Contains("sentences-merge"));
    }

    [Fact]
    public void The_review_still_runs_its_reviewer_through_the_shared_call()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Put(".stangent/fsd/shop/review/run-1/input.md", "REVIEW {{FSD_FILE}}");
        rig.Put(".stangent/fsd/shop/review/run-1/fsd.md", "THE FSD");
        rig.Stangent($$$"""
            "fsd outline shop"*) echo '{"ok":true,"result":{}}' ;;
            "fsd review-status shop"*) echo '{"ok":true,"result":{"runs":1,"callsPerRun":1}}' ;;
            "fsd review shop --run 1"*) printf '%s\n' '{{{Step("S-1-a").Replace("sentences/S-1-a", "review/run-1").Replace("stangent-sentence-checker", "stangent-fsd-reviewer")}}}' ;;
            "fsd review-check shop "*) echo '{{{Recorded}}}' ;;
            "fsd review-merge shop"*) echo '{{{Merged}}}' ;;
            """);
        rig.ClaudeAnswers(DriverRig.GoodAnswer);
        var run = rig.Run("plugin/scripts/fsd-review-run.sh", "--max-cost", "5", "shop");
        Assert.True(run.Exit == 0, run.Out + run.Err);
        Assert.Contains("the stangent-fsd-reviewer.", Assert.Single(rig.ClaudeCalls()));
        Assert.Contains("REVIEW /", rig.ClaudeStdin);
        Assert.Contains("recorded\tshop\trun-1", run.Out);
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(rig.Work, ".stangent/fsd/shop/review/transcripts"), "run-1-*.jsonl"));
    }
}
