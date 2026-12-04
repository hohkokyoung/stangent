using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Flows;
using Stangent.Tickets.Ci;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>Phase 7 layer 1 (D578–D593, phases/7-cicd.md): the CI jobs' own logic, with fakes for the test runner and GitHub.</summary>
public class CiJobTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-ci-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // ---- fakes ----------------------------------------------------------------------------------------------------------------

    sealed class FakeRunner(params CommandResult[] answers) : ICommandRunner
    {
        public List<string> Commands { get; } = [];
        /// <summary>Run before each answer: writes what the runner would (its TRX files).</summary>
        public Action<int, string>? Before { get; init; }
        int next;
        public Task<CommandResult> RunAsync(string command, string cwd, TimeSpan timeout, IReadOnlyDictionary<string, string>? env = null, CancellationToken ct = default)
        {
            Commands.Add(command);
            Before?.Invoke(next, cwd);
            return Task.FromResult(answers[Math.Min(next++, answers.Length - 1)]);
        }
        public IRunningProcess Start(string command, string cwd, IReadOnlyDictionary<string, string>? env = null) => throw new NotSupportedException();
    }

    /// <summary>GitHub with a PR's conversation comments and a script of failures for the next calls.</summary>
    sealed class FakeGitHub : IGitHubApi
    {
        public JsonArray Comments { get; } = [];
        public List<string> Calls { get; } = [];
        public Queue<StangentException> Fail { get; } = new();
        long id = 100;

        public JsonNode Get(string path)
        {
            Calls.Add("GET " + path);
            if (Fail.TryDequeue(out var e)) throw e;
            if (path.Contains("/issues/12/comments", StringComparison.Ordinal)) return path.Contains("page=1", StringComparison.Ordinal) || !path.Contains("page=", StringComparison.Ordinal) ? Comments.DeepClone() : new JsonArray();
            return new JsonObject();
        }

        public JsonNode Send(string method, string path, JsonObject body)
        {
            Calls.Add($"{method} {path}");
            if (Fail.TryDequeue(out var e)) throw e;
            if (method == "POST" && path.EndsWith("/issues/12/comments", StringComparison.Ordinal))
                Comments.Add(new JsonObject { ["id"] = ++id, ["body"] = (string)body["body"]!, ["user"] = new JsonObject { ["login"] = "github-actions[bot]" }, ["html_url"] = $"u{id}" });
            if (method == "PATCH")
            {
                var target = long.Parse(path.Split('/')[^1]);
                foreach (var c in Comments.OfType<JsonObject>().Where(c => (long)c["id"]! == target)) c["body"] = (string)body["body"]!;
            }
            return new JsonObject { ["html_url"] = "u" };
        }
    }

    static readonly PrPost.Pull Pull = new("o/r", 12, "abcdef1234567890", "base", "main", "https://github.com/o/r/pull/12");

    /// <summary>What each run adds to the command: its TRX files, read for the counts.</summary>
    static string Trx(string root) => $" --results-directory '{Path.Combine(root, ".stangent", "ci", "trx")}' --logger trx";

    static CommandResult Ok(string output = "Passed!  - Failed:     0, Passed:    40, Skipped:     0, Total:    40") => new(0, output, false, 61_000);
    static CommandResult Fails(string output) => new(1, output, false, 30_000);

    static JsonObject Pick(int level, string[] targeted, string[]? related = null, string[]? graphTests = null, double share = 0.1) => new()
    {
        ["level"] = level,
        ["targeted"] = new JsonArray([.. targeted.Select(c => (JsonNode)new JsonObject { ["class"] = c })]),
        ["related"] = new JsonArray([.. (related ?? []).Select(c => (JsonNode)new JsonObject { ["class"] = c })]),
        ["graphTests"] = new JsonArray([.. (graphTests ?? []).Select(t => (JsonNode)t)]),
        ["rules"] = new JsonArray(),
        ["counts"] = new JsonObject { ["share"] = share },
    };

    StangentRepo Repo()
    {
        File.WriteAllText(Path.Combine(root, "stangent.yaml"), "version: 1\n");
        return StangentRepo.Discover(root);
    }

    // ---- the plan a pick asks for ---------------------------------------------------------------------------------------------

    [Fact]
    public void A_pick_becomes_a_filter_of_its_classes_and_the_CSharp_cases_the_graph_reached()
    {
        var plan = CiTests.PlanFor(Pick(2, ["App.Tests.TotalFixture"], ["App.Tests.CheckoutFixture"],
            ["Tests|M:App.Tests.GraphOnlyFixture.Total_sums()", "web|src/app/total.spec.ts#sums"]));
        Assert.Equal("some", plan.Run);
        Assert.Equal(["App.Tests.CheckoutFixture", "App.Tests.GraphOnlyFixture", "App.Tests.TotalFixture"], plan.Classes);
        Assert.Equal("FullyQualifiedName~App.Tests.CheckoutFixture.|FullyQualifiedName~App.Tests.GraphOnlyFixture.|FullyQualifiedName~App.Tests.TotalFixture.", plan.Filter);
        // A frontend case can't run in dotnet test: listed, never silently dropped (D111).
        Assert.Equal(["web|src/app/total.spec.ts#sums"], plan.NotRun);
        // Level 1 leaves the related classes out.
        Assert.Equal(["App.Tests.TotalFixture"], CiTests.PlanFor(Pick(1, ["App.Tests.TotalFixture"], ["App.Tests.CheckoutFixture"])).Classes);
    }

    [Fact]
    public void Level_three_a_huge_pick_and_an_empty_one_run_the_full_suite_or_nothing()
    {
        var full = Pick(3, []);
        full["rules"] = new JsonArray(new JsonObject { ["rule"] = "build", ["why"] = "a build file changed (App.csproj)" });
        Assert.Equal(("all", "the full suite: a build file changed (App.csproj)"), (CiTests.PlanFor(full).Run, CiTests.PlanFor(full).Why));
        var many = Pick(2, [.. Enumerable.Range(0, 2000).Select(i => $"App.Tests.Some.Long.Namespace.Fixture{i}")]);
        Assert.Equal("all", CiTests.PlanFor(many).Run);
        Assert.Equal("none", CiTests.PlanFor(Pick(1, [])).Run);
        Assert.Equal("all", CiTests.PlanFor(CiTests.Full()).Run);
    }

    // ---- the tests job ----------------------------------------------------------------------------------------------------------

    [Fact]
    public void Failing_tests_post_one_line_edited_in_place_run_nothing_else_and_a_later_pass_edits_it()
    {
        // Bar 1 (c), D579: failing tests start no AI call: the only command run is the project's own test command.
        var repo = Repo();
        var gh = new FakeGitHub();
        var runner = new FakeRunner(Fails("  Failed App.Tests.TotalFixture.Sums [12 ms]\nFailed!  - Failed:     1, Passed:    39, Skipped:     0, Total:    40"));
        var r = CiTests.Run(repo, "abcdef1234567890", new CiTests.Options(() => Pick(1, ["App.Tests.TotalFixture"]), "dotnet test App.sln", runner,
            Post: (gh, Pull, "github-actions[bot]"), RetryWait: TimeSpan.Zero));
        Assert.False((bool)r["passed"]!);
        Assert.Equal(["dotnet test App.sln --filter 'FullyQualifiedName~App.Tests.TotalFixture.'" + Trx(root)], runner.Commands);
        Assert.DoesNotContain(runner.Commands, c => c.Contains("claude", StringComparison.Ordinal) || c.Contains("pr-review", StringComparison.Ordinal));
        var line = (string)gh.Comments.Single()!["body"]!;
        Assert.Contains("Tests failed on `abcdef1234`: the review runs once they pass. Failing: `App.Tests.TotalFixture.Sums`.", line, StringComparison.Ordinal);
        Assert.Equal((1, 40), ((int)r["counts"]!["failed"]!, (int)r["counts"]!["total"]!));
        Assert.Contains("failed in 30s (1 of 40): App.Tests.TotalFixture.Sums", (string)r["summary"]!, StringComparison.Ordinal);

        // The same push again: the line is unchanged, not posted twice. Then a fix passes and edits it.
        CiTests.Run(repo, "abcdef1234567890", new CiTests.Options(() => Pick(1, ["App.Tests.TotalFixture"]), "dotnet test App.sln", runner, Post: (gh, Pull, "github-actions[bot]")));
        Assert.Single(gh.Comments);
        var pass = CiTests.Run(repo, "1111111111aaaa", new CiTests.Options(() => Pick(1, ["App.Tests.TotalFixture"]), "dotnet test App.sln", new FakeRunner(Ok()), Post: (gh, Pull, "github-actions[bot]")));
        Assert.True((bool)pass["passed"]!);
        Assert.Contains("Tests passed on `1111111111`: the review follows.", (string)gh.Comments.Single()!["body"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_push_that_runs_no_test_says_nothing_ran_never_passed_and_the_summary_is_an_annotation_in_Actions()
    {
        // D606: the fork trial's PR #1 said "Tests passed" when no test ran; its run page said only "exit code 1" on failures.
        var repo = Repo();
        var gh = new FakeGitHub();
        CiTests.Run(repo, "abcdef1234567890", new CiTests.Options(() => Pick(1, ["App.Tests.TotalFixture"]), "dotnet test", new FakeRunner(Fails("  Failed App.Tests.TotalFixture.Sums [1 ms]")),
            Post: (gh, Pull, "github-actions[bot]"), RetryWait: TimeSpan.Zero));
        CiTests.Run(repo, "2222222222bbbb", new CiTests.Options(() => Pick(1, []), "dotnet test", new FakeRunner(Ok()), Post: (gh, Pull, "github-actions[bot]")));
        var line = (string)gh.Comments.Single()!["body"]!;
        Assert.Contains("No test runs this change's code on `2222222222`: nothing ran.", line, StringComparison.Ordinal);
        Assert.DoesNotContain("passed", line, StringComparison.Ordinal);

        var summary = Path.Combine(root, "summary.md");
        var outw = new StringWriter();
        CiSummary.Write("Tests on `x`: failed 50% of 100", "error", k => k switch { "GITHUB_STEP_SUMMARY" => summary, "GITHUB_ACTIONS" => "true", _ => null }, outw);
        Assert.Equal("::error title=Stangent::Tests on `x`: failed 50%25 of 100", outw.ToString().Trim());
        Assert.Equal("Tests on `x`: failed 50% of 100", File.ReadAllText(summary).Trim());
        var quiet = new StringWriter();
        CiSummary.Write("y", "notice", k => k == "GITHUB_STEP_SUMMARY" ? summary : null, quiet);
        Assert.Equal("", quiet.ToString());   // a laptop: no annotation
    }

    [Fact]
    public void A_pass_with_no_failing_line_posts_nothing_and_another_accounts_line_is_never_edited()
    {
        // D585: a developer's own line stays theirs; CI posts its own beside it.
        var repo = Repo();
        var gh = new FakeGitHub();
        CiTests.Run(repo, "abcdef1234567890", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", new FakeRunner(Ok()), Post: (gh, Pull, "github-actions[bot]")));
        Assert.Empty(gh.Comments);
        gh.Comments.Add(new JsonObject { ["id"] = 7L, ["body"] = CiTests.Mark + "\nTests failed on `x`", ["user"] = new JsonObject { ["login"] = "alice" } });
        CiTests.Run(repo, "abcdef1234567890", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", new FakeRunner(Fails("boom")), Post: (gh, Pull, "github-actions[bot]")));
        Assert.Equal(2, gh.Comments.Count);
        Assert.Equal(CiTests.Mark + "\nTests failed on `x`", (string)gh.Comments[0]!["body"]!);
    }

    [Fact]
    public void When_Stangent_cannot_pick_the_full_suite_runs_and_says_why()
    {
        var runner = new FakeRunner(Ok());
        var r = CiTests.Run(Repo(), "abc", new CiTests.Options(() => throw new StangentException("no_graph", "the map didn't build"), "dotnet test", runner, RepoFilter: "Category!=Integration"));
        Assert.Equal("all", (string)r["run"]!);
        Assert.Contains("Stangent couldn't pick the tests (the map didn't build)", (string)r["why"]!, StringComparison.Ordinal);
        Assert.Equal(["dotnet test --filter 'Category!=Integration'" + Trx(root)], runner.Commands);
    }

    [Fact]
    public void The_repos_own_test_filter_is_kept_beside_the_pick()
    {
        var runner = new FakeRunner(Ok());
        CiTests.Run(Repo(), "abc", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", runner, RepoFilter: "Category!=Integration"));
        Assert.Equal(["dotnet test --filter '(Category!=Integration)&(FullyQualifiedName~A.B.)'" + Trx(root)], runner.Commands);
    }

    [Fact]
    public void A_restore_that_cant_reach_the_feed_is_retried_once_and_failing_tests_never_are()
    {
        // Bar 1 (d), D584 (3).
        var restore = new FakeRunner(Fails("error NU1301: Unable to load the service index for source https://api.nuget.org/v3/index.json."), Ok());
        var r = CiTests.Run(Repo(), "abc", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", restore, RetryWait: TimeSpan.Zero));
        Assert.Equal(2, restore.Commands.Count);
        Assert.True((bool)r["passed"]! && (bool)r["retried"]!);
        Assert.Contains("Retried once after a passing fault.", (string)r["summary"]!, StringComparison.Ordinal);

        // A test whose own message says "timed out" failed for real: run once.
        var real = new FakeRunner(Fails("  Failed A.B.Waits [5 s]\n  Error Message: the operation timed out"), Ok());
        var r2 = CiTests.Run(Repo(), "abc", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", real, RetryWait: TimeSpan.Zero));
        Assert.Single(real.Commands);
        Assert.False((bool)r2["passed"]!);
    }

    [Fact]
    public void GitHub_is_asked_once_more_on_a_passing_fault_and_never_on_a_refusal()
    {
        // Bar 1 (d), D584 (3).
        var gh = new FakeGitHub();
        gh.Fail.Enqueue(new StangentException("github_failed", "GitHub refused `api repos/o/r/pulls/12`: Bad Gateway (HTTP 502)."));
        var api = new RetryingGitHubApi(gh, TimeSpan.Zero);
        api.Get("repos/o/r/pulls/12");
        Assert.Equal((2, 1), (gh.Calls.Count, api.Retries));

        gh.Fail.Enqueue(new StangentException("not_found", "GitHub refused `api repos/o/r/pulls/99`: Not Found (HTTP 404)."));
        Assert.Throws<StangentException>(() => api.Get("repos/o/r/pulls/99"));
        Assert.Equal((3, 1), (gh.Calls.Count, api.Retries));
        gh.Fail.Enqueue(new StangentException("github_failed", "GitHub refused `api -X POST repos/o/r/pulls/12/reviews`: Validation Failed (HTTP 422)."));
        Assert.Throws<StangentException>(() => api.Send("POST", "repos/o/r/pulls/12/reviews", []));
        Assert.Equal(1, api.Retries);
        // A write that timed out may have been made: never sent twice. One GitHub answered "busy" to is.
        gh.Fail.Enqueue(new StangentException("github_failed", "`gh repos/o/r/issues/12/comments` took longer than 60 s."));
        Assert.Throws<StangentException>(() => api.Send("POST", "repos/o/r/issues/12/comments", []));
        Assert.Equal(1, api.Retries);
        gh.Fail.Enqueue(new StangentException("github_failed", "GitHub refused `api -X POST repos/o/r/issues/12/comments`: Service Unavailable (HTTP 503)."));
        api.Send("POST", "repos/o/r/issues/12/comments", new JsonObject { ["body"] = "x" });
        Assert.Equal(2, api.Retries);
    }

    const string TrxFile = """
        <?xml version="1.0" encoding="utf-8"?>
        <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>
          <UnitTestResult testName="Sums" outcome="Passed" /><UnitTestResult testName="Rounds" outcome="Failed" />
          <UnitTestResult testName="Skips" outcome="NotExecuted" />
        </Results></TestRun>
        """;

    [Fact]
    public void The_counts_come_from_the_runners_TRX_files_not_the_printed_tail()
    {
        // Smoke run on Sonarr: the printed output is cut to its tail, so it counted 42 of hundreds of tests.
        var runner = new FakeRunner(Fails("…only the tail…\nFailed!  - Failed:     1, Passed:     1, Skipped:     0, Total:     2"))
        {
            Before = (_, cwd) =>
            {
                File.WriteAllText(Path.Combine(cwd, ".stangent", "ci", "trx", "a.trx"), TrxFile);
                Directory.CreateDirectory(Path.Combine(cwd, ".stangent", "ci", "trx", "b"));
                File.WriteAllText(Path.Combine(cwd, ".stangent", "ci", "trx", "b", "b.trx"), TrxFile);
            },
        };
        var r = CiTests.Run(Repo(), "abc", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", runner));
        Assert.Equal((6, 2, 2), ((int)r["counts"]!["total"]!, (int)r["counts"]!["passed"]!, (int)r["counts"]!["failed"]!));
        Assert.Equal(["Rounds"], r["failed"]!.AsArray().Select(x => (string)x!));
    }

    [Fact]
    public void A_picked_filter_that_runs_no_test_runs_the_full_suite_instead()
    {
        // Fresh check: a class the runner names differently matches nothing, and dotnet test passes with nothing checked.
        var runner = new FakeRunner(Ok("No test matches the given testcase filter"), Ok());
        var r = CiTests.Run(Repo(), "abc", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", runner));
        Assert.Equal(2, runner.Commands.Count);
        Assert.Equal("dotnet test" + Trx(root), runner.Commands[1]);
        Assert.Equal("all", (string)r["run"]!);
        Assert.Contains("the picked filter ran no test (1 class(es) named)", (string)r["why"]!, StringComparison.Ordinal);
    }

    // D595: Microsoft.Testing.Platform takes neither VSTest's --filter nor its TRX logger; with them it runs no test, exit 5.
    const string MtpNoneRan = "T.dll (net10.0) Zero tests ran\nExit code: 5\nTest run summary: Zero tests ran\n  total: 0\n  failed: 0\n  succeeded: 0\n  skipped: 0\n";
    const string MtpFailed = "failed Ns.Fixture.Bad (13ms)\n  from T.dll\n  Assert.Equal() Failure\nfailed Ns.Fixture+Inner.Nested(a: 1, b: 2) (10ms)\n" +
                             "T.dll (net10.0|arm64) failed with 2 error(s) (1s 111ms)\nTest run summary: Failed!\n  total: 3\n  failed: 2\n  succeeded: 1\n  skipped: 0\n";

    [Fact]
    public void Nothing_kept_on_a_fresh_checkout_with_no_stangent_folder_saves_nothing_and_does_not_throw()
    {
        // The fork trial's first merge run: a fresh checkout has no .stangent/pr/, and every re-review failed there.
        var fresh = Path.Combine(root, "fresh");
        Directory.CreateDirectory(fresh);
        PrKept.Save(fresh, null);
        Assert.False(Directory.Exists(Path.Combine(fresh, ".stangent", "pr")));
    }

    [Fact]
    public void A_pick_with_blind_spots_that_reaches_no_test_runs_the_full_suite()
    {
        // D606: Stangent's own uncertainty never skips a test.
        var pick = Pick(2, []);
        pick["blindSpots"] = new JsonArray(new JsonObject { ["why"] = "changed lines the graph has no point for (A.cs)", ["at"] = "A.cs" });
        var plan = CiTests.PlanFor(pick);
        Assert.Equal("all", plan.Run);
        Assert.Contains("couldn't place every changed line", plan.Why, StringComparison.Ordinal);
        Assert.Equal("none", CiTests.PlanFor(Pick(1, [])).Run);
    }

    [Fact]
    public void A_repo_whose_global_json_runs_tests_on_Microsoft_Testing_Platform_runs_its_test_command_alone()
    {
        var repo = Repo();
        File.WriteAllText(Path.Combine(root, "global.json"), "{ \"sdk\": { \"version\": \"10.0.100\" }, \"test\": { \"runner\": \"Microsoft.Testing.Platform\" } }");
        var runner = new FakeRunner(new CommandResult(2, MtpFailed, false, 30_000));
        var r = CiTests.Run(repo, "abc", new CiTests.Options(() => Pick(1, ["Ns.Fixture"]), "dotnet test", runner));
        Assert.Equal(["dotnet test"], runner.Commands);
        Assert.Equal("all", (string)r["run"]!);
        Assert.Contains("Microsoft.Testing.Platform", (string)r["why"]!, StringComparison.Ordinal);
        Assert.False((bool)r["passed"]!);
        Assert.Equal((3, 1, 2), ((int)r["counts"]!["total"]!, (int)r["counts"]!["passed"]!, (int)r["counts"]!["failed"]!));
        Assert.Equal(["Ns.Fixture.Bad", "Ns.Fixture+Inner.Nested(a: 1, b: 2)"], r["failed"]!.AsArray().Select(x => (string)x!));
    }

    [Fact]
    public void A_runner_that_runs_no_test_and_exits_5_with_VSTest_arguments_gets_the_test_command_alone_not_a_false_red()
    {
        // Microsoft.Testing.Platform switched on in a project file: global.json says nothing. Filter → none; full with TRX → none.
        var runner = new FakeRunner(new CommandResult(5, MtpNoneRan, false, 500), new CommandResult(5, MtpNoneRan, false, 500),
            new CommandResult(0, "Test run summary: Passed!\n  total: 40\n  failed: 0\n  succeeded: 40\n  skipped: 0\n", false, 60_000));
        var r = CiTests.Run(Repo(), "abc", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", runner));
        Assert.Equal(["dotnet test --filter 'FullyQualifiedName~A.B.'" + Trx(root), "dotnet test" + Trx(root), "dotnet test"], runner.Commands);
        Assert.True((bool)r["passed"]!);
        Assert.Equal(40, (int)r["counts"]!["total"]!);
        Assert.Equal("all", (string)r["run"]!);
    }

    [Fact]
    public void A_build_that_failed_ran_no_test_and_is_red_without_a_second_run()
    {
        var runner = new FakeRunner(Fails("A.cs(3,1): error CS1002: ; expected\nBuild FAILED."), Ok());
        var r = CiTests.Run(Repo(), "abc", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", runner));
        Assert.Single(runner.Commands);
        Assert.False((bool)r["passed"]!);
    }

    [Fact]
    public void The_counts_and_failing_names_are_read_from_Microsoft_Testing_Platforms_output()
    {
        Assert.Equal(new CiTests.TestCounts(3, 1, 2), CiTests.Counts(MtpFailed));
        Assert.Equal(["Ns.Fixture.Bad", "Ns.Fixture+Inner.Nested(a: 1, b: 2)"], CiTests.FailedNames(MtpFailed));
        Assert.Equal(new CiTests.TestCounts(0, 0, 0), CiTests.Counts(MtpNoneRan));
    }

    [Fact]
    public void A_feed_warning_beside_a_real_failing_test_is_not_retried_and_a_nested_class_is_named_both_ways()
    {
        var runner = new FakeRunner(Fails("warning NU1801: Unable to load the service index for source x\n  Failed A.B.Rounds [1 ms]\nFailed!  - Failed:     1, Passed:     3, Skipped:     0, Total:     4"), Ok());
        CiTests.Run(Repo(), "abc", new CiTests.Options(() => Pick(1, ["A.B"]), "dotnet test", runner, RetryWait: TimeSpan.Zero));
        Assert.Single(runner.Commands);
        Assert.Equal("FullyQualifiedName~Ns.Outer+Inner.|FullyQualifiedName~Ns.Outer.Inner.", CiTests.PlanFor(Pick(1, ["Ns.Outer+Inner"])).Filter);
    }

    [Fact]
    public void The_counts_and_failing_names_are_read_from_dotnet_tests_output()
    {
        var output = "  Failed Ns.A.One [1 ms]\n  Failed Ns.A.One [1 ms]\n  Failed Ns.B.Two(1) [3 ms]\n" +
                     "Failed!  - Failed:     2, Passed:    10, Skipped:     1, Total:    13, Duration: 1 s - A.dll\n" +
                     "Passed!  - Failed:     0, Passed:     5, Skipped:     0, Total:     5, Duration: 1 s - B.dll\n";
        Assert.Equal(new CiTests.TestCounts(18, 15, 2), CiTests.Counts(output));
        Assert.Equal(["Ns.A.One", "Ns.B.Two(1)"], CiTests.FailedNames(output));
    }

    // ---- who posts (D585) ---------------------------------------------------------------------------------------------------------

    [Fact]
    public void Each_account_finds_only_its_own_summary_and_CIs_built_in_token_is_github_actions()
    {
        var reviews = new List<JsonObject>
        {
            new() { ["id"] = 1L, ["body"] = PrPost.SummaryMark + "\nalice's", ["user"] = new JsonObject { ["login"] = "alice" } },
            new() { ["id"] = 2L, ["body"] = PrPost.SummaryMark + "\nCI's", ["user"] = new JsonObject { ["login"] = "github-actions[bot]" } },
        };
        Assert.Equal(2L, (long)PrPost.Summary(reviews, "github-actions[bot]")!["id"]!);
        Assert.Equal(1L, (long)PrPost.Summary(reviews, "Alice")!["id"]!);
        Assert.Null(PrPost.Summary(reviews, "bob"));
        Assert.Equal(1L, (long)PrPost.Summary(reviews, null)!["id"]!);
        var env = new Dictionary<string, string> { ["GITHUB_ACTIONS"] = "true" };
        Assert.Equal("github-actions[bot]", PrPost.Me(new FakeGitHub(), k => env.GetValueOrDefault(k)));
        env["STANGENT_GITHUB_LOGIN"] = "stangent-bot";
        Assert.Equal("stangent-bot", PrPost.Me(new FakeGitHub(), k => env.GetValueOrDefault(k)));
    }

    // ---- the kept AI sections (D581 (2)) ------------------------------------------------------------------------------------------

    [Fact]
    public void The_AI_sections_ride_hidden_in_the_summary_and_come_back_whole()
    {
        var review = new JsonObject
        {
            ["head"] = "abc", ["changeKey"] = "0123456789abcdef",
            ["explain"] = new JsonObject { ["explained"] = true, ["cap"] = 1, ["changes"] = new JsonArray(new JsonObject { ["before"] = "a", ["after"] = "b" }) },
            ["standards"] = new JsonObject { ["checked"] = true, ["cap"] = 1 },
            ["lineComments"] = new JsonArray(
                new JsonObject { ["kind"] = PrStandards.Kind, ["at"] = "a.cs:3", ["body"] = "rule", ["key"] = "standards:x" },
                new JsonObject { ["kind"] = "linter", ["at"] = "a.cs:4", ["body"] = "lint", ["key"] = "linter:y" }),
        };
        var block = PrKept.Block(review);
        var kept = PrKept.Read("summary text\n" + block + "\n")!;
        Assert.Equal("0123456789abcdef", (string)kept["key"]!);
        Assert.Equal(review["explain"]!.ToJsonString(), kept["explain"]!.ToJsonString());
        Assert.Equal("standards:x", (string)kept["standardsComments"]![0]!["key"]!);
        Assert.Single(kept["standardsComments"]!.AsArray());
        // Nothing paid for (no cap), or an AI step still under way: nothing kept.
        Assert.Equal("", PrKept.Block(new JsonObject { ["changeKey"] = "0123456789abcdef", ["explain"] = new JsonObject { ["explained"] = false } }));
        review["next"] = new JsonObject();
        Assert.Equal("", PrKept.Block(review));
        Assert.Null(PrKept.Read("<!-- stangent:kept 0123456789abcdef bm90IGd6aXA= -->"));
    }

    // ---- the merge run ----------------------------------------------------------------------------------------------------------

    void Git(params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, $"git {string.Join(' ', args)}: {p.StandardError.ReadToEnd()}");
    }

    void Write(string rel, string text)
    {
        var path = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    string Commit()
    {
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=dev@example.com", "commit", "-q", "-m", "c");
        return Stangent.Graph.Git.Head(root);
    }

    static Flow Checkout() => new()
    {
        Id = "click-checkout", Name = "Check out", Kind = "click",
        Start = new StartInfo("click", new At("src/Orders.cs", 10, ""), "App|M:Orders.Checkout()", []),
        Actor = new Actor("user", "", null, false),
    };

    [Fact]
    public void Without_coverage_a_saved_tested_by_is_kept_where_its_code_did_not_change()
    {
        // D592 (2): a CI rebuild has no coverage; the saved flow's "tested by" survives unless its own file changed since.
        Git("init", "-q");
        Write("src/Orders.cs", "class Orders {}\n");
        Write("src/Other.cs", "class Other {}\n");
        var measured = new JsonObject { ["measured"] = true, ["grain"] = "test-class", ["count"] = 2, ["classes"] = new JsonArray("A", "B"), ["checks"] = new JsonArray("A") };
        Write("specs/areas/orders/click-checkout.json", new JsonObject
        {
            ["scenarios"] = new JsonArray(new JsonObject { ["name"] = "main path", ["testedBy"] = measured.DeepClone() }),
        }.ToJsonString());
        var flowsAt = Commit();
        Write("specs/flows/index.json", new JsonObject
        {
            ["commit"] = flowsAt,
            ["flows"] = new JsonArray(new JsonObject { ["id"] = "click-checkout", ["file"] = "specs/areas/orders/click-checkout.json" }),
        }.ToJsonString());
        Commit();

        Write("src/Other.cs", "class Other { int x; }\n");
        Commit();
        var flow = Checkout();
        flow.Scenarios.Add(new Scenario("main path", [], null) { NotMeasured = TestedBy.NoCoverage });
        TestedBy.Carry([flow], root);
        Assert.Equal(measured.ToJsonString(), flow.Scenarios[0].Carried!.ToJsonString());
        Assert.Null(flow.Scenarios[0].NotMeasured);

        Write("src/Orders.cs", "class Orders { int y; }\n");
        Commit();
        var again = Checkout();
        again.Scenarios.Add(new Scenario("main path", [], null) { NotMeasured = TestedBy.NoCoverage });
        TestedBy.Carry([again], root);
        Assert.Null(again.Scenarios[0].Carried);
        Assert.StartsWith($"not measured since {flowsAt[..7]}: its code changed", again.Scenarios[0].NotMeasured, StringComparison.Ordinal);
    }

    /// <summary>GitHub with open PRs, each with its head and the conversation comments on it.</summary>
    sealed class OpenPrsGitHub(string head, Dictionary<int, string[]> comments) : IGitHubApi
    {
        public JsonNode Get(string path)
        {
            if (path.Contains("page=", StringComparison.Ordinal) && !path.Contains("page=1", StringComparison.Ordinal)) return new JsonArray();
            if (path.StartsWith("repos/o/r/pulls?", StringComparison.Ordinal))
                return new JsonArray([.. comments.Keys.Select(n => (JsonNode)new JsonObject { ["number"] = n, ["head"] = new JsonObject { ["ref"] = $"feature-{n}" } })]);
            foreach (var (n, said) in comments)
            {
                if (path == $"repos/o/r/pulls/{n}")
                    return new JsonObject
                    {
                        ["head"] = new JsonObject { ["sha"] = head, ["repo"] = new JsonObject { ["full_name"] = "o/r" } },
                        ["base"] = new JsonObject { ["sha"] = head, ["ref"] = "main", ["repo"] = new JsonObject { ["full_name"] = "o/r" } },
                    };
                if (path.StartsWith($"repos/o/r/issues/{n}/comments", StringComparison.Ordinal))
                    return new JsonArray([.. said.Select((b, i) => (JsonNode)new JsonObject { ["id"] = n * 10 + i, ["body"] = b, ["user"] = new JsonObject { ["login"] = "github-actions[bot]" } })]);
            }
            return new JsonObject();
        }

        public JsonNode Send(string method, string path, JsonObject body) => new JsonObject();
    }

    [Fact]
    public void After_a_merge_a_PR_whose_tests_failed_is_not_reviewed_again_and_the_run_says_so()
    {
        // D610: D579 reviews a PR only once its tests pass; the merge run re-reviewed every open PR, a red one too (D600's trial).
        Git("init", "-q");
        Write("src/Orders.cs", "class Orders { }\n");
        var head = Commit();
        var gh = new OpenPrsGitHub(head, new()
        {
            [12] = [$"{CiTests.Mark}\nTests failed on `abcdef1`: the review runs once they pass. Failing: `App.Tests.TotalFixture.Sums`."],
            [13] = [$"{CiTests.Mark}\nTests passed on `1234567`: the review follows."],
            [14] = ["A person's comment that mentions Tests failed on `abcdef1` without the mark."],
        });
        var reviewed = new List<int>();
        var r = CiMain.Run(Repo(), new CiMain.Options(new FakeRunner(Ok()), "stangent", false, gh, "o/r", "main",
            ReReview: pull => { reviewed.Add(pull.Number); return new JsonObject { ["github"] = new JsonObject { ["summary"] = "posted" } }; }, Me: "github-actions[bot]"));
        Assert.Equal([13, 14], reviewed);
        var red = r["reviews"]!.AsArray().OfType<JsonObject>().Single(x => (int)x["pr"]! == 12);
        Assert.Equal("abcdef1", (string?)red["testsFailed"]);
        Assert.Contains("the review runs once they pass", (string)red["skipped"]!, StringComparison.Ordinal);
        Assert.Contains("2 open PR(s) reviewed again", (string)r["summary"]!, StringComparison.Ordinal);
        Assert.Contains("1 not reviewed, their tests failed (#12)", (string)r["summary"]!, StringComparison.Ordinal);
        Assert.Null(CiComment.FailedOn($"{CiTests.Mark}\nNo test runs this change's code on `abc`: nothing ran. The review follows."));
    }

    [Fact]
    public void A_rebuild_that_changes_only_the_commit_stamp_is_no_saved_file_change_but_one_with_a_real_change_keeps_it()
    {
        // D603: the fork trial's first merge run opened a saved-files PR for index.json's "commit" line alone.
        Git("init", "-q");
        Write("specs/flows/index.json", "{\n  \"commit\": \"854981568a6b096c0809e9d539a77218a2209cff\",\n  \"contract\": \"flows\"\n}\n");
        Write("specs/flows/click-a.json", "{ \"steps\": [1] }\n");
        Commit();
        Write("specs/flows/index.json", "{\n  \"commit\": \"f84aafdd483443d63f57e0c7f281f91c1aac3fba\",\n  \"contract\": \"flows\"\n}\n");
        Assert.Empty(CiMain.ChangedSpecs(root));

        Write("specs/flows/click-a.json", "{ \"steps\": [1, 2] }\n");
        Assert.Equal(["specs/flows/click-a.json", "specs/flows/index.json"], CiMain.ChangedSpecs(root));

        Write("specs/flows/click-a.json", "{ \"steps\": [1] }\n");
        Write("specs/flows/click-b.json", "{}\n");   // a new flow: untracked, a real change
        Assert.Equal(["specs/flows/click-b.json", "specs/flows/index.json"], CiMain.ChangedSpecs(root));
    }

    [Fact]
    public void The_saved_files_PR_names_the_flows_whose_steps_changed()
    {
        // D606: the fork trial's PR #10 said only "flows 16".
        Write("specs/flows/index.json", "{ \"flows\": [ { \"id\": \"job-seriessearchservice-execute\", \"name\": \"Search a whole series\", \"file\": \"specs/flows/job-seriessearchservice-execute.json\" }, { \"id\": \"click-x\", \"name\": \"Add {title}\", \"file\": \"specs/flows/click-x\" } ] }");
        var names = CiMain.FlowNames(root);
        var body = CiMain.Body("0123456789abcdef", ["specs/flows/click-x.json", "specs/flows/index.json", "specs/flows/job-seriessearchservice-execute.json", "specs/flows/pieces/steps.json"], [], [], "main", names);
        Assert.Contains("**Flows whose steps changed:**\n\n- Add {title} (`click-x`)\n- Search a whole series (`job-seriessearchservice-execute`)\n", body, StringComparison.Ordinal);
        Assert.DoesNotContain("steps.json", body.Split("**Flows whose steps changed:**")[1], StringComparison.Ordinal);
    }

    [Fact]
    public void The_merge_run_rebuilds_only_the_files_the_project_has_and_lists_what_needs_a_person()
    {
        Write("specs/flows/index.json", "{}");
        Write("specs/areas.yaml", "areas: []\n");
        Write("specs/fsd/kavita/rulings.yaml", "sections: []\n");
        Write("specs/fsd/other/chapters/1.md", "# x\n");
        Assert.Equal(["graph", "flows", "areas", "truth map kavita"], CiMain.Steps(root).Select(s => s.Name));
        var body = CiMain.Body("0123456789abcdef", ["specs/areas/orders/click-checkout.json", "specs/areas/orders/page.md", "specs/fsd/kavita/truth-map.json"],
            ["areas: start flow click-new is in no area"], ["3 behaviour(s) on the test pages lost their plain words: `x` (paid)"], "main");
        Assert.Contains("Stangent rebuilt the files it saves from `main` at `0123456789`.", body, StringComparison.Ordinal);
        Assert.Contains("**Changed:** 3 file(s) (area pages 1, flows 1, truth map and PM view 1).", body, StringComparison.Ordinal);
        Assert.Contains("- areas: start flow click-new is in no area", body, StringComparison.Ordinal);
        Assert.Contains("lost their plain words", body, StringComparison.Ordinal);
    }
}
