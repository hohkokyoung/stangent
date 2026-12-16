using System.Diagnostics;
using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Spec.Pages;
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

    /// <summary>D762: the PM ruled that checkout should work differently, so its test changes in the same pull request.</summary>
    [Fact]
    public void A_change_that_leaves_the_tests_of_something_ruled_different_as_they_were_is_said()
    {
        Base(ranked: false);
        var path = Path.Combine(root, "specs/fsd/doc/truth-map.json");
        var map = JsonNode.Parse(File.ReadAllText(path))!;
        var entry = map["sections"]![0]!["entries"]![0]!;
        (entry["state"], entry["ruling"], map["sections"]![0]!["sectionId"]) = ("conflict", "fsd-right", "S-0001");
        Write("specs/fsd/doc/truth-map.json", map.ToJsonString());
        baseSha = Commit("ruled");
        var repo = StangentRepo.Discover(root);
        Write("src/App/Orders.cs", Orders.Replace("1.1m", "1.2m", StringComparison.Ordinal));
        var left = Review(repo);
        Assert.Equal(("update", false), ((string)left["tests"]!["marked"]![0]!["kind"]!, (bool)left["tests"]!["marked"]![0]!["testsEdited"]!));
        Assert.Contains("⚠ **Tests need updating, and this change edits none of them:** Check out. The PM ruled that the app should do this instead: “Checkout adds 10% tax.”", PrReview.Markdown(left), StringComparison.Ordinal);
        Write("tests/App.Tests/OrdersFixture.cs", Fixture.Replace("[TestCase(100, 110)]", "[TestCase(100, 120)]", StringComparison.Ordinal));
        var both = Review(repo);
        Assert.True((bool)both["tests"]!["marked"]![0]!["testsEdited"]!);
        Assert.DoesNotContain("edits none of them", PrReview.Markdown(both), StringComparison.Ordinal);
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
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        // D573 changed this on purpose (the owner's "Yes, that plan"): the tool's own context sits in the closed box.
        Assert.True(At("### What changed") < At("### What could break"));
        Assert.True(At(PrReview.HowMade) < At("Runs in:"));
        Assert.True(At("### What could break") < At("### Tests"));
        Assert.True(At("### Tests") < At(PrReview.HowMade));
        // Where it runs: the flow by name, in words.
        Assert.Contains("the click **Check out**", md, StringComparison.Ordinal);
        // What could break: the code map's callers in one line, a guessed one marked.
        Assert.Contains("Code map: called directly from", md, StringComparison.Ordinal);
        Assert.Contains("(guessed)", md, StringComparison.Ordinal);
        Assert.Contains("Tests to run:", md, StringComparison.Ordinal);
        // The housekeeping is at the bottom: what Stangent couldn't do or isn't sure of.
        Assert.True(md.IndexOf("Unsure", StringComparison.Ordinal) > At(PrReview.HowMade));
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

    /// <summary>D609, the fork trial (Sonarr's PR #1): with no coverage, the review said "not known … links no test class" while
    /// `ci tests` ran 263 classes from the pick's <c>graphTests</c>, which the review's copy dropped. Both now read
    /// <see cref="TestPick.Runs"/>.</summary>
    [Fact]
    public void With_no_coverage_tests_to_run_names_the_classes_ci_runs()
    {
        var repo = Base();
        Write("src/App/Orders.cs", Orders.Replace("if (o == null) throw new ArgumentNullException();", "if (o is null) throw new ArgumentException(\"order\");", StringComparison.Ordinal));
        var graph = Graph(baseSha);
        graph.Fragments["App"].Edges.Add(new Edge("Tests|M:App.Tests.OrdersFixture.Gst_is_twenty_percent()", "App|M:App.Orders.Total(App.Order)", EdgeKind.Calls, Label.Certain));
        var r = PrReview.Run(repo, graph, baseSha, null);
        var ci = Stangent.Tickets.Ci.CiTests.PlanFor(TestPick.Run(root, graph, null, baseSha, null));
        Assert.Equal("some", ci.Run);
        Assert.Equal(["App.Tests.OrdersFixture"], ci.Classes);
        Assert.Contains("Tests|M:App.Tests.OrdersFixture.Gst_is_twenty_percent()", r["tests"]!["pick"]!["graphTests"]!.AsArray().Select(x => (string)x!));
        Assert.Contains("To run: 1 test class(es) the code map links to the change", PrReview.Markdown(r), StringComparison.Ordinal);
    }

    [Fact]
    public void Tests_to_run_says_what_ci_runs_when_coverage_cant_speak()
    {
        // No coverage, nothing linked, lines Stangent couldn't place: CI runs the whole suite (D606), and the review says so.
        var blind = new JsonObject
        {
            ["level"] = 2, ["raisedByBlindSpots"] = true, ["counts"] = new JsonObject { ["picked"] = 0, ["suite"] = 0 }, ["targeted"] = new JsonArray(),
            ["blindSpots"] = new JsonArray(new JsonObject { ["why"] = "a new code file the graph doesn't know yet (A.cs)", ["at"] = "src/A.cs" }),
        };
        Assert.Equal("all", Stangent.Tickets.Ci.CiTests.PlanFor(blind).Run);
        var text = PrReview.TestsToRun(blind, []);
        Assert.StartsWith("Tests to run: not known", text, StringComparison.Ordinal);
        Assert.Contains("CI runs all of them", text, StringComparison.Ordinal);
        // Coverage recorded, but none of it ran the change, and the code map reaches a class coverage never ran: CI runs it.
        var graphOnly = new JsonObject
        {
            ["level"] = 1, ["counts"] = new JsonObject { ["picked"] = 0, ["suite"] = 6258 }, ["targeted"] = new JsonArray(), ["blindSpots"] = new JsonArray(),
            ["graphTests"] = new JsonArray("Tests|M:App.Tests.NewFixture.Works()"),
        };
        Assert.StartsWith("Tests to run: 1 test class(es) the code map links to the change", PrReview.TestsToRun(graphOnly, []), StringComparison.Ordinal);
        graphOnly["counts"]!["picked"] = 9;
        graphOnly["targeted"] = new JsonArray("App.Tests.TotalFixture");
        Assert.Contains("9 of 6,258, the ones that run the changed code, and 1 more test class(es)", PrReview.TestsToRun(graphOnly, []), StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_coverage_and_no_test_class_linked_what_to_run_is_not_known_not_zero()
    {
        // D563 (1): "0 test class(es)" read as untested; it only means nothing is known.
        var pick = new JsonObject { ["level"] = 1, ["counts"] = new JsonObject { ["picked"] = 0, ["suite"] = 0 }, ["targeted"] = new JsonArray() };
        var none = PrReview.TestsToRun(pick, []);
        Assert.StartsWith("Tests to run: not known", none, StringComparison.Ordinal);
        Assert.DoesNotContain("0 test class", none, StringComparison.Ordinal);
        pick["targeted"] = new JsonArray("App.Tests.OrdersFixture");
        Assert.StartsWith("Tests to run: 1 test class(es) the code map links to the change", PrReview.TestsToRun(pick, []), StringComparison.Ordinal);
    }

    [Fact]
    public void An_out_of_date_input_says_which_parts_of_the_review_it_may_throw_off()
    {
        var repo = Base();
        Write("src/App/Orders.cs", Orders.Replace("1.1m", "1.2m", StringComparison.Ordinal));
        var md = PrReview.Markdown(PrReview.Run(repo, Graph("0123456789abcdef0123456789abcdef01234567"), baseSha, null));
        var notes = md[md.IndexOf(PrReview.HowMade, StringComparison.Ordinal)..];
        Assert.DoesNotContain("none of it is about the change", notes, StringComparison.Ordinal);
        // D565 (3) changed the wording on purpose: a map at a commit the repo doesn't have says so, and what it may throw off.
        Assert.Contains("⚠ Unsure: the code map was built at 0123456789, a commit this repo doesn't have", notes, StringComparison.Ordinal);
        Assert.Contains("who calls the changed code and which tests run it may be off", notes, StringComparison.Ordinal);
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
    [Fact]
    public void A_risk_citing_a_changed_line_of_a_critical_flow_is_marked_and_ranked_first()
    {
        // D563 (2): line 6 is the critical Check out flow's exit (and inside Total, on its main path); Other.cs is on no flow.
        var repo = Base();
        Git("checkout", "-q", "-b", "pr");
        Write("src/App/Orders.cs", Orders.Replace("if (o == null) throw new ArgumentNullException();", "if (o is null) throw new ArgumentException(\"order\");", StringComparison.Ordinal));
        Write("src/App/Other.cs", "namespace App;\npublic class Other { }\n");
        var head = Commit("pr");
        Git("checkout", "-q", baseSha);
        var options = new PrReview.Options(MaxCost: "1");
        PrReview.Run(repo, Graph(baseSha), baseSha, head, options);
        JsonObject Risk(string text, string cite) => new() { ["text"] = text, ["impact"] = "broken", ["who"] = "Shoppers see an error.", ["cites"] = new JsonArray(cite) };
        File.WriteAllText(Path.Combine(PrExplain.RunDir(root), "part-1", "output.json"), new JsonObject
        {
            ["changes"] = new JsonArray(new JsonObject { ["before"] = "A missing order threw.", ["after"] = "It throws another error.", ["cites"] = new JsonArray("src/App/Orders.cs:6") }),
            ["risks"] = new JsonArray(Risk("The new class may clash with another.", "src/App/Other.cs:2"), Risk("Callers catching the old error miss the new one.", "src/App/Orders.cs:6")),
        }.ToJsonString());
        Assert.Equal("checked", (string)PrExplain.Check(repo, new Usage("claude-sonnet-5-5", 1, 1000, 100, 0, 0, 0.02, 1000))["run"]!);

        var r = PrReview.Run(repo, Graph(baseSha), baseSha, head, options);
        var risks = r["explain"]!["risks"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.False((bool)risks.Single(k => ((string)k["text"]!).StartsWith("The new class", StringComparison.Ordinal))["onCriticalFlow"]!);
        Assert.True((bool)risks.Single(k => ((string)k["text"]!).StartsWith("Callers catching", StringComparison.Ordinal))["onCriticalFlow"]!);
        var md = PrReview.Markdown(r);
        Assert.True(md.IndexOf("Callers catching", StringComparison.Ordinal) < md.IndexOf("The new class", StringComparison.Ordinal));
        // D569 changed this test on purpose (the owner's "Yes, build it"): the review as tables, a short top line.
        Assert.Contains("Callers catching the old error miss the new one. (on a flow the PM ranked critical) |", md, StringComparison.Ordinal);
    }

    [Fact]
    public void A_review_of_the_same_change_keeps_the_AI_sections_its_posted_summary_holds_and_prepares_no_AI_step()
    {
        // D581 (2), bar 1 (e): GitHub's Re-run on the same push, or a re-review after another PR merged: the change from the
        // merge base is the same, so the AI sections read back from the posted summary are kept and nothing is spent.
        var repo = Base();
        Git("checkout", "-q", "-b", "pr");
        Write("src/App/Other.cs", "namespace App;\npublic class Other { }\n");
        var head = Commit("pr");
        Git("checkout", "-q", baseSha);
        var key = (string)PrReview.Run(repo, Graph(baseSha), baseSha, head)["changeKey"]!;
        var kept = new JsonObject
        {
            ["key"] = key, ["head"] = head,
            ["explain"] = new JsonObject
            {
                ["explained"] = true, ["cap"] = 1,
                ["changes"] = new JsonArray(new JsonObject { ["before"] = "No Other class.", ["after"] = "An Other class.", ["cites"] = new JsonArray("src/App/Other.cs:2") }),
                ["risks"] = new JsonArray(),
            },
            ["standards"] = new JsonObject { ["checked"] = true, ["cap"] = 1 },
            ["standardsComments"] = new JsonArray(new JsonObject { ["kind"] = PrStandards.Kind, ["at"] = "src/App/Other.cs:2", ["body"] = "Rule X.", ["key"] = "standards:abc" }),
        };
        var r = PrReview.Run(repo, Graph(baseSha), baseSha, head, new PrReview.Options(MaxCost: "1", Kept: kept));
        Assert.Null(r["next"]);
        Assert.NotNull(r["kept"]);
        Assert.Equal("An Other class.", (string)r["explain"]!["changes"]![0]!["after"]!);
        Assert.Contains(r["lineComments"]!.AsArray(), c => (string?)c!["key"] == "standards:abc");
        Assert.False(Directory.Exists(PrExplain.RunDir(root)));   // nothing prepared, nothing paid
        Assert.Contains("An Other class.", PrReview.Markdown(r), StringComparison.Ordinal);
        // The whole chain: the summary as posted carries them, read back they give the same review, and the same summary
        // again, so a Re-run leaves it "unchanged".
        var pull = new PrPost.Pull("o/r", 12, head, baseSha, "main", "https://github.com/o/r/pull/12");
        var body = PrPost.SummaryBody(r, new PrPost.Plan([], [], []), pull, 0);
        var again = PrReview.Run(repo, Graph(baseSha), baseSha, head, new PrReview.Options(MaxCost: "1", Kept: PrKept.Read(body)));
        Assert.Null(again["next"]);
        Assert.Equal(r["explain"]!.ToJsonString(), again["explain"]!.ToJsonString());
        Assert.Equal(body, PrPost.SummaryBody(again, new PrPost.Plan([], [], []), pull, 0));
        // The same change pushed as another commit (a rebase onto the same base, an amended message): the same key.
        Git("checkout", "-q", "-b", "pr2", baseSha);
        Write("src/App/Other.cs", "namespace App;\npublic class Other { }\n");
        var head2 = Commit("pr, amended");
        Git("checkout", "-q", baseSha);
        Assert.NotEqual(head, head2);
        Assert.Equal(key, (string)PrReview.Run(repo, Graph(baseSha), baseSha, head2)["changeKey"]!);
        // Free only (a re-review after a merge with nothing kept): no AI step, whatever the cap says.
        var free = PrReview.Run(repo, Graph(baseSha), baseSha, head, new PrReview.Options(MaxCost: "1", FreeOnly: true));
        Assert.Null(free["next"]);
        // D606: the free review says why no AI ran, not "no cost limit set".
        Assert.Contains("the free review: no AI step", free.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("no cost limit set", free.ToJsonString(), StringComparison.Ordinal);
        // A new push changes the PR's code: another key, so the AI step is prepared again.
        kept["key"] = "0000000000000000";
        var paid = PrReview.Run(repo, Graph(baseSha), baseSha, head, new PrReview.Options(MaxCost: "1", Kept: kept));
        Assert.NotNull(paid["next"]);
        Assert.Null(paid["kept"]);
    }

    [Fact]
    public void The_test_files_the_change_adds_or_edits_are_listed_and_nothing_else()
    {
        // D563 (1): "Tests added" is a fact from the diff: code files that are tests, by the code map or by their path.
        var repo = Base();
        Git("checkout", "-q", "-b", "pr");
        Write("tests/App.Tests/OrdersFixture.cs", Fixture.Replace("[TestCase(200, 220)]", "[TestCase(200, 240)]", StringComparison.Ordinal));
        Write("tests/App.Tests/NewFixture.cs", "namespace App.Tests;\npublic class NewFixture { }\n");
        Write("tests/App.Tests/cases.json", "{ \"rate\": 0.3 }\n");
        Write("src/App/Orders.cs", Orders.Replace("1.1m", "1.2m", StringComparison.Ordinal));
        var head = Commit("pr");
        Git("checkout", "-q", baseSha);
        Assert.Equal(["tests/App.Tests/NewFixture.cs", "tests/App.Tests/OrdersFixture.cs"], Review(repo, head)["tests"]!["testFiles"]!.AsArray().Select(f => (string)f!));

        Write("src/App/Orders.cs", Orders.Replace("1.1m", "1.2m", StringComparison.Ordinal));
        var none = Review(repo);
        Assert.Empty(none["tests"]!["testFiles"]!.AsArray());
        Assert.Contains("Added: none", PrReview.Markdown(none), StringComparison.Ordinal);
    }
    // ---- which cites are on a critical flow's changed lines (D563 (2); the fresh check's findings) ----------------------

    /// <summary>A critical flow whose step runs P (a.cs 10–20, base numbering) and whose one exit has a condition at a.cs:30.</summary>
    static (List<PrReview.Touched> Flows, List<PrReview.Point> Points) CriticalFlow(params int[] changedExitLines)
    {
        var p = new PrReview.Point(new Node("P", NodeKind.Method, "A.P", "A", "a.cs", 10, 20), new HashSet<int>());
        var exit = new PrReview.FlowIndex.Exit(1, "a.cs:31", ["a.cs:30"]);
        var flow = new PrReview.FlowIndex.Flow("f", "F", "click", "s", null, "a.cs:12", [("a.cs:12", "P")], [exit], []);
        return ([new PrReview.Touched(flow, true, changedExitLines.Length > 0 ? [exit] : [], null)], [p]);
    }

    static bool On(TestPick.Change change, string cite, bool exitChanged = false)
    {
        var (flows, points) = CriticalFlow(exitChanged ? [30] : []);
        return PrReview.OnCritical(cite, change, PrReview.CriticalLines(flows, change, points));
    }

    [Fact]
    public void A_cite_is_read_on_the_side_the_change_shows_it()
    {
        // Fourteen lines added after base line 5 (head 6–19), then base 18–19 inside P replaced by head 32–33.
        var change = new TestPick.Change("b", "h", [
            new TestPick.Hunk("a.cs", 5, 0, "a.cs", 6, 14, [.. Enumerable.Repeat("x", 14)], [.. Enumerable.Repeat('+', 14)]),
            new TestPick.Hunk("a.cs", 18, 2, "a.cs", 32, 2, ["o1", "o2", "n1", "n2"], ['-', '-', '+', '+']),
        ], ["a.cs"]);
        Assert.True(On(change, "a.cs:32"));    // the head side of P's replaced lines
        // An added line outside P whose number is also a replaced base line of P: read on the head side, as the change shows it.
        Assert.False(On(change, "a.cs:18"));
        Assert.False(On(change, "a.cs:12"));
    }

    [Fact]
    public void A_deleted_line_of_a_critical_method_is_on_its_flow()
    {
        var change = new TestPick.Change("b", "h", [new TestPick.Hunk("a.cs", 14, 2, "a.cs", 13, 0, ["o1", "o2"], ['-', '-'])], ["a.cs"]);
        Assert.True(On(change, "a.cs:14"));
        Assert.True(On(change, "a.cs:15"));
    }

    [Fact]
    public void Lines_added_after_a_critical_method_ends_are_not_on_its_flow_but_inside_it_they_are()
    {
        var after = new TestPick.Change("b", "h", [new TestPick.Hunk("a.cs", 20, 0, "a.cs", 21, 5, [.. Enumerable.Repeat("x", 5)], [.. Enumerable.Repeat('+', 5)])], ["a.cs"]);
        Assert.False(On(after, "a.cs:22"));
        var inside = new TestPick.Change("b", "h", [new TestPick.Hunk("a.cs", 15, 0, "a.cs", 16, 2, ["x", "y"], ['+', '+'])], ["a.cs"]);
        Assert.True(On(inside, "a.cs:16"));
    }

    [Fact]
    public void A_changed_exit_condition_of_a_critical_flow_is_on_it()
    {
        var change = new TestPick.Change("b", "h", [new TestPick.Hunk("a.cs", 30, 1, "a.cs", 30, 1, ["o", "n"], ['-', '+'])], ["a.cs"]);
        Assert.True(On(change, "a.cs:30", exitChanged: true));
        Assert.False(On(change, "a.cs:30"));   // the same line, the exit not among the flow's changed ones
    }
}
