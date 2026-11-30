namespace Stangent.Core.Tests;

/// <summary>Phase 6 layer 3's driver, <c>plugin/scripts/pr-review-run.sh</c> (D557): without a cap only the free review, no
/// call; with one, <c>pr review</c> prepares → the reviewer (Read, Grep, Glob) in a throwaway worktree of the PR's head →
/// <c>pr review-check</c> → <c>pr review</c> again (posting when asked). Fake claude and stangent only (D112).</summary>
public sealed class PrReviewDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/pr-review-run.sh";
    readonly DriverRig rig = new();
    readonly string repo;
    readonly string head;

    public PrReviewDriverTests()
    {
        repo = rig.NewRepo("app", ("src/A.cs", "class A {}\n"), (".gitignore", ".stangent/\n"));
        File.WriteAllText(Path.Combine(repo, "src/A.cs"), "class A { int B() => 1; }\n");
        head = rig.Commit(repo);
        Directory.CreateDirectory(Path.Combine(repo, ".stangent/pr/standards/part-1"));
        File.WriteAllText(Path.Combine(repo, ".stangent/pr/standards/part-1/input.md"), "RULES-AND-CHANGE");
        File.WriteAllText(Path.Combine(repo, ".stangent/secret-ticket.md"), "never seen");
        rig.Env["STANGENT_MAX_COST"] = "";
    }

    public void Dispose() => rig.Dispose();

    const string Free = """{"ok":true,"result":{"contract":"pr-review","standards":{"checked":false,"why":"rules not checked by AI: no cost limit set"},"summary":"FREE-REVIEW"}}""";
    const string Final = """{"ok":true,"result":{"contract":"pr-review","standards":{"checked":true,"findings":1},"summary":"FINAL-REVIEW"}}""";

    /// <summary>The first <c>pr review</c> prepares (a file marks it done), every later one is the final review.</summary>
    void Fake()
    {
        var root = "/" + rig.RealPath(repo);
        var step = """{"ok":true,"result":{"contract":"pr-review","standards":{"checked":false,"cap":0.5,"parts":1,"why":"rules being checked"},"next":{"action":"review","agent":"stangent-skill-reviewer","prompt":"Input: .stangent/pr/standards/part-1/input.md\nWrite your JSON to: .stangent/pr/standards/part-1/output.json","output":".stangent/pr/standards/part-1/output.json","schema":"skill-reviewer-output.v1.json","commit":"HEAD_SHA","part":1,"limits":{"root":"ROOT","tools":"Read,Grep,Glob","allowedTools":["Read(ROOT/**)"],"disallowedTools":["Read(ROOT/.stangent/**)"],"permissionMode":"dontAsk","maxTurns":20,"maxBudgetUsd":0.5}}}}"""
            .Replace("ROOT", root, StringComparison.Ordinal).Replace("HEAD_SHA", head, StringComparison.Ordinal);
        const string done = """{"ok":true,"result":{"status":"checked","run":"checked","findings":1,"next":{"action":"none"},"summary":"1 finding"}}""";
        rig.Stangent($$"""
            "pr review --base main --head "*) if [ -f "$FAKE_DIR/prepared" ]; then echo '{{Final}}'; else touch "$FAKE_DIR/prepared"; echo '{{step}}'; fi ;;
            "pr review-check --usage "*) echo '{{done}}' ;;
            """);
    }

    [Fact]
    public void No_cap_runs_the_free_review_only_with_no_call()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Stangent($$"""
            "pr review --base main --head "*) echo '{{Free}}' ;;
            """);
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--base", "main", "--head", head);
        Assert.Equal(0, run.Exit);
        Assert.Empty(rig.ClaudeCalls());
        Assert.Contains("FREE-REVIEW", run.Out);
        Assert.DoesNotContain(rig.StangentCalls(), c => c.Contains("--max-cost", StringComparison.Ordinal));
    }

    [Fact]
    public void With_a_cap_the_reviewer_reads_a_worktree_of_the_head_and_the_final_review_posts()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--base", "main", "--head", head, "--max-cost", "0.5", "--pr", "7", "--post");
        Assert.Equal(0, run.Exit);
        var claude = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--tools Read,Grep,Glob", claude);
        Assert.Contains("--max-budget-usd 0.5", claude);
        Assert.Contains("RULES-AND-CHANGE", rig.ClaudeStdin);
        Assert.DoesNotContain("never seen", rig.ClaudeStdin);
        var cwd = rig.Calls().Single(c => c.StartsWith("claude-cwd ", StringComparison.Ordinal))["claude-cwd ".Length..];
        Assert.NotEqual(rig.RealPath(repo), cwd);   // a throwaway worktree of the head, not the repo folder
        Assert.Contains($"Read(/{cwd}/**)", claude);
        Assert.False(Directory.Exists(cwd));   // gone afterwards
        var calls = rig.StangentCalls();
        Assert.Contains(calls, c => c.StartsWith("stangent pr review-check --usage ", StringComparison.Ordinal));
        // The first review prepares (no posting); the last one folds the findings in and posts.
        var reviews = calls.Where(c => c.StartsWith("stangent pr review --base", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, reviews.Count);
        Assert.DoesNotContain("--post", reviews[0]);
        Assert.EndsWith($"--head {head} --max-cost 0.5 --pr 7 --post", reviews[1]);
        Assert.Contains("FINAL-REVIEW", run.Out);
        Assert.Single(Directory.GetFiles(Path.Combine(repo, ".stangent/pr/transcripts")));
    }

    [Fact]
    public void The_cap_from_stangent_yaml_is_the_hard_stop_when_no_flag_is_given()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--base", "main", "--head", head);
        Assert.Equal(0, run.Exit);
        Assert.Single(rig.ClaudeCalls());
        var reviews = rig.StangentCalls().Where(c => c.StartsWith("stangent pr review --base", StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain("--max-cost", reviews[0]);   // the CLI read review.maxCost itself
        Assert.EndsWith("--max-cost 0.5", reviews[1]);   // and said which, so the driver's stop and the final review use it
    }
}
