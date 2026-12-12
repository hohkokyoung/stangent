using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>Phase 6 layer 2 (D539, D555): posting the review to a GitHub PR, answered from saved GitHub answers
/// (<c>tests/fixtures/github/</c>), never the network: the keys, editing instead of reposting, a rebase's line shift, a fork's
/// PR refused, a finding off the diff moved to the summary.</summary>
public class PrPostTests
{
    static readonly string Saved = Path.Combine(DriverRig.RepoRoot, "tests/fixtures/github/crafted");
    /// <summary>GitHub's real answers from bar 2's runs on the private scratch repo (D556), the owner's login replaced.</summary>
    static readonly string Scratch = Path.Combine(DriverRig.RepoRoot, "tests/fixtures/github/scratch");
    const string Head = "1111111111111111111111111111111111111111";
    const string Pr = "repos/owner/scratch/pulls/1";

    /// <summary>GitHub, answering each GET from a saved file (lists: page 1 from the file, later pages empty) and keeping every
    /// write it's sent, answering it as GitHub would.</summary>
    sealed class SavedGitHub(string? dir = null) : IGitHubApi
    {
        readonly Dictionary<string, string> answers = new(StringComparer.Ordinal);
        public List<(string Method, string Path, JsonObject Body)> Sends { get; } = [];
        public List<string> Gets { get; } = [];

        public SavedGitHub Answer(string path, string file) { answers[path] = file; return this; }

        public JsonNode Get(string path)
        {
            Gets.Add(path);
            var q = path.IndexOf('?', StringComparison.Ordinal);
            var bare = q < 0 ? path : path[..q];
            if (q >= 0 && !path.EndsWith("&page=1", StringComparison.Ordinal)) return new JsonArray();
            return answers.TryGetValue(bare, out var file) ? JsonNode.Parse(File.ReadAllText(Path.Combine(dir ?? Saved, file)))!
                : throw new StangentException("not_found", $"no saved answer for GET {bare}", ExitCodes.NotFound);
        }

        public JsonNode Send(string method, string path, JsonObject body)
        {
            Sends.Add((method, path, body));
            return new JsonObject { ["id"] = 9100 + Sends.Count, ["state"] = "COMMENTED", ["html_url"] = $"https://github.com/owner/scratch/pull/1#pullrequestreview-{9100 + Sends.Count}" };
        }
    }

    static SavedGitHub GitHub(string pull = "pull.json", string comments = "empty.json", string reviews = "empty.json") =>
        new SavedGitHub().Answer(Pr, pull).Answer($"{Pr}/files", "files.json").Answer($"{Pr}/comments", comments).Answer($"{Pr}/reviews", reviews);

    /// <summary>A <c>pr-review</c> result with every part the Markdown view reads, and these line comments.</summary>
    static JsonObject Review(params (string Kind, string At, string Body, string Key)[] comments) => new()
    {
        ["contract"] = PrReview.Contract, ["version"] = PrReview.Version, ["base"] = "0000000000000000000000000000000000000000", ["head"] = Head,
        ["summary"] = "This change touches no flow; no ⚠.", ["stale"] = new JsonArray(), ["files"] = new JsonArray(),
        ["touches"] = new JsonObject { ["areas"] = new JsonArray(), ["flows"] = 0 },
        ["impact"] = new JsonObject
        {
            ["dependents"] = new JsonArray(), ["unsure"] = new JsonArray(), ["values"] = new JsonArray(),
            ["reach"] = new JsonObject { ["points"] = 1, ["areas"] = 0 }, ["rulings"] = new JsonObject { ["found"] = "none", ["items"] = new JsonArray() },
        },
        ["tests"] = new JsonObject
        {
            ["pick"] = new JsonObject { ["summary"] = "Level 1.", ["leftOut"] = 0, ["note"] = "shown, not run" },
            ["warnings"] = new JsonArray(), ["notes"] = new JsonArray(), ["important"] = new JsonArray(), ["counts"] = new JsonObject(),
        },
        ["testChanges"] = new JsonArray(), ["linters"] = new JsonObject { ["summary"] = "none" },
        ["standards"] = new JsonObject { ["why"] = "not checked by AI" }, ["fixRuns"] = new JsonArray(),
        ["lineComments"] = new JsonArray([.. comments.Select(c => (JsonNode)new JsonObject { ["kind"] = c.Kind, ["at"] = c.At, ["body"] = c.Body, ["key"] = c.Key })]),
    };

    // Two test-expectation findings and a ⚠ whose line (a step in a changed method) isn't in the PR's diff.
    static readonly (string, string, string, string) RateAssert = ("test-expectation", "tests/App.Tests/TaxTests.cs:9", "This test's assert changed.", "test-expectation:aaaaaaaaaaaa");
    static readonly (string, string, string, string) OfAssert = ("test-expectation", "tests/App.Tests/TaxTests.cs:22", "This test's assert changed.", "test-expectation:bbbbbbbbbbbb");
    static readonly (string, string, string, string) OffDiff = ("untested-critical", "src/App/Tax.cs:15", "⚠ Critical behaviour changed with no real test.", "untested-critical:cccccccccccc");

    static PrPost.Pull Pull(SavedGitHub gh) => PrPost.Open(gh, "owner/scratch", 1);

    [Fact]
    public void A_key_hides_in_the_comment_body_and_reads_back_whatever_else_the_body_holds()
    {
        var body = $"Assert changed.\n\n<!-- a reviewer's own note -->\n{PrPost.Mark("test-expectation:0123abcd4567~2")}";
        Assert.Equal(["test-expectation:0123abcd4567~2"], PrPost.Keys(body));
        Assert.Empty(PrPost.Keys("stangent:key=test-expectation:x, written by a person"));
        Assert.Equal(["test-expectation:aaaaaaaaaaaa"], PrPost.All(GitHub(comments: "comments-run1.json"), $"{Pr}/comments").SelectMany(c => PrPost.Keys((string?)c["body"] ?? "")));
    }

    [Fact]
    public void A_standards_finding_posts_on_its_line_with_its_key_like_any_line_finding()
    {
        // D557: layer 3's findings are line comments with keys, so posting carries them unchanged.
        var gh = GitHub();
        var finding = ("standards", "src/App/Tax.cs:5", "Rule (`.claude/skills/api/SKILL.md`): \"Controllers never touch the database directly.\"", "standards:dddddddddddd");
        var review = Review(finding);
        PrPost.Post(gh, Pull(gh), review);
        // D571: posting gives the review the PR's files view, so each cited line in its tables links there.
        Assert.EndsWith("/pull/1/files", (string)review["diffLink"]!["url"]!, StringComparison.Ordinal);
        var comment = Assert.Single(Assert.Single(gh.Sends).Body["comments"]!.AsArray());
        Assert.Equal(("src/App/Tax.cs", 5), ((string)comment!["path"]!, (int)comment["line"]!));
        Assert.EndsWith(PrPost.Mark("standards:dddddddddddd"), (string)comment["body"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void The_lines_GitHub_takes_a_comment_on_are_the_head_side_lines_of_the_patch()
    {
        var lines = PrPost.DiffLines(PrPost.All(GitHub(), $"{Pr}/files"));
        Assert.Equal([6, 7, 8, 9, 10, 11, 12, 20, 21, 22, 23], lines["tests/App.Tests/TaxTests.cs"]!.Order());
        Assert.Equal([3, 4, 5, 6, 7, 8, 9], lines["src/App/Tax.cs"]!.Order());
        Assert.Null(lines["docs/logo.png"]);   // no patch: a binary or too large
    }

    [Fact]
    public void The_first_run_posts_one_COMMENT_review_with_the_summary_and_each_finding_on_its_line()
    {
        var gh = GitHub();
        var posted = PrPost.Post(gh, Pull(gh), Review(RateAssert, OfAssert, OffDiff));

        var (method, path, body) = Assert.Single(gh.Sends);
        Assert.Equal(("POST", $"{Pr}/reviews"), (method, path));
        Assert.Equal("COMMENT", (string)body["event"]!);
        Assert.Equal(Head, (string)body["commit_id"]!);
        var summary = (string)body["body"]!;
        Assert.StartsWith(PrPost.SummaryMark, summary, StringComparison.Ordinal);
        Assert.Contains("## Stangent review", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("### Line comments", summary, StringComparison.Ordinal);
        var comments = body["comments"]!.AsArray();
        Assert.Equal([("tests/App.Tests/TaxTests.cs", 9), ("tests/App.Tests/TaxTests.cs", 22)], comments.Select(c => ((string)c!["path"]!, (int)c["line"]!)));
        Assert.All(comments, c => Assert.Equal("RIGHT", (string)c!["side"]!));
        Assert.EndsWith(PrPost.Mark("test-expectation:aaaaaaaaaaaa"), (string)comments[0]!["body"]!, StringComparison.Ordinal);
        // The ⚠ whose line isn't in the diff is in the summary, said why, and not posted on a line.
        Assert.Contains("### Not on a line of the diff", summary, StringComparison.Ordinal);
        Assert.Contains("`src/App/Tax.cs:15` (line 15 isn't in the PR's diff)", summary, StringComparison.Ordinal);
        Assert.Equal("posted", (string)posted["summary"]!);
        Assert.Equal(2, posted["lineComments"]!["added"]!.AsArray().Count);
        Assert.Equal("untested-critical:cccccccccccc", (string)posted["lineComments"]!["moved"]![0]!["key"]!);
    }

    // AU.7 (D699): each write to the PR kept as sent, beside the run, when the caller names the repo's root.
    [Fact]
    public void A_posted_review_is_kept_word_for_word_in_the_posted_log()
    {
        var root = Directory.CreateTempSubdirectory("stangent-posted").FullName;
        try
        {
            var gh = GitHub();
            var pull = Pull(gh);
            PrPost.Post(gh, pull, Review(RateAssert, OfAssert, OffDiff), root: root);
            var sent = Assert.Single(gh.Sends).Body;
            var line = Assert.Single(PostedLog.For(root, $"{pull.Repo}#{pull.Number}"));
            Assert.Equal("github", (string?)line["where"]);
            Assert.Equal("review posted", (string?)line["action"]);
            Assert.Equal((string)sent["body"]!, (string?)line["text"]);
            Assert.True(System.Text.Json.Nodes.JsonNode.DeepEquals(sent["comments"], line["lineComments"]));   // the same comments; the log sorts keys
            Assert.Equal(Head, (string?)line["head"]);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void The_posted_summary_ends_in_one_footer_with_what_couldnt_go_on_a_line_above_it()
    {
        // D563 (1): the review's one "points at risk" line closes it; the posting adds its own words after, under one rule.
        var gh = GitHub();
        PrPost.Post(gh, Pull(gh), Review(RateAssert, OfAssert, OffDiff));
        var summary = (string)Assert.Single(gh.Sends).Body["body"]!;
        Assert.Single(summary.Split('\n'), l => l == "---");
        var footer = summary.IndexOf(PrReview.Footer, StringComparison.Ordinal);
        Assert.True(summary.IndexOf("### Not on a line of the diff", StringComparison.Ordinal) < footer);
        Assert.True(footer < summary.IndexOf("Line comments from Stangent on this PR", StringComparison.Ordinal));
    }

    [Fact]
    public void The_posting_line_is_its_own_paragraph_under_the_footer()
    {
        var gh = GitHub();
        PrPost.Post(gh, Pull(gh), Review(RateAssert));
        Assert.Contains(PrReview.Footer + "\n\n_Stangent, for head", (string)Assert.Single(gh.Sends).Body["body"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_review_cut_at_githubs_limit_keeps_one_rule_and_the_footer()
    {
        var review = Review(RateAssert);
        review["stale"] = new JsonArray([.. Enumerable.Range(0, 400).Select(i => (JsonNode)$"the code map was built at {i:D10}, not at this change's base: {new string('x', 200)}")]);
        var gh = GitHub();
        PrPost.Post(gh, Pull(gh), review);
        var summary = (string)Assert.Single(gh.Sends).Body["body"]!;
        Assert.True(summary.Length <= PrPost.BodyLimit);
        Assert.Contains("cut at GitHub's length limit", summary, StringComparison.Ordinal);
        Assert.Single(summary.Split('\n'), l => l == "---");
        Assert.Contains(PrReview.Footer, summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rerun_after_a_push_edits_the_summary_in_place_and_never_posts_a_finding_twice()
    {
        var gh = GitHub(comments: "comments-run1.json", reviews: "reviews-run1.json");
        var posted = PrPost.Post(gh, Pull(gh), Review(RateAssert, OfAssert));

        Assert.Equal(2, gh.Sends.Count);
        var more = gh.Sends[0];
        Assert.Equal(("POST", $"{Pr}/reviews"), (more.Method, more.Path));
        Assert.Equal("COMMENT", (string)more.Body["event"]!);
        Assert.StartsWith(PrPost.MoreMark, (string)more.Body["body"]!, StringComparison.Ordinal);
        // Only the new finding: the rate assert's key is already on the PR (run 1's comment, now outdated).
        var only = Assert.Single(more.Body["comments"]!.AsArray())!;
        Assert.Equal(22, (int)only["line"]!);
        var edit = gh.Sends[1];
        Assert.Equal(("PUT", $"{Pr}/reviews/9001"), (edit.Method, edit.Path));
        Assert.Contains("Line comments from Stangent on this PR: 2", (string)edit.Body["body"]!, StringComparison.Ordinal);
        Assert.Equal("edited", (string)posted["summary"]!);
        Assert.Equal("https://github.com/owner/scratch/pull/1#pullrequestreview-9001", (string)posted["url"]!);
    }

    [Fact]
    public void A_run_with_nothing_new_posts_nothing_and_leaves_the_summary_alone()
    {
        // The PR as GitHub has it after run 2: both findings' keys there, the summary as run 2 wrote it.
        var dir = Directory.CreateTempSubdirectory("stangent-prpost-").FullName;
        try
        {
            var first = GitHub();
            var pull = Pull(first);
            PrPost.Post(first, pull, Review(RateAssert, OfAssert));
            var sent = first.Sends.Single().Body;
            var comments = new JsonArray([.. sent["comments"]!.AsArray().Select(c => (JsonNode)new JsonObject { ["id"] = 1, ["pull_request_review_id"] = 9001, ["body"] = (string)c!["body"]! })]);
            var reviews = new JsonArray(new JsonObject { ["id"] = 9001, ["body"] = (string)sent["body"]!, ["state"] = "COMMENTED", ["html_url"] = "https://github.com/owner/scratch/pull/1#pullrequestreview-9001" });
            File.WriteAllText(Path.Combine(dir, "c.json"), comments.ToJsonString());
            File.WriteAllText(Path.Combine(dir, "r.json"), reviews.ToJsonString());
            var again = GitHub(comments: Path.Combine(dir, "c.json"), reviews: Path.Combine(dir, "r.json"));
            var posted = PrPost.Post(again, pull, Review(RateAssert, OfAssert));
            Assert.Empty(again.Sends);
            Assert.Equal("unchanged", (string)posted["summary"]!);
            Assert.Equal(2, posted["lineComments"]!["already"]!.AsArray().Count);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void A_line_shifted_by_a_rebase_isnt_reposted()
    {
        // Run 1 flagged the rate assert at line 9 (now outdated on GitHub: `line` null, `original_line` 9). After a rebase that
        // added lines above it, the same finding is on line 20, a line of the diff: same key, so nothing is posted for it.
        var gh = GitHub(comments: "comments-run1.json", reviews: "reviews-run1.json");
        var shifted = RateAssert with { Item2 = "tests/App.Tests/TaxTests.cs:20" };
        var posted = PrPost.Post(gh, Pull(gh), Review(shifted));
        Assert.DoesNotContain(gh.Sends, s => s.Body["comments"] is not null);
        Assert.Equal("tests/App.Tests/TaxTests.cs:20", (string)posted["lineComments"]!["already"]![0]!["at"]!);
        Assert.Empty(posted["lineComments"]!["added"]!.AsArray());
    }

    [Fact]
    public void A_key_pasted_into_a_persons_comment_hides_nothing()
    {
        var dir = Directory.CreateTempSubdirectory("stangent-prpost-").FullName;
        try
        {
            // The senior's review 9002 quotes the rate assert's key; only Stangent's own reviews' comments count.
            File.WriteAllText(Path.Combine(dir, "c.json"), new JsonArray(new JsonObject
            {
                ["id"] = 7003, ["pull_request_review_id"] = 9002, ["body"] = $"Not sure about this one {PrPost.Mark("test-expectation:aaaaaaaaaaaa")}",
            }).ToJsonString());
            var gh = GitHub(comments: Path.Combine(dir, "c.json"), reviews: "reviews-run1.json");
            var posted = PrPost.Post(gh, Pull(gh), Review(RateAssert));
            Assert.Equal("test-expectation:aaaaaaaaaaaa", (string)posted["lineComments"]!["added"]![0]!["key"]!);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void The_same_finding_on_two_lines_takes_two_keys_in_file_order()
    {
        var twice = Review(RateAssert, RateAssert with { Item2 = "tests/App.Tests/TaxTests.cs:22" });
        var plan = PrPost.Planned(twice, PrPost.DiffLines(PrPost.All(GitHub(), $"{Pr}/files")), new HashSet<string>(StringComparer.Ordinal));
        Assert.Equal(["test-expectation:aaaaaaaaaaaa", "test-expectation:aaaaaaaaaaaa~2"], plan.Post.Select(f => f.Key));
        // Run 1's comment holds the first; the second is still new.
        var again = PrPost.Planned(twice, PrPost.DiffLines(PrPost.All(GitHub(), $"{Pr}/files")), new HashSet<string>(["test-expectation:aaaaaaaaaaaa"], StringComparer.Ordinal));
        Assert.Equal(["test-expectation:aaaaaaaaaaaa~2"], again.Post.Select(f => f.Key));
    }

    [Theory]
    [InlineData("pull-fork.json", "stranger/scratch")]
    [InlineData("pull-fork-deleted.json", "one since deleted")]
    public void A_fork_PR_is_refused_with_a_clear_message_and_nothing_is_written(string pull, string named)
    {
        var gh = GitHub(pull: pull);
        var e = Assert.Throws<StangentException>(() => PrPost.Open(gh, "owner/scratch", 1));
        Assert.Equal("fork_pr", e.Code);
        Assert.NotEqual(ExitCodes.Ok, e.ExitCode);
        Assert.Contains($"PR #1 comes from a fork ({named})", e.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing was posted", e.Message, StringComparison.Ordinal);
        Assert.Empty(gh.Sends);
        Assert.Equal([Pr], gh.Gets);
    }

    [Fact]
    public void A_review_of_another_head_than_the_PRs_is_refused()
    {
        var gh = GitHub();
        var r = Review(RateAssert);
        r["head"] = "2222222222222222222222222222222222222222";
        var e = Assert.Throws<StangentException>(() => PrPost.Post(gh, Pull(gh), r));
        Assert.Equal("head_mismatch", e.Code);
        Assert.Contains("--head 1111111111", e.Message, StringComparison.Ordinal);
        Assert.Empty(gh.Sends);
    }

    [Fact]
    public void Paths_below_a_stangent_root_get_its_folder_for_GitHub()
    {
        var r = Review(("test-expectation", "App.Tests/TaxTests.cs:9", "x", "test-expectation:dddddddddddd"));
        var plan = PrPost.Planned(r, PrPost.DiffLines(PrPost.All(GitHub(), $"{Pr}/files")), new HashSet<string>(StringComparer.Ordinal), prefix: "tests/");
        Assert.Equal("tests/App.Tests/TaxTests.cs", Assert.Single(plan.Post).Path);
    }

    [Fact]
    public void The_repo_is_CIs_GITHUB_REPOSITORY_else_the_origin_remotes_github_address()
    {
        var dir = Directory.CreateTempSubdirectory("stangent-prpost-git-").FullName;
        try
        {
            void Git(params string[] args)
            {
                var psi = new ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var a in args) psi.ArgumentList.Add(a);
                using var p = Process.Start(psi)!;
                p.WaitForExit();
            }
            Git("init", "-q");
            Assert.Equal("ci/repo", PrPost.Repo(dir, "ci/repo"));
            Assert.Equal("no_github_repo", Assert.Throws<StangentException>(() => PrPost.Repo(dir, null)).Code);
            Git("remote", "add", "origin", "git@github.com:owner/stangent-pr-scratch.git");
            Assert.Equal("owner/stangent-pr-scratch", PrPost.Repo(dir, null));
            Git("remote", "set-url", "origin", "https://github.com/owner/my.repo");
            Assert.Equal("owner/my.repo", PrPost.Repo(dir, ""));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // ---- GitHub's real answers, saved from bar 2's runs on the scratch repo ------------------------------------------------

    const string ScratchPr = "repos/owner/stangent-pr-scratch/pulls/1";

    [Fact]
    public void Replayed_from_the_scratch_repo_a_rebased_head_edits_the_summary_and_reposts_nothing()
    {
        // The PR as GitHub answered before run 4 (after run 3), the head after the rebase, and run 4's review: both findings
        // moved six lines down (10 → 16, 16 → 22) and keep their keys.
        var gh = new SavedGitHub(Scratch).Answer(ScratchPr, "pull-run4.json").Answer($"{ScratchPr}/files", "files-run4.json")
            .Answer($"{ScratchPr}/comments", "comments-run3.json").Answer($"{ScratchPr}/reviews", "reviews-run3.json");
        var review = JsonNode.Parse(File.ReadAllText(Path.Combine(Scratch, "review-run4.json")))!.AsObject();
        var posted = PrPost.Post(gh, PrPost.Open(gh, "owner/stangent-pr-scratch", 1), review);
        var (method, path, _) = Assert.Single(gh.Sends);
        Assert.Equal("PUT", method);
        Assert.EndsWith("/reviews/6106155530", path, StringComparison.Ordinal);
        Assert.Equal(["tests/App.Tests/TaxTests.cs:16", "tests/App.Tests/TaxTests.cs:22"], posted["lineComments"]!["already"]!.AsArray().Select(a => (string)a!["at"]!));
        Assert.Empty(posted["lineComments"]!["added"]!.AsArray());
    }

    [Theory]
    [InlineData("pull-run1-fork.json", "stranger/stangent-pr-scratch")]
    [InlineData("pull-run1-fork-deleted.json", "one since deleted")]
    public void Replayed_from_the_scratch_repo_a_fork_PR_is_refused(string pull, string named)
    {
        // Bar 2 (d): run 1's real PR answer with its head repo another owner's, or gone (a real fork needs a second account).
        var gh = new SavedGitHub(Scratch).Answer(ScratchPr, pull);
        var e = Assert.Throws<StangentException>(() => PrPost.Open(gh, "owner/stangent-pr-scratch", 1));
        Assert.Equal(("fork_pr", ExitCodes.Failed), (e.Code, e.ExitCode));
        Assert.Contains($"comes from a fork ({named}), not from owner/stangent-pr-scratch itself", e.Message, StringComparison.Ordinal);
        Assert.Contains("Nothing was posted", e.Message, StringComparison.Ordinal);
        Assert.Empty(gh.Sends);
    }
}
