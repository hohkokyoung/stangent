using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Graph;

namespace Stangent.Core.Tests;

/// <summary>Phase 5 layer 4 (D486, D519): the tests one change needs, from coverage at the base, the graph and code's rules.</summary>
public class TestPickTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-testpick-").FullName;
    string baseSha = "";

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    const string Orders = """
        namespace App;
        public class Orders
        {
            public decimal Total(Order o)
            {
                return o.Lines.Sum(l => l.Price);
            }

            public decimal Checkout(Order o)
            {
                return Total(o) * 1.1m;
            }
        }
        """;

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

    string Commit(string message)
    {
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=dev@example.com", "commit", "-q", "-m", message);
        return Stangent.Graph.Git.Head(root);
    }

    /// <summary>The base: <c>Orders.Total</c> (lines 4–7) and <c>Orders.Checkout</c> (9–12), which calls it; a test project.</summary>
    void Base()
    {
        Git("init", "-q");
        Write("src/App/Orders.cs", Orders);
        Write("src/App/App.csproj", "<Project />\n");
        Write("tests/App.Tests/App.Tests.csproj", "<Project />\n");
        Write("tests/App.Tests/OrdersFixture.cs", "namespace App.Tests;\npublic class OrdersFixture { }\n");
        Write("README.md", "# App\n");
        baseSha = Commit("base");
    }

    static CodeGraph Graph(string commit, Action<ProjectFragment>? more = null)
    {
        var f = new ProjectFragment { ProjectId = "App", Fingerprint = "x" };
        f.Nodes.Add(new Node("App|T:App.Orders", NodeKind.Type, "App.Orders", "App", "src/App/Orders.cs", 2, 13));
        f.Nodes.Add(new Node("App|M:App.Orders.Total(App.Order)", NodeKind.Method, "App.Orders.Total", "App", "src/App/Orders.cs", 4, 7));
        f.Nodes.Add(new Node("App|M:App.Orders.Checkout(App.Order)", NodeKind.Method, "App.Orders.Checkout", "App", "src/App/Orders.cs", 9, 12));
        f.Nodes.Add(new Node("Tests|M:App.Tests.GraphOnlyFixture.Total_sums()", NodeKind.Method, "App.Tests.GraphOnlyFixture.Total_sums", "Tests", "tests/App.Tests/GraphOnly.cs", 3, 3, IsTest: true));
        f.Edges.Add(new Edge("App|M:App.Orders.Checkout(App.Order)", "App|M:App.Orders.Total(App.Order)", EdgeKind.Calls, Label.Certain));
        f.Edges.Add(new Edge("Tests|M:App.Tests.GraphOnlyFixture.Total_sums()", "App|M:App.Orders.Total(App.Order)", EdgeKind.Calls, Label.Certain));
        more?.Invoke(f);
        var g = new CodeGraph { Commit = commit };
        g.Fragments["App"] = f;
        return g;
    }

    /// <summary>Coverage at the base: TotalFixture ran Total, CheckoutFixture ran Checkout only, OtherFixture neither.</summary>
    TestCoverage Coverage(string? orders = null)
    {
        var c = new TestCoverage { Commit = baseSha };
        c.Files["src/App/Orders.cs"] = TestCoverage.Hash(orders ?? Orders);
        static Dictionary<string, SortedSet<int>> At(params int[] lines) => new() { ["src/App/Orders.cs"] = [.. lines] };
        c.Classes.Add(new CoveredClass("App.Tests.TotalFixture", "tests/App.Tests/App.Tests.csproj", 10, 0, At(6)));
        c.Classes.Add(new CoveredClass("App.Tests.CheckoutFixture", "tests/App.Tests/App.Tests.csproj", 5, 0, At(11)));
        c.Classes.Add(new CoveredClass("App.Tests.OtherFixture", "tests/App.Tests/App.Tests.csproj", 85, 0, new Dictionary<string, SortedSet<int>>()));
        // Ten more classes running none of it, so one class is under the hub share (D519 (4): 20% of the classes).
        for (var i = 0; i < 10; i++)
            c.Classes.Add(new CoveredClass($"App.Tests.Filler{i}Fixture", "tests/App.Tests/App.Tests.csproj", 0, 0, new Dictionary<string, SortedSet<int>>()));
        return c;
    }

    static List<string> Classes(JsonObject pick, string level) => [.. pick[level]!.AsArray().Select(x => (string)x!["class"]!)];

    [Fact]
    public void The_diff_is_read_on_both_sides_with_its_text()
    {
        var hunks = TestPick.Parse("""
            diff --git a/src/A.cs b/src/A.cs
            --- a/src/A.cs
            +++ b/src/A.cs
            @@ -6 +6 @@ public class A
            -        return 1;
            +        return 2;
            @@ -20,0 +21,2 @@ public class A
            +    public int B() => 3;
            +
            diff --git a/old.cs b/old.cs
            --- a/old.cs
            +++ /dev/null
            @@ -1,3 +0,0 @@
            -a
            -b
            -c
            """.Replace("\r\n", "\n"));
        Assert.Equal(3, hunks.Count);
        Assert.Equal(("src/A.cs", 6, 1, "src/A.cs", 6, 1), (hunks[0].OldFile, hunks[0].OldFrom, hunks[0].OldCount, hunks[0].NewFile, hunks[0].NewFrom, hunks[0].NewCount));
        Assert.Equal(["        return 1;", "        return 2;"], hunks[0].Text);
        Assert.Equal((20, 0, 21, 2), (hunks[1].OldFrom, hunks[1].OldCount, hunks[1].NewFrom, hunks[1].NewCount));
        Assert.Equal(("old.cs", (string?)null, 3), (hunks[2].OldFile, hunks[2].NewFile, hunks[2].OldCount));
    }

    [Fact]
    public void A_base_that_moved_on_after_the_branch_left_it_picks_what_the_merge_base_picks()
    {
        // D586: Alice's branch changes Total; Bob's Tuesday commit on main changes Checkout. Picked with --base main, her
        // change is read from where her branch left main, so Bob's change isn't read as hers, undone.
        Base();
        Git("checkout", "-q", "-b", "alice");
        Write("src/App/Orders.cs", Orders.Replace("l.Price", "l.Price * l.Count", StringComparison.Ordinal));
        var alice = Commit("count");
        Git("checkout", "-q", "-");
        Git("branch", "-M", "main");
        Write("src/App/Orders.cs", Orders.Replace("* 1.1m", "* 1.2m", StringComparison.Ordinal));
        Write("src/App/App.csproj", "<Project Sdk=\"x\" />\n");   // a build file: read as her change, it would run the full suite
        Commit("bob");
        var moved = TestPick.Run(root, Graph(baseSha), Coverage(), "main", alice);
        var fromBase = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, alice);
        Assert.Equal(baseSha, (string)moved["base"]!);
        Assert.True((bool)moved["fromMergeBase"]!);
        Assert.Equal("main", (string)moved["baseRef"]!);
        foreach (var k in new[] { "level", "targeted", "related", "graphTests", "rules", "blindSpots", "changed", "counts" })
            Assert.Equal(fromBase[k]!.ToJsonString(), moved[k]!.ToJsonString());
        Assert.Equal(2, (int)moved["level"]!);
        Assert.Empty(SchemaRegistry.Embedded.Validate("test-pick.v1.json", moved.ToJsonString()));
    }

    [Fact]
    public void A_file_the_base_changed_after_the_branch_left_is_taken_whole_so_its_tests_are_still_picked()
    {
        // D606, the fork trial's PR #1: CI's map is of main's tip (Bob's commit changed Orders.cs too), Alice's change is read
        // from the merge base, so her lines can't be placed on the map. Before, nothing was picked and no test ran.
        Base();
        Git("checkout", "-q", "-b", "alice");
        Write("src/App/Orders.cs", Orders.Replace("l.Price", "l.Price * l.Count", StringComparison.Ordinal));
        var alice = Commit("count");
        Git("checkout", "-q", "-");
        Git("branch", "-M", "main");
        Write("src/App/Orders.cs", Orders.Replace("* 1.1m", "* 1.2m", StringComparison.Ordinal));
        var bob = Commit("bob");
        var pick = TestPick.Run(root, Graph(bob), null, "main", alice);   // CI: the map of main's tip, no coverage
        Assert.True((bool)pick["changed"]![0]!["wholeFile"]!);
        Assert.Contains("App|M:App.Orders.Total(App.Order)", pick["changed"]![0]!["points"]!.AsArray().Select(x => (string)x!));
        Assert.Contains("Tests|M:App.Tests.GraphOnlyFixture.Total_sums()", pick["graphTests"]!.AsArray().Select(x => (string)x!));
        Assert.Contains(pick["blindSpots"]!.AsArray(), b => ((string)b!["why"]!).Contains("every point in it taken as changed", StringComparison.Ordinal));
        Assert.Empty(SchemaRegistry.Embedded.Validate("test-pick.v1.json", pick.ToJsonString()));
    }

    [Fact]
    public void A_changed_method_runs_the_classes_coverage_saw_run_it_and_its_callers_classes_are_related()
    {
        Base();
        Write("src/App/Orders.cs", Orders.Replace("l.Price", "l.Price * l.Count", StringComparison.Ordinal));
        var head = Commit("count");
        var pick = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, head);
        Assert.Equal(2, (int)pick["level"]!);
        Assert.Equal(["App.Tests.TotalFixture"], Classes(pick, "targeted"));
        Assert.Equal(["App.Tests.CheckoutFixture"], Classes(pick, "related"));   // ran Checkout, which calls Total
        Assert.Empty(pick["rules"]!.AsArray());
        Assert.Empty(pick["blindSpots"]!.AsArray());
        Assert.True((bool)pick["changed"]![0]!["measured"]!);
        // In a measured file the graph's test reach isn't used (D495): GraphOnlyFixture stays out.
        Assert.Empty(pick["graphTests"]!.AsArray());
        Assert.DoesNotContain("App.Tests.GraphOnlyFixture", Classes(pick, "related"));
        Assert.Equal((10, 5, 15, 100, 0.15), ((int)pick["counts"]!["targeted"]!, (int)pick["counts"]!["related"]!, (int)pick["counts"]!["picked"]!, (int)pick["counts"]!["suite"]!, (double)pick["counts"]!["share"]!));
        Assert.Equal(TestPick.Contract, (string)pick["contract"]!);
        Assert.Empty(SchemaRegistry.Embedded.Validate("test-pick.v1.json", pick.ToJsonString()));
    }

    [Fact]
    public void Where_coverage_cant_speak_the_graph_stands_in_and_an_unsure_graph_raises_the_level()
    {
        Base();
        Write("src/App/Orders.cs", Orders.Replace("l.Price", "l.Price * l.Count", StringComparison.Ordinal));
        var head = Commit("count");
        // Coverage was recorded on other text: the file isn't measured as it is at the base.
        var stale = Coverage(orders: "namespace App; // older\n");
        var pick = TestPick.Run(root, Graph(baseSha), stale, baseSha, head);
        Assert.False((bool)pick["changed"]![0]!["measured"]!);
        Assert.Equal(["Tests|M:App.Tests.GraphOnlyFixture.Total_sums()"], pick["graphTests"]!.AsArray().Select(x => (string)x!).ToList());
        Assert.Empty(pick["blindSpots"]!.AsArray());   // the graph is sure: no raise

        var unsure = Graph(baseSha, f => f.BlindSpots.Add(new BlindSpot("App|M:App.Orders.Total(App.Order)", "src/App/Orders.cs", 5, "reflection")));
        pick = TestPick.Run(root, unsure, stale, baseSha, head);
        Assert.True((bool)pick["raisedByBlindSpots"]!);
        Assert.Equal(2, (int)pick["level"]!);   // level 1 (nothing related) raised one
        Assert.Contains("can't see all its callers", (string)pick["blindSpots"]![0]!["why"]!, StringComparison.Ordinal);

        // Measured, the same blind spot raises nothing: coverage shows what ran.
        pick = TestPick.Run(root, unsure, Coverage(), baseSha, head);
        Assert.False((bool)pick["raisedByBlindSpots"]!);
    }

    [Fact]
    public void Rules_raise_the_pick_to_the_full_suite_and_say_why()
    {
        Base();
        Write("src/App/App.csproj", "<Project><ItemGroup><PackageReference Include=\"X\" Version=\"2\" /></ItemGroup></Project>\n");
        var head = Commit("package");
        var pick = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, head);
        Assert.Equal(3, (int)pick["level"]!);
        Assert.Equal(("build or package", "src/App/App.csproj"), ((string)pick["rules"]![0]!["rule"]!, (string)pick["rules"]![0]!["at"]!));
        Assert.Equal((100, 1.0), ((int)pick["counts"]!["picked"]!, (double)pick["counts"]!["share"]!));
        Assert.Empty(SchemaRegistry.Embedded.Validate("test-pick.v1.json", pick.ToJsonString()));

        // An access rule on the changed point (D518's facts), and a changed line naming one.
        Git("reset", "-q", "--hard", baseSha);
        Write("src/App/Orders.cs", Orders.Replace("    public decimal Checkout", "    [Authorize(Roles = \"Admin\")]\n    public decimal Checkout", StringComparison.Ordinal));
        head = Commit("admin");
        pick = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, head);
        Assert.Contains(pick["rules"]!.AsArray(), r => (string)r!["rule"]! == "access check" && ((string)r["why"]!).Contains("[Authorize", StringComparison.Ordinal));
        Assert.Equal(3, (int)pick["level"]!);

        Git("reset", "-q", "--hard", baseSha);
        Write("src/App/Orders.cs", Orders.Replace("1.1m", "1.2m", StringComparison.Ordinal));
        head = Commit("rate");
        var withAuth = Graph(baseSha, f => f.Facts.Add(new Fact("aspnetcore-routes", "auth", "App|M:App.Orders.Checkout(App.Order)", null, 0,
            new Dictionary<string, string> { ["rule"] = "authorize", ["roles"] = "Admin", ["policy"] = "", ["from"] = "method" })));
        Assert.Contains(TestPick.Run(root, withAuth, Coverage(), baseSha, head)["rules"]!.AsArray(), r => (string)r!["rule"]! == "access check");

        // A hub: 20 direct callers.
        var hub = Graph(baseSha, f =>
        {
            for (var i = 0; i < TestPick.HubCallers; i++)
            {
                f.Nodes.Add(new Node($"App|M:App.Caller{i}.Run", NodeKind.Method, $"App.Caller{i}.Run", "App", $"src/App/Caller{i}.cs", 1, 3));
                f.Edges.Add(new Edge($"App|M:App.Caller{i}.Run", "App|M:App.Orders.Checkout(App.Order)", EdgeKind.Calls, Label.Certain));
            }
        });
        Assert.Contains(TestPick.Run(root, hub, Coverage(), baseSha, head)["rules"]!.AsArray(), r => (string)r!["rule"]! == "hub");
        Assert.Equal(1, (int)TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, head)["level"]!);   // no rule without them; nothing calls Checkout
    }

    [Theory]
    [InlineData("src/App/Migrations/20260101_AddCount.cs", "migration or schema")]
    [InlineData("src/App/AppDbContext.cs", "migration or schema")]
    [InlineData("src/App/Program.cs", "startup or configuration")]
    [InlineData("src/App/appsettings.Production.json", "startup or configuration")]
    [InlineData("Directory.Packages.props", "build or package")]
    [InlineData("UI/package-lock.json", "build or package")]
    [InlineData("src/NzbDrone.Core/Datastore/Migration/048_add_title_to_scenemappings.cs", "migration or schema")]   // Sonarr's, singular
    [InlineData("Kavita.Database/ManualMigrations/MigrateBookLocks.cs", "migration or schema")]
    [InlineData("src/App/packages.lock.json", "build or package")]
    public void File_rules_name_what_changed(string file, string rule) => Assert.Equal(rule, TestPick.RuleOf(file)?.Rule);

    [Fact]
    public void A_file_whose_name_only_mentions_migration_is_no_migration() => Assert.Null(TestPick.RuleOf("src/App/MigrationHelper.cs"));

    [Fact]
    public void A_path_with_a_space_keeps_its_name()
    {
        // git ends ---/+++ lines with a tab when the path has a space (fresh check).
        var hunks = TestPick.Parse("diff --git a/src/My Orders.cs b/src/My Orders.cs\n--- a/src/My Orders.cs\t\n+++ b/src/My Orders.cs\t\n@@ -6 +6 @@\n-a\n+b\n");
        Assert.Equal(("src/My Orders.cs", "src/My Orders.cs"), (hunks[0].OldFile, hunks[0].NewFile));
    }

    [Fact]
    public void An_implementations_callers_are_those_of_the_interface_it_is_called_through()
    {
        // DI code calls IOrders.Total; the graph dispatches it to Orders.Total. No test runs a line of the interface, so the
        // classes that ran Checkout (which calls the interface) are Total's related tests (fresh check: level 2 never fired).
        Base();
        Write("src/App/Orders.cs", Orders.Replace("l.Price", "l.Price * l.Count", StringComparison.Ordinal));
        var head = Commit("count");
        var g = Graph(baseSha, f =>
        {
            f.Edges.RemoveAll(e => e.Source == "App|M:App.Orders.Checkout(App.Order)");
            f.Nodes.Add(new Node("App|M:App.IOrders.Total(App.Order)", NodeKind.Method, "App.IOrders.Total", "App", "src/App/IOrders.cs", 3, 3));
            f.Edges.Add(new Edge("App|M:App.Orders.Checkout(App.Order)", "App|M:App.IOrders.Total(App.Order)", EdgeKind.Calls, Label.Certain));
            f.Edges.Add(new Edge("App|M:App.IOrders.Total(App.Order)", "App|M:App.Orders.Total(App.Order)", EdgeKind.DispatchesTo, Label.Certain));
        });
        var pick = TestPick.Run(root, g, Coverage(), baseSha, head);
        Assert.Equal(["App.Tests.CheckoutFixture"], Classes(pick, "related"));
        Assert.Equal(2, (int)pick["level"]!);
    }

    [Fact]
    public void A_changed_test_base_class_runs_every_fixture_deriving_from_it()
    {
        // Sonarr's DbTest: abstract, so never in coverage; the 44 fixtures deriving from it are (fresh check).
        Base();
        Write("tests/App.Tests/DbTest.cs", "namespace App.Tests;\npublic abstract class DbTest\n{\n    public void Setup() { }\n}\n");
        baseSha = Commit("base class");
        Write("tests/App.Tests/DbTest.cs", "namespace App.Tests;\npublic abstract class DbTest\n{\n    public void Setup() { Reset(); }\n}\n");
        var head = Commit("setup resets");
        var g = Graph(baseSha, f =>
        {
            f.Nodes.Add(new Node("Tests|T:App.Tests.DbTest", NodeKind.Type, "App.Tests.DbTest", "Tests", "tests/App.Tests/DbTest.cs", 2, 5, IsTest: true));
            f.Nodes.Add(new Node("Tests|T:App.Tests.TotalFixture", NodeKind.Type, "App.Tests.TotalFixture", "Tests", "tests/App.Tests/TotalFixture.cs", 1, 9, IsTest: true));
            f.Nodes.Add(new Node("Tests|T:App.Tests.Mid`1", NodeKind.Type, "App.Tests.Mid<T>", "Tests", "tests/App.Tests/Mid.cs", 1, 9, IsTest: true));
            f.Nodes.Add(new Node("Tests|T:App.Tests.CheckoutFixture", NodeKind.Type, "App.Tests.CheckoutFixture", "Tests", "tests/App.Tests/CheckoutFixture.cs", 1, 9, IsTest: true));
            f.Edges.Add(new Edge("Tests|T:App.Tests.TotalFixture", "Tests|T:App.Tests.DbTest", EdgeKind.Inherits, Label.Certain));
            f.Edges.Add(new Edge("Tests|T:App.Tests.Mid`1", "Tests|T:App.Tests.DbTest", EdgeKind.Inherits, Label.Certain));
            f.Edges.Add(new Edge("Tests|T:App.Tests.CheckoutFixture", "Tests|T:App.Tests.Mid`1", EdgeKind.Inherits, Label.Certain));   // two steps down
        });
        var pick = TestPick.Run(root, g, Coverage(), baseSha, head);
        Assert.Equal(["App.Tests.CheckoutFixture", "App.Tests.TotalFixture"], Classes(pick, "targeted"));
        Assert.Empty(pick["blindSpots"]!.AsArray());
        Assert.Empty(pick["rules"]!.AsArray());
    }

    [Fact]
    public void A_change_outside_every_method_of_a_measured_file_runs_the_classes_that_ran_it()
    {
        // A using line: no point of the graph's, but coverage measured the file (fresh check: it raised a blind spot).
        Base();
        Write("src/App/Orders.cs", "using System.Linq;\n" + Orders);
        var head = Commit("using");
        var pick = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, head);
        Assert.Equal(["App.Tests.CheckoutFixture", "App.Tests.TotalFixture"], Classes(pick, "targeted"));
        Assert.Empty(pick["blindSpots"]!.AsArray());
    }

    [Fact]
    public void A_test_named_for_migrations_and_a_binary_file_are_read_as_what_they_are()
    {
        Base();
        Write("tests/App.Tests/MigrationFixture.cs", "namespace App.Tests;\npublic class MigrationFixture { }\n");
        File.WriteAllBytes(Path.Combine(root, "src/App/logo.png"), [0x89, 0x50, 0x4E, 0x47, 0, 1, 2]);
        File.WriteAllBytes(Path.Combine(root, "src/App/data.bin"), [0, 1, 2, 3, 0, 255]);
        var head = Commit("test and binaries");
        var pick = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, head);
        Assert.Empty(pick["rules"]!.AsArray());   // a test about migrations is no migration
        Assert.Equal(["App.Tests.MigrationFixture"], Classes(pick, "targeted"));
        var files = pick["changed"]!.AsArray().Select(c => (string)c!["file"]!).ToList();
        Assert.Contains("src/App/data.bin", files);   // a binary change has no hunk, still seen
        Assert.Contains(pick["blindSpots"]!.AsArray(), b => (string)b!["at"]! == "src/App/data.bin");
        Assert.DoesNotContain(pick["blindSpots"]!.AsArray(), b => (string)b!["at"]! == "src/App/logo.png");
    }

    [Fact]
    public void A_changed_test_file_runs_its_own_classes_docs_raise_nothing_and_an_unknown_file_is_a_blind_spot()
    {
        Base();
        Write("tests/App.Tests/OrdersFixture.cs", "namespace App.Tests;\npublic class OrdersFixture { int x; }\npublic sealed class MoreFixture { }\n");
        Write("README.md", "# App, now with counts\n");
        var head = Commit("tests and docs");
        var pick = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, head);
        Assert.Equal(["App.Tests.MoreFixture", "App.Tests.OrdersFixture"], Classes(pick, "targeted"));
        Assert.Equal(1, (int)pick["level"]!);
        Assert.Empty(pick["blindSpots"]!.AsArray());

        Write("src/App/Strings.resx", "<root />\n");
        head = Commit("resources");
        pick = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, head);
        Assert.Contains("no test or graph reads", (string)pick["blindSpots"]![0]!["why"]!, StringComparison.Ordinal);
        Assert.True((bool)pick["raisedByBlindSpots"]!);
    }

    [Fact]
    public void The_working_tree_is_the_head_by_default_untracked_files_included()
    {
        Base();
        Write("src/App/Orders.cs", Orders.Replace("l.Price", "l.Price * l.Count", StringComparison.Ordinal));
        Write("src/App/New.cs", "namespace App;\npublic class New { }\n");
        var pick = TestPick.Run(root, Graph(baseSha), Coverage(), baseSha, null);
        Assert.Equal("working tree", (string)pick["head"]!);
        Assert.Empty(SchemaRegistry.Embedded.Validate("test-pick.v1.json", pick.ToJsonString()));
        Assert.Equal(["App.Tests.TotalFixture"], Classes(pick, "targeted"));
        Assert.Contains(pick["blindSpots"]!.AsArray(), b => ((string)b!["why"]!).Contains("new code file", StringComparison.Ordinal));
    }
}
