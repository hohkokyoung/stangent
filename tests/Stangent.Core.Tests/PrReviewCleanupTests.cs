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
        Assert.StartsWith("3 things worth checking", summary, StringComparison.Ordinal);
        Assert.Contains("Worst: a failed import deletes the file it was importing", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("(AI's reading: data lost or wrong)", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("flow", summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(summary, PrReview.Markdown(r), StringComparison.Ordinal);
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
        Assert.Contains("Worst: a critical behaviour changed with no real test: Orders › Check out", (string)broken["summary"]!, StringComparison.Ordinal);
        var data = Review(r =>
        {
            r["explain"]!["risks"] = Arr(Risk("An import may delete the file.", "data", "Users lose it.", "src/App/Queue.cs:9"));
            r["tests"]!["warnings"] = Arr(warning.DeepClone());
        });
        Assert.Contains("Worst: an import may delete the file", (string)data["summary"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void One_warning_line_under_the_top_line_names_the_sections_an_out_of_date_input_undercuts()
    {
        var r = Review(r => r["stale"] = Arr(
            "the code map was built at 0bffefe7c8, not at this change's base 2ce652eb11: who calls the changed code, where its values go and which tests run it may be off",
            "the app's flows were built at 0bffefe7c8, not at this change's base 2ce652eb11: where it runs may be off"));
        var md = PrReview.Markdown(r);
        var top = Top(md);
        Assert.Single(top.Split('\n'), l => l.StartsWith('⚠'));
        var warn = top.Split('\n').Single(l => l.StartsWith('⚠'));
        Assert.Contains("the code map and the app's flows", warn, StringComparison.Ordinal);
        Assert.Contains("another commit", warn, StringComparison.Ordinal);
        Assert.Contains("**Where it runs**", warn, StringComparison.Ordinal);
        Assert.Contains("**What could break**", warn, StringComparison.Ordinal);
        Assert.Contains("**Tests**", warn, StringComparison.Ordinal);
        Assert.True(top.IndexOf((string)r["summary"]!, StringComparison.Ordinal) < top.IndexOf('⚠'));
        // The details stay in the setup notes.
        Assert.Contains("⚠ Unsure: the code map was built at 0bffefe7c8", Section(md, "### Setup notes"), StringComparison.Ordinal);

        // Only the flows out of date: only the section they feed.
        var flows = PrReview.Markdown(Review(r => r["stale"] = Arr("the app's flows were built at 0bffefe7c8, not at this change's base 2ce652eb11: where it runs may be off")));
        var only = Top(flows).Split('\n').Single(l => l.StartsWith('⚠'));
        Assert.Contains("**Where it runs**", only, StringComparison.Ordinal);
        Assert.DoesNotContain("**What could break**", only, StringComparison.Ordinal);
    }

    [Fact]
    public void No_warning_line_when_nothing_was_made_at_another_commit()
    {
        Assert.DoesNotContain("⚠", Top(PrReview.Markdown(Review())), StringComparison.Ordinal);
        // No coverage at all is a setup note, not an input made at another commit.
        var md = PrReview.Markdown(Review(r => r["stale"] = Arr("no test coverage recorded (.stangent/coverage.json; `stangent tests coverage` at the base makes it): which tests run the changed code is a guess from the code map")));
        Assert.DoesNotContain("⚠", Top(md), StringComparison.Ordinal);
        Assert.Contains("no test coverage recorded", Section(md, "### Setup notes"), StringComparison.Ordinal);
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
        var where = Section(md, "### Where it runs");
        Assert.Contains("**Validate series**", where, StringComparison.Ordinal);
        Assert.DoesNotContain("Save series", where, StringComparison.Ordinal);
        Assert.DoesNotContain("Add series", where, StringComparison.Ordinal);
        Assert.Contains("3 other flows reach the changed code only through the shared code above (1 ranked critical by the PM)", where, StringComparison.Ordinal);
    }

    [Fact]
    public void A_change_on_no_known_flow_is_said_without_claiming_nothing_runs_it()
    {
        var where = Section(PrReview.Markdown(Review()), "### Where it runs");
        Assert.DoesNotContain("No known flow of the app runs", where, StringComparison.Ordinal);
        Assert.Contains("doesn't mean nothing runs it", where, StringComparison.Ordinal);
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
        Assert.True(At("The chip can't be turned off.") < At("**Also**"));
        Assert.True(At("**Also**") < At("The poster may load twice."));
        // Each says what kind of harm, by AI, and who notices.
        Assert.Contains("**Data lost or wrong:** A failed import deletes the file. *(AI's reading)* Users lose the episode file.", section, StringComparison.Ordinal);
        Assert.Contains("on a flow the PM ranked critical", section, StringComparison.Ordinal);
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
        })), "### What could break");
        var also = many[many.IndexOf("**Also**", StringComparison.Ordinal)..];
        Assert.Contains("10 places outside this change call the changed code directly", also, StringComparison.Ordinal);
        Assert.DoesNotContain("`A.One`", many, StringComparison.Ordinal);
        Assert.Single(also.Split('\n'), l => l.Contains("places outside this change", StringComparison.Ordinal));

        var few = Section(PrReview.Markdown(Review(r => r["impact"]!["dependents"] = Arr(Dep("App.A.One", "✅", "Orders"), Dep("App.B.Two", "🟡", "Queue")))), "### What could break");
        Assert.Contains("`A.One`", few, StringComparison.Ordinal);
        Assert.Contains("*(code map, guessed link)*", few, StringComparison.Ordinal);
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
        Assert.True(footer > md.IndexOf("### Setup notes", StringComparison.Ordinal));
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
        Assert.Contains(Clean, Section(clean, "### Setup notes"), StringComparison.Ordinal);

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
        Assert.Contains("(`src/App/Orders.cs:3, 12`, `src/App/Queue.cs:4`)", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Tests_added_none_is_a_fact_from_the_diff_and_an_unknown_pick_goes_to_the_setup_notes()
    {
        var none = PrReview.Markdown(Review());
        Assert.Contains("Tests added: none.", Section(none, "### Tests"), StringComparison.Ordinal);
        var some = PrReview.Markdown(Review(r => r["tests"]!["testFiles"] = Arr("tests/App/OrdersTests.cs")));
        Assert.Contains("Tests added or edited: `tests/App/OrdersTests.cs`", Section(some, "### Tests"), StringComparison.Ordinal);

        // The map out of date: what to run isn't known, said once in the setup notes, never "no test" in the section.
        var stale = PrReview.Markdown(Review(r =>
        {
            r["stale"] = Arr("test coverage was recorded at 0bffefe7c8, not at this change's base 2ce652eb11: which tests run the changed code may be off");
            r["tests"]!["pick"] = new JsonObject { ["level"] = 1, ["counts"] = new JsonObject { ["picked"] = 0, ["suite"] = 6258 } };
        }));
        var tests = Section(stale, "### Tests");
        Assert.DoesNotContain("Tests to run", tests, StringComparison.Ordinal);
        Assert.DoesNotContain("No test in the suite", tests, StringComparison.Ordinal);
        Assert.Contains("Tests to run: not known", Section(stale, "### Setup notes"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_explainers_own_line_moves_to_the_setup_notes()
    {
        var md = PrReview.Markdown(Review());
        Assert.DoesNotContain("Explained by AI", Section(md, "### What changed"), StringComparison.Ordinal);
        Assert.Contains("Explained by AI: 1 change(s)", Section(md, "### Setup notes"), StringComparison.Ordinal);
    }
    // ---- the fresh check's findings (D61, 2026-12-02) -------------------------------------------------------------------

    [Fact]
    public void One_input_made_at_another_commit_reads_in_the_singular()
    {
        var map = Top(PrReview.Markdown(Review(r => r["stale"] = Arr("the code map was built at 0bffefe7c8, not at this change's base 2ce652eb11: who calls the changed code may be off"))));
        Assert.Contains("⚠ the code map was made at another commit", map, StringComparison.Ordinal);
        var flows = Top(PrReview.Markdown(Review(r => r["stale"] = Arr("the app's flows were built at 0bffefe7c8, not at this change's base 2ce652eb11: where it runs may be off"))));
        Assert.Contains("⚠ the app's flows were made at another commit", flows, StringComparison.Ordinal);
        Assert.Null(PrReview.StaleWarning(Arr("no merge base of main and the head (a shallow clone?): the change is read from main's tip")));
    }

    [Fact]
    public void Only_cosmetic_risks_never_read_as_no_risk_named()
    {
        var section = Section(PrReview.Markdown(Review(r => r["explain"]!["risks"] = Arr(
            Risk("The poster may load twice.", "cosmetic", "Users see a flicker.", "src/App/Queue.cs:4")))), "### What could break");
        Assert.DoesNotContain("No risk named by AI.", section, StringComparison.Ordinal);
        Assert.Contains("only cosmetic ones", section, StringComparison.Ordinal);
        Assert.Contains("The poster may load twice.", section[section.IndexOf("**Also**", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    [Fact]
    public void Flows_reached_only_through_shared_code_never_point_at_a_list_that_isnt_there()
    {
        var where = Section(PrReview.Markdown(Review(r => r["touches"] = new JsonObject
        {
            ["found"] = "touched", ["flows"] = 2,
            ["areas"] = Arr(new JsonObject { ["area"] = "Series", ["flows"] = Arr(Flow("Save series", "click", "critical", "Validate series"), Flow("Add series", "click", null, "Validate series")) }),
        })), "### Where it runs");
        Assert.DoesNotContain("shared code above", where, StringComparison.Ordinal);
        Assert.Contains("2 flows reach the changed code only through shared code (1 ranked critical by the PM)", where, StringComparison.Ordinal);
    }

    [Fact]
    public void A_risk_on_a_critical_flow_is_worse_than_one_of_the_same_kind_elsewhere()
    {
        JsonObject Critical(JsonObject k) { k["onCriticalFlow"] = true; return k; }
        var broken = Review(r => r["explain"]!["risks"] = Arr(
            Risk("The chip can't be turned off.", "broken", "Users see it.", "src/App/Queue.cs:9"),
            Critical(Risk("Saving fails.", "broken", "Users can't save.", "src/App/Orders.cs:12"))));
        Assert.Contains("Worst: saving fails (AI's reading: a feature stops working)", (string)broken["summary"]!, StringComparison.Ordinal);
        var data = Review(r => r["explain"]!["risks"] = Arr(
            Risk("An import may delete the file.", "data", "Users lose it.", "src/App/Queue.cs:9"),
            Critical(Risk("An order may lose its lines.", "data", "Shoppers lose items.", "src/App/Orders.cs:12"))));
        Assert.Contains("Worst: an order may lose its lines", (string)data["summary"]!, StringComparison.Ordinal);
    }
}
