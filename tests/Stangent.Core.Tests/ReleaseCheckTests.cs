using System.Text.Json.Nodes;
using Stangent.Tickets.Release;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>
/// Bar 6 (D650): the release check's head as the owner reads it, made from small records: the summary table, what to do next,
/// each kind's steps, cells that can't split the table, a saved review that never folds shut over a finding.
/// </summary>
public class ReleaseCheckTests
{
    static JsonObject Record(string kind = "release", bool passed = true, params (string Key, string? Title, bool In, string? Why, int Commits)[] tickets)
    {
        var commits = new JsonArray();
        var list = new JsonArray();
        foreach (var t in tickets)
        {
            var ids = new JsonArray();
            for (var i = 0; i < t.Commits; i++) { ids.Add($"{t.Key}-{i}"); commits.Add(new JsonObject { ["short"] = $"{t.Key}-{i}", ["tickets"] = new JsonArray(t.Key) }); }
            list.Add(new JsonObject { ["key"] = t.Key, ["title"] = t.Title, ["in"] = t.In, ["why"] = t.Why, ["commits"] = ids });
        }
        return new JsonObject
        {
            ["kind"] = kind, ["target"] = new JsonObject { ["ref"] = kind == "backMerge" ? "dev" : "uat" }, ["source"] = new JsonObject { ["ref"] = kind == "backMerge" ? "uat" : "dev" },
            ["branch"] = new JsonObject { ["name"] = "release/2026-12-10" },
            ["tests"] = new JsonObject { ["passed"] = passed, ["summary"] = $"Tests on `abc`: the full suite, {(passed ? "passed" : "failed")} in 1s.", ["failed"] = passed ? new JsonArray() : new JsonArray("T.One") },
            ["tickets"] = list, ["commits"] = commits, ["decisions"] = new JsonArray(), ["conflicts"] = new JsonArray(),
            ["ai"] = new JsonObject { ["rewritten"] = new JsonArray() },
        };
    }

    static JsonObject Hold(string ticket, string needs) =>
        new() { ["ticket"] = ticket, ["needs"] = needs, ["kind"] = "added", ["choice"] = "hold", ["why"] = "later" };

    [Fact]
    public void The_summary_is_a_labelled_list_with_no_empty_table_header_and_a_line_break_cannot_end_an_item_early()
    {
        var head = ReleaseRecord.Head(Record(tickets: [("PROJ-1", "Fix a|b", true, null, 1), ("PROJ-9", null, true, null, 2), ("PROJ-2", null, false, "not now | maybe\nnext week", 0)]), null, null);
        Assert.Contains("## Summary\n\n- **Going out:** PROJ-1 Fix a|b (1 commit), PROJ-9 (2 commits)\n- **Not going:** PROJ-2 stays on `dev`: not now | maybe next week\n\n", head);
        Assert.DoesNotContain("| |", head);
    }

    [Fact]
    public void Two_held_back_tickets_are_listed_one_under_the_other()
    {
        var head = ReleaseRecord.Head(Record(tickets: [("PROJ-1", null, true, null, 1), ("PROJ-2", null, false, "later", 0), ("PROJ-3", null, false, "not now", 0)]), null, null);
        Assert.Contains("- **Not going:**\n  - PROJ-2 stays on `dev`: later\n  - PROJ-3 stays on `dev`: not now\n", head);
    }

    [Fact]
    public void Commits_naming_no_ticket_are_named_in_the_merge_step_too_never_hidden_behind_only()
    {
        var record = Record(tickets: [("PROJ-1", null, true, null, 1)]);
        record["commits"]!.AsArray().Add(new JsonObject { ["short"] = "abc1234567", ["tickets"] = new JsonArray() });
        var head = ReleaseRecord.Head(record, null, null);
        Assert.Contains("- **Going out:** PROJ-1 (1 commit), `abc1234567`, naming no ticket\n", head);
        Assert.Contains("It carries PROJ-1, plus 1 commit(s) naming no ticket.", head);
        Assert.DoesNotContain("only", head);
    }

    [Fact]
    public void A_held_back_ticket_whose_needed_ticket_is_held_back_too_says_so_and_never_wasnt_asked_for()
    {
        var record = Record(tickets: [("PROJ-1", null, true, null, 1), ("PROJ-14", null, false, "later", 0), ("PROJ-15", null, false, "later", 0)]);
        record["decisions"]!.AsArray().Add(Hold("PROJ-14", "PROJ-15"));
        var head = ReleaseRecord.Head(record, null, null);
        Assert.Contains("PROJ-14 stays on `dev`: it needs PROJ-15, which is held back too.", head);
        Assert.Contains("`stangent release plan PROJ-14 PROJ-15 --source dev --to uat`", head);
    }

    [Fact]
    public void A_failed_suite_comes_first_in_what_to_do_next()
    {
        var head = ReleaseRecord.Head(Record(passed: false, tickets: [("PROJ-1", null, true, null, 1)]), null, null);
        Assert.Contains("❌ **Tests:** Tests on `abc`: the full suite, failed in 1s. Failing: `T.One`.", head);
        Assert.Contains("1. **Fix the failing tests first:** the branch isn't ready to merge.\n2. **Read and merge this MR into `uat`.**", head);
    }

    [Fact]
    public void A_back_merge_says_what_it_brings_into_dev_and_offers_no_deploy_or_tracker_step()
    {
        var record = Record("backMerge");
        record["commits"]!.AsArray().Add(new JsonObject { ["short"] = "abc1234567", ["tickets"] = new JsonArray() });
        var head = ReleaseRecord.Head(record, null, null);
        Assert.StartsWith("# Back-merge `uat` into `dev` (`release/2026-12-10`)\n\nThe changes on `uat` that `dev` lacks", head);
        Assert.Contains("- **Going out:** `abc1234567`, naming no ticket\n", head);
        Assert.Contains("1. **Read and merge this MR into `dev`.** It carries 1 commit(s).\n\n", head);
        Assert.DoesNotContain("release tickets", head);
        Assert.DoesNotContain("deploys", head);
    }

    [Theory]
    [InlineData("failed", false, "1. **The deploy failed ([the run](https://ci/run/7)):** find out why and fix it, then release again. The tracker isn't told about a failed deploy.")]
    [InlineData("passed", false, "1. **Deployed ([the run](https://ci/run/7)).** `stangent release tickets --branch release/2026-12-10` shows the ticket updates")]
    [InlineData("passed", true, "1. **Nothing left:** deployed, and the tracker was told by bob at 2026-12-10T03:00:00Z.")]
    [InlineData("running", false, "1. **Wait for the deploy:** `stangent release status` reads its result.")]
    public void Once_merged_the_record_says_the_step_it_is_at_never_merge_again(string deploy, bool told, string expected)
    {
        // Bar 6's read: a record of a merged release whose deploy failed still said "Read and merge this MR".
        var record = Record(tickets: [("PROJ-1", null, true, null, 1)]);
        record["dates"] = new JsonObject { ["merged"] = "2026-12-10T02:00:00Z" };
        record["deploy"] = new JsonObject { ["result"] = deploy, ["url"] = "https://ci/run/7" };
        if (told) record["jira"] = new JsonObject { ["by"] = "bob", ["at"] = "2026-12-10T03:00:00Z", ["posted"] = new JsonArray() };
        var steps = ReleaseRecord.Steps(record);
        Assert.StartsWith(expected, steps);
        Assert.DoesNotContain("Read and merge", steps);
    }

    [Fact]
    public void The_records_Markdown_swaps_the_checks_next_steps_for_where_the_release_stands()
    {
        var record = Record(tickets: [("PROJ-1", null, true, null, 1)]);
        var description = ReleaseRecord.Head(record, null, null) + ReleaseRecord.BodyMarker + "\n\n## What each ticket changes\n";
        record["dates"] = new JsonObject { ["built"] = "2026-12-10T01:00:00Z", ["merged"] = "2026-12-10T02:00:00Z" };
        record["deploy"] = new JsonObject { ["result"] = "failed", ["url"] = null };
        record["mr"] = new JsonObject { ["title"] = "Release release/2026-12-10 into uat", ["number"] = 18, ["url"] = "https://x/18", ["description"] = description };
        record["target"]!["commit"] = "a".PadRight(40, 'a');
        record["source"]!["commit"] = "b".PadRight(40, 'b');
        record["branch"]!["base"] = "c".PadRight(40, 'c');
        record["branch"]!["head"] = "d".PadRight(40, 'd');
        record["services"] = new JsonArray();
        record["mergedBy"] = "bob";
        var md = ReleaseRecord.Markdown(record);
        Assert.Contains("## What to do next\n\n1. **The deploy failed:** find out why and fix it", md);
        Assert.DoesNotContain("Read and merge", md);
        Assert.Contains(ReleaseRecord.BodyMarker + "\n\n## What each ticket changes", md);
    }

    [Fact]
    public void A_review_saved_before_bar_6_shows_open_unless_its_headline_says_it_found_nothing()
    {
        Assert.True(ReleaseRecord.SavedReview(new JsonObject { ["reviewText"] = "## Stangent review\n\n**1 thing to check.**\n" })!.Found);
        Assert.False(ReleaseRecord.SavedReview(new JsonObject { ["reviewText"] = "x", ["reviewSummary"] = "Nothing found worth checking." })!.Found);
        Assert.False(ReleaseRecord.SavedReview(new JsonObject { ["reviewText"] = "x", ["reviewFound"] = false })!.Found);
        Assert.Null(ReleaseRecord.SavedReview(new JsonObject()));
    }

    [Fact]
    public void On_a_release_branch_the_stale_warning_says_to_build_the_release_again_not_to_rebase()
    {
        var stale = new JsonArray(new JsonObject { ["when"] = "ahead", ["baseRef"] = "uat", ["inputs"] = new JsonArray("map"), ["files"] = new JsonArray("README.md") });
        var release = PrReview.StaleWarning(stale, releaseBranch: true)!;
        Assert.Contains("`uat` changed `README.md` after this release branch was built", release);
        Assert.Contains("build the release again to read them afresh", release);
        Assert.DoesNotContain("rebase", release);
        Assert.Contains("since this PR started", PrReview.StaleWarning(stale)!);
    }
}
