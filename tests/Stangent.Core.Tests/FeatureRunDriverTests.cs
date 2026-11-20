using System.Text.Json.Nodes;

namespace Stangent.Core.Tests;

/// <summary>D426's drivers with fake claude and stangent (D112): <c>feature-run.sh</c> (the test writer and the FSD
/// writer, one retry each) and <c>fix-run.sh --feature</c> (slice after slice through the same loop).</summary>
public sealed class FeatureRunDriverTests : IDisposable
{
    readonly DriverRig rig = new();
    const string Recorded = """{"ok":true,"result":{"page":"K-2","status":"recorded","next":{"action":"none"}}}""";
    const string FixStarted = """{"ok":true,"result":{"key":"K-2","branch":"stangent/feature-K-2","warnings":[]}}""";
    const string FixReport = """{"ok":true,"result":{"key":"K-2","stop":{"reason":"fixed","detail":"x"}}}""";

    public FeatureRunDriverTests() => rig.Put(".stangent/tickets/K-2/tests/input.md", "TESTS-INPUT");

    public void Dispose() => rig.Dispose();

    static string Writer(string status, string action, bool ok = true, double budget = 1) => new JsonObject
    {
        ["ok"] = ok,
        ["result"] = new JsonObject
        {
            ["page"] = "K-2", ["status"] = status,
            ["next"] = new JsonObject
            {
                ["action"] = action, ["agent"] = "stangent-test-writer", ["schema"] = "test-writer-output.v1.json",
                ["output"] = ".stangent/tickets/K-2/tests/output.json",
                ["limits"] = new JsonObject
                {
                    ["allowedTools"] = new JsonArray("Read", "Edit(//repo/Tests/**/*.cs)", "Bash(dotnet test 'Tests/T.csproj':*)"),
                    ["permissionMode"] = "dontAsk", ["maxTurns"] = 30, ["maxBudgetUsd"] = budget, ["multiTurn"] = true,
                },
            },
        },
    }.ToJsonString();

    [Fact]
    public void The_test_writer_runs_then_code_checks_and_a_retry_gets_what_code_refused()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Put(".stangent/tickets/K-2/tests/feedback.md", "# The code check failed\n\n- tests[0]: it doesn't compile on today's code");
        rig.Put(".stangent/tickets/K-2/tests/previous-output.json", "{\"outcome\":\"tests-written\"}");
        rig.Stangent($"""
            "feature tests K-2") echo '{Writer("prepared", "tests")}' ;;
            "feature tests-check K-2 --usage "*) n=$(cat "$FAKE_DIR/n" 2>/dev/null || echo 0); echo $((n+1)) >"$FAKE_DIR/n"
              if [ "$n" = 0 ]; then echo '{Writer("retry", "tests", ok: false, budget: 0.7)}'; else echo '{Recorded}'; fi ;;
            """);
        var result = rig.Run("plugin/scripts/feature-run.sh", "--tests", "K-2");

        Assert.Equal(0, result.Exit);
        Assert.EndsWith("recorded\tK-2\ttests\n", result.Out);
        var calls = rig.ClaudeCalls();
        Assert.Equal(2, calls.Count);
        Assert.Contains("--tools Read,Grep,Glob,Edit,Write,Bash", calls[0]);
        Assert.Contains("--max-budget-usd 1", calls[0]);
        Assert.Contains("--max-budget-usd 0.7", calls[1]);      // what's left after the first try
        Assert.Contains("--setting-sources  --settings {\"autoMemoryEnabled\":false}", calls[0]);
        Assert.StartsWith("TESTS-INPUT", rig.ClaudeStdin);
        Assert.Contains("it doesn't compile on today's code", rig.ClaudeStdin);   // the retry reads what code refused
        Assert.Contains("Your previous answer", rig.ClaudeStdin);
        Assert.DoesNotContain(rig.StangentCalls(), c => c.Contains("feature approve", StringComparison.Ordinal));   // approval is the developer's
    }

    const string FixWt = ".stangent/feature/K-2/worktree";

    string Fix(string status, string action, int slice) => new JsonObject
    {
        ["ok"] = true,
        ["result"] = new JsonObject
        {
            ["key"] = "K-2", ["status"] = status, ["slice"] = slice,
            ["next"] = action == "run"
                ? new JsonObject
                {
                    ["action"] = "run", ["agent"] = "stangent-fixer", ["schema"] = "fixer-output.v1.json",
                    ["input"] = ".stangent/feature/K-2/work/input.md", ["output"] = ".stangent/feature/K-2/work/output.json",
                    ["limits"] = new JsonObject
                    {
                        ["cwd"] = Path.Combine(rig.Work, FixWt), ["tools"] = "Read,Grep,Glob,Edit,Write,Bash",
                        ["allowedTools"] = new JsonArray("Read(//wt/**)"), ["disallowedTools"] = new JsonArray("Edit(//wt/Tests/Acceptance.cs)"),
                        ["permissionMode"] = "dontAsk", ["maxTurns"] = 30, ["maxBudgetUsd"] = 1,
                    },
                }
                : new JsonObject { ["action"] = action, ["command"] = "x" },
        },
    }.ToJsonString();

    [Fact]
    public void A_feature_runs_slice_after_slice_through_the_fix_loop()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Put(".stangent/feature/K-2/work/input.md", "SLICE-INPUT");
        rig.Put(FixWt + "/README.md", "wt");
        rig.Stangent($"""
            "fix start K-2 --feature") echo '{FixStarted}' ;;
            "fix prepare K-2 --context files") n=$(cat "$FAKE_DIR/p" 2>/dev/null || echo 0); echo $((n+1)) >"$FAKE_DIR/p"; echo '{Fix("prepared", "run", 1)}' ;;
            "fix check K-2 --usage "*) n=$(cat "$FAKE_DIR/c" 2>/dev/null || echo 0); echo $((n+1)) >"$FAKE_DIR/c"
              if [ "$n" = 0 ]; then echo '{Fix("slice-done", "prepare", 2)}'; else echo '{Fix("fixed", "none", 2)}'; fi ;;
            "fix report K-2") echo '{FixReport}' ;;
            """);
        var result = rig.Run("plugin/scripts/fix-run.sh", "--feature", "K-2");

        Assert.Equal(0, result.Exit);
        Assert.Contains("slice-done\tK-2\tcheck", result.Out);
        Assert.Contains("prepared\tK-2\tslice 1", result.Out);
        Assert.EndsWith("fixed\tK-2\tfix\n", result.Out);
        Assert.Equal(2, rig.ClaudeCalls().Count);                                  // one fixer per slice
        Assert.Equal(2, rig.StangentCalls().Count(c => c.StartsWith("stangent fix prepare", StringComparison.Ordinal)));
        Assert.Single(Directory.GetDirectories(Path.Combine(rig.Work, ".stangent/feature/K-2"), "transcripts"));
    }
}
