using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Spec.Tests;
using Stangent.Tickets.Fix;
using Stangent.Tickets.Proof;

namespace Stangent.Core.Tests;

/// <summary>Phase 5 layer 7 (D525, D535): the paths code picks for gap tests and their order, the paths it lists with no test,
/// code's checks on the writer's tests, and a whole area run (fake writer and fake test runner, no AI, a real git worktree).</summary>
public sealed class TestFillTests : IDisposable
{
    readonly TempRepo repo = new();
    string Root => repo.Root;

    public void Dispose()
    {
        Git(Root, "worktree", "prune");
        repo.Dispose();
    }

    void Write(string rel, string text, string? root = null)
    {
        var path = Path.Combine(root ?? Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    static string Git(string cwd, params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        return o;
    }

    const string Want = "src/WantController.cs", Remove = "src/RemoveService.cs";

    static JsonObject Tested(int count, params string[] classes) => new()
    {
        ["measured"] = true, ["grain"] = "test-class", ["count"] = count,
        ["classes"] = new JsonArray([.. classes.Select(c => (JsonNode)c)]), ["checks"] = new JsonArray(),
    };

    static JsonObject Exit(string kind, string what, string at, string code, string? condKind = null, string? condCode = null, string? condAt = null) => new()
    {
        ["kind"] = kind, ["what"] = what, ["at"] = at, ["code"] = code,
        ["conditions"] = condKind is null ? new JsonArray() : new JsonArray(new JsonObject { ["kind"] = condKind, ["code"] = condCode, ["at"] = condAt }),
    };

    static JsonObject Scenario(int? exit, JsonObject tested)
    {
        var o = new JsonObject { ["name"] = exit is null ? "main path" : $"exit {exit}", ["conditions"] = new JsonArray(), ["testedBy"] = tested };
        if (exit is not null) o["exit"] = exit;
        return o;
    }

    void Flow(string slug, string id, string name, JsonArray steps, JsonArray exits, JsonArray scenarios) =>
        Write($"specs/areas/{slug}/{id}.json", new JsonObject
        {
            ["contract"] = "flows", ["version"] = 7, ["id"] = id, ["name"] = name, ["kind"] = "click",
            ["start"] = new JsonObject { ["point"] = "App|M:App.X", ["at"] = $"{Want}:2" },
            ["actor"] = new JsonObject { ["who"] = "signed-in user" }, ["steps"] = steps, ["exits"] = exits, ["scenarios"] = scenarios,
        }.ToJsonString());

    /// <summary>Kavita's Want To Read in small: an access check (🔒, ❌), a save (❌), two "throws" ways of one line (one 🟡
    /// runs-only, one ❌), a delete whose result is used (can't be skipped); and an area reaching the same access check, with an
    /// exit past an `else` (can't be switched off).</summary>
    void Setup()
    {
        Write("specs/areas.yaml", "areas:\n- name: 'Want To Read'\n- name: 'Other'\n");
        Write(Want, string.Join("\n",
            "public class WantController {",
            "  public IActionResult Add(int userId, int seriesId)",
            "  {",
            "    if (!_access.HasAccessToSeries(userId, seriesId)) return NotFound();",
            "    _repo.Add(seriesId);",
            "    return Ok();",
            "  }",
            "}", ""));
        Write(Remove, string.Join("\n",
            "public class RemoveService {",
            "  public void Remove(int id)",
            "  {",
            "    if (id < 0) throw new ArgumentException(\"bad id\");",
            "    if (id == 0) throw new ArgumentException(\"zero\");",
            "    var x = _repo.Delete(id);",
            "    if (x) { Log(); } else { return; }",
            "  }",
            "}", ""));
        Flow("want-to-read", "click-add", "Add to Want To Read",
            new JsonArray(new JsonObject { ["kind"] = "database", ["what"] = "saves WantToRead through IRepo.Add", ["at"] = $"{Want}:5", ["code"] = "_repo.Add(seriesId);" }),
            new JsonArray(Exit("NotFound", "answers 404", $"{Want}:4", "return NotFound();", "if", "!_access.HasAccessToSeries(userId, seriesId)", $"{Want}:4")),
            new JsonArray(Scenario(null, Tested(0)), Scenario(1, Tested(0))));
        Flow("want-to-read", "click-remove", "Remove from Want To Read",
            new JsonArray(new JsonObject { ["kind"] = "database", ["what"] = "saves WantToRead through IRepo.Delete", ["at"] = $"{Remove}:6", ["code"] = "var x = _repo.Delete(id);" }),
            new JsonArray(Exit("throw", "throws ArgumentException", $"{Remove}:4", "throw new ArgumentException(\"bad id\");", "if", "id < 0", $"{Remove}:4"),
                Exit("throw", "throws ArgumentException", $"{Remove}:5", "throw new ArgumentException(\"zero\");", "if", "id == 0", $"{Remove}:5")),
            new JsonArray(Scenario(null, Tested(0)), Scenario(1, Tested(1, "App.Tests.RemoveFixture")), Scenario(2, Tested(0))));
        Flow("other", "click-other", "Other",
            new JsonArray(),
            new JsonArray(Exit("NotFound", "answers 404", $"{Want}:4", "return NotFound();", "if", "!_access.HasAccessToSeries(userId, seriesId)", $"{Want}:4"),
                Exit("return", "returns", $"{Remove}:7", "return;", "else", "", $"{Remove}:7")),
            new JsonArray(Scenario(1, Tested(0)), Scenario(2, Tested(0))));
        Write("specs/flows/index.json", new JsonObject
        {
            ["flows"] = new JsonArray(
                new JsonObject { ["id"] = "click-add", ["file"] = "specs/areas/want-to-read/click-add.json" },
                new JsonObject { ["id"] = "click-remove", ["file"] = "specs/areas/want-to-read/click-remove.json" },
                new JsonObject { ["id"] = "click-other", ["file"] = "specs/areas/other/click-other.json" }),
        }.ToJsonString());
        var checks = new TestChecks();
        checks.Items.Add(new CheckVerdict(Remove, 4, "App.Tests.RemoveFixture", CheckVerdict.RunsOnly, null, false, "h", "h:f"));
        checks.Save(Root);
    }

    [Fact]
    public void Paths_code_can_switch_off_are_picked_most_important_first_and_the_rest_listed_with_no_test()
    {
        Setup();
        var map = TestPages.Load(Root);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        var (picked, none, left) = TestFill.Pick(Root, map, map.Areas[0], TestChecks.Load(Root), taken, 8);
        // 🔒 first, then the main path's save, then own exits: ❌ before 🟡.
        Assert.Equal(["P1 🔒 src/WantController.cs:4", "P2 main src/WantController.cs:5", "P3 own src/RemoveService.cs:5", "P4 own src/RemoveService.cs:4"],
            picked.Select(g => $"{g.Id} {g.Group} {g.Place}"));
        Assert.Equal("throw", picked[3].SwitchKind);
        Assert.Equal(SwitchOff.Change, picked[1].SwitchKind);
        Assert.Equal(0, left);
        // The delete's result is used: the remove flow's main path gets no test, with why.
        var main = Assert.Single(none);
        Assert.Equal("Remove from Want To Read", main.FlowName);
        Assert.StartsWith(TestFill.NoTestWords, main.Why);
        Assert.Contains("a declaration", main.Why);

        // The next area: the access check is taken (written once for the app); the `else` exit can't be switched off.
        var (other, otherNone, _) = TestFill.Pick(Root, map, map.Areas[1], TestChecks.Load(Root), taken, 8);
        Assert.Empty(other);
        Assert.Contains("past another branch", Assert.Single(otherNone).Why);

        // --max 2: the rest wait for a later run.
        var (two, _, more) = TestFill.Pick(Root, map, map.Areas[0], TestChecks.Load(Root), [], 2);
        Assert.Equal(2, two.Count);
        Assert.Equal(2, more);
    }

    [Fact]
    public void A_rule_the_pm_ranked_goes_first_one_not_needed_gets_no_test_and_a_marked_one_is_enough_to_be_here()
    {
        Setup();
        // D773: the main path critical, the 🔒 check not needed.
        Write("specs/tests/answers.yaml", "areas:\nflows:\nrules:\n  'flow:click-add rule the usual way': critical\n  'flow:click-add rule answers 404': not-needed\n");
        var map = TestPages.Load(Root);
        var (picked, none, _) = TestFill.Pick(Root, map, map.Areas[0], TestChecks.Load(Root), [], 8);
        Assert.Equal(["P1 main src/WantController.cs:5", "P2 own src/RemoveService.cs:5", "P3 own src/RemoveService.cs:4"], picked.Select(g => $"{g.Id} {g.Group} {g.Place}"));
        Assert.Contains("you said this rule needs none", none.Single(n => n.Place == $"{Want}:4").Why);

        // Nothing ranks the behaviour, so only the marked rule is written; without the mark there would be nothing to do.
        var (listed, _) = TestFill.Run(repo.Repo, new CodeGraph { Commit = "c0ffee1" }, map.MapId, [], null, null, false);
        var unit = Assert.Single(listed["byArea"]!.AsArray())!;
        Assert.Equal("critical", (string)unit["call"]!);
        Assert.Equal($"P1 main ❌ {Want}:5 ", ((string)Assert.Single(unit["paths"]!.AsArray())!)[..$"P1 main ❌ {Want}:5 ".Length]);
        Write("specs/tests/answers.yaml", "areas:\nflows:\n");
        Assert.Equal("no_areas", Assert.Throws<StangentException>(() => TestFill.Run(repo.Repo, new CodeGraph { Commit = "c0ffee1" }, map.MapId, [], null, null, false)).Code);
    }

    [Fact]
    public void A_place_whose_switch_was_seen_not_to_compile_gets_no_test()
    {
        Setup();
        var checks = TestChecks.Load(Root)!;
        checks.Items.Add(new CheckVerdict(Want, 4, "App.Tests.X", CheckVerdict.DoesntCompile, "x", false, "h", "h:f"));
        checks.Save(Root);
        var map = TestPages.Load(Root);
        var (picked, none, _) = TestFill.Pick(Root, map, map.Areas[0], TestChecks.Load(Root), [], 8);
        Assert.DoesNotContain(picked, g => g.Place == $"{Want}:4");
        Assert.Contains(none, n => n.Place == $"{Want}:4" && n.Why.Contains("doesn't compile", StringComparison.Ordinal));
    }

    [Fact]
    public void Static_checks_refuse_a_file_no_target_runs_a_missing_class_a_mock_in_an_integration_file_and_two_tests_for_a_path()
    {
        Write("tests/A.cs", "public class AFixture { }");
        Write("int/B.cs", "public class BFixture { var m = new Mock<IRepo>(); }");
        var unit = new TestTarget("dotnet:tests/T.csproj", TestTarget.Unit, "dotnet", "tests", "tests/T.csproj", ["*.cs"], []);
        var integ = new TestTarget("dotnet:int/I.csproj", TestTarget.Unit, "dotnet", "int", "int/I.csproj", ["*.cs"], []);
        (string, TestTarget)[] targets = [("unit", unit), ("integration", integ)];
        var good = new TestFill.Written("P1", unit.Id, "tests/A.cs", "Ns.AFixture.Works", "Ns.AFixture", "w");
        var outside = new TestFill.Written("P2", unit.Id, "src/A.cs", "Ns.AFixture.X", "Ns.AFixture", "w");
        var noClass = new TestFill.Written("P3", unit.Id, "tests/A.cs", "Ns.Other.X", "Ns.Other", "w");
        var mocks = new TestFill.Written("P4", integ.Id, "int/B.cs", "Ns.BFixture.X", "Ns.BFixture", "w");
        var unknown = new TestFill.Written("P9", unit.Id, "tests/A.cs", "Ns.AFixture.Y", "Ns.AFixture", "w");
        var (per, other) = TestFill.Static(Root, ["P1", "P2", "P3", "P4"], targets, [good, outside, noClass, mocks, unknown]);
        Assert.Null(per[good]);
        Assert.Contains("isn't a file", per[outside]);
        Assert.Contains("declares no class `Other`", per[noClass]);
        Assert.Contains("mocks or fakes", per[mocks]);
        Assert.Contains("no open path P9", per[unknown]);
        Assert.Empty(other);
        var twice = new TestFill.Written("P1", unit.Id, "tests/A.cs", "Ns.AFixture.Again", "Ns.AFixture", "w");
        var (per2, other2) = TestFill.Static(Root, ["P1"], targets, [good, twice]);
        Assert.Contains("one test per path", per2[good]);
        Assert.Contains("P1: 2 tests", Assert.Single(other2));
    }

    static JsonObject R(string result, string message = "") => new() { ["result"] = result, ["message"] = message };

    [Fact]
    public void A_kept_test_passes_three_runs_today_and_fails_switched_off()
    {
        Assert.Null(TestFill.PassesToday([R("passed"), R("passed"), R("passed")]));
        Assert.Contains("run 2 was failed-on-assertion", TestFill.PassesToday([R("passed"), R("failed-on-assertion", "x"), R("passed")]));
        Assert.Contains("ran 1 time", TestFill.PassesToday([R("passed")]));
        Assert.Contains("doesn't compile", TestFill.PassesToday([R("compile-error", "CS1002"), R("compile-error"), R("compile-error")]));
        Assert.Null(TestFill.FailsSwitchedOff([R("failed-on-assertion")]));
        Assert.Null(TestFill.FailsSwitchedOff([R("failed-other")]));   // an error counts, as layer 2 counts a class failing
        Assert.Contains("still passes", TestFill.FailsSwitchedOff([R("passed")]));
        Assert.Contains("doesn't compile", TestFill.FailsSwitchedOff([R("compile-error")]));
        Assert.Contains("didn't run", TestFill.FailsSwitchedOff([]));
        Assert.Equal("Ns.C", TestFill.ClassOf("Ns.C.M(1, \"a.b\")"));
        Assert.Null(TestFill.ClassOf("M"));
        Assert.Equal(0.99, TestFill.Left(4, 3.0051));   // rounded down, never past the cap
    }

    /// <summary>A fake runner: every test passes today; switched off (a source file starts with the switch's pragma), the tests
    /// named in <see cref="FailOff"/> fail.</summary>
    sealed class FakeRunner : IFillRunner
    {
        public readonly HashSet<string> FailOff = new(StringComparer.Ordinal);
        public readonly List<string> Calls = [];

        public Task<List<List<JsonObject>>> RunAsync(StangentRepo r, string runsDir, TestTarget target, IReadOnlyList<(string File, string Name)> tests, int times, CancellationToken ct)
        {
            var off = Directory.EnumerateFiles(Path.Combine(r.Root, "src"), "*.cs").Any(f => File.ReadAllText(f).StartsWith("#pragma warning disable", StringComparison.Ordinal));
            Calls.Add($"{(off ? "off" : "today")} {string.Join(",", tests.Select(t => t.Name))} x{times}");
            return Task.FromResult(tests.Select(t => Enumerable.Range(0, times)
                .Select(_ => R(off && FailOff.Contains(t.Name) ? "failed-on-assertion" : "passed", "boom")).ToList()).ToList());
        }
    }

    [Fact]
    public async Task An_area_runs_on_its_own_branch_one_retry_then_failing_tests_are_dropped_with_their_file_and_kept_ones_committed()
    {
        Setup();
        Write("src/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n");
        Write("tests/App.Tests.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><PackageReference Include=\"Microsoft.NET.Test.Sdk\" /><ProjectReference Include=\"..\\src\\App.csproj\" /></ItemGroup></Project>\n");
        Write("tests/Existing.cs", "namespace App.Tests;\npublic class Existing\n{\n    public void Old() { }\n}\n");
        Git(Root, "init", "-q");
        Git(Root, "add", "-A");
        Git(Root, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "base");
        var graph = new CodeGraph { Commit = "c0ffee1" };
        var app = new ProjectFragment { ProjectId = "project:src/App.csproj", Fingerprint = "x" };
        app.Nodes.Add(new Node("App|M:App.WantController.Add", NodeKind.Method, "App.WantController.Add", "project:src/App.csproj", Want, 2, 7));
        app.Nodes.Add(new Node("App|M:App.RemoveService.Remove", NodeKind.Method, "App.RemoveService.Remove", "project:src/App.csproj", Remove, 2, 8));
        graph.Fragments[app.ProjectId] = app;

        // A dirty checkout is refused: each branch starts from a known commit.
        File.AppendAllText(Path.Combine(Root, Want), "// edit\n");
        Assert.Equal("dirty_base", Assert.Throws<StangentException>(() => TestFill.Run(repo.Repo, graph, TestPages.Load(Root).MapId, [1], null, "4", false)).Code);
        Git(Root, "checkout", "--", Want);

        // Without a cost choice nothing is made: the paths are listed.
        var (listed, none) = TestFill.Run(repo.Repo, graph, TestPages.Load(Root).MapId, [1], null, null, false);
        Assert.Null(none);
        Assert.Equal(4, (int)listed["paths"]!);
        Assert.False(Directory.Exists(TestFill.Worktree(Root, "want-to-read")));

        var (result, step) = TestFill.Run(repo.Repo, graph, TestPages.Load(Root).MapId, [1], null, "4", false);
        Assert.Equal("write", step!.Action);
        Assert.Equal("stangent-test-writer", step.Agent);
        var wt = TestFill.Worktree(Root, "want-to-read");
        Assert.True(Directory.Exists(wt));
        Assert.Contains("stangent/tests-want-to-read", Git(Root, "branch", "--list", "stangent/tests-*"));
        var input = File.ReadAllText(Path.Combine(TestFill.AreaDir(Root, "want-to-read"), "input.md"));
        Assert.Contains("### P1 · 🔒 an early exit · `src/WantController.cs:4`", input);
        Assert.Contains("dotnet:tests/App.Tests.csproj", input);
        var limits = TestFill.DriverLimits(repo.Repo);
        Assert.Equal(Path.GetFullPath(wt), (string)limits["cwd"]!);
        Assert.Equal(TestFill.MaxTurns, (int)limits["maxTurns"]!);
        Assert.Equal(4.0, (double)limits["maxBudgetUsd"]!);
        Assert.Single((JsonArray)result["byArea"]!);

        // The writer's first try: P1 good; P2 passes switched off; P3 given up; P4 changes an existing test file (D447).
        Write("tests/AddRefusedTests.cs", "namespace App.Tests;\npublic class AddRefusedTests { public void Refuses() { } }\n", wt);
        Write("tests/AddSavesTests.cs", "namespace App.Tests;\npublic class AddSavesTests { public void Saves() { } }\n", wt);
        Write("tests/Existing.cs", "namespace App.Tests;\npublic class Existing\n{\n    public void Old() { var changed = 1; }\n    public void Zero() { }\n}\n", wt);
        var target = "dotnet:tests/App.Tests.csproj";
        JsonObject T(string path, string file, string name) => new() { ["path"] = path, ["target"] = target, ["testFile"] = file, ["testName"] = name, ["why"] = "asserts it" };
        var outFile = Path.Combine(Root, step.Output!);
        File.WriteAllText(outFile, new JsonObject
        {
            ["tests"] = new JsonArray(T("P1", "tests/AddRefusedTests.cs", "App.Tests.AddRefusedTests.Refuses"), T("P2", "tests/AddSavesTests.cs", "App.Tests.AddSavesTests.Saves"),
                T("P4", "tests/Existing.cs", "App.Tests.Existing.Zero")),
            ["gaveUp"] = new JsonArray(new JsonObject { ["path"] = "P3", ["why"] = "needs a server" }),
        }.ToJsonString());
        var runner = new FakeRunner();
        runner.FailOff.UnionWith(["App.Tests.AddRefusedTests.Refuses", "App.Tests.ZeroTests.Zero"]);
        var (first, retry) = await TestFill.CheckAsync(repo.Repo, null, runner, TestContext.Current.CancellationToken);
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.StartsWith("P2:", StringComparison.Ordinal) && e.Contains("still passes", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.StartsWith("P4:", StringComparison.Ordinal) && e.Contains("D447", StringComparison.Ordinal));
        Assert.Contains("today App.Tests.AddRefusedTests.Refuses,App.Tests.AddSavesTests.Saves x3", runner.Calls);
        Assert.Contains("off App.Tests.AddRefusedTests.Refuses x1", runner.Calls);
        Assert.DoesNotContain("#pragma", File.ReadAllText(Path.Combine(wt, Want)));   // the switch is put back
        Assert.Equal("retry", (string)first["run"]!);

        // The retry: P4 in a file of its own (the existing one put back); P2 given up, its first try's file left behind.
        Git(wt, "checkout", "--", "tests/Existing.cs");
        Write("tests/ZeroTests.cs", "namespace App.Tests;\npublic class ZeroTests { public void Zero() { } }\n", wt);
        File.WriteAllText(outFile, new JsonObject
        {
            ["tests"] = new JsonArray(T("P4", "tests/ZeroTests.cs", "App.Tests.ZeroTests.Zero")),
            ["gaveUp"] = new JsonArray(new JsonObject { ["path"] = "P2", ["why"] = "can't see the save" }),
        }.ToJsonString());
        var (done, end) = await TestFill.CheckAsync(repo.Repo, null, runner, TestContext.Current.CancellationToken);
        Assert.Equal("checked", end.Status);
        Assert.Equal(2, (int)done["kept"]!);
        Assert.Equal(0, (int)done["dropped"]!);
        Assert.Equal(2, (int)done["gaveUp"]!);
        Assert.False(File.Exists(Path.Combine(wt, "tests/AddSavesTests.cs")));   // a path given up on the retry takes its first try's file with it
        var log = Git(wt, "log", "-1", "--format=%s%n%b");
        Assert.StartsWith("test: fill Want To Read (2 paths)", log);
        var committed = Git(wt, "show", "--name-only", "--format=", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["specs/tests/checked.json", "tests/AddRefusedTests.cs", "tests/ZeroTests.cs"], committed.Order(StringComparer.Ordinal));
        var verdicts = TestChecks.Load(wt)!.Items.Where(v => v.Verdict == CheckVerdict.Checks).Select(v => $"{v.File}:{v.Line} {v.Class}").Order(StringComparer.Ordinal);
        Assert.Equal(["src/RemoveService.cs:4 App.Tests.ZeroTests", "src/WantController.cs:4 App.Tests.AddRefusedTests"], verdicts);
        Assert.Equal("", Git(Root, "status", "--porcelain", "--untracked-files=no"));   // the checkout itself is untouched
        var report = File.ReadAllText(Path.Combine(TestFill.AreaDir(Root, "want-to-read"), "report.md"));
        Assert.Contains("Passes today, fails when line 4's check is switched off", report);
        Assert.Contains("needs a server", report);

        // A second run refuses while the branch is there, unless --replace.
        Assert.Equal("fill_exists", Assert.Throws<StangentException>(() => TestFill.Run(repo.Repo, graph, TestPages.Load(Root).MapId, [1], null, "4", false)).Code);
    }

    /// <summary>D759: two FSD sections whose behaviours sit in one part of the app: each has a run of its own.</summary>
    [Fact]
    public void Two_sections_of_one_part_each_get_their_own_run_and_one_there_already_is_left_alone()
    {
        Setup();
        Write("src/App.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n");
        Write("tests/App.Tests.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><PackageReference Include=\"Microsoft.NET.Test.Sdk\" /><ProjectReference Include=\"..\\src\\App.csproj\" /></ItemGroup></Project>\n");
        static JsonObject Says(string id, string number, string title, string quote, string flow) => new()
        {
            ["sectionId"] = id, ["section"] = number, ["title"] = title, ["level"] = 1, ["text"] = quote,
            ["entries"] = new JsonArray(new JsonObject
            {
                ["key"] = new JsonObject { ["quote"] = quote, ["section"] = id }, ["link"] = new JsonObject { ["kind"] = "flow", ["id"] = flow },
                ["ruling"] = null, ["notes"] = new JsonArray(), ["evidence"] = new JsonArray(),
            }),
        };
        Write("specs/fsd/shop/truth-map.json", new JsonObject
        {
            ["doc"] = "shop", ["undocumented"] = new JsonArray(),
            ["sections"] = new JsonArray(Says("S-0001", "1", "Adding", "Users add a series.", "click-add"), Says("S-0002", "2", "Removing", "Users remove a series.", "click-remove")),
        }.ToJsonString());
        Git(Root, "init", "-q");
        void Save() { Git(Root, "add", "-A"); Git(Root, "-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "x"); }
        var graph = new CodeGraph { Commit = "c0ffee1" };
        (JsonObject Result, Stangent.Spec.Pages.RunStep? Step) Fill(string? cost = "4", bool replace = false, int[]? areas = null, params string[] sections) =>
            TestFill.Run(repo.Repo, graph, TestPages.Load(Root).MapId, areas ?? [], null, cost, replace, sections);
        string Refused(Action run) => Assert.Throws<StangentException>(run).Code;
        string[] Branches() => [.. Git(Root, "branch", "--list", "stangent/tests-*", "--format=%(refname:short)").Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)];
        string Tip(string branch) => Git(Root, "rev-parse", branch).Trim();
        const string Adding = "stangent/tests-shop-s-0001", Removing = "stangent/tests-shop-s-0002", Whole = "stangent/tests-want-to-read";

        // Monday: Adding is ranked, and only its behaviour is in the run.
        TestPages.Answer(Root, "S-0001", "critical", TestPages.Load(Root).MapId);
        Save();
        var (monday, _) = Fill();
        Assert.Equal([Adding], Branches());
        Assert.Equal(("shop S-0001", "1 Adding"), ((string?)monday["byArea"]![0]!["section"], (string?)monday["byArea"]![0]!["name"]));
        var input = File.ReadAllText(Path.Combine(TestFill.AreaDir(Root, "shop-s-0001"), "input.md"));
        Assert.Contains("# FSD section 1 Adding", input, StringComparison.Ordinal);
        Assert.DoesNotContain("Remove from Want To Read", input, StringComparison.Ordinal);

        // The same command again has nothing new: refused, and the run stays.
        Assert.Equal("fill_exists", Refused(() => Fill()));

        // Tuesday: Removing is ranked too. It gets its own run, and Monday's is left alone and said.
        TestPages.Answer(Root, "S-0002", "important", TestPages.Load(Root).MapId);
        Save();
        var before = Tip(Adding);
        var (free, none) = Fill(cost: null);
        Assert.Null(none);
        Assert.Contains("Left alone, with a run of its own to read and merge first: 1 Adding (stangent/tests-shop-s-0001).", (string?)free["summary"], StringComparison.Ordinal);
        var (tuesday, _) = Fill();
        Assert.Equal([Adding, Removing], Branches());
        Assert.Equal((before, Adding), (Tip(Adding), (string?)Assert.Single(tuesday["held"]!.AsArray())!["branch"]));

        // --replace never takes away two runs at once; named, it takes away that one alone.
        Assert.Equal("replace_which", Refused(() => Fill(replace: true)));
        Assert.Equal("fill_exists", Refused(() => Fill(sections: "S-0001")));
        var tuesdays = Tip(Removing);
        Fill(replace: true, sections: "S-0001");
        Assert.Equal((tuesdays, false), (Tip(Removing), Tip(Adding) == before));   // Adding starts again from today's commit
        Assert.Equal([Adding, Removing], Branches());

        // The whole part named by the person is one run, its own.
        Fill(areas: [1]);
        Assert.Equal([Adding, Removing, Whole], Branches());
    }
}
