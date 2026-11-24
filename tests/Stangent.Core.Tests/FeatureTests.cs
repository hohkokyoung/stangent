using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Tickets;
using Stangent.Tickets.Feature;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Secrets;

namespace Stangent.Core.Tests;

/// <summary>
/// D426's free parts with fakes: the test writer's code checks (quotes, levels, mocks, failing today on the named
/// assertion), approval freezing the tests, the slicer, the FSD draft's placement and the pending standing. The test
/// writer's output is canned and a fake runner stands in for dotnet: no LLM, nothing paid.
/// </summary>
public class FeatureTests
{
    const string Key = "SHOP-2";
    const string Description = """
        As a shop owner I want big orders held for approval.

        Acceptance criteria:
        - Orders over 100 wait for approval until someone approves them.
        - A waiting order says so on its receipt.
        """;
    const string UnitFile = "Tests/HoldTests.cs";
    const string UnitName = "Shop.Tests.HoldTests.Orders_over_100_wait";
    const string ItFile = "IntegrationTests/HoldApiTests.cs";
    const string ItName = "Shop.Integration.Tests.HoldApiTests.A_waiting_order_says_so";

    sealed class Rig : IDisposable
    {
        public SpecApp App { get; }
        public BugProofTests.FakeRunner Runner { get; } = new();
        public string Root => App.Root;

        public Rig(string extra = "")
        {
            App = new SpecApp($"version: 1\ntickets:\n  site: acme.atlassian.net\n  replay: replay\n  aiPoints: false\n{extra}");
            App.Write("Core/Shop.Core.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            App.Write("Tests/Shop.Tests.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /><PackageReference Include="xunit" /><ProjectReference Include="..\Core\Shop.Core.csproj" /></ItemGroup>
                </Project>
                """);
            App.Write("IntegrationTests/Shop.Integration.Tests.csproj", """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup><PackageReference Include="Microsoft.NET.Test.Sdk" /><PackageReference Include="xunit" /></ItemGroup>
                </Project>
                """);
            TicketFixtures.Make(Path.Combine(Root, "replay"), Key, "Story", "Hold big orders", Description + "\nCall `OrderService.Place` with 150.\n");
            var tracker = Trackers.Open(App.Repo, new MemorySecretStore(), TextWriter.Null, null);
            TicketPull.RunAsync(App.Repo, tracker, Key).GetAwaiter().GetResult();
            var ctx = TicketContext.Load(App.Repo);
            TicketPoints.Update(App.Repo, ctx, Key, [], [], "Pat Developer");
            TicketBundle.Build(App.Repo, ctx, Key);
        }

        public RunStep Prepare(string? hint = null) => AcceptanceTests.Prepare(App.Repo, TicketContext.Load(App.Repo), Key, hint);

        public async Task<RunStep> Check(JsonObject output)
        {
            File.WriteAllText(Path.Combine(Root, ".stangent", "tickets", Key, "tests", "output.json"), output.ToJsonString());
            var claude = JsonNode.Parse("""{"type":"result","subtype":"success","num_turns":4,"rounds":4,"total_cost_usd":0.3}""");
            return await AcceptanceTests.CheckAsync(App.Repo, Key, claude, Runner, TestContext.Current.CancellationToken);
        }

        public JsonObject? Record => AcceptanceTests.Load(new TicketPaths(Root, Key));

        public void Dispose() => App.Dispose();
    }

    static JsonObject Test(string criterion, string level, string target, string file, string name, int line, string text, string shows = "Expected: True") => new()
    {
        ["criterion"] = criterion, ["level"] = level, ["target"] = target, ["testFile"] = file, ["testName"] = name,
        ["assertion"] = new JsonObject { ["line"] = line, ["text"] = text }, ["shows"] = shows, ["why"] = "the lowest level that shows it",
    };

    static JsonObject Output(params JsonObject[] tests) => new() { ["outcome"] = "tests-written", ["tests"] = new JsonArray([.. tests]) };

    const string UnitCode = """
        using Xunit;
        namespace Shop.Tests;
        public class HoldTests
        {
            [Fact]
            public void Orders_over_100_wait()
            {
                Assert.True(new OrderService().Place(150).NeedsApproval);
            }
        }
        """;

    const string ItCode = """
        using Xunit;
        namespace Shop.Integration.Tests;
        public class HoldApiTests
        {
            [Fact]
            public async Task A_waiting_order_says_so()
            {
                var receipt = await new HttpClient().GetStringAsync("http://localhost/api/orders/1/receipt");
                Assert.Contains("waiting for approval", receipt);
            }
        }
        """;

    static JsonObject UnitTest() => Test("Orders over 100 wait for approval until someone approves them.", "unit", "dotnet:Tests/Shop.Tests.csproj", UnitFile, UnitName, 8,
        "Assert.True(new OrderService().Place(150).NeedsApproval);");

    static JsonObject ItTest() => Test("A waiting order says so on its receipt.", "integration", "dotnet:IntegrationTests/Shop.Integration.Tests.csproj", ItFile, ItName, 9,
        "Assert.Contains(\"waiting for approval\", receipt);", shows: "Not found: \"waiting for approval\"");

    static string Fails(string name, string file, int line, string message) =>
        TestReportTests.Trx((name, "Failed", message, $"   at {name}() in /ci/{file}:line {line}"));

    [Fact]
    public async Task D426_the_test_writers_tests_are_checked_by_code_and_a_developer_approves_them()
    {
        using var rig = new Rig();
        var step = rig.Prepare();
        Assert.Equal(AcceptanceTests.Writer, step.Agent);
        var input = File.ReadAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "input.md"));
        Assert.Contains("| unit | `dotnet:Tests/Shop.Tests.csproj`", input);
        Assert.Contains("| integration | `dotnet:IntegrationTests/Shop.Integration.Tests.csproj`", input);   // found though nothing points at it
        Assert.Contains("Orders over 100 wait for approval", input);
        // D449: the writer reads only inside the repo (a benchmark's hidden key sits outside it).
        var allowed = AcceptanceTests.DriverLimits(rig.App.Repo, Key)["allowedTools"]!.AsArray().Select(x => (string)x!).ToList();
        Assert.Contains($"Read({Stangent.Tickets.Proof.ClaudeRules.Absolute(rig.App.Repo.Root)}/**)", allowed);
        Assert.DoesNotContain(allowed, a => a is "Read" or "Grep" or "Glob");

        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""), ("Shop.Tests.Other.AlreadyBroken", "Failed", "x", ""));
        Assert.Equal("recorded", (await rig.Check(Output(UnitTest(), ItTest()))).Status);
        var record = rig.Record!;
        Assert.Equal("written", (string?)record["status"]);
        Assert.Equal(["Shop.Tests.Other.AlreadyBroken"], record["baseline"]!["dotnet:Tests/Shop.Tests.csproj"]!.AsArray().Select(x => (string)x!));
        Assert.Contains("Shows:** \"A waiting order says so on its receipt.\"", AcceptanceTests.Markdown(record));

        // A test edited after code checked it can't be approved; put back, it can, and approval is a person's move.
        File.AppendAllText(Path.Combine(rig.Root, UnitFile), "\n// loosened\n");
        Assert.Equal("tests_changed", Assert.Throws<StangentException>(() => AcceptanceTests.Approve(rig.App.Repo, Key, "Pat Developer")).Code);
        rig.App.Write(UnitFile, UnitCode);
        var approved = AcceptanceTests.Approve(rig.App.Repo, Key, "Pat Developer");
        Assert.Equal("approved", (string?)approved["status"]);
        Assert.Equal("Pat Developer", (string?)approved["approvedBy"]);
        Assert.Equal("person", Stangent.Core.State.StateChanges.History(rig.Root, Stangent.Core.State.StateKinds.AcceptanceTests, Key).Last().Who.Kind);
        Assert.Equal("current", rig.Prepare().Status);   // frozen: only a hint writes them again
    }

    [Fact]
    public async Task D447_the_test_writer_writes_only_its_own_new_tests_never_an_existing_one()
    {
        using var rig = new Rig();
        // An existing test in the repo, committed.
        rig.App.Write("Tests/PriceTests.cs", "using Xunit;\nnamespace Shop.Tests;\npublic class PriceTests\n{\n    [Fact]\n    public void Gst_is_20_percent() => Assert.Equal(0.20m, Gst.Rate);\n}\n");
        Git(rig.Root, "init", "-q", "-b", "main");
        Git(rig.Root, "add", "-A");
        Git(rig.Root, "commit", "-q", "-m", "the shop");
        rig.Prepare();
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        rig.App.Write("Tests/PriceTests.cs", File.ReadAllText(Path.Combine(rig.Root, "Tests/PriceTests.cs")).Replace("0.20m", "0.30m"));
        var retry = await rig.Check(Output(UnitTest(), ItTest()));
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.StartsWith("`Tests/PriceTests.cs` is an existing file and was changed", StringComparison.Ordinal));
        Assert.Empty(rig.Runner.Commands);

        Git(rig.Root, "checkout", "--", "Tests/PriceTests.cs");
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        Assert.Equal("recorded", (await rig.Check(Output(UnitTest(), ItTest()))).Status);
    }

    [Fact]
    public async Task D426_a_test_that_doesnt_compile_today_or_mocks_in_an_integration_test_or_misses_a_listed_criterion_is_refused()
    {
        using var rig = new Rig();
        rig.Prepare();
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode.Replace("var receipt", "var store = new Mock<IOrderStore>();\n        var receipt"));
        var mocked = ItTest();
        mocked["assertion"]!["line"] = 10;
        var retry = await rig.Check(Output(UnitTest(), mocked));
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.Contains("mocks or fakes: line 8: `Mock<`", StringComparison.Ordinal));

        // The retry: no mock now, but only one criterion of the two listed, and that test doesn't compile on today's code.
        rig.App.Write(ItFile, ItCode);
        rig.Runner.BuildFails = $"{UnitFile}(8,40): error CS1061: 'OrderService' does not contain a definition for 'Hold'";
        var failed = await rig.Check(Output(UnitTest()));
        Assert.Equal("failed", failed.Status);
        Assert.Contains(failed.Errors!, e => e.Contains("has no test", StringComparison.Ordinal) && e.Contains("A waiting order says so", StringComparison.Ordinal));
        Assert.Null(rig.Record);
    }

    [Fact]
    public void D426_the_static_checks_level_target_and_quote()
    {
        using var rig = new Rig();
        rig.App.Write(UnitFile, UnitCode);
        var targets = new List<(string, TestTarget)>
        {
            ("unit", new TestTarget("dotnet:Tests/Shop.Tests.csproj", TestTarget.Unit, "dotnet", "Tests", "Tests/Shop.Tests.csproj", ["*.cs"], [])),
        };
        var asIntegration = UnitTest();
        asIntegration["level"] = "integration";
        var wrongQuote = UnitTest();
        wrongQuote["criterion"] = "Orders over one hundred are held forever and ever.";
        var errors = AcceptanceTests.Static(rig.App.Repo, Description, [asIntegration, wrongQuote], targets);
        Assert.Contains(errors, e => e.Contains("is the unit level, not integration; this repo has no integration level", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("isn't in the ticket word for word", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("listed twice", StringComparison.Ordinal));

        Assert.Equal(["Orders over 100 wait for approval until someone approves them.", "A waiting order says so on its receipt."], AcceptanceTests.ListedCriteria(Description));
        Assert.Empty(AcceptanceTests.ListedCriteria("Just make it faster."));
        Assert.Equal(5, AcceptanceTests.Mocks("var m = new Mock<IStore>();\nMocker.GetMock<IX>();\njest.mock('./api');\nMock<IFoo> f = new();\nvar s = Substitute.For(typeof(IStore));\nvar real = new Store();").Count);
    }

    [Fact]
    public void D426_slices_put_unit_and_integration_before_browser_each_test_once_and_waves_only_on_disjoint_code()
    {
        using var rig = new Rig();
        JsonObject T(int n, string criterion, string level, string target, string file, string name) => new()
        {
            ["n"] = n, ["criterion"] = criterion, ["level"] = level, ["target"] = target, ["targetSpec"] = new JsonObject(), ["testFile"] = file, ["testName"] = name,
            ["assertion"] = new JsonObject { ["line"] = 1, ["text"] = "x" }, ["shows"] = "x", ["why"] = "x", ["runs"] = new JsonArray(), ["hash"] = "h",
        };
        var record = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = Key, ["status"] = "approved", ["commit"] = "c", ["approvedBy"] = "Pat", ["approvedOn"] = "2026-11-20",
            ["tests"] = new JsonArray(
                T(1, "The button says Hold.", "browser", "playwright:e2e/stangent", "e2e/stangent/hold.spec.ts", "the button says hold"),
                T(2, "Orders over 100 wait.", "integration", "dotnet:IT", "IT/A.cs", "IT.A.Waits"),
                T(3, "Orders over 100 wait.", "integration", "dotnet:IT", "IT/A.cs", "IT.A.WaitsAgain"),
                T(4, "Receipts say so.", "unit", "dotnet:U", "U/B.cs", "U.B.Says"),
                T(5, "Totals round down.", "unit", "dotnet:U", "U/C.cs", "U.C.Rounds")),
            ["baseline"] = new JsonObject(),
        };
        File.WriteAllText(AcceptanceTests.File(new TicketPaths(rig.Root, Key)), record.ToJsonString());

        var g = new CodeGraph { Commit = "c" };
        var f = new ProjectFragment { ProjectId = "p", Fingerprint = "x" };
        f.Nodes.AddRange([
            new Node("t4", NodeKind.Method, "B.Says", "U", "U/B.cs", 1, 2, IsTest: true), new Node("t5", NodeKind.Method, "C.Rounds", "U", "U/C.cs", 1, 2, IsTest: true),
            new Node("receipts", NodeKind.Method, "Receipts.For", "Core", "Core/Receipts.cs", 1, 9), new Node("totals", NodeKind.Method, "Totals.Round", "Core", "Core/Totals.cs", 1, 9),
        ]);
        f.Edges.Add(new Edge("t4", "receipts", EdgeKind.Calls, Label.Certain));
        f.Edges.Add(new Edge("t5", "totals", EdgeKind.Calls, Label.Certain));
        g.Fragments["p"] = f;

        var slices = FeatureSlices.Build(rig.App.Repo, Key, g);
        var list = slices["slices"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.Equal(["unit", "unit", "integration", "browser"], list.Select(s => (string)s["level"]!));
        Assert.Equal([2, 3], list[2]["tests"]!.AsArray().Select(x => (int)x!));   // one criterion, one target: one slice
        Assert.Equal(["Core/Receipts.cs"], list[0]["files"]!.AsArray().Select(x => (string)x!));
        Assert.Null(list[2]["files"]);                                              // not in the graph: runs on its own
        Assert.Equal("[[1,2],[3],[4]]", slices["waves"]!.ToJsonString());           // disjoint unit slices side by side
        Assert.Equal("not_approved", Assert.Throws<StangentException>(() =>
        {
            record["status"] = "written";
            File.WriteAllText(AcceptanceTests.File(new TicketPaths(rig.Root, Key)), record.ToJsonString());
            FeatureSlices.Build(rig.App.Repo, Key, g);
        }).Code);
    }

    [Fact]
    public void D426_the_fsd_sentence_lands_in_its_section_only_and_reads_pending_until_merged()
    {
        using var temp = new TempRepo("version: 1\n");
        var docDir = Path.Combine(temp.Root, "specs", "fsd", "shop");
        Directory.CreateDirectory(Path.Combine(docDir, "chapters"));
        File.WriteAllText(Path.Combine(docDir, "chapters", "01-s0001-orders.md"),
            "# 1 Orders <!-- S-0001 -->\n\nOrders are placed from the cart.\n\nBig orders are paid at once.\n\n## 1.1 Receipts <!-- S-0002 -->\n\nA receipt is sent by email.");
        Assert.Contains("layout", FeatureFsd.Plain("- a list item")!);
        Assert.Contains("line break", FeatureFsd.Plain("one\ntwo")!);
        Assert.Null(FeatureFsd.Plain("Orders over 100 wait for approval."));

        Assert.Null(FeatureFsd.Place(docDir, "S-0001", [("Orders over 100 wait for someone to approve them.", "Big orders are paid at once."), ("A waiting order says so on its receipt.", null)]));
        var text = File.ReadAllText(Path.Combine(docDir, "chapters", "01-s0001-orders.md"));
        Assert.Contains("Orders over 100 wait for someone to approve them.\n\nA waiting order says so on its receipt.\n\n## 1.1 Receipts", text);
        Assert.DoesNotContain("paid at once", text);
        Assert.Contains("not once", FeatureFsd.Place(docDir, "S-0001", [("New words here.", "a sentence nowhere")])!);
        Assert.Equal(text, File.ReadAllText(Path.Combine(docDir, "chapters", "01-s0001-orders.md")));   // a refused edit leaves the file

        // Pending until the commit holding the record is on the default branch.
        Git(temp.Root, "init", "-q", "-b", "main");
        Git(temp.Root, "add", "-A");
        Git(temp.Root, "commit", "-q", "-m", "fsd");
        Git(temp.Root, "checkout", "-q", "-b", "stangent/feature-SHOP-2");
        var record = FeatureFsd.RecordPath(temp.Root, "shop", Key);
        Directory.CreateDirectory(Path.GetDirectoryName(record)!);
        File.WriteAllText(record, new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = Key, ["doc"] = "shop", ["sectionId"] = "S-0001", ["title"] = "Orders",
            ["sentences"] = new JsonArray(new JsonObject { ["text"] = "A waiting order says so on its receipt.", ["replaces"] = null,
                ["tests"] = new JsonArray(new JsonObject { ["n"] = 2, ["name"] = ItName, ["file"] = ItFile }) }),
            ["evidence"] = new JsonArray(ItFile, "Core/Receipts.cs"), ["branch"] = "stangent/feature-SHOP-2", ["testsApprovedBy"] = "Pat Developer",
        }.ToJsonString());
        Assert.Empty(SchemaRegistry.Embedded.Validate(FeatureFsd.Schema, File.ReadAllText(record)));
        File.WriteAllText(Path.Combine(docDir, "truth-map.json"), """{"doc":"shop","sections":[{"section":"1","sectionId":"S-0001","title":"Orders","text":"x","entries":[]}],"undocumented":[]}""");
        var truth = TruthList.Build(temp.Repo, ["Core/Receipts.cs"]);
        var pending = truth["entries"]!.AsArray().OfType<JsonObject>().Single();
        Assert.Equal(("pending", false, "file"), ((string)pending["standing"]!, (bool)pending["usable"]!, (string)pending["via"]!));
        Assert.Equal(Key, (string?)pending["feature"]!["key"]);
        Assert.False(FeatureFsd.Settled(temp.Root, record));   // not committed
        Git(temp.Root, "add", "-A");
        Git(temp.Root, "commit", "-q", "-m", "docs: FSD for SHOP-2");
        Assert.False(FeatureFsd.Settled(temp.Root, record));   // only on its branch
        Git(temp.Root, "checkout", "-q", "main");
        Git(temp.Root, "merge", "-q", "--ff-only", "stangent/feature-SHOP-2");
        Assert.True(FeatureFsd.Settled(temp.Root, record));    // merged, with the PM's approval
        Assert.Equal("confirmed", (string?)TruthList.Build(temp.Repo, ["Core/Receipts.cs"])["entries"]![0]!["standing"]);
        Assert.False(TruthList.Usable("pending", "high").Usable);
    }

    static void Git(string root, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GIT_AUTHOR_NAME"] = psi.Environment["GIT_COMMITTER_NAME"] = "Test";
        psi.Environment["GIT_AUTHOR_EMAIL"] = psi.Environment["GIT_COMMITTER_EMAIL"] = "test@example.invalid";
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        var err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, $"git {string.Join(' ', args)}: {err}");
    }
}
