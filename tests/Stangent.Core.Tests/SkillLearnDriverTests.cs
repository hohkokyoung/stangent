namespace Stangent.Core.Tests;

/// <summary>D439's driver, <c>plugin/scripts/skills-learn-run.sh</c>: no cost choice, no call; with one, <c>skills learn</c> →
/// the learner (Read, Grep, Glob) in a throwaway worktree of HEAD, never the repo folder → <c>skills learn-check</c>.
/// Fake claude and stangent only (D112).</summary>
public sealed class SkillLearnDriverTests : IDisposable
{
    const string Driver = "plugin/scripts/skills-learn-run.sh";
    readonly DriverRig rig = new();
    readonly string repo;

    public SkillLearnDriverTests()
    {
        repo = rig.NewRepo("app", ("src/A.cs", "class A {}\n"), (".gitignore", ".stangent/\n"));
        Directory.CreateDirectory(Path.Combine(repo, ".stangent/skills/learn"));
        File.WriteAllText(Path.Combine(repo, ".stangent/skills/learn/input.md"), "FOLDERS-AND-FAMILIES");
        File.WriteAllText(Path.Combine(repo, ".stangent/secret-ticket.md"), "never seen");
    }

    public void Dispose() => rig.Dispose();

    void Fake()
    {
        var root = "/" + rig.RealPath(repo);
        var step = """{"ok":true,"result":{"status":"prepared","next":{"action":"learn","agent":"stangent-skill-learner","prompt":"Input: .stangent/skills/learn/input.md\nWrite your JSON to: .stangent/skills/learn/output.json","output":".stangent/skills/learn/output.json","schema":"skill-learner-output.v1.json","limits":{"root":"ROOT","tools":"Read,Grep,Glob","allowedTools":["Read(ROOT/**)"],"disallowedTools":["Read(ROOT/.stangent/**)"],"permissionMode":"dontAsk","maxTurns":80,"maxBudgetUsd":2}},"summary":"prepared"}}""".Replace("ROOT", root, StringComparison.Ordinal);
        const string done = """{"ok":true,"result":{"status":"checked","run":"checked","next":{"action":"none"},"summary":"3 rules in 2 skills written, 1 dropped."}}""";
        rig.Stangent($$"""
            "skills learn --max-cost "*) echo '{{step}}' ;;
            "skills learn-check --usage "*) echo '{{done}}' ;;
            """);
    }

    [Fact]
    public void No_cost_choice_makes_no_call()
    {
        if (OperatingSystem.IsWindows()) return;
        rig.Env["STANGENT_MAX_COST"] = "";
        Fake();
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver));
        Assert.Equal(2, run.Exit);
        Assert.Empty(rig.ClaudeCalls());
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("stangent skills learn", StringComparison.Ordinal));
    }

    [Fact]
    public void The_learner_searches_a_worktree_read_only_and_its_answer_is_checked()
    {
        if (OperatingSystem.IsWindows()) return;
        Fake();
        var run = rig.RunIn(repo, Path.Combine(DriverRig.RepoRoot, Driver), "--max-cost", "2");
        Assert.Equal(0, run.Exit);
        var claude = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--tools Read,Grep,Glob", claude);
        Assert.Contains("--max-turns 80", claude);
        Assert.Contains("FOLDERS-AND-FAMILIES", rig.ClaudeStdin);
        var cwd = rig.Calls().Single(c => c.StartsWith("claude-cwd ", StringComparison.Ordinal))["claude-cwd ".Length..];
        Assert.NotEqual(rig.RealPath(repo), cwd);   // a throwaway worktree, not the repo folder
        Assert.Contains($"Read(/{cwd}/**)", claude);   // the rules follow it there
        Assert.False(Directory.Exists(cwd));   // and it is gone afterwards
        Assert.Contains(rig.StangentCalls(), c => c.StartsWith("stangent skills learn-check --usage ", StringComparison.Ordinal));
        Assert.Contains("checked\tlearn\t3 rules in 2 skills written, 1 dropped.", run.Out);
        Assert.Single(Directory.GetFiles(Path.Combine(repo, ".stangent/skills/transcripts")));
    }
}
