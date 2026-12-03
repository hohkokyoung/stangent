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
    public void With_a_cap_the_explainer_runs_first_then_the_rules_reviewer_each_checked_by_its_own_command()
    {
        // D561 (3): one run, one cap: the change explained (checked by `pr explain-check`), then the rules (`pr review-check`).
        if (OperatingSystem.IsWindows()) return;
        var root = "/" + rig.RealPath(repo);
        Directory.CreateDirectory(Path.Combine(repo, ".stangent/pr/explain/part-1"));
        File.WriteAllText(Path.Combine(repo, ".stangent/pr/explain/part-1/input.md"), "THE-CHANGE-BOTH-SIDES");
        const string limits = """{"root":"ROOT","tools":"Read,Grep,Glob","allowedTools":["Read(ROOT/**)"],"disallowedTools":["Read(ROOT/.stangent/**)"],"permissionMode":"dontAsk","maxTurns":20,"maxBudgetUsd":LIMIT}""";
        var explain = ("""{"ok":true,"result":{"contract":"pr-review","explain":{"explained":false,"cap":0.5,"parts":1},"standards":{"checked":false,"cap":0.5,"parts":1},"next":{"action":"review","agent":"stangent-change-explainer","check":"explain-check","prompt":"Input: .stangent/pr/explain/part-1/input.md\nWrite your JSON to: .stangent/pr/explain/part-1/output.json","output":".stangent/pr/explain/part-1/output.json","schema":"change-explainer-output.v1.json","commit":"HEAD_SHA","part":1,"limits":""" + limits.Replace("LIMIT", "0.3", StringComparison.Ordinal) + "}}}")
            .Replace("ROOT", root, StringComparison.Ordinal).Replace("HEAD_SHA", head, StringComparison.Ordinal);
        var rules = ("""{"ok":true,"result":{"contract":"pr-review","explain":{"explained":true},"standards":{"checked":false,"cap":0.5,"parts":1},"next":{"action":"review","agent":"stangent-skill-reviewer","prompt":"Input: .stangent/pr/standards/part-1/input.md\nWrite your JSON to: .stangent/pr/standards/part-1/output.json","output":".stangent/pr/standards/part-1/output.json","schema":"skill-reviewer-output.v1.json","commit":"HEAD_SHA","part":1,"limits":""" + limits.Replace("LIMIT", "0.2", StringComparison.Ordinal) + "}}}")
            .Replace("ROOT", root, StringComparison.Ordinal).Replace("HEAD_SHA", head, StringComparison.Ordinal);
        const string done = """{"ok":true,"result":{"run":"checked","next":{"action":"none"},"summary":"done"}}""";
        rig.Stangent($$"""
            "pr review --base main --head "*) n=$(cat "$FAKE_DIR/reviews" 2>/dev/null || echo 0); echo $((n + 1)) >"$FAKE_DIR/reviews"
              case $n in 0) echo '{{explain}}' ;; 1) echo '{{rules}}' ;; *) echo '{{Final}}' ;; esac ;;
            "pr explain-check --usage "*) echo '{{done}}' ;;
            "pr review-check --usage "*) echo '{{done}}' ;;
            """);
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--base", "main", "--head", head, "--max-cost", "0.5");
        Assert.Equal(0, run.Exit);
        var claude = rig.ClaudeCalls();
        Assert.Equal(2, claude.Count);
        Assert.Contains("--max-budget-usd 0.3", claude[0]);
        Assert.Contains("stangent-change-explainer", claude[0]);
        Assert.Contains("--max-budget-usd 0.2", claude[1]);
        Assert.Contains("stangent-skill-reviewer", claude[1]);
        Assert.Contains("THE-CHANGE-BOTH-SIDES", rig.ClaudeStdin);
        var calls = rig.StangentCalls().Where(c => c.StartsWith("stangent pr ", StringComparison.Ordinal)).ToList();
        Assert.Equal(["review", "explain-check", "review", "review-check", "review"], calls.Select(c => c.Split(' ')[2]));
        Assert.Contains("FINAL-REVIEW", run.Out);
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent ai settings stangent-change-explainer", StringComparison.Ordinal));
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent ai settings stangent-skill-reviewer", StringComparison.Ordinal));
    }

    [Fact]
    public void The_second_reader_and_the_check_run_between_the_explainer_and_the_rules_each_checked_by_its_own_command()
    {
        // D574: explain → a blind second reading → "prove it" on the disputed risks → the rules, one cap, each its own check.
        if (OperatingSystem.IsWindows()) return;
        var root = "/" + rig.RealPath(repo);
        foreach (var (dir, text) in new[] { ("explain", "FIRST-INPUT"), ("read", "SECOND-INPUT"), ("prove", "PROVE-INPUT") })
        {
            Directory.CreateDirectory(Path.Combine(repo, $".stangent/pr/{dir}/part-1"));
            File.WriteAllText(Path.Combine(repo, $".stangent/pr/{dir}/part-1/input.md"), text);
        }
        const string limits = """{"root":"ROOT","tools":"Read,Grep,Glob","allowedTools":["Read(ROOT/**)"],"disallowedTools":["Read(ROOT/.stangent/**)"],"permissionMode":"dontAsk","maxTurns":20,"maxBudgetUsd":0.1}""";
        string Step(string agent, string check, string dir) => ("""{"ok":true,"result":{"contract":"pr-review","explain":{"explained":false,"cap":0.5,"parts":1},"standards":{"checked":false,"cap":0.5,"parts":1},"next":{"action":"review","agent":"AGENT",CHECK"prompt":"Input: .stangent/pr/DIR/part-1/input.md\nWrite your JSON to: .stangent/pr/DIR/part-1/output.json","output":".stangent/pr/DIR/part-1/output.json","schema":"risk-reader-output.v1.json","commit":"HEAD_SHA","part":1,"limits":""" + limits + "}}}")
            .Replace("AGENT", agent, StringComparison.Ordinal).Replace("CHECK", check.Length == 0 ? "" : $"\"check\":\"{check}\",", StringComparison.Ordinal)
            .Replace("DIR", dir, StringComparison.Ordinal).Replace("ROOT", root, StringComparison.Ordinal).Replace("HEAD_SHA", head, StringComparison.Ordinal);
        const string done = """{"ok":true,"result":{"run":"checked","next":{"action":"none"},"summary":"done"}}""";
        rig.Stangent($$"""
            "pr review --base main --head "*) n=$(cat "$FAKE_DIR/reviews" 2>/dev/null || echo 0); echo $((n + 1)) >"$FAKE_DIR/reviews"
              case $n in 0) echo '{{Step("stangent-change-explainer", "explain-check", "explain")}}' ;; 1) echo '{{Step("stangent-risk-reader", "read-check", "read")}}' ;; 2) echo '{{Step("stangent-risk-prover", "prove-check", "prove")}}' ;; 3) echo '{{Step("stangent-skill-reviewer", "", "standards")}}' ;; *) echo '{{Final}}' ;; esac ;;
            "pr explain-check --usage "*|"pr read-check --usage "*|"pr prove-check --usage "*|"pr review-check --usage "*) echo '{{done}}' ;;
            """);
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--base", "main", "--head", head, "--max-cost", "0.5");
        Assert.Equal(0, run.Exit);
        var claude = rig.ClaudeCalls();
        Assert.Equal(4, claude.Count);
        Assert.Contains("stangent-change-explainer", claude[0]);
        Assert.Contains("stangent-risk-reader", claude[1]);
        Assert.Contains("stangent-risk-prover", claude[2]);
        Assert.Contains("stangent-skill-reviewer", claude[3]);
        var calls = rig.StangentCalls().Where(c => c.StartsWith("stangent pr ", StringComparison.Ordinal)).ToList();
        Assert.Equal(["review", "explain-check", "review", "read-check", "review", "prove-check", "review", "review-check", "review"], calls.Select(c => c.Split(' ')[2]));
        Assert.Contains("FINAL-REVIEW", run.Out);
        foreach (var agent in new[] { "stangent-risk-reader", "stangent-risk-prover" })
            Assert.Contains(rig.StangentCalls(), c => c.StartsWith($"stangent ai settings {agent}", StringComparison.Ordinal));
    }

    [Fact]
    public void A_step_handed_out_again_after_its_own_check_stops_the_run()
    {
        // D574: each step's check is followed by one fresh `pr review`; the same step again means its run never finished.
        if (OperatingSystem.IsWindows()) return;
        var root = "/" + rig.RealPath(repo);
        Directory.CreateDirectory(Path.Combine(repo, ".stangent/pr/read/part-1"));
        File.WriteAllText(Path.Combine(repo, ".stangent/pr/read/part-1/input.md"), "SECOND-INPUT");
        var step = """{"ok":true,"result":{"contract":"pr-review","explain":{"explained":true,"cap":0.5,"parts":1},"next":{"action":"review","agent":"stangent-risk-reader","check":"read-check","prompt":"Input: .stangent/pr/read/part-1/input.md\nWrite your JSON to: .stangent/pr/read/part-1/output.json","output":".stangent/pr/read/part-1/output.json","schema":"risk-reader-output.v1.json","commit":"HEAD_SHA","part":1,"limits":{"root":"ROOT","tools":"Read,Grep,Glob","allowedTools":["Read(ROOT/**)"],"disallowedTools":[],"permissionMode":"dontAsk","maxTurns":20,"maxBudgetUsd":0.1}}}}"""
            .Replace("ROOT", root, StringComparison.Ordinal).Replace("HEAD_SHA", head, StringComparison.Ordinal);
        const string done = """{"ok":true,"result":{"run":"checked","next":{"action":"none"},"summary":"done"}}""";
        rig.Stangent($$"""
            "pr review --base main --head "*) echo '{{step}}' ;;
            "pr read-check --usage "*) echo '{{done}}' ;;
            """);
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--base", "main", "--head", head, "--max-cost", "0.5");
        Assert.Equal(125, run.Exit);
        Assert.Single(rig.ClaudeCalls());
        Assert.Contains("the read step is still under way after its check", run.Err);
    }

    [Fact]
    public void Posting_without_a_PR_number_is_refused_before_any_call()
    {
        // Bar 4's retry (D561): `--pr ""` paid for both AI steps, then the final review refused `--post` without `--pr`.
        if (OperatingSystem.IsWindows()) return;
        Fake();
        foreach (var pr in new[] { "", "five" })
        {
            var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--base", "main", "--head", head, "--max-cost", "0.5", "--pr", pr, "--post");
            Assert.Equal(2, run.Exit);
        }
        var bare = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--base", "main", "--head", head, "--max-cost", "0.5", "--post");
        Assert.Equal(2, bare.Exit);
        Assert.Empty(rig.ClaudeCalls());
        Assert.DoesNotContain(rig.StangentCalls(), c => c.StartsWith("stangent pr ", StringComparison.Ordinal));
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
