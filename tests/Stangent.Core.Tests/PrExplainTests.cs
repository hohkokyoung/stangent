using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>D561 (1)–(3): the PR review's "what changed, before → after", written by an AI and checked by code. No cap, no call
/// (D126); the change read from both sides, numbered; every item cites a line the change adds or removes, else it is dropped
/// and said, with one retry; the explainer runs before the rules check, under the same cap. No AI: the explainer's answers
/// are written by the test.</summary>
public sealed class PrExplainTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-prexplain-").FullName;
    const string Skill = "---\nname: api\ndescription: \"Use when changing src/Api/\"\n---\n\n# Api\n\n1. Controllers never touch the database directly; they go through a service.\n";
    const string Controller = "namespace Api;\npublic class SeriesController\n{\n    public Series Get(int id) => _service.Get(id);\n    public int Count() => 0;\n}\n";
    string baseSha = "";

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    void Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, $"git {string.Join(' ', args)}: {p.StandardError.ReadToEnd()}");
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

    StangentRepo Base(bool rules = false)
    {
        Git("init", "-q");
        Write("stangent.yaml", "version: 1\n");
        Write(".gitignore", ".stangent/\n");
        Write("src/Api/SeriesController.cs", Controller);
        if (rules) Write(".claude/skills/api/SKILL.md", Skill);
        baseSha = Commit("base");
        return StangentRepo.Discover(root);
    }

    /// <summary>The PR: base line 5 (<c>Count() => 0</c>) replaced by new line 5 (a database count), committed on a branch;
    /// the checkout goes back to the base, as a CI checkout of the target would be.</summary>
    string Head(Action? more = null)
    {
        Git("checkout", "-q", "-b", "pr");
        Write("src/Api/SeriesController.cs", Controller.Replace("public int Count() => 0;", "public int Count() => _db.Series.Count();", StringComparison.Ordinal));
        more?.Invoke();
        var head = Commit("pr");
        Git("checkout", "-q", baseSha);
        return head;
    }

    JsonObject Review(StangentRepo repo, string? head, string? maxCost = null) =>
        PrReview.Run(repo, new CodeGraph { Commit = baseSha }, baseSha, head, new PrReview.Options(MaxCost: maxCost));

    static JsonObject Change(string before, string after, params string[] cites) =>
        new() { ["before"] = before, ["after"] = after, ["cites"] = new JsonArray([.. cites.Select(c => (JsonNode)c)]) };

    /// <summary>A risk as the v2 contract has it (D563 (2)): rated by impact, with who notices.</summary>
    static JsonObject Risk(string text, params string[] cites) =>
        new() { ["text"] = text, ["impact"] = "broken", ["who"] = "Users with a large library wait.", ["cites"] = new JsonArray([.. cites.Select(c => (JsonNode)c)]) };

    void Answer(int part, JsonObject[] changes, params JsonObject[] risks) =>
        File.WriteAllText(Path.Combine(PrExplain.RunDir(root), $"part-{part}", "output.json"),
            new JsonObject
            {
                ["changes"] = new JsonArray([.. changes.Select(c => c.DeepClone())]),
                ["risks"] = new JsonArray([.. risks.Select(r => r.DeepClone())]),
            }.ToJsonString());

    static Usage Cost(double usd) => new("claude-sonnet-5-5", 1, 1000, 100, 0, 0, usd, 1000);

    static string Big(string ns)
    {
        var sb = new StringBuilder($"namespace {ns};\npublic class Big\n{{\n");
        for (var i = 0; i < 700; i++) sb.Append($"    public int Value{i:D4}() => {i} + 1000000 * {i} - 2;\n");
        return sb.Append("}\n").ToString();
    }

    [Fact]
    public void No_cost_limit_set_says_not_explained_and_prepares_nothing()
    {
        var repo = Base();
        var head = Head();
        var r = Review(repo, head);
        Assert.False((bool)r["explain"]!["explained"]!);
        Assert.Equal("not explained: no cost limit set (--max-cost, or review.maxCost in stangent.yaml)", (string)r["explain"]!["why"]!);
        Assert.Null(r["next"]);
        Assert.False(Directory.Exists(PrExplain.RunDir(root)));
        var md = PrReview.Markdown(r);
        Assert.Contains("### What changed\n\nNot explained: no cost limit set", md, StringComparison.Ordinal);
    }

    [Fact]
    public void The_working_tree_is_not_explained_the_explainer_reads_a_commit()
    {
        var repo = Base();
        Write("src/Api/SeriesController.cs", Controller.Replace("=> 0;", "=> 1;", StringComparison.Ordinal));
        var r = Review(repo, null, "1");
        Assert.StartsWith("not explained: the explainer reads a commit", (string)r["explain"]!["why"]!, StringComparison.Ordinal);
        Assert.Null(r["next"]);
    }

    [Fact]
    public void With_a_cap_the_explainer_comes_before_the_rules_check_and_reads_both_sides_numbered()
    {
        var repo = Base(rules: true);
        var head = Head();
        var r = Review(repo, head, "1");
        var next = r["next"]!.AsObject();
        Assert.Equal("review", (string)next["action"]!);
        Assert.Equal(PrExplain.Agent, (string)next["agent"]!);
        Assert.Equal("explain-check", (string)next["check"]!);
        Assert.Equal(head, (string)next["commit"]!);
        Assert.Equal(PrExplain.PartUsd, (double)next["limits"]!["maxBudgetUsd"]!, 4);
        Assert.Contains("Input: .stangent/pr/explain/part-1/input.md", (string)next["prompt"]!, StringComparison.Ordinal);
        Assert.False((bool)r["explain"]!["explained"]!);
        Assert.StartsWith("being explained by AI (part 1 of 1)", (string)r["explain"]!["why"]!, StringComparison.Ordinal);
        // The rules check is prepared too, and waits for the explanation.
        Assert.StartsWith("rules being checked by AI", (string)r["standards"]!["why"]!, StringComparison.Ordinal);

        var input = File.ReadAllText(Path.Combine(PrExplain.RunDir(root), "part-1", "input.md"));
        Assert.Contains("# Instructions", input, StringComparison.Ordinal);
        Assert.Contains("-     5      public int Count() => 0;", input, StringComparison.Ordinal);   // removed: the base's number
        Assert.Contains("+     5      public int Count() => _db.Series.Count();", input, StringComparison.Ordinal);   // added: the head's
        Assert.Contains("change-explainer-output", input, StringComparison.Ordinal);
    }

    [Fact]
    public void An_item_citing_no_changed_line_is_dropped_and_said_after_one_retry()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        var good = Change("Asking for the series count always answered zero.", "It answers the number of series stored.", "src/Api/SeriesController.cs:5");
        var bad = Change("Getting a series by id read it from the service.", "It still does.", "src/Api/SeriesController.cs:4");
        Answer(1, [good, bad], Risk("A large library makes each count read the whole table.", "src/Api/SeriesController.cs:5"));
        var retry = PrExplain.Check(repo, Cost(0.03));
        Assert.Equal("retry", (string)retry["run"]!);
        Assert.Contains(retry["problems"]!.AsArray(), p => ((string)p!).Contains("change 2 cites no line the change adds or removes", StringComparison.Ordinal));
        Assert.Contains("Your previous attempt:", (string)retry["next"]!["prompt"]!, StringComparison.Ordinal);
        Assert.Equal("explain-check", (string)retry["next"]!["check"]!);

        Answer(1, [good, bad], Risk("A large library makes each count read the whole table.", "src/Api/SeriesController.cs:5"));
        var done = PrExplain.Check(repo, Cost(0.02));
        Assert.Equal("checked", (string)done["run"]!);
        Assert.Equal("none", (string)done["next"]!["action"]!);

        var final = Review(repo, head, "1");
        var ex = final["explain"]!.AsObject();
        Assert.True((bool)ex["explained"]!);
        var kept = Assert.Single(ex["changes"]!.AsArray());
        Assert.Equal("It answers the number of series stored.", (string)kept!["after"]!);
        Assert.Single(ex["risks"]!.AsArray());
        Assert.Contains("cites no line the change adds or removes", (string)Assert.Single(ex["dropped"]!.AsArray())!, StringComparison.Ordinal);
        Assert.Equal(0.05, (double)ex["costUsd"]!, 3);
        // D564 (1): the cost stays in the JSON, never in the review's words.
        Assert.DoesNotContain("$", (string)ex["why"]!, StringComparison.Ordinal);
        // D574 changed this on purpose (the owner's "i want that second agent"): once explained, the blind second reader is
        // next, not nothing.
        Assert.Equal(PrExplain.Reader.Agent, (string?)final["next"]?["agent"]);

        var md = PrReview.Markdown(final);
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        // D571 changed this on purpose (the owner's "Yes, all as links"): every cited line, grouped by file.
        Assert.Contains("| Asking for the series count always answered zero. | It answers the number of series stored. | `SeriesController.cs` 5 |", md, StringComparison.Ordinal);
        // Each cite's side of the diff, for the links when posted: line 5 is added (head side).
        Assert.Equal("R", (string?)final["citeSides"]!["src/Api/SeriesController.cs:5"]);
        Assert.Contains("every sentence tied to a changed line", md, StringComparison.Ordinal);
        Assert.Contains("1 dropped", md, StringComparison.Ordinal);
        Assert.Contains("| A large library makes each count read the whole table. |", md, StringComparison.Ordinal);
        Assert.Contains("the AI's reading", md, StringComparison.Ordinal);
        Assert.True(md.IndexOf("### What changed", StringComparison.Ordinal) < md.IndexOf("### What could break", StringComparison.Ordinal));
    }

    [Fact]
    public void A_cite_not_on_a_changed_line_is_trimmed_from_an_item_that_has_one()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        Answer(1, [Change("Zero.", "The stored count.", "src/Api/SeriesController.cs:5", "src/Api/SeriesController.cs:2")]);
        Assert.Equal("checked", (string)PrExplain.Check(repo, Cost(0.01))["run"]!);
        var kept = Assert.Single(Review(repo, head, "1")["explain"]!["changes"]!.AsArray());
        Assert.Equal(["src/Api/SeriesController.cs:5"], kept!["cites"]!.AsArray().Select(c => (string)c!));
    }

    [Fact]
    public void A_removed_line_is_cited_by_its_base_side_number()
    {
        var repo = Base();
        // The base's lines 4 and 5 go; nothing is added in their place, so line 4 exists only on the base side.
        var head = Head(() => Write("src/Api/SeriesController.cs", "namespace Api;\npublic class SeriesController\n{\n}\n"));
        Review(repo, head, "1");
        Answer(1, [Change("You could get a series by id here.", "That way is gone.", "src/Api/SeriesController.cs:4")]);
        Assert.Equal("checked", (string)PrExplain.Check(repo, Cost(0.01))["run"]!);
        Assert.Single(Review(repo, head, "1")["explain"]!["changes"]!.AsArray());
    }

    [Fact]
    public void A_deleted_file_is_explained_too()
    {
        var repo = Base();
        Write("src/Api/Old.cs", "namespace Api;\npublic class Old { }\n");
        baseSha = Commit("old");
        var head = Head(() => File.Delete(Path.Combine(root, "src/Api/Old.cs")));
        Review(repo, head, "1");
        var input = File.ReadAllText(Path.Combine(PrExplain.RunDir(root), "part-1", "input.md"));
        Assert.Contains("`src/Api/Old.cs` (deleted)", input, StringComparison.Ordinal);
        Answer(1, [Change("Old existed.", "It's removed.", "src/Api/Old.cs:2")]);
        Assert.Equal("checked", (string)PrExplain.Check(repo, Cost(0.01))["run"]!);
        Assert.Single(Review(repo, head, "1")["explain"]!["changes"]!.AsArray());
    }

    [Fact]
    public void An_answer_that_never_parses_fails_its_part_and_the_review_says_so()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        File.WriteAllText(Path.Combine(PrExplain.RunDir(root), "part-1", "output.json"), "{\"changes\": [{\"before\": \"x\"}]}");
        Assert.Equal("retry", (string)PrExplain.Check(repo, Cost(0.01))["run"]!);
        File.WriteAllText(Path.Combine(PrExplain.RunDir(root), "part-1", "output.json"), "not json");
        Assert.Equal("failed", (string)PrExplain.Check(repo, Cost(0.01))["run"]!);
        var ex = Review(repo, head, "1")["explain"]!.AsObject();
        Assert.False((bool)ex["explained"]!);
        Assert.StartsWith("not explained: the explainer gave no usable answer", (string)ex["why"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void The_explanation_and_the_rules_check_share_one_cap()
    {
        var repo = Base(rules: true);
        var head = Head();
        Review(repo, head, "0.5");
        Answer(1, [Change("Zero.", "The stored count.", "src/Api/SeriesController.cs:5")]);
        PrExplain.Check(repo, Cost(0.3));
        // D574 changed this on purpose (the owner's "i want that second agent"): the blind second reader comes before the
        // rules check; here it names no risk at no cost, so nothing is disputed and no check runs.
        Review(repo, head, "0.5");
        File.WriteAllText(Path.Combine(PrExplain.RunDir(root, PrExplain.Reader), "part-1", "output.json"), "{\"risks\":[]}");
        PrExplain.Check(PrExplain.Reader, repo, null);
        // The next review hands the rules reviewer what's left of the one cap.
        var r = Review(repo, head, "0.5");
        var next = r["next"]!.AsObject();
        Assert.Equal("stangent-skill-reviewer", (string)next["agent"]!);
        Assert.Equal(0.2, (double)next["limits"]!["maxBudgetUsd"]!, 4);
        Assert.Null(next["check"]);   // the rules reviewer's check is the default, `pr review-check`
    }

    [Fact]
    public void When_the_cap_runs_out_the_files_left_are_named()
    {
        var repo = Base();
        var head = Head(() => { Write("src/One/Big.cs", Big("One")); Write("src/Two/Big.cs", Big("Two")); });
        var r = Review(repo, head, "0.1");
        Assert.True((int)r["explain"]!["parts"]! >= 2);
        Answer(1, [Change("Zero.", "The stored count.", "src/Api/SeriesController.cs:5")]);
        var after = PrExplain.Check(repo, Cost(0.12));
        Assert.Equal("checked", (string)after["run"]!);
        var ex = Review(repo, head, "0.1")["explain"]!.AsObject();
        Assert.True((bool)ex["explained"]!);
        var left = ex["notExplained"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.NotEmpty(left);
        Assert.All(left, n => Assert.Contains("ran out before its part", (string)n["why"]!, StringComparison.Ordinal));
        Assert.Contains("not explained", PrReview.Markdown(Review(repo, head, "0.1")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_stopped_calls_cost_is_recorded_so_a_rerun_has_less_left()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "0.5");
        PrExplain.Record(repo, Cost(0.25));
        Assert.Equal(0.05, (double)Review(repo, head, "0.5")["next"]!["limits"]!["maxBudgetUsd"]!, 4);
    }

    [Fact]
    public void Under_way_the_review_says_so_in_plain_words()
    {
        var repo = Base();
        var head = Head();
        var md = PrReview.Markdown(Review(repo, head, "1"));
        Assert.Contains("### What changed\n\nNot explained yet: the AI's explanation was still under way (part 1 of 1)", md, StringComparison.Ordinal);
        Assert.DoesNotContain("plugin/scripts", md[..md.IndexOf(PrReview.HowMade, StringComparison.Ordinal)], StringComparison.Ordinal);
    }

    [Fact]
    public void Less_than_a_cent_left_hands_out_no_step_and_says_the_cap_ran_out()
    {
        // Fresh check (D561): a call's cost floors at a cent, so a step handed out with less left would overshoot the cap.
        var repo = Base();
        var head = Head();
        Review(repo, head, "0.3");
        PrExplain.Record(repo, Cost(0.295));
        var r = Review(repo, head, "0.3");
        Assert.Null(r["next"]);
        var ex = r["explain"]!.AsObject();
        Assert.Contains("ran out", (string)ex["notExplained"]![0]!["why"]!, StringComparison.Ordinal);
        Assert.Contains("the cap ($0.3) ran out", (string)ex["why"]!, StringComparison.Ordinal);
        Assert.DoesNotContain("no usable answer", (string)ex["why"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rules_check_hands_out_no_step_when_the_explanation_left_less_than_a_cent()
    {
        var repo = Base(rules: true);
        var head = Head();
        Review(repo, head, "0.5");
        Answer(1, [Change("Zero.", "The stored count.", "src/Api/SeriesController.cs:5")]);
        PrExplain.Check(repo, Cost(0.495));
        var r = Review(repo, head, "0.5");
        Assert.Null(r["next"]);
        var std = r["standards"]!.AsObject();
        Assert.Contains("ran out", (string)std["notChecked"]![0]!["why"]!, StringComparison.Ordinal);
        Assert.Contains("the cap ($0.5) ran out", (string)std["why"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_check_after_a_crash_still_counts_the_calls_cost()
    {
        // Fresh check (D561): the part saved as checked, the run's own save lost; the driver runs the part again and pays.
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        Answer(1, [Change("Zero.", "The stored count.", "src/Api/SeriesController.cs:5")]);
        PrExplain.Check(repo, Cost(0.02));
        var path = Path.Combine(PrExplain.RunDir(root), "state.json");
        var state = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        state["done"] = false;
        state["step"] = "prepared";
        state["parts"]![0]!["result"] = "prepared";
        File.WriteAllText(path, state.ToJsonString());
        PrExplain.Check(repo, Cost(0.05));
        var ex = Review(repo, head, "1")["explain"]!.AsObject();
        Assert.True((bool)ex["explained"]!);
        Assert.Equal(0.07, (double)ex["costUsd"]!, 3);
    }

    [Fact]
    public void The_change_is_read_from_both_sides()
    {
        const string diff = """
            diff --git a/x.cs b/y.cs
            similarity index 80%
            rename from x.cs
            rename to y.cs
            --- a/x.cs
            +++ b/y.cs
            @@ -3,3 +3,4 @@ class X
             keep
            -gone
            +came
            +also
             tail
            diff --git a/z.cs b/z.cs
            deleted file mode 100644
            --- a/z.cs
            +++ /dev/null
            @@ -1,2 +0,0 @@
            -one
            -two
            """;
        var files = PrExplain.Parse(diff);
        Assert.Equal(["y.cs", "z.cs"], files.Select(f => f.Path));
        Assert.Equal("x.cs", files[0].OldPath);
        Assert.Equal(new Dictionary<int, string> { [4] = "came", [5] = "also" }, files[0].Added);
        Assert.Equal(new Dictionary<int, string> { [4] = "gone" }, files[0].Removed);
        Assert.True(files[1].Deleted);
        Assert.Equal(new Dictionary<int, string> { [1] = "one", [2] = "two" }, files[1].Removed);
    }
    [Fact]
    public void A_risk_with_no_impact_rating_gets_a_retry()
    {
        // D563 (2): v2 rates every risk; a missing rating is a broken answer, not a risk shown unranked.
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        var unrated = Risk("A large library makes each count read the whole table.", "src/Api/SeriesController.cs:5");
        unrated.Remove("impact");
        Answer(1, [Change("Zero.", "The stored count.", "src/Api/SeriesController.cs:5")], unrated);
        var retry = PrExplain.Check(repo, Cost(0.01));
        Assert.Equal("retry", (string)retry["run"]!);
        Assert.Contains(retry["problems"]!.AsArray(), p => ((string)p!).Contains("impact", StringComparison.Ordinal));
    }

    [Fact]
    public void Each_risks_impact_and_who_are_kept_in_the_review()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        var risk = Risk("A large library makes each count read the whole table.", "src/Api/SeriesController.cs:5");
        risk["impact"] = "data";
        risk["who"] = "Operators   see\n wrong totals.";
        Answer(1, [Change("Zero.", "The stored count.", "src/Api/SeriesController.cs:5")], risk);
        Assert.Equal("checked", (string)PrExplain.Check(repo, Cost(0.01))["run"]!);
        var r = Review(repo, head, "1");
        var kept = Assert.Single(r["explain"]!["risks"]!.AsArray())!;
        Assert.Equal("data", (string)kept["impact"]!);
        Assert.Equal("Operators see wrong totals.", (string)kept["who"]!);
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        // D571 changed this on purpose (the owner's "Yes, all as links"): every cited line, grouped by file.
        Assert.Contains("| 🔴 | A large library makes each count read the whole table. | Operators see wrong totals. | `SeriesController.cs` 5 |", PrReview.Markdown(r), StringComparison.Ordinal);
    }

    [Fact]
    public void A_run_made_to_the_first_contract_is_prepared_again_never_folded()
    {
        // D563 (2): a v1 run's risks have no rating; its key (no contract in it) never matches, so the change is explained again.
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        Answer(1, [Change("Zero.", "The stored count.", "src/Api/SeriesController.cs:5")]);
        Assert.Equal("checked", (string)PrExplain.Check(repo, Cost(0.01))["run"]!);
        var path = Path.Combine(PrExplain.RunDir(root), "state.json");
        var state = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var diff = File.ReadAllText(Path.Combine(PrExplain.RunDir(root), "change.diff"));
        state["key"] = CanonicalJson.Hash(string.Join('\0', [baseSha, head, diff]));
        File.WriteAllText(path, state.ToJsonString());

        var r = Review(repo, head, "1");
        Assert.False((bool)r["explain"]!["explained"]!);
        Assert.StartsWith("being explained by AI (part 1 of 1)", (string)r["explain"]!["why"]!, StringComparison.Ordinal);
        Assert.Equal(PrExplain.Agent, (string)r["next"]!["agent"]!);
        Assert.False(File.Exists(Path.Combine(PrExplain.RunDir(root), "part-1", "result.json")));
    }

    // ---- the PM's rulings checked (D564 (3), D567) ---------------------------------------------------------------------------

    /// <summary>A truth map whose rulings link to the controller the PR changes: one ruled (the rule), one unruled and one kept
    /// with no PM words (neither is a rule to check against).</summary>
    void Rulings()
    {
        static JsonObject Entry(string? quote, string? ruling, string? statement = null) => new()
        {
            ["key"] = new JsonObject { ["section"] = "S-0003", ["quote"] = quote }, ["ruling"] = ruling, ["statement"] = statement, ["standing"] = "ruled",
            ["link"] = new JsonObject { ["kind"] = "file", ["id"] = "src/Api/SeriesController.cs", ["title"] = "SeriesController.cs" },
        };
        Write("specs/fsd/doc/truth-map.json", new JsonObject
        {
            ["doc"] = "doc",
            ["sections"] = new JsonArray(new JsonObject
            {
                ["entries"] = new JsonArray(
                    // Changed with the owner's yes (2026-12-02, D567's fresh check): a "code-right" ruling's quote is the document's
                    // rejected words, never a rule; "fsd-right" keeps the document's words as the rule.
                    Entry("Counting series never reads the database; the count is kept in memory.", "fsd-right"),
                    Entry("The series list is sorted by name.", null),
                    Entry(null, "keep")),
            }),
            ["undocumented"] = new JsonArray(),
        }.ToJsonString());
    }

    void AnswerRules(int part, params JsonObject[] rules) =>
        File.WriteAllText(Path.Combine(PrExplain.RunDir(root), $"part-{part}", "output.json"),
            new JsonObject
            {
                ["changes"] = new JsonArray(Change("Asking for the series count always answered zero.", "It counts the series in the database.", "src/Api/SeriesController.cs:5")),
                ["risks"] = new JsonArray(),
                ["rules"] = new JsonArray([.. rules.Select(r => r.DeepClone())]),
            }.ToJsonString());

    static JsonObject Against(string rule, string quote, string text, params string[] cites) =>
        new() { ["rule"] = rule, ["quote"] = quote, ["text"] = text, ["cites"] = new JsonArray([.. cites.Select(c => (JsonNode)c)]) };

    [Fact]
    public void The_pms_rulings_the_change_touches_go_into_the_explainers_input_and_only_ruled_ones()
    {
        var repo = Base();
        Rulings();
        Commit("rulings");
        baseSha = Stangent.Graph.Git.Head(root);
        var head = Head();
        Review(repo, head, "1");
        var input = File.ReadAllText(Path.Combine(PrExplain.RunDir(root), "part-1", "input.md"));
        Assert.Contains("# The PM's rules this change touches", input, StringComparison.Ordinal);
        Assert.Contains("R1", input, StringComparison.Ordinal);
        Assert.Contains("Counting series never reads the database; the count is kept in memory.", input, StringComparison.Ordinal);
        Assert.DoesNotContain("sorted by name", input, StringComparison.Ordinal);
        Assert.Contains("change-explainer-output:v3", input, StringComparison.Ordinal);
    }

    [Fact]
    public void Going_against_a_rule_is_kept_only_quoting_it_word_for_word_on_a_changed_line_and_comes_first()
    {
        var repo = Base();
        Rulings();
        Commit("rulings");
        baseSha = Stangent.Graph.Git.Head(root);
        var head = Head();
        Review(repo, head, "1");
        var good = Against("R1", "never reads the database", "The count now reads the database on every call.", "src/Api/SeriesController.cs:5");
        var paraphrase = Against("R1", "doesn't use the database", "Same, in other words.", "src/Api/SeriesController.cs:5");
        var unknown = Against("R9", "never reads the database", "A rule it wasn't given.", "src/Api/SeriesController.cs:5");
        var offLine = Against("R1", "the count is kept in memory", "Cites an unchanged line.", "src/Api/SeriesController.cs:4");
        AnswerRules(1, good, paraphrase, unknown, offLine);
        var retry = PrExplain.Check(repo, Cost(0.03));
        Assert.Equal("retry", (string)retry["run"]!);
        var problems = retry["problems"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains(problems, p => p.Contains("rule 2", StringComparison.Ordinal) && p.Contains("word for word", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("rule 3", StringComparison.Ordinal) && p.Contains("R9", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("rule 4", StringComparison.Ordinal) && p.Contains("cites no line", StringComparison.Ordinal));
        AnswerRules(1, good, paraphrase, unknown, offLine);
        Assert.Equal("checked", (string)PrExplain.Check(repo, Cost(0.02))["run"]!);

        var final = Review(repo, head, "1");
        var kept = Assert.IsType<JsonObject>(Assert.Single(final["explain"]!["rules"]!.AsArray()));
        Assert.Equal("never reads the database", (string?)kept["quote"]);
        Assert.Equal("Counting series never reads the database; the count is kept in memory.", (string?)kept["rule"]);
        Assert.Equal("S-0003", (string?)kept["section"]);
        Assert.Equal(3, final["explain"]!["dropped"]!.AsArray().Count);

        // D567: first in What could break, and the worst in the top line.
        var md = PrReview.Markdown(final);
        var section = md[md.IndexOf("### What could break", StringComparison.Ordinal)..];
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.StartsWith("### What could break\n\n| | Risk | Who notices | Where |\n|---|---|---|---|\n| ⚖️ | Goes against the PM's rule \"Counting series never reads the database; the count is kept in memory.\"", section, StringComparison.Ordinal);
        Assert.Contains("Worst: ⚖️ goes against the PM's rule", (string)final["summary"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_ruling_touched_the_input_says_so()
    {
        var repo = Base();
        var head = Head();
        Review(repo, head, "1");
        var input = File.ReadAllText(Path.Combine(PrExplain.RunDir(root), "part-1", "input.md"));
        Assert.Contains("No ruling of the PM's touches this change: leave `rules` empty.", input, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rule_is_the_pms_own_words_else_the_documents_words_the_pm_kept()
    {
        static JsonObject Item(string? quote, string? ruling, string? pm = null) =>
            new() { ["quote"] = quote, ["ruling"] = ruling, ["pmWords"] = pm, ["section"] = "S-1", ["doc"] = "doc" };
        var rules = PrReview.Rules(new JsonObject
        {
            ["items"] = new JsonArray(
                Item("Old words.", "restated", "Finished downloads stay in the queue for 30 days."),
                Item("A new password must be at least 8 characters long.", "fsd-right"),
                Item("The document was wrong here.", "fsd-wrong"),
                Item("Shows scrobbling status.", "keep"),
                Item("Not ruled yet.", null),
                Item("A new password must be at least 8 characters long.", "code-right")),
        });
        Assert.Equal(["Finished downloads stay in the queue for 30 days.", "A new password must be at least 8 characters long."], rules.Select(r => r.Text));
        Assert.Equal(["R1", "R2"], rules.Select(r => r.Id));
    }

    // ---- the fresh check's findings on the PM's rules (D61, 2026-12-02) -----------------------------------------------------

    [Fact]
    public void A_rule_quote_is_whole_words_and_at_least_three_of_them()
    {
        var repo = Base();
        Rulings();
        Commit("rulings");
        baseSha = Stangent.Graph.Git.Head(root);
        var head = Head();
        Review(repo, head, "1");
        var tooShort = Against("R1", "the database", "Two words only.", "src/Api/SeriesController.cs:5");
        var midWord = Against("R1", "ver reads the", "Starts inside a word.", "src/Api/SeriesController.cs:5");
        AnswerRules(1, tooShort, midWord);
        var problems = PrExplain.Check(repo, Cost(0.03))["problems"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains(problems, p => p.Contains("rule 1", StringComparison.Ordinal) && p.Contains("at least three words", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("rule 2", StringComparison.Ordinal) && p.Contains("word for word", StringComparison.Ordinal));
        AnswerRules(1, tooShort, midWord);
        PrExplain.Check(repo, Cost(0.02));
        var ex = Review(repo, head, "1")["explain"]!;
        Assert.Empty(ex["rules"]!.AsArray());
        // The run's own line says they were dropped by the check, not that they cited no changed line (they did).
        Assert.Contains("2 dropped by the code check", (string)ex["why"]!, StringComparison.Ordinal);
        Assert.DoesNotContain("no changed line cited", (string)ex["why"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void At_most_twenty_rules_are_given_to_the_explainer()
    {
        var items = new JsonArray([.. Enumerable.Range(1, 25).Select(i => (JsonNode)new JsonObject
        {
            ["quote"] = $"Rule number {i} holds for every series.", ["ruling"] = "fsd-right", ["section"] = $"S-{i}", ["doc"] = "doc",
        })]);
        Assert.Equal(PrReview.MaxRules, PrReview.Rules(new JsonObject { ["items"] = items }).Count);
        Assert.Equal(20, PrReview.MaxRules);
    }
}
