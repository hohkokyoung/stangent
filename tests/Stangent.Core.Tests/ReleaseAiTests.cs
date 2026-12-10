using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Spec.Pages;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Release;

namespace Stangent.Core.Tests;

/// <summary>
/// Phase 7b layer 5 (D628, D629, D614 (4), D561, D645–D647): the AI steps of a release, each prepared and checked by code with
/// a fake agent writing the answer. A scripted repo: <c>main</c>/<c>uat</c> hold <c>App/Greeter.txt</c>; on <c>dev</c> PROJ-15
/// moves it to <c>App/Hello.txt</c>, PROJ-14 then changes the moved file (so it won't go to uat without PROJ-15), PROJ-2 changes
/// the price. Bar 5 in code: a recommendation names an offered choice and cites only lines its commits change, else it is
/// dropped; every word kept cites a changed line; no step goes over the release's cap; with no cap, no AI and no rewrite.
/// </summary>
public sealed class ReleaseAiTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-release-ai-").FullName;
    readonly Dictionary<string, string> sha = [];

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
        return output.Trim();
    }

    void Write(string rel, string text, string? at = null)
    {
        var path = Path.Combine(at ?? root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    string Commit(string name, string message)
    {
        Git("add", "-A");
        Git("commit", "-q", "-m", message);
        return sha[name] = Git("rev-parse", "HEAD");
    }

    static string Price(int value) => $"# prices\ncurrency = EUR\nprice = {value}\ntax = 20\n";

    /// <summary>The greeting file: big enough that git sees PROJ-15's move as a rename, as it would a real file.</summary>
    static string Greeting(string header, string greeting) =>
        $"{header}\ngreeting = {greeting}\nlanguage = en\nshown = on the home page\nsize = large\ncolour = blue\n";

    /// <param name="maxCost">release.maxCost in stangent.yaml, or none written.</param>
    /// <param name="withTest">PROJ-14 also adds a test file of its own.</param>
    void Script(string? maxCost = null, bool withTest = false)
    {
        Git("init", "-q", "-b", "main");
        Git("config", "user.name", "Dev");
        Git("config", "user.email", "dev@example.invalid");
        Git("config", "commit.gpgsign", "false");
        Write(".gitignore", ".stangent/\n");
        Write("stangent.yaml", "version: 1\nci:\n  testCommand: sh test.sh\nrelease:\n  branches: separate\n" + (maxCost is null ? "" : $"  maxCost: \"{maxCost}\"\n"));
        // The suite: uat's greeting must say "hello world" in the file uat has. It leaves a file behind, as real test runs do.
        Write("test.sh", "echo ran > suite-ran.txt\ngrep -q 'greeting = hello world' App/Greeter.txt\n");
        Write("App/Greeter.txt", Greeting("# the greeting", "hello"));
        Write("App/Price.txt", Price(10));
        Commit("base", "Initial app");
        Git("branch", "uat");
        Git("checkout", "-q", "-b", "dev");
        Git("mv", "App/Greeter.txt", "App/Hello.txt");
        Write("App/Hello.txt", Greeting("# the greeting, moved", "hello"));
        Commit("p15", "PROJ-15: move the greeting");
        Write("App/Hello.txt", Greeting("# the greeting, moved", "hello world"));
        if (withTest) Write("App/greeting.test.txt", "expect: hello world\n");
        Commit("p14", "PROJ-14: greet the world");
        Write("App/Price.txt", Price(11));
        Commit("p2", "PROJ-2: price to 11");
    }

    ReleaseBuild.Hooks Hooks(ICommandRunner? runner = null) => new(runner ?? new ShellRunner(), (_, _) => "## Stangent review\n\n(stubbed)\n",
        new FixedTime(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero)));

    sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    /// <summary>A runner that remembers every command and runs it in the shell.</summary>
    sealed class Recording : ICommandRunner
    {
        readonly ShellRunner shell = new();
        public List<(string Command, string Cwd)> Runs { get; } = [];
        public Task<CommandResult> RunAsync(string command, string cwd, TimeSpan timeout, IReadOnlyDictionary<string, string>? env = null, CancellationToken ct = default)
        {
            Runs.Add((command, cwd));
            return shell.RunAsync(command, cwd, timeout, env, ct);
        }
        public IRunningProcess Start(string command, string cwd, IReadOnlyDictionary<string, string>? env = null) => shell.Start(command, cwd, env);
    }

    StangentRepo Repo() => StangentRepo.Discover(root);

    static readonly DateOnly Day = new(2026, 12, 9);

    JsonObject Plan(params string[] keys) => ReleasePlan.Run(Repo(), null, new ReleasePlan.Options(keys, "dev", "uat"));

    /// <summary>The plan with D620's finding the code map would make on real code: PROJ-14 uses what PROJ-15 added.</summary>
    JsonObject PlanWithFinding()
    {
        var plan = Plan("PROJ-14", "PROJ-2");
        plan["dependencies"]!["findings"]!.AsArray().Add(new JsonObject
        {
            ["ticket"] = "PROJ-14", ["needs"] = "PROJ-15", ["needsKey"] = "PROJ-15",
            ["needsCommits"] = new JsonArray(new JsonObject { ["commit"] = sha["p15"], ["subject"] = "PROJ-15: move the greeting" }),
            ["kind"] = "added", ["mark"] = "✅", ["how"] = "reads",
            ["what"] = "PROJ-14's greeting uses App/Hello.txt, which PROJ-15 added: PROJ-14 won't build on the target without it.",
            ["choices"] = new JsonArray(
                new JsonObject { ["choice"] = "add", ["text"] = "Add PROJ-15 to the release" },
                new JsonObject { ["choice"] = "hold", ["text"] = "Hold PROJ-14 back" },
                new JsonObject { ["choice"] = "without", ["text"] = "Release PROJ-14 without PROJ-15's change, and say why (kept in the record)" }),
        });
        return plan;
    }

    static Usage Spent(double usd) => new("claude-sonnet-5-5", 1, 1000, 200, 0, 0, usd, 1000);

    /// <summary>The fake agent: its answer written where the step says.</summary>
    void Answer(JsonObject step, JsonNode answer) => File.WriteAllText(Path.Combine(root, (string)step["next"]!["output"]!), answer.ToJsonString());

    static string Input(string root, JsonObject step)
    {
        var prompt = (string)step["next"]!["prompt"]!;
        var line = prompt.Split('\n').First(l => l.StartsWith("Input: ", StringComparison.Ordinal));
        return File.ReadAllText(Path.Combine(root, line["Input: ".Length..]));
    }

    // ---- no cap: no AI, no rewrite ---------------------------------------------------------------------------------------

    [Fact]
    public void With_no_cap_no_step_runs_no_rewrite_is_offered_and_the_check_says_no_AI_ran()
    {
        Script();
        var repo = Repo();
        var advice = ReleaseAi.AdvisePlan(repo, PlanWithFinding(), null);
        Assert.False((bool)advice["ai"]!["ran"]!);
        Assert.Contains("no cost limit set", (string)advice["ai"]!["why"]!);
        Assert.Null(advice["next"]);

        var refused = Assert.Throws<StangentException>(() => ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", PlanWithFinding(),
            Rewrite: new Dictionary<string, string> { ["PROJ-14"] = "the move waits" }, Date: Day), Hooks()));
        Assert.Equal("no_cap", refused.Code);

        // PROJ-14 alone: its change to the moved file clashes with uat, which still has App/Greeter.txt.
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-14"), Date: Day), Hooks());
        Assert.Equal("stopped", (string)r["state"]!);
        Assert.DoesNotContain("rewrite", r["conflict"]!["choices"]!.AsArray().Select(c => (string)c!["choice"]!));
        Assert.Equal("no cost limit set", (string)ReleaseAi.AdviseConflict(repo, null, null)["ai"]!["why"]!);
        var rewrite = Assert.Throws<StangentException>(() => ReleaseAi.Rewrite(repo, null, null));
        Assert.Equal("no_cap", rewrite.Code);

        // Bar 6 (D650): a review that found nothing folds under its own headline.
        ReleaseBuild.Drop(repo, "PROJ-14", null, "the move waits", new ReleaseBuild.Hooks(new ShellRunner(),
            (_, _) => new ReleaseBuild.BranchReview("## Stangent review\n\n**Nothing found worth checking (the change wasn't read by AI).**\n",
                "Nothing found worth checking (the change wasn't read by AI)."), new FixedTime(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero))));
        var built = ReleaseBuild.Load(root, (string)r["branch"]!);
        Assert.Equal("built", (string)built["state"]!);
        var check = File.ReadAllText(Path.Combine(root, (string)built["record"]!).Replace(".json", ".md"));
        Assert.Contains("No AI ran: no cost limit set (`--max-cost`, or `release.maxCost` in stangent.yaml).", check);
        Assert.Contains("<details><summary>Stangent review: nothing found worth checking (the change wasn't read by AI)</summary>", check);
        Assert.Equal("no cost limit set", (string)ReleaseAi.Explain(repo, (string)r["branch"]!, null)["ai"]!["why"]!);
    }

    // ---- advice at a dependency finding (D629) -------------------------------------------------------------------------

    [Fact]
    public void A_recommendation_on_a_finding_is_kept_when_its_choice_was_offered_and_it_cites_a_changed_line_and_the_record_keeps_it_beside_the_pick()
    {
        Script();
        var repo = Repo();
        var plan = PlanWithFinding();
        var step = ReleaseAi.AdvisePlan(repo, plan, "1");
        Assert.True((bool)step["ai"]!["ran"]!);
        var next = step["next"]!;
        Assert.Equal(ReleaseAi.Adviser, (string)next["agent"]!);
        Assert.Equal("ai-check", (string)next["check"]!);
        Assert.Equal(sha["p2"], (string)next["commit"]!);   // read on the source's tip
        Assert.Equal(0.15, (double)next["limits"]!["maxBudgetUsd"]!);
        Assert.Equal("Read,Grep,Glob", (string)next["limits"]!["tools"]!);
        var input = Input(root, step);
        // The offered choices by id, and both tickets' commits with their lines numbered: with a cap, the rewrite too (D628).
        Assert.Contains("finding-1", input);
        foreach (var c in new[] { "`add`", "`hold`", "`without`", "`rewrite`" }) Assert.Contains(c, input);
        Assert.Contains("+     2  greeting = hello world", input);
        Assert.Contains(sha["p15"][..10], input);

        Answer(step, new JsonObject
        {
            ["recommendations"] = new JsonArray(new JsonObject
            {
                ["item"] = "finding-1", ["choice"] = "hold", ["why"] = "PROJ-14 only changes the line PROJ-15 moved; ship them together later",
                ["cites"] = new JsonArray("App/Hello.txt:2", "App/Price.txt:3"),
            }),
        });
        var checkedOut = ReleaseAi.Check(repo, Spent(0.04), Hooks());
        Assert.Equal("checked", (string)checkedOut["run"]!);
        Assert.Null(checkedOut["next"]);
        var kept = checkedOut["recommendations"]!.AsArray().Single()!;
        Assert.Equal("hold", (string)kept["choice"]!);
        Assert.Equal(["App/Hello.txt:2"], kept["cites"]!.AsArray().Select(c => (string)c!));   // PROJ-2's line isn't one of these commits'

        // The person picks the same; the record keeps the pick and the recommendation (D629 (3)).
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", plan, Hold: new Dictionary<string, string> { ["PROJ-14"] = "waits for PROJ-15" }, Date: Day), Hooks());
        Assert.Equal("built", (string)r["state"]!);
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(root, (string)r["record"]!)))!;
        var decision = record["decisions"]![0]!;
        Assert.Equal("hold", (string)decision["choice"]!);
        Assert.Equal("hold", (string)decision["recommendation"]!["choice"]!);
        // Bar 6 (D650): the AI's pick beside the settled decision, named as agreeing; the ticket it needs, not asked for, stays too.
        var check = (string)r["check"]!;
        Assert.Contains("- **Decided when the release was built:** held back, with the note \"waits for PROJ-15\". Settled; nothing to answer.\n- **AI recommended the same:** hold PROJ-14 back, because", check);
        Assert.Contains("- **Not going:** PROJ-14 stays on `dev`: it needs PROJ-15, which wasn't asked for and stays there too.\n", check);
        Assert.Contains("`stangent release plan PROJ-14 PROJ-15 --source dev --to uat`", check);
        Assert.Equal(0.04, (double)record["ai"]!["spentUsd"]!, 6);
    }

    [Fact]
    public void Bar_6_the_check_names_the_AIs_other_suggestion_as_not_taken_shows_a_review_that_found_something_and_lifts_its_warning()
    {
        // D650: the owner misread "AI recommended: add PROJ-15" beside a held-back ticket as the release adding it; a review
        // that found something stays open, one that found nothing folds, and the ⚠ line of a review made on an older target
        // goes up top either way.
        Script();
        var repo = Repo();
        var plan = PlanWithFinding();
        var step = ReleaseAi.AdvisePlan(repo, plan, "1");
        Answer(step, new JsonObject
        {
            ["recommendations"] = new JsonArray(new JsonObject
            {
                ["item"] = "finding-1", ["choice"] = "add", ["why"] = "PROJ-15 is small; ship it too", ["cites"] = new JsonArray("App/Hello.txt:2"),
            }),
        });
        Assert.Equal("checked", (string)ReleaseAi.Check(repo, Spent(0.04), Hooks())["run"]!);
        var found = new ReleaseBuild.BranchReview("## Stangent review\n\n**1 thing to check.**\n", "1 thing to check.", "⚠ `uat` changed `Hello.txt` since this PR started.", Found: true);
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", plan, Hold: new Dictionary<string, string> { ["PROJ-14"] = "waits for PROJ-15" }, Date: Day),
            new ReleaseBuild.Hooks(new ShellRunner(), (_, _) => found, new FixedTime(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero))));
        var check = (string)r["check"]!;
        Assert.Contains("- **AI's other suggestion (not taken):** add PROJ-15 to the release, because PROJ-15 is small; ship it too (`App/Hello.txt:2`)", check);
        Assert.DoesNotContain("AI recommended the same", check);
        // The warning sits under what to do next, before the details; the review is open, not folded.
        Assert.True(check.IndexOf("⚠ `uat` changed `Hello.txt`", StringComparison.Ordinal) < check.IndexOf(ReleaseRecord.BodyMarker, StringComparison.Ordinal));
        Assert.Contains("\n## Stangent review\n\n**1 thing to check.**", check);
        Assert.DoesNotContain("<details><summary>Stangent review", check);
        // What found nothing is folded, and named so.
        Assert.Contains("<details><summary>Checked, nothing found</summary>\n\n- No config file changes, and no changed line looks like an access rule.", check);
        Assert.Contains("<details><summary>How this release was built</summary>", check);
    }

    [Fact]
    public void Bar_6_a_review_that_couldnt_run_is_shown_open_never_folded()
    {
        Script();
        var r = ReleaseBuild.Start(Repo(), new ReleaseBuild.Options("uat", Plan("PROJ-2"), Date: Day),
            new ReleaseBuild.Hooks(new ShellRunner(), (_, _) => throw new InvalidOperationException("no code map"), new FixedTime(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero))));
        var check = (string)r["check"]!;
        Assert.Contains("\n## Stangent review\n\n_Phase 6's review couldn't run: no code map_\n\n## Details", check);
        Assert.DoesNotContain("<details><summary>Stangent review", check);
    }

    [Fact]
    public void A_recommendation_naming_a_choice_not_offered_or_citing_no_line_of_its_commits_is_dropped_after_one_retry()
    {
        Script();
        var repo = Repo();
        var step = ReleaseAi.AdvisePlan(repo, PlanWithFinding(), "1");
        Answer(step, new JsonObject
        {
            ["recommendations"] = new JsonArray(new JsonObject
            {
                ["item"] = "finding-1", ["choice"] = "merge", ["why"] = "just merge it", ["cites"] = new JsonArray("App/Hello.txt:2"),
            }),
        });
        var retry = ReleaseAi.Check(repo, Spent(0.02), Hooks());
        Assert.Equal("retry", (string)retry["run"]!);
        Assert.Contains(retry["problems"]!.AsArray(), p => ((string)p!).Contains("isn't one of the choices offered", StringComparison.Ordinal));
        var prompt = (string)retry["next"]!["prompt"]!;
        Assert.Contains("What to fix: ", prompt);

        Answer(step, new JsonObject
        {
            ["recommendations"] = new JsonArray(new JsonObject
            {
                ["item"] = "finding-1", ["choice"] = "add", ["why"] = "PROJ-15 is small", ["cites"] = new JsonArray("App/Price.txt:3", "Nowhere.cs:1"),
            }),
        });
        var done = ReleaseAi.Check(repo, Spent(0.02), Hooks());
        Assert.Equal("checked", (string)done["run"]!);
        Assert.Empty(done["recommendations"]!.AsArray());
        Assert.Contains(done["dropped"]!.AsArray(), d => ((string)d!).Contains("finding-1", StringComparison.Ordinal));
        // The plan shows its choices bare.
        Assert.Empty(ReleaseAi.PlanAdvice(repo, PlanWithFinding()));
    }

    // ---- advice and words at a conflict (D614 (4), D629) ---------------------------------------------------------------

    [Fact]
    public void A_conflict_gets_what_each_side_does_and_a_recommendation_both_checked_and_kept_beside_the_choice()
    {
        Script();
        var repo = Repo();
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-14"), MaxCost: "1", Date: Day), Hooks());
        Assert.Equal("stopped", (string)r["state"]!);
        // With a cap, the rewrite is the fifth choice (D628 (4)).
        Assert.Contains("rewrite", r["conflict"]!["choices"]!.AsArray().Select(c => (string)c!["choice"]!));

        var step = ReleaseAi.AdviseConflict(repo, null, null);   // the build's own cap
        Assert.Equal(ReleaseAi.Adviser, (string)step["next"]!["agent"]!);
        var input = Input(root, step);
        Assert.Contains("conflict", input);
        Assert.Contains(sha["p14"][..10], input);
        Assert.Contains(sha["p15"][..10], input);   // the left-out commit that moved the file
        Answer(step, new JsonObject
        {
            ["recommendations"] = new JsonArray(new JsonObject
            {
                ["item"] = "conflict", ["choice"] = "rewrite", ["why"] = "PROJ-14 changes one line of a file uat still has under its old name",
                ["cites"] = new JsonArray("App/Hello.txt:2"),
            }),
            ["sides"] = new JsonObject
            {
                ["branch"] = new JsonObject { ["text"] = "uat still has the greeting in App/Greeter.txt, under its first heading", ["cites"] = new JsonArray("App/Greeter.txt:1") },
                ["commit"] = new JsonObject { ["text"] = "PROJ-14 makes the greeting say hello world", ["cites"] = new JsonArray("App/Hello.txt:2") },
            },
        });
        var done = ReleaseAi.Check(repo, Spent(0.05), Hooks());
        Assert.Equal("checked", (string)done["run"]!);
        var state = ReleaseBuild.Load(root, null);
        var advice = state["stopped"]!["advice"]!;
        Assert.Equal("rewrite", (string)advice["recommendation"]!["choice"]!);
        Assert.Equal("PROJ-14 makes the greeting say hello world", (string)advice["sides"]!["commit"]!["text"]!);
        // The branch side's cite is a line PROJ-15 removed (App/Greeter.txt:1 on its base side): kept.
        Assert.NotNull(advice["sides"]!["branch"]);
        var summary = (string)ReleaseBuild.Show(repo, null)["summary"]!;
        Assert.Contains("What each side does (by AI", summary);
        Assert.Contains("AI recommended: rewrite", summary);

        // The person drops PROJ-14 instead: the record keeps both.
        var built = ReleaseBuild.Drop(repo, "PROJ-14", null, "not this week", Hooks());
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(root, (string)ReleaseBuild.Load(root, (string)built["branch"]!)["record"]!)))!;
        var conflict = record["conflicts"]![0]!;
        Assert.Equal("drop", (string)conflict["choice"]!);
        Assert.Equal("rewrite", (string)conflict["recommendation"]!["choice"]!);
        Assert.NotNull(conflict["sides"]);
        // Bar 6 (D650): the check names the decision, and the AI's pick apart from it as not taken.
        var check = (string)record["mr"]!["description"]!;
        Assert.Contains("  - **Decided when the release was built:** the ticket dropped.\n  - **AI's other suggestion (not taken):** rewrite PROJ-14's change", check);
    }

    // ---- the words: before → after per ticket (D561's step) ------------------------------------------------------------

    [Fact]
    public void Once_built_each_ticket_is_explained_before_and_after_and_only_items_citing_its_changed_lines_reach_the_release_check()
    {
        Script();
        var repo = Repo();
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-2"), MaxCost: "1", Date: Day), Hooks());
        Assert.Equal("built", (string)r["state"]!);
        Assert.Contains("not written yet", (string)r["check"]!);

        var step = ReleaseAi.Explain(repo, (string)r["branch"]!, null);
        Assert.Equal("stangent-change-explainer", (string)step["next"]!["agent"]!);
        Assert.Equal(0.3, (double)step["next"]!["limits"]!["maxBudgetUsd"]!);
        var input = Input(root, step);
        Assert.Contains("PROJ-2", input);
        Assert.Contains("+     3  price = 11", input);
        Answer(step, new JsonObject
        {
            ["changes"] = new JsonArray(
                new JsonObject { ["before"] = "The price was 10 euros.", ["after"] = "The price is 11 euros.", ["cites"] = new JsonArray("App/Price.txt:3") },
                new JsonObject { ["before"] = "Tax was 15%.", ["after"] = "Tax is 20%.", ["cites"] = new JsonArray("App/Price.txt:4") }),
            ["risks"] = new JsonArray(),
        });
        // The tax line didn't change: dropped, retried once, then left out.
        var retry = ReleaseAi.Check(repo, Spent(0.05), Hooks());
        Assert.Equal("retry", (string)retry["run"]!);
        Answer(step, new JsonObject
        {
            ["changes"] = new JsonArray(new JsonObject { ["before"] = "The price was 10 euros.", ["after"] = "The price is 11 euros.", ["cites"] = new JsonArray("App/Price.txt:3") }),
            ["risks"] = new JsonArray(new JsonObject { ["text"] = "Orders already open keep the old price?", ["impact"] = "broken", ["who"] = "Customers with an open order see a different total.", ["cites"] = new JsonArray("App/Price.txt:3") }),
        });
        var done = ReleaseAi.Check(repo, Spent(0.05), Hooks());
        Assert.Equal("checked", (string)done["run"]!);
        Assert.Null(done["next"]);

        var state = ReleaseBuild.Load(root, (string)r["branch"]!);
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(root, (string)state["record"]!)))!;
        var words = record["ai"]!["words"]!.AsArray().Single()!;
        Assert.Equal("PROJ-2", (string)words["ticket"]!);
        Assert.Single(words["changes"]!.AsArray());
        var md = (string)record["mr"]!["description"]!;
        Assert.Contains("## What each ticket changes (by AI, every sentence tied to a changed line)", md);
        Assert.Contains("Before: The price was 10 euros. After: The price is 11 euros. (`App/Price.txt:3`)", md);
        Assert.DoesNotContain("No AI ran", md);
        Assert.Contains("Before: The price was 10 euros.", File.ReadAllText(Path.Combine(root, ((string)state["record"]!).Replace(".json", ".md"))));
        Assert.Equal(0.1, (double)record["ai"]!["spentUsd"]!, 6);
    }

    // ---- the cap: one ledger per release (D126, D647 (2)) --------------------------------------------------------------

    [Fact]
    public void Every_step_of_a_release_shares_one_cap_and_no_retry_is_handed_out_once_it_is_spent()
    {
        Script();
        var repo = Repo();
        var plan = PlanWithFinding();
        var step = ReleaseAi.AdvisePlan(repo, plan, "0.2");
        Assert.Equal(0.15, (double)step["next"]!["limits"]!["maxBudgetUsd"]!);
        Answer(step, new JsonObject { ["recommendations"] = new JsonArray() });
        Assert.Null(ReleaseAi.Check(repo, Spent(0.12), Hooks())["next"]);

        // The build of the same release (same keys, same commits) shares the ledger: the words get what's left.
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", plan, Hold: new Dictionary<string, string> { ["PROJ-14"] = "later" }, MaxCost: "0.2", Date: Day), Hooks());
        var explain = ReleaseAi.Explain(repo, (string)r["branch"]!, null);
        Assert.Equal(0.08, (double)explain["next"]!["limits"]!["maxBudgetUsd"]!, 6);
        // A cite that isn't a changed line would earn a retry, but the cap is spent: checked as it is, nothing more handed out.
        Answer(explain, new JsonObject
        {
            ["changes"] = new JsonArray(new JsonObject { ["before"] = "a", ["after"] = "b", ["cites"] = new JsonArray("App/Price.txt:1") }),
            ["risks"] = new JsonArray(),
        });
        var done = ReleaseAi.Check(repo, Spent(0.08), Hooks());
        Assert.Equal("checked", (string)done["run"]!);
        Assert.Null(done["next"]);
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(root, (string)ReleaseBuild.Load(root, (string)r["branch"]!)["record"]!)))!;
        Assert.Equal(0.2, (double)record["ai"]!["spentUsd"]!, 6);
        Assert.Equal("0.2", (string)record["ai"]!["cap"]!);
    }

    [Fact]
    public void A_cap_in_stangent_yaml_is_used_when_none_is_passed_and_none_means_no_total()
    {
        Script(maxCost: "none");
        var step = ReleaseAi.AdvisePlan(Repo(), PlanWithFinding(), null);
        Assert.True((bool)step["ai"]!["ran"]!);
        Assert.Equal("none", (string)step["ai"]!["cap"]!);
        Assert.Equal(0.15, (double)step["next"]!["limits"]!["maxBudgetUsd"]!);
    }

    // ---- the rewrite (D628, D646) --------------------------------------------------------------------------------------

    [Fact]
    public void Released_without_the_ticket_it_was_built_on_the_rewrite_runs_on_a_scratch_copy_passes_codes_four_checks_and_is_accepted_as_one_marked_commit()
    {
        Script();
        var repo = Repo();
        var runner = new Recording();
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", PlanWithFinding(),
            Rewrite: new Dictionary<string, string> { ["PROJ-14"] = "the move isn't going out yet" }, MaxCost: "2", Date: Day), Hooks(runner));
        Assert.Equal("stopped", (string)r["state"]!);
        Assert.Equal("rewrite", (string)r["stoppedFor"]!);
        Assert.Contains("release-run.sh rewrite", (string)r["summary"]!);

        var step = ReleaseAi.Rewrite(repo, null, null);
        var next = step["next"]!;
        Assert.Equal(ReleaseAi.Adapter, (string)next["agent"]!);
        Assert.Equal(1.0, (double)next["limits"]!["maxBudgetUsd"]!);
        Assert.Equal("Read,Grep,Glob,Edit,Write", (string)next["limits"]!["tools"]!);   // no git, no shell (D629 (4))
        var scratch = (string)next["limits"]!["cwd"]!;
        Assert.True(File.Exists(Path.Combine(scratch, "App/Greeter.txt")));   // the release branch as it stands: uat's file
        var input = Input(root, step);
        Assert.Contains(sha["p14"][..10], input);
        Assert.Contains("App/Hello.txt", input);

        // The fake adapter edits the scratch copy, as the agent would.
        Write("App/Greeter.txt", Greeting("# the greeting", "hello world"), scratch);
        Answer(step, new JsonObject { ["summary"] = "PROJ-14's greeting change, made in App/Greeter.txt where uat keeps it", ["files"] = new JsonArray("App/Greeter.txt") });
        var done = ReleaseAi.Check(repo, Spent(0.4), Hooks(runner));
        Assert.True((string)done["run"]! == "checked", done.ToJsonString());
        Assert.Equal("passed", (string)done["rewrite"]!["result"]!);
        var checks = done["rewrite"]!["checks"]!.AsArray().ToDictionary(c => (string)c!["check"]!, c => (string)c!["result"]!);
        Assert.Equal("passed", checks["files"]);   // App/Greeter.txt is where PROJ-15 moved PROJ-14's file from
        Assert.Equal("passed", checks["builds"]);
        Assert.Equal("passed", checks["suite"]);
        Assert.Equal("none", checks["ownTests"]);   // PROJ-14 changes no test: said, not failed
        Assert.Contains(runner.Runs, x => x.Cwd.StartsWith(scratch, StringComparison.Ordinal) && x.Command.StartsWith("sh test.sh", StringComparison.Ordinal));
        Assert.Contains("App/Greeter.txt", (string)done["rewrite"]!["diff"]!);
        Assert.Contains("App/Hello.txt", (string)done["rewrite"]!["original"]!);   // shown beside the original

        var built = ReleaseBuild.AcceptRewrite(repo, null, Hooks(runner));
        Assert.Equal("built", (string)built["state"]!);
        var top = Path.Combine(root, (string)built["worktree"]!);
        Assert.Equal(Greeting("# the greeting", "hello world"), File.ReadAllText(Path.Combine(top, "App/Greeter.txt")));
        Assert.False(File.Exists(Path.Combine(top, "App/Hello.txt")));
        var rewrittenCommit = Git("log", "--format=%H", "--grep=rewritten by AI", "uat.." + (string)built["branch"]!);
        Assert.Equal("App/Greeter.txt", Git("show", "--name-only", "--format=", rewrittenCommit));   // never what the test run wrote
        var message = Git("log", "--format=%B", "uat.." + (string)built["branch"]!);   // PROJ-2 is picked after it
        Assert.Contains("PROJ-14", message);
        Assert.Contains("rewritten by AI (stangent-release-adapter)", message);
        Assert.Contains(sha["p14"], message);
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(root, (string)built["record"]!)))!;
        var rewritten = record["ai"]!["rewritten"]!.AsArray().Single()!;
        Assert.Equal("PROJ-14", (string)rewritten["ticket"]!);
        Assert.Equal([sha["p14"]], rewritten["from"]!.AsArray().Select(c => (string)c!));
        Assert.Contains("rewritten by AI", (string)built["check"]!);
        Assert.False(Directory.Exists(scratch));   // the scratch copy is gone once taken

        // Dropped later after all: the record no longer says it was rewritten (fresh check).
        var dropped = ReleaseBuild.Drop(repo, "PROJ-14", (string)built["branch"]!, "changed our mind", Hooks());
        var after = JsonNode.Parse(File.ReadAllText(Path.Combine(root, (string)ReleaseBuild.Load(root, (string)dropped["branch"]!)["record"]!)))!;
        Assert.Empty(after["ai"]!["rewritten"]!.AsArray());
        Assert.DoesNotContain("Rewritten by AI", (string)after["mr"]!["description"]!);
    }

    [Fact]
    public void A_rewrite_that_fails_a_check_gets_one_retry_with_what_failed_then_is_shown_failed_and_never_offered()
    {
        Script();
        var repo = Repo();
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-14", "PROJ-2"), MaxCost: "2", Date: Day), Hooks());
        Assert.Equal("stopped", (string)r["state"]!);   // the conflict on PROJ-14's commit: the fifth choice
        var step = ReleaseAi.Rewrite(repo, null, null);
        var scratch = (string)step["next"]!["limits"]!["cwd"]!;
        // Right greeting, but also a file that isn't PROJ-14's: the files check fails.
        Write("App/Greeter.txt", Greeting("# the greeting", "hello world"), scratch);
        Write("App/Price.txt", Price(99), scratch);
        Answer(step, new JsonObject { ["summary"] = "done", ["files"] = new JsonArray("App/Greeter.txt", "App/Price.txt") });
        var retry = ReleaseAi.Check(repo, Spent(0.5), Hooks());
        Assert.Equal("retry", (string)retry["run"]!);
        Assert.Contains(retry["problems"]!.AsArray(), p => ((string)p!).Contains("App/Price.txt", StringComparison.Ordinal));

        // Still wrong: the greeting undone, so the suite fails too.
        Write("App/Greeter.txt", Greeting("# the greeting", "hello"), scratch);
        Answer(step, new JsonObject { ["summary"] = "again", ["files"] = new JsonArray("App/Price.txt") });
        var failed = ReleaseAi.Check(repo, Spent(0.5), Hooks());
        Assert.Equal("failed", (string)failed["rewrite"]!["result"]!);
        var checks = failed["rewrite"]!["checks"]!.AsArray().ToDictionary(c => (string)c!["check"]!, c => (string)c!["result"]!);
        Assert.Equal("failed", checks["files"]);
        // The retry's files check saw the adapter's edits only, not the file the first test run left (fresh check).
        Assert.DoesNotContain("suite-ran.txt", failed["rewrite"]!["checks"]!.ToJsonString());
        Assert.Equal("failed", checks["suite"]);
        var refused = Assert.Throws<StangentException>(() => ReleaseBuild.AcceptRewrite(repo, null, Hooks()));
        Assert.Equal("rewrite_failed", refused.Code);
        // The conflict's other choices still stand.
        Assert.Equal("stopped", (string)ReleaseBuild.Load(root, null)["state"]!);
        Assert.Equal(1.0, (double)ReleaseBuild.Load(root, null)["stopped"]!["rewrite"]!["spentUsd"]!, 6);
    }

    [Fact]
    public void RL_3_the_adapter_may_answer_not_possible_then_nothing_runs_it_is_never_offered_and_the_stop_says_hold_it_or_add_the_other()
    {
        Script();
        var repo = Repo();
        var runner = new Recording();
        ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", PlanWithFinding(),
            Rewrite: new Dictionary<string, string> { ["PROJ-14"] = "the move isn't going out yet" }, MaxCost: "2", Date: Day), Hooks(runner));
        var step = ReleaseAi.Rewrite(repo, null, null);
        Assert.Contains("possible", Input(root, step));   // the schema it answers to offers the answer
        var scratch = (string)step["next"]!["limits"]!["cwd"]!;
        // A stub it then owns up to (bar 5b): the edit is left in the folder, the answer says it isn't the ticket.
        Write("App/Greeter.txt", Greeting("# the greeting", "hello world"), scratch);
        Answer(step, new JsonObject
        {
            ["possible"] = false, ["files"] = new JsonArray(),
            ["summary"] = "PROJ-14 changes the greeting PROJ-15 moved into App/Greeter.txt; without PROJ-15 there is no such greeting to change.",
        });
        var done = ReleaseAi.Check(repo, Spent(0.3), Hooks(runner));
        Assert.Equal("checked", (string)done["run"]!);   // an honest answer, not a failure: no retry
        Assert.Equal("notPossible", (string)done["rewrite"]!["result"]!);
        Assert.Empty(done["rewrite"]!["checks"]!.AsArray());
        Assert.DoesNotContain(runner.Runs, x => x.Cwd.StartsWith(scratch, StringComparison.Ordinal));   // nothing built or run for it
        Assert.Contains("without PROJ-15", (string)done["summary"]!);

        // Never offered: the accept is refused, and the stop says to hold PROJ-14 back or add PROJ-15.
        var refused = Assert.Throws<StangentException>(() => ReleaseBuild.AcceptRewrite(repo, null, Hooks(runner)));
        Assert.Equal("rewrite_not_possible", refused.Code);
        var shown = (string)ReleaseBuild.Show(repo, null)["summary"]!;
        Assert.Contains("can't be rewritten without PROJ-15, so it isn't offered", shown);
        Assert.Contains("PROJ-14 changes the greeting PROJ-15 moved", shown);
        Assert.Contains("Hold PROJ-14 back: `stangent release drop PROJ-14 --branch ", shown);
        // The whole release planned again with PROJ-15, PROJ-2 kept (fresh check: the first version dropped it).
        Assert.Contains("add PROJ-15 to the release, planning it again with every ticket: `stangent release plan PROJ-14 PROJ-2 PROJ-15 --source dev --to uat`", shown);
        Assert.DoesNotContain("release continue --rewrite", shown[shown.IndexOf("**The AI's rewrite", StringComparison.Ordinal)..]);
        // A rewrite asked for again at this stop isn't made again (it was paid for once).
        Assert.Contains("isn't made again", (string)ReleaseAi.Rewrite(repo, null, null)["summary"]!);

        // Held back: the record says why in the adapter's words.
        var dropped = ReleaseBuild.Drop(repo, "PROJ-14", null, null, Hooks(runner));
        Assert.Equal("built", (string)dropped["state"]!);
        var record = JsonNode.Parse(File.ReadAllText(Path.Combine(root, (string)dropped["record"]!)))!;
        Assert.Equal("notPossible", (string?)record["decisions"]!.AsArray().Single(d => (string)d!["ticket"]! == "PROJ-14")!["rewrite"]);
        Assert.Contains("the AI said it can't be rewritten without PROJ-15", (string)record["mr"]!["description"]!);
    }

    [Fact]
    public void RL_3_at_a_conflict_with_a_left_out_ticket_not_possible_names_that_ticket()
    {
        Script();
        var repo = Repo();
        ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-14", "PROJ-2"), MaxCost: "2", Date: Day), Hooks());
        var step = ReleaseAi.Rewrite(repo, null, null);
        Answer(step, new JsonObject { ["possible"] = false, ["files"] = new JsonArray(), ["summary"] = "the greeting it changes is PROJ-15's" });
        var done = ReleaseAi.Check(repo, Spent(0.3), Hooks());
        Assert.Equal("notPossible", (string)done["rewrite"]!["result"]!);
        var shown = (string)ReleaseBuild.Show(repo, null)["summary"]!;
        Assert.Contains("can't be rewritten without PROJ-15", shown);
        Assert.Contains("`stangent release plan PROJ-14 PROJ-2 PROJ-15 --source dev --to uat`", shown);
    }

    [Fact]
    public void A_cap_passed_for_the_release_is_never_loosened_by_the_one_in_stangent_yaml()
    {
        Script(maxCost: "10");
        var repo = Repo();
        var step = ReleaseAi.AdvisePlan(repo, PlanWithFinding(), "0.2");
        Answer(step, new JsonObject { ["recommendations"] = new JsonArray() });
        var done = ReleaseAi.Check(repo, Spent(0.05), Hooks());
        Assert.Equal("0.2", (string)done["ai"]!["cap"]!);
        Assert.Equal(0.15, (double)done["ai"]!["leftUsd"]!, 6);
        // A later step with no --max-cost keeps the release's own cap, not stangent.yaml's.
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", PlanWithFinding(), Hold: new Dictionary<string, string> { ["PROJ-14"] = "later" }, Date: Day), Hooks());
        Assert.Equal("0.2", (string)ReleaseAi.Explain(repo, (string)r["branch"]!, null)["ai"]!["cap"]!);
    }

    [Fact]
    public void A_rewrite_that_leaves_out_the_tickets_own_test_file_fails_and_one_bringing_it_passes()
    {
        Script(withTest: true);
        var repo = Repo();
        ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", PlanWithFinding(),
            Rewrite: new Dictionary<string, string> { ["PROJ-14"] = "the move waits" }, MaxCost: "2", Date: Day), Hooks());
        var step = ReleaseAi.Rewrite(repo, null, null);
        var scratch = (string)step["next"]!["limits"]!["cwd"]!;
        Write("App/Greeter.txt", Greeting("# the greeting", "hello world"), scratch);
        Answer(step, new JsonObject { ["summary"] = "the greeting only", ["files"] = new JsonArray("App/Greeter.txt") });
        var retry = ReleaseAi.Check(repo, Spent(0.3), Hooks());
        Assert.Equal("retry", (string)retry["run"]!);
        Assert.Contains(retry["problems"]!.AsArray(), p => ((string)p!).Contains("App/greeting.test.txt", StringComparison.Ordinal));
        Write("App/greeting.test.txt", "expect: hello world\n", scratch);
        Answer(step, new JsonObject { ["summary"] = "the greeting and its test", ["files"] = new JsonArray("App/Greeter.txt", "App/greeting.test.txt") });
        var done = ReleaseAi.Check(repo, Spent(0.3), Hooks());
        Assert.Equal("passed", (string)done["rewrite"]!["result"]!);
        Assert.Contains(done["rewrite"]!["checks"]!.AsArray(), c => (string)c!["check"]! == "ownTests" && (string)c["result"]! == "suite");
    }

    [Fact]
    public void A_stop_made_again_after_a_ticket_is_dropped_there_gets_its_own_rewrite_step()
    {
        Script();
        var repo = Repo();
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-14", "PROJ-2"), MaxCost: "2", Date: Day), Hooks());
        var first = ReleaseAi.Rewrite(repo, null, null);
        Write("App/Greeter.txt", Greeting("# the greeting", "hello world"), (string)first["next"]!["limits"]!["cwd"]!);
        Answer(first, new JsonObject { ["summary"] = "done", ["files"] = new JsonArray("App/Greeter.txt") });
        Assert.Equal("passed", (string)ReleaseAi.Check(repo, Spent(0.2), Hooks())["rewrite"]!["result"]!);
        // PROJ-2, after it, is dropped at this stop: the conflict comes back as a new stop, its rewrite to make again.
        var again = ReleaseBuild.Drop(repo, "PROJ-2", (string)r["branch"]!, "not this time", Hooks());
        Assert.Equal("stopped", (string)again["state"]!);
        var second = ReleaseAi.Rewrite(repo, null, null);
        Assert.NotNull(second["next"]);
        Assert.NotEqual((string)first["next"]!["step"]!, (string)second["next"]!["step"]!);
    }

    [Fact]
    public void The_words_never_write_over_a_record_whose_MR_is_open()
    {
        Script();
        var repo = Repo();
        var r = ReleaseBuild.Start(repo, new ReleaseBuild.Options("uat", Plan("PROJ-2"), MaxCost: "1", Date: Day), Hooks());
        var path = Path.Combine(root, (string)r["record"]!);
        var record = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        record["mr"]!["number"] = 7;
        File.WriteAllText(path, record.ToJsonString());
        var step = ReleaseAi.Explain(repo, (string)r["branch"]!, null);
        Answer(step, new JsonObject
        {
            ["changes"] = new JsonArray(new JsonObject { ["before"] = "10 euros.", ["after"] = "11 euros.", ["cites"] = new JsonArray("App/Price.txt:3") }),
            ["risks"] = new JsonArray(),
        });
        ReleaseAi.Check(repo, Spent(0.05), Hooks());
        Assert.Equal(7, (int)JsonNode.Parse(File.ReadAllText(path))!["mr"]!["number"]!);
    }

    [Fact]
    public void The_tickets_own_tests_are_the_classes_in_its_changed_test_files_run_by_name()
    {
        var filter = ReleaseRewrite.OwnTestFilter(
            [("tests/Shop.Test/PriceServiceFixture.cs", "namespace Shop.Test.Pricing;\n\n[TestFixture]\npublic class PriceServiceFixture : TestBase\n{\n  public class Nested {}\n}\n"),
             ("src/Shop/PriceService.cs", "namespace Shop; public class PriceService {}")]);
        Assert.Equal("FullyQualifiedName~Shop.Test.Pricing.PriceServiceFixture.", filter);
        Assert.Null(ReleaseRewrite.OwnTestFilter([("src/Shop/PriceService.cs", "namespace Shop; public class PriceService {}")]));
    }
}
