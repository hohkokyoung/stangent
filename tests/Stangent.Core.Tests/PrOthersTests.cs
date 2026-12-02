using System.Text.Json.Nodes;
using Stangent.Graph;
using Stangent.Tickets.Review;

namespace Stangent.Core.Tests;

/// <summary>D564 (2), D566: other open PRs that change the same code as this one, code that calls it or code it calls, from the
/// map and their diffs; named only in this PR's review, never posted on theirs; free.</summary>
public class PrOthersTests
{
    const string Total = "App|M:App.Orders.Total(App.Order)";
    const string Checkout = "App|M:App.Orders.Checkout(App.Order)";
    const string Sum = "App|M:App.Lines.Sum()";

    /// <summary>Orders.Total (lines 4–8) calls Lines.Sum (3–6); Orders.Checkout (10–13) calls Total; Api.Post (3–6) calls nothing
    /// changed.</summary>
    static CodeGraph Graph()
    {
        var f = new ProjectFragment { ProjectId = "App", Fingerprint = "x" };
        f.Nodes.Add(new Node("App|T:App.Orders", NodeKind.Type, "App.Orders", "App", "src/App/Orders.cs", 2, 15));
        f.Nodes.Add(new Node(Total, NodeKind.Method, "App.Orders.Total", "App", "src/App/Orders.cs", 4, 8));
        f.Nodes.Add(new Node(Checkout, NodeKind.Method, "App.Orders.Checkout", "App", "src/App/Orders.cs", 10, 13));
        f.Nodes.Add(new Node(Sum, NodeKind.Method, "App.Lines.Sum", "App", "src/App/Lines.cs", 3, 6));
        f.Nodes.Add(new Node("App|M:App.Api.Post()", NodeKind.Method, "App.Api.Post", "App", "src/App/Api.cs", 3, 6));
        f.Edges.Add(new Edge(Checkout, Total, EdgeKind.Calls, Label.Certain));
        f.Edges.Add(new Edge(Total, Sum, EdgeKind.Calls, Label.Certain));
        var g = new CodeGraph { Commit = "c" };
        g.Fragments["App"] = f;
        return g;
    }

    static IReadOnlyList<PrReview.Point> Ours(CodeGraph g) =>
        [new(g.AllNodes.Single(n => n.Id == Total), new HashSet<int> { 6 })];

    static PrOthers.Other Pr(int n, string file, string patch, bool draft = false, string? oldFile = null) =>
        new(n, $"PR {n}", draft, [new PrOthers.OtherFile(oldFile ?? file, file, patch)]);

    static JsonObject Section(params PrOthers.Other[] others) =>
        PrOthers.Section(Graph(), Ours(Graph()), ["src/App/Orders.cs"], ["        return o.Lines.Sum() * 2;"], others, null);

    static JsonObject Only(JsonObject section, int number) =>
        section["prs"]!.AsArray().OfType<JsonObject>().Single(p => (int)p["number"]! == number);

    [Fact]
    public void A_patchs_changed_lines_are_read_on_the_base_side()
    {
        var (lines, added) = PrOthers.ReadPatch("@@ -5,3 +5,4 @@ class X\n context\n-old\n+new\n+more\n context\n@@ -20,0 +22,1 @@\n+inserted");
        Assert.Contains(6, lines);
        Assert.Contains(20, lines);   // an insertion: the base line before it
        Assert.Equal(["new", "more", "inserted"], added);
    }

    [Fact]
    public void Another_pr_changing_the_same_method_is_named()
    {
        var s = Section(Pr(7, "src/App/Orders.cs", "@@ -5,1 +5,1 @@\n-  a\n+  b"));
        var pr = Only(s, 7);
        Assert.Equal("same", (string?)pr["overlaps"]![0]!["kind"]);
        Assert.Contains("also changes `Total`, which this PR changes", (string)pr["words"]!, StringComparison.Ordinal);
        Assert.Contains("merge one, then review the other again", (string)pr["words"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_pr_changing_a_direct_caller_or_callee_is_named()
    {
        var caller = Only(Section(Pr(6, "src/App/Orders.cs", "@@ -12,1 +12,1 @@\n-  a\n+  b")), 6);
        Assert.Equal("calls", (string?)caller["overlaps"]![0]!["kind"]);
        Assert.Contains("changes `Checkout`, which calls `Total`", (string)caller["words"]!, StringComparison.Ordinal);
        var callee = Only(Section(Pr(8, "src/App/Lines.cs", "@@ -4,1 +4,1 @@\n-  a\n+  b")), 8);
        Assert.Equal("calledBy", (string?)callee["overlaps"]![0]!["kind"]);
        Assert.Contains("changes `Sum`, which `Total` calls", (string)callee["words"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_new_call_the_map_cannot_see_yet_is_read_from_the_added_lines_and_marked_guessed()
    {
        // D564's own example: #6 adds a call to Orders.Total, which this PR changes.
        var s = Section(Pr(9, "src/App/Report.cs", "@@ -0,0 +1,2 @@\n+class Report {\n+  decimal T(Order o) => new Orders().Total(o);"));
        var pr = Only(s, 9);
        Assert.Equal("addsCall", (string?)pr["overlaps"]![0]!["kind"]);
        Assert.True((bool)pr["overlaps"]![0]!["guessed"]!);
        Assert.Contains("adds a line that seems to call `Total`", (string)pr["words"]!, StringComparison.Ordinal);
        // And the other way: this PR adds a call (`Sum`) to code another PR changes is already "calledBy" from the map; a call
        // the map can't see is read from this PR's added lines.
        var other = new PrOthers.Other(10, "PR 10", false, [new("src/App/Api.cs", "src/App/Api.cs", "@@ -4,1 +4,1 @@\n-  a\n+  b")]);
        var mine = PrOthers.Section(Graph(), Ours(Graph()), ["src/App/Orders.cs"], ["        new Api().Post();"], [other], null);
        var ten = Only(mine, 10);
        Assert.Equal("weAddCall", (string?)ten["overlaps"]![0]!["kind"]);
        Assert.Contains("changes `Post`, and this PR adds a line that seems to call it", (string)ten["words"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_file_on_other_lines_is_the_weakest_and_unrelated_prs_are_left_out()
    {
        var s = Section(
            Pr(11, "src/App/Orders.cs", "@@ -14,1 +14,1 @@\n-}\n+} // end"),
            Pr(12, "README.md", "@@ -1,1 +1,1 @@\n-a\n+b"),
            Pr(13, "src/App/Orders.cs", "@@ -5,1 +5,1 @@\n-  a\n+  b", draft: true));
        Assert.Equal(3, (int)s["checked"]!);
        Assert.Equal([13, 11], s["prs"]!.AsArray().Select(p => (int)p!["number"]!));   // strongest first
        Assert.Equal("sameFile", (string?)Only(s, 11)["overlaps"]![0]!["kind"]);
        Assert.Contains("also edits `src/App/Orders.cs` (other lines)", (string)Only(s, 11)["words"]!, StringComparison.Ordinal);
        Assert.Contains("(draft)", (string)Only(s, 13)["words"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void Short_or_common_names_are_never_matched_by_text()
    {
        var g = Graph();
        var run = g.Fragments["App"];
        run.Nodes.Add(new Node("App|M:App.Orders.Run()", NodeKind.Method, "App.Orders.Run", "App", "src/App/Orders.cs", 14, 14));
        var ours = new List<PrReview.Point> { new(run.Nodes.Single(n => n.Name == "App.Orders.Run"), new HashSet<int> { 14 }) };
        var s = PrOthers.Section(g, ours, ["src/App/Orders.cs"], [], [Pr(14, "src/App/Job.cs", "@@ -0,0 +1,1 @@\n+  job.Run();")], null);
        Assert.Empty(s["prs"]!.AsArray());
    }

    // ---- the fresh check's findings (D61, 2026-12-02) ---------------------------------------------------------------------

    [Fact]
    public void A_common_name_a_declaration_a_test_or_a_doc_line_is_never_read_as_a_new_call()
    {
        var g = Graph();
        var f = g.Fragments["App"];
        f.Nodes.Add(new Node("App|M:App.Orders.Handle(App.Event)", NodeKind.Method, "App.Orders.Handle", "App", "src/App/Orders.cs", 14, 14));
        var ours = new List<PrReview.Point>
        {
            new(f.Nodes.Single(n => n.Id == Total), new HashSet<int> { 6 }),
            new(f.Nodes.Single(n => n.Name == "App.Orders.Handle"), new HashSet<int> { 14 }),
        };
        var s = PrOthers.Section(g, ours, ["src/App/Orders.cs"], [], [
            Pr(20, "src/App/Bus.cs", "@@ -0,0 +1,1 @@\n+  orders.Handle(e);"),
            Pr(21, "src/App/Invoice.cs", "@@ -0,0 +1,1 @@\n+  public decimal Total(Order o) => 0;"),
            Pr(22, "tests/App.Tests/ReportTests.cs", "@@ -0,0 +1,1 @@\n+  Assert.Equal(1, new Orders().Total(o));"),
            Pr(23, "docs/orders.md", "@@ -0,0 +1,1 @@\n+Call `orders.Total(o)` to sum."),
        ], null);
        Assert.Empty(s["prs"]!.AsArray());
    }

    [Fact]
    public void A_file_github_shows_no_lines_for_counts_as_not_read_line_by_line()
    {
        var s = Section(new PrOthers.Other(24, "Big", false, [new("src/App/Orders.cs", "src/App/Orders.cs", null)], Unread: 1));
        var pr = Only(s, 24);
        Assert.Equal("sameFile", (string?)pr["overlaps"]![0]!["kind"]);
        Assert.Equal(1, (int)pr["unread"]!);
        Assert.Contains("1 of its files GitHub doesn't show line by line", (string)pr["words"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void Another_prs_title_is_quoted_so_it_can_never_mention_or_link()
    {
        var pr = Only(Section(new PrOthers.Other(25, "@bob fixes `x` #12", false, [new("src/App/Orders.cs", "src/App/Orders.cs", "@@ -5,1 +5,1 @@\n-a\n+b")])), 25);
        Assert.StartsWith("#25 `@bob fixes 'x' #12` also changes", (string)pr["words"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void Lines_are_moved_from_the_other_prs_base_to_the_maps_commit_before_matching()
    {
        // Their patch is against an older base where Total was 20 lines higher; the shift puts line 6 back inside Total.
        var shifted = PrOthers.Section(Graph(), Ours(Graph()), ["src/App/Orders.cs"], [],
            [new PrOthers.Other(26, "Old base", false, [new("src/App/Orders.cs", "src/App/Orders.cs", "@@ -26,1 +26,1 @@\n-a\n+b")], BaseSha: "old")],
            null, (sha, file, line) => sha == "old" ? line - 20 : line);
        Assert.Equal("same", (string?)Only(shifted, 26)["overlaps"]![0]!["kind"]);
        // A line the base itself changed since can't be placed: it matches nothing (the file still counts).
        var gone = PrOthers.Section(Graph(), Ours(Graph()), ["src/App/Orders.cs"], [],
            [new PrOthers.Other(27, "Old base", false, [new("src/App/Orders.cs", "src/App/Orders.cs", "@@ -6,1 +6,1 @@\n-a\n+b")], BaseSha: "old")],
            null, (_, _, _) => null);
        Assert.Equal("sameFile", (string?)Only(gone, 27)["overlaps"]![0]!["kind"]);
    }

    [Fact]
    public void Every_page_of_a_big_prs_files_is_read_and_files_without_lines_are_counted()
    {
        var page1 = new JsonArray([.. Enumerable.Range(0, 100).Select(i => (JsonNode)new JsonObject { ["filename"] = $"src/F{i}.cs", ["status"] = "modified", ["patch"] = "@@ -1 +1 @@\n-a\n+b" })]);
        var api = new FakeApi(new()
        {
            ["repos/o/r/pulls?state=open&base=main&sort=updated&direction=desc&per_page=30"] = JsonNode.Parse("""[ { "number": 30, "title": "Big", "base": { "sha": "abc" } } ]""")!,
            ["repos/o/r/pulls/30/files?per_page=100&page=1"] = page1,
            ["repos/o/r/pulls/30/files?per_page=100&page=2"] = JsonNode.Parse("""[ { "filename": "src/App/Orders.cs", "status": "modified" } ]""")!,
        });
        var big = Assert.Single(PrOthers.FromGitHub(api, "o/r", self: 12, baseBranch: "main", prefix: ""));
        Assert.Equal(101, big.Files.Count);
        Assert.Equal(1, big.Unread);
        Assert.Equal("abc", big.BaseSha);
    }

    [Fact]
    public void Not_checked_says_why()
    {
        var s = PrOthers.Section(Graph(), Ours(Graph()), [], [], null, "only when posting to a PR (--pr N --post)");
        Assert.False((bool)s["checkedPrs"]!);
        Assert.Equal("only when posting to a PR (--pr N --post)", (string?)s["why"]);
    }

    // ---- reading them from GitHub ---------------------------------------------------------------------------------------

    sealed class FakeApi(Dictionary<string, JsonNode> answers) : IGitHubApi
    {
        public List<string> Asked { get; } = [];
        public JsonNode Get(string path) { Asked.Add(path); return answers[path].DeepClone(); }
        public JsonNode Send(string method, string path, JsonObject body) => throw new InvalidOperationException("never writes");
    }

    [Fact]
    public void Open_prs_into_the_same_base_are_read_without_this_one_and_paths_made_relative_to_the_stangent_root()
    {
        var api = new FakeApi(new()
        {
            ["repos/o/r/pulls?state=open&base=main&sort=updated&direction=desc&per_page=30"] = JsonNode.Parse("""
                [ { "number": 12, "title": "this one", "draft": false },
                  { "number": 14, "title": "Bob's", "draft": true } ]
                """)!,
            ["repos/o/r/pulls/14/files?per_page=100&page=1"] = JsonNode.Parse("""
                [ { "filename": "app/src/App/Orders.cs", "status": "modified", "patch": "@@ -5,1 +5,1 @@\n-a\n+b" },
                  { "filename": "docs/readme.md", "status": "modified", "patch": "@@ -1 +1 @@\n-a\n+b" },
                  { "filename": "app/src/New.cs", "previous_filename": "app/src/Old.cs", "status": "renamed" } ]
                """)!,
        });
        var others = PrOthers.FromGitHub(api, "o/r", self: 12, baseBranch: "main", prefix: "app/");
        var bob = Assert.Single(others);
        Assert.Equal(14, bob.Number);
        Assert.True(bob.Draft);
        Assert.Equal(["src/App/Orders.cs", "src/New.cs"], bob.Files.Select(f => f.NewFile));
        Assert.Equal("src/Old.cs", bob.Files[1].OldFile);
        Assert.DoesNotContain(api.Asked, a => a.StartsWith("repos/o/r/pulls/12/", StringComparison.Ordinal));
    }

    [Fact]
    public void Origin_main_asks_for_main_and_a_commit_base_asks_for_every_open_pr()
    {
        Assert.Equal("main", PrOthers.BranchOf("origin/main"));
        Assert.Equal("main", PrOthers.BranchOf("main"));
        Assert.Null(PrOthers.BranchOf("0ac6f584ac"));
    }
}
