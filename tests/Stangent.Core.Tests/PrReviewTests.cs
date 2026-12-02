using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>Phase 6 layer 1 (D539–D545): the PR review built by code: what a change touches, its impact, the tests' ⚠ on a
/// changed critical path no test checks, the four flags on changed test expectations, and the fix agent's trailer.</summary>
public class PrReviewTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("stangent-prreview-").FullName;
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
                if (o == null) throw new ArgumentNullException();
                return o.Lines.Sum(l => l.Price);
            }

            public decimal Checkout(Order o)
            {
                return Total(o) * 1.1m;
            }
        }
        """;

    const string Fixture = """
        namespace App.Tests;
        public class OrdersFixture
        {
            [TestCase(100, 110)]
            [TestCase(200, 220)]
            public void Checkout_adds_tax(int net, int gross)
            {
                Assert.AreEqual(gross, new Orders().Checkout(Order(net)));
            }

            [Test]
            public void Gst_is_twenty_percent()
            {
                var expected = 0.20m;
                var rate = Tax.Rate();
                Assert.AreEqual(expected, rate);
            }

            [Test]
            public void Total_of_nothing_is_zero()
            {
                Assert.AreEqual(0m, new Orders().Total(new Order()));
                Assert.IsNotNull(new Orders());
            }

            private void VerifyTotal(int n)
            {
                Assert.AreEqual(n, 0);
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

    StangentRepo Base(bool ranked = true)
    {
        Git("init", "-q");
        Write("stangent.yaml", "version: 1\n");
        Write("src/App/Orders.cs", Orders);
        Write("tests/App.Tests/OrdersFixture.cs", Fixture);
        Write("tests/App.Tests/cases.json", "{ \"rate\": 0.2 }\n");
        Flows(ranked);
        baseSha = Commit("base");
        return StangentRepo.Discover(root);
    }

    /// <summary>One area, Orders, with a checkout flow: its main path runs Total and Checkout; its exit (Total's throw) has no
    /// test; its main path runs only. Ranked critical when <paramref name="ranked"/>.</summary>
    void Flows(bool ranked)
    {
        Write("specs/areas.yaml", "areas:\n- name: 'Orders'\n");
        var flow = new JsonObject
        {
            ["id"] = "click-checkout", ["name"] = "Check out", ["kind"] = "click",
            ["start"] = new JsonObject { ["at"] = "src/App/Orders.cs:10", ["point"] = "App|M:App.Orders.Checkout(App.Order)" },
            ["steps"] = new JsonArray(new JsonObject { ["n"] = 1, ["at"] = "src/App/Orders.cs:12", ["point"] = "App|M:App.Orders.Total(App.Order)", ["kind"] = "call", ["what"] = "calls Total" },
                new JsonObject { ["n"] = 2, ["at"] = "src/App/Orders.cs:7", ["kind"] = "call", ["what"] = "sums" }),
            ["exits"] = new JsonArray(new JsonObject { ["at"] = "src/App/Orders.cs:6", ["kind"] = "throw", ["what"] = "throws ArgumentNullException", ["code"] = "throw new ArgumentNullException();",
                ["conditions"] = new JsonArray(new JsonObject { ["at"] = "src/App/Orders.cs:6", ["code"] = "o == null", ["kind"] = "if" }) }),
            ["scenarios"] = new JsonArray(
                new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = new JsonObject { ["measured"] = true, ["count"] = 1, ["classes"] = new JsonArray("App.Tests.OrdersFixture"), ["checks"] = new JsonArray() } },
                new JsonObject { ["name"] = "no order", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = new JsonObject { ["measured"] = true, ["count"] = 0, ["classes"] = new JsonArray(), ["checks"] = new JsonArray() } }),
        };
        Write("specs/areas/orders/click-checkout.json", flow.ToJsonString());
        Write("specs/flows/index.json", new JsonObject
        {
            ["flows"] = new JsonArray(new JsonObject { ["id"] = "click-checkout", ["file"] = "specs/areas/orders/click-checkout.json", ["kind"] = "click", ["links"] = new JsonArray() }),
        }.ToJsonString());
        if (ranked) Write("specs/tests/answers.yaml", "areas:\n  Orders: critical\n");
        Write("specs/fsd/doc/truth-map.json", new JsonObject
        {
            ["doc"] = "doc",
            ["sections"] = new JsonArray(new JsonObject
            {
                ["entries"] = new JsonArray(new JsonObject
                {
                    ["key"] = new JsonObject { ["section"] = "S-0001", ["quote"] = "Checkout adds 10% tax." }, ["ruling"] = "code-right", ["standing"] = "ruled",
                    ["link"] = new JsonObject { ["kind"] = "flow", ["id"] = "click-checkout", ["title"] = "Check out" },
                }),
            }),
            ["undocumented"] = new JsonArray(),
        }.ToJsonString());
    }

    static CodeGraph Graph(string commit)
    {
        var f = new ProjectFragment { ProjectId = "App", Fingerprint = "x" };
        f.Nodes.Add(new Node("App|T:App.Orders", NodeKind.Type, "App.Orders", "App", "src/App/Orders.cs", 2, 15));
        f.Nodes.Add(new Node("App|M:App.Orders.Total(App.Order)", NodeKind.Method, "App.Orders.Total", "App", "src/App/Orders.cs", 4, 8));
        f.Nodes.Add(new Node("App|M:App.Orders.Checkout(App.Order)", NodeKind.Method, "App.Orders.Checkout", "App", "src/App/Orders.cs", 10, 13));
        f.Nodes.Add(new Node("App|M:App.Api.Post()", NodeKind.Method, "App.Api.Post", "App", "src/App/Api.cs", 3, 6));
        f.Nodes.Add(new Node("Tests|M:App.Tests.OrdersFixture.Checkout_adds_tax(System.Int32,System.Int32)", NodeKind.Method, "App.Tests.OrdersFixture.Checkout_adds_tax", "Tests", "tests/App.Tests/OrdersFixture.cs", 6, 9, IsTest: true));
        f.Nodes.Add(new Node("Tests|M:App.Tests.OrdersFixture.Gst_is_twenty_percent()", NodeKind.Method, "App.Tests.OrdersFixture.Gst_is_twenty_percent", "Tests", "tests/App.Tests/OrdersFixture.cs", 12, 17, IsTest: true));
        f.Nodes.Add(new Node("Tests|M:App.Tests.OrdersFixture.Total_of_nothing_is_zero()", NodeKind.Method, "App.Tests.OrdersFixture.Total_of_nothing_is_zero", "Tests", "tests/App.Tests/OrdersFixture.cs", 20, 24, IsTest: true));
        // The graph marks a test class's helper as test code too (bar 1 (b)).
        f.Nodes.Add(new Node("Tests|M:App.Tests.OrdersFixture.VerifyTotal(System.Int32)", NodeKind.Method, "App.Tests.OrdersFixture.VerifyTotal", "Tests", "tests/App.Tests/OrdersFixture.cs", 26, 29, IsTest: true));
        f.Edges.Add(new Edge("App|M:App.Orders.Checkout(App.Order)", "App|M:App.Orders.Total(App.Order)", EdgeKind.Calls, Label.Certain));
        f.Edges.Add(new Edge("App|M:App.Api.Post()", "App|M:App.Orders.Total(App.Order)", EdgeKind.Calls, Label.Guessed));
        // A caller through an interface: proven to call IOrders.Total, which may reach another implementation (bar 1 (c)).
        f.Nodes.Add(new Node("App|M:App.IOrders.Total(App.Order)", NodeKind.Method, "App.IOrders.Total", "App", "src/App/IOrders.cs", 3, 3));
        f.Nodes.Add(new Node("App|M:App.Web.Show()", NodeKind.Method, "App.Web.Show", "App", "src/App/Web.cs", 5, 9));
        f.Edges.Add(new Edge("App|M:App.IOrders.Total(App.Order)", "App|M:App.Orders.Total(App.Order)", EdgeKind.DispatchesTo, Label.Certain));
        f.Edges.Add(new Edge("App|M:App.Web.Show()", "App|M:App.IOrders.Total(App.Order)", EdgeKind.Calls, Label.Certain));
        var g = new CodeGraph { Commit = commit };
        g.Fragments["App"] = f;
        return g;
    }

    JsonObject Review(StangentRepo repo, string? head = null) => PrReview.Run(repo, Graph(baseSha), baseSha, head);

    static List<string> Kinds(JsonObject r) => [.. r["testChanges"]!.AsArray().Select(f => (string)f!["kind"]!)];

    [Fact]
    public void A_change_to_a_critical_flows_untested_exit_warns_and_names_its_area_callers_and_ruling()
    {
        var repo = Base();
        Write("src/App/Orders.cs", Orders.Replace("if (o == null) throw new ArgumentNullException();", "if (o is null) throw new ArgumentException(\"order\");", StringComparison.Ordinal));
        var r = Review(repo);
        var flows = r["touches"]!["areas"]![0]!["flows"]!.AsArray();
        Assert.Equal("Orders", (string)r["touches"]!["areas"]![0]!["area"]!);
        Assert.Equal("critical", (string)flows[0]!["rank"]!);
        var warnings = r["tests"]!["warnings"]!.AsArray();
        // The exit's line changed (❌ no test) and Total, on the main path, changed (runs only): both warn.
        Assert.Equal(["throws ArgumentNullException", "main path"], warnings.Select(w => (string)w!["path"]!).Order().Reverse());
        Assert.Contains(r["lineComments"]!.AsArray(), c => (string)c!["kind"]! == "untested-critical" && (string)c["at"]! == "src/App/Orders.cs:6");
        // Impact: Checkout calls Total but is on the same flow and unchanged: listed ✅; Api.Post's guessed call 🟡, on no flow.
        var deps = r["impact"]!["dependents"]!.AsArray();
        Assert.Contains(deps, d => (string)d!["name"]! == "App.Orders.Checkout" && (string)d["mark"]! == "✅" && (string)d["area"]! == "Orders");
        Assert.Contains(deps, d => (string)d!["name"]! == "App.Api.Post" && (string)d["mark"]! == "🟡" && (string)d["area"]! == "on no flow");
        Assert.Contains(deps, d => (string)d!["name"]! == "App.Web.Show" && (string)d["mark"]! == "🟡" && ((string)d["calls"]!).Contains("through IOrders.Total", StringComparison.Ordinal));
        Assert.Contains(r["impact"]!["unsure"]!.AsArray(), u => ((string)u!["name"]!).EndsWith("Total", StringComparison.Ordinal));
        Assert.Equal("Checkout adds 10% tax.", (string)r["impact"]!["rulings"]!["items"]![0]!["quote"]!);
        var md = PrReview.Markdown(r);
        Assert.Contains("⚠ **Critical behaviour changed with no real test:** Orders › Check out", md, StringComparison.Ordinal);
    }

    [Fact]
    public void The_review_reads_in_plain_words_what_changed_first_and_setup_notes_last()
    {
        // D560, D561 (4): a reader who doesn't know Stangent's own words can follow it.
        var repo = Base();
        Write("src/App/Orders.cs", Orders.Replace("if (o == null) throw new ArgumentNullException();", "if (o is null) throw new ArgumentException(\"order\");", StringComparison.Ordinal));
        var r = Review(repo);
        var md = PrReview.Markdown(r);
        int At(string heading)
        {
            var i = md.IndexOf(heading, StringComparison.Ordinal);
            Assert.True(i >= 0, $"no {heading} in:\n{md}");
            return i;
        }
        Assert.True(At("### What changed") < At("### Where it runs"));
        Assert.True(At("### Where it runs") < At("### What could break"));
        Assert.True(At("### What could break") < At("### Tests"));
        Assert.True(At("### Tests") < At("### Setup notes"));
        // Where it runs: the flow by name, in words.
        Assert.Contains("the click **Check out**", md, StringComparison.Ordinal);
        // What could break: sentences, each tagged with where it comes from.
        Assert.Contains("3 places outside this change call the changed code", md, StringComparison.Ordinal);
        Assert.Contains("*(code map, proven link)*", md, StringComparison.Ordinal);
        Assert.Contains("*(code map, guessed link)*", md, StringComparison.Ordinal);
        Assert.Contains("Tests to run:", md, StringComparison.Ordinal);
        // The housekeeping is at the bottom: what Stangent couldn't do or isn't sure of.
        Assert.True(md.IndexOf("Unsure", StringComparison.Ordinal) > At("### Setup notes"));
        // No internal words in anything posted: the summary or a line comment.
        var posted = new[] { md }.Concat(r["lineComments"]!.AsArray().Select(c => (string)c!["body"]!)).ToList();
        foreach (var text in posted)
        {
            Assert.DoesNotMatch(@"\bD\d{2,4}\b", text);
            foreach (var word in new[] { "level 1", "level 2", "level 3", "blind spot", "point(s)", "Phase 7", "area(s)" })
                Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    static JsonObject Pick(int picked, bool raised, params string[] blindSpots) => new()
    {
        ["level"] = raised ? 2 : 1, ["raisedByBlindSpots"] = raised,
        ["counts"] = new JsonObject { ["picked"] = picked, ["suite"] = 6258 },
        ["blindSpots"] = new JsonArray([.. blindSpots.Select(b => (JsonNode)new JsonObject { ["why"] = b, ["at"] = "src/A.cs" })]),
    };

    [Fact]
    public void Tests_to_run_says_not_known_when_the_map_is_out_of_date_for_the_changed_files()
    {
        // Bar 4's retry (D561): "0 of 6,258 … more than usual" read as no test covering the change; it meant the code map
        // and coverage, made at a later commit, couldn't tie any test to files changed since.
        var stale = PrReview.TestsToRun(Pick(0, true, "the graph was built at another commit and this file changed since (A.cs)"), []);
        Assert.StartsWith("Tests to run: not known", stale, StringComparison.Ordinal);
        Assert.Contains("made at another commit", stale, StringComparison.Ordinal);
        Assert.DoesNotContain("0 of", stale, StringComparison.Ordinal);
        Assert.DoesNotContain("more than usual", stale, StringComparison.Ordinal);
        // The review's own inputs out of date, with no blind spot named: still not known.
        Assert.StartsWith("Tests to run: not known", PrReview.TestsToRun(Pick(0, false), [JsonValue.Create("coverage was recorded at abc, not the base def")]), StringComparison.Ordinal);
        // Up to date and nothing found: said as a fact, plainly.
        Assert.StartsWith("Tests to run: none. No test in the suite runs the changed code", PrReview.TestsToRun(Pick(0, false), []), StringComparison.Ordinal);
        Assert.StartsWith("Tests to run: 9 of 6,258", PrReview.TestsToRun(Pick(9, false), []), StringComparison.Ordinal);
    }

    [Fact]
    public void An_out_of_date_input_says_which_parts_of_the_review_it_may_throw_off()
    {
        var repo = Base();
        Write("src/App/Orders.cs", Orders.Replace("1.1m", "1.2m", StringComparison.Ordinal));
        var md = PrReview.Markdown(PrReview.Run(repo, Graph("0123456789abcdef0123456789abcdef01234567"), baseSha, null));
        var notes = md[md.IndexOf("### Setup notes", StringComparison.Ordinal)..];
        Assert.DoesNotContain("none of it is about the change", notes, StringComparison.Ordinal);
        Assert.Contains("⚠ Unsure: the code map was built at 0123456789, not at this change's base", notes, StringComparison.Ordinal);
        Assert.Contains("who calls the changed code, where its values go and which tests run it may be off", notes, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_rankings_nothing_warns_and_the_review_says_so()
    {
        var repo = Base(ranked: false);
        Write("src/App/Orders.cs", Orders.Replace("1.1m", "1.2m", StringComparison.Ordinal));
        var r = Review(repo);
        Assert.Empty(r["tests"]!["warnings"]!.AsArray());
        Assert.StartsWith("not ranked", (string)r["tests"]!["notRanked"]!, StringComparison.Ordinal);
        Assert.Contains("the PM ranks", PrReview.Markdown(r), StringComparison.Ordinal);
    }

    [Fact]
    public void A_changed_assert_data_row_and_value_an_assert_reads_are_flagged_with_old_and_new()
    {
        var repo = Base();
        Write("tests/App.Tests/OrdersFixture.cs", Fixture
            .Replace("[TestCase(200, 220)]", "[TestCase(200, 240)]", StringComparison.Ordinal)
            .Replace("var expected = 0.20m;", "var expected = 0.30m;", StringComparison.Ordinal)
            .Replace("Assert.AreEqual(0m, new Orders()", "Assert.AreEqual(1m, new Orders()", StringComparison.Ordinal));
        var r = Review(repo);
        Assert.Equal(["assert-changed", "data-row-changed", "expected-changed"], Kinds(r).Order(StringComparer.Ordinal));
        var gst = r["testChanges"]!.AsArray().Single(f => (string)f!["kind"]! == "expected-changed")!;
        Assert.Equal("var expected = 0.20m;", (string)gst["old"]!);
        Assert.Equal("var expected = 0.30m;", (string)gst["new"]!);
        Assert.Equal("tests/App.Tests/OrdersFixture.cs:14", (string)gst["at"]!);
        // D561 (4) took the decision number out of the posted words on purpose.
        Assert.Contains(r["lineComments"]!.AsArray(), c => ((string)c!["body"]!).Contains("Confirm the test was wrong, not the code.", StringComparison.Ordinal));
    }

    [Fact]
    public void A_deleted_assert_a_deleted_test_and_a_new_skip_are_flagged()
    {
        var repo = Base();
        var text = Fixture
            .Replace("        Assert.IsNotNull(new Orders());\n", "", StringComparison.Ordinal)
            .Replace("    [Test]\n    public void Gst_is_twenty_percent()", "    [Test]\n    [Ignore(\"flaky\")]\n    public void Gst_is_twenty_percent()", StringComparison.Ordinal);
        var start = text.IndexOf("    [TestCase(100, 110)]", StringComparison.Ordinal);
        var end = text.IndexOf("    [Test]", start, StringComparison.Ordinal);
        text = text[..start] + text[end..];
        Write("tests/App.Tests/OrdersFixture.cs", text);
        var r = Review(repo);
        var kinds = Kinds(r);
        Assert.Contains("assert-deleted", kinds);
        Assert.Contains("skipped", kinds);
        Assert.Contains("test-deleted", kinds);
        Assert.Contains(r["testChanges"]!.AsArray(), f => (string)f!["kind"]! == "test-deleted" && (string)f["old"]! == "Checkout_adds_tax");
        // The deleted test's own assert and data rows go with it: one flag, not one per line.
        Assert.Single(r["testChanges"]!.AsArray(), f => (string)f!["kind"]! == "assert-deleted");
        Assert.DoesNotContain("data-row-deleted", kinds);
    }

    [Fact]
    public void A_new_test_a_renamed_variable_and_spacing_are_not_flagged_but_a_data_file_may_be_read()
    {
        var repo = Base();
        Write("tests/App.Tests/OrdersFixture.cs", Fixture
            .Replace("var rate = Tax.Rate();", "var actual = Tax.Rate();", StringComparison.Ordinal)
            .Replace("Assert.AreEqual(expected, rate);", "Assert.AreEqual(expected,  actual );", StringComparison.Ordinal)
            .Replace("Assert.AreEqual(gross, new", "Assert.AreEqual( gross, new", StringComparison.Ordinal));
        Write("tests/App.Tests/NewFixture.cs", "namespace App.Tests;\npublic class NewFixture { [Test] public void X() { Assert.AreEqual(1, 2); } }\n");
        Write("tests/App.Tests/cases.json", "{ \"rate\": 0.3 }\n");
        var r = Review(repo);
        // The renamed assert reads differently, so it is a changed assert: a senior sees it; spacing alone isn't.
        Assert.Equal(["assert-changed", "may-read"], Kinds(r).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(r["testChanges"]!.AsArray(), f => ((string)f!["file"]!).EndsWith("NewFixture.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void A_deleted_helper_and_a_changed_helper_declaration_are_not_test_changes()
    {
        var repo = Base();
        Write("tests/App.Tests/OrdersFixture.cs", Fixture.Replace("private void VerifyTotal(int n)", "private void VerifyTotal(long n)", StringComparison.Ordinal));
        Assert.Empty(Kinds(Review(repo)));
        var start = Fixture.IndexOf("\n    private void VerifyTotal", StringComparison.Ordinal);
        var end = Fixture.IndexOf("    }\n", Fixture.IndexOf("Assert.AreEqual(n, 0);", StringComparison.Ordinal), StringComparison.Ordinal) + 6;
        Write("tests/App.Tests/OrdersFixture.cs", Fixture[..start] + "\n" + Fixture[end..]);
        // Its assert goes with it, an assert-deleted the senior still sees; no test was deleted.
        Assert.DoesNotContain("test-deleted", Kinds(Review(repo)));
    }

    [Fact]
    public void A_base_that_moved_on_since_the_branch_left_it_isnt_read_as_the_change()
    {
        // D555 (6): as GitHub's PR diff, the change is from the merge base; the base's own later commit isn't shown undone.
        Base();
        Git("checkout", "-q", "-b", "feature");
        Write("tests/App.Tests/OrdersFixture.cs", Fixture.Replace("[TestCase(200, 220)]", "[TestCase(200, 240)]", StringComparison.Ordinal));
        var head = Commit("feature");
        Git("checkout", "-q", "--detach", baseSha);
        Write("src/App/Other.cs", "namespace App;\npublic class Other { }\n");
        var moved = Commit("main moves on");
        var r = PrReview.Run(StangentRepo.Discover(root), Graph(baseSha), moved, head);
        Assert.Equal(baseSha, (string)r["base"]!);
        Assert.Equal(["tests/App.Tests/OrdersFixture.cs"], r["files"]!.AsArray().Select(f => (string)f!));
        Assert.Equal(["data-row-changed"], Kinds(r));
    }

    [Fact]
    public void A_line_on_the_base_moves_to_the_heads_numbering()
    {
        var change = new TestPick.Change("b", "h", [
            new TestPick.Hunk("a.cs", 3, 0, "a.cs", 4, 2, ["x", "y"], ['+', '+']),
            new TestPick.Hunk("a.cs", 10, 1, "a.cs", 13, 1, ["old", "new"], ['-', '+']),
            new TestPick.Hunk("a.cs", 20, 2, "a.cs", 22, 0, ["p", "q"], ['-', '-']),
        ], ["a.cs"]);
        Assert.Equal("a.cs:2", PrReview.NewSide(change, "a.cs:2"));
        Assert.Equal("a.cs:7", PrReview.NewSide(change, "a.cs:5"));
        Assert.Equal("a.cs:13", PrReview.NewSide(change, "a.cs:10"));
        Assert.Null(PrReview.NewSide(change, "a.cs:21"));
        Assert.Equal("a.cs:30", PrReview.NewSide(change, "a.cs:30"));   // +2 above, −2 above
    }

    [Fact]
    public void A_commit_with_the_fix_agents_trailer_is_named_and_its_missing_report_said()
    {
        var repo = Base();
        Write("src/App/Orders.cs", Orders.Replace("1.1m", "1.2m", StringComparison.Ordinal));
        var head = Commit($"fix: tax\n\nEdited by stangent-fixer.\n\n{Stangent.Tickets.Fix.FixLoop.Trailer}: SONB-7");
        var r = Review(repo, head);
        var run = r["fixRuns"]!.AsArray().Single()!;
        Assert.Equal("SONB-7", (string)run["key"]!);
        Assert.Equal("missing", (string)run["report"]!);
        Assert.Contains("fix agent's report not available here", PrReview.Markdown(r), StringComparison.Ordinal);
    }
}
