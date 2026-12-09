namespace Stangent.Core.Tests;

/// <summary>Phase 7b layer 5's driver, <c>plugin/scripts/release-run.sh</c> (D647 (1)): no cap, no call; with one, `stangent
/// release advise | explain | rewrite` prepares → the agent (the adviser and the explainer read-only in a throwaway worktree of
/// the step's commit; the adapter editing only its scratch copy) → `stangent release ai-check`, until no step is left. Fake
/// claude and stangent only (D112).</summary>
public sealed class ReleaseRunDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/release-run.sh";
    readonly DriverRig rig = new();
    readonly string repo;
    readonly string head;

    public ReleaseRunDriverTests()
    {
        repo = rig.NewRepo("app", ("App/Price.txt", "price = 10\n"), (".gitignore", ".stangent/\n"));
        File.WriteAllText(Path.Combine(repo, "App/Price.txt"), "price = 11\n");
        head = rig.Commit(repo);
        Directory.CreateDirectory(Path.Combine(repo, ".stangent/releases/ai/r1/steps/s1"));
        File.WriteAllText(Path.Combine(repo, ".stangent/releases/ai/r1/steps/s1/input.md"), "THE-CHOICES-AND-COMMITS");
        File.WriteAllText(Path.Combine(repo, ".stangent/secret.md"), "never seen");
        rig.Env["STANGENT_MAX_COST"] = "";
    }

    public void Dispose() => rig.Dispose();

    string Step(string agent, string limits, string commit = "") => ("""{"ok":true,"result":{"ai":{"ran":true,"cap":"1","spentUsd":0,"leftUsd":1},"summary":"prepared","next":{"action":"run","agent":"AGENT","schema":"release-adviser-output.v1.json","check":"ai-check","step":"s1","prompt":"Input: .stangent/releases/ai/r1/steps/s1/input.md\nWrite your JSON to: .stangent/releases/ai/r1/steps/s1/output.json","input":".stangent/releases/ai/r1/steps/s1/input.md","output":".stangent/releases/ai/r1/steps/s1/output.json",COMMIT"limits":LIMITS}}}""")
        .Replace("AGENT", agent, StringComparison.Ordinal).Replace("LIMITS", limits, StringComparison.Ordinal)
        .Replace("COMMIT", commit.Length == 0 ? "" : $"\"commit\":\"{commit}\",", StringComparison.Ordinal);

    const string Done = """{"ok":true,"result":{"run":"checked","ai":{"ran":true,"cap":"1","spentUsd":0.05},"summary":"1 recommendation(s) kept","recommendations":[{"item":"finding-1","choice":"hold"}]}}""";

    [Fact]
    public void No_cap_makes_no_call_and_says_so()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Stangent("""
            "release advise --plan plan.json") echo '{"ok":true,"result":{"ai":{"ran":false,"why":"no cost limit set"},"summary":"No AI ran: no cost limit set."}}' ;;
            """);
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "advise", "--plan", "plan.json");
        Assert.Equal(0, run.Exit);
        Assert.Empty(rig.ClaudeCalls());
        Assert.Contains("No AI ran: no cost limit set.", run.Out);
        Assert.Contains("free\trelease advise", run.Err);
    }

    [Fact]
    public void The_adviser_reads_a_throwaway_worktree_of_the_steps_commit_then_ai_check_checks_its_answer()
    {
        if (OperatingSystem.IsWindows()) return;
        var root = "/" + rig.RealPath(repo);
        var limits = """{"root":"ROOT","tools":"Read,Grep,Glob","allowedTools":["Read(ROOT/**)"],"disallowedTools":["Read(ROOT/.stangent/**)"],"permissionMode":"dontAsk","maxTurns":20,"maxBudgetUsd":0.15}""".Replace("ROOT", root, StringComparison.Ordinal);
        rig.Stangent($$"""
            "release advise --max-cost 1") echo '{{Step("stangent-release-adviser", limits, head)}}' ;;
            "release ai-check --usage "*) echo '{{Done}}' ;;
            """);
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "advise", "--max-cost", "1");
        Assert.Equal(0, run.Exit);
        var claude = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--tools Read,Grep,Glob", claude);
        Assert.Contains("--max-budget-usd 0.15", claude);
        Assert.Contains("stangent-release-adviser", claude);
        Assert.Contains("THE-CHOICES-AND-COMMITS", rig.ClaudeStdin);
        Assert.DoesNotContain("never seen", rig.ClaudeStdin);
        var cwd = rig.Calls().Single(c => c.StartsWith("claude-cwd ", StringComparison.Ordinal))["claude-cwd ".Length..];
        Assert.NotEqual(rig.RealPath(repo), cwd);
        Assert.Contains($"Read(/{cwd}/**)", claude);
        Assert.False(Directory.Exists(cwd));
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent release ai-check --usage ", StringComparison.Ordinal));
        Assert.Contains("\"recommendations\"", run.Out);
        Assert.Contains("checked\trelease advise\t1 recommendation(s) kept", run.Err);
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent ai settings stangent-release-adviser", StringComparison.Ordinal));
    }

    [Fact]
    public void The_adapter_edits_only_its_scratch_copy_with_no_shell_and_a_retry_is_run_again()
    {
        if (OperatingSystem.IsWindows()) return;
        var scratch = Path.Combine(rig.Dir, "scratch");
        Directory.CreateDirectory(scratch);
        var real = rig.RealPath(scratch);
        var limits = """{"cwd":"CWD","tools":"Read,Grep,Glob,Edit,Write","allowedTools":["Read(/CWD/**)","Edit(/CWD/**)"],"disallowedTools":["Edit(/CWD/.git/**)"],"permissionMode":"dontAsk","maxTurns":40,"maxBudgetUsd":1}""".Replace("CWD", real, StringComparison.Ordinal);
        var first = Step("stangent-release-adapter", limits);
        var retry = """{"ok":true,"result":{"run":"retry","summary":"1 problem(s); one retry.","next":""" + first[(first.IndexOf("\"next\":", StringComparison.Ordinal) + 7)..^2] + "}}";
        const string passed = """{"ok":true,"result":{"run":"checked","summary":"The rewrite passed the four checks","rewrite":{"result":"passed"}}}""";
        rig.Stangent($$"""
            "release rewrite --branch release/uat-2026-12-09") echo '{{first}}' ;;
            "release ai-check --usage "*) if [ -f "$FAKE_DIR/checked" ]; then echo '{{passed}}'; else touch "$FAKE_DIR/checked"; echo '{{retry}}'; fi ;;
            """);
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "rewrite", "--branch", "release/uat-2026-12-09");
        Assert.True(run.Exit == 0, run.Err + run.Out);
        var claude = rig.ClaudeCalls();
        Assert.Equal(2, claude.Count);
        Assert.All(claude, c => Assert.Contains("--tools Read,Grep,Glob,Edit,Write", c));
        Assert.All(claude, c => Assert.DoesNotContain("Bash", c));
        Assert.All(rig.Calls().Where(c => c.StartsWith("claude-cwd ", StringComparison.Ordinal)), c => Assert.Equal("claude-cwd " + real, c));
        Assert.Contains("\"result\":\"passed\"", run.Out);
        Assert.Contains("retry\trelease rewrite", run.Err);
    }

    [Fact]
    public void A_refused_step_exits_1_with_stangents_answer()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Stangent("""
            "release rewrite") echo '{"ok":false,"error":{"code":"no_cap","message":"The rewrite is an AI step and runs only under a cost cap"}}' ;;
            """);
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "rewrite");
        Assert.Equal(1, run.Exit);
        Assert.Empty(rig.ClaudeCalls());
        Assert.Contains("refused\trelease rewrite\tThe rewrite is an AI step", run.Err);
    }
}
