using System.Text.Json.Nodes;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>D563: the posted review cleaned up and its risks ranked, after a senior's read called half of it noise (D562). The
/// top line counts what's worth checking and names the worst; one ⚠ line when an input was made at another commit; only flows
/// the change touches directly; no value chains or reach counts; ranked risks, cosmetic ones and the code map's lines folded
/// into "Also"; one footer line; Rules only when hit; cites grouped by file; "Tests added: none" as a fact from the diff.
/// Rendering only: the review JSON is written by the test.</summary>
public sealed class PrReviewCleanupTests
{
    static JsonArray Arr(params JsonNode?[] items) => new(items);

    static JsonObject Risk(string text, string impact, string who, params string[] cites) => new()
    {
        ["text"] = text, ["impact"] = impact, ["who"] = who, ["cites"] = new JsonArray([.. cites.Select(c => (JsonNode)c)]),
    };

    static JsonObject Flow(string name, string kind, string? rank = null, string? through = null) => new()
    {
        ["id"] = name.ToLowerInvariant().Replace(' ', '-'), ["name"] = name, ["kind"] = kind, ["rank"] = rank,
        ["how"] = through is null ? "a step changed" : $"runs the changed shared code ({through})", ["through"] = through, ["exits"] = Arr(),
    };

    static JsonObject Dep(string name, string mark, string area) => new()
    {
        ["point"] = name, ["name"] = name, ["at"] = $"src/App/{name.Split('.')[^1]}.cs:3", ["mark"] = mark, ["calls"] = "Orders.Total", ["area"] = area,
    };

    /// <summary>A review with one explained change and nothing else found; <paramref name="edit"/> adds to it; the top line is
    /// made from the result, as <c>pr review</c> makes it.</summary>
    static JsonObject Review(Action<JsonObject>? edit = null)
    {
        var r = new JsonObject
        {
            ["contract"] = "pr-review",
            ["files"] = Arr("src/App/Orders.cs", "src/App/Queue.cs"),
            ["stale"] = Arr(),
            ["explain"] = new JsonObject
            {
                ["explained"] = true, ["by"] = "AI",
                ["why"] = "Explained by AI: 1 change(s) and 0 thing(s) worth checking, every sentence tied to a changed line ($0.02)",
                ["changes"] = Arr(new JsonObject { ["before"] = "Tax was 10%.", ["after"] = "Tax is 20%.", ["cites"] = Arr("src/App/Orders.cs:12") }),
                ["risks"] = Arr(),
            },
            ["touches"] = new JsonObject { ["found"] = "none", ["flows"] = 0, ["areas"] = Arr() },
            ["impact"] = new JsonObject
            {
                ["dependents"] = Arr(), ["more"] = 0, ["moreAreas"] = 0, ["unsure"] = Arr(),
                ["reach"] = new JsonObject { ["points"] = 4083, ["areas"] = 3 },
                ["values"] = Arr(new JsonObject
                {
                    ["value"] = "App.Orders.Rate", ["at"] = "src/App/Orders.cs:3", ["more"] = 180,
                    ["places"] = Arr(new JsonObject { ["name"] = "App.Tax.Apply", ["leaves"] = Arr() }, new JsonObject { ["name"] = "App.Receipt.Print", ["leaves"] = Arr() }),
                }),
                ["rulings"] = new JsonObject { ["found"] = "none-touched", ["items"] = Arr() },
            },
            ["tests"] = new JsonObject
            {
                ["pick"] = new JsonObject { ["level"] = 1, ["counts"] = new JsonObject { ["picked"] = 5, ["suite"] = 100 } },
                ["warnings"] = Arr(), ["notes"] = Arr(), ["important"] = Arr(), ["counts"] = new JsonObject { ["criticalTested"] = 0 },
                ["testFiles"] = Arr(),
            },
            ["testChanges"] = Arr(),
            ["linters"] = new JsonObject { ["result"] = "none", ["summary"] = "no linter configured" },
            ["standards"] = new JsonObject { ["checked"] = false, ["why"] = "rules not checked by AI: no cost limit set" },
            ["fixRuns"] = Arr(),
            ["lineComments"] = Arr(),
        };
        edit?.Invoke(r);
        r["summary"] = PrReview.Summary(r);
        return r;
    }

    static string Section(string md, string heading)
    {
        var start = md.IndexOf(heading, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {heading} in:\n{md}");
        var end = md.IndexOf("\n### ", start + heading.Length, StringComparison.Ordinal);
        var rule = md.IndexOf("\n---", start + heading.Length, StringComparison.Ordinal);
        if (end < 0 || rule >= 0 && rule < end) end = rule;
        // D569: the setup notes' box ends a section too.
        var box = md.IndexOf("\n<details>", start + heading.Length, StringComparison.Ordinal);
        if (box >= 0 && box < end) end = box;
        return end < 0 ? md[start..] : md[start..end];
    }

    static string Top(string md) => md[..md.IndexOf("### What changed", StringComparison.Ordinal)];

    [Fact]
    public void The_top_line_counts_what_is_worth_checking_and_names_the_worst_one_tagged()
    {
        var r = Review(r =>
        {
            r["explain"]!["risks"] = Arr(
                Risk("The poster may load twice.", "cosmetic", "Users see a flicker.", "src/App/Queue.cs:4"),
                Risk("A refresh with an empty list drops every download.", "broken", "Users see the queue empty.", "src/App/Queue.cs:9"),
                Risk("A failed import deletes the file it was importing.", "data", "Users lose the episode file.", "src/App/Orders.cs:12"));
            r["testChanges"] = Arr(new JsonObject { ["kind"] = "assert-changed", ["at"] = "tests/OrdersTests.cs:8", ["why"] = "An assert changed" });
        });
        var summary = (string)r["summary"]!;
        // Two risks worth checking (the cosmetic one is folded away) and one changed test expectation.
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.StartsWith("3 things to check", summary, StringComparison.Ordinal);
        Assert.Contains("Worst: 🔴 a failed import deletes the file it was importing", summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("flow", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("**3 things to check.** Worst: 🔴 a failed import", PrReview.Markdown(r), StringComparison.Ordinal);
    }

    [Fact]
    public void The_top_line_never_says_the_change_runs_in_no_known_flow()
    {
        var r = Review();
        Assert.DoesNotContain("no known flow", (string)r["summary"]!, StringComparison.Ordinal);
        Assert.StartsWith("Nothing found worth checking", (string)r["summary"]!, StringComparison.Ordinal);
        Assert.DoesNotContain("no known flow", PrReview.Markdown(r), StringComparison.Ordinal);
    }

    [Fact]
    public void A_critical_behaviour_changed_with_no_test_is_worse_than_a_broken_feature_but_not_than_lost_data()
    {
        var warning = new JsonObject { ["area"] = "Orders", ["flow"] = "Check out", ["path"] = "main path", ["at"] = "src/App/Orders.cs:12", ["mark"] = "none" };
        var broken = Review(r =>
        {
            r["explain"]!["risks"] = Arr(Risk("The queue may empty.", "broken", "Users see it.", "src/App/Queue.cs:9"));
            r["tests"]!["warnings"] = Arr(warning.DeepClone());
        });
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.Contains("Worst: ⚠ a critical behaviour changed with no real test: Orders › Check out", (string)broken["summary"]!, StringComparison.Ordinal);
        var data = Review(r =>
        {
            r["explain"]!["risks"] = Arr(Risk("An import may delete the file.", "data", "Users lose it.", "src/App/Queue.cs:9"));
            r["tests"]!["warnings"] = Arr(warning.DeepClone());
        });
        Assert.Contains("Worst: 🔴 an import may delete the file", (string)data["summary"]!, StringComparison.Ordinal);
    }

    /// <summary>D565 (3) changed this test on purpose: the ⚠ comes from <c>staleInputs</c>, which holds an input only when
    /// `main` changed the PR's own files, and it names them and says to rebase (it said "made at another commit" before).</summary>
    static JsonObject Ahead(params string[] inputs) => new()
    {
        ["inputs"] = new JsonArray([.. inputs.Select(i => (JsonNode)i)]), ["commit"] = "0bffefe7c8aaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
        ["files"] = Arr("src/Queue/TrackedDownloadService.cs"), ["when"] = "ahead", ["baseRef"] = "main",
    };

    [Fact]
    public void One_warning_line_under_the_top_line_names_the_sections_an_out_of_date_input_undercuts()
    {
        const string note = "`main` changed `src/Queue/TrackedDownloadService.cs` since this PR started (the code map and the app's flows are of `main` at 0bffefe7c8): who calls the changed code and which tests run it and where it runs may be off until the PR is rebased; rebase and the review reruns";
        var r = Review(r => { r["stale"] = Arr(note); r["staleInputs"] = Arr(Ahead("map", "flows")); });
        var md = PrReview.Markdown(r);
        var top = Top(md);
        Assert.Single(top.Split('\n'), l => l.StartsWith('⚠'));
        var warn = top.Split('\n').Single(l => l.StartsWith('⚠'));
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.Contains("`main` changed `TrackedDownloadService.cs` since this PR started", warn, StringComparison.Ordinal);
        Assert.Contains("rebase", warn, StringComparison.Ordinal);
        Assert.Contains("**Where it runs**", warn, StringComparison.Ordinal);
        Assert.Contains("**What could break**", warn, StringComparison.Ordinal);
        Assert.Contains("**Tests**", warn, StringComparison.Ordinal);
        Assert.True(top.IndexOf((string)r["summary"]!, StringComparison.Ordinal) < top.IndexOf('⚠'));
        // The details stay in the setup notes.
        Assert.Contains("⚠ Unsure: `main` changed `src/Queue/TrackedDownloadService.cs`", Section(md, PrReview.HowMade), StringComparison.Ordinal);

        // Only the flows out of date: only the sections they feed.
        var flows = PrReview.Markdown(Review(r => r["staleInputs"] = Arr(Ahead("flows"))));
        var only = Top(flows).Split('\n').Single(l => l.StartsWith('⚠'));
        Assert.Contains("**Where it runs**", only, StringComparison.Ordinal);
        Assert.DoesNotContain("**What could break**", only, StringComparison.Ordinal);

        // A setup note alone (an input at another commit with none of the PR's files changed there never gets one): no ⚠ up top.
        Assert.DoesNotContain("⚠", Top(PrReview.Markdown(Review(r => r["stale"] = Arr(note)))), StringComparison.Ordinal);
    }

    [Fact]
    public void No_warning_line_when_nothing_was_made_at_another_commit()
    {
        Assert.DoesNotContain("⚠", Top(PrReview.Markdown(Review())), StringComparison.Ordinal);
        // No coverage at all is a setup note, not an input made at another commit.
        var md = PrReview.Markdown(Review(r => r["stale"] = Arr("no test coverage recorded (.stangent/coverage.json; `stangent tests coverage` at the base makes it): which tests run the changed code is a guess from the code map")));
        Assert.DoesNotContain("⚠", Top(md), StringComparison.Ordinal);
        Assert.Contains("no test coverage recorded", Section(md, PrReview.HowMade), StringComparison.Ordinal);
    }

    [Fact]
    public void Where_it_runs_lists_flows_the_change_touches_directly_and_counts_those_reached_through_shared_code()
    {
        var md = PrReview.Markdown(Review(r => r["touches"] = new JsonObject
        {
            ["found"] = "touched", ["flows"] = 4,
            ["areas"] = Arr(new JsonObject
            {
                ["area"] = "Series",
                ["flows"] = Arr(Flow("Validate series", "shared"), Flow("Save series", "click", "critical", "Validate series"),
                    Flow("Add series", "click", null, "Validate series"), Flow("Import list", "click", null, "Validate series")),
            }),
        }));
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.DoesNotContain("### Where it runs", md, StringComparison.Ordinal);
        // D573 changed this on purpose (the owner's "Yes, that plan"): the tool's own context sits in the closed box.
        Assert.DoesNotContain("Runs in:", Top(md), StringComparison.Ordinal);
        var where = Section(md, PrReview.HowMade).Split('\n').Single(l => l.StartsWith("- Runs in:", StringComparison.Ordinal));
        Assert.Contains("**Validate series**", where, StringComparison.Ordinal);
        Assert.DoesNotContain("Save series", where, StringComparison.Ordinal);
        Assert.DoesNotContain("Add series", where, StringComparison.Ordinal);
        Assert.Contains("3 more through shared code (1 ranked critical)", where, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_on_no_known_flow_is_said_without_claiming_nothing_runs_it()
    {
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        // No flow known: nothing is said (a "Runs in" line only when one is), never "no known flow runs it".
        var md = PrReview.Markdown(Review());
        Assert.DoesNotContain("Runs in:", md, StringComparison.Ordinal);
        Assert.DoesNotContain("No known flow of the app runs", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Risks_are_ranked_data_then_broken_a_critical_flows_risk_lifted_and_cosmetic_ones_folded_into_also()
    {
        var critical = Risk("Saving with a blank path fails.", "broken", "Users can't save a series.", "src/App/Orders.cs:12");
        critical["onCriticalFlow"] = true;
        var md = PrReview.Markdown(Review(r => r["explain"]!["risks"] = Arr(
            Risk("The poster may load twice.", "cosmetic", "Users see a flicker.", "src/App/Queue.cs:4"),
            Risk("The chip can't be turned off.", "broken", "Users can't hide deleted items.", "src/App/Queue.cs:9"),
            Risk("A failed import deletes the file.", "data", "Users lose the episode file.", "src/App/Orders.cs:12"),
            critical)));
        var section = Section(md, "### What could break");
        int At(string s)
        {
            var i = section.IndexOf(s, StringComparison.Ordinal);
            Assert.True(i >= 0, $"no \"{s}\" in:\n{section}");
            return i;
        }
        Assert.True(At("A failed import deletes the file.") < At("Saving with a blank path fails."));
        Assert.True(At("Saving with a blank path fails.") < At("The chip can't be turned off."));
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.True(At("The chip can't be turned off.") < At("The poster may load twice."));
        // Each row: its marker, the risk, who notices, where; the legend says they are the AI's reading.
        // D571 changed this on purpose (the owner's "Yes, all as links"): every cited line, grouped by file.
        Assert.Contains("| 🔴 | A failed import deletes the file. | Users lose the episode file. | `Orders.cs` 12 |", section, StringComparison.Ordinal);
        Assert.Contains("on a flow the PM ranked critical", section, StringComparison.Ordinal);
        // D573 changed this on purpose (the owner's "Yes, that plan"): the tool's own context sits in the closed box.
        Assert.Contains("the AI's reading", Section(md, PrReview.HowMade), StringComparison.Ordinal);
    }

    [Fact]
    public void Value_chains_and_the_reach_count_leave_the_markdown_and_stay_in_the_json()
    {
        var r = Review();
        var md = PrReview.Markdown(r);
        Assert.DoesNotContain("goes on to", md, StringComparison.Ordinal);
        Assert.DoesNotContain("180 more", md, StringComparison.Ordinal);
        Assert.DoesNotContain("4,083", md, StringComparison.Ordinal);
        Assert.DoesNotContain("other pieces of code", md, StringComparison.Ordinal);
        Assert.Equal(4083, (int)r["impact"]!["reach"]!["points"]!);
        Assert.Single(r["impact"]!["values"]!.AsArray());
    }

    [Fact]
    public void More_than_three_direct_callers_are_one_line_in_also_and_three_or_fewer_are_listed()
    {
        var many = Section(PrReview.Markdown(Review(r =>
        {
            r["impact"]!["dependents"] = Arr(Dep("App.A.One", "✅", "Orders"), Dep("App.B.Two", "🟡", "Queue"), Dep("App.C.Three", "✅", "Orders"), Dep("App.D.Four", "✅", "on no flow"));
            r["impact"]!["more"] = 6;
        })), PrReview.HowMade);
        // D573 changed this on purpose (the owner's "Yes, that plan"): the tool's own context sits in the closed box.

        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        var also = many[many.IndexOf("Code map:", StringComparison.Ordinal)..];
        Assert.Contains("10 places outside this change call the changed code directly", also, StringComparison.Ordinal);
        Assert.DoesNotContain("`A.One`", many, StringComparison.Ordinal);
        Assert.Single(also.Split('\n'), l => l.Contains("places outside this change", StringComparison.Ordinal));

        var few = Section(PrReview.Markdown(Review(r => r["impact"]!["dependents"] = Arr(Dep("App.A.One", "✅", "Orders"), Dep("App.B.Two", "🟡", "Queue")))), PrReview.HowMade);
        Assert.Contains("`A.One`", few, StringComparison.Ordinal);
        Assert.Contains("`B.Two` (`src/App/Two.cs:3`) (guessed)", few, StringComparison.Ordinal);
    }

    [Fact]
    public void The_italic_disclaimers_go_and_one_footer_line_says_it_points_at_risk()
    {
        var r = Review(r => r["lineComments"] = Arr(new JsonObject { ["kind"] = "linter", ["at"] = "src/App/Orders.cs:12", ["body"] = "eslint x: y" }));
        var md = PrReview.Markdown(r);
        Assert.DoesNotContain("\n_", md[..md.IndexOf("\n---", StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.DoesNotContain("Neither ran the code", md, StringComparison.Ordinal);
        Assert.DoesNotContain("a senior still reads the code", md, StringComparison.Ordinal);
        var footer = md.IndexOf("points at risk; it never says whether the code is right", StringComparison.Ordinal);
        Assert.True(footer > md.IndexOf(PrReview.HowMade, StringComparison.Ordinal));
        Assert.Equal(footer, md.LastIndexOf("points at risk", StringComparison.Ordinal));
        Assert.True(footer < md.IndexOf("### Line comments", StringComparison.Ordinal));
        // Posted without the line comments, the footer is the body's last line.
        Assert.EndsWith("never blocks._\n", PrReview.Markdown(r, lineComments: false), StringComparison.Ordinal);
    }

    [Fact]
    public void Rules_shows_only_when_a_rule_or_linter_is_hit_and_a_clean_check_is_a_setup_note()
    {
        const string Clean = "Rules checked by AI against the base's 1 rule file(s) (`.claude/skills/api/SKILL.md`): no added line breaks one ($0.02)";
        var clean = PrReview.Markdown(Review(r => r["standards"] = new JsonObject { ["checked"] = true, ["findings"] = 0, ["why"] = Clean }));
        Assert.DoesNotContain("### Rules", clean, StringComparison.Ordinal);
        Assert.Contains(Clean, Section(clean, PrReview.HowMade), StringComparison.Ordinal);

        var hit = PrReview.Markdown(Review(r => r["standards"] = new JsonObject { ["checked"] = true, ["findings"] = 1, ["why"] = "Rules checked by AI against the base's 1 rule file(s): 1 finding(s), each on its line ($0.03)" }));
        Assert.Contains("1 finding(s), each on its line", Section(hit, "### Rules"), StringComparison.Ordinal);

        var lint = PrReview.Markdown(Review(r => r["linters"] = new JsonObject { ["result"] = "findings", ["summary"] = "eslint: 2 problem(s) this change adds" }));
        Assert.Contains("eslint: 2 problem(s)", Section(lint, "### Rules"), StringComparison.Ordinal);
    }

    [Fact]
    public void Cites_are_grouped_by_file_one_file_and_its_line_numbers()
    {
        var md = PrReview.Markdown(Review(r => r["explain"]!["changes"] = Arr(new JsonObject
        {
            ["before"] = "Old.", ["after"] = "New.",
            ["cites"] = Arr("src/App/Orders.cs:12", "src/App/Queue.cs:4", "src/App/Orders.cs:3", "src/App/Orders.cs:12"),
        })));
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        // D571 changed this on purpose (the owner's "Yes, all as links"): every cited line, grouped by file.
        Assert.Contains("| Old. | New. | `Orders.cs` 3, 12<br>`Queue.cs` 4 |", md, StringComparison.Ordinal);
    }

    [Fact]
    public void When_posted_each_cited_line_links_to_its_side_of_the_prs_diff()
    {
        // D571: GitHub's files view anchors a line as #diff-<sha256 of the path from the repo's top>R<head line> or L<base line>.
        static string Hash(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path))).ToLowerInvariant();
        var md = PrReview.Markdown(Review(r =>
        {
            r["explain"]!["changes"] = Arr(new JsonObject { ["before"] = "Old.", ["after"] = "New.", ["cites"] = Arr("src/App/Orders.cs:12", "src/App/Queue.cs:4") });
            r["diffLink"] = new JsonObject { ["url"] = "https://github.com/o/r/pull/3/files", ["prefix"] = "app/" };
            r["citeSides"] = new JsonObject { ["src/App/Orders.cs:12"] = "R", ["src/App/Queue.cs:4"] = "L" };
        }));
        Assert.Contains($"`Orders.cs` [12](https://github.com/o/r/pull/3/files#diff-{Hash("app/src/App/Orders.cs")}R12)", md, StringComparison.Ordinal);
        Assert.Contains($"`Queue.cs` [4](https://github.com/o/r/pull/3/files#diff-{Hash("app/src/App/Queue.cs")}L4)", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Tests_added_none_is_a_fact_from_the_diff_and_an_unknown_pick_goes_to_the_setup_notes()
    {
        var none = PrReview.Markdown(Review());
        Assert.Contains("Added: none", Section(none, "### Tests"), StringComparison.Ordinal);
        var some = PrReview.Markdown(Review(r => r["tests"]!["testFiles"] = Arr("tests/App/OrdersTests.cs")));
        Assert.Contains("Added or edited: `tests/App/OrdersTests.cs`", Section(some, "### Tests"), StringComparison.Ordinal);

        // The map out of date: what to run isn't known, said once in the setup notes, never "no test" in the section.
        var stale = PrReview.Markdown(Review(r =>
        {
            r["stale"] = Arr("test coverage was recorded at 0bffefe7c8, not at this change's base 2ce652eb11: which tests run the changed code may be off");
            r["tests"]!["pick"] = new JsonObject { ["level"] = 1, ["counts"] = new JsonObject { ["picked"] = 0, ["suite"] = 6258 } };
        }));
        var tests = Section(stale, "### Tests");
        Assert.DoesNotContain("Tests to run", tests, StringComparison.Ordinal);
        Assert.DoesNotContain("No test in the suite", tests, StringComparison.Ordinal);
        Assert.Contains("Tests to run: not known", Section(stale, PrReview.HowMade), StringComparison.Ordinal);
    }

    [Fact]
    public void The_explainers_own_line_moves_to_the_setup_notes()
    {
        var md = PrReview.Markdown(Review());
        Assert.DoesNotContain("Explained by AI", md[md.IndexOf("### What changed", StringComparison.Ordinal)..md.IndexOf(PrReview.HowMade, StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.Contains("Explained by AI: 1 change(s)", Section(md, PrReview.HowMade), StringComparison.Ordinal);
    }
    // ---- the fresh check's findings (D61, 2026-12-02) -------------------------------------------------------------------

    [Fact]
    public void Linters_not_run_only_because_the_checkout_is_elsewhere_is_no_setup_note()
    {
        // D564 (1): a note about Stangent's own setup, not the change; kept in the JSON.
        var md = PrReview.Markdown(Review(r => r["linters"] = new JsonObject { ["result"] = "not-run", ["summary"] = "linters not run: the checkout isn't at the head commit" }));
        Assert.DoesNotContain("linters not run", md, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Linters: no linter configured.", PrReview.Markdown(Review()), StringComparison.Ordinal);
    }

    [Fact]
    public void The_review_says_which_main_it_was_laid_on_just_above_the_footer()
    {
        var md = PrReview.Markdown(Review(r => r["reviewedAgainst"] = new JsonObject { ["ref"] = "main", ["commit"] = "0bffefe7c8aaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }));
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.Contains("- Reviewed against `main` at 0bffefe7c8.\n\n</details>\n\n---\n\n" + PrReview.Footer, md, StringComparison.Ordinal);
        var unnamed = PrReview.Markdown(Review(r => r["reviewedAgainst"] = new JsonObject { ["ref"] = null, ["commit"] = "0bffefe7c8aaaaaaaaaaaaaaaaaaaaaaaaaaaaaa" }));
        Assert.Contains("Reviewed against the code at 0bffefe7c8.", unnamed, StringComparison.Ordinal);
    }

    [Fact]
    public void Other_open_prs_on_the_same_code_get_their_own_section_and_count_in_the_top_line()
    {
        // D564 (2), D566.
        var r = Review(r => r["otherPrs"] = new JsonObject
        {
            ["checkedPrs"] = true, ["checked"] = 4,
            ["prs"] = Arr(new JsonObject
            {
                ["number"] = 14, ["title"] = "Fix queue", ["draft"] = false,
                ["overlaps"] = Arr(new JsonObject { ["kind"] = "same", ["theirs"] = "RemoveCompleted", ["ours"] = "RemoveCompleted" }),
                ["words"] = "#14 *Fix queue* also changes `RemoveCompleted`, which this PR changes: merge one, then review the other again.",
            }),
        });
        r["summary"] = PrReview.Summary(r);
        var md = PrReview.Markdown(r);
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        // A 🔀 row in What could break (D569 (4)), counted in the top line.
        Assert.StartsWith("1 thing to check. Worst: 🔀 another open PR, #14", (string)r["summary"]!, StringComparison.Ordinal);
        var section = Section(md, "### What could break");
        Assert.Contains("| 🔀 | #14 *Fix queue* also changes `RemoveCompleted`, which this PR changes | Whoever merges second", section, StringComparison.Ordinal);
        // D573 changed this on purpose (the owner's "Yes, that plan"): the tool's own context sits in the closed box.
        Assert.Contains("🔀 the code map and the other PR's diff", Section(md, PrReview.HowMade), StringComparison.Ordinal);
        // A file-only overlap uses neither the map nor its lines (fresh check).
        var file = PrReview.Markdown(Review(r => r["otherPrs"] = new JsonObject
        {
            ["checkedPrs"] = true, ["checked"] = 1,
            ["prs"] = Arr(new JsonObject { ["number"] = 15, ["overlaps"] = Arr(new JsonObject { ["kind"] = "sameFile", ["at"] = "src/A.cs" }), ["words"] = "#15 also edits `src/A.cs` (other lines): merge one, then review the other again." }),
        }));
        Assert.Contains("| 🔀 | #15 also edits `src/A.cs` (other lines) |", Section(file, "### What could break"), StringComparison.Ordinal);

        // None found, or not checked: one setup note, no section.
        var none = PrReview.Markdown(Review(r => r["otherPrs"] = new JsonObject { ["checkedPrs"] = true, ["checked"] = 4, ["prs"] = Arr() }));
        Assert.DoesNotContain("| 🔀 |", none, StringComparison.Ordinal);
        Assert.Contains("No other open PR changes this code or code next to it (4 checked).", Section(none, PrReview.HowMade), StringComparison.Ordinal);
        // None to compare with (every open PR merges into another branch): said plainly, not "0 checked" (scratch reposts).
        var zero = PrReview.Markdown(Review(r => r["otherPrs"] = new JsonObject { ["checkedPrs"] = true, ["checked"] = 0, ["prs"] = Arr() }));
        Assert.Contains("No other open PR merges into the same branch.", Section(zero, PrReview.HowMade), StringComparison.Ordinal);
        var not = PrReview.Markdown(Review(r => r["otherPrs"] = new JsonObject { ["checkedPrs"] = false, ["why"] = "only when posting to a PR (--pr N --post)", ["prs"] = Arr() }));
        Assert.Contains("Other open PRs not checked: only when posting to a PR (--pr N --post).", Section(not, PrReview.HowMade), StringComparison.Ordinal);
    }

    [Fact]
    public void One_input_made_at_another_commit_reads_in_the_singular()
    {
        // D565 (3) changed this test on purpose: the inputs come from `staleInputs` and the wording names the commit's case.
        static JsonObject At(string input, string when) => new()
        {
            ["inputs"] = Arr(input), ["commit"] = "0bffefe7c8", ["files"] = Arr("src/A.cs"), ["when"] = when,
        };
        var map = Top(PrReview.Markdown(Review(r => r["staleInputs"] = Arr(At("map", "unknown")))));
        Assert.Contains("⚠ The code map was made at a commit this repo doesn't have", map, StringComparison.Ordinal);
        var flows = Top(PrReview.Markdown(Review(r => r["staleInputs"] = Arr(At("flows", "unknown")))));
        Assert.Contains("⚠ The app's flows were made at a commit this repo doesn't have", flows, StringComparison.Ordinal);
        // D570 changed this on purpose (the owner's "Yes, do that"): out-of-date coverage only throws off "To run", so it is a
        // note on that line, never a ⚠ line up top.
        var coverage = PrReview.Markdown(Review(r => r["staleInputs"] = Arr(At("coverage", "before"))));
        Assert.DoesNotContain("⚠", Top(coverage), StringComparison.Ordinal);
        // D573 changed this on purpose (the owner's "Yes, that plan"): the tool's own context sits in the closed box.
        Assert.Contains("(may be off: the test record is from another version of these files)", Section(coverage, PrReview.HowMade), StringComparison.Ordinal);
        Assert.Null(PrReview.StaleWarning(Arr()));
    }

    [Fact]
    public void Out_of_date_coverage_is_a_note_on_the_tests_to_run_never_a_warning_up_top()
    {
        // D570: the owner on the ⚠ line "Test coverage was made on a commit not on …": "this part doesnt speak to me".
        var md = PrReview.Markdown(Review(r =>
        {
            r["staleInputs"] = Arr(new JsonObject { ["inputs"] = Arr("coverage"), ["commit"] = "0bffefe7c8", ["files"] = Arr("src/A.cs"), ["when"] = "elsewhere", ["baseRef"] = "main" });
            r["tests"]!["pick"] = new JsonObject { ["level"] = 1, ["counts"] = new JsonObject { ["picked"] = 9, ["suite"] = 6258 } };
        }));
        Assert.DoesNotContain("⚠", Top(md), StringComparison.Ordinal);
        // D573 changed this on purpose (the owner's "Yes, that plan"): the tool's own context sits in the closed box.
        Assert.DoesNotContain("To run", Section(md, "### Tests"), StringComparison.Ordinal);
        Assert.Contains("To run: 9 of 6,258, the ones that run the changed code (may be off: the test record is from another version of these files).", Section(md, PrReview.HowMade), StringComparison.Ordinal);
        // No note when coverage is up to date for the PR's files.
        Assert.DoesNotContain("may be off", Section(PrReview.Markdown(Review(r => r["tests"]!["pick"] = new JsonObject { ["level"] = 1, ["counts"] = new JsonObject { ["picked"] = 9, ["suite"] = 6258 } })), "### Tests"), StringComparison.Ordinal);
    }

    [Fact]
    public void Only_cosmetic_risks_never_read_as_no_risk_named()
    {
        var section = Section(PrReview.Markdown(Review(r => r["explain"]!["risks"] = Arr(
            Risk("The poster may load twice.", "cosmetic", "Users see a flicker.", "src/App/Queue.cs:4")))), "### What could break");
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.DoesNotContain("No risk named by AI.", section, StringComparison.Ordinal);
        Assert.Contains("| ⚪ | The poster may load twice. |", section, StringComparison.Ordinal);
    }

    [Fact]
    public void Flows_reached_only_through_shared_code_never_point_at_a_list_that_isnt_there()
    {
        var where = Section(PrReview.Markdown(Review(r => r["touches"] = new JsonObject
        {
            ["found"] = "touched", ["flows"] = 2,
            ["areas"] = Arr(new JsonObject { ["area"] = "Series", ["flows"] = Arr(Flow("Save series", "click", "critical", "Validate series"), Flow("Add series", "click", null, "Validate series")) }),
        })), PrReview.HowMade);
        // D569 changed this test on purpose: one "Runs in" line; D573: in the box.
        Assert.DoesNotContain("shared code above", where, StringComparison.Ordinal);
        Assert.Contains("Runs in: 2 more through shared code (1 ranked critical).", where, StringComparison.Ordinal);
    }

    [Fact]
    public void A_risk_on_a_critical_flow_is_worse_than_one_of_the_same_kind_elsewhere()
    {
        JsonObject Critical(JsonObject k) { k["onCriticalFlow"] = true; return k; }
        var broken = Review(r => r["explain"]!["risks"] = Arr(
            Risk("The chip can't be turned off.", "broken", "Users see it.", "src/App/Queue.cs:9"),
            Critical(Risk("Saving fails.", "broken", "Users can't save.", "src/App/Orders.cs:12"))));
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.Contains("Worst: 🟠 saving fails.", (string)broken["summary"]!, StringComparison.Ordinal);
        var data = Review(r => r["explain"]!["risks"] = Arr(
            Risk("An import may delete the file.", "data", "Users lose it.", "src/App/Queue.cs:9"),
            Critical(Risk("An order may lose its lines.", "data", "Shoppers lose items.", "src/App/Orders.cs:12"))));
        Assert.Contains("Worst: 🔴 an order may lose its lines", (string)data["summary"]!, StringComparison.Ordinal);
    }
    [Fact]
    public void Each_risks_severity_shows_at_a_glance_as_a_coloured_marker()
    {
        // The owner's read of the repost (2026-12-02): "i didnt see it": the bold kind read as part of the sentence.
        var section = Section(PrReview.Markdown(Review(r => r["explain"]!["risks"] = Arr(
            Risk("The poster may load twice.", "cosmetic", "Users see a flicker.", "src/App/Queue.cs:4"),
            Risk("The chip can't be turned off.", "broken", "Users can't hide deleted items.", "src/App/Queue.cs:9"),
            Risk("A failed import deletes the file.", "data", "Users lose the episode file.", "src/App/Orders.cs:12")))), "### What could break");
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.Contains("| 🔴 | A failed import deletes the file. |", section, StringComparison.Ordinal);
        Assert.Contains("| 🟠 | The chip can't be turned off. |", section, StringComparison.Ordinal);
        Assert.Contains("| ⚪ | The poster may load twice. |", section, StringComparison.Ordinal);
    }
}
