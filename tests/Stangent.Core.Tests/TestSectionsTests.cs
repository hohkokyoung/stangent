using System.Text.Json.Nodes;
using Stangent.Spec.Groups;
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

    /// <summary>Adds an entry on code no section covers to the truth map: what it links to, its page and key link, and its ruling.</summary>
    void Uncovered(string kind, string id, string? ruling = null, string? page = null, string? pageTitle = null, string? key = null, string state = "undocumented", params string[] evidence)
    {
        var path = Path.Combine(root, "specs", "fsd", "shop", "truth-map.json");
        var map = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var k = new JsonObject { ["section"] = null, ["link"] = key ?? $"{kind}:{id}" };
        if (page is not null) k["page"] = page;
        map["undocumented"]!.AsArray().Add((JsonNode)new JsonObject
        {
            ["key"] = k, ["state"] = state, ["standing"] = ruling is null ? "blank" : "ruled", ["ruling"] = ruling, ["link"] = new JsonObject { ["kind"] = kind, ["id"] = id },
            ["page"] = page is null ? null : new JsonObject { ["address"] = page, ["title"] = pageTitle ?? page }, ["evidence"] = new JsonArray([.. evidence.Select(e => (JsonNode)e)]),
            ["notes"] = new JsonArray("A note."),
        });
        File.WriteAllText(path, map.ToJsonString());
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
    public void A_sections_rank_covers_all_of_its_feature_and_a_behaviours_own_still_wins()
    {
        Shop();
        Assert.Equal("section 2.1 Users (2 behaviours): critical.", (string?)Answer("S-0003", "critical")["summary"]);
        // D768: what its sentences link to, and what belongs to it with no sentence yet.
        Assert.Equal(("critical", "critical", ""), (Call("click-delete-user"), Call("click-other-2"), Call("click-other-0")));
        Answer("2", "not needed");
        Assert.Equal(("critical", "critical", "not-needed"), (Call("click-delete-user"), Call("click-other-2"), Call("click-other-0")));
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
    public void A_rank_is_refused_for_a_section_nothing_belongs_to_none_there_or_two_of_that_id()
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
        Assert.Equal(("Admin", "click-delete-user click-other-2"), (chosen.Single().Name, string.Join(' ', chosen.Single().Flows.Select(f => f.Id).Order(StringComparer.Ordinal))));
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
            Assert.Equal(("Admin", "click-delete-user click-other-2"), (chosen.Name, string.Join(' ', chosen.Flows.Select(f => f.Id).Order(StringComparer.Ordinal))));
        }
        Assert.Equal((" --section S-0003", " --area 2"), (TestPages.ChoiceArgs(map, [], users), TestPages.ChoiceArgs(map, [2], [])));
        string Refused(int[] areas, string section) => Assert.Throws<StangentException>(() => TestWords.NamedSections(map, areas, [section])).Message;
        Assert.Contains("not both", Refused([2], "S-0003"), StringComparison.Ordinal);
        Assert.Contains("nothing in it to take", Refused([], "S-0002"), StringComparison.Ordinal);
        Assert.Contains("no FSD section S-0099", Refused([], "S-0099"), StringComparison.Ordinal);
        Assert.Contains("isn't a section's id", Refused([], "Users"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_map_lists_the_sections_with_their_rank_and_a_section_gone_is_refused()
    {
        Shop();
        Answer("S-0003", "critical");
        var page = TestPages.Map(root, "S-0003");
        Assert.Contains("1 of 2 features ranked", (string)page["summary"]!, StringComparison.Ordinal);
        var users = page["list"]!.AsArray().Single(x => (string?)x!["say"] == "S-0003")!;
        Assert.Equal(("2.1 Users", "critical", 2), ((string)users["name"]!, (string)users["call"]!, (int)users["behaviours"]!));
        Assert.Equal(2, page["of"]!["behaviours"]!.AsArray().Count);
        Assert.All(page["of"]!["behaviours"]!.AsArray(), b => Assert.Equal(("critical", false), ((string)b!["call"]!, (bool)b["ownCall"]!)));
        Spec("shop", ("S-0001", "1", "Orders", 1, "a", []));
        Assert.Contains("no FSD section 'shop S-0003' any more", string.Join('\n', Assert.Throws<StangentException>(() => TestPages.Map(root)).Details), StringComparison.Ordinal);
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

    /// <summary>D768: one feature, "Theme", whose behaviours sit in both parts of the app, beside "Email" and what has no feature.</summary>
    void Features()
    {
        Shop();
        Spec("shop", ("S-0001", "1", "Refunds", 1, "Refunds.", [Entry("Refunds.", "flow", "click-delete-user")]));
        Inventory([("a.html:1", "a.ts#Theme", "Theme"), ("b.html:1", "b.ts#Email", "Email")]);
        Start("click-save-order", "a.ts#Theme.save", "a.html:1");
        Start("click-other-0", "a.ts#Theme.apply", "a.html:1");
        Start("click-other-1", "b.ts#Email.send", "b.html:1");
    }

    [Fact]
    public void A_features_rank_covers_exactly_its_behaviours_wherever_they_sit_and_older_ranks_count_until_it_has_one()
    {
        Features();
        (string, string, string, string) Calls() => (Call("click-save-order"), Call("click-other-0"), Call("click-other-1"), Call("click-other-5"));
        Answer("2", "important");   // given to the old part "Admin", before ranks went by feature
        Assert.Equal(("", "important", "important", "important"), Calls());
        Assert.Equal("feature Theme (Settings, under Server), 2 behaviours: critical.", (string?)Answer("feature:theme", "critical")["summary"]);
        Assert.Equal(("critical", "critical", "important", "important"), Calls());
        Assert.Contains("features:\n  'page:web|/settings#theme': critical\n", File.ReadAllText(TestPages.AnswersPath(root)), StringComparison.Ordinal);
        Answer("feature:page:web|/settings#email", "not needed");
        Assert.Equal(("critical", "critical", "not-needed", "important"), Calls());
        // Another answer keeps them; a section's rank doesn't reach a feature that isn't its own.
        Answer("S-0001", "not needed");
        Assert.Equal(("critical", "critical", "not-needed", "important"), Calls());
        Assert.Equal((4, 4), ((int)TestPages.Overview(root)["unsaved"]!, TestPages.Unsaved(root)));
        Answer("feature:Theme", "clear");
        Assert.Equal(("", "important", "not-needed", "important"), Calls());

        // The page: its rank and whose each behaviour's is.
        Answer("feature:Theme", "critical");
        var page = TestPages.Overview(root);
        var theme = page["groups"]!.AsArray().Single(g => (string?)g!["title"] == "Theme")!["rank"]!;
        Assert.Equal(("feature:page:web|/settings#theme", "critical", false), ((string?)theme["number"], (string?)theme["priority"], (bool)theme["saved"]!));
        Assert.Null(page["groups"]!.AsArray().Single(g => (string?)g!["section"] == "S-0001")!["rank"]);
        JsonNode B(string id) => page["areas"]!.AsArray().SelectMany(a => a!["behaviours"]!.AsArray()).Single(b => (string?)b!["id"] == id)!;
        Assert.Equal(("feature", "section", "area"), ((string?)B("click-save-order")["inheritsFrom"], (string?)B("click-delete-user")["inheritsFrom"], (string?)B("click-other-5")["inheritsFrom"]));

        // The command says the same.
        var listed = TestPages.Map(root, "Theme");
        Assert.Contains("3 of 3 features ranked", (string)listed["summary"]!, StringComparison.Ordinal);
        var row = listed["list"]!.AsArray().Single(x => (string?)x!["say"] == "feature:Theme")!;
        Assert.Equal(("Theme (Settings, under Server)", false, "critical", 2), ((string)row["name"]!, (bool)row["inFsd"]!, (string)row["call"]!, (int)row["behaviours"]!));
        Assert.All(listed["of"]!["behaviours"]!.AsArray(), b => Assert.Equal("critical", (string?)b!["call"]));
    }

    [Fact]
    public void A_features_rank_is_refused_when_its_name_is_not_clear_and_listed_when_the_feature_is_gone()
    {
        Features();
        Person("  click-other-2: 'Backups'\n");
        Assert.Contains("There's no feature Users", Assert.Throws<StangentException>(() => Answer("feature:Users", "critical")).Message, StringComparison.Ordinal);
        Assert.Contains("isn't critical", Assert.Throws<StangentException>(() => Answer("feature:Theme", "high")).Message, StringComparison.Ordinal);
        Answer("feature:Backups", "critical");
        Person("  click-other-2: nowhere\n");
        Assert.Contains("no feature 'named backups' any more", string.Join('\n', Assert.Throws<StangentException>(() => TestPages.Map(root)).Details), StringComparison.Ordinal);
    }

    [Fact]
    public void A_paid_step_takes_a_ranked_features_behaviours_as_one_run_and_the_rank_stays_when_the_pm_puts_it_in_the_fsd()
    {
        Features();
        Answer("feature:Theme", "critical");
        var map = TestPages.Load(root);
        var chosen = TestWords.Chosen(map, []);
        Assert.Equal(["click-other-0", "click-save-order"], chosen.SelectMany(a => a.Flows).Select(f => f.Id).Order(StringComparer.Ordinal));
        var unit = Assert.Single(Stangent.Tickets.Fix.TestFill.Units(map, chosen, [], []));
        Assert.Equal(("Feature Theme (Settings, under Server)", "critical", 2, false), (unit.Title, unit.Call, unit.Row.Flows.Count, unit.IsArea));
        Assert.Matches("^settings-theme-[0-9a-f]{4}$", unit.Row.Slug);

        // Its sentence is added to "1 Look": that section has no rank yet, so the one given to Theme still counts, then the section's does.
        var added = Entry("Users pick a theme.", "screen", Screen, "confirmed", "web/shared/x.html:1");
        added["writtenFrom"] = new JsonObject { ["state"] = "undocumented", ["link"] = $"feature:{Screen}#theme", ["ruling"] = "keep" };
        Spec("shop", ("S-0001", "1", "Look", 1, "Users pick a theme.", [added]));
        Assert.Equal("critical", Call("click-other-0"));
        Answer("S-0001", "not needed");
        Assert.Equal("not-needed", Call("click-other-0"));
        TestPages.Map(root);   // and the old rank is no stale answer
    }

    /// <summary>Where a click starts, as <c>flows build</c> records it.</summary>
    void Start(string flow, string point, params string[] at)
    {
        var path = Directory.GetFiles(Path.Combine(root, "specs", "areas"), flow + ".json", SearchOption.AllDirectories).Single();
        var json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        json["kind"] = "click";
        json["start"] = new JsonObject { ["at"] = at[0], ["point"] = point, ["triggers"] = new JsonArray([.. at.Select(a => (JsonNode)$"button click ({a})")]) };
        File.WriteAllText(path, json.ToJsonString());
    }

    /// <summary>An inventory of one settings screen (its lines: where, the part, the tab or none) and one shared part's.</summary>
    void Inventory((string At, string Part, string? Tab)[] lines, params (string At, string Part)[] shared)
    {
        static JsonObject Page(string title) => new() { ["address"] = "#" + title.ToLowerInvariant(), ["title"] = title, ["group"] = "Server" };
        var screen = new JsonObject
        {
            ["id"] = "page:web|/settings", ["title"] = "Settings (/settings)", ["dialogs"] = new JsonArray(), ["menus"] = new JsonArray(),
            ["pages"] = new JsonArray([.. lines.Select(l => l.Tab).OfType<string>().SelectMany(t => t.Split('+')).Append("Empty").Distinct().Select(t => (JsonNode)Page(t))]),
            ["lines"] = new JsonArray([.. lines.Select(l =>
            {
                var o = new JsonObject { ["at"] = l.At, ["part"] = l.Part };
                if (l.Tab is { } on && on.Contains('+', StringComparison.Ordinal)) o["onPages"] = new JsonArray([.. on.Split('+').Select(t => (JsonNode)("#" + t.ToLowerInvariant()))]);
                else if (l.Tab is not null) o["page"] = Page(l.Tab);
                return (JsonNode)o;
            })]),
        };
        var group = new JsonObject { ["lines"] = new JsonArray([.. shared.Select(l => (JsonNode)new JsonObject { ["at"] = l.At, ["part"] = l.Part })]) };
        File.WriteAllText(Path.Combine(root, "specs", "inventory.json"), new JsonObject { ["screens"] = new JsonArray(screen), ["sharedParts"] = new JsonArray(group) }.ToJsonString());
    }

    [Fact]
    public void A_click_is_on_a_tab_only_when_every_place_it_starts_is_on_that_one()
    {
        Assert.Empty(TestPages.Load(root).Tabs);   // no inventory: none, and nothing refused
        Inventory([("a.html:1", "a.ts#Theme", "Theme"), ("b.html:1", "b.ts#Both", "Theme"), ("b.html:2", "b.ts#Both", "Email"), ("c.html:1", "c.ts#None", null), ("e.html:1", "e.ts#Twice", "Theme")],
            ("d.html:1", "d.ts#Picker"), ("e.html:1", "e.ts#Twice"));
        Start("click-other-0", "a.ts#Theme.apply", "a.html:1");
        Start("click-other-1", "a.ts#Theme.drop", "a.html:9");               // no line of its own: its part is all on Theme
        Start("click-other-2", "b.ts#Both.save", "b.html:1", "b.html:2");    // two tabs
        Start("click-other-3", "b.ts#Both.drop", "b.html:9");                // no line of its own, its part on two
        Start("click-other-4", "c.ts#None.save", "c.html:1");
        Start("click-other-5", "d.ts#Picker.pick", "d.html:1");              // a part other screens draw too
        Start("click-other-6", "z.ts#Elsewhere.go", "z.html:1");
        Start("click-other-7", "a.ts#Theme.open", "a.html:1", "z.html:4");   // one place unknown: its part answers for it
        Start("click-other-8", "e.ts#Twice.go", "e.html:1");                 // on the tab, and shared
        var tabs = TestPages.Load(root).Tabs;
        Assert.Equal(["click-other-0", "click-other-1", "click-other-7"], tabs.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new TestPages.TabRow("page:web|/settings#theme", "Settings", "Theme", "Server"), tabs["click-other-0"]);
    }

    [Fact]
    public void A_tab_titled_as_one_section_is_suggested_it_and_every_other_tab_is_sent_with_its_behaviours()
    {
        Spec("shop", ("S-0001", "1", "Themes page", 1, "Colours.", []), ("S-0002", "2", "theme", 1, "Themes.", []), ("S-0003", "3", "Email", 1, "", []));
        Inventory([("a.html:1", "a.ts#Theme", "Theme"), ("b.html:1", "b.ts#Email", "Email")]);
        Start("click-other-0", "a.ts#Theme.apply", "a.html:1");
        Start("click-other-1", "b.ts#Email.send", "b.html:1");
        var fits = TestPages.Fits(TestPages.Load(root));
        // The exact title only; a heading with no text of its own takes nothing.
        Assert.Equal(("S-0002", "It's on the tab with this section's name."), (fits["click-other-0"].Sections.Single().Id, fits["click-other-0"].Why));
        Assert.False(fits.ContainsKey("click-other-1"));
        var page = TestPages.Overview(root);
        JsonNode B(string id) => page["areas"]![1]!["behaviours"]!.AsArray().Single(b => (string?)b!["id"] == id)!;
        Assert.Equal(["shop S-0002", "page:web|/settings#email"], page["groups"]!.AsArray().Select(g => (string?)g!["id"]));
        Assert.Equal(("shop S-0002", "page:web|/settings#email", true), ((string?)B("click-other-0")["group"], (string?)B("click-other-1")["group"], (bool)B("click-other-1")["grouped"]!));
        Assert.Equal((null, false), ((string?)B("click-other-2")["group"], (bool)B("click-other-2")["grouped"]!));
        // Those two are gone: "Delete user" two ways, seven others one each, the shared exit once.
        Assert.StartsWith("This code can go 10 ways.", (string?)page["areas"]![1]!["left"]!["said"], StringComparison.Ordinal);
    }

    BehaviourGroups.Result Groups() => BehaviourGroups.Build(root, TestPages.Load(root));
    void Person(string lines) => File.WriteAllText(Path.Combine(root, BehaviourGroups.AnswersFile), "# why\nbehaviours:\n" + lines);

    [Fact]
    public void Every_behaviour_has_one_place_a_sentence_then_code_decides_and_two_that_fit_are_left_undecided()
    {
        Spec("shop",
            ("S-0001", "1", "Orders", 1, "Orders are saved.", [Entry("Orders are saved.", "flow", "click-save-order")]),
            ("S-0002", "2", "Coupon details", 1, "Coupons.", [Entry("Both.", "flow", "click-delete-user")]),
            ("S-0003", "3", "Coupons", 1, "More.", [Entry("Both too.", "flow", "click-delete-user")]), ("S-0004", "4", "Login", 1, "Login.", []));
        Inventory([("a.html:1", "a.ts#Theme", "Theme"), ("b.html:1", "b.ts#Both", "Theme+Email")]);
        Start("click-other-4", "b.ts#Both.run", "b.html:1");
        Home("click-other-0", "web/coupon");
        Home("click-other-1", "web/login");
        Start("click-other-2", "a.ts#Theme.apply", "a.html:1");
        var (places, groups, _) = Groups();
        Assert.Equal(11, places.Count);
        Assert.Equal(("shop S-0001", "sentence"), (places["click-save-order"].Group!.Id, places["click-save-order"].By));
        // Linked from two sections: the FSD's first, one place.
        Assert.Equal("shop S-0002", places["click-delete-user"].Group!.Id);
        Assert.Equal((null, false, "It could be 2 Coupon details or 3 Coupons."), (places["click-other-0"].Group, places["click-other-0"].Decided, places["click-other-0"].Why));
        Assert.Equal(("shop S-0004", "code"), (places["click-other-1"].Group!.Id, places["click-other-1"].By));
        Assert.Equal(("Theme", "Settings", "Server"), (places["click-other-2"].Group!.Title, places["click-other-2"].Group!.Screen, places["click-other-2"].Group!.Menu));
        Assert.False(places["click-other-3"].Decided);
        // On two tabs and nowhere else: one of those two, never guessed.
        Assert.Equal((false, "It's on 2 tabs: Theme (under Server) and Email (under Server)."), (places["click-other-4"].Decided, places["click-other-4"].Why));
        Assert.Equal(["page:web|/settings#theme", "page:web|/settings#email"], places["click-other-4"].Could);
        // On one tab, two sections that fit leave nothing to decide: the tab says it.
        Start("click-other-0", "a.ts#Theme.drop", "a.html:1");
        Assert.Equal("Theme", Groups().Places["click-other-0"].Group!.Title);
        Start("click-other-0", "x", "web/coupon/x.html:1");
        // The FSD's in its order, then the app's own.
        Assert.Equal(["shop S-0001", "shop S-0002", "shop S-0004", "page:web|/settings#theme"], groups.Select(g => g.Id));
        Assert.Equal((11, 4, 7), ((int)BehaviourGroups.Report(root)["counts"]!["behaviours"]!, places.Values.Count(p => p.Decided), (int)BehaviourGroups.Report(root)["counts"]!["undecided"]!));
    }

    [Fact]
    public void A_part_with_a_screen_of_its_own_is_a_feature_unless_its_screen_has_tabs_or_the_fsd_names_it()
    {
        Spec("shop", ("S-0001", "1", "Elsewhere", 1, "x", []));
        Assert.All(Groups().Places.Values, p => Assert.False(p.Decided));   // no screen opens in either part
        Start("click-other-0", "", "a.html:1");
        var path = Directory.GetFiles(Path.Combine(root, "specs", "areas"), "click-other-0.json", SearchOption.AllDirectories).Single();
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"click\"", "\"screen-opens\"", StringComparison.Ordinal));
        Assert.Equal(10, Groups().Places.Values.Count(p => p.Group is { Id: "part Admin", Part: true }));
        // Named as a heading of the FSD with no text of its own: a second place for the same thing, so nobody's yet.
        Spec("shop", ("S-0001", "1", "Admin", 1, "", []));
        Assert.DoesNotContain(Groups().Places.Values, p => p.Decided);
        Spec("shop", ("S-0001", "1", "Elsewhere", 1, "x", []));
        Inventory([("b.html:1", "b.ts#Theme", "Theme")]);
        Start("click-other-1", "b.ts#Theme.apply", "b.html:1");
        Assert.Equal(["Theme"], Groups().Groups.Select(g => g.Title));
    }

    [Fact]
    public void A_persons_answer_wins_and_one_that_names_nothing_there_is_refused()
    {
        Shop();
        Person("  click-delete-user: 'Signing in'   # moved\n  click-other-0: S-0001\n  click-other-1: signing in\n  click-other-3: nowhere\n");
        var (places, groups, _) = Groups();
        Assert.Equal(("Signing in", "person"), (places["click-delete-user"].Group!.Title, places["click-delete-user"].By));
        Assert.Equal(places["click-delete-user"].Group!.Id, places["click-other-1"].Group!.Id);
        Assert.Equal("shop S-0001", places["click-other-0"].Group!.Id);
        Assert.Equal((null, true), (places["click-other-3"].Group, places["click-other-3"].Decided));
        Assert.Equal("Signing in", groups[^1].Title);
        foreach (var (line, said) in new[] { ("  click-gone: S-0001\n", "no behaviour click-gone"), ("  click-other-0: S-0099\n", "no FSD section S-0099"), ("click-other-0 S-0001\n", "line 3"), ("  click-other-0: S-0001\n  click-other-0: nowhere\n", "already") })
        {
            Person(line);
            Assert.Contains(said, Assert.Throws<StangentException>(Groups).Message, StringComparison.Ordinal);
        }
    }

    const string Screen = "page:web|/settings";

    [Fact]
    public void A_ruling_sits_with_the_feature_it_is_about_its_behaviour_its_tab_or_its_section_and_else_with_none()
    {
        Spec("shop", ("S-0001", "1", "Email", 1, "Mail is sent.", []), ("S-0002", "2", "General settings", 1, "x", [Entry("x", "flow", "click-other-3")]));
        Inventory([("a.html:1", "a.ts#Theme", "Theme"), ("b.html:1", "b.ts#Both", "Theme+Empty"), ("g.html:1", "g.ts#General", "General")]);
        Start("click-other-0", "a.ts#Theme.apply", "a.html:1");
        Start("click-other-3", "g.ts#General.save", "g.html:1");
        Uncovered("flow", "click-other-0");
        Uncovered("screen", Screen, page: "#theme", pageTitle: "Theme", key: $"screen:{Screen}|control:button “Apply”");
        Uncovered("screen", Screen, page: "#email", pageTitle: "Email");                                    // the tab an FSD section is titled as
        Uncovered("screen", Screen, page: "#general", pageTitle: "General");                                // named apart, yet all it does is 2's
        Uncovered("screen", Screen, key: $"screen:{Screen}|control:field “Tags”", evidence: "b.html:1");    // on two tabs: once, on the first
        Uncovered("screen", Screen, key: $"screen:{Screen}|control:field “Lost”", evidence: "q/z.html:9");
        var groups = Groups();
        Assert.Equal(["Theme", "Theme", "Theme", "Email", "General settings", null],
            new[] { "flow:click-other-0", $"screen:{Screen}|control:button “Apply”#theme", $"screen:{Screen}|control:field “Tags”", $"screen:{Screen}#email", $"screen:{Screen}#general", $"screen:{Screen}|control:field “Lost”" }
                .Select(k => groups.Rulings["shop |" + k].Group is { } g ? g.Section?.Title ?? g.Title : null));
        Assert.Equal("It's on 2 tabs, Theme (under Server) and Empty (under Server): listed here, once.", groups.Rulings[$"shop |screen:{Screen}|control:field “Tags”"].Why);
    }

    [Fact]
    public void A_feature_the_pm_added_to_the_fsd_is_that_sections_with_all_it_holds_and_teaches_code_nothing_else()
    {
        var added = Entry("Users pick a theme.", "screen", Screen, "confirmed", "web/shared/x.html:1");
        added["writtenFrom"] = new JsonObject { ["state"] = "undocumented", ["link"] = $"feature:{Screen}#theme", ["ruling"] = "keep" };
        Spec("shop", ("S-0001", "1", "Look", 1, "Users pick a theme.", [added]));
        Inventory([("a.html:1", "a.ts#Theme", "Theme")]);
        Start("click-other-0", "a.ts#Theme.apply", "a.html:1");
        Home("click-other-1", "web/shared");   // a folder the added sentence cites: not the section's for that
        Uncovered("screen", Screen, page: "#theme", pageTitle: "Theme");
        Uncovered("flow", "click-other-0");
        var groups = Groups();
        Assert.Equal(("shop S-0001", "The PM added “Theme” to the FSD in this section."), (groups.Places["click-other-0"].Group!.Id, groups.Places["click-other-0"].Why));
        Assert.False(groups.Places["click-other-1"].Decided);
        Assert.DoesNotContain(groups.Groups, g => g.Section is null);
        // They go with the feature's answer, so nobody is asked about them again.
        Assert.All(groups.Rulings.Values, r => Assert.Equal(("shop S-0001", $"{Screen}#theme"), (r.Group!.Id, r.Feature)));
    }

    [Fact]
    public void A_ruling_marks_the_tests_of_what_it_is_about_its_own_before_its_features()
    {
        Spec("shop", ("S-0001", "1", "Users", 1, "An admin deletes a user.", [Entry("An admin deletes a user.", "flow", "click-delete-user", "fsd-right")]));
        var map = Path.Combine(root, "specs", "fsd", "shop", "truth-map.json");
        var json = JsonNode.Parse(File.ReadAllText(map))!;
        (json["sections"]![0]!["entries"]![0]!["state"], json["sections"]![0]!["entries"]![0]!["standing"]) = ("conflict", "ruled");
        File.WriteAllText(map, json.ToJsonString());
        Inventory([("a.html:1", "a.ts#Theme", "Theme")]);
        foreach (var i in new[] { 0, 1 }) Start($"click-other-{i}", $"a.ts#Theme.go{i}", "a.html:1");
        Uncovered("screen", Screen, "remove", page: "#theme", key: $"feature:{Screen}#theme");
        Uncovered("flow", "click-other-1", "keep");
        var loaded = TestPages.Load(root);
        var marks = TestMarks.Build(root, loaded, BehaviourGroups.Build(root, loaded));
        Assert.Equal(["click-delete-user", "click-other-0"], marks.Keys.Order(StringComparer.Ordinal));   // click-other-1 stays: the PM said so itself
        Assert.Equal(("update", "An admin deletes a user.", null), (marks["click-delete-user"].Kind, marks["click-delete-user"].Expect, marks["click-delete-user"].OfFeature));
        Assert.Equal(("remove", "Theme", "The PM ruled “Theme” out of the app."), (marks["click-other-0"].Kind, marks["click-other-0"].OfFeature, marks["click-other-0"].Why));
    }

    [Theory]
    [InlineData("remove", 2, 0, "Tests to be removed", "2 tests to take out when the app changes.")]
    [InlineData("remove", 0, 1, "Tests to check", "1 test also runs other things, so it stays: check what it expects of this.")]
    [InlineData("remove", 0, 0, "No tests to remove", "No test runs it, so none has to go.")]
    [InlineData("update", 1, 0, "Tests need updating", "1 test to update when the app changes.")]
    [InlineData("update", 0, 0, "Needs a test", "No test runs it yet: one is needed with the change.")]
    public void A_mark_never_says_to_take_out_a_test_that_runs_something_else(string kind, int own, int shared, string word, string todo)
    {
        var mark = new TestMarks.Mark(kind, "It asks first.", null, [.. Enumerable.Range(0, own).Select(i => $"T{i}")], [.. Enumerable.Range(0, shared).Select(i => $"S{i}")], false);
        Assert.Equal((word, todo), (mark.Word, mark.Todo));
    }

    [Fact]
    public void What_the_projects_scope_leaves_out_is_left_out_by_tab_or_by_screen_and_a_feature_with_no_screen_never()
    {
        Spec("shop", ("S-0001", "1", "Elsewhere", 1, "x", []));
        Inventory([("a.html:1", "a.ts#Theme", "Theme"), ("b.html:1", "b.ts#Email", "Email")]);
        Start("click-other-0", "a.ts#Theme.go", "a.html:1");
        Start("click-other-1", "b.ts#Email.go", "b.html:1");
        Person("  click-other-2: Searching\n");
        var map = TestPages.Load(root);
        var groups = BehaviourGroups.Build(root, map);
        string[] Out(params string[] scope) => [.. groups.Groups.Where(g => BehaviourGroups.LeftOut(map, groups, g, scope)).Select(g => g.Title)];
        Assert.Empty(Out());
        Assert.Equal(["Email"], Out("/settings#theme"));
        Assert.Equal(["Email", "Theme"], Out("/home"));
    }

    StangentRepo Ai()
    {
        File.WriteAllText(Path.Combine(root, "stangent.yaml"), "version: 1\nai: { model: m, effort: low }\n");
        return StangentRepo.Discover(root);
    }

    static JsonObject Say(string b, string answer, string? feature = null, string? name = null, string why = "It is about that.") =>
        new() { ["behaviour"] = b, ["answer"] = answer, ["feature"] = feature, ["name"] = name, ["why"] = why };

    JsonObject Answered(StangentRepo repo, string stage, params JsonObject[] answers)
    {
        File.WriteAllText(Path.Combine(root, ".stangent", "groups", "decide", "output.json"), new JsonObject { ["answers"] = new JsonArray([.. answers.Select(a => (JsonNode)a)]) }.ToJsonString());
        var (result, step) = GroupDecider.Check(repo, null);
        Assert.Equal(stage, step.Status);
        return result;
    }

    [Fact]
    public void An_ai_decides_only_what_code_cant_once_and_a_bad_answer_is_asked_again_then_left_undecided()
    {
        // Login holds nothing, and can still be chosen; 2 and 3 both fit click-other-0.
        Spec("shop", ("S-0001", "1", "Orders", 1, "Orders are saved.", [Entry("Orders are saved.", "flow", "click-save-order")]),
            ("S-0002", "2", "Coupon details", 1, "Coupons.", []), ("S-0003", "3", "Coupons", 1, "More.", []), ("S-0004", "4", "Login", 1, "People sign in.", []));
        Home("click-other-0", "web/coupon");
        Inventory([("q.html:1", "q.ts#Q", null)]);
        Person("  click-other-8: nowhere\n");
        var repo = Ai();
        var (counted, none) = GroupDecider.Run(repo, null);
        Assert.Equal((9, true), ((int)counted["undecided"]!, none is null));   // no cost choice: counted, nothing prepared
        Assert.False(Directory.Exists(Path.Combine(root, ".stangent", "groups")));

        // In id order: B1 click-delete-user, B2 click-other-0, … B9 click-other-7.
        Assert.Equal("decide", GroupDecider.Run(repo, "0.5").Step!.Action);
        Assert.Equal(0.5, (double)GroupDecider.DriverLimits(repo)["maxBudgetUsd"]!);
        var input = File.ReadAllText(Path.Combine(root, ".stangent", "groups", "decide", "input.md"));
        Assert.Contains("## F4 · 4 Login\nA section of the spec. It says: People sign in.\nHolds nothing yet.", input, StringComparison.Ordinal);
        // A tab nothing is on yet can be chosen too.
        Assert.Contains("## F5 · Empty\nNot in the spec. In the app: Settings, under Server.\nHolds nothing yet.", input, StringComparison.Ordinal);
        Assert.Contains("- could only be: F2 or F3", input, StringComparison.Ordinal);
        Assert.DoesNotContain("click-other-8", input, StringComparison.Ordinal);

        var first = Answered(repo, "retry",
            Say("B1", "new", name: "Managing people"), Say("B2", "feature", "F4"), Say("B3", "feature", "F4"), Say("B4", "nowhere"), Say("B5", "feature", "F9"),
            Say("B6", "new", name: "login page"), Say("B7", "new", name: "managing People"), Say("B8", "feature", "F1", why: "It calls `saveOrder()`."), Say("B77", "nowhere"));
        var said = string.Join('\n', first["problems"]!.AsArray().Select(x => (string)x!));
        foreach (var why in new[] { "B2: it could only be one of those", "B5: there is no feature F9", "B6: F4 is already that feature", "B8: why:", "no behaviour B77", "B9: no answer" })
            Assert.Contains(why, said, StringComparison.Ordinal);
        Assert.Equal(4, (int)first["decided"]!);

        // Only those with problems are asked again; one failing twice stays undecided.
        var second = Answered(repo, "checked", Say("B2", "feature", "F3"), Say("B5", "feature", "F1"), Say("B6", "feature", "F4"), Say("B8", "feature", "F99"), Say("B9", "nowhere"));
        Assert.Equal((4, 1), ((int)second["decided"]!, (int)second["left"]!));
        var (places, groups, _) = Groups();
        Assert.Equal((8, 1), (places.Values.Count(p => p.By == "ai"), places.Values.Count(p => !p.Decided)));
        Assert.Equal("shop S-0003", places["click-other-0"].Group!.Id);
        Assert.Equal(("shop S-0004", "It is about that."), (places["click-other-1"].Group!.Id, places["click-other-1"].Why));
        // One new feature, however its name is capitalised.
        Assert.Same(places["click-delete-user"].Group, places["click-other-5"].Group);
        Assert.Equal("Managing people", Assert.Single(groups, g => g.Section is null).Title);

        // Never asked again while it reads the same; its code changed: undecided, so asked again. Code and a person win over it.
        Assert.Equal(1, (int)GroupDecider.Run(repo, null).Result["undecided"]!);
        Start("click-other-1", "x", "web/x.html:1");
        Assert.False(Groups().Places["click-other-1"].Decided);
        Person("  click-other-2: 'Signing in'\n");
        Home("click-other-4", "web/login");
        Assert.Equal(("person", "code"), (Groups().Places["click-other-2"].By, Groups().Places["click-other-4"].By));
    }
}
