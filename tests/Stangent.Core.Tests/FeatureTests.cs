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

        public Rig(string extra = "", string summary = "Hold big orders", string? description = null)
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
            TicketFixtures.Make(Path.Combine(Root, "replay"), Key, "Story", summary, description ?? Description + "\nCall `OrderService.Place` with 150.\n");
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

    // D454: a criterion's one test carries the writer's reason (the owner's decision changed what a lone test needs).
    static JsonObject Test(string criterion, string level, string target, string file, string name, int line, string text, string shows = "Expected: True") => new()
    {
        ["criterion"] = criterion, ["level"] = level, ["target"] = target, ["testFile"] = file, ["testName"] = name,
        ["assertion"] = new JsonObject { ["line"] = line, ["text"] = text }, ["shows"] = shows, ["why"] = "the lowest level that shows it",
        ["oneCase"] = "one order over the limit is all this criterion covers",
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
    public void D452_one_slice_holds_every_test_unit_and_integration_before_browser_its_level_the_highest()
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
        var only = Assert.Single(slices["slices"]!.AsArray().OfType<JsonObject>());   // D452: one slice per feature
        Assert.Equal(("browser", "dotnet:U"), ((string)only["level"]!, (string)only["target"]!));
        Assert.Equal([4, 5, 2, 3, 1], only["tests"]!.AsArray().Select(x => (int)x!)); // unit, integration, then browser
        Assert.Equal("Receipts say so.; Totals round down.; Orders over 100 wait.; The button says Hold.", (string)only["criterion"]!);
        Assert.Null(only["files"]);                                                    // tests 1–3 not in the graph
        Assert.Equal("[[1]]", slices["waves"]!.ToJsonString());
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

    [Fact]
    public async Task D451_code_takes_the_failing_line_and_the_failure_words_from_the_run_not_from_the_writer()
    {
        using var rig = new Rig();
        rig.Prepare();
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        // As D450's S4 and K1 lost: the writer's words are its own prose, its line another one; the other test names neither.
        var prose = ItTest();
        prose["shows"] = "the receipt doesn't mention the hold yet";
        prose["assertion"] = new JsonObject { ["line"] = 3, ["text"] = "public class HoldApiTests" };
        var bare = UnitTest();
        bare.Remove("assertion");
        bare.Remove("shows");
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nString:    \"Order 1: 150.00\"\nNot found: \"waiting for approval\""));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        Assert.Equal("recorded", (await rig.Check(Output(bare, prose))).Status);

        var tests = rig.Record!["tests"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.Equal((8, "Assert.True(new OrderService().Place(150).NeedsApproval);"), ((int)tests[0]["assertion"]!["line"]!, (string)tests[0]["assertion"]!["text"]!));
        Assert.Equal("Assert.True() Failure Expected: True Actual: False", (string?)tests[0]["shows"]);
        Assert.Equal((9, "Assert.Contains(\"waiting for approval\", receipt);"), ((int)tests[1]["assertion"]!["line"]!, (string)tests[1]["assertion"]!["text"]!));
        Assert.Equal("Assert.Contains() Failure: Sub-string not found String: \"Order 1: 150.00\" Not found: \"waiting for approval\"", (string?)tests[1]["shows"]);
        Assert.Contains("Fails today with:** \"Assert.True() Failure Expected: True Actual: False\"", AcceptanceTests.Markdown(rig.Record!));
    }

    [Fact]
    public async Task D451_a_test_failing_on_its_own_words_or_outside_its_file_is_refused()
    {
        using var rig = new Rig();
        rig.Prepare();
        // The unit test fails on its own Assert.Fail text; the integration test's failure the report places in another file.
        rig.App.Write(UnitFile, UnitCode.Replace("Assert.True(new OrderService().Place(150).NeedsApproval);", "Assert.Fail(\"orders over 100 should wait for approval\");"));
        rig.App.Write(ItFile, ItCode);
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((UnitName, "Failed", "orders over 100 should wait for approval", $"   at Xunit.Assert.Fail(String message)\n   at {UnitName}() in /ci/{UnitFile}:line 8")));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((ItName, "Failed", "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\"", $"   at Shop.Tests.Support.Check() in /ci/Support/Check.cs:line 4")));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        var retry = await rig.Check(Output(UnitTest(), ItTest()));
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.StartsWith($"tests[0] `{UnitName}`: its failure message, \"orders over 100 should wait for approval\", is words written in the test itself", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.StartsWith($"tests[1] `{ItName}`: it didn't fail on an assertion in `{ItFile}` (failed-other)", StringComparison.Ordinal)
            && e.Contains("places on no line of", StringComparison.Ordinal));
    }

    [Fact]
    public void D451_the_failure_words_are_what_every_run_printed_cut_to_a_whole_word()
    {
        static JsonObject R(string m) => new() { ["result"] = "failed-on-assertion", ["message"] = m };
        Assert.Equal("Expected collection {Russian} to contain Original.", BugProof.FailureWords([R("Expected collection {Russian}\n  to contain Original.")]));
        // Playwright's three runs differ in their call log: the start they share, ending on a whole word.
        Assert.Equal("Error: expect(locator).toHaveText(expected) failed Expected: \"Hold\" Received: \"Place\" Call log: - waiting",
            BugProof.FailureWords([R("Error: expect(locator).toHaveText(expected) failed\nExpected: \"Hold\"\nReceived: \"Place\"\nCall log:\n  - waiting 9 times"),
                R("Error: expect(locator).toHaveText(expected) failed\nExpected: \"Hold\"\nReceived: \"Place\"\nCall log:\n  - waiting 10 times")]));
        Assert.Equal(400, BugProof.FailureWords([R(new string('a', 500))])!.Length);
        Assert.True(BugProof.FailureWords([R(string.Join(' ', Enumerable.Repeat("word", 200)))])!.Length <= 400);
        Assert.Null(BugProof.FailureWords([R("ab"), R("ab")]));
        Assert.Null(BugProof.FailureWords([R("left"), R("right")]));
    }

    [Fact]
    public async Task D453_a_ticket_too_thin_to_test_gets_the_writers_questions_and_the_answers_write_the_tests()
    {
        using var rig = new Rig();
        rig.Prepare();
        JsonObject Ask(string quote) => new()
        {
            ["outcome"] = "questions",
            ["questions"] = new JsonArray(
                new JsonObject { ["question"] = "Should an order of exactly 100 wait for approval too?", ["proposed"] = "no, only over 100", ["quote"] = quote },
                new JsonObject { ["question"] = "Who may approve a waiting order?", ["proposed"] = "any shop owner", ["quote"] = "Hold big orders" }),
        };
        // A quote that isn't the ticket's goes to the retry; no test ran.
        var retry = await rig.Check(Ask("Orders of any size are always held."));
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.StartsWith("questions[0]: its quote", StringComparison.Ordinal));
        Assert.Empty(rig.Runner.Commands);

        var asked = await rig.Check(Ask("Orders over 100 wait for approval until someone approves them."));
        Assert.Equal("recorded", asked.Status);
        Assert.Contains("asks 2 question(s)", asked.Warning);
        var record = rig.Record!;
        Assert.Equal("questions", (string?)record["status"]);
        Assert.Empty(record["tests"]!.AsArray());
        Assert.Empty(SchemaRegistry.Embedded.Validate(AcceptanceTests.Schema, record.ToJsonString()));
        var md = AcceptanceTests.Markdown(record);
        Assert.Contains("1. Should an order of exactly 100 wait for approval too?\n   - **Proposed:** no, only over 100", md);
        Assert.Equal("questions_open", Assert.Throws<StangentException>(() => AcceptanceTests.Approve(rig.App.Repo, Key, "Pat Developer")).Code);

        // Without the answers it waits; with them, the writer gets its questions and the answers.
        Assert.Equal("current", rig.Prepare().Status);
        Assert.Equal(AcceptanceTests.Writer, rig.Prepare("1. yes to your guess. 2. any shop owner.").Agent);
        var input = File.ReadAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "input.md"));
        Assert.Contains("1. Should an order of exactly 100 wait for approval too? (you proposed: no, only over 100)", input);
        Assert.Contains("# What the developer answered\n\n1. yes to your guess.", input);

        // It asks once more (questions and tests together are refused first): round 1's answers stay with the record
        // and reach the writer with round 2's.
        var both = Ask("Orders over 100 wait for approval until someone approves them.");
        both["tests"] = new JsonArray(UnitTest());
        Assert.Contains((await rig.Check(both)).Errors!, e => e.Contains("tests are listed too", StringComparison.Ordinal));
        Assert.Equal("recorded", (await rig.Check(Ask("Orders over 100 wait for approval until someone approves them."))).Status);
        Assert.Equal("1. yes to your guess. 2. any shop owner.", (string?)rig.Record!["earlier"]![0]!["answers"]);
        Assert.Empty(SchemaRegistry.Embedded.Validate(AcceptanceTests.Schema, rig.Record!.ToJsonString()));
        rig.Prepare("1. no. 2. a manager.");
        input = File.ReadAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "input.md"));
        Assert.Contains("round 1, and the developer's answers (D453)", input);
        Assert.Contains("They answered:\n\n1. yes to your guess. 2. any shop owner.", input);
        Assert.Contains("# What the developer answered\n\n1. no. 2. a manager.", input);
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        Assert.Equal("recorded", (await rig.Check(Output(UnitTest(), ItTest()))).Status);
        Assert.Equal("written", (string?)rig.Record!["status"]);
    }

    [Fact]
    public async Task D454_a_criterion_needs_two_tests_or_the_writers_reason_one_is_enough()
    {
        using var rig = new Rig();
        rig.Prepare();
        rig.App.Write(UnitFile, UnitCode.Replace("    }\n}", "    }\n    [Fact]\n    public void Orders_of_101_wait()\n    {\n        Assert.True(new OrderService().Place(101).NeedsApproval);\n    }\n}"));
        rig.App.Write(ItFile, ItCode);
        var lone = ItTest();
        lone.Remove("oneCase");
        var first = UnitTest();
        first.Remove("oneCase");
        var variation = UnitTest();
        variation.Remove("oneCase");
        variation["testName"] = "Shop.Tests.HoldTests.Orders_of_101_wait";
        var retry = await rig.Check(Output(first, variation, lone));
        Assert.Equal("retry", retry.Status);
        var d454 = Assert.Single(retry.Errors!, e => e.Contains("(D454)", StringComparison.Ordinal));
        Assert.StartsWith("the criterion \"A waiting order says so on its receipt.\" has one test", d454);   // the unit criterion has two
        Assert.Empty(rig.Runner.Commands);

        // The retry gives the lone test its reason: checked, recorded, and shown to the developer.
        lone = lone.DeepClone().AsObject();
        lone["oneCase"] = "a receipt shows the hold or it doesn't";
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(Fails(variation["testName"]!.ToString(), UnitFile, 14, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        Assert.Equal("recorded", (await rig.Check(Output(first.DeepClone().AsObject(), variation.DeepClone().AsObject(), lone.DeepClone().AsObject()))).Status);
        var tests = rig.Record!["tests"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.Null(tests[0]["oneCase"]);
        Assert.Equal("a receipt shows the hold or it doesn't", (string?)tests[2]["oneCase"]);
        Assert.Contains("The only test of this criterion, because:** a receipt shows the hold or it doesn't", AcceptanceTests.Markdown(rig.Record!));
    }

    // ---- D458: where the value goes ----

    /// <summary>The rig with D457's S3 shape in its graph, the validator's line as a found file, and the bundle built again.</summary>
    static void ValueRig(Rig rig)
    {
        var path = GraphStore.PathFor(rig.App.Repo);
        var g = GraphStore.Load(path)!;
        g.Fragments["s3"] = ValuePathTests.S3Fragment("s3");
        GraphStore.Save(g, path);
        rig.App.Write(ValuePathTests.SettingsFile, ValuePathTests.SettingsCode);
        var points = Path.Combine(rig.Root, ".stangent", "tickets", Key, "points.json");
        var json = JsonNode.Parse(File.ReadAllText(points))!.AsObject();
        json["points"] = new JsonArray(new JsonObject
        {
            ["kind"] = "file", ["id"] = ValuePathTests.SettingsFile, ["title"] = "MediaSettings.cs", ["signal"] = "ai", ["evidence"] = "Hold big orders",
            ["where"] = "ticket", ["by"] = "ai", ["line"] = "RuleFor(c => c.Host).ValidHost();",
        });
        File.WriteAllText(points, json.ToJsonString());
        TicketBundle.Build(rig.App.Repo, TicketContext.Load(rig.App.Repo), Key);
    }

    [Fact]
    public async Task D458_the_test_writer_gets_where_the_value_goes_and_must_answer_every_place()
    {
        using var rig = new Rig();
        ValueRig(rig);
        var bundle = TicketBundle.LoadOrFail(rig.Root, Key);
        var places = TicketBundle.Places(bundle);
        string Id(string node) => (string)places.Single(p => (string)p["node"]! == node)["id"]!;
        // The line names Host, not the ApiKey the same method also reads.
        Assert.Equal([ValuePathTests.Host], bundle["valuePath"]!["from"]![0]!["data"]!.AsArray().Select(x => (string)x!));
        Assert.DoesNotContain(places, p => (string)p["node"]! == ValuePathTests.ApiKey);
        Assert.Contains("## Where the value goes (D458)", File.ReadAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "bundle.md")));

        rig.Prepare();
        var input = File.ReadAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "input.md"));
        Assert.Contains("## Where the value goes (D458)", input);
        Assert.Contains("`HttpUri.ctor`", input);
        Assert.Contains("❓ outside HTTP POST through IHttpClient", input);
        Assert.Contains("Follow the value past the field the ticket names (D458)", input);

        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        // Places left out: refused before any test runs.
        var retry = await rig.Check(Output(UnitTest(), ItTest()));
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.StartsWith($"the place {Id(ValuePathTests.HttpUri)} `HttpUri.ctor`", StringComparison.Ordinal) && e.Contains("isn't answered", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.StartsWith($"the place {Id(ValuePathTests.ProcessRequest)} ", StringComparison.Ordinal) && e.Contains("leaves the app: ❓ outside HTTP POST", StringComparison.Ordinal));
        Assert.Empty(rig.Runner.Commands);

        // Every place answered: by a test, or a line on why it doesn't matter.
        var output = Output(UnitTest(), ItTest());
        output["places"] = new JsonArray([.. places.Select(p => (JsonNode)((string)p["node"]! switch
        {
            ValuePathTests.HttpUri => new JsonObject { ["place"] = (string)p["id"]!, ["test"] = UnitName },
            ValuePathTests.ProcessRequest => new JsonObject { ["place"] = (string)p["id"]!, ["test"] = ItName },
            _ => new JsonObject { ["place"] = (string)p["id"]!, ["notNeeded"] = "only passes the host along unchanged" },
        }))]);
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        var done = await rig.Check(output);
        Assert.True(done.Status == "recorded", string.Join("\n", done.Errors ?? []));
        var record = rig.Record!;
        Assert.Equal(places.Count, record["places"]!.AsArray().Count);
        Assert.Equal(1, (int)record["places"]!.AsArray().Single(p => (string)p!["node"]! == ValuePathTests.HttpUri)!["test"]!);
        var md = AcceptanceTests.Markdown(record);
        Assert.Contains("## Where the value goes (D458)", md);
        Assert.Contains($"**{Id(ValuePathTests.HttpUri)}** `HttpUri.ctor` (`Common/HttpUri.cs:16`)", md);
        Assert.Contains($"**Answer:** test 1 `{UnitName}`", md);
        Assert.Contains("**Answer:** not needed: only passes the host along unchanged", md);
    }

    [Fact]
    public async Task D463_tests_check_refuses_a_unit_test_named_for_a_place_it_doesnt_reach()
    {
        using var rig = new Rig();
        ValueRig(rig);
        var places = TicketBundle.Places(TicketBundle.LoadOrFail(rig.Root, Key));
        rig.Prepare();
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        // The graph with the new tests: the unit test calls the validator only, never the request builder or HttpUri.
        const string unitTest = "Tests|M:Shop.Tests.HoldTests.Orders_over_100_wait";
        var g = new CodeGraph { Commit = "c" };
        var f = ValuePathTests.S3Fragment();
        f.Nodes.Add(new Node(unitTest, NodeKind.Method, "HoldTests.Orders_over_100_wait", "Tests", UnitFile, 5, 9, IsTest: true));
        f.Edges.Add(new Edge(unitTest, ValuePathTests.Validator, EdgeKind.Calls, Label.Certain));
        g.Fragments["p"] = f;
        JsonObject Output(bool claimHttpUri)
        {
            var o = FeatureTests.Output(UnitTest(), ItTest());
            o["places"] = new JsonArray([.. places.Select(p => (JsonNode)((string)p["node"]! switch
            {
                ValuePathTests.Validator => new JsonObject { ["place"] = (string)p["id"]!, ["test"] = UnitName },
                ValuePathTests.HttpUri when claimHttpUri => new JsonObject { ["place"] = (string)p["id"]!, ["test"] = UnitName },
                _ => new JsonObject { ["place"] = (string)p["id"]!, ["notNeeded"] = "only passes the host along unchanged" },
            }))]);
            return o;
        }
        void Queue()
        {
            rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
            rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
            rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        }
        async Task<RunStep> Check(JsonObject output)
        {
            File.WriteAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "output.json"), output.ToJsonString());
            var claude = JsonNode.Parse("""{"type":"result","subtype":"success","num_turns":4,"rounds":4,"total_cost_usd":0.3}""");
            return await AcceptanceTests.CheckAsync(rig.App.Repo, Key, claude, rig.Runner, TestContext.Current.CancellationToken, _ => Task.FromResult<CodeGraph?>(g));
        }

        // The unit test is named for HttpUri, which it never reaches: refused before approval, back to the writer.
        Queue();
        var retry = await Check(Output(claimHttpUri: true));
        Assert.Equal("retry", retry.Status);
        var id = (string)places.Single(p => (string)p["node"]! == ValuePathTests.HttpUri)["id"]!;
        Assert.Contains(retry.Errors!, e => e.StartsWith($"the place {id} `HttpUri.ctor` by test 1 `{UnitName}`: the graph, rebuilt with your tests, shows that unit test never reaching it", StringComparison.Ordinal));
        Assert.DoesNotContain(retry.Errors!, e => e.Contains("MediaSettingsValidator.ctor", StringComparison.Ordinal));   // it does reach the validator

        // A graph that can't be built leaves the test unknown: never a refusal.
        Queue();
        File.WriteAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "output.json"), Output(claimHttpUri: true).ToJsonString());
        var unknown = await AcceptanceTests.CheckAsync(rig.App.Repo, Key, JsonNode.Parse("""{"type":"result","subtype":"success","num_turns":4,"rounds":4,"total_cost_usd":0.3}"""),
            rig.Runner, TestContext.Current.CancellationToken, _ => throw new InvalidOperationException("the build failed"));
        Assert.True(unknown.Status == "recorded", string.Join("\n", unknown.Errors ?? []));
        // And on a fresh writer run, named only for what it reaches: recorded.
        rig.Prepare("again");
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        Queue();
        var done = await Check(Output(claimHttpUri: false));
        Assert.True(done.Status == "recorded", string.Join("\n", done.Errors ?? []));
    }

    [Fact]
    public void D458_a_place_answered_wrong_is_refused()
    {
        JsonObject P(string id, string name) => new() { ["id"] = id, ["node"] = "n" + id, ["name"] = name, ["how"] = "reads it", ["leaves"] = new JsonArray() };
        JsonObject A(string id, string? test = null, string? why = null)
        {
            var a = new JsonObject { ["place"] = id };
            if (test is not null) a["test"] = test;
            if (why is not null) a["notNeeded"] = why;
            return a;
        }
        var places = new JsonArray(P("V1", "MediaSettings.Host"), P("V2", "HttpUri.ctor"));
        List<JsonObject> tests = [UnitTest()];
        var errors = AcceptanceTests.PlaceAnswers(places, new JsonArray(A("V1", test: "Shop.Tests.Nope"), A("V2", test: UnitName, why: "both are given here"),
            A("V2", why: "answered a second time"), A("V9", why: "a place that isn't there")), tests);
        Assert.Contains("places[0] (V1): `Shop.Tests.Nope` isn't one of the tests you list", errors);
        Assert.Contains(errors, e => e.StartsWith("places[1] (V2): give either `test`", StringComparison.Ordinal) && e.EndsWith("not both", StringComparison.Ordinal));
        Assert.Contains("places[2] (V2): answered twice; answer each place once", errors);
        Assert.Contains(errors, e => e.StartsWith("places[3] (V9): there's no place V9", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("places[1] (V2): give either", StringComparison.Ordinal));
        Assert.Empty(AcceptanceTests.PlaceAnswers(places, new JsonArray(A("V1", why: "the field the ticket names"), A("V2", test: UnitName)), tests));
        Assert.Empty(AcceptanceTests.PlaceAnswers(null, null, tests));   // a bundle from before D458: nothing to answer
        Assert.Contains(AcceptanceTests.PlaceAnswers(places, new JsonArray(A("V1", why: "          "), A("V2", test: UnitName)), tests),
            e => e.StartsWith("places[0] (V1): `notNeeded` says in a line why", StringComparison.Ordinal));
    }

    [Fact]
    public void D458_a_unit_test_named_for_a_place_must_reach_it_in_the_graph_that_holds_the_tests()
    {
        using var rig = new Rig();
        JsonObject T(int n, string level, string file, string name) => new()
        {
            ["n"] = n, ["criterion"] = "Orders over 100 wait.", ["level"] = level, ["target"] = "dotnet:X", ["targetSpec"] = new JsonObject(), ["testFile"] = file, ["testName"] = name,
            ["assertion"] = new JsonObject { ["line"] = 1, ["text"] = "x" }, ["shows"] = "x", ["why"] = "x", ["runs"] = new JsonArray(), ["hash"] = "h",
        };
        JsonObject P(string id, string node, string name, int? test) => new()
        {
            ["id"] = id, ["node"] = node, ["name"] = name, ["how"] = "x", ["leaves"] = new JsonArray(), ["test"] = test, ["notNeeded"] = test is null ? "not this ticket's" : null,
        };
        var record = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = Key, ["status"] = "approved", ["commit"] = "c", ["approvedBy"] = "Pat", ["approvedOn"] = "2026-11-25",
            ["tests"] = new JsonArray(T(1, "unit", UnitFile, UnitName), T(2, "integration", ItFile, ItName)),
            ["places"] = new JsonArray(P("V1", ValuePathTests.HttpUri, "HttpUri.ctor", 1), P("V2", ValuePathTests.ProcessRequest, "MediaProxy.ProcessRequest", 2),
                P("V3", ValuePathTests.Host, "MediaSettings.Host", null)),
            ["baseline"] = new JsonObject(),
        };
        File.WriteAllText(AcceptanceTests.File(new TicketPaths(rig.Root, Key)), record.ToJsonString());

        var g = new CodeGraph { Commit = "c" };
        var f = ValuePathTests.S3Fragment();
        const string unit = "Tests|M:Shop.Tests.HoldTests.Orders_over_100_wait", it = "IT|M:Shop.Integration.Tests.HoldApiTests.A_waiting_order_says_so";
        f.Nodes.Add(new Node(unit, NodeKind.Method, "HoldTests.Orders_over_100_wait", "Tests", UnitFile, 5, 9, IsTest: true));
        f.Nodes.Add(new Node(it, NodeKind.Method, "HoldApiTests.A_waiting_order_says_so", "IT", ItFile, 5, 9, IsTest: true));
        f.Edges.Add(new Edge(unit, ValuePathTests.Validator, EdgeKind.Calls, Label.Certain));   // the validator only: never gets to HttpUri
        g.Fragments["p"] = f;

        var refused = Assert.Throws<StangentException>(() => FeatureSlices.Build(rig.App.Repo, Key, g));
        Assert.Equal("place_not_reached", refused.Code);
        Assert.Contains($"V1 `HttpUri.ctor` by test 1 `{UnitName}`", refused.Message);
        Assert.DoesNotContain("V2", refused.Message);   // an integration test reaches the code over HTTP: not refused

        f.Edges.Add(new Edge(unit, ValuePathTests.Builder, EdgeKind.Calls, Label.Certain));
        var reach = FeatureSlices.Build(rig.App.Repo, Key, g)["places"]!.AsArray().ToDictionary(p => (string)p!["id"]!, p => (string)p!["reach"]!);
        Assert.Equal(new Dictionary<string, string> { ["V1"] = "reaches", ["V2"] = "not-shown" }, reach);
        Assert.All(FeatureSlices.Build(rig.App.Repo, Key, null)["places"]!.AsArray(), p => Assert.Equal("unknown", (string)p!["reach"]!));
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

    // ---- D471: the questions go to the ticket, the answers come back from its comments ----

    sealed class PostingTracker(string id) : IIssueTracker
    {
        public List<string> Posted { get; } = [];
        public string Source => "jira";
        public bool Replaying => false;
        public Task<Ticket> GetAsync(string key, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default)
        {
            Posted.Add(markdown);
            return Task.FromResult(new PostedComment(key, id));
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    static JsonObject Asks() => new()
    {
        ["outcome"] = "questions",
        ["questions"] = new JsonArray(
            new JsonObject { ["question"] = "Should an order of exactly 100 wait for approval too?", ["proposed"] = "no, only over 100", ["quote"] = "Orders over 100 wait for approval until someone approves them." },
            new JsonObject { ["question"] = "Who may approve a waiting order?", ["proposed"] = "any shop owner", ["quote"] = "Hold big orders" }),
    };

    /// <summary>The ticket's comments as Jira has them now (ids 20000, 20001, … in order, each with its author), pulled again.</summary>
    static JsonObject Comments(Rig rig, params (string Author, string Text)[] comments)
    {
        TicketFixtures.Make(Path.Combine(rig.Root, "replay"), Key, "Story", "Hold big orders", Description + "\nCall `OrderService.Place` with 150.\n",
            comments.Select(c => c.Text), fields: f =>
            {
                var list = f["comment"]!["comments"]!.AsArray();
                for (var i = 0; i < comments.Length; i++) list[i]!["author"] = new JsonObject { ["displayName"] = comments[i].Author };
            });
        var tracker = Trackers.Open(rig.App.Repo, new MemorySecretStore(), TextWriter.Null, null);
        return TicketPull.RunAsync(rig.App.Repo, tracker, Key).GetAwaiter().GetResult();
    }

    /// <summary>The questions recorded and their draft posted as comment 20001 (20000 is an earlier comment).</summary>
    static async Task<string> Posted(Rig rig)
    {
        rig.Prepare();
        Assert.Equal("recorded", (await rig.Check(Asks())).Status);
        var tracker = new PostingTracker("20001");
        await TicketDrafts.PostAsync(rig.App.Repo, tracker, Key, FeatureAnswers.Kind, "Pat Developer", again: false, TimeProvider.System, TestContext.Current.CancellationToken);
        return Assert.Single(tracker.Posted);
    }

    [Fact]
    public async Task D471_the_writers_questions_go_to_the_ticket_and_the_answers_in_its_comments_write_the_tests()
    {
        using var rig = new Rig();
        rig.Prepare();
        var asked = await rig.Check(Asks());
        Assert.Equal("recorded", asked.Status);
        Assert.Contains($"stangent ticket post {Key} feature", asked.Warning);

        // Code wrote the comment: the questions, their proposals and the ticket's words, then how to answer. No AI call.
        var paths = new TicketPaths(rig.Root, Key);
        var draft = (JsonObject)PageRun.LoadJson(TicketDrafts.JsonPath(paths, FeatureAnswers.Kind, "internal"))!;
        Assert.Empty(SchemaRegistry.Embedded.Validate(TicketDrafts.Schema, draft.ToJsonString()));
        Assert.Equal(0, (int)draft["run"]!["calls"]!);
        var text = (string)draft["text"]!;
        Assert.Contains("1. Should an order of exactly 100 wait for approval too?\n   - Proposed: no, only over 100\n   - About: “Orders over 100 wait for approval until someone approves them.”", text);
        Assert.EndsWith(FeatureAnswers.HowToAnswer, text);
        Assert.Contains("stangent ticket post SHOP-2 feature", AcceptanceTests.Markdown(rig.Record!));

        // Not posted yet: the tests wait, and say how to post.
        var waits = rig.Prepare();
        Assert.Equal("current", waits.Status);
        Assert.Contains("aren't on the ticket yet", waits.Warning);

        // Posted as it is, under the person's login; the replies after it answer, the comment before it doesn't.
        var tracker = new PostingTracker("20001");
        await TicketDrafts.PostAsync(rig.App.Repo, tracker, Key, FeatureAnswers.Kind, "Pat Developer", again: false, TimeProvider.System, TestContext.Current.CancellationToken);
        Assert.Equal(text, Assert.Single(tracker.Posted));
        var pulled = Comments(rig, ("Pat Reporter", "Answer 1: something said before the questions"), ("Pat Developer", text), ("Pat PM", "Thanks!\nAnswer 1: yes\n**Answer 2:** only a manager"));
        var read = FeatureAnswers.Read(rig.App.Repo, Key, pulled);
        Assert.Equal("answered", (string?)read["state"]);
        Assert.Equal("20001", (string?)read["asked"]![0]!["comment"]);

        // The writer gets its questions and the answers with who gave them where; the tests record they came from Jira.
        Assert.Equal(AcceptanceTests.Writer, rig.Prepare().Agent);
        var input = File.ReadAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "input.md"));
        Assert.Contains("1. Should an order of exactly 100 wait for approval too? (you proposed: no, only over 100)", input);
        Assert.Contains("1. Yes, your proposed answer: no, only over 100 (Pat PM, comment 20002)\n2. only a manager (Pat PM, comment 20002)", input);
        Assert.DoesNotContain("something said before", input.Split("# What the developer answered")[1]);
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        Assert.Equal("recorded", (await rig.Check(Output(UnitTest(), ItTest()))).Status);
        var record = rig.Record!;
        Assert.Equal("written", (string?)record["status"]);
        Assert.Equal("20002", (string?)record["answeredIn"]!["comments"]![0]);
        Assert.Equal("Pat PM", (string?)record["answeredIn"]!["authors"]![0]);
        Assert.Empty(SchemaRegistry.Embedded.Validate(AcceptanceTests.Schema, record.ToJsonString()));
        Assert.Contains("Written from the answers in the ticket's Jira comments 20002, by Pat PM (D471).", AcceptanceTests.Markdown(record));
        // Stangent's own comment is not the ticket's words: nothing may quote it.
        Assert.DoesNotContain("Reply in a comment", TicketText.From(FeatureAnswers.WithoutOwn(paths, pulled)).Quotable);
        Assert.Contains("only a manager", TicketText.From(FeatureAnswers.WithoutOwn(paths, pulled)).Quotable);
        // The draft no longer asks open questions: posting it again is refused as stale.
        Assert.Equal("draft_stale", (await Assert.ThrowsAsync<StangentException>(() => TicketDrafts.PostAsync(rig.App.Repo, tracker, Key, FeatureAnswers.Kind, "Pat Developer",
            again: true, TimeProvider.System, TestContext.Current.CancellationToken))).Code);
    }

    [Fact]
    public async Task D471_replies_count_at_their_latest_text_people_who_differ_are_listed_and_a_reply_in_own_words_answers()
    {
        using var rig = new Rig();
        var text = await Posted(rig);
        JsonObject Read(params (string, string)[] replies) =>
            FeatureAnswers.Read(rig.App.Repo, Key, Comments(rig, [("Pat Reporter", "an earlier comment"), ("Pat Developer", text), .. replies]));

        Assert.Equal("waiting", (string?)Read()["state"]);
        Assert.Equal("waiting", (string?)Read(("Pat Developer", text))["state"]);   // the questions posted again by hand answer nothing

        // One answered: the other is still open, and the tests wait.
        var open = Read(("Pat PM", "Answer 1: yes"));
        Assert.Equal("open", (string?)open["state"]);
        Assert.Equal(2, (int)open["open"]![0]!);
        Assert.Equal("current", rig.Prepare().Status);

        // Two people's latest answers to question 1 differ: listed, nothing taken.
        var differ = Read(("Pat PM", "Answer 1: yes\nAnswer 2: a manager"), ("Sam Lead", "Answer 1: no, exactly 100 waits too"));
        Assert.Equal("listed", (string?)differ["state"]);
        Assert.Equal(1, (int)differ["differ"]![0]!["n"]!);
        Assert.Null(differ["hint"]);

        // A person's latest answer replaces their earlier one (an edit is the comment's new text, read the same way).
        var latest = Read(("Sam Lead", "Answer 1: no, exactly 100 waits too"), ("Sam Lead", "Answer 1: yes, only over 100\nAnswer 2: any shop owner"));
        Assert.Equal("answered", (string?)latest["state"]);
        Assert.Equal("yes, only over 100", (string?)latest["answers"]![0]!["answer"]);

        // Yes to all takes every proposal; a number with no question is listed.
        var all = Read(("Pat PM", "- Answers: yes to all\nAnswer 5: blue\nAnswer 99999999999: no"));
        Assert.Equal("answered", (string?)all["state"]);
        Assert.Equal("any shop owner", (string?)all["answers"]![1]!["answer"]);
        Assert.True((bool)all["answers"]![1]!["tookProposal"]!);
        Assert.Contains("there is no question 5", (string?)all["notRead"]![0]!["why"]);
        Assert.Contains("there is no question 99999999999", (string?)all["notRead"]![1]!["why"]);   // too big a number is listed, not a crash

        // Any reply counts: with no `Answer N:` line it goes to the writer whole, as the person's own words.
        var words = Read(("Pat PM", "Exactly 100 is fine.\nOnly managers approve."));
        Assert.Equal("answered", (string?)words["state"]);
        Assert.Contains("Pat PM (comment 20002):\n\n> Exactly 100 is fine.\n> Only managers approve.", (string?)words["hint"]);
        Assert.Contains("No `Answer N:` line for question(s) 1, 2", (string?)words["hint"]);
    }

    [Fact]
    public async Task D474_a_ticket_with_no_criteria_and_under_15_words_must_ask_before_any_test_is_written()
    {
        // Under 15 words with no criteria list: thin. A criteria list, or 15 words, is not.
        static JsonObject Pulled(string summary, string description) => new()
        {
            ["key"] = Key, ["ticket"] = new JsonObject { ["summary"] = summary }, ["description"] = description, ["comments"] = new JsonArray(), ["attachments"] = new JsonArray(),
        };
        var paths = new TicketPaths(Path.GetTempPath(), "THIN-1");
        Assert.Equal(3, AcceptanceTests.Thin(paths, Pulled("Improve path validation", "")));
        Assert.Null(AcceptanceTests.Thin(paths, Pulled("Hold orders", "Acceptance criteria:\n- Orders over 100 wait.")));
        Assert.Null(AcceptanceTests.Thin(paths, Pulled("Improve path validation", "when handling paths from different operating systems such as Windows or Linux hosts")));

        using var rig = new Rig(summary: "Hold orders over 100", description: "");
        Assert.Equal(AcceptanceTests.Writer, rig.Prepare().Agent);
        var input = File.ReadAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "input.md"));
        Assert.Contains("# This ticket is too thin to write tests from (D474)\n\nIt has no acceptance criteria and 4 word(s), under 15.", input);

        // Tests written from a guess go back to the retry, before anything runs.
        var guessed = await rig.Check(Output(UnitTest()));
        Assert.Equal("retry", guessed.Status);
        Assert.StartsWith("this ticket has no acceptance criteria and only 4 word(s) (under 15, D474)", guessed.Errors![0]);
        Assert.Empty(rig.Runner.Commands);

        // Questions are what it takes; with the developer's answers the writer may write tests.
        var asked = await rig.Check(new JsonObject
        {
            ["outcome"] = "questions",
            ["questions"] = new JsonArray(new JsonObject { ["question"] = "Do they wait for approval?", ["proposed"] = "yes, until a shop owner approves", ["quote"] = "Hold orders over 100" }),
        });
        Assert.Equal("recorded", asked.Status);
        Assert.Equal(AcceptanceTests.Writer, rig.Prepare("1. yes.").Agent);
        input = File.ReadAllText(Path.Combine(rig.Root, ".stangent", "tickets", Key, "tests", "input.md"));
        Assert.DoesNotContain("# This ticket is too thin to write tests from (D474)", input);
        Assert.Null(AiStep.State(new TicketPaths(rig.Root, Key), AcceptanceTests.Step)["thin"]);

        // Tests written from answers in Jira: the answers are in the ticket, so a run with no hint isn't sent back to asking.
        var file = AcceptanceTests.File(new TicketPaths(rig.Root, Key));
        var record = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        record["status"] = "written";
        record["answeredIn"] = new JsonObject { ["from"] = "jira", ["comments"] = new JsonArray("20001"), ["authors"] = new JsonArray("Pat PM") };
        File.WriteAllText(file, record.ToJsonString());
        Assert.Equal(AcceptanceTests.Writer, rig.Prepare().Agent);
        Assert.Null(AiStep.State(new TicketPaths(rig.Root, Key), AcceptanceTests.Step)["thin"]);
    }

    // D477: a "still works" ask is a guard: it passes today, sits beside the acceptance tests, never instead of them.
    [Fact]
    public async Task D477_a_guard_must_pass_today_is_kept_apart_from_the_tests_and_is_frozen_with_them()
    {
        const string guardFile = "Tests/KeepTests.cs", guardName = "Shop.Tests.KeepTests.Small_orders_go_through";
        static JsonObject Guard(string keeps = "an order of 5 still goes through without approval") => new()
        {
            ["keeps"] = keeps, ["level"] = "unit", ["target"] = "dotnet:Tests/Shop.Tests.csproj", ["testFile"] = guardFile, ["testName"] = guardName, ["why"] = "a rule",
        };
        static JsonObject With(JsonObject output, params JsonObject[] guards) { output["guards"] = new JsonArray([.. guards]); return output; }
        using var rig = new Rig();
        rig.Prepare();
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        rig.App.Write(guardFile, "using Xunit;\nnamespace Shop.Tests;\npublic class KeepTests\n{\n    [Fact]\n    public void Small_orders_go_through() => Assert.False(new OrderService().Place(5).NeedsApproval);\n}\n");

        // Guards alone show nothing new: refused before anything runs.
        var alone = await rig.Check(With(new JsonObject { ["outcome"] = "tests-written", ["tests"] = new JsonArray() }, Guard()));
        Assert.Equal("retry", alone.Status);
        Assert.Contains(alone.Errors!, e => e.StartsWith("outcome is tests-written, but no acceptance test is listed: guards show only what already works", StringComparison.Ordinal));
        Assert.Empty(rig.Runner.Commands);

        // A guard that fails today shows something missing: it's an acceptance test.
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));   // one run per test, the unit target's first
        rig.Runner.Tests.Enqueue(Fails(guardName, guardFile, 6, "Assert.False() Failure\nExpected: False\nActual:   True"));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
        rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        var failing = await rig.Check(With(Output(UnitTest(), ItTest()), Guard()));
        Assert.Equal("failed", failing.Status);
        Assert.Contains(failing.Errors!, e => e.StartsWith($"guards[0] `{guardName}`: it fails on today's code", StringComparison.Ordinal) && e.Contains("make it an acceptance test under `tests`", StringComparison.Ordinal));

        // Passing today, it's recorded apart, numbered after the tests; D454 and the criteria don't count it.
        rig.Prepare("keep small orders going through");
        rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
        rig.Runner.Tests.Enqueue(TestReportTests.Trx((guardName, "Passed", null, null)));
        rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
        Assert.Equal("recorded", (await rig.Check(With(Output(UnitTest(), ItTest()), Guard()))).Status);
        var record = rig.Record!;
        Assert.Equal(2, record["tests"]!.AsArray().Count);
        var guard = Assert.Single(AcceptanceTests.Guards(record));
        Assert.Equal((3, "an order of 5 still goes through without approval", guardFile), ((int)guard["n"]!, (string)guard["keeps"]!, (string)guard["testFile"]!));
        Assert.Equal("passed", (string)guard["runs"]![0]!["result"]!);
        var md = AcceptanceTests.Markdown(record);
        Assert.Contains("## Guards: what must keep working (D477)", md);
        Assert.Contains($"### 3. guard, unit: `{guardName}`\n\n- **Keeps:** an order of 5 still goes through without approval", md);

        // Frozen with the tests: an edited guard can't be approved; and it's part of what the slices are built from.
        File.AppendAllText(Path.Combine(rig.Root, guardFile), "\n// loosened\n");
        Assert.Equal("tests_changed", Assert.Throws<StangentException>(() => AcceptanceTests.Approve(rig.App.Repo, Key, "Pat Developer")).Code);
        var noGuards = (JsonObject)record.DeepClone();
        noGuards.Remove("guards");
        Assert.NotEqual(FeatureSlices.TestsHash(noGuards), FeatureSlices.TestsHash(record));
        Assert.Equal(CanonicalJson.Hash(string.Join("\n", noGuards["tests"]!.AsArray().OfType<JsonObject>().Select(t => $"{(int)t["n"]!}|{t["testFile"]}|{t["testName"]}|{t["hash"]}"))),
            FeatureSlices.TestsHash(noGuards));   // a record with none hashes as before D477

        // A guard says what it keeps in a line. D481 changed this on purpose: a guard may answer a place that doesn't change.
        var targets = new List<(string, TestTarget)> { ("unit", new TestTarget("dotnet:Tests/Shop.Tests.csproj", TestTarget.Unit, "dotnet", "Tests", "Tests/Shop.Tests.csproj", ["*.cs"], [])) };
        Assert.Contains(AcceptanceTests.Static(rig.App.Repo, Description, [UnitTest(), ItTest()], targets, [Guard("short")]), e => e.Contains("`keeps` says in one line what must keep working", StringComparison.Ordinal));
        var places = new JsonArray(new JsonObject { ["id"] = "V1", ["name"] = "OrderService.Place", ["how"] = "the starting point" });
        var answers = new JsonArray(new JsonObject { ["place"] = "V1", ["test"] = guardName });
        Assert.Empty(AcceptanceTests.PlaceAnswers(places, answers, [UnitTest()], [Guard()]));
        Assert.Contains(AcceptanceTests.PlaceAnswers(places, new JsonArray(new JsonObject { ["place"] = "V1", ["test"] = "Nobody.Wrote_this" }), [UnitTest()], [Guard()]),
            e => e.Contains("isn't one of the tests you list", StringComparison.Ordinal));
    }

    // D480 (1): one variation passing today no longer sinks the set on the writer's last attempt; it's set aside and listed.
    [Fact]
    public async Task D480_on_the_last_attempt_a_test_that_passes_today_is_set_aside_and_listed_not_fatal()
    {
        const string extraName = "Shop.Tests.HoldTests.An_order_of_exactly_100_is_not_held";
        using var rig = new Rig();
        rig.Prepare();
        rig.App.Write(UnitFile, UnitCode.Replace("    }\n}", "    }\n    [Fact]\n    public void An_order_of_exactly_100_is_not_held() => Assert.False(new OrderService().Place(100).NeedsApproval);\n}"));
        rig.App.Write(ItFile, ItCode);
        JsonObject Extra() => Test("Orders over 100 wait for approval until someone approves them.", "unit", "dotnet:Tests/Shop.Tests.csproj", UnitFile, extraName, 12, "x");
        void Runs()
        {
            rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
            rig.Runner.Tests.Enqueue(TestReportTests.Trx((extraName, "Passed", null, null)));
            rig.Runner.Tests.Enqueue(Fails(ItName, ItFile, 9, "Assert.Contains() Failure: Sub-string not found\nNot found: \"waiting for approval\""));
            rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        }

        // The first time: refused, saying what to do with it.
        Runs();
        var first = await rig.Check(Output(UnitTest(), Extra(), ItTest()));
        Assert.Equal("retry", first.Status);
        Assert.Contains(first.Errors!, e => e == $"tests[1] `{extraName}`: it passes on today's code, so it doesn't show anything missing: drop it, or, if it shows something that must keep working, list it under `guards` instead (D477)");

        // The last attempt, the same: set aside, the other two recorded, renumbered.
        Runs();
        Assert.Equal("recorded", (await rig.Check(Output(UnitTest(), Extra(), ItTest()))).Status);
        var record = rig.Record!;
        Assert.Equal([UnitName, ItName], record["tests"]!.AsArray().Select(t => (string)t!["testName"]!));
        Assert.Equal([1, 2], record["tests"]!.AsArray().Select(t => (int)t!["n"]!));
        var aside = Assert.Single(record["setAside"]!.AsArray())!;
        Assert.Equal((extraName, "it passes on today's code, so it shows nothing missing"), ((string)aside["testName"]!, (string)aside["why"]!));
        Assert.Contains("## Set aside (D480)", AcceptanceTests.Markdown(record));
        Assert.Contains($"- `{extraName}` in `{UnitFile}`", AcceptanceTests.Markdown(record));
    }

    // D480 (1): what a set-aside test can't take away: a listed criterion's only test, or every test.
    [Fact]
    public async Task D480_a_test_is_not_set_aside_when_it_is_a_listed_criterions_only_one()
    {
        using var rig = new Rig();
        rig.Prepare();
        rig.App.Write(UnitFile, UnitCode);
        rig.App.Write(ItFile, ItCode);
        void Runs()
        {
            rig.Runner.Tests.Enqueue(Fails(UnitName, UnitFile, 8, "Assert.True() Failure\nExpected: True\nActual:   False"));
            rig.Runner.Tests.Enqueue(TestReportTests.Trx((ItName, "Passed", null, null)));
            rig.Runner.All = TestReportTests.Trx((UnitName, "Failed", "x", ""));
        }
        Runs();
        Assert.Equal("retry", (await rig.Check(Output(UnitTest(), ItTest()))).Status);
        Runs();
        var last = await rig.Check(Output(UnitTest(), ItTest()));
        Assert.Equal("failed", last.Status);
        Assert.Contains(last.Errors!, e => e.StartsWith($"tests[1] `{ItName}`: it passes on today's code", StringComparison.Ordinal));
        Assert.Null(rig.Record);
    }

    // D480 (2): the writer sees how the code at the starting points is tested here, data-row tests first.
    [Fact]
    public void D480_the_writer_sees_the_tests_nearest_the_starting_points_with_their_data_rows()
    {
        using var rig = new Rig();
        rig.App.Write("Core/Parser.cs", "namespace Shop.Core;\npublic static class Parser\n{\n    public static string Title(string s) => s;\n}\n");
        rig.App.Write("Tests/ParserTests.cs", """
            namespace Shop.Tests;
            public class ParserTests
            {
                [TestCase("Show.S01E07.WEB-DL", "Show")]
                [TestCase("Show.S01.WEB-DL", "Show")]
                public void parses_title(string release, string title)
                {
                    Parser.Title(release).Should().Be(title);
                }

                [Test]
                public void parses_nothing() => Parser.Title("").Should().Be("");
            }
            """);
        var g = new CodeGraph { Commit = "c" };
        var f = new ProjectFragment { ProjectId = "p", Fingerprint = "x" };
        f.Nodes.AddRange([
            new Node("title", NodeKind.Method, "Parser.Title", "Core", "Core/Parser.cs", 4, 4),
            new Node("rows", NodeKind.Method, "ParserTests.parses_title", "Tests", "Tests/ParserTests.cs", 4, 9, IsTest: true),
            new Node("none", NodeKind.Method, "ParserTests.parses_nothing", "Tests", "Tests/ParserTests.cs", 11, 12, IsTest: true),
            new Node("far", NodeKind.Method, "Other.Unrelated", "Core", "Core/Other.cs", 1, 2),
        ]);
        f.Edges.Add(new Edge("rows", "title", EdgeKind.Calls, Label.Certain));
        f.Edges.Add(new Edge("none", "title", EdgeKind.Calls, Label.Certain));
        g.Fragments["p"] = f;
        var bundle = new JsonObject { ["points"] = new JsonArray(new JsonObject { ["kind"] = "file", ["id"] = "Core/Parser.cs" }) };

        var md = TestedHere.Markdown(rig.Root, g, bundle, "The S01E07 release keeps its title")!;
        Assert.StartsWith("# How this code is tested here (D480)", md);
        Assert.True(md.IndexOf("`ParserTests.parses_title`", StringComparison.Ordinal) < md.IndexOf("`ParserTests.parses_nothing`", StringComparison.Ordinal));
        Assert.Contains("[TestCase(\"Show.S01.WEB-DL\", \"Show\")]", md);
        Assert.Contains("Cover the new rule across these forms", md);
        // No test reaches a point: no section.
        Assert.Null(TestedHere.Markdown(rig.Root, g, new JsonObject { ["points"] = new JsonArray(new JsonObject { ["kind"] = "file", ["id"] = "Core/Other.cs" }) }, "x"));
    }

    // D483: the fixer gets the nearest existing fixtures with a command its target allows, the frozen tests left out.
    [Fact]
    public void D483_the_fixer_gets_the_nearest_existing_fixtures_and_a_command_to_run_them()
    {
        using var rig = new Rig();
        var target = new TestTarget("dotnet:Tests/Shop.Tests.csproj", TestTarget.Unit, "dotnet", "Tests", "Tests/Shop.Tests.csproj", ["*.cs"], []);
        var state = new JsonObject { ["testFile"] = "Tests/ProofTests.cs", ["testName"] = "Shop.Tests.ProofTests.Fails" };
        List<(string, string)> found = [("Tests/ParserTests.cs", "ParserTests.parses_title"), ("Tests/ParserTests.cs", "ParserTests.parses_nothing"),
            ("Tests/ProofTests.cs", "ProofTests.Fails"), ("Other/Elsewhere.cs", "Elsewhere.runs")];
        var md = Stangent.Tickets.Fix.FixLoop.NearbyTests(rig.App.Repo, Key, new JsonObject(), state, [target], found)!;
        Assert.StartsWith("# Existing tests near your change (D483)", md);
        Assert.Contains("- `dotnet:Tests/Shop.Tests.csproj`: `ParserTests`", md);
        Assert.Contains("dotnet test 'Tests/Shop.Tests.csproj' --filter \"FullyQualifiedName~.ParserTests.\"", md);
        Assert.DoesNotContain("ProofTests", md);   // frozen: the loop's own test
        Assert.DoesNotContain("Elsewhere", md);    // a target the fixer doesn't run
        Assert.Null(Stangent.Tickets.Fix.FixLoop.NearbyTests(rig.App.Repo, Key, new JsonObject(), state, [target], [("Other/Elsewhere.cs", "Elsewhere.runs")]));
    }
}
