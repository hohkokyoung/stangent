using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>Phase 6 layer 3 (D542 (2), D557): the PR review's AI standards check. No cap, no call (D126); the base's committed
/// rules, never the PR's own; the change split by folder; each part's answer checked by D443's code check with one retry;
/// the cap running out names the files left; the kept findings folded in as keyed line comments. No AI: the reviewer's
/// answers are written by the test.</summary>
public sealed class PrStandardsTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-prstd-").FullName;
    const string RuleText = "Controllers never touch the database directly; they go through a service such as SeriesService.";
    const string Skill = "---\nname: api\ndescription: \"Use when changing src/Api/\"\n---\n\n# Api\n\n1. " + RuleText + "\n";
    string baseSha = "";

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    string Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, $"git {string.Join(' ', args)}: {p.StandardError.ReadToEnd()}");
        return output;
    }

    void Write(string rel, string text)
    {
        var path = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    string Commit(string message)
    {
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=dev@example.com", "commit", "-q", "-m", message);
        return Stangent.Graph.Git.Head(root);
    }

    StangentRepo Base(string yaml = "version: 1\n", bool rules = true)
    {
        Git("init", "-q");
        Write("stangent.yaml", yaml);
        Write(".gitignore", ".stangent/\n");
        Write("src/Api/SeriesController.cs", "namespace Api;\npublic class SeriesController\n{\n    public Series Get(int id) => _service.Get(id);\n}\n");
        if (rules) Write(".claude/skills/api/SKILL.md", Skill);
        baseSha = Commit("base");
        return StangentRepo.Discover(root);
    }

    /// <summary>The PR: a database call added to the controller at new line 5, committed on a branch; the checkout goes back to
    /// the base (as a CI checkout of the target would be), so the linters say "not run" and run nothing.</summary>
    string Head(Action? more = null)
    {
        Git("checkout", "-q", "-b", "pr");
        Write("src/Api/SeriesController.cs", "namespace Api;\npublic class SeriesController\n{\n    public Series Get(int id) => _service.Get(id);\n    public int Count() => _db.Series.Count();\n}\n");
        more?.Invoke();
        var head = Commit("pr");
        Git("checkout", "-q", baseSha);
        return head;
    }

    JsonObject Review(StangentRepo repo, string? head, string? maxCost = null) =>
        PrReview.Run(repo, new CodeGraph { Commit = baseSha }, baseSha, head, new PrReview.Options(MaxCost: maxCost));

    static JsonObject Finding(string at, string code, string rule = RuleText) =>
        new() { ["rule"] = rule, ["at"] = at, ["code"] = code, ["why"] = "The controller reads the database itself." };

    void Answer(int part, params JsonObject[] findings) =>
        File.WriteAllText(Path.Combine(PrStandards.RunDir(root), $"part-{part}", "output.json"),
            new JsonObject { ["findings"] = new JsonArray([.. findings.Select(f => f.DeepClone())]) }.ToJsonString());

    static Usage Cost(double usd) => new("claude-sonnet-5-5", 1, 1000, 100, 0, 0, usd, 1000);

    /// <summary>D561 (3): with a cap, the change is explained before the rules are checked, under the same cap. These tests are
    /// about the rules check, so the explainer answers "nothing to explain" at no cost, and the rules reviewer's step is next.
    /// D574 changed this helper on purpose (the owner's "i want that second agent"): a blind second reader now comes between
    /// the explanation and the rules check, prepared by the next review; it too answers "no risk" at no cost, so with nothing
    /// to dispute no check runs and the rules reviewer's step is still next.</summary>
    void NothingToExplain(StangentRepo repo, string head, string? maxCost = null)
    {
        Nothing(repo, PrExplain.Explainer, "{\"changes\":[],\"risks\":[]}");
        Review(repo, head, maxCost);
        Nothing(repo, PrExplain.Reader, "{\"risks\":[]}");
    }

    void Nothing(StangentRepo repo, PrExplain.Role role, string answer)
    {
        for (var i = 0; i < 10; i++)
        {
            var state = JsonNode.Parse(File.ReadAllText(Path.Combine(PrExplain.RunDir(root, role), "state.json")))!;
            if ((bool)state["done"]!) return;
            File.WriteAllText(Path.Combine(PrExplain.RunDir(root, role), $"part-{state["current"]}", "output.json"), answer);
            PrExplain.Check(role, repo, null);
        }
    }

    [Fact]
    public void No_cost_limit_set_says_so_and_prepares_nothing()
    {
        var repo = Base();
        var head = Head();
        var r = Review(repo, head);
        Assert.False((bool)r["standards"]!["checked"]!);
        Assert.Equal("rules not checked by AI: no cost limit set (--max-cost, or review.maxCost in stangent.yaml)", (string)r["standards"]!["why"]!);
        Assert.Equal([".claude/skills/api/SKILL.md"], r["standards"]!["ruleFiles"]!.AsArray().Select(x => (string)x!));
        Assert.Null(r["next"]);
        Assert.False(Directory.Exists(PrStandards.RunDir(root)));
        Assert.Contains("rules not checked by AI: no cost limit set", PrReview.Markdown(r), StringComparison.Ordinal);
    }

    [Fact]
    public void No_committed_rule_files_is_skipped_and_said_whatever_the_cap()
    {
        var repo = Base(rules: false);
        var head = Head();
        var r = Review(repo, head, "1");
        Assert.StartsWith("rules not checked by AI: no committed rule files at the base", (string)r["standards"]!["why"]!, StringComparison.Ordinal);
        // D561 (3): the cap still explains the change; no rules reviewer's step.
        Assert.NotEqual("stangent-skill-reviewer", (string?)r["next"]?["agent"]);
    }

    [Fact]
    public void The_working_tree_is_not_checked_by_AI_the_reviewer_reads_a_commit()
    {
        var repo = Base();
        Write("src/Api/SeriesController.cs", "namespace Api;\npublic class SeriesController { public int Count() => _db.Series.Count(); }\n");
        var r = Review(repo, null, "1");
        Assert.StartsWith("rules not checked by AI: the reviewer reads a commit", (string)r["standards"]!["why"]!, StringComparison.Ordinal);
        Assert.Null(r["next"]);
    }

    [Fact]
    public void A_bad_cap_is_refused()
    {
        var repo = Base();
        var head = Head();
        var e = Assert.Throws<StangentException>(() => Review(repo, head, "lots"));
        Assert.Equal("usage", e.Code);
    }

    [Fact]
    public void The_config_cap_prepares_the_check_and_the_kept_findings_become_keyed_line_comments()
    {
        var repo = Base("version: 1\nreview:\n  maxCost: 0.5\n");
        var head = Head();

        // Prepared: the reviewer's step, for a worktree of the head, under the part's cap, once the change is explained (D561 (3)).
        Review(repo, head);
        NothingToExplain(repo, head);
        var r = Review(repo, head);
        Assert.False((bool)r["standards"]!["checked"]!);
        Assert.StartsWith("rules being checked by AI (part 1 of 1)", (string)r["standards"]!["why"]!, StringComparison.Ordinal);
        Assert.Equal(0.5, (double)r["standards"]!["cap"]!);
        var next = r["next"]!.AsObject();
        Assert.Equal("review", (string)next["action"]!);
        Assert.Equal("stangent-skill-reviewer", (string)next["agent"]!);
        Assert.Equal(head, (string)next["commit"]!);
        Assert.Equal(0.5, (double)next["limits"]!["maxBudgetUsd"]!);
        Assert.Contains("Input: .stangent/pr/standards/part-1/input.md", (string)next["prompt"]!, StringComparison.Ordinal);
        var input = File.ReadAllText(Path.Combine(PrStandards.RunDir(root), "part-1", "input.md"));
        Assert.Contains(RuleText, input, StringComparison.Ordinal);
        Assert.Contains("_db.Series.Count()", input, StringComparison.Ordinal);

        // A run already under way for the same change is picked up, never prepared again.
        var again = Review(repo, head);
        Assert.Equal("review", (string)again["next"]!["action"]!);

        // One good finding, one quoting no rule: the retry; then only the good one.
        Answer(1, Finding("src/Api/SeriesController.cs:5", "_db.Series.Count()"), Finding("src/Api/SeriesController.cs:5", "_db.Series.Count()", "Every controller must be sealed and have a summary comment."));
        var retry = PrStandards.Check(repo, Cost(0.04));
        Assert.Equal("retry", (string)retry["run"]!);
        Assert.Contains("Your previous attempt:", (string)retry["next"]!["prompt"]!, StringComparison.Ordinal);
        Assert.Equal(0.46, (double)retry["next"]!["limits"]!["maxBudgetUsd"]!, 3);
        Answer(1, Finding("src/Api/SeriesController.cs:5", "_db.Series.Count()"));
        var done = PrStandards.Check(repo, Cost(0.03));
        Assert.Equal("checked", (string)done["run"]!);
        Assert.Equal("none", (string)done["next"]!["action"]!);

        // The review of the same change folds the finding in: a line comment with a key, on the added line.
        var final = Review(repo, head);
        var std = final["standards"]!.AsObject();
        Assert.True((bool)std["checked"]!);
        Assert.Equal(1, (int)std["findings"]!);
        Assert.Equal(0.07, (double)std["costUsd"]!, 3);
        Assert.Null(final["next"]);
        var comment = Assert.Single(final["lineComments"]!.AsArray().OfType<JsonObject>(), c => (string)c["kind"]! == "standards");
        Assert.Equal("src/Api/SeriesController.cs:5", (string)comment["at"]!);
        Assert.StartsWith("standards:", (string)comment["key"]!, StringComparison.Ordinal);
        Assert.Contains(RuleText, (string)comment["body"]!, StringComparison.Ordinal);
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.Contains("Worst: a rule finding at `src/Api/SeriesController.cs:5`", (string)final["summary"]!, StringComparison.Ordinal);
        Assert.Contains("Rules checked by AI against the base's 1 rule file(s)", PrReview.Markdown(final), StringComparison.Ordinal);

        // The same change again: the same key (a re-post finds it, D555), and no new spending.
        var third = Review(repo, head);
        Assert.Equal((string)comment["key"]!, (string)third["lineComments"]!.AsArray().OfType<JsonObject>().Single(c => (string)c["kind"]! == "standards")["key"]!);
        Assert.Null(third["next"]);
    }

    [Fact]
    public void The_rules_are_the_bases_a_rule_the_PR_writes_itself_is_not_one()
    {
        var repo = Base();
        const string NewRule = "Every controller method must log its caller before doing anything else.";
        var head = Head(() => Write(".claude/skills/api/SKILL.md", Skill + "2. " + NewRule + "\n"));
        var r = Review(repo, head, "1");
        Answer(1, Finding("src/Api/SeriesController.cs:5", "_db.Series.Count()", NewRule));
        PrStandards.Check(repo, Cost(0.02));   // retry
        Answer(1, Finding("src/Api/SeriesController.cs:5", "_db.Series.Count()", NewRule));
        PrStandards.Check(repo, Cost(0.02));
        var final = Review(repo, head, "1");
        var std = final["standards"]!.AsObject();
        Assert.Equal(0, (int)std["findings"]!);
        Assert.Contains("the rule isn't quoted word for word from any rule file", (string)std["dropped"]![0]!, StringComparison.Ordinal);
        Assert.Equal([".claude/skills/api/SKILL.md"], std["rulesChanged"]!.AsArray().Select(x => (string)x!));
        Assert.Contains("checked against the base's words", (string)std["why"]!, StringComparison.Ordinal);
        Assert.Equal(r["standards"]!["rulesFrom"]!.ToString(), baseSha);
    }

    [Fact]
    public void A_big_change_is_split_by_folder_and_a_file_too_big_for_one_review_is_named()
    {
        static PrStandards.FileDiff F(string path, int chars) => new(path, new string('x', chars), true);
        var (parts, left) = PrStandards.Split(
            [F("b/one.cs", 30), F("a/one.cs", 20), F("a/two.cs", 20), F("c/huge.cs", 120), F("c/small.cs", 10), new("d/gone.cs", "", false)], 50);
        Assert.Equal([["a/one.cs", "a/two.cs"], ["b/one.cs"], ["c/small.cs"]], parts.Select(p => p.Select(f => f.Path).ToList()).ToList());
        var (file, why) = Assert.Single(left);
        Assert.Equal("c/huge.cs", file);
        Assert.Contains("120 characters; one review reads at most 50", why, StringComparison.Ordinal);
    }

    [Fact]
    public void Neighbouring_folders_share_a_part_while_they_fit()
    {
        static PrStandards.FileDiff F(string path, int chars) => new(path, new string('x', chars), true);
        var (parts, _) = PrStandards.Split([F("a/x.cs", 10), F("b/y.cs", 10), F("c/z.cs", 40)], 50);
        Assert.Equal([["a/x.cs", "b/y.cs"], ["c/z.cs"]], parts.Select(p => p.Select(f => f.Path).ToList()).ToList());
    }

    [Fact]
    public void When_the_cap_runs_out_the_files_of_the_parts_left_are_named()
    {
        var repo = Base();
        string Big(string ns)
        {
            var sb = new StringBuilder($"namespace {ns};\npublic class Big\n{{\n");
            for (var i = 0; i < 700; i++) sb.Append($"    public int Value{i:D4}() => {i} + 1000000 * {i} - 2;\n");
            return sb.Append("}\n").ToString();
        }
        var head = Head(() => { Write("src/One/Big.cs", Big("One")); Write("src/Two/Big.cs", Big("Two")); });
        var r = Review(repo, head, "0.1");
        Assert.Equal(2, (int)r["standards"]!["parts"]!);
        Answer(1);
        var after = PrStandards.Check(repo, Cost(0.12));   // part 1 spent more than the whole cap
        Assert.Equal("checked", (string)after["run"]!);
        var final = Review(repo, head, "0.1");
        var std = final["standards"]!.AsObject();
        Assert.True((bool)std["checked"]!);
        var notChecked = std["notChecked"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.NotEmpty(notChecked);
        Assert.All(notChecked, n => Assert.Contains("ran out before its part", (string)n["why"]!, StringComparison.Ordinal));
        Assert.Contains("file(s) not checked", (string)std["why"]!, StringComparison.Ordinal);
        Assert.Contains("2 parts by folder", (string)std["why"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void The_next_parts_budget_is_never_more_than_what_is_left()
    {
        // Bar 3, P10 (D559): part 1 spent $0.147535 of $0.60, part 2 was handed $0.4525 (rounded up), and the cost guard
        // stopped it as able to spend more than the $0.452465 left.
        var repo = Base();
        string Big(string ns)
        {
            var sb = new StringBuilder($"namespace {ns};\npublic class Big\n{{\n");
            for (var i = 0; i < 700; i++) sb.Append($"    public int Value{i:D4}() => {i} + 1000000 * {i} - 2;\n");
            return sb.Append("}\n").ToString();
        }
        var head = Head(() => { Write("src/One/Big.cs", Big("One")); Write("src/Two/Big.cs", Big("Two")); });
        Assert.Equal(2, (int)Review(repo, head, "0.6")["standards"]!["parts"]!);
        Answer(1);
        var next = PrStandards.Check(repo, Cost(0.147535));
        Assert.Equal("review", (string)next["next"]!["action"]!);
        var budget = (double)next["next"]!["limits"]!["maxBudgetUsd"]!;
        Assert.True(budget <= 0.6 - 0.147535, $"part 2 was handed ${budget}, more than the ${0.6 - 0.147535} left");
        Assert.Equal(0.4524, budget, 4);
    }

    [Fact]
    public void A_new_change_prepares_a_new_run()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        Answer(1);
        PrStandards.Check(repo, Cost(0.01));
        Assert.True((bool)Review(repo, head, "1")["standards"]!["checked"]!);
        Git("checkout", "-q", "pr");
        Write("src/Api/Other.cs", "namespace Api;\npublic class Other { public int N() => _db.Other.Count(); }\n");
        var head2 = Commit("more");
        Git("checkout", "-q", baseSha);
        var r = Review(repo, head2, "1");
        Assert.False((bool)r["standards"]!["checked"]!);
        Assert.Equal(head2, (string)r["next"]!["commit"]!);
    }

    [Fact]
    public void No_retry_once_the_cap_is_spent_the_check_is_the_last()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "0.1");
        Answer(1, Finding("src/Api/SeriesController.cs:5", "_db.Series.Count()", "Every controller must be sealed and have a summary comment."));
        var r = PrStandards.Check(repo, Cost(0.1));   // the whole cap: no money for a retry
        Assert.Equal("checked", (string)r["run"]!);
        var std = Review(repo, head, "0.1")["standards"]!.AsObject();
        Assert.Equal(0, (int)std["findings"]!);
        Assert.Single(std["dropped"]!.AsArray());
    }

    [Fact]
    public void A_cap_below_a_cent_is_refused()
    {
        var repo = Base();
        var head = Head();
        Assert.Equal("usage", Assert.Throws<StangentException>(() => Review(repo, head, "0.005")).Code);
    }

    [Fact]
    public void A_stopped_calls_cost_is_recorded_so_a_rerun_has_less_left()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "0.5");
        NothingToExplain(repo, head, "0.5");
        PrStandards.Record(repo, Cost(0.3));
        var again = Review(repo, head, "0.5");
        Assert.Equal(0.2, (double)again["next"]!["limits"]!["maxBudgetUsd"]!, 3);
    }

    [Fact]
    public void A_second_check_of_a_checked_part_keeps_it_checked()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        Answer(1, Finding("src/Api/SeriesController.cs:5", "_db.Series.Count()"));
        PrStandards.Check(repo, Cost(0.02));
        // The run's state as if a crash came between the part's check and the run's own save.
        var path = Path.Combine(PrStandards.RunDir(root), "state.json");
        var state = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        state["done"] = false;
        state["parts"]![0]!["result"] = "prepared";
        File.WriteAllText(path, state.ToJsonString());
        PrStandards.Check(repo, null);
        var std = Review(repo, head, "1")["standards"]!.AsObject();
        Assert.True((bool)std["checked"]!);
        Assert.Equal(1, (int)std["findings"]!);
    }

    [Fact]
    public void A_second_check_after_a_crash_still_counts_the_calls_cost()
    {
        // Fresh check (D561): a second call for a part already checked cost money; its usage was dropped.
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        NothingToExplain(repo, head, "1");
        Answer(1, Finding("src/Api/SeriesController.cs:5", "_db.Series.Count()"));
        PrStandards.Check(repo, Cost(0.02));
        var path = Path.Combine(PrStandards.RunDir(root), "state.json");
        var state = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        state["done"] = false;
        state["parts"]![0]!["result"] = "prepared";
        File.WriteAllText(path, state.ToJsonString());
        PrStandards.Check(repo, Cost(0.05));
        Assert.Equal(0.07, (double)Review(repo, head, "1")["standards"]!["costUsd"]!, 3);
    }

    [Fact]
    public void A_raised_cap_takes_up_the_parts_the_old_one_left()
    {
        var repo = Base();
        string Big(string ns)
        {
            var sb = new StringBuilder($"namespace {ns};\npublic class Big\n{{\n");
            for (var i = 0; i < 700; i++) sb.Append($"    public int Value{i:D4}() => {i} + 1000000 * {i} - 2;\n");
            return sb.Append("}\n").ToString();
        }
        var head = Head(() => { Write("src/One/Big.cs", Big("One")); Write("src/Two/Big.cs", Big("Two")); });
        Review(repo, head, "0.1");
        NothingToExplain(repo, head, "0.1");
        Answer(1);
        PrStandards.Check(repo, Cost(0.12));
        Assert.NotEmpty(Review(repo, head, "0.1")["standards"]!["notChecked"]!.AsArray());
        var raised = Review(repo, head, "1");
        Assert.Equal(2, (int)raised["next"]!["part"]!);
        Answer(2);
        PrStandards.Check(repo, Cost(0.05));
        var std = Review(repo, head, "1")["standards"]!.AsObject();
        Assert.Empty(std["notChecked"]!.AsArray());
        Assert.Equal(0.17, (double)std["costUsd"]!, 3);
    }
}
