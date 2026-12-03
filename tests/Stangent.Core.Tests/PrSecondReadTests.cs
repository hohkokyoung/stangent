using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>D574: a blind second reader writes its own risks on the explainer's input, never seeing the explainer's answer;
/// code compares the two lists by the changed lines they cite; a "prove it" check answers each disputed risk (one reader only,
/// or rated differently) as confirmed, wrong or can't tell, each quote checked word for word at its line. One cap for every
/// step. No AI: the answers are written by the test.</summary>
public sealed class PrSecondReadTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-prsecond-").FullName;
    const string Controller = "namespace Api;\npublic class SeriesController\n{\n    public Series Get(int id) => _service.Get(id);\n    public int Count() => 0;\n}\n";
    const string Orders = "namespace Api;\npublic class Orders\n{\n    public void Save(Order o)\n    {\n        _db.Orders.Add(o);\n    }\n\n\n\n\n\n    public void Delete(int id)\n    {\n        _db.Orders.Remove(id);\n    }\n}\n";
    const string Count = "src/Api/SeriesController.cs:5", Save = "src/Api/Orders.cs:6", Delete = "src/Api/Orders.cs:15";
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

    /// <summary>The base, and the PR: <c>Count()</c>'s line 5 replaced (base line 5 removed, head line 5 added) and a new
    /// file of orders (every line added).</summary>
    (StangentRepo Repo, string Head) Change(bool rules = false)
    {
        Git("init", "-q");
        Write("stangent.yaml", "version: 1\n");
        Write(".gitignore", ".stangent/\n");
        if (rules) Write(".claude/skills/api/SKILL.md", "---\nname: api\ndescription: \"Use when changing src/Api/\"\n---\n\n# Api\n\n1. Controllers go through a service.\n");
        Write("src/Api/SeriesController.cs", Controller);
        baseSha = Commit("base");
        Git("checkout", "-q", "-b", "pr");
        Write("src/Api/SeriesController.cs", Controller.Replace("public int Count() => 0;", "public int Count() => _db.Series.Count();", StringComparison.Ordinal));
        Write("src/Api/Orders.cs", Orders);
        var head = Commit("pr");
        Git("checkout", "-q", baseSha);
        return (StangentRepo.Discover(root), head);
    }

    JsonObject Review(StangentRepo repo, string head, string maxCost = "1") =>
        PrReview.Run(repo, new CodeGraph { Commit = baseSha }, baseSha, head, new PrReview.Options(MaxCost: maxCost));

    static JsonObject Risk(string text, string impact, params string[] cites) =>
        new() { ["text"] = text, ["impact"] = impact, ["who"] = "Users notice.", ["cites"] = new JsonArray([.. cites.Select(c => (JsonNode)c)]) };

    void Output(PrExplain.Role role, JsonObject answer, int part = 1) =>
        File.WriteAllText(Path.Combine(PrExplain.RunDir(root, role), $"part-{part}", "output.json"), answer.ToJsonString());

    static JsonObject Risks(params JsonObject[] risks) => new() { ["risks"] = new JsonArray([.. risks.Select(r => r.DeepClone())]) };

    static Usage Cost(double usd) => new("claude-sonnet-5-5", 1, 1000, 100, 0, 0, usd, 1000);

    /// <summary>The explainer answers with <paramref name="risks"/>, and the next review prepares the second reader.</summary>
    JsonObject Explained(StangentRepo repo, string head, string cap, double cost, params JsonObject[] risks)
    {
        Review(repo, head, cap);
        var answer = Risks(risks);
        answer["changes"] = new JsonArray(new JsonObject { ["before"] = "Zero.", ["after"] = "The stored count.", ["cites"] = new JsonArray(Count) });
        Output(PrExplain.Explainer, answer);
        Assert.Equal("checked", (string)PrExplain.Check(repo, Cost(cost))["run"]!);
        return Review(repo, head, cap);
    }

    JsonObject Read(StangentRepo repo, string head, string cap, double cost, params JsonObject[] risks)
    {
        Output(PrExplain.Reader, Risks(risks));
        Assert.Equal("checked", (string)PrExplain.Check(PrExplain.Reader, repo, Cost(cost))["run"]!);
        return Review(repo, head, cap);
    }

    static JsonObject Verdict(string risk, string verdict, string why, string? impact = null, params (string At, string Text)[] quotes)
    {
        var v = new JsonObject
        {
            ["risk"] = risk, ["verdict"] = verdict, ["why"] = why,
            ["quotes"] = new JsonArray([.. quotes.Select(q => (JsonNode)new JsonObject { ["at"] = q.At, ["text"] = q.Text })]),
        };
        if (impact is not null) v["impact"] = impact;
        return v;
    }

    static JsonObject Verdicts(params JsonObject[] verdicts) => new() { ["verdicts"] = new JsonArray([.. verdicts.Select(v => v.DeepClone())]) };

    // ---- comparing, by code -------------------------------------------------------------------------------------------------

    [Fact]
    public void Two_risks_on_lines_near_each_other_are_one_found_by_both_and_far_ones_stay_apart()
    {
        // D574's fix attempt changed this test on purpose (the owner's "Check agreed 🔴/🟠 too"): A was rated broken by both,
        // which no longer skips the check; A is now cosmetic, which still does.
        var first = new List<JsonObject> { Risk("A", "cosmetic", "f.cs:5"), Risk("B", "data", "f.cs:40"), Risk("E", "broken", "f.cs:60") };
        var second = new List<JsonObject> { Risk("A2", "cosmetic", "f.cs:7"), Risk("C", "cosmetic", "g.cs:3"), Risk("B2", "cosmetic", "f.cs:41"), Risk("F", "broken", "f.cs:64") };
        var pairs = PrRisks.Compare(first, second);
        // A and A2 cite lines two apart, the same rating: found by both, nothing to check.
        Assert.Equal("A2", (string)pairs[0].Second!["text"]!);
        Assert.False(pairs[0].Disputed);
        Assert.Null(pairs[0].Id);
        // B and B2: found by both, rated differently (any difference, the owner's pick): checked.
        Assert.Equal("B2", (string)pairs[1].Second!["text"]!);
        Assert.Equal("P1", pairs[1].Id);
        // E (line 60) and F (line 64) are four lines apart: two risks, each named by one reader.
        Assert.Null(pairs[2].Second);
        Assert.Equal("P2", pairs[2].Id);
        Assert.Equal(["C", "F"], pairs.Skip(3).Select(p => (string)p.Second!["text"]!));
        Assert.Equal(["P3", "P4"], pairs.Skip(3).Select(p => p.Id));
        // The checker gets the words and every line either named, never who named it or how it was rated.
        var disputed = PrRisks.Disputed(pairs);
        Assert.Equal(["f.cs:40", "f.cs:41"], disputed[0].Cites);
    }

    [Fact]
    public void Each_risk_pairs_once_the_closest_first()
    {
        var first = new List<JsonObject> { Risk("A", "broken", "f.cs:6"), Risk("B", "broken", "f.cs:5") };
        var second = new List<JsonObject> { Risk("X", "broken", "f.cs:5") };
        var pairs = PrRisks.Compare(first, second);
        Assert.Null(pairs[0].Second);   // A is one line off; B shares the line exactly
        Assert.Equal("X", (string)pairs[1].Second!["text"]!);
    }

    // ---- the second reader ----------------------------------------------------------------------------------------------------

    [Fact]
    public void Once_explained_the_blind_second_reader_gets_the_same_change_and_never_the_first_answer()
    {
        var (repo, head) = Change();
        var r = Review(repo, head);
        Assert.Equal(PrExplain.Agent, (string)r["next"]!["agent"]!);
        Assert.Null(r["secondRead"]);   // not before the explanation is done
        r = Explained(repo, head, "1", 0.05, Risk("UNIQUE-FIRST-RISK the count reads the whole table.", "broken", Count));
        var next = r["next"]!.AsObject();
        Assert.Equal("stangent-risk-reader", (string)next["agent"]!);
        Assert.Equal("read-check", (string)next["check"]!);
        Assert.Equal(head, (string)next["commit"]!);
        Assert.Contains("Input: .stangent/pr/read/part-1/input.md", (string)next["prompt"]!, StringComparison.Ordinal);
        Assert.StartsWith("being read by a second AI reader (part 1 of 1)", (string)r["secondRead"]!["why"]!, StringComparison.Ordinal);
        var input = File.ReadAllText(Path.Combine(PrExplain.RunDir(root, PrExplain.Reader), "part-1", "input.md"));
        Assert.Contains("-     5      public int Count() => 0;", input, StringComparison.Ordinal);
        Assert.Contains("+     5      public int Count() => _db.Series.Count();", input, StringComparison.Ordinal);
        Assert.Contains("risk-reader-output", input, StringComparison.Ordinal);
        Assert.DoesNotContain("UNIQUE-FIRST-RISK", input, StringComparison.Ordinal);
        Assert.DoesNotContain("The stored count.", input, StringComparison.Ordinal);
        // Until the second reader is in, the review's risks are the explainer's, as before.
        Assert.Null(r["explain"]!["risks"]![0]!["found"]);
    }

    [Fact]
    public void A_second_readers_risk_citing_no_changed_line_is_dropped_and_said_after_one_retry()
    {
        var (repo, head) = Change();
        Explained(repo, head, "1", 0.05, Risk("Counting reads the whole table.", "broken", Count));
        Output(PrExplain.Reader, Risks(Risk("Counting reads the whole table.", "broken", Count), Risk("Get never checks the id.", "broken", "src/Api/SeriesController.cs:4")));
        var retry = PrExplain.Check(PrExplain.Reader, repo, Cost(0.02));
        Assert.Equal("retry", (string)retry["run"]!);
        Assert.Contains(retry["problems"]!.AsArray(), p => ((string)p!).Contains("risk 2 cites no line the change adds or removes", StringComparison.Ordinal));
        Assert.Equal("read-check", (string)retry["next"]!["check"]!);
        Output(PrExplain.Reader, Risks(Risk("Counting reads the whole table.", "broken", Count), Risk("Get never checks the id.", "broken", "src/Api/SeriesController.cs:4")));
        Assert.Equal("checked", (string)PrExplain.Check(PrExplain.Reader, repo, Cost(0.02))["run"]!);
        var r = Review(repo, head);
        Assert.Single(r["secondRead"]!["risks"]!.AsArray());
        Assert.Contains("cites no line the change adds or removes", (string)Assert.Single(r["secondRead"]!["dropped"]!.AsArray())!, StringComparison.Ordinal);
    }

    [Fact]
    public void Cosmetic_risks_both_readers_name_at_one_rating_need_no_check_and_say_found_by_both()
    {
        // D574's fix attempt changed this test on purpose (the owner's "Check agreed 🔴/🟠 too"): an agreed 🟠 now goes to the
        // check (the next test), so the agreed risk here is ⚪, which still needs none.
        var (repo, head) = Change();
        Explained(repo, head, "1", 0.05, Risk("Counting reads the whole table.", "cosmetic", Count));
        var r = Read(repo, head, "1", 0.04, Risk("A big library makes the count slow.", "cosmetic", Count));
        Assert.Null(r["next"]);   // no rule files, nothing disputed: no more steps
        Assert.False((bool)r["proof"]!["checked"]!);
        Assert.False(Directory.Exists(PrExplain.RunDir(root, PrExplain.Prover)));
        var risk = Assert.Single(r["explain"]!["risks"]!.AsArray())!;
        Assert.Equal("both", (string)risk["found"]!);
        Assert.Equal("Counting reads the whole table.", (string)risk["text"]!);   // the first reader's words
        var md = PrReview.Markdown(r);
        Assert.Contains("| ⚪ | Counting reads the whole table. *(both readers)* |", md, StringComparison.Ordinal);
        var box = md[md.IndexOf(PrReview.HowMade, StringComparison.Ordinal)..];
        Assert.Contains("Read again by a second AI that never saw the first answer: 1 risk(s)", box, StringComparison.Ordinal);
        Assert.Contains("1 named by both at the same rating", box, StringComparison.Ordinal);
    }

    // ---- the "prove it" check -------------------------------------------------------------------------------------------------

    [Fact]
    public void A_data_or_broken_risk_both_readers_agree_on_is_still_checked_and_can_be_ruled_out()
    {
        // D574's fix attempt (the owner's "Check agreed 🔴/🟠 too"): on scratch #4 both readers rated "other save paths skip the
        // check" 🔴 and nothing checked it; agreement isn't proof.
        var (repo, head) = Change();
        Explained(repo, head, "1", 0.05, Risk("Other save paths skip the new count.", "data", Count));
        var r = Read(repo, head, "1", 0.04, Risk("Saving elsewhere bypasses the count.", "data", Count));
        Assert.Equal("stangent-risk-prover", (string)r["next"]!["agent"]!);
        Assert.Equal(0, (int)r["secondRead"]!["compared"]!["bothRatedApart"]!);
        Assert.Equal(1, (int)r["secondRead"]!["compared"]!["both"]!);
        Output(PrExplain.Prover, Verdicts(Verdict("P1", "cant-tell", "The other save paths aren't in the repo.")));
        PrExplain.Check(PrExplain.Prover, repo, Cost(0.02));
        r = Review(repo, head);
        var risk = Assert.Single(r["explain"]!["risks"]!.AsArray())!;
        Assert.Equal("both", (string)risk["found"]!);
        Assert.Contains("*(unconfirmed: both readers named it; the check couldn't tell: the other save paths aren't in the repo)*", PrReview.Markdown(r), StringComparison.Ordinal);
    }

    [Fact]
    public void Disputed_risks_go_to_the_check_without_who_named_them_or_how_they_were_rated()
    {
        var (repo, head) = Change();
        Explained(repo, head, "1", 0.05, Risk("Counting reads the whole table.", "broken", Count), Risk("A saved order may be lost.", "cosmetic", Save));
        var r = Read(repo, head, "1", 0.04, Risk("Deleting an order never checks it exists.", "broken", Delete), Risk("Saving drops the order.", "data", Save));
        var next = r["next"]!.AsObject();
        Assert.Equal("stangent-risk-prover", (string)next["agent"]!);
        Assert.Equal("prove-check", (string)next["check"]!);
        var input = File.ReadAllText(Path.Combine(PrExplain.RunDir(root, PrExplain.Prover), "part-1", "input.md"));
        // P1 only the first reader named; P2 both named, rated differently; P3 only the second named.
        Assert.Contains("- **P1**: \"Counting reads the whole table.\" (cites `src/Api/SeriesController.cs:5`)\n", input, StringComparison.Ordinal);
        Assert.Contains("- **P2**: \"A saved order may be lost.\" (cites `src/Api/Orders.cs:6`)\n", input, StringComparison.Ordinal);
        Assert.Contains("- **P3**: \"Deleting an order never checks it exists.\" (cites `src/Api/Orders.cs:15`)\n", input, StringComparison.Ordinal);
        var risksPart = input[input.IndexOf("# The risks to check", StringComparison.Ordinal)..input.IndexOf("# What else calls", StringComparison.Ordinal)];
        foreach (var hidden in new[] { "broken", "data", "cosmetic", "Saving drops the order", "first", "second" })
            Assert.DoesNotContain(hidden, risksPart, StringComparison.Ordinal);
        Assert.Contains("+    15          _db.Orders.Remove(id);", input, StringComparison.Ordinal);
        // While the check is under way, each disputed risk is shown unconfirmed.
        Assert.All(r["explain"]!["risks"]!.AsArray(), k => Assert.Equal("not-checked", (string?)k!["check"]));
    }

    [Fact]
    public void A_confirmed_risk_takes_the_checks_rating_a_wrong_one_goes_to_the_box_and_cant_tell_is_unconfirmed()
    {
        var (repo, head) = Change();
        Explained(repo, head, "1", 0.05, Risk("Counting reads the whole table.", "broken", Count), Risk("A saved order may be lost.", "cosmetic", Save));
        Read(repo, head, "1", 0.04, Risk("Deleting an order never checks it exists.", "broken", Delete), Risk("Saving drops the order.", "data", Save));
        Output(PrExplain.Prover, Verdicts(
            // A removed line, by its base-side number.
            Verdict("P1", "wrong", "Not new: the old count was a constant.", null, (Count, "public int Count() => 0;")),
            // The head's file, a part of the line.
            Verdict("P2", "confirmed", "The order is added but never saved.", "data", (Save, "_db.Orders.Add(o);")),
            Verdict("P3", "cant-tell", "Remove's behaviour on a missing id isn't in the repo.")));
        var check = PrExplain.Check(PrExplain.Prover, repo, Cost(0.03));
        Assert.Equal("checked", (string)check["run"]!);
        Assert.Equal(3, (int)check["verdicts"]!);
        var r = Review(repo, head);
        Assert.Null(r["next"]);
        var risks = r["explain"]!["risks"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.Equal(2, risks.Count);
        var saved = risks.Single(k => (string?)k["id"] == "P2");
        Assert.Equal("data", (string)saved["impact"]!);   // the check's rating, over the first reader's cosmetic
        Assert.Equal("confirmed", (string)saved["check"]!);
        Assert.Equal("both", (string)saved["found"]!);
        var ruled = Assert.Single(r["explain"]!["ruledOut"]!.AsArray())!;
        Assert.Equal("Counting reads the whole table.", (string)ruled["text"]!);

        var md = PrReview.Markdown(r);
        var body = md[..md.IndexOf(PrReview.HowMade, StringComparison.Ordinal)];
        Assert.Contains("| 🔴 | A saved order may be lost. *(confirmed by a check: the order is added but never saved)* |", body, StringComparison.Ordinal);
        Assert.Contains("| 🟠 | Deleting an order never checks it exists. *(unconfirmed: one reader named it; the check couldn't tell: remove's behaviour on a missing id isn't in the repo)* |", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Counting reads the whole table", body, StringComparison.Ordinal);
        // Sure risks first; the top line's worst is the confirmed one.
        Assert.True(body.IndexOf("A saved order may be lost", StringComparison.Ordinal) < body.IndexOf("Deleting an order", StringComparison.Ordinal));
        Assert.Contains("Worst: 🔴 a saved order may be lost.", body, StringComparison.Ordinal);
        var box = md[md.IndexOf(PrReview.HowMade, StringComparison.Ordinal)..];
        Assert.Contains("Ruled out by the check: Counting reads the whole table. (not new: the old count was a constant) `SeriesController.cs` 5.", box, StringComparison.Ordinal);
        Assert.Contains("Prove-it check: checked by AI: 1 confirmed, 1 wrong, 1 can't tell", box, StringComparison.Ordinal);
        // The ruled-out risk's line still gets its side for the links.
        Assert.Equal("R", (string?)r["citeSides"]![Count]);
    }

    [Fact]
    public void A_verdict_whose_quote_is_not_word_for_word_at_its_line_is_retried_then_left_unproven()
    {
        var (repo, head) = Change();
        Explained(repo, head, "1", 0.05, Risk("Counting reads the whole table.", "broken", Count));
        Read(repo, head, "1", 0.04);
        var made = Verdicts(Verdict("P1", "wrong", "It reads an index.", null, (Count, "Series.CountFast()")));
        Output(PrExplain.Prover, made);
        var retry = PrExplain.Check(PrExplain.Prover, repo, Cost(0.02));
        Assert.Equal("retry", (string)retry["run"]!);
        Assert.Contains(retry["problems"]!.AsArray(), p => ((string)p!).StartsWith("P1 (wrong): no quote is word for word at its line", StringComparison.Ordinal));
        Assert.Contains("is not word for word at `src/Api/SeriesController.cs:5`", File.ReadAllText(Path.Combine(PrExplain.RunDir(root, PrExplain.Prover), "part-1", "feedback.md")), StringComparison.Ordinal);
        Output(PrExplain.Prover, made);
        Assert.Equal("checked", (string)PrExplain.Check(PrExplain.Prover, repo, Cost(0.02))["run"]!);
        var r = Review(repo, head);
        var risk = Assert.Single(r["explain"]!["risks"]!.AsArray())!;
        Assert.Equal("not-checked", (string)risk["check"]!);   // a "wrong" that didn't hold up never hides a risk
        Assert.Empty(r["explain"]!["ruledOut"]!.AsArray());
        Assert.Contains("P1", (string)Assert.Single(r["proof"]!["dropped"]!.AsArray())!, StringComparison.Ordinal);
        Assert.Contains("*(unconfirmed: one reader named it; not checked: the check gave no verdict that held up)*", PrReview.Markdown(r), StringComparison.Ordinal);
        Assert.Contains("Worst: 🟠 counting reads the whole table (unconfirmed).", PrReview.Markdown(r), StringComparison.Ordinal);
    }

    [Fact]
    public void A_quote_too_short_to_mean_anything_does_not_hold_and_every_risk_needs_a_verdict()
    {
        var (repo, head) = Change();
        Explained(repo, head, "1", 0.05, Risk("Counting reads the whole table.", "broken", Count), Risk("Deleting may fail.", "broken", Delete));
        Read(repo, head, "1", 0.04);
        Output(PrExplain.Prover, Verdicts(Verdict("P1", "confirmed", "It counts every row.", "broken", (Count, "()"))));
        var retry = PrExplain.Check(PrExplain.Prover, repo, Cost(0.02));
        Assert.Equal("retry", (string)retry["run"]!);
        var problems = retry["problems"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains(problems, p => p.StartsWith("P1 (confirmed): no quote", StringComparison.Ordinal));
        Assert.Contains("P2 has no verdict: answer every risk given", problems);
    }

    [Fact]
    public void Every_step_spends_from_the_one_cap()
    {
        var (repo, rebased) = Change(rules: true);
        var r = Explained(repo, rebased, "0.5", 0.2, Risk("Counting reads the whole table.", "broken", Count));
        Assert.Equal(0.3, (double)r["next"]!["limits"]!["maxBudgetUsd"]!, 3);   // the reader: what's left, at most its part's
        r = Read(repo, rebased, "0.5", 0.2);
        Assert.Equal("stangent-risk-prover", (string)r["next"]!["agent"]!);
        Assert.Equal(0.1, (double)r["next"]!["limits"]!["maxBudgetUsd"]!, 3);
        Output(PrExplain.Prover, Verdicts(Verdict("P1", "cant-tell", "The table's size isn't known.")));
        PrExplain.Check(PrExplain.Prover, repo, Cost(0.05));
        r = Review(repo, rebased, "0.5");
        Assert.Equal("stangent-skill-reviewer", (string)r["next"]!["agent"]!);
        Assert.Equal(0.05, (double)r["next"]!["limits"]!["maxBudgetUsd"]!, 3);
        Assert.Equal(0.45, PrExplain.SpentOn(Path.Combine(root, ".stangent", "pr"), baseSha, rebased), 3);
    }

    // ---- the fresh check's findings (D61, 2026-12-03) -----------------------------------------------------------------------

    [Fact]
    public void A_removed_line_and_an_added_line_are_never_paired_by_their_numbers_alone()
    {
        // A removed line is numbered on the base side, an added one on the head side: line 100 of one isn't near 101 of the other.
        var first = new List<JsonObject> { Risk("Old check gone.", "broken", "f.cs:100") };
        var second = new List<JsonObject> { Risk("New loop slow.", "broken", "f.cs:101") };
        var pairs = PrRisks.Compare(first, second, c => c == "f.cs:100" ? 'L' : 'R');
        Assert.Equal(2, pairs.Count);
        Assert.All(pairs, p => Assert.False(p.Both));
    }

    [Fact]
    public void Two_different_words_for_one_risk_keep_the_second_readers_too()
    {
        var pairs = PrRisks.Compare([Risk("Counting is slow.", "broken", "f.cs:5")], [Risk("The count misses archived series.", "broken", "f.cs:5")]);
        var explain = new JsonObject();
        PrRisks.Apply(explain, pairs, null);
        Assert.Equal("The count misses archived series.", (string?)explain["risks"]![0]!["secondText"]);
    }

    [Fact]
    public void A_risk_in_a_file_the_second_reader_never_reached_is_not_sent_to_the_check()
    {
        var pairs = PrRisks.Compare([Risk("Big file risk.", "data", "big.cs:3"), Risk("Small file risk.", "broken", "f.cs:5")], [],
            unread: new HashSet<string>(StringComparer.Ordinal) { "big.cs" });
        Assert.Null(pairs[0].Id);
        Assert.Equal("P1", pairs[1].Id);
        var explain = new JsonObject();
        PrRisks.Apply(explain, pairs, null);
        Assert.Equal("not-checked", (string?)explain["risks"]![0]!["check"]);
        Assert.Equal("the second reader didn't reach its file", (string?)explain["risks"]![0]!["checkWhy"]);
    }

    [Fact]
    public void A_blank_or_partial_word_quote_proves_nothing()
    {
        var (repo, head) = Change();
        Explained(repo, head, "1", 0.05, Risk("Saving drops the order.", "broken", Save), Risk("Deleting may fail.", "broken", Delete));
        Read(repo, head, "1", 0.04);
        Output(PrExplain.Prover, Verdicts(
            Verdict("P1", "wrong", "It is saved.", null, ("src/Api/Orders.cs:8", " ")),            // a blank line, quoted blank
            Verdict("P2", "wrong", "Remove handles it.", null, (Delete, "Orders.Remo"))));          // a word cut in two
        var retry = PrExplain.Check(PrExplain.Prover, repo, Cost(0.02));
        Assert.Equal("retry", (string)retry["run"]!);
        var problems = retry["problems"]!.AsArray().Select(p => (string)p!).ToList();
        Assert.Contains(problems, p => p.StartsWith("P1 (wrong): no quote", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.StartsWith("P2 (wrong): no quote", StringComparison.Ordinal));
    }

    [Fact]
    public void A_run_prepared_again_for_the_same_change_keeps_what_it_already_spent()
    {
        // Fresh check: the check's run is prepared again when the disputed risks change; its earlier calls still cost money.
        var (repo, head) = Change();
        var context = new PrExplain.Context([], []);
        PrExplain.Prove(repo, baseSha, head, "0.4", context, [new PrExplain.Disputed("P1", "Counting is slow.", [Count])], out _);
        PrExplain.Record(PrExplain.Prover, repo, Cost(0.2));
        PrExplain.Prove(repo, baseSha, head, "0.4", context, [new PrExplain.Disputed("P1", "Saving drops the order.", [Save])], out var next);
        Assert.Equal(0.2, (double)next!["limits"]!["maxBudgetUsd"]!, 3);
        Assert.Equal(0.2, PrExplain.SpentOn(Path.Combine(root, ".stangent", "pr"), baseSha, head), 3);
    }

    [Fact]
    public void The_second_reader_waits_for_an_explanation_and_says_why_when_there_is_none()
    {
        var (repo, head) = Change();
        var r = PrReview.Run(repo, new CodeGraph { Commit = baseSha }, baseSha, head, new PrReview.Options());
        Assert.Null(r["secondRead"]);
        Assert.DoesNotContain("second AI", PrReview.Markdown(r), StringComparison.Ordinal);
    }
}
