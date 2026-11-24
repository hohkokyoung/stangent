namespace Stangent.Core.Tests;

/// <summary>D443's driver, <c>plugin/scripts/skills-review-run.sh</c>: no cost choice, no call; with one, <c>skills review</c> →
/// the reviewer (Read, Grep, Glob) in a throwaway worktree of HEAD, never the repo folder → <c>skills review-check</c>.
/// Fake claude and stangent only (D112).</summary>
public sealed class SkillReviewDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/skills-review-run.sh";
    readonly DriverRig rig = new();
    readonly string repo;

    public SkillReviewDriverTests()
    {
        repo = rig.NewRepo("app", ("src/A.cs", "class A {}\n"), (".gitignore", ".stangent/\n"));
        Directory.CreateDirectory(Path.Combine(repo, ".stangent/skills/review"));
        File.WriteAllText(Path.Combine(repo, ".stangent/skills/review/input.md"), "RULES-AND-CHANGE");
        File.WriteAllText(Path.Combine(repo, "change.diff"), "+x\n");   // the driver refuses a missing diff
        File.WriteAllText(Path.Combine(repo, ".stangent/secret-ticket.md"), "never seen");
    }

    public void Dispose() => rig.Dispose();

    void Fake()
    {
        var root = "/" + rig.RealPath(repo);
        var step = """{"ok":true,"result":{"status":"prepared","next":{"action":"review","agent":"stangent-skill-reviewer","prompt":"Input: .stangent/skills/review/input.md\nWrite your JSON to: .stangent/skills/review/output.json","output":".stangent/skills/review/output.json","schema":"skill-reviewer-output.v1.json","limits":{"root":"ROOT","tools":"Read,Grep,Glob","allowedTools":["Read(ROOT/**)"],"disallowedTools":["Read(ROOT/.stangent/**)"],"permissionMode":"dontAsk","maxTurns":20,"maxBudgetUsd":0.3}},"summary":"prepared"}}""".Replace("ROOT", root, StringComparison.Ordinal);
        const string done = """{"ok":true,"result":{"status":"checked","run":"checked","next":{"action":"none"},"summary":"1 rule breaks found, 0 dropped by the code check."}}""";
        rig.Stangent($$"""
            "skills review --diff change.diff --max-cost "*) echo '{{step}}' ;;
            "skills review-check --usage "*) echo '{{done}}' ;;
            """);
    }

    [Fact]
    public void No_cost_choice_makes_no_call()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Env["STANGENT_MAX_COST"] = "";
        Fake();
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--diff", "change.diff");
        Assert.Equal(2, run.Exit);
        Assert.Empty(rig.ClaudeCalls());
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("stangent skills review", StringComparison.Ordinal));
    }

    [Fact]
    public void The_reviewer_searches_a_worktree_read_only_and_its_answer_is_checked()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--diff", "change.diff", "--max-cost", "0.3");
        Assert.Equal(0, run.Exit);
        var claude = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--tools Read,Grep,Glob", claude);
        Assert.Contains("--max-turns 20", claude);
        Assert.Contains("RULES-AND-CHANGE", rig.ClaudeStdin);
        var cwd = rig.Calls().Single(c => c.StartsWith("claude-cwd ", StringComparison.Ordinal))["claude-cwd ".Length..];
        Assert.NotEqual(rig.RealPath(repo), cwd);   // a throwaway worktree, not the repo folder
        Assert.Contains($"Read(/{cwd}/**)", claude);   // the rules follow it there
        Assert.False(Directory.Exists(cwd));   // and it is gone afterwards
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent skills review-check --usage ", StringComparison.Ordinal));
        Assert.Contains("checked\treview\t1 rule breaks found, 0 dropped by the code check.", run.Out);
        Assert.Single(Directory.GetFiles(Path.Combine(repo, ".stangent/skills/transcripts")));
    }
}
