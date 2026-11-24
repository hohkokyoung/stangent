using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Tickets.Skills;

namespace Stangent.Core.Tests;

/// <summary>D442, D443: <c>skills review</c> gathers the committed rule files and the change; <c>skills review-check</c> keeps a
/// finding only if its rule is quoted word for word from one rule file and its line is one the change adds holding the quoted
/// code; one retry, then the rest dropped and listed. No AI.</summary>
public sealed class SkillReviewTests : IDisposable
{
    readonly TempRepo repo = new();
    string Root => repo.Root;
    const string RuleText = "Controllers never touch the database directly; they go through a service such as SeriesService.";

    public SkillReviewTests()
    {
        Git("init", "-q");
        Git("config", "user.email", "t@example.com");
        Git("config", "user.name", "t");
        Put("src/Api/SeriesController.cs", "namespace Api;\npublic class SeriesController\n{\n    public Series Get(int id) => _service.Get(id);\n}\n");
        Put(".claude/skills/api/SKILL.md", $"---\nname: api\ndescription: \"Use when changing src/Api/: controllers\"\n---\n\n# Api\n\n1. {RuleText}\n   - `src/Api/SeriesController.cs:4`: `_service.Get(id)`\n");
        Put(".claude/skills/untracked/SKILL.md", "---\nname: untracked\ndescription: \"Use when changing anything\"\n---\n\n1. Never call Thread.Sleep anywhere in this repo at all.\n");
        Git("add", "src", ".claude/skills/api");
        Git("commit", "-q", "-m", "code");
    }

    public void Dispose() => repo.Dispose();

    void Put(string rel, string text)
    {
        var path = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    string Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output;
    }

    /// <summary>A change that adds a database call to the controller at new line 5, committed (the reviewer reads HEAD).</summary>
    string Change()
    {
        Put("src/Api/SeriesController.cs", "namespace Api;\npublic class SeriesController\n{\n    public Series Get(int id) => _service.Get(id);\n    public int Count() => _db.Series.Count();\n}\n");
        var diff = Git("diff");
        Git("commit", "-qam", "change");
        var path = Path.Combine(Root, ".git", "change.diff");   // outside the work tree, gone with the repo
        File.WriteAllText(path, diff);
        return path;
    }

    void Answer(params JsonObject[] findings) =>
        File.WriteAllText(Path.Combine(SkillReview.RunDir(Root), "output.json"), new JsonObject { ["findings"] = new JsonArray([.. findings.Select(f => f.DeepClone())]) }.ToJsonString());

    static JsonObject Finding(string rule, string at, string code) =>
        new() { ["rule"] = rule, ["at"] = at, ["code"] = code, ["why"] = "It queries the database from the controller." };

    [Fact]
    public void A_unified_diff_numbers_added_lines_on_the_new_side_and_leaves_deleted_files_out()
    {
        const string diff = "diff --git a/x.cs b/x.cs\n--- a/x.cs\n+++ b/x.cs\n@@ -10,3 +10,4 @@ class X\n context\n-old\n+new one\n+new two\n context\n"
            + "diff --git a/gone.cs b/gone.cs\n--- a/gone.cs\n+++ /dev/null\n@@ -1 +0,0 @@\n-bye\n";
        var file = Assert.Single(SkillReview.ParseDiff(diff));
        Assert.Equal("x.cs", file.Path);
        Assert.Equal(new Dictionary<int, string> { [11] = "new one", [12] = "new two" }, file.Added);
    }

    [Fact]
    public void A_stripped_blank_context_line_a_no_newline_mark_and_a_plus_plus_line_keep_the_numbering()
    {
        const string diff = "diff --git a/x.cs b/x.cs\r\n--- a/x.cs\r\n+++ b/x.cs\r\n@@ -1,4 +1,5 @@\r\n a\r\n\r\n+++counter;\r\n b\r\n-c\r\n\\ No newline at end of file\r\n+c2\r\n";
        var file = Assert.Single(SkillReview.ParseDiff(diff));
        Assert.Equal(new Dictionary<int, string> { [3] = "++counter;", [5] = "c2" }, file.Added);
    }

    [Fact]
    public void Review_counts_without_a_cost_choice_and_reads_only_tracked_rule_files()
    {
        var diff = Change();
        var (result, step) = SkillReview.Run(repo.Repo, diff, null);
        Assert.Null(step);
        Assert.Equal(1, (int)result["addedLines"]!);
        Assert.Equal([".claude/skills/api/SKILL.md"], result["ruleFiles"]!.AsArray().Select(r => (string)r!));
        Assert.Contains("skills-review-run.sh --diff", (string)result["next"]!);

        SkillReview.Run(repo.Repo, diff, "0.3");
        var input = File.ReadAllText(Path.Combine(SkillReview.RunDir(Root), "input.md"));
        Assert.Contains(RuleText, input);
        Assert.DoesNotContain("Thread.Sleep", input);   // an untracked skill isn't the team's rule
        Assert.Contains("+     5  " + "    public int Count() => _db.Series.Count();", input);
    }

    [Fact]
    public void Review_refuses_a_repo_with_no_rule_files()
    {
        var diff = Change();
        Git("rm", "-rq", ".claude/skills/api");
        Git("commit", "-qm", "no rules");
        Assert.Equal("no_rules", Assert.Throws<StangentException>(() => SkillReview.Run(repo.Repo, diff, "0.3")).Code);
    }

    [Fact]
    public void A_finding_with_a_made_up_rule_or_an_unchanged_line_is_retried_once_then_dropped()
    {
        SkillReview.Run(repo.Repo, Change(), "0.3");
        var lowercase = Finding("controllers never touch   the database directly", "src/Api/SeriesController.cs:5", "_db.Series.Count()");
        var madeUp = Finding("Controllers must log every request they handle.", "src/Api/SeriesController.cs:5", "_db.Series.Count()");
        var unchanged = Finding(RuleText, "src/Api/SeriesController.cs:4", "_service.Get(id)");
        var offByOne = Finding(RuleText, "src/Api/SeriesController.cs:6", "_db.Series.Count()");

        var wrongCode = Finding(RuleText, "src/Api/SeriesController.cs:5", "_service.Get(id)");
        Answer(lowercase, madeUp, unchanged, offByOne, wrongCode);
        var (first, retry) = SkillReview.Check(repo.Repo, null);
        Assert.Equal("retry", retry.Status);
        var problems = first["problems"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains(problems, p => p.StartsWith("finding 1: the rule isn't quoted", StringComparison.Ordinal));   // case matters: word for word
        Assert.Contains(problems, p => p.StartsWith("finding 2: the rule isn't quoted", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("line 4 of src/Api/SeriesController.cs isn't one the change adds", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("isn't one the change adds; the quoted code is at added line 5", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("finding 5: added line 5 doesn't hold the quoted code", StringComparison.Ordinal));

        var fixedGood = Finding("Controllers never touch   the database directly", "src/Api/SeriesController.cs:5", "_db.Series.Count()");
        Answer(fixedGood, madeUp);   // the retry keeps one bad finding
        var (final, done) = SkillReview.Check(repo.Repo, null);
        Assert.Equal("checked", done.Status);
        var kept = Assert.Single(final["findings"]!.AsArray());
        Assert.Equal(".claude/skills/api/SKILL.md", (string)kept!["ruleFile"]!);
        Assert.Equal("src/Api/SeriesController.cs:5", (string)kept["at"]!);
        Assert.Contains(final["dropped"]!.AsArray(), d => ((string)d!).StartsWith("finding 2", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(SkillReview.RunDir(Root), "findings.json")));
    }

    [Fact]
    public void No_findings_is_a_checked_run_and_an_answer_that_never_parses_fails_after_its_retry()
    {
        SkillReview.Run(repo.Repo, Change(), "0.3");
        Answer();
        var (clean, step) = SkillReview.Check(repo.Repo, null);
        Assert.Equal("checked", step.Status);
        Assert.Empty(clean["findings"]!.AsArray());

        SkillReview.Run(repo.Repo, Path.Combine(Root, ".git", "change.diff"), "0.3");
        File.WriteAllText(Path.Combine(SkillReview.RunDir(Root), "output.json"), "not json");
        Assert.Equal("retry", SkillReview.Check(repo.Repo, null).Step.Status);
        File.WriteAllText(Path.Combine(SkillReview.RunDir(Root), "output.json"), "{\"findings\": 3}");
        Assert.Equal("failed", SkillReview.Check(repo.Repo, null).Step.Status);
    }
}
