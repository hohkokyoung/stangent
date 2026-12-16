using Stangent.Spec.Fsd;
using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using Stangent.Dashboard;

namespace Stangent.Core.Tests;

/// <summary><c>stangent dashboard</c> (Phase 8, D673, D674): the truth map page's data, the server's API and the command.</summary>
public class DashboardTests
{
    static JsonObject Entry(string state, string standing, string? ruling = null, bool needsWords = false, bool onDemand = false,
        string? quote = "The FSD's sentence.", string[]? notes = null, string? flagged = null, string? statement = null)
    {
        var e = new JsonObject
        {
            ["key"] = quote is null ? new JsonObject { ["section"] = null, ["link"] = "flow:x" } : new JsonObject { ["section"] = "S-1", ["quote"] = quote },
            ["state"] = state, ["standing"] = standing, ["ruling"] = ruling, ["statement"] = statement, ["flagged"] = flagged,
            ["link"] = new JsonObject { ["kind"] = "flow", ["id"] = "x", ["title"] = "Remove Read" },
            ["notes"] = new JsonArray([.. (notes ?? []).Select(n => (JsonNode)n)]),
        };
        if (needsWords) e["needsWords"] = true;
        if (onDemand) e["onDemand"] = true;
        return e;
    }

    static JsonObject Section(string number, int level, string title, params JsonObject[] entries) => new()
    {
        ["section"] = number, ["sectionId"] = "S-" + number, ["level"] = level, ["title"] = title, ["text"] = "Words.",
        ["entries"] = new JsonArray([.. entries.Select(e => (JsonNode)e)]),
    };

    /// <summary>Shaped like Kavita's: a chapter heading with nothing of its own, one ruling waiting, words owed, a section
    /// nothing was compared with, a settled one, a chapter with entries of its own and the code no section covers.</summary>
    static JsonObject Map() => new()
    {
        ["contract"] = "truth-map", ["version"] = 3, ["doc"] = "shop-fsd", ["title"] = "Shop FSD",
        ["review"] = new JsonObject { ["commit"] = "f4abc65c5e04bf2ccdbd681550c92a3ed1b50893" },
        ["sections"] = new JsonArray(
            Section("1", 1, "Home", Entry("conflict", "ruled", "code-right", notes: ["The app shows 20."], statement: "The row shows 20.")),   // D760: with no new sentence it isn't settled
            Section("7", 1, "Reading lists"),
            Section("7.1", 2, "Reading lists screen", Entry("undocumented", "blank", "keep", needsWords: true, onDemand: true, quote: null, notes: ["Selects a card."])),
            Section("7.2", 2, "Reading list details",
                Entry("match", "confirmed"),
                Entry("undocumented", "blank", "keep", needsWords: true, quote: null, notes: ["Remove Read."]),
                Entry("conflict", "blank", notes: ["The filter box appears after 10 items."])),
            Section("7.3", 2, "Sharing"),
            Section("8", 1, "Browse", Entry("undocumented", "blank", "keep", needsWords: true, quote: null, notes: ["A Browse Genres screen."])),
            Section("8.1", 2, "People", Entry("match", "not-a-match", "not-a-match"), Entry("gap", "ruled", "restated", statement: "Only admins see it."))),
        ["undocumented"] = new JsonArray(Entry("undocumented", "blank", "keep", needsWords: true, quote: null, notes: ["Remove OIDC link."])),
    };

    static JsonObject Row(JsonObject page, string number) =>
        page["chapters"]!.AsArray().SelectMany(c => c!["rows"]!.AsArray()).OfType<JsonObject>().Single(r => (string)r["number"]! == number);

    [Fact]
    public void Each_section_counts_what_waits_on_the_pm_once_and_the_backlog_is_marked_apart()
    {
        var page = TruthMapPage.Build(Map(), "Shop");
        // D727 (1): rulings waiting plus kept findings owing the FSD's words; a settled section counts nothing.
        Assert.Equal(2, (int)Row(page, "7.2")["need"]!);
        Assert.Equal(1, (int)Row(page, "7.1")["need"]!);
        Assert.Equal(0, (int)Row(page, "1")["need"]!);
        var none = page["chapters"]!.AsArray().OfType<JsonObject>().Single(c => (string)c["title"]! == "Not in any section")["rows"]![0]!;
        Assert.True((bool)none["backlog"]!);
        Assert.Equal(1, (int)none["need"]!);
    }

    [Fact]
    public void Each_sentence_of_a_section_gets_its_mark_from_the_findings_that_quote_it()
    {
        var map = Map();
        var s72 = map["sections"]!.AsArray().OfType<JsonObject>().Single(x => (string)x["section"]! == "7.2");
        s72["text"] = "A list shows its summary. A filter box appears after 25 items. The owner can share it. Nobody said this one.";
        var entries = s72["entries"]!.AsArray();
        entries[0]!["key"]!["quote"] = "A list shows its summary.";
        entries[2]!["key"]!["quote"] = "A filter box appears after 25 items.";
        entries.Add((JsonNode)Entry("gap", "ruled", "code-right", quote: "The owner can share it.", statement: "Nobody can share it."));
        entries[3]!["jira"] = new JsonObject { ["key"] = "SHOP-7" };
        var row = Row(TruthMapPage.Build(map, "Shop"), "7.2");
        Assert.Equal(["agreed", "needs-you", "ruled-app", "none"], row["sentences"]!.AsArray().Select(x => (string)x!["mark"]!));
        Assert.Equal("Nobody said this one.", (string?)row["sentences"]![3]!["text"]);
        var findings = row["findings"]!.AsArray().OfType<JsonObject>().ToList();
        var shared = findings.Single(f => (string?)f["fsd"] == "The owner can share it.");
        // The sentence it quotes, the ticket its ruling came from, and its identity as a bug proof names it.
        Assert.Equal((2, "SHOP-7", "S-1|The owner can share it."), ((int)shared["sentence"]!, (string)shared["ticket"]!, (string)shared["entry"]!));
        Assert.Null(findings.Single(f => (string)f["kind"]! == "not-in-fsd")["sentence"]);
    }

    [Fact]
    public void Each_list_item_and_table_row_is_its_own_sentence_with_its_own_mark()
    {
        // A bulleted list: each item is quoted and ruled on its own, so each keeps its own mark (never the whole list as one).
        const string text = """
            - The series screen shows the cover, with a Read button.
            - A star button adds the series to Want to Read. It also removes it.
            - The Edit button is shown only to administrators.

            Each type starts with its own file types:

            | Library type | File types |
            |---|---|
            | Manga | Archive, Image |

            Manga series open on the Volumes tab.
            """;
        var marks = TruthMapPage.SentenceMarks(text,
        [
            new JsonObject { ["fsd"] = "The series screen shows the cover, with a Read button.", ["waiting"] = false, ["kind"] = "not-a-match" },
            new JsonObject { ["fsd"] = "A star button adds the series to Want to Read.", ["waiting"] = false, ["kind"] = "agreed" },
            new JsonObject { ["fsd"] = "Manga | Archive, Image", ["waiting"] = true, ["kind"] = "differs" },
        ]);
        Assert.Equal(
        [
            "The series screen shows the cover, with a Read button.", "A star button adds the series to Want to Read.", "It also removes it.",
            "The Edit button is shown only to administrators.", "Each type starts with its own file types:", "Library type | File types",
            "Manga | Archive, Image", "Manga series open on the Volumes tab.",
        ], marks.Select(x => (string)x!["text"]!));
        Assert.Equal(["not-a-match", "agreed", "none", "none", "none", "none", "needs-you", "none"], marks.Select(x => (string)x!["mark"]!));

        // D733: The text tab gets the same text laid out as the FSD page lays it out: the list, the sentence, the table, the
        // sentence, with no marks, and every word of it.
        var blocks = FsdReading.SectionBlocks(text).OfType<JsonObject>().ToList();
        Assert.Equal(["list", "sentences", "table", "sentences"], blocks.Select(b => (string)b["kind"]!));
        Assert.Equal("A star button adds the series to Want to Read. It also removes it.", (string?)blocks[0]["items"]![1]);
        Assert.Equal(["Manga", "Archive, Image"], blocks[2]["rows"]![1]!.AsArray().Select(c => (string)c!));
        Assert.DoesNotContain(blocks, b => b.ContainsKey("mark"));
        Assert.Empty(FsdReading.SectionBlocks(""));
    }

    [Fact]
    public void A_short_sentence_never_takes_the_mark_of_a_longer_quote_that_contains_it()
    {
        var marks = TruthMapPage.SentenceMarks("Yes. The list shows yes or no for each item. Nothing else.",
            [new JsonObject { ["fsd"] = "The list shows yes or no for each item.", ["waiting"] = true, ["kind"] = "differs" }]);
        Assert.Equal(["none", "needs-you", "none"], marks.Select(x => (string)x!["mark"]!));
        // A quote across two whole sentences marks both.
        var f = new JsonObject { ["fsd"] = "A list has a title. The title must be unique.", ["waiting"] = false, ["kind"] = "agreed" };
        marks = TruthMapPage.SentenceMarks("A list has a title. The title must be unique. It has a cover.", [f]);
        Assert.Equal(["agreed", "agreed", "none"], marks.Select(x => (string)x!["mark"]!));
        Assert.Equal(0, (int)f["sentence"]!);
    }

    [Fact]
    public void Each_section_gets_one_status_by_the_rule()
    {
        var page = TruthMapPage.Build(Map(), "Shop");
        Assert.Equal("settled", (string?)Row(page, "1")["sectionStatus"]);
        Assert.Equal("words-needed", (string?)Row(page, "7.1")["sectionStatus"]);
        Assert.Equal("ruling-needed", (string?)Row(page, "7.2")["sectionStatus"]);   // an open conflict wins over the words it also owes
        Assert.Equal("not-checked", (string?)Row(page, "7.3")["sectionStatus"]);
        Assert.Equal("words-needed", (string?)Row(page, "8")["sectionStatus"]);
        Assert.Equal("settled", (string?)Row(page, "8.1")["sectionStatus"]);
        Assert.True((bool)Row(page, "7.2")["needsWords"]!);                 // so the "Words needed" filter still finds it
        Assert.True((bool)Row(page, "8.1")["differsOrMissing"]!);
    }

    [Fact]
    public void A_heading_with_nothing_of_its_own_is_not_a_row_and_sections_are_counted()
    {
        var page = TruthMapPage.Build(Map(), "Shop");
        var numbers = page["chapters"]!.AsArray().SelectMany(c => c!["rows"]!.AsArray()).Select(r => (string)r!["number"]!).ToList();
        Assert.DoesNotContain("7", numbers);
        Assert.Equal(["1", "7.1", "7.2", "7.3", "8", "8.1", ""], numbers);
        Assert.Equal((6, 2), ((int)page["sections"]!, (int)page["settled"]!));   // the code no section covers isn't a section
        Assert.True((bool)Row(page, "8")["whole"]!);
        Assert.Equal("f4abc65", (string?)page["commit"]);
        var last = page["chapters"]!.AsArray().Last()!;
        Assert.Equal(("Not in any section", true), ((string?)last["title"], (bool)last["extra"]!));
    }

    [Fact]
    public void The_one_waiting_ruling_is_named_in_words()
    {
        var waiting = TruthMapPage.Build(Map(), "Shop")["waiting"]!.AsArray();
        var only = Assert.Single(waiting)!;
        Assert.Equal(("7.2", "Reading list details", "The FSD and the app disagree."), ((string?)only["number"], (string?)only["title"], (string?)only["what"]));
    }

    [Fact]
    public void A_finding_carries_its_question_number_for_the_pm_to_say()
    {
        var map = Map();
        var entries = map["sections"]!.AsArray().OfType<JsonObject>().Single(s => (string)s["section"]! == "7.2")["entries"]!.AsArray();
        entries[2]!["n"] = 28;
        var findings = Row(TruthMapPage.Build(map, "Shop"), "7.2")["findings"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.Equal((true, 28), ((bool)findings[0]["waiting"]!, (int?)findings[0]["question"]));
        Assert.Null((int?)findings[2]["question"]);   // an entry with no number says none
    }

    [Fact]
    public void Findings_are_in_words_with_the_waiting_one_first()
    {
        var findings = Row(TruthMapPage.Build(Map(), "Shop"), "7.2")["findings"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.Equal(["differs", "not-in-fsd", "agreed"], findings.Select(f => (string)f["kind"]!));
        Assert.Equal(("The FSD's sentence.", "The filter box appears after 10 items.", "Waiting for a ruling"),
            ((string?)findings[0]["fsd"], (string?)findings[0]["app"]![0], (string?)findings[0]["ruling"]));
        Assert.Equal(("Kept: words still to write", "Confirmed"), ((string?)findings[1]["ruling"], (string?)findings[2]["ruling"]));
        Assert.Empty(findings[2]["app"]!.AsArray());   // a match's notes are the review's checklist, not the app

        var people = Row(TruthMapPage.Build(Map(), "Shop"), "8.1")["findings"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.Equal(("not-in-app", "Ruled: new words", "Only admins see it."), ((string?)people[0]["kind"], (string?)people[0]["ruling"], (string?)people[0]["words"]));
        Assert.Equal(("not-a-match", "Ruled: not a match"), ((string?)people[1]["kind"], (string?)people[1]["ruling"]));
    }

    [Fact]
    public void A_left_out_control_is_read_back_into_its_parts()
    {
        // Written by the review's own code, read back by the same file's rule (D677): the two can't drift apart.
        var written = Stangent.Spec.Fsd.FsdReview.LeftOutNote(new JsonObject { ["kind"] = "menu-entry", ["label"] = "Incognito mode is on. Toggle to turn off.", ["screen"] = "/library/:id/book/:chapterId" });
        var c = Stangent.Spec.Fsd.FsdReview.ReadLeftOutNote(written + " Turns incognito mode off.")!;
        Assert.Equal(("menu entry", "Incognito mode is on. Toggle to turn off.", null, "/library/:id/book/:chapterId", "Turns incognito mode off."), (c.Kind, c.Label, c.Code, c.Screen, c.Does));
        var unlabelled = Stangent.Spec.Fsd.FsdReview.ReadLeftOutNote(Stangent.Spec.Fsd.FsdReview.LeftOutNote(new JsonObject { ["kind"] = "button", ["label"] = null, ["code"] = "closeReader", ["screen"] = "/settings" }))!;
        Assert.Equal(("button", null, "closeReader", "/settings", null), (unlabelled.Kind, unlabelled.Label, unlabelled.Code, unlabelled.Screen, unlabelled.Does));
        Assert.Null(Stangent.Spec.Fsd.FsdReview.ReadLeftOutNote("A Browse Genres screen exists but the FSD does not describe it."));
        Assert.Null(Stangent.Spec.Fsd.FsdReview.ReadLeftOutNote(Stangent.Spec.Fsd.FsdReview.LeftOutNote(new JsonObject { ["kind"] = "screen", ["label"] = "Genres", ["screen"] = "/browse/genres" })));
    }

    [Fact]
    public void A_finding_lists_its_controls_and_keeps_other_notes_as_written()
    {
        var map = Map();
        map["sections"] = new JsonArray(Section("4.2", 2, "Book reader", Entry("undocumented", "blank", "keep", needsWords: true, quote: null, notes:
            ["The FSD doesn't mention the button “Next” on /book. Goes to the next chapter.", "A drawer for notes exists."])));
        var f = Row(TruthMapPage.Build(map, "Shop"), "4.2")["findings"]![0]!;
        var control = f["controls"]![0]!;
        Assert.Equal(("button", "Next", "/book", "Goes to the next chapter."), ((string?)control["kind"], (string?)control["label"], (string?)control["screen"], (string?)control["does"]));
        Assert.Equal("A drawer for notes exists.", (string?)Assert.Single(f["app"]!.AsArray()));
    }

    [Theory]
    [InlineData("flagged", null, false, false, true)]
    [InlineData("not-found", "code-right", false, false, true)]
    [InlineData("unconfirmed", null, false, false, true)]
    [InlineData("blank", null, false, true, false)]   // a listed control nobody ruled on is asked only when a ticket reaches it (D414)
    [InlineData("ruled", "fsd-right", false, false, false)]
    public void What_counts_as_waiting_for_a_ruling(string standing, string? ruling, bool needsWords, bool onDemand, bool waiting)
    {
        var map = Map();
        map["sections"] = new JsonArray(Section("1", 1, "Home", Entry("gap", standing, ruling, needsWords, onDemand, flagged: standing == "flagged" ? "link changed since ruled" : null)));
        map["undocumented"] = new JsonArray();
        var row = Row(TruthMapPage.Build(map, "Shop"), "1");
        Assert.Equal(waiting, (bool)row["needsRuling"]!);
        Assert.Equal(waiting ? "ruling-needed" : "settled", (string?)row["sectionStatus"]);
    }

    [Fact]
    public void A_page_left_out_of_scope_says_out_of_scope_never_settled()
    {
        // D694: a ruled finding on a page fsd.scope leaves out would count as Settled; the page has nothing to settle.
        var map = Map();
        var e = Entry("undocumented", "ruled", "keep", quote: null, notes: ["The FSD doesn't mention the button “Sync” on /settings. Syncs a list."]);
        e["page"] = new JsonObject { ["address"] = "#cbl-import", ["title"] = "Reading List Manager" };
        e["notInScope"] = true;
        map["undocumented"] = new JsonArray(e);
        var page = TruthMapPage.Build(map, "Shop");
        var row = page["chapters"]!.AsArray().Last()!["rows"]![0]!;
        Assert.Equal(TruthMapPage.OutOfScope, (string?)row["sectionStatus"]);
        Assert.Equal((int)TruthMapPage.Build(Map(), "Shop")["settled"]!, (int)page["settled"]!);   // never counted as settled
    }

    [Fact]
    public void Code_on_a_page_left_out_of_scope_is_listed_apart_by_page_never_waiting_and_a_control_names_its_page()
    {
        // D676: Kavita's shape: a control placed in 9.1 Account by its page; two on a page fsd.scope leaves out, one ruled earlier.
        static JsonObject OnPage(JsonObject e, string address, string title, bool outOfScope = false)
        {
            e["page"] = new JsonObject { ["address"] = address, ["title"] = title };
            if (outOfScope) e["notInScope"] = true;
            return e;
        }
        var map = Map();
        map["sections"] = new JsonArray(Section("9.1", 2, "Account", OnPage(Entry("undocumented", "ruled", "keep", quote: null, statement: "Saves the email.",
            notes: ["The FSD doesn't mention the button “Save” on /settings. Saves the new email."]), "#account", "Account")));
        map["undocumented"] = new JsonArray(
            OnPage(Entry("undocumented", "ruled", "keep", quote: null, notes: ["The FSD doesn't mention the button “Sync” on /settings. Syncs a list."]), "#cbl-import", "Reading List Manager", true),
            OnPage(Entry("undocumented", "blank", quote: null, notes: ["The FSD doesn't mention the button “Browse” on /settings."]), "#cbl-import", "Reading List Manager", true));
        var page = TruthMapPage.Build(map, "Shop");
        var control = Row(page, "9.1")["findings"]![0]!["controls"]![0]!;
        Assert.Equal(("#account", "Account"), ((string?)control["page"], (string?)control["pageTitle"]));
        var chapters = page["chapters"]!.AsArray().OfType<JsonObject>().ToList();
        Assert.DoesNotContain(chapters, c => (string?)c["title"] == "Not in any section");
        var outOf = chapters.Single(c => (string?)c["title"] == "Not in scope: pages the FSD leaves out");
        var row = Assert.Single(outOf["rows"]!.AsArray())!;
        Assert.Equal(("Reading List Manager", false), ((string?)row["title"], (bool)row["needsRuling"]!));
        Assert.Equal(["Not in scope: kept on record (ruled kept earlier)", "Not in scope: nothing to answer"],
            row["findings"]!.AsArray().Select(f => (string?)f!["ruling"]).Order(StringComparer.Ordinal));
        Assert.Empty(page["waiting"]!.AsArray());
        Assert.Equal(1, (int)page["sections"]!);    // the list apart is not counted among the sections

        // Two pages the app titles alike are told apart by their address.
        map["undocumented"]!.AsArray().Add(OnPage(Entry("undocumented", "ruled", "keep", quote: null, notes: ["x"]), "#admin-metadata", "Reading List Manager", true));
        var rows = TruthMapPage.Build(map, "Shop")["chapters"]!.AsArray().Last()!["rows"]!.AsArray().Select(r => (string?)r!["title"]);
        Assert.Equal(["Reading List Manager (#admin-metadata)", "Reading List Manager (#cbl-import)"], rows);
    }

    [Fact]
    public void Each_row_says_in_one_line_why_it_has_its_status()
    {
        // D680: the owner couldn't tell why a row is Settled without opening it.
        static JsonObject F(bool waiting = false, bool words = false, string? by = null, string? on = null, bool? committed = null) => new()
        {
            ["waiting"] = waiting, ["needsWords"] = words, ["by"] = by, ["on"] = on, ["committed"] = committed,
        };
        Assert.Equal("2 findings, both answered by Planter PM on 18 Nov 2026.",
            TruthMapPage.Why([F(by: "Planter PM", on: "2026-11-18", committed: true), F(by: "Planter PM", on: "2026-11-18", committed: true)]));
        Assert.Equal("3 of 5 findings wait for a ruling.", TruthMapPage.Why([F(true), F(true), F(true), F(by: "Pat"), F()]));
        Assert.Equal("Its one finding waits for a ruling.", TruthMapPage.Why([F(true)]));
        Assert.Equal("1 kept finding still needs the PM's words of what the code should do.", TruthMapPage.Why([F(words: true), F(by: "Pat")]));
        Assert.Equal("4 findings: 2 answered by Sam and Pat, latest 2 Dec 2026; 2 not asked.",
            TruthMapPage.Why([F(by: "Pat", on: "2026-11-18"), F(by: "Sam", on: "2026-12-02"), F(), F()]));
        Assert.Equal("1 finding, answered by Pat on 1 Dec 2026; 1 answer is not saved yet.",
            TruthMapPage.Why([F(by: "Pat", on: "2026-12-01", committed: false)]));
        Assert.Equal("3 findings, none asked: nothing to answer now.", TruthMapPage.Why([F(), F(), F()]));
        Assert.Equal("No code found to compare these sentences with.", TruthMapPage.Why([]));
    }

    [Fact]
    public void Pages_left_out_of_scope_sit_under_the_heading_the_apps_menu_gives_them()
    {
        // D679: Kavita's menu lists Media under "Server", the three "Metadata Controls" under three headings; Help under none.
        static JsonObject Out(string address, string title, string? group)
        {
            var e = Entry("undocumented", "blank", quote: null, notes: ["x"]);
            e["page"] = new JsonObject { ["address"] = address, ["title"] = title };
            if (group is not null) e["page"]!["group"] = group;
            e["notInScope"] = true;
            return e;
        }
        var map = Map();
        map["sections"] = new JsonArray();
        map["undocumented"] = new JsonArray(
            Out("#admin-media", "Media", "Server"), Out("#admin-public-metadata", "Metadata Controls", "Server"),
            Out("#admin-metadata", "Metadata Controls", "Kavita+"), Out("#admin-mappings-import", "Metadata Controls", "Import"),
            Out("#help", "Help", null));
        var rows = TruthMapPage.Build(map, "Shop")["chapters"]!.AsArray().Last()!["rows"]!.AsArray().OfType<JsonObject>()
            .Select(r => ((string?)r["group"], (string?)r["title"])).ToList();
        Assert.Equal([("Import", "Metadata Controls"), ("Kavita+", "Metadata Controls"), ("Server", "Media"), ("Server", "Metadata Controls"),
            (TruthMapPage.OtherPages, "Help")], rows);
    }

    [Fact]
    public void A_flagged_ruling_says_why_in_words()
    {
        var map = Map();
        map["sections"] = new JsonArray(Section("1", 1, "Home", Entry("gap", "flagged", "code-right", flagged: "link changed since ruled")));
        var f = Row(TruthMapPage.Build(map, "Shop"), "1")["findings"]![0]!;
        Assert.Equal("Look again: the code it points at changed since it was answered", (string?)f["ruling"]);
    }

    // ---- the server ---------------------------------------------------------------------------------------------------

    static string Repo(bool withMap = true)
    {
        var root = Directory.CreateTempSubdirectory("stangent-dash-").FullName;
        var dir = Path.Combine(root, "specs", "fsd", "shop-fsd");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "document.json"), """{"title":"Shop FSD"}""");
        if (withMap) File.WriteAllText(Path.Combine(dir, "truth-map.json"), Map().ToJsonString());
        File.WriteAllText(Path.Combine(root, "stangent.yaml"), "version: 1\n");
        return root;
    }

    static string Tokens() => Path.Combine(RepoRoot.Find(), "design", "tokens.css");

    static async Task<(HttpStatusCode Status, string Body, string? Type)> Get(DashboardServer server, string path, string? host = null)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(server.Url, path));
        if (host is not null) request.Headers.Host = host;
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task The_server_answers_on_127_0_0_1_only_with_the_truth_map_and_the_tokens()
    {
        var root = Repo();
        var pages = Directory.CreateTempSubdirectory("stangent-pages-").FullName;
        File.WriteAllText(Path.Combine(pages, "index.html"), "<!doctype html><title>pages</title>");
        try
        {
            await using var server = await DashboardServer.StartAsync(root, 0, pages, Tokens(), TestContext.Current.CancellationToken);
            Assert.Equal("127.0.0.1", server.Url.Host);
            Assert.NotEqual(0, server.Url.Port);

            var docs = JsonNode.Parse((await Get(server, "/api/docs")).Body)!;
            Assert.Equal("shop-fsd", (string?)docs["docs"]![0]!["id"]);
            Assert.Equal("Shop FSD", (string?)docs["docs"]![0]!["title"]);

            var map = await Get(server, "/api/truth-map/shop-fsd");
            Assert.Equal((HttpStatusCode.OK, "application/json"), (map.Status, map.Type));
            Assert.Equal(6, (int?)JsonNode.Parse(map.Body)!["sections"]);

            Assert.Equal(HttpStatusCode.NotFound, (await Get(server, "/api/truth-map/other")).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await Get(server, "/api/truth-map/..%2F..%2Fstangent.yaml")).Status);
            Assert.Equal(HttpStatusCode.NotFound, (await Get(server, "/api/nothing")).Status);

            var tokens = await Get(server, "/tokens.css");
            Assert.Equal((HttpStatusCode.OK, "text/css"), (tokens.Status, tokens.Type));
            Assert.Equal(File.ReadAllText(Tokens()), tokens.Body);   // the one file, as it is (D672)

            var page = await Get(server, "/truth-map");
            Assert.Equal((HttpStatusCode.OK, "<!doctype html><title>pages</title>"), (page.Status, page.Body));

            // A name that points at this machine from a web page elsewhere is refused.
            Assert.Equal(HttpStatusCode.BadRequest, (await Get(server, "/api/docs", host: "evil.example")).Status);
            Assert.Equal(HttpStatusCode.OK, (await Get(server, "/api/docs", host: $"localhost:{server.Url.Port}")).Status);
        }
        finally
        {
            Directory.Delete(root, true);
            Directory.Delete(pages, true);
        }
    }

    [Fact]
    public async Task Without_built_pages_or_a_truth_map_it_says_so()
    {
        var root = Repo(withMap: false);
        var pages = Directory.CreateTempSubdirectory("stangent-pages-").FullName;
        try
        {
            await using var server = await DashboardServer.StartAsync(root, 0, pages, Tokens(), TestContext.Current.CancellationToken);
            Assert.Empty(JsonNode.Parse((await Get(server, "/api/docs")).Body)!["docs"]!.AsArray());
            var page = await Get(server, "/truth-map");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, page.Status);
            Assert.Contains("npm --prefix tools/dashboard", page.Body);
        }
        finally
        {
            Directory.Delete(root, true);
            Directory.Delete(pages, true);
        }
    }

    [Fact]
    public void Whether_the_app_changed_since_the_comparison_comes_from_git_and_ignores_stangents_own_files()
    {
        var root = Directory.CreateTempSubdirectory("stangent-dash-git-").FullName;
        void Git(params string[] args)
        {
            var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "-c", "user.name=T", "-c", "user.email=t@example.invalid", "-c", "commit.gpgsign=false" }.Concat(args)) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            p.WaitForExit();
        }
        string Head()
        {
            var psi = new ProcessStartInfo("git", "rev-parse HEAD") { WorkingDirectory = root, RedirectStandardOutput = true };
            using var p = Process.Start(psi)!;
            var h = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit();
            return h;
        }
        try
        {
            Git("init", "-q");
            File.WriteAllText(Path.Combine(root, "app.ts"), "a");
            Git("add", "."); Git("commit", "-q", "-m", "app");
            var compared = Head();
            Directory.CreateDirectory(Path.Combine(root, "specs"));
            File.WriteAllText(Path.Combine(root, "specs", "rulings.yaml"), "x");
            Git("add", "."); Git("commit", "-q", "-m", "rulings");
            Assert.False(DashboardServer.CodeChangedSince(root, compared));   // only Stangent's own files changed
            File.WriteAllText(Path.Combine(root, "app.ts"), "b");
            Git("add", "."); Git("commit", "-q", "-m", "app changed");
            Assert.True(DashboardServer.CodeChangedSince(root, compared));
            Assert.Null(DashboardServer.CodeChangedSince(root, null));
            Assert.Null(DashboardServer.CodeChangedSince(root, "0000000"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void The_project_is_named_by_its_folder()
    {
        Assert.Equal("Kavita", DashboardServer.ProjectName("/x/kavita"));
        Assert.Equal("Kavita", DashboardServer.ProjectName("/x/kavita/"));
    }

    [Fact]
    public async Task The_command_prints_one_envelope_with_the_address_and_keeps_serving()
    {
        var root = Repo();
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        var dll = Path.Combine(RepoRoot.Find(), "src", "Stangent.Cli", "bin", dir.Parent!.Name, dir.Name, "stangent.dll");
        var psi = new ProcessStartInfo("dotnet") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { dll, "dashboard" }) psi.ArgumentList.Add(a);
        psi.Environment["STANGENT_TELEMETRY_DIR"] = Path.Combine(root, ".telemetry");
        using var p = Process.Start(psi)!;
        try
        {
            var line = await p.StandardOutput.ReadLineAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            var envelope = JsonNode.Parse(line!)!;
            Assert.True((bool)envelope["ok"]!);
            var url = new Uri((string)envelope["result"]!["url"]!);
            Assert.Equal("127.0.0.1", url.Host);
            Assert.Equal("shop-fsd", (string?)envelope["result"]!["docs"]![0]);
            using var http = new HttpClient();
            var map = JsonNode.Parse(await http.GetStringAsync(new Uri(url, "/api/truth-map/shop-fsd"), TestContext.Current.CancellationToken))!;
            Assert.Equal(2, (int?)map["settled"]);
            Assert.False(p.HasExited);
        }
        finally
        {
            p.Kill(entireProcessTree: true);
            await p.WaitForExitAsync(TestContext.Current.CancellationToken);
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void A_taken_port_is_a_usage_error_not_a_crash()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var root = Repo();
        try
        {
            var ex = Assert.ThrowsAny<IOException>(() => DashboardServer.StartAsync(root, port, root, Tokens(), TestContext.Current.CancellationToken).GetAwaiter().GetResult());
            Assert.NotNull(ex);
        }
        finally { Directory.Delete(root, true); }
    }
}
