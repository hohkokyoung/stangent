using System.Text.Json.Nodes;

namespace Stangent.Core.Tests;

/// <summary>
/// D426 (5)'s harness (<c>benchmark/features/</c>) on throwaway copies with fake <c>claude</c>, <c>stangent</c>,
/// <c>dotnet</c> and <c>gh</c> (D112): nothing reaches a real model, build, GitHub or the bench clones. The scripts are
/// copied beside their own bench repo, since they write their records next to themselves.
/// </summary>
public abstract class FeatureBenchRig : IDisposable
{
    protected readonly DriverRig rig = new();
    protected readonly string bench;     // stands in for this repo
    protected readonly string features;  // bench/benchmark/features
    protected readonly string root;      // FEATURES_ROOT
    protected readonly string logs;      // FEATURES_LOGS

    // A fake dotnet: a build fails when a test calls NewApi and the code has none; a test run passes when the code says
    // the feature is done. Every call is logged.
    const string Dotnet = """
        #!/bin/bash
        printf 'dotnet %s\n' "$*" >>"$FAKE_LOG"
        case "$1" in
        build)
          if grep -rqs NewApi src/App.Test && ! grep -rqs NewApi src/App; then echo "error CS0103: NewApi"; exit 1; fi ;;
        test)
          dir=""; name=""
          while [ $# -gt 0 ]; do case "$1" in --results-directory) dir="$2"; shift ;; --logger) name="${2#trx;LogFileName=}"; shift ;; esac; shift; done
          outcome=Failed; grep -qs done src/App/feature.txt && outcome=Passed
          mkdir -p "$dir"
          printf '<TestRun><Results><UnitTestResult outcome="%s"/><UnitTestResult outcome="Passed"/><UnitTestResult outcome="NotExecuted"/></Results></TestRun>\n' "$outcome" >"$dir/$name" ;;
        esac
        exit 0
        """;

    protected FeatureBenchRig()
    {
        bench = Path.Combine(rig.Dir, "bench");
        features = Path.Combine(bench, "benchmark/features");
        root = Path.Combine(rig.Dir, "root");
        logs = Path.Combine(rig.Dir, "logs");
        var src = Path.Combine(DriverRig.RepoRoot, "benchmark/features");
        foreach (var f in new[] { "setup.sh", "keyrun.py", "run.sh", "approver.sh", "answerer.sh", "score.py", "prompts/approver.md", "prompts/approver.schema.json", "prompts/answerer.md", "prompts/answerer.schema.json", "configs/sonarr.yaml" })
        {
            var to = Path.Combine(features, f);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(src, f), to);
        }
        foreach (var s in new[] { "setup.sh", "run.sh", "approver.sh", "answerer.sh" }) Chmod(Path.Combine(features, s));
        rig.Put(Path.Combine(bench, "sdk.json"), "{\"sdk\":{\"version\":\"10.0.100\"}}\n");
        Exe("dotnet", Dotnet);
        rig.Env["FEATURES_ROOT"] = root;
        rig.Env["FEATURES_LOGS"] = logs;
        rig.Env["SDK_PIN"] = Path.Combine(bench, "sdk.json");
        rig.Env["BENCH_DOTNET"] = Path.Combine(rig.Dir, "no-dotnet");
    }

    public void Dispose() => rig.Dispose();

    protected static void Chmod(string path)
    {
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, (UnixFileMode)0b111_101_101);
    }

    static bool Missing => OperatingSystem.IsWindows() || !File.Exists("/usr/bin/python3") || !File.Exists("/usr/bin/jq");

    /// <summary>Skips, visibly, where the scripts can't run (Windows, or no python3 or jq in /usr/bin).</summary>
    protected static bool Skip
    {
        get
        {
            Assert.SkipWhen(Missing, "needs bash, /usr/bin/python3 and /usr/bin/jq");
            return false;
        }
    }

    protected void Exe(string name, string body)
    {
        var path = Path.Combine(rig.Bin, name);
        File.WriteAllText(path, body.Replace("\r\n", "\n") + "\n");
        Chmod(path);
    }

    protected static string Fixture(bool withNew, bool newApi = false) =>
        "class FooFixture {\n  [Test] public void Old() {}\n" + (withNew ? $"  [Test] public void New() {{ {(newApi ? "NewApi();" : "")} }}\n" : "") + "}\n";

    /// <summary>An app with a parent and a feature commit: the commit adds a test and marks the code done. Returns the
    /// clone and the feature commit.</summary>
    protected (string Clone, string Commit) App(string name, bool doneBefore = false, bool newApi = false, string subject = "New: Add the thing")
    {
        var clone = rig.NewRepo(name,
            ("src/App/App.csproj", "<Project/>\n"), ("src/App/feature.txt", doneBefore ? "done\n" : "todo\n"),
            ("src/App.Test/App.Test.csproj", "<Project/>\n"), ("src/App.Test/FooFixture.cs", Fixture(false)));
        File.WriteAllText(Path.Combine(clone, "src/App/feature.txt"), "done\n");
        if (newApi) File.WriteAllText(Path.Combine(clone, "src/App/Api.cs"), "NewApi\n");
        File.WriteAllText(Path.Combine(clone, "src/App.Test/FooFixture.cs"), Fixture(true, newApi));
        rig.Git(clone, "add", "-A");
        rig.Git(clone, "commit", "-q", "-m", subject, "-m", "BODY-SECRET: how it was built");
        return (clone, rig.Git(clone, "rev-parse", "HEAD"));
    }

    protected void Candidates(params string[] rows) =>
        File.WriteAllText(Path.Combine(features, "candidates.tsv"), "# id\tapp\tcommit\tissue\tkey\trole\n" + string.Join("\n", rows) + "\n");

    protected JsonObject Json(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();
}

/// <summary>benchmark/features/setup.sh: sealing, the key, the ticket fixture and the free pre-checks.</summary>
public sealed class FeatureSetupDriverTests : FeatureBenchRig
{
    public FeatureSetupDriverTests() => Exe("gh", """
        #!/bin/bash
        printf 'gh %s\n' "$*" >>"$FAKE_LOG"
        echo '{"number":77,"title":"Add the thing","body":"Please add the thing.","url":"https://example.invalid/77"}'
        """);

    [Fact]
    public void A_candidate_is_sealed_without_its_commit_its_key_hashed_its_ticket_from_the_issue_and_kept()
    {
        if (Skip) return;
        var (clone, commit) = App("sonarr-clone");
        rig.Env["SONARR_CLONE"] = clone;
        Candidates($"C1\tsonarr\t{commit}\t77\tFEAT-1\tplan", $"C2\tsonarr\t{commit}\t-\tFEAT-2\tspare");
        var result = rig.Run(Path.Combine(features, "setup.sh"), "--target", "1");

        Assert.Equal(0, result.Exit);
        Assert.Contains("kept\tC1\t\n", result.Out);
        Assert.Contains("skipped\tC2\t1 already kept", result.Out);     // a spare only while fewer than the target are kept
        var sealedRepo = Path.Combine(root, "C1");
        Assert.Equal("1", rig.Git(sealedRepo, "rev-list", "--count", "--all"));
        Assert.Equal("todo", File.ReadAllText(Path.Combine(sealedRepo, "src/App/feature.txt")).Trim());
        Assert.DoesNotContain("New()", File.ReadAllText(Path.Combine(sealedRepo, "src/App.Test/FooFixture.cs")));
        Assert.Empty(rig.Git(sealedRepo, "status", "--porcelain"));          // stangent.yaml and .stangent/ are excluded
        Assert.Contains("replay: '" + features + "/tickets'", File.ReadAllText(Path.Combine(sealedRepo, "stangent.yaml")));
        Assert.Equal("{\"sdk\":{\"version\":\"10.0.100\"}}", File.ReadAllText(Path.Combine(sealedRepo, "global.json")).Trim());
        Assert.False(Directory.Exists(Path.Combine(sealedRepo, "_tests")));  // nothing was built in it

        var manifest = Json(Path.Combine(features, "sealed/manifest.json"))["C1"]!;
        var patch = Path.Combine(features, "sealed/C1.patch");
        Assert.Contains("src/App.Test/FooFixture.cs", File.ReadAllText(patch));
        Assert.DoesNotContain("feature.txt", File.ReadAllText(patch));        // the key is the test files only
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(patch))), (string)manifest["keySha256"]!);
        Assert.Equal(rig.Git(sealedRepo, "rev-parse", "HEAD^{tree}"), (string)manifest["tree"]!);
        Assert.Equal(1, (int)manifest["keyCounts"]!["keyTestLines"]!);

        var ticket = File.ReadAllText(Path.Combine(features, "tickets/FEAT-1/raw/getJiraIssue.json"));
        Assert.Contains("Please add the thing.", ticket);
        Assert.Contains("Story", ticket);
        Assert.DoesNotContain("BODY-SECRET", ticket);

        var verdict = Json(Path.Combine(features, "precheck.json"))["C1"]!;
        Assert.True((bool)verdict["kept"]!);
        Assert.Equal("built", (string)verdict["parentBuild"]!["result"]!);
        Assert.Equal("failed", (string)verdict["keyOnParent"]!["result"]!);
        Assert.Equal("passed", (string)verdict["keyOnCommit"]!["result"]!);
        Assert.Equal(1, (int)verdict["keyOnCommit"]!["skipped"]!);            // a skipped test isn't a failure
        Assert.False(Directory.Exists(Path.Combine(logs, "C1/work")));       // the copies holding the built key are gone
        Assert.DoesNotContain("New", result.Out + result.Err);               // no test name is printed

        // Again: nothing sealed or fetched twice, the verdict kept.
        var calls = rig.Calls().Count(c => c.StartsWith("gh ", StringComparison.Ordinal));
        Assert.Equal(1, calls);
        Assert.Equal(0, rig.Run(Path.Combine(features, "setup.sh"), "--target", "1").Exit);
        Assert.Equal(1, rig.Calls().Count(c => c.StartsWith("gh ", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_key_that_passes_on_the_parent_is_dropped_and_listed_and_a_spare_fills_in_from_its_subject()
    {
        if (Skip) return;
        var (clone, done) = App("sonarr-clone", doneBefore: true);
        var (_, apiCommit) = (clone, Extra(clone));
        rig.Env["SONARR_CLONE"] = clone;
        Candidates($"C1\tsonarr\t{done}\t77\tFEAT-1\tplan", $"C2\tsonarr\t{apiCommit}\t-\tFEAT-2\tspare");
        var result = rig.Run(Path.Combine(features, "setup.sh"), "--target", "1");

        Assert.Equal(0, result.Exit);
        Assert.Contains("dropped\tC1\tthe key doesn't fail on the parent (passed)", result.Out);
        Assert.Contains("dropped C1: the key doesn't fail on the parent (passed)", result.Err);
        Assert.Contains("kept\tC2\t", result.Out);
        var c2 = Json(Path.Combine(features, "precheck.json"))["C2"]!;
        Assert.Equal("compile-error", (string)c2["keyOnParent"]!["result"]!);   // a key needing a new API fails by not compiling
        var ticket = JsonNode.Parse((string)JsonNode.Parse(File.ReadAllText(Path.Combine(features, "tickets/FEAT-2/raw/getJiraIssue.json")))!["content"]![0]!["text"]!)!;
        Assert.Equal("Call the new API", (string)ticket["data"]!["fields"]!["summary"]!);
        Assert.Equal("", (string)ticket["data"]!["fields"]!["description"]!);
    }

    [Fact]
    public void A_leftover_checkout_is_never_written_over()
    {
        if (Skip) return;
        var (clone, commit) = App("sonarr-clone");
        rig.Env["SONARR_CLONE"] = clone;
        Candidates($"C1\tsonarr\t{commit}\t77\tFEAT-1\tplan");
        rig.Put(Path.Combine(root, "C1/mine.txt"), "the owner's");
        var result = rig.Run(Path.Combine(features, "setup.sh"));
        Assert.Contains("dropped\tC1\tnot sealed: ", result.Out);
        Assert.Contains("remove it by hand", result.Out);
        Assert.Equal("the owner's", File.ReadAllText(Path.Combine(root, "C1/mine.txt")));
        Assert.False(File.Exists(Path.Combine(features, "sealed/C1.patch")));
    }

    // A second feature on top of the first: the code gains NewApi and a test calls it.
    string Extra(string clone)
    {
        File.WriteAllText(Path.Combine(clone, "src/App/feature.txt"), "todo\n");
        rig.Commit(clone);
        File.WriteAllText(Path.Combine(clone, "src/App/feature.txt"), "done\n");
        File.WriteAllText(Path.Combine(clone, "src/App/Api.cs"), "NewApi\n");
        File.WriteAllText(Path.Combine(clone, "src/App.Test/FooFixture.cs"), Fixture(true, newApi: true));
        rig.Git(clone, "add", "-A");
        rig.Git(clone, "commit", "-q", "-m", "New: Call the new API", "-m", "BODY-SECRET");
        return rig.Git(clone, "rev-parse", "HEAD");
    }
}

/// <summary>benchmark/features/approver.sh: the stand-in's call, code's check of its answer, one round of changes, the approval.</summary>
public sealed class FeatureApproverDriverTests : FeatureBenchRig
{
    readonly string checkout;
    readonly string plugin;

    public FeatureApproverDriverTests()
    {
        checkout = rig.NewRepo("checkout", ("Tests/FooTests.cs", "class FooTests {}\n"));
        File.WriteAllText(Path.Combine(checkout, "Tests/FooTests.cs"), "class FooTests { [Test] public void Shows_the_thing() {} }\n");
        rig.Put(Path.Combine(checkout, ".stangent/tickets/K-1/ticket.json"), """{"ticket":{"summary":"Add the thing"},"description":"Please add the thing."}""");
        Tests("written");
        plugin = Path.Combine(rig.Dir, "plugin");
        Directory.CreateDirectory(Path.Combine(plugin, "scripts"));
        File.Copy(Path.Combine(DriverRig.RepoRoot, "plugin/scripts/cost-guard.sh"), Path.Combine(plugin, "scripts/cost-guard.sh"));
        rig.Put(Path.Combine(plugin, "scripts/feature-run.sh"), """
            #!/bin/bash
            printf 'feature-run %s\n' "$*" >>"$FAKE_LOG"
            printf 'recorded\t%s\ttests\n' "${@: -1}"
            """);
        Chmod(Path.Combine(plugin, "scripts/feature-run.sh"));
        rig.Env["PLUGIN_DIR"] = plugin;
        rig.Env["STANGENT_MAX_COST"] = "5";
        rig.Stangent("""
            "feature show K-1 --format md") echo '# Acceptance tests for K-1 (written)' ;;
            "feature approve K-1") echo "approved-by $GIT_CONFIG_VALUE_0" >>"$FAKE_LOG"; jq '.status = "approved"' .stangent/tickets/K-1/acceptance-tests.json >t && mv t .stangent/tickets/K-1/acceptance-tests.json; echo '{"ok":true,"result":{}}' ;;
            """);
    }

    void Tests(string status) => rig.Put(Path.Combine(checkout, ".stangent/tickets/K-1/acceptance-tests.json"),
        $$"""{"status":"{{status}}","tests":[{"n":1,"testFile":"Tests/FooTests.cs","testName":"FooTests.Shows_the_thing"},{"n":2,"testFile":"Tests/FooTests.cs","testName":"FooTests.Other"}]}""");

    static string Answer(string tests, string missing = "[]") =>
        $$$"""{"type":"result","is_error":false,"total_cost_usd":0.04,"structured_output":{"tests":{{{tests}}},"missing":{{{missing}}}}}""";

    DriverResult Run() => rig.RunIn(checkout, Path.Combine(features, "approver.sh"), "K-1");

    [Fact]
    public void All_kept_one_call_with_no_tools_the_ticket_and_the_tests_then_approved_under_the_stand_ins_name()
    {
        if (Skip) return;
        rig.ClaudeAnswers(Answer("""[{"n":1,"verdict":"keep","why":"w"},{"n":2,"verdict":"keep","why":"w"}]"""));
        var result = Run();

        Assert.Equal(0, result.Exit);
        Assert.Equal("approved\tK-1\t2 kept, 0 changed, 0 missing\n", result.Out);
        var call = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--tools  --setting-sources", call);
        Assert.Contains("--model claude-sonnet-5-5", call);
        Assert.Contains("--max-budget-usd 0.3", call);
        Assert.Contains("Please add the thing.", rig.ClaudeStdin);
        Assert.Contains("# Acceptance tests for K-1", rig.ClaudeStdin);
        Assert.Contains("+class FooTests { [Test] public void Shows_the_thing() {} }", rig.ClaudeStdin);   // the code as written
        Assert.Contains(rig.Calls(), c => c.StartsWith("approved-by approver stand-in", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("feature-run", StringComparison.Ordinal));
        var summary = Json(Path.Combine(checkout, ".stangent/tickets/K-1/approver/summary.json"));
        Assert.Equal(2, (int)summary["kept"]!);
        Assert.Equal(0.04, (double)summary["costUsd"]!);

        // Approved already: nothing more.
        Assert.Equal("approved\tK-1\talready approved\n", Run().Out);
        Assert.Single(rig.ClaudeCalls());
    }

    // D471 changed this on purpose (the owner's decision): the stand-in no longer takes the writer's own proposals ("yes to
    // all"); a simulated developer who knows the real commit answers on the ticket, and the tests are written from the pull.
    [Fact]
    public void D453_D471_questions_go_to_the_simulated_answerer_once_then_the_tests_are_written_from_the_ticket_and_walked()
    {
        if (Skip) return;
        var record = Path.Combine(checkout, ".stangent/tickets/K-1/acceptance-tests.json");
        var written = File.ReadAllText(record);
        rig.Put(Path.Combine(rig.Dir, "written.json"), written);
        rig.Put(record, """{"status":"questions","tests":[],"questions":[{"n":1,"question":"Should C:\\TV be valid on Linux?","proposed":"yes, as a Windows path","quote":"Add the thing"}]}""");
        // The answerer replies on the ticket copy; the test writer, run again with no hint, writes the tests from the pull.
        rig.Put(Path.Combine(features, "answerer.sh"), """
            #!/bin/bash
            printf 'answerer %s\n' "$*" >>"$FAKE_LOG"
            mkdir -p .stangent/tickets/K-1/answerer
            printf 'Answer 1: no, only paths of the OS it runs on\n' >.stangent/tickets/K-1/answerer/reply.md
            printf 'answered\t%s\t1 answer(s), simulated (biased toward the key)\n' "$1"
            """);
        Chmod(Path.Combine(features, "answerer.sh"));
        rig.Put(Path.Combine(plugin, "scripts/feature-run.sh"), $$"""
            #!/bin/bash
            printf 'feature-run %s\n' "$*" >>"$FAKE_LOG"
            cp '{{Path.Combine(rig.Dir, "written.json")}}' .stangent/tickets/K-1/acceptance-tests.json
            printf 'recorded\t%s\ttests\n' "${@: -1}"
            """);
        Chmod(Path.Combine(plugin, "scripts/feature-run.sh"));
        rig.ClaudeAnswers(Answer("""[{"n":1,"verdict":"keep","why":"w"},{"n":2,"verdict":"keep","why":"w"}]"""));
        var result = Run();

        Assert.Equal(0, result.Exit);
        Assert.Equal("approved\tK-1\t2 kept, 0 changed, 0 missing\n", result.Out);
        Assert.Contains("answerer K-1", rig.Calls());
        Assert.Equal("feature-run --tests K-1", Assert.Single(rig.Calls(), c => c.StartsWith("feature-run", StringComparison.Ordinal)));   // no hint
        var answers = File.ReadAllText(Path.Combine(checkout, ".stangent/tickets/K-1/approver/answers.md"));
        Assert.Contains("biased toward the key", answers);
        Assert.Contains("Answer 1: no, only paths of the OS it runs on", answers);
        Assert.Single(rig.ClaudeCalls());   // the stand-in's one call is on the tests (the answerer's is its own script's)

        // Asked again after the simulated answers: refused, nothing paid again.
        rig.Put(record, """{"status":"questions","tests":[],"questions":[{"n":1,"question":"q","proposed":"p","quote":"Add the thing"}]}""");
        Assert.Contains("asked again after the simulated answers", Run().Out);
        Assert.Single(rig.Calls(), c => c.StartsWith("answerer", StringComparison.Ordinal));
    }

    [Fact]
    public void D456_a_change_written_under_why_with_no_change_text_is_taken_from_why()
    {
        if (Skip) return;
        rig.ClaudeAnswers(Answer("""[{"n":1,"verdict":"keep","why":"w"},{"n":2,"verdict":"change","why":"Assert the exact title, not the missing bracket."}]"""));
        var result = Run();

        Assert.Equal(0, result.Exit);
        Assert.Single(rig.ClaudeCalls());   // no retry spent on where the words went
        Assert.Contains("Test 2 (`FooTests.Other`): Assert the exact title, not the missing bracket.", File.ReadAllText(Path.Combine(checkout, ".stangent/tickets/K-1/approver/hint.md")));
    }

    [Fact]
    public void A_change_writes_the_tests_again_once_with_it_as_the_hint_then_approves_without_a_second_look()
    {
        if (Skip) return;
        rig.ClaudeAnswers(Answer("""[{"n":1,"verdict":"keep","why":"w"},{"n":2,"verdict":"change","why":"w","change":"Don't pin the message."}]""", """["The empty case"]"""));
        var result = Run();

        Assert.Equal(0, result.Exit);
        Assert.Equal("approved\tK-1\t1 kept, 1 changed, 1 missing, written again once\n", result.Out);
        Assert.Single(rig.ClaudeCalls());
        var rewrite = Assert.Single(rig.Calls(), c => c.StartsWith("feature-run", StringComparison.Ordinal));
        Assert.Contains("--tests --hint", rewrite);
        Assert.Contains("Test 2 (`FooTests.Other`): Don't pin the message.", File.ReadAllText(Path.Combine(checkout, ".stangent/tickets/K-1/approver/hint.md")));
        Assert.Contains("No test shows this yet: The empty case", File.ReadAllText(Path.Combine(checkout, ".stangent/tickets/K-1/approver/hint.md")));
        Assert.Contains(rig.Calls(), c => c.StartsWith("approved-by", StringComparison.Ordinal));
    }

    // D475: a refused rewrite's reason was lost (only feature-run.sh's last line was kept); it sits in the state history.
    [Fact]
    public void D475_a_refused_rewrite_names_why_from_this_runs_history_and_keeps_the_writers_output()
    {
        if (Skip) return;
        rig.Put(Path.Combine(checkout, ".stangent/tickets/state-history.jsonl"),
            """{"id":"K-1/tests","to":"failed","reason":"an older failure"}""" + "\n");
        rig.Put(Path.Combine(plugin, "scripts/feature-run.sh"), """
            #!/bin/bash
            printf 'feature-run %s\n' "$*" >>"$FAKE_LOG"
            printf '%s\n' '{"id":"K-2/tests","to":"failed","reason":"another ticket"}' '{"id":"K-1/tests","to":"failed","reason":"tests[2] `FooTests.Other`: no test named it ran"}' >>.stangent/tickets/state-history.jsonl
            echo 'spent: 2 AI calls' >&2
            printf 'step_failed\t%s\ttests\n' "${@: -1}"
            """);
        Chmod(Path.Combine(plugin, "scripts/feature-run.sh"));
        rig.ClaudeAnswers(Answer("""[{"n":1,"verdict":"keep","why":"w"},{"n":2,"verdict":"keep","why":"w"}]""", """["The empty case"]"""));
        var result = Run();

        Assert.Equal(1, result.Exit);
        Assert.Equal("refused\tK-1\tthe tests written again with the stand-in's changes: step_failed: tests[2] `FooTests.Other`: no test named it ran\n", result.Out);
        Assert.Contains("spent: 2 AI calls", result.Err);   // still passed on to the caller
        var dir = Path.Combine(checkout, ".stangent/tickets/K-1/approver");
        Assert.Equal("step_failed\tK-1\ttests\n", File.ReadAllText(Path.Combine(dir, "tests-again.txt")));
        Assert.Contains("spent: 2 AI calls", File.ReadAllText(Path.Combine(dir, "tests-again.err.txt")));
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("approved-by", StringComparison.Ordinal));
    }

    // D477: the stand-in reads the guards with the tests (their code included) and answers each.
    [Fact]
    public void D477_the_stand_in_answers_every_guard_too_and_reads_its_code()
    {
        if (Skip) return;
        File.WriteAllText(Path.Combine(checkout, "Tests/KeepTests.cs"), "class KeepTests { [Test] public void Small_orders_go_through() {} }\n");
        rig.Put(Path.Combine(checkout, ".stangent/tickets/K-1/acceptance-tests.json"),
            """{"status":"written","tests":[{"n":1,"testFile":"Tests/FooTests.cs","testName":"FooTests.Shows_the_thing"},{"n":2,"testFile":"Tests/FooTests.cs","testName":"FooTests.Other"}],"guards":[{"n":3,"testFile":"Tests/KeepTests.cs","testName":"KeepTests.Small_orders_go_through"}]}""");
        rig.ClaudeAnswers(Answer("""[{"n":1,"verdict":"keep","why":"w"},{"n":2,"verdict":"keep","why":"w"}]"""));
        var result = Run();

        Assert.Equal(1, result.Exit);
        Assert.StartsWith("refused\tK-1\tthe stand-in's answer, twice: answer each test once by its number: 1, 2, 3", result.Out);
        Assert.Contains("+class KeepTests { [Test] public void Small_orders_go_through() {} }", rig.ClaudeStdin);
    }

    [Fact]
    public void An_answer_missing_a_test_gets_one_retry_then_is_refused_and_nothing_is_approved()
    {
        if (Skip) return;
        rig.ClaudeAnswers(Answer("""[{"n":1,"verdict":"keep","why":"w"}]"""));
        var result = Run();

        Assert.Equal(1, result.Exit);
        Assert.StartsWith("refused\tK-1\tthe stand-in's answer, twice: answer each test once by its number: 1, 2", result.Out);
        Assert.Equal(2, rig.ClaudeCalls().Count);
        Assert.Contains("Code refused your previous answer", rig.ClaudeStdin);
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("approved-by", StringComparison.Ordinal));
    }

    [Fact]
    public void No_cap_no_call()
    {
        if (Skip) return;
        rig.Env["STANGENT_MAX_COST"] = "";
        Assert.Equal(2, Run().Exit);
        Assert.Empty(rig.ClaudeCalls());
    }
}

/// <summary>benchmark/features/run.sh: the sealed key refused unless committed; the steps in order; arm B's one slice and
/// doubled caps, put back after; each arm's branch and record kept.</summary>
public sealed class FeatureRunBenchDriverTests : FeatureBenchRig
{
    readonly string checkout;
    readonly string plugin;
    string Out => Path.Combine(rig.Dir, "out");

    const string Yaml = "fix:\n  callBudget: { usd: 1, turns: 30 }\n  ticketUsd: 3\n  testBudget: { usd: 1, turns: 30 }\n";

    public FeatureRunBenchDriverTests()
    {
        checkout = Path.Combine(root, "C1");
        Directory.CreateDirectory(root);
        rig.Git(root, "init", "-q", "C1");
        File.WriteAllText(Path.Combine(checkout, "a.txt"), "code\n");
        File.WriteAllText(Path.Combine(checkout, ".git/info/exclude"), ".stangent/\nstangent.yaml\n");
        var sealedCommit = rig.Commit(checkout);
        File.WriteAllText(Path.Combine(checkout, "stangent.yaml"), Yaml);
        rig.Put(Path.Combine(features, "sealed/C1.patch"), "diff --git a/T.cs b/T.cs\n");
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Path.Combine(features, "sealed/C1.patch"))));
        rig.Put(Path.Combine(features, "sealed/manifest.json"),
            $$$"""{"C1":{"app":"sonarr","key":"FEAT-1","keySha256":"{{{sha}}}","tree":"{{{rig.Git(checkout, "rev-parse", "HEAD^{tree}")}}}","sealedCommit":"{{{sealedCommit}}}"}}""");
        rig.Put(Path.Combine(features, "precheck.json"), """{"C1":{"kept":true},"C9":{"kept":false,"why":"x"}}""");

        plugin = Path.Combine(rig.Dir, "plugin");
        Script(Path.Combine(plugin, "scripts/ticket-run.sh"), "mkdir -p .stangent/tickets/FEAT-1 && echo '{}' >.stangent/tickets/FEAT-1/bundle.json");
        Script(Path.Combine(plugin, "scripts/feature-run.sh"), """echo '{"status":"written","tests":[{"n":1,"level":"unit"},{"n":2,"level":"integration"}]}' >.stangent/tickets/FEAT-1/acceptance-tests.json""");
        Script(Path.Combine(features, "approver.sh"), """
            jq '.status = "approved"' .stangent/tickets/FEAT-1/acceptance-tests.json >t && mv t .stangent/tickets/FEAT-1/acceptance-tests.json
            mkdir -p .stangent/tickets/FEAT-1/approver && echo '{"kept":2,"changed":0,"missing":0}' >.stangent/tickets/FEAT-1/approver/summary.json
            """);
        // The fixer: records what the arm ran with, leaves a branch and a record.
        Script(Path.Combine(plugin, "scripts/fix-run.sh"), """
            arm=A; [ "$(jq '.slices | length' .stangent/tickets/FEAT-1/slices.json)" = 1 ] && arm=B
            jq -c '[.slices[].tests]' .stangent/tickets/FEAT-1/slices.json >>"$FAKE_DIR/fix-calls"
            # B's start refused before it replaced A's run; or B stopped on the cap.
            [ "$arm:$(cat "$FAKE_DIR/fix-mode" 2>/dev/null)" != B:refuse ] || { echo refused >>"$FAKE_DIR/fix-calls"; exit 1; }
            [ "$arm:$(cat "$FAKE_DIR/fix-mode" 2>/dev/null)" != B:cap ] || { echo cap >>"$FAKE_DIR/fix-calls"; exit 5; }
            grep -E 'callBudget|ticketUsd' stangent.yaml | tr -d '\n' >>"$FAKE_DIR/fix-calls"; echo " $*" >>"$FAKE_DIR/fix-calls"
            git branch -f stangent/feature-FEAT-1 "$(git commit-tree -m "$arm" 'HEAD^{tree}' -p HEAD)"
            mkdir -p .stangent/feature/FEAT-1 && echo '{"stop":{"reason":"fixed"},"steps":[]}' >.stangent/feature/FEAT-1/agent-run.json && echo r >.stangent/feature/FEAT-1/report.md
            """);
        rig.Env["PLUGIN_DIR"] = plugin;
        rig.Env["STANGENT"] = "stangent";
        rig.Stangent("""
            "graph build") mkdir -p .stangent && touch .stangent/graph.sqlite ;;
            "ticket pull FEAT-1") echo '{"ok":true}' ;;
            "feature slices FEAT-1") echo '{"testsHash":"h","slices":[{"n":1,"level":"unit","target":"t1","criterion":"a","tests":[1],"files":["x.cs"]},{"n":2,"level":"integration","target":"t2","criterion":"b","tests":[2],"files":null}],"waves":[[1],[2]]}' >.stangent/tickets/FEAT-1/slices.json ;;
            """);
    }

    void Script(string path, string body)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "#!/bin/bash\nset -e\n" + body.Replace("\r\n", "\n") + "\n");
        Chmod(path);
    }

    void CommitBench()
    {
        if (!Directory.Exists(Path.Combine(bench, ".git"))) rig.Git(bench, "init", "-q");
        rig.Commit(bench);
    }

    [Fact]
    public void An_uncommitted_key_is_refused_before_anything_runs()
    {
        if (Skip) return;
        rig.Git(bench, "init", "-q");
        var result = rig.Run(Path.Combine(features, "run.sh"), Out, "prepare");
        Assert.Equal(2, result.Exit);
        Assert.Contains("the key and manifest aren't committed", result.Err);
        Assert.Empty(rig.StangentCalls());
    }

    [Fact]
    public void The_run_needs_a_cap()
    {
        if (Skip) return;
        CommitBench();
        rig.Env["STANGENT_MAX_COST"] = "";
        var result = rig.Run(Path.Combine(features, "run.sh"), Out, "run");
        Assert.Equal(2, result.Exit);
        Assert.Contains("this phase is paid", result.Err);
    }

    [Fact]
    public void Both_arms_build_the_same_approved_tests_B_in_one_slice_with_doubled_caps_and_everything_is_put_back()
    {
        if (Skip) return;
        CommitBench();
        rig.Env["STANGENT_MAX_COST"] = "15";
        var result = rig.Run(Path.Combine(features, "run.sh"), Out, "prepare", "run");

        Assert.True(result.Exit == 0, result.Err);
        var calls = File.ReadAllLines(Path.Combine(rig.Dir, "fix-calls"));
        Assert.Equal(4, calls.Length);
        Assert.Equal("[[1],[2]]", calls[0]);
        Assert.Equal("  callBudget: { usd: 1, turns: 30 }  ticketUsd: 3 --feature --replace FEAT-1", calls[1]);
        Assert.Equal("[[1,2]]", calls[2]);
        Assert.Equal("  callBudget: { usd: 2, turns: 60 }  ticketUsd: 4 --feature --replace FEAT-1", calls[3]);

        Assert.Equal(Yaml, File.ReadAllText(Path.Combine(checkout, "stangent.yaml")));
        Assert.Equal(2, Json(Path.Combine(checkout, ".stangent/tickets/FEAT-1/slices.json"))["slices"]!.AsArray().Count);
        var b = Json(Path.Combine(Out, "C1/B/slices.json"));
        Assert.Equal("integration", (string)b["slices"]![0]!["level"]!);
        Assert.Null(b["slices"]![0]!["files"]);
        Assert.Equal("h", (string)b["testsHash"]!);
        Assert.Equal("[[1]]", b["waves"]!.ToJsonString());

        Assert.NotEmpty(rig.Git(checkout, "branch", "--list", "bench/A-FEAT-1"));
        Assert.NotEmpty(rig.Git(checkout, "branch", "--list", "bench/B-FEAT-1"));
        Assert.True(File.Exists(Path.Combine(Out, "C1/A/agent-run.json")));
        Assert.True(File.Exists(Path.Combine(Out, "C1/approver/summary.json")));
        Assert.Equal("approved", (string)Json(Path.Combine(Out, "C1/tests.json"))["status"]!);
        Assert.Single(rig.StangentCalls(), c => c == "stangent ticket pull FEAT-1");

        // Again: everything recorded, nothing runs.
        Assert.Equal(0, rig.Run(Path.Combine(features, "run.sh"), Out, "run").Exit);
        Assert.Equal(4, File.ReadAllLines(Path.Combine(rig.Dir, "fix-calls")).Length);
    }

    [Fact]
    public void A_refused_B_start_is_not_scored_as_A_and_a_cap_stop_puts_the_switch_back()
    {
        if (Skip) return;
        CommitBench();
        rig.Env["STANGENT_MAX_COST"] = "15";
        File.WriteAllText(Path.Combine(rig.Dir, "fix-mode"), "refuse");
        Assert.Equal(0, rig.Run(Path.Combine(features, "run.sh"), Out, "prepare", "run").Exit);
        Assert.True(File.Exists(Path.Combine(Out, "C1/A/agent-run.json")));
        Assert.False(File.Exists(Path.Combine(Out, "C1/B/agent-run.json")));      // A's leftovers aren't B's record
        Assert.True(File.Exists(Path.Combine(Out, "C1/B/not-recorded.txt")));
        Assert.Empty(rig.Git(checkout, "branch", "--list", "bench/B-FEAT-1"));
        Assert.Equal(Yaml, File.ReadAllText(Path.Combine(checkout, "stangent.yaml")));

        File.WriteAllText(Path.Combine(rig.Dir, "fix-mode"), "cap");
        var stopped = rig.Run(Path.Combine(features, "run.sh"), Out, "run");
        Assert.Equal(5, stopped.Exit);
        Assert.Contains("stopped (5) at C1 arm B", stopped.Err);
        Assert.Equal(Yaml, File.ReadAllText(Path.Combine(checkout, "stangent.yaml")));
        Assert.Equal(2, Json(Path.Combine(checkout, ".stangent/tickets/FEAT-1/slices.json"))["slices"]!.AsArray().Count);

        // A run killed hard inside arm B (no trap): the next run puts the switch back before anything else.
        File.WriteAllText(Path.Combine(checkout, "stangent.yaml"), Yaml.Replace("{ usd: 1, turns: 30 }\n  ticketUsd: 3", "{ usd: 2, turns: 60 }\n  ticketUsd: 4"));
        File.WriteAllText(Path.Combine(checkout, ".stangent/tickets/FEAT-1/slices.json"), "{\"slices\":[{\"tests\":[1,2]}]}");
        File.WriteAllText(Path.Combine(rig.Dir, "fix-mode"), "");
        var resumed = rig.Run(Path.Combine(features, "run.sh"), Out, "run");
        Assert.True(resumed.Exit == 0, resumed.Err);
        Assert.Contains("arm B's caps were still in stangent.yaml", resumed.Err);
        Assert.Equal(Yaml, File.ReadAllText(Path.Combine(checkout, "stangent.yaml")));
        Assert.True(File.Exists(Path.Combine(Out, "C1/B/agent-run.json")));
        Assert.NotEqual(rig.Git(checkout, "rev-parse", "bench/A-FEAT-1"), rig.Git(checkout, "rev-parse", "bench/B-FEAT-1"));
        var calls = File.ReadAllLines(Path.Combine(rig.Dir, "fix-calls"));
        Assert.Equal("[[1,2]]", calls[^2]);                                       // B ran from the restored two slices
    }
}

/// <summary>benchmark/features/score.py: the key on each arm's branch, wrong tests, tokens and the frozen bars.</summary>
public sealed class FeatureScoreDriverTests : FeatureBenchRig
{
    // D479: the name adapter may change names and calls only; code refuses a changed literal, test case or assertion.
    [Fact]
    public void D479_the_adapters_answer_may_rename_but_never_change_a_literal_a_test_case_or_an_assertion()
    {
        if (Skip) return;
        var dir = Path.Combine(rig.Dir, "adapt");
        rig.Put(Path.Combine(dir, "T/PathFixture.cs"), """
            [TestCase(@"C:\TV", true)] // a "comment"
            public void valid(string path, bool ok) { path.IsPathValid(PathValidationType.AnyOs).Should().Be(ok); Assert.That(1.5m > 0); }
            """);
        var py = Path.Combine(rig.Dir, "check.py");
        rig.Put(py, $$"""
            import importlib.util, json, sys
            spec = importlib.util.spec_from_file_location("keyrun", "{{Path.Combine(features, "keyrun.py")}}")
            k = importlib.util.module_from_spec(spec); spec.loader.exec_module(k)
            src = open("{{Path.Combine(dir, "T/PathFixture.cs")}}").read()
            def p(content, path="T/PathFixture.cs"):
                return k.adapt_problems("{{dir}}", ["T/PathFixture.cs"], {"files": [{"path": path, "content": content}]})[0]
            print(json.dumps({
                "renamed": p(src.replace("IsPathValid(PathValidationType.AnyOs)", "IsValidPath(PathKind.Any)")),
                "literal": p(src.replace("1.5m", "2.5m")),
                "testCase": p(src.replace(", true)]", ", false)]")),
                "assertion": p(src.replace(" Assert.That(1.5m > 0);", " var _ = 1.5m > 0;")),
                "otherFile": p(src, "T/Other.cs"),
                "comment": p(src.replace("a \"comment\"", "renamed")),
            }))
            """);
        var result = rig.Run(rig.WriteScript("check.sh", $"exec /usr/bin/python3 -I '{py}'"));
        Assert.True(result.Exit == 0, result.Err);
        var r = JsonNode.Parse(result.Out)!;
        Assert.Empty(r["renamed"]!.AsArray());
        Assert.Empty(r["comment"]!.AsArray());                                          // comments aren't literals
        Assert.Equal("PathFixture.cs: its literals changed", (string)r["literal"]![0]!);
        Assert.Contains("PathFixture.cs: its test attributes changed", r["testCase"]!.AsArray().Select(x => (string)x!));
        Assert.Equal("PathFixture.cs: its count of assertions changed", (string)r["assertion"]![0]!);
        Assert.Equal("a file the key doesn't touch, or no content", (string)r["otherFile"]![0]!);
    }

    [Fact]
    public void Green_and_right_green_and_wrong_and_the_bars()
    {
        if (Skip) return;
        var (clone, commit) = App("sonarr-clone");
        rig.Env["SONARR_CLONE"] = clone;
        Exe("gh", "#!/bin/bash\necho '{\"title\":\"t\",\"body\":\"b\"}'");
        Candidates($"C1\tsonarr\t{commit}\t77\tFEAT-1\tplan");
        Assert.Equal(0, rig.Run(Path.Combine(features, "setup.sh")).Exit);

        // Arm A built the feature; arm B made its own tests pass without it (and wrote one into the key's fixture file).
        var checkout = Path.Combine(root, "C1");
        rig.Git(checkout, "checkout", "-q", "-b", "bench/A-FEAT-1");
        File.WriteAllText(Path.Combine(checkout, "src/App/feature.txt"), "done\n");
        File.WriteAllText(Path.Combine(checkout, "src/App.Test/FooFixture.cs"), Fixture(false) + "// stangent's test\n");
        rig.Commit(checkout);
        rig.Git(checkout, "checkout", "-q", "-b", "bench/B-FEAT-1", "HEAD~1");
        File.WriteAllText(Path.Combine(checkout, "src/App/other.txt"), "x\n");
        rig.Commit(checkout);
        rig.Git(checkout, "checkout", "-q", "master");

        var output = Path.Combine(rig.Dir, "out");
        foreach (var (arm, tokens) in new[] { ("A", 100), ("B", 60) })
            rig.Put(Path.Combine(output, $"C1/{arm}/agent-run.json"),
                $$"""{"stop":{"reason":"fixed"},"steps":[{"name":"tests","inputTokens":999,"costUsd":0.3},{"name":"fixer","inputTokens":{{tokens}},"outputTokens":0,"costUsd":0.05}],"slices":[{"done":true}]}""");
        rig.Put(Path.Combine(output, "C1/tests.json"), """{"status":"approved","tests":[{"level":"unit"}]}""");
        var script = rig.WriteScript("score.sh", $"exec /usr/bin/python3 -I '{Path.Combine(features, "score.py")}' \"$@\"");
        var result = rig.Run(script, output);

        Assert.True(result.Exit == 0, result.Err);
        var score = Json(Path.Combine(output, "score.json"));
        var row = score["features"]![0]!;
        Assert.True((bool)row["A"]!["right"]!);
        Assert.False((bool)row["A"]!["wrongTests"]!);
        Assert.False((bool)row["B"]!["right"]!);
        Assert.True((bool)row["B"]!["wrongTests"]!);
        Assert.Equal(100, (int)row["A"]!["tokens"]!);                          // the fixer's only: the writer is shared
        Assert.Equal("failed", (string)score["result"]!["bar1"]!["verdict"]!);  // 1 right, the bar is 6 of 10
        Assert.Equal("passed", (string)score["result"]!["bar2"]!["verdict"]!);  // A right on more than B
        Assert.Contains("| A | 1 | 1 | 1 | 0 |", result.Out);
        Assert.False(Directory.Exists(Path.Combine(logs, "C1/score-A")));      // the clone holding the built key is gone
        Assert.Equal("master", rig.Git(checkout, "rev-parse", "--abbrev-ref", "HEAD"));
    }
}

/// <summary>benchmark/features/answerer.sh (D471): the questions "posted" into the run's own copy of the ticket, the
/// simulated developer's one call (the commit's message and code change, never its tests), code's check of its answer,
/// the reply read back by a pull of that copy; and score.py counting its features apart, labelled biased.</summary>
public sealed class FeatureAnswererDriverTests : FeatureBenchRig
{
    readonly string checkout;
    readonly string replay;
    const string NewLine = "return path.IsValidFor(OperatingSystem.Current);";

    public FeatureAnswererDriverTests()
    {
        // The developers' commit in the full-history clone: a code change and a test change.
        var clone = rig.NewRepo("sonarr", ("src/NzbDrone.Core/Paths.cs", "return true;\n"), ("src/NzbDrone.Core.Test/PathsFixture.cs", "class PathsFixture {}\n"));
        File.WriteAllText(Path.Combine(clone, "src/NzbDrone.Core/Paths.cs"), NewLine + "\n");
        File.WriteAllText(Path.Combine(clone, "src/NzbDrone.Core.Test/PathsFixture.cs"), "class PathsFixture { void KEY_SECRET_Windows_path_on_linux() {} }\n");
        rig.Git(clone, "add", "-A");
        rig.Git(clone, "commit", "-q", "-m", "New: Better path validation", "-m", "Paths from another OS are refused.");
        var commit = rig.Git(clone, "rev-parse", "HEAD");
        rig.Env["SONARR_CLONE"] = clone;
        rig.Env["ANSWERER_PRIVATE"] = Path.Combine(rig.Dir, "private");
        rig.Put(Path.Combine(features, "sealed/manifest.json"), "{\"S7\":{\"key\":\"K-1\",\"app\":\"sonarr\",\"commit\":\"" + commit + "\"}}");

        // The committed replay fixture, with no comments.
        replay = Path.Combine(rig.Dir, "fixtures");
        rig.Put(Path.Combine(replay, "K-1/raw/getJiraIssue.json"), new JsonObject
        {
            ["content"] = new JsonArray(new JsonObject
            {
                ["type"] = "text",
                ["text"] = """{"data":{"key":"K-1","fields":{"summary":"Improve path validation","description":"","comment":{"comments":[],"total":0,"maxResults":0,"startAt":0}}}}""",
            }),
        }.ToJsonString());

        checkout = rig.NewRepo("checkout", ("README.md", "x\n"));
        File.WriteAllText(Path.Combine(checkout, "stangent.yaml"), $"version: 1\ntickets:\n  site: features-replay.invalid\n  replay: '{replay}'\n");
        rig.Put(Path.Combine(checkout, ".stangent/tickets/K-1/ticket.json"), """{"ticket":{"summary":"Improve path validation"},"description":""}""");
        rig.Put(Path.Combine(checkout, ".stangent/tickets/K-1/acceptance-tests.json"),
            """{"status":"questions","tests":[],"questions":[{"n":1,"question":"Should C:\\TV count as valid on Linux?","proposed":"yes","quote":"Improve path validation"}]}""");
        rig.Put(Path.Combine(checkout, ".stangent/tickets/K-1/drafts/feature-internal.json"),
            """{"kind":"feature","tone":"internal","text":"1. Should C:\\TV count as valid on Linux?\n   - Proposed: yes","posted":null}""");
        var plugin = Path.Combine(rig.Dir, "plugin");
        Directory.CreateDirectory(Path.Combine(plugin, "scripts"));
        File.Copy(Path.Combine(DriverRig.RepoRoot, "plugin/scripts/cost-guard.sh"), Path.Combine(plugin, "scripts/cost-guard.sh"));
        rig.Env["PLUGIN_DIR"] = plugin;
        rig.Env["STANGENT_MAX_COST"] = "5";
        // The pull: what stangent.yaml points at and how many comments the copy holds, at that moment.
        rig.Stangent("""
            "ticket pull K-1") grep '^  replay:' stangent.yaml >>"$FAKE_LOG"
              jq -r '.content[0].text | fromjson | .data.fields.comment.comments | map(.id + " " + .author.displayName) | join("; ")' .stangent/tickets/K-1/answerer/replay/K-1/raw/getJiraIssue.json >>"$FAKE_LOG"
              echo '{"ok":true,"result":{"answers":{"state":"answered"}}}' ;;
            """);
    }

    static string Answer(string answers) => $$$"""{"type":"result","is_error":false,"total_cost_usd":0.05,"structured_output":{"answers":{{{answers}}}}}""";

    DriverResult Run() => rig.RunIn(checkout, Path.Combine(features, "answerer.sh"), "K-1");

    [Fact]
    public void The_answerer_sees_the_commit_never_its_tests_replies_on_a_copy_of_the_ticket_and_the_pull_reads_it()
    {
        if (Skip) return;
        rig.ClaudeAnswers(Answer("""[{"n":1,"answer":"No: a Windows path like C:\\TV is not valid when Sonarr runs on Linux."}]"""));
        var yaml = File.ReadAllText(Path.Combine(checkout, "stangent.yaml"));
        var result = Run();

        Assert.True(result.Exit == 0, result.Err);
        Assert.Equal("answered\tK-1\t1 answer(s), simulated (biased toward the key)\n", result.Out);
        var call = Assert.Single(rig.ClaudeCalls());
        Assert.Contains("--tools  --setting-sources", call);
        Assert.Contains("--model claude-sonnet-5-5", call);
        var stdin = rig.ClaudeStdin;
        Assert.Contains("1. Should C:\\TV count as valid on Linux?", stdin);
        Assert.Contains("New: Better path validation", stdin);
        Assert.Contains("+" + NewLine, stdin);
        Assert.DoesNotContain("KEY_SECRET", stdin);                       // the key's test change is never shown
        Assert.DoesNotContain("PathsFixture", stdin);
        // The commit's change is the feature's own fix: it and the input holding it stay out of the checkout the fixers use.
        Assert.Contains(NewLine, File.ReadAllText(Path.Combine(rig.Dir, "private/K-1/change.diff")));
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(checkout, ".stangent"), "*", SearchOption.AllDirectories),
            f => File.ReadAllText(f).Contains(NewLine, StringComparison.Ordinal));

        var dir = Path.Combine(checkout, ".stangent/tickets/K-1/answerer");
        Assert.Equal("Answer 1: No: a Windows path like C:\\TV is not valid when Sonarr runs on Linux.\n", File.ReadAllText(Path.Combine(dir, "reply.md")));
        // The pull read the run's copy: the questions comment, then the reply after it; stangent.yaml is put back after.
        Assert.Contains(rig.Calls(), c => c.StartsWith("  replay: '", StringComparison.Ordinal) && c.Contains(".stangent/tickets/K-1/answerer/replay", StringComparison.Ordinal));
        Assert.Contains(rig.Calls(), c => c.StartsWith("bench-q1 approver stand-in", StringComparison.Ordinal) && c.Contains("; bench-a1 Developer stand-in (benchmark, D471: knows the developers' commit, biased toward the key)", StringComparison.Ordinal));
        Assert.Equal(yaml, File.ReadAllText(Path.Combine(checkout, "stangent.yaml")));
        var fixture = JsonNode.Parse((string)Json(Path.Combine(replay, "K-1/raw/getJiraIssue.json"))["content"]![0]!["text"]!)!;
        Assert.Empty(fixture["data"]!["fields"]!["comment"]!["comments"]!.AsArray());   // the committed fixture is untouched
        var draft = Json(Path.Combine(checkout, ".stangent/tickets/K-1/drafts/feature-internal.json"));
        Assert.Equal("bench-q1", (string?)draft["posted"]!["commentId"]);
        var summary = Json(Path.Combine(dir, "summary.json"));
        Assert.True((bool)summary["simulated"]!);
        Assert.Contains("biased toward the key", (string?)summary["biased"]);
        Assert.Equal("answered", (string?)summary["pulled"]);
    }

    [Fact]
    public void An_answer_copying_a_line_of_the_change_goes_to_the_retry_and_twice_is_refused()
    {
        if (Skip) return;
        rig.ClaudeAnswers(Answer("[{\"n\":1,\"answer\":\"Do this: " + NewLine + "\"}]"));
        var result = Run();

        Assert.Equal(1, result.Exit);
        Assert.StartsWith("refused\tK-1\tthe answerer's answer, twice: answer 1: it copies a line of the change", result.Out);
        Assert.Equal(2, rig.ClaudeCalls().Count);
        Assert.Contains("# Code refused your previous answer", File.ReadAllText(Path.Combine(rig.Dir, "private/K-1/input-2.md")));
        Assert.DoesNotContain(rig.Calls(), c => c.StartsWith("stangent ticket pull", StringComparison.Ordinal));

        // Once only: run again, nothing is paid for again.
        Assert.Contains("was refused before", Run().Out);
        Assert.Equal(2, rig.ClaudeCalls().Count);
    }

    [Fact]
    public void Score_counts_a_feature_answered_by_the_simulation_apart_labelled_biased_and_out_of_the_bars()
    {
        if (Skip) return;
        rig.Put(Path.Combine(features, "precheck.json"), """{"C1":{"kept":true},"C2":{"kept":true}}""");
        rig.Put(Path.Combine(features, "sealed/manifest.json"), """{"C1":{"key":"FEAT-1","app":"sonarr"},"C2":{"key":"FEAT-2","app":"sonarr"}}""");
        var output = Path.Combine(rig.Dir, "out");
        foreach (var id in new[] { "C1", "C2" })
        {
            rig.Put(Path.Combine(output, $"{id}/A/agent-run.json"), """{"stop":{"reason":"fixed"},"steps":[{"name":"fixer","inputTokens":10,"outputTokens":0,"costUsd":0.05}],"slices":[{"done":true}]}""");
            rig.Put(Path.Combine(output, $"{id}/A/key-run.json"), """{"result":"passed","ran":1,"passed":1,"failed":0}""");
            rig.Put(Path.Combine(output, $"{id}/tests.json"), """{"status":"approved","tests":[{"level":"unit"}]}""");
        }
        rig.Put(Path.Combine(output, "C2/answerer/summary.json"), """{"simulated":true,"costUsd":0.05}""");
        var script = rig.WriteScript("score.sh", $"exec /usr/bin/python3 -I '{Path.Combine(features, "score.py")}' \"$@\"");
        var result = rig.Run(script, output, "--no-keyrun");

        Assert.True(result.Exit == 0, result.Err);
        var score = Json(Path.Combine(output, "score.json"));
        var arm = score["result"]!["arms"]!["A"]!;
        Assert.Equal(1, (int)arm["right"]!);                          // the unbiased count, which the bars use
        Assert.Equal(2, (int)arm["rightWithSimulated"]!);
        Assert.Equal("C2", (string?)arm["rightSimulated"]![0]);
        Assert.Equal("simulated", (string?)score["features"]![1]!["answers"]);
        Assert.Contains("arm A right by the key on 1 of 2 features (bar: at least 6 of 10); with simulated answers 2 of 2 (biased toward the key, no bar)",
            (string?)score["result"]!["bar1"]!["why"]);
        Assert.Contains("| C2 FEAT-2 (answers: simulated, biased) |", result.Out);
        Assert.Contains("| A | 2 | 2 | 1 | 0 | $0.10 | 2 (C2: biased toward the key) |", result.Out);
        Assert.Contains("Right by the key, arm A: 1 of 2 unbiased; 2 of 2 with simulated answers.", result.Out);
    }
}
