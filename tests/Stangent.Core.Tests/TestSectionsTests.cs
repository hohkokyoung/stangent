using System.Text.Json.Nodes;
using Stangent.Spec.Tests;

namespace Stangent.Core.Tests;

/// <summary>D754, D755, D757: each behaviour's FSD section: linked by a sentence, suggested by code, or none; and a section's rank.</summary>
public sealed class TestSectionsTests : IDisposable
{
    // Orders (click-save-order) and Admin (click-delete-user, click-other-0 … 8).
    readonly string root = TestPagesTests.Repo();

    public void Dispose() => Directory.Delete(root, recursive: true);

    static JsonObject Entry(string? quote, string kind, string id, string? ruling = null, params string[] evidence) => new()
    {
        ["key"] = new JsonObject { ["quote"] = quote, ["section"] = null }, ["link"] = new JsonObject { ["kind"] = kind, ["id"] = id },
        ["ruling"] = ruling, ["notes"] = new JsonArray("The review's note."), ["evidence"] = new JsonArray([.. evidence.Select(e => (JsonNode)e)]),
    };

    void Spec(string doc, params (string Id, string Number, string Title, int Level, string Text, JsonObject[] Entries)[] sections)
    {
        var list = new JsonArray();
        foreach (var s in sections)
        {
            foreach (var e in s.Entries) e["key"]!["section"] = s.Id;
            list.Add((JsonNode)new JsonObject
            {
                ["sectionId"] = s.Id, ["section"] = s.Number, ["title"] = s.Title, ["level"] = s.Level, ["text"] = s.Text,
                ["entries"] = new JsonArray([.. s.Entries.Select(e => (JsonNode)e)]),
            });
        }
        var dir = Path.Combine(root, "specs", "fsd", doc);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "truth-map.json"), new JsonObject { ["doc"] = doc, ["sections"] = list, ["undocumented"] = new JsonArray() }.ToJsonString());
    }

    /// <summary>The folder the behaviour's code starts in, as <c>flows build</c> records it.</summary>
    void Home(string flow, string home)
    {
        var path = Directory.GetFiles(Path.Combine(root, "specs", "areas"), flow + ".json", SearchOption.AllDirectories).Single();
        var json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["home"] = home;
        File.WriteAllText(path, json.ToJsonString());
    }

    void Shop() => Spec("shop",
        ("S-0001", "1", "Orders", 1, "Orders are saved.", [Entry("Orders are saved.", "flow", "click-save-order")]),
        ("S-0002", "2", "Admin", 1, "", []),
        ("S-0003", "2.1", "Users", 2, "An admin deletes a user.",
        [
            Entry("An admin deletes a user.", "flow", "click-delete-user", null, "web/users/users.html:3"),
            // The review's own note on code this section leaves out: no sentence, so no link.
            Entry(null, "flow", "click-other-2"),
            // The PM said this sentence isn't about that behaviour.
            Entry("Users sign in.", "flow", "click-other-1", TestPages.NotAMatch, "web/login/login.html:1"),
        ]));

    TestPages.FlowRow Flow(TestPages.TestMap map, string id) => map.Areas.SelectMany(a => a.Flows).Single(f => f.Id == id);
    string Call(string id)
    {
        var map = TestPages.Load(root);
        return map.CallOf(map.Areas.Single(a => a.Flows.Any(f => f.Id == id)), Flow(map, id));
    }
    JsonObject Answer(string number, string call) => TestPages.Answer(root, number, call, TestPages.Load(root).MapId);

    [Fact]
    public void Only_a_sentence_links_a_behaviour_never_a_note_or_a_link_the_pm_turned_down()
    {
        Shop();
        var map = TestPages.Load(root);
        Assert.Equal(["S-0003"], TestPages.Linked(Flow(map, "click-delete-user")).Select(l => l.Section));
        Assert.Empty(TestPages.Linked(Flow(map, "click-other-2")));
        Assert.Empty(TestPages.Linked(Flow(map, "click-other-1")));
        Assert.Empty(TestPages.Linked(Flow(map, "click-other-0")));
    }

    [Fact]
    public void A_behaviour_with_no_sentence_is_suggested_a_section_by_the_review_or_its_screen_and_else_none()
    {
        Shop();
        Home("click-other-3", "web/users");
        Home("click-other-4", "web/billing");
        Home("click-other-5", "web/login");   // cited only by a link the PM turned down: says nothing
        var fits = TestPages.Fits(TestPages.Load(root));
        Assert.Equal(("S-0003", "The review of the FSD found it under this section."), (fits["click-other-2"].Sections.Single().Id, fits["click-other-2"].Why));
        Assert.Equal(("S-0003", "Its screen is one this section is about."), (fits["click-other-3"].Sections.Single().Id, fits["click-other-3"].Why));
        // Linked ones need no suggestion; "2 Admin" has the area's name but no text of its own, so nothing is suggested there.
        Assert.Equal(["click-other-2", "click-other-3"], fits.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_screen_or_part_with_the_sections_name_is_suggested_it_singular_or_plural_and_two_that_fit_are_both_named()
    {
        Spec("shop",
            ("S-0001", "1", "Coupon details", 1, "Coupons.", []), ("S-0002", "2", "Admin page", 1, "Admin.", []), ("S-0003", "3", "Coupons screen", 1, "More coupons.", []));
        Home("click-other-0", "web/coupon-detail");
        var fits = TestPages.Fits(TestPages.Load(root));
        Assert.Equal((2, "Its screen has this section's name."), (fits["click-other-0"].Sections.Count, fits["click-other-0"].Why));
        Assert.Equal(("S-0002", "Its part of the app has this section's name."), (fits["click-other-1"].Sections.Single().Id, fits["click-other-1"].Why));
        Assert.False(fits.ContainsKey("click-save-order"));
    }

    [Fact]
    public void The_rest_of_a_part_follows_only_when_most_of_it_is_one_sections()
    {
        Shop();
        foreach (var i in new[] { 3, 4, 5 }) Home($"click-other-{i}", "web/users");
        // delete-user, 2, 3, 4 and 5 are five of Admin's ten: not most.
        Assert.False(TestPages.Fits(TestPages.Load(root)).ContainsKey("click-other-8"));
        Home("click-other-6", "web/users");
        Assert.Equal("Most of its part of the app belongs to this section.", TestPages.Fits(TestPages.Load(root))["click-other-8"].Why);
    }

    [Fact]
    public void A_sections_rank_covers_its_linked_behaviours_alone_and_a_behaviours_own_still_wins()
    {
        Shop();
        Assert.Equal("section 2.1 Users (1 behaviour): critical.", (string?)Answer("S-0003", "critical")["summary"]);
        Assert.Equal(("critical", "", ""), (Call("click-delete-user"), Call("click-other-2"), Call("click-other-0")));
        Answer("2", "not needed");
        Assert.Equal(("critical", "not-needed"), (Call("click-delete-user"), Call("click-other-2")));
        var map = TestPages.Load(root);
        var n = map.Areas[1].Flows.ToList().FindIndex(f => f.Id == "click-delete-user") + 1;
        Answer($"2.{n}", "important");
        Assert.Equal("important", Call("click-delete-user"));
        Answer($"2.{n}", "clear");
        Answer("s-0003", "clear");
        Assert.Equal("not-needed", Call("click-delete-user"));
    }

    [Fact]
    public void A_behaviour_two_sections_link_takes_the_more_serious_rank()
    {
        Spec("shop", ("S-0001", "1", "One", 1, "a", [Entry("a", "flow", "click-save-order")]), ("S-0002", "2", "Two", 1, "b", [Entry("b", "flow", "click-save-order")]));
        Answer("S-0001", "not-needed");
        Assert.Equal("not-needed", Call("click-save-order"));
        Answer("S-0002", "critical");
        Assert.Equal("critical", Call("click-save-order"));
        Answer("S-0002", "clear");
        Assert.Equal("not-needed", Call("click-save-order"));
    }

    [Fact]
    public void A_rank_is_refused_for_a_section_with_nothing_linked_none_there_or_two_of_that_id()
    {
        Shop();
        Assert.Contains("nothing in it to rank", Assert.Throws<StangentException>(() => Answer("S-0002", "critical")).Message, StringComparison.Ordinal);
        Assert.Contains("no FSD section S-0099", Assert.Throws<StangentException>(() => Answer("S-0099", "critical")).Message, StringComparison.Ordinal);
        Spec("returns", ("S-0001", "1", "Returns", 1, "a", [Entry("a", "flow", "click-save-order")]));
        Assert.Contains("say which", Assert.Throws<StangentException>(() => Answer("S-0001", "critical")).Message, StringComparison.Ordinal);
        Assert.False(File.Exists(TestPages.AnswersPath(root)));
        Answer("returns S-0001", "critical");
        Assert.Contains("  'returns S-0001': critical\n", File.ReadAllText(TestPages.AnswersPath(root)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_paid_step_takes_the_ranked_sections_behaviours_not_the_whole_part_they_sit_in()
    {
        Shop();
        Answer("S-0003", "critical");
        var chosen = TestWords.Chosen(TestPages.Load(root), []);
        Assert.Equal(("Admin", "click-delete-user"), (chosen.Single().Name, chosen.Single().Flows.Single().Id));
        // An area named by the person comes whole.
        Assert.Equal(10, TestWords.Chosen(TestPages.Load(root), [2]).Single().Flows.Count);
        // A behaviour ranked not needed stays out of an area ranked critical.
        Answer("1", "critical");
        Answer("1.1", "not-needed");
        Assert.Equal(["Admin"], TestWords.Chosen(TestPages.Load(root), []).Select(a => a.Name));
    }

    [Fact]
    public void A_section_named_comes_alone_whatever_is_ranked_or_suggested()
    {
        Shop();
        Answer("1", "critical");
        var map = TestPages.Load(root);
        var users = TestWords.NamedSections(map, [], ["s-0003", "shop S-0003"]);
        Assert.Equal("2.1 Users", Assert.Single(users).Label);
        foreach (var suggested in new[] { false, true })
        {
            var chosen = Assert.Single(TestWords.Chosen(map, [], suggested, users));
            Assert.Equal(("Admin", "click-delete-user"), (chosen.Name, chosen.Flows.Single().Id));
        }
        Assert.Equal((" --section S-0003", " --area 2"), (TestPages.ChoiceArgs(map, [], users), TestPages.ChoiceArgs(map, [2], [])));
        string Refused(int[] areas, string section) => Assert.Throws<StangentException>(() => TestWords.NamedSections(map, areas, [section])).Message;
        Assert.Contains("not both", Refused([2], "S-0003"), StringComparison.Ordinal);
        Assert.Contains("nothing in it to take", Refused([], "S-0002"), StringComparison.Ordinal);
        Assert.Contains("no FSD section S-0099", Refused([], "S-0099"), StringComparison.Ordinal);
        Assert.Contains("isn't a section's id", Refused([], "Users"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_written_pages_list_the_sections_and_say_whose_rank_a_behaviour_has_and_a_section_gone_is_refused()
    {
        Shop();
        Answer("S-0003", "critical");
        TestPages.Write(root);
        var index = File.ReadAllText(Path.Combine(root, TestPages.Folder, "index.md"));
        Assert.Contains("0 of 2 areas ranked, 1 of 2 FSD sections.", index, StringComparison.Ordinal);
        Assert.Contains("| S-0003 | 2.1 Users | **critical** (not committed yet) | 1 |", index, StringComparison.Ordinal);
        Assert.Contains("call: **critical** (from 2.1 Users)", File.ReadAllText(Path.Combine(root, TestPages.Folder, "admin.md")), StringComparison.Ordinal);
        Spec("shop", ("S-0001", "1", "Orders", 1, "a", []));
        Assert.Contains("no FSD section 'shop S-0003' any more", string.Join('\n', Assert.Throws<StangentException>(() => TestPages.Write(root)).Details), StringComparison.Ordinal);
    }

    [Fact]
    public void The_page_is_sent_each_behaviours_place_and_each_sections_rank()
    {
        Shop();
        Answer("S-0003", "critical");
        var page = TestPages.Overview(root);
        var admin = page["areas"]![1]!;
        JsonNode B(string id) => admin["behaviours"]!.AsArray().Single(b => (string?)b!["id"] == id)!;
        Assert.Equal(("S-0003", "critical", "section"), ((string?)B("click-delete-user")["sections"]![0]!["section"], (string?)B("click-delete-user")["inherits"], (string?)B("click-delete-user")["inheritsFrom"]));
        Assert.Equal(("S-0003", 0), ((string?)B("click-other-2")["fits"]![0]!["section"], B("click-other-2")["sections"]!.AsArray().Count));
        Assert.Null((string?)B("click-other-0")["inheritsFrom"]);
        Assert.Equal(["shop S-0001", "shop S-0003"], page["sections"]!.AsArray().Select(s => (string?)s!["number"]));
        Assert.Equal(("critical", false), ((string?)page["sections"]![1]!["priority"], (bool)page["sections"]![1]!["saved"]!));
        // Delete user and the one that looks like Users' are gone from what is left of Admin: eight ways, plus the shared exit once.
        Assert.StartsWith("This code can go 9 ways.", (string?)admin["left"]!["said"], StringComparison.Ordinal);
        Assert.Equal((1, 1), ((int)page["unsaved"]!, TestPages.Unsaved(root)));
    }
}
