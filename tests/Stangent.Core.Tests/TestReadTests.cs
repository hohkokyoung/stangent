using System.Text.Json.Nodes;
using Stangent.Flows;
using Stangent.Graph;
using Stangent.Spec.Tests;
using Stangent.Tickets.Proof;

namespace Stangent.Core.Tests;

/// <summary>Phase 5 layer 6b (D522, D523 (3)–(5)): the reader's input picked by code, its answers checked by code (fake answers, no
/// AI), the verdicts stored in <c>checked.json</c> v2 and reused, <c>flows build</c> counting them and the pages saying so.</summary>
public sealed class TestReadTests : IDisposable
{
    readonly TempRepo repo = new();
    string Root => repo.Root;

    public void Dispose() => repo.Dispose();

    void Write(string rel, string text)
    {
        var path = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    string Hash(string rel) => TestCoverage.Hash(File.ReadAllText(Path.Combine(Root, rel)));

    void Git(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    const string Service = "src/SeriesService.cs", Controller = "src/SeriesController.cs", Other = "src/Other.cs";
    const string ServiceTests = "tests/SeriesServiceFixture.cs", ControllerTests = "tests/SeriesControllerFixture.cs";
    const string ServiceFixture = "App.Tests.SeriesServiceFixture", ControllerFixture = "App.Tests.SeriesControllerFixture", OtherFixture = "App.Tests.OtherFixture";
    const string Handler = "App|M:App.SeriesController.GetSeriesById(System.Int32)";

    static JsonObject Tested(params string[] classes) => new()
    {
        ["measured"] = true, ["grain"] = "test-class", ["count"] = classes.Length,
        ["classes"] = new JsonArray([.. classes.Select(c => (JsonNode)c)]), ["checks"] = new JsonArray(),
    };

    static JsonObject Step(string kind, string what, string at, string? point = null) =>
        new() { ["kind"] = kind, ["what"] = what, ["at"] = at, ["point"] = point, ["conditions"] = new JsonArray() };

    void FlowFile(string slug, string id, string name, string kind, JsonObject start, JsonArray steps, JsonArray exits, JsonArray scenarios)
    {
        var flow = new JsonObject
        {
            ["contract"] = "flows", ["version"] = 7, ["id"] = id, ["name"] = name, ["kind"] = kind, ["start"] = start,
            ["actor"] = new JsonObject { ["who"] = "signed-in user" }, ["steps"] = steps, ["exits"] = exits, ["scenarios"] = scenarios,
        };
        Write($"specs/areas/{slug}/{id}.json", flow.ToJsonString());
    }

    /// <summary>Sonarr's Add a series and a read-only Get, in small: a bare rethrow in a catch with no variable (can't be switched
    /// off), a save whose result is used (can't be skipped), and a handler that only reads; a second area with one exit.</summary>
    CodeGraph Setup()
    {
        Write("specs/areas.yaml", "areas:\n- name: 'Series'\n- name: 'Other'\n");
        Write(Service, string.Join("\n",
            "public class SeriesService {",
            "  public int AddSeries(Series series)",
            "  {",
            "    try { Validate(series); }",
            "    catch (ValidationException) { throw; }",
            "    var id = _repo.Insert(series);",
            "    _events.Publish(new SeriesAdded(id));",
            "    return id;",
            "  }",
            "}", ""));
        Write(Controller, string.Join("\n",
            "public class SeriesController {",
            "  public Series GetSeriesById(int id)",
            "  {",
            "    var s = _service.Find(id);",
            "    return s;",
            "  }",
            "}", ""));
        Write(Other, "public class Other {\n  public void Run() {\n    catch (IOException) { return; }\n  }\n}\n");
        Write(ServiceTests, string.Join("\n",
            "public class SeriesServiceFixture : TestBase {",
            "  [Test]",
            "  public void should_add_series()",
            "  {",
            "    Subject.AddSeries(new Series());",
            "    Mocker.GetMock<IRepo>().Verify(v => v.Insert(It.IsAny<Series>()), Times.Once());",
            "  }",
            "  [Test]",
            "  public void should_fail_validation()",
            "  {",
            "    var x = Subject.AddSeries(null);",
            "    EnsureRejected(x);",
            "  }",
            "  void EnsureRejected(int x)",
            "  {",
            "    Assert.That(x, Is.EqualTo(0));",
            "  }",
            "}", ""));
        Write(ControllerTests, string.Join("\n",
            "public class SeriesControllerFixture {",
            "  [Test]",
            "  public void should_get()",
            "  {",
            "    var s = Subject.GetSeriesById(1);",
            "    s.Title.Should().Be(\"x\");",
            "  }",
            "}", ""));
        Write("tests/BaseFixture.cs", "public abstract class BaseFixture {\n  [Test]\n  public void base_reads()\n  {\n    Assert.NotNull(Subject.GetSeriesById(2));\n  }\n}\n");

        var exitSc = new JsonObject { ["name"] = "x", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(ServiceFixture, OtherFixture) };
        FlowFile("series", "click-add-series", "Add series", "click",
            new JsonObject { ["point"] = "ts|web/add.ts#Add.add", ["at"] = "web/add.html:1" },
            new JsonArray(Step("http", "calls POST /api/series", "web/add.ts:3", "endpoint:App|POST /api/series"),
                Step("call", "runs SeriesService.AddSeries", $"{Service}:2", "App|M:App.SeriesService.AddSeries(App.Series)"),
                Step("database", "saves Series through IRepo.Insert", $"{Service}:6")),
            new JsonArray(new JsonObject { ["kind"] = "throw", ["what"] = "throws ValidationException", ["at"] = $"{Service}:5", ["code"] = "catch (ValidationException) { throw; }", ["conditions"] = new JsonArray() }),
            new JsonArray(new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(ServiceFixture) }, exitSc));
        var many = new[] { ControllerFixture, "App.Tests.DerivedFixture" }.Concat(Enumerable.Range(1, 5).Select(i => $"App.Tests.C{i}Fixture")).ToArray();
        FlowFile("series", "endpoint-get-series", "Get series", "endpoint",
            new JsonObject { ["point"] = Handler, ["at"] = $"{Controller}:2" },
            new JsonArray(Step("database", "reads Series through IService.Find", $"{Controller}:4")),
            new JsonArray(), new JsonArray(new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(many) }));
        FlowFile("other", "job-other", "Other job", "job",
            new JsonObject { ["point"] = "App|M:App.Other.Run", ["at"] = $"{Other}:2" }, new JsonArray(),
            new JsonArray(new JsonObject { ["kind"] = "return", ["what"] = "returns", ["at"] = $"{Other}:3", ["code"] = "catch (IOException) { return; }", ["conditions"] = new JsonArray() }),
            new JsonArray(new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested() },
                new JsonObject { ["name"] = "y", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(OtherFixture) }));
        // Shared code the Other job goes through, read-only, run by a class: its main path is no behaviour, never sent (D530).
        FlowFile("other", "shared-other-run", "Other.Run", "shared",
            new JsonObject { ["point"] = "App|M:App.Other.Run", ["at"] = $"{Other}:2" }, new JsonArray(),
            new JsonArray(new JsonObject { ["kind"] = "return", ["what"] = "returns", ["at"] = $"{Other}:3", ["code"] = "catch (IOException) { return; }", ["conditions"] = new JsonArray() }),
            new JsonArray(new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(OtherFixture) },
                new JsonObject { ["name"] = "y", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(OtherFixture) }));
        Write("specs/flows/index.json", new JsonObject
        {
            ["flows"] = new JsonArray(
                new JsonObject { ["id"] = "shared-other-run", ["file"] = "specs/areas/other/shared-other-run.json" },
                new JsonObject { ["id"] = "click-add-series", ["file"] = "specs/areas/series/click-add-series.json" },
                new JsonObject { ["id"] = "endpoint-get-series", ["file"] = "specs/areas/series/endpoint-get-series.json" },
                new JsonObject { ["id"] = "job-other", ["file"] = "specs/areas/other/job-other.json" }),
        }.ToJsonString());

        // Coverage: who ran what. Five more classes ran the handler's end, so one path has seven candidates (five are sent).
        var cov = new TestCoverage { Commit = "c0ffee1" };
        foreach (var f in new[] { Service, Controller, Other }) cov.Files[f] = Hash(f);
        cov.Classes.Add(new CoveredClass(ServiceFixture, "p", 2, 0, new Dictionary<string, SortedSet<int>> { [Service] = [2, 3, 4, 5, 6, 7, 8, 9] }));
        cov.Classes.Add(new CoveredClass(OtherFixture, "p", 1, 0, new Dictionary<string, SortedSet<int>> { [Service] = [5], [Other] = [3] }));
        foreach (var c in many) cov.Classes.Add(new CoveredClass(c, "p", 1, 0, new Dictionary<string, SortedSet<int>> { [Controller] = [2, 3, 4, 5, 6] }));
        cov.Save(Root);

        // Switch-off verdicts (test-map v1, as 6a left them): the rethrow and the used save can't be switched off; a runs-only pair
        // on the rethrow is code's and never sent.
        Write(TestChecks.RelativePath, new JsonObject
        {
            ["contract"] = "test-map", ["version"] = 1,
            ["checks"] = new JsonArray(
                V(Service, 5, ServiceFixture, CheckVerdict.CantSwitchOff, "a bare rethrow in a `catch` that names no variable, so the caught error can't be wrapped"),
                V(Service, 5, OtherFixture, CheckVerdict.RunsOnly, null),
                V(Service, 6, ServiceFixture, CheckVerdict.CantSwitchOff, "its change's result is used (assigned, or a lambda)"),
                V(Other, 3, OtherFixture, CheckVerdict.CantSwitchOff, "its condition is a `catch`, which can't be switched off by rewriting it")),
        }.ToJsonString());

        var app = new ProjectFragment { ProjectId = "App", Fingerprint = "x" };
        app.Nodes.Add(new Node("App|M:App.SeriesService.AddSeries(App.Series)", NodeKind.Method, "App.SeriesService.AddSeries", "App", Service, 2, 9));
        app.Nodes.Add(new Node(Handler, NodeKind.Method, "App.SeriesController.GetSeriesById", "App", Controller, 2, 6));
        app.Nodes.Add(new Node("App|M:App.Other.Run", NodeKind.Method, "App.Other.Run", "App", Other, 2, 4));
        var tests = new ProjectFragment { ProjectId = "App.Tests", Fingerprint = "y" };
        void M(string cls, string name, string file, int line, int end) =>
            tests.Nodes.Add(new Node($"App.Tests|M:App.Tests.{cls}.{name}", NodeKind.Method, $"App.Tests.{cls}.{name}", "App.Tests", file, line, end, IsTest: true));
        M("SeriesServiceFixture", "should_add_series", ServiceTests, 3, 7);
        M("SeriesServiceFixture", "should_fail_validation", ServiceTests, 9, 13);
        M("SeriesServiceFixture", "EnsureRejected(System.Int32)", ServiceTests, 14, 17);
        M("SeriesControllerFixture", "should_get", ControllerTests, 3, 7);
        M("BaseFixture", "base_reads", "tests/BaseFixture.cs", 3, 6);
        tests.Nodes.Add(new Node("App.Tests|T:App.Tests.BaseFixture", NodeKind.Type, "App.Tests.BaseFixture", "App.Tests", "tests/BaseFixture.cs", 1, 7, true));
        tests.Nodes.Add(new Node("App.Tests|T:App.Tests.DerivedFixture", NodeKind.Type, "App.Tests.DerivedFixture", "App.Tests", "tests/Derived.cs", 1, 1, true));
        tests.Edges.Add(new Edge("App.Tests|T:App.Tests.DerivedFixture", "App.Tests|T:App.Tests.BaseFixture", EdgeKind.Inherits, Label.Certain));
        var g = new CodeGraph { Commit = "c0ffee1" };
        g.Fragments["App"] = app;
        g.Fragments["App.Tests"] = tests;
        return g;

        JsonObject V(string file, int line, string cls, string verdict, string? why)
        {
            var o = new JsonObject { ["file"] = file, ["line"] = line, ["class"] = cls, ["verdict"] = verdict, ["assertNamesError"] = false, ["exitFileHash"] = Hash(file), ["fingerprint"] = "x" };
            if (why is not null) o["why"] = why;
            return o;
        }
    }

    void Answer(int area, string json) => Write($".stangent/tests/read/area-{area}/output.json", json);

    // D532: every `checks` now says what its assert would see with the path doing nothing (`ifBroken`).
    static string Checks(string pair, string test, string at, string quote, string? ifBroken = "It would see no series saved, so the assert fails.") =>
        $$"""{ "pair": "{{pair}}", "answer": "checks", "test": "{{test}}", "at": "{{at}}", "quote": "{{quote.Replace("\"", "\\\"", StringComparison.Ordinal)}}"{{(ifBroken is null ? "" : $", \"ifBroken\": \"{ifBroken}\"")}} }""";

    static string Doesnt(string pair, string why) => $$"""{ "pair": "{{pair}}", "answer": "doesnt", "why": "{{why}}" }""";

    [Fact]
    public void Code_picks_the_paths_it_cant_switch_off_and_at_most_five_classes_each_never_a_pair_code_judged()
    {
        var g = Setup();
        var mapId = TestPages.Load(Root).MapId;
        Assert.Equal("no_areas", Assert.Throws<StangentException>(() => TestRead.Run(repo.Repo, g, mapId, [], "1")).Code);

        // No cost choice: counted per area (how bar 6b picks its areas, D523 (5)), nothing prepared.
        var (counted, none) = TestRead.Run(repo.Repo, g, mapId, [1, 2], null);
        Assert.Null(none);
        Assert.Equal(4, (int)counted["paths"]!);   // not the shared code's main path (D530)
        Assert.Equal(1 + 1 + 5 + 1, (int)counted["pairs"]!);
        Assert.Equal(2, (int)counted["cut"]!);
        var byArea = counted["byArea"]!.AsArray();
        Assert.Equal((3, 7), ((int)byArea[0]!["paths"]!, (int)byArea[0]!["pairs"]!));
        Assert.Equal(1, (int)byArea[0]!["byKind"]!["main"]!);
        Assert.Contains("tests-read-run.sh --max-cost 1 --map ", (string)counted["next"]!, StringComparison.Ordinal);

        var (_, step) = TestRead.Run(repo.Repo, g, mapId, [1, 2], "1");
        Assert.Equal("read", step!.Action);
        Assert.Contains("area-1/input.md", step.Prompt, StringComparison.Ordinal);
        var input = File.ReadAllText(Path.Combine(Root, ".stangent/tests/read/area-1/input.md"));
        // The change whose result is used, the rethrow (its runs-only class never sent), the read-only main path through its handler.
        Assert.Contains("## R1 · a change the main path makes · `src/SeriesService.cs:6` · flow \"Add series\"", input, StringComparison.Ordinal);
        Assert.Contains("- The line: `var id = _repo.Insert(series);`", input, StringComparison.Ordinal);
        Assert.Contains("- Why code can't switch it off: its change's result is used", input, StringComparison.Ordinal);
        Assert.Contains("## R2 · an early exit · `src/SeriesService.cs:5`", input, StringComparison.Ordinal);
        Assert.DoesNotContain("OtherFixture", input, StringComparison.Ordinal);
        Assert.Contains("## R3 · the main path of a flow that changes nothing · `src/SeriesController.cs:2`", input, StringComparison.Ordinal);
        Assert.Contains("- It ends at lines 5, 6 of `src/SeriesController.cs`", input, StringComparison.Ordinal);
        // At most five: the class whose test file names the handler's method first, then by name; the base fixture's file counts.
        Assert.Contains("  - **R3.1** `App.Tests.DerivedFixture`, test files: `tests/BaseFixture.cs`\n  - **R3.2** `App.Tests.SeriesControllerFixture`", input, StringComparison.Ordinal);
        Assert.Contains("**R3.5** `App.Tests.C3Fixture`", input, StringComparison.Ordinal);
        Assert.DoesNotContain("C4Fixture", input, StringComparison.Ordinal);
        Assert.Contains("urn:stangent:schema:tests-read-output:v1", input, StringComparison.Ordinal);
        Assert.Contains("## R1 · an early exit · `src/Other.cs:3`", File.ReadAllText(Path.Combine(Root, ".stangent/tests/read/area-2/input.md")), StringComparison.Ordinal);
        var limits = TestRead.DriverLimits(repo.Repo);
        Assert.Equal(("Read,Grep,Glob", 30, 1.0), ((string)limits["tools"]!, (int)limits["maxTurns"]!, (double)limits["maxBudgetUsd"]!));
    }

    [Fact]
    public void The_readers_checks_are_kept_only_on_an_assert_line_in_a_test_method_of_that_class_and_stored_as_test_map_v2()
    {
        var g = Setup();
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=x@x", "commit", "-q", "-m", "setup");
        var mapId = TestPages.Load(Root).MapId;
        TestRead.Run(repo.Repo, g, mapId, [1, 2], "1");

        // A line that isn't an assert, a line in another class's test, a quote not on its line, a wrong method name, a pair
        // never answered: one retry for those; the good ones are kept at once.
        Answer(1, "{ \"pairs\": [ " + string.Join(", ",
            Checks("R1.1", "should_add_series", $"{ServiceTests}:6", "Mocker.GetMock<IRepo>().Verify(v => v.Insert(It.IsAny<Series>()), Times.Once());"),
            Checks("R2.1", "should_fail_validation", $"{ServiceTests}:11", "var x = Subject.AddSeries(null);"),
            Checks("R3.1", "base_reads", "tests/BaseFixture.cs:5", "Assert.NotNull(Subject.GetSeriesById(2));"),
            Checks("R3.2", "should_get", $"{ControllerTests}:5", "s.Title.Should().Be(\"x\");"),
            Checks("R3.3", "should_get", $"{ControllerTests}:6", "s.Title.Should().Be(\"x\");"),
            Checks("R3.4", "should_add_series", $"{ControllerTests}:6", "s.Title.Should().Be(\"x\");"),
            Doesnt("R3.4", "twice")) + " ] }");
        var (retryResult, retry) = TestRead.Check(repo.Repo, g, null);
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.StartsWith("R2.1: `var x = Subject.AddSeries(null);` isn't an assert", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.StartsWith("R3.2: line 5 of tests/SeriesControllerFixture.cs doesn't hold the quote; line 6 does", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.StartsWith("R3.3: `tests/SeriesControllerFixture.cs:6` isn't inside a test method of App.Tests.C1Fixture", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e == "R3.4: two answers; give one");
        Assert.Contains(retry.Errors!, e => e == "R3.5: no answer was given for it");
        Assert.Equal(2, (int)retryResult["readChecks"]!);   // R1.1, and R3.1 through the base fixture its class derives from
        var stored = TestChecks.Load(Root)!;
        var saved = Assert.Single(stored.Items, v => v.Verdict == CheckVerdict.ReadChecks && v.Line == 6);
        Assert.Equal(new ReadQuote("should_add_series", $"{ServiceTests}:6", "Mocker.GetMock<IRepo>().Verify(v => v.Insert(It.IsAny<Series>()), Times.Once());"), saved.Quote);
        Assert.Equal(2, (int)System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(TestChecks.PathFor(Root)))!["version"]!);
        Assert.Contains(stored.Items, v => v.Line == 5 && v.Class == OtherFixture && v.Verdict == CheckVerdict.RunsOnly);   // code's, untouched
        var feedback = File.ReadAllText(Path.Combine(Root, ".stangent/tests/read/area-1/feedback.md"));
        Assert.Contains("R2.1", feedback, StringComparison.Ordinal);

        // The retry: an assert through the repo's own helper is kept; a pair failing again stays partly tested and is counted.
        Answer(1, "{ \"pairs\": [ " + string.Join(", ",
            Checks("R2.1", "should_fail_validation", $"{ServiceTests}:12", "EnsureRejected(x);"),
            Doesnt("R3.2", "It only checks the title of a series it never looked up through this handler."),
            Checks("R3.3", "should_get", $"{ControllerTests}:6", "s.Title.Should().Be(\"x\");"),
            Doesnt("R3.4", "It asserts nothing about what the handler returns."),
            Doesnt("R3.5", "It asserts nothing about what the handler returns.")) + " ] }");
        var (_, next) = TestRead.Check(repo.Repo, g, null);
        Assert.Equal("read", next.Action);
        Assert.Contains("area-2/input.md", next.Prompt, StringComparison.Ordinal);

        Answer(2, "{ \"pairs\": [ " + Doesnt("R1.1", "It verifies another event, not the one this catch answers.") + " ] }");
        var (done, last) = TestRead.Check(repo.Repo, g, null);
        Assert.Equal("checked", last.Status);
        Assert.Equal((3, 4, 1), ((int)done["readChecks"]!, (int)done["readDoesnt"]!, (int)done["failed"]!));
        stored = TestChecks.Load(Root)!;
        Assert.Equal(CheckVerdict.ReadChecks, stored.Items.Single(v => v.Line == 5 && v.Class == ServiceFixture).Verdict);   // replaced cant-switch-off
        Assert.Equal("It verifies another event, not the one this catch answers.", stored.Items.Single(v => v.File == Other).Why);
        Assert.DoesNotContain(stored.Items, v => v.Class == "App.Tests.C1Fixture");   // failed twice: nothing stored

        // Reused until D499's fingerprint changes: only the failed pair and the cut ones go again; a changed test file sends its class's pairs again.
        var (again, _) = TestRead.Run(repo.Repo, g, mapId, [1, 2], null);
        Assert.Equal((3, 7), ((int)again["pairs"]!, (int)again["reused"]!));   // C1 failed; C4, C5 were cut
        File.AppendAllText(Path.Combine(Root, ServiceTests), "// changed\n");
        (again, _) = TestRead.Run(repo.Repo, g, mapId, [1, 2], null);
        Assert.Equal((5, 5), ((int)again["pairs"]!, (int)again["reused"]!));
    }

    [Fact]
    public void A_checks_without_what_its_assert_would_see_with_the_path_doing_nothing_goes_back_for_a_retry()
    {
        var g = Setup();
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=x@x", "commit", "-q", "-m", "setup");
        TestRead.Run(repo.Repo, g, TestPages.Load(Root).MapId, [1, 2], "1");

        // D532: the same good assert line, once with no `ifBroken` and once with two lines in it.
        Answer(1, "{ \"pairs\": [ " + string.Join(", ",
            Checks("R1.1", "should_add_series", $"{ServiceTests}:6", "Mocker.GetMock<IRepo>().Verify(v => v.Insert(It.IsAny<Series>()), Times.Once());", ifBroken: null),
            Checks("R3.1", "base_reads", "tests/BaseFixture.cs:5", "Assert.NotNull(Subject.GetSeriesById(2));", ifBroken: "It would get null.\\nSo it fails.")) + " ] }");
        var (result, retry) = TestRead.Check(repo.Repo, g, null);
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.StartsWith("R1.1: a `checks` needs `ifBroken`", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.StartsWith("R3.1: `ifBroken` is one plain sentence", StringComparison.Ordinal));
        Assert.Equal(0, (int)result["readChecks"]!);
    }

    [Fact]
    public void Flows_build_counts_a_read_check_like_a_check_and_the_pages_say_it_was_read_not_seen_failing()
    {
        var g = Setup();
        var checks = TestChecks.Load(Root)!;
        var cov = TestCoverage.Load(Root)!;
        var classes = new TestClasses(g, Root);
        string Fp(string file, string cls) => classes.ReadFingerprint(file, cls, cov, Hash);
        var quote = new ReadQuote("should_get", $"{ControllerTests}:6", "s.Title.Should().Be(\"x\");");
        checks.Items.Add(new CheckVerdict(Controller, 2, ControllerFixture, CheckVerdict.ReadChecks, null, false, Hash(Controller), Fp(Controller, ControllerFixture), quote));
        checks.Items.RemoveAll(v => v.Line == 5 && v.Class == ServiceFixture);
        checks.Items.Add(new CheckVerdict(Service, 5, ServiceFixture, CheckVerdict.ReadChecks, null, false, Hash(Service), Fp(Service, ServiceFixture),
            new ReadQuote("should_fail_validation", $"{ServiceTests}:12", "EnsureRejected(x);")));
        // A read verdict whose fingerprint no longer holds (made before the test changed) counts for nothing.
        checks.Items.Add(new CheckVerdict(Service, 5, OtherFixture, CheckVerdict.ReadChecks, null, false, Hash(Service), "old"));

        // TestedBy with hand-made flows: an exit, and a read-only main path whose verdict sits on its server handler (from the graph).
        var get = new Flow { Id = "endpoint-get-series", Name = "Get", Kind = "endpoint", Start = new StartInfo("GET", new At(Controller, 2, ""), Handler, []), Actor = new Actor("u", "t", null, false) };
        get.Steps.Add(new Step { N = 1, What = "reads Series through IService.Find", At = new At(Controller, 4, ""), Kind = "database" });
        get.Scenarios.Add(new Scenario("main path", [], null));
        var add = new Flow { Id = "click-add-series", Name = "Add", Kind = "click", Start = new StartInfo("click", new At(Service, 2, ""), "App|M:App.SeriesService.AddSeries(App.Series)", []), Actor = new Actor("u", "t", null, false) };
        add.Exits.Add(new Exit("throw", "throws ValidationException", new At(Service, 5, ""), [], null, "p"));
        add.Scenarios.Add(new Scenario("x", [], 1));
        TestedBy.Fill([get, add], Root, cov, checks, g);
        Assert.Equal([ControllerFixture], get.Scenarios[0].CheckedBy);
        Assert.Equal([new ReadCheck(ControllerFixture, $"{Controller}:2")], get.Scenarios[0].ReadBy);
        Assert.Equal([ServiceFixture], add.Scenarios[0].CheckedBy);
        Assert.Contains("1 check it (1 by reading the test, not seen failing)", FlowFiles.Runs(add.Scenarios[0]), StringComparison.Ordinal);
        var set = new FlowSet("c", new FlowSettings(), [get, add], []);
        Assert.Equal($"{Controller}:2", (string)FlowFiles.Json(get, set)["scenarios"]![0]!["testedBy"]!["read"]![0]!["at"]!);
        TestedBy.Fill([get, add], Root, cov, checks);   // no graph: no handler and no fingerprint, so nothing read counts
        Assert.Empty(get.Scenarios[0].CheckedBy);
        Assert.Empty(add.Scenarios[0].CheckedBy);

        // The pages, from flow files as `flows build` writes them.
        checks.Save(Root);
        var getFile = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "specs/areas/series/endpoint-get-series.json")))!.AsObject();
        var tb = getFile["scenarios"]![0]!["testedBy"]!.AsObject();
        tb["checks"] = new JsonArray(ControllerFixture);
        tb["read"] = new JsonArray(new JsonObject { ["class"] = ControllerFixture, ["at"] = $"{Controller}:2" });
        Write("specs/areas/series/endpoint-get-series.json", getFile.ToJsonString());
        TestPages.Write(Root);
        var page = File.ReadAllText(Path.Combine(Root, "specs/tests/series.md"));
        // D534: a check made only by reading the test is 🟡 "read, not proven", never ✅ (bar 6b missed twice, D531, D533).
        Assert.Contains("- 🟡 read, not proven · the usual way, start to finish", page, StringComparison.Ordinal);
        Assert.DoesNotContain("✅ tested ·", page, StringComparison.Ordinal);
        var dev = File.ReadAllText(Path.Combine(Root, "specs/tests/dev/series.md"));
        Assert.Contains("main path read as checked by `SeriesControllerFixture` · read, not proven: `SeriesControllerFixture.should_get` (`tests/SeriesControllerFixture.cs:6`) `s.Title.Should().Be(\"x\");`", dev, StringComparison.Ordinal);
        Assert.StartsWith("- 🟡 ", dev.Split('\n').Single(l => l.Contains("main path read as checked by", StringComparison.Ordinal)), StringComparison.Ordinal);
        var index = File.ReadAllText(Path.Combine(Root, "specs/tests/index.md"));
        Assert.Contains("· 🟡 read 1", index, StringComparison.Ordinal);

        // D528: the test changes after it was read (its assert deleted): the fingerprint no longer holds, so it is ✅ no more.
        File.WriteAllText(Path.Combine(Root, ControllerTests), File.ReadAllText(Path.Combine(Root, ControllerTests)).Replace("    s.Title.Should().Be(\"x\");\n", "", StringComparison.Ordinal));
        TestedBy.Fill([get], Root, cov, checks, g);
        Assert.Empty(get.Scenarios[0].CheckedBy);
    }

    [Fact]
    public void An_assert_is_a_call_that_asserts_not_a_comment_or_a_setup_and_a_helper_counts_only_from_the_tests_own_classes()
    {
        Assert.True(TestRead.IsAssert("    Assert.That(x, Is.EqualTo(1));"));
        Assert.True(TestRead.IsAssert("    result.Should().Be(3);"));
        Assert.True(TestRead.IsAssert("    Mocker.GetMock<IRepo>().Verify(v => v.Insert(It.IsAny<S>()), Times.Once());"));
        Assert.True(TestRead.IsAssert("    ExceptionVerification.ExpectedErrors(1);"));
        Assert.True(TestRead.IsAssert("    expect(component.title).toBe('x');"));
        Assert.True(TestRead.IsAssert("    Assert.Throws<ArgumentException>(() => Subject.Run());"));
        Assert.False(TestRead.IsAssert("        // Assert"));
        Assert.False(TestRead.IsAssert("    Mocker.GetMock<IRepo>().Setup(v => v.Insert(It.IsAny<S>())).Verifiable();"));
        Assert.False(TestRead.IsAssert("    var n = expectedFiles.Count;"));
        Assert.False(TestRead.IsAssert("    var s = \"Assert.That(x)\";"));
        Assert.False(TestRead.IsAssert("    Subject.Run(); // Assert.That(x) later"));

        var g = Setup();
        var facts = new TestRead.Facts(g, Root);
        Assert.True(facts.AssertsThrough(ServiceFixture, null, "EnsureRejected"));        // its own helper
        Assert.False(facts.AssertsThrough(ControllerFixture, null, "EnsureRejected"));    // another class's helper, called bare
        Assert.True(facts.AssertsThrough(ControllerFixture, "SeriesServiceFixture", "EnsureRejected"));
        Assert.False(facts.AssertsThrough("App.Tests.DerivedFixture", null, "base_reads"));   // a test case isn't a helper
    }

    [Fact]
    public void Tests_check_keeps_a_readers_verdict_where_code_still_cant_switch_the_place_off_and_code_wins_where_it_can()
    {
        var read = new CheckVerdict("a.cs", 5, "T", CheckVerdict.ReadChecks, null, false, "h", "f", new ReadQuote("t", "t.cs:3", "Assert.True(x);"));
        var handler = new CheckVerdict("c.cs", 2, "T", CheckVerdict.ReadDoesnt, "only passes through", false, "h", "f");
        var previous = new TestChecks();
        previous.Items.AddRange([read, read with { File = "b.cs" }, read with { File = "d.cs" }, handler]);
        var fresh = new[]
        {
            new CheckVerdict("a.cs", 5, "T", CheckVerdict.CantSwitchOff, "a catch", false, "h", "g"),
            new CheckVerdict("b.cs", 5, "T", CheckVerdict.Checks, null, false, "h", "g"),
            new CheckVerdict("d.cs", 5, "T", CheckVerdict.FailsToday, "a test fails", false, "h", "g"),
        };
        var (result, _) = SwitchOff.Merge(previous, fresh, new HashSet<(string, int)> { ("a.cs", 5), ("b.cs", 5), ("d.cs", 5) }, scoped: false);
        Assert.Equal(CheckVerdict.ReadChecks, result.Items.Single(v => v.File == "d.cs").Verdict);   // a class failing today decides nothing
        Assert.Equal(CheckVerdict.ReadChecks, result.Items.Single(v => v.File == "a.cs").Verdict);   // still can't switch: the reader's stays
        Assert.Equal(CheckVerdict.Checks, result.Items.Single(v => v.File == "b.cs").Verdict);        // code can now: code wins
        Assert.Equal(handler, result.Items.Single(v => v.File == "c.cs"));                           // a place code never looks at
    }

    [Fact]
    public void Tests_check_takes_an_earlier_checks_or_runs_only_as_it_is_but_judges_cant_switch_off_again()
    {
        // D529: Sonarr's bare rethrows were `cant-switch-off` before 6a could wrap them; reused, 6a never reached them.
        Assert.True(SwitchOff.Reusable(new CheckVerdict("a.cs", 1, "T", CheckVerdict.Checks, null, false, "h", "f"), "f"));
        Assert.True(SwitchOff.Reusable(new CheckVerdict("a.cs", 1, "T", CheckVerdict.RunsOnly, null, false, "h", "f"), "f"));
        Assert.False(SwitchOff.Reusable(new CheckVerdict("a.cs", 1, "T", CheckVerdict.Checks, null, false, "h", "f"), "g"));
        Assert.False(SwitchOff.Reusable(new CheckVerdict("a.cs", 1, "T", CheckVerdict.CantSwitchOff, "a bare rethrow", false, "h", "f"), "f"));
        Assert.False(SwitchOff.Reusable(new CheckVerdict("a.cs", 1, "T", CheckVerdict.ReadChecks, null, false, "h", "f"), "f"));
    }
}
