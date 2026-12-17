using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Dashboard;
using Stangent.Spec.Fsd;

namespace Stangent.Core.Tests;

/// <summary>D705: ruling from the dashboard, the FSD's words, and Save, on a real imported FSD in a git repo. Each write
/// goes through the CLI's own code; a save commits only the FSD's files under the PM's git name and pushes nothing.</summary>
public sealed class DashboardWritesTests : IDisposable
{
    const string Outline = """
        % Shop
        # 1 Orders
        Orders ship within two days of payment.
        A refund sends the customer an email.
        ## 1.1 Order list
        The order list shows 20 orders per page.
        # 2 Settings
        Settings hold the shop's currency.
        """;

    readonly TempRepo archive = new();
    readonly TempRepo repo;

    public DashboardWritesTests()
    {
        repo = new TempRepo($"version: 1\nfsd: {{ archive: {{ name: a, path: '{archive.Root}', git: false }} }}\n");
        Git("init", "-q");
        Git("config", "user.name", "Pat PM");
        Git("config", "user.email", "pat@example.com");
        Write("src/orders.ts", string.Join("\n", Enumerable.Range(1, 30).Select(i => $"// order line {i}")) + "\n");
        Write("src/config.ts", "// a\n// b\n// c\n");
        Write("web/settings.html", "<p>1</p>\n<p>2</p>\n<p>3</p>\n");
        var file = Path.Combine(Root, "shop.docx");
        File.WriteAllBytes(file, DocxWriter.Write(Outline));
        FsdImport.Import(repo.Repo, file);
        Committed.All(repo.Repo);
        Commit("setup");
        var document = FsdOutline.Load(Root, "shop");
        Write("specs/fsd/shop/review.json", new JsonObject
        {
            ["contract"] = "fsd-review", ["version"] = 2, ["doc"] = "shop", ["commit"] = "c0ffee", ["fsdVersion"] = (string)document["original"]!["hash"]!,
            ["runs"] = new JsonArray(new JsonObject { ["run"] = 1 }, new JsonObject { ["run"] = 2 }),
            ["findings"] = new JsonArray(
                F("conflict", "1", "S-0001", "A refund sends the customer an email.", "No email is sent.", "src/orders.ts:5"),
                F("match", "1.1", "S-0002", "The order list shows 20 orders per page.", "Pages by 20.", "src/config.ts:1"),
                F("undocumented", null, null, null, "A filters screen.", "web/settings.html:3")),
        }.ToJsonString());
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok);
        Commit("review and rulings");
    }

    public void Dispose()
    {
        repo.Dispose();
        archive.Dispose();
    }

    string Root => repo.Root;
    StangentRepo Repo => StangentRepo.Discover(Root);

    static JsonObject F(string state, string? section, string? sectionId, string? quote, string note, params string[] evidence) => new()
    {
        ["state"] = state, ["section"] = section, ["sectionId"] = sectionId, ["fsdQuote"] = quote, ["screen"] = null, ["note"] = note,
        ["evidence"] = new JsonArray([.. evidence.Select(e => (JsonNode)e)]), ["runs"] = new JsonArray(1, 2),
    };

    void Write(string rel, string text)
    {
        var path = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    string Git(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output;
    }

    void Commit(string message)
    {
        Git("add", "-A");
        Git("commit", "-q", "--allow-empty", "-m", message);
    }

    JsonObject Map() => JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(Root, "shop")))!.AsObject();

    /// <summary>The question number of the entry in <c>truth-map.json</c> whose state is <paramref name="state"/>.</summary>
    int Question(string state) => (int)Map()["sections"]!.AsArray().Concat(Map()["undocumented"]!.AsArray())
        .SelectMany(s => s!["entries"] is JsonArray es ? es.AsEnumerable() : [s])
        .First(e => (string?)e!["state"] == state && e["n"] is not null)!["n"]!;

    [Fact]
    public void An_answer_is_written_as_fsd_rule_writes_it_and_shows_as_not_saved_until_save_commits_only_the_fsd()
    {
        var writes = new DashboardWrites(Root);
        var before = PmAnswers.MapId(Map());
        var result = writes.Rule("shop", [Question("conflict")], "code", null, before);
        Assert.Contains("the code is right", (string)result["said"]![0]!, StringComparison.OrdinalIgnoreCase);
        Assert.True((bool)result["rebuilt"]!["ok"]!);
        Assert.Contains("ruling: code-right", File.ReadAllText(Rulings.PathFor(Root, "shop")), StringComparison.Ordinal);

        var changes = writes.Changes("shop");
        Assert.Equal(1, (int)changes["unsavedAnswers"]!);
        Assert.Equal(["specs/fsd/shop/rulings.yaml"], changes["files"]!.AsArray().Select(f => (string)f!));
        Assert.Equal(("Pat PM", 1), ((string?)changes["user"], (int)changes["words"]!["toDraft"]!));   // "the app is right": an AI drafts it

        // A file outside the FSD that is dirty, even staged, stays out of the commit.
        Write("src/config.ts", "// changed by a developer\n");
        Git("add", "src/config.ts");
        var saved = writes.Save("shop");
        Assert.True((bool)saved["saved"]!);
        Assert.Equal("Pat PM", (string?)saved["by"]);
        Assert.Equal("specs/fsd/shop/rulings.yaml", Git("show", "--name-only", "--format=", "HEAD").Trim());
        Assert.Equal("Pat PM", Git("log", "-1", "--format=%an").Trim());
        Assert.Contains("src/config.ts", Git("diff", "--cached", "--name-only"), StringComparison.Ordinal);
        Assert.Equal(0, (int)writes.Changes("shop")["unsavedAnswers"]!);
        Assert.Empty(Git("remote").Trim());   // nowhere to push, and nothing tried

        // Saved twice: nothing to save.
        Assert.False((bool)writes.Save("shop")["saved"]!);
    }

    [Fact]
    public void An_answer_against_an_older_map_is_refused_and_nothing_is_written()
    {
        var writes = new DashboardWrites(Root);
        var yaml = File.ReadAllText(Rulings.PathFor(Root, "shop"));
        var e = Assert.Throws<StangentException>(() => writes.Rule("shop", [Question("conflict")], "code", null, "00000000"));
        Assert.Equal("map_rebuilt", e.Code);
        Assert.Equal(yaml, File.ReadAllText(Rulings.PathFor(Root, "shop")));
        Assert.Equal("map_rebuilt", Assert.Throws<StangentException>(() => writes.Rule("shop", [Question("conflict")], "code", null, null)).Code);
    }

    [Fact]
    public void The_pms_own_words_go_into_the_fsd_the_change_is_shown_old_and_new_and_saved_with_the_answer()
    {
        var writes = new DashboardWrites(Root);
        writes.Rule("shop", [Question("conflict")], null, "A refund sends no email; the shop calls the customer.", PmAnswers.MapId(Map()));
        Assert.Equal(1, (int)writes.Changes("shop")["words"]!["own"]!);

        var words = writes.Words("shop", null, null, null);
        Assert.Single(words["written"]!.AsArray());
        var review = writes.Review("shop");
        Assert.True((bool)review["ok"]!);
        var sentence = Assert.Single(review["sentences"]!.AsArray());
        Assert.Equal("1 Orders", (string?)sentence!["under"]);
        Assert.Equal(["A refund sends the customer an email."], sentence["before"]!.AsArray().Select(s => (string)s!));
        Assert.Equal(["A refund sends no email; the shop calls the customer."], sentence["after"]!.AsArray().Select(s => (string)s!));
        // Whose ruling it is: an answer not saved yet names nobody.
        var from = Assert.Single(sentence["from"]!.AsArray())!;
        Assert.Equal(((string?)null, false), ((string?)from["by"], (bool)from["drafted"]!));

        writes.Save("shop");
        var files = Git("show", "--name-only", "--format=", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Contains("specs/fsd/shop/rulings.yaml", files);
        Assert.Contains(files, f => f.StartsWith("specs/fsd/shop/chapters/", StringComparison.Ordinal));
        Assert.All(files, f => Assert.StartsWith("specs/fsd/shop/", f, StringComparison.Ordinal));
        Assert.Empty(writes.Changes("shop")["files"]!.AsArray());
    }

    [Fact]
    public void A_ruling_saved_earlier_is_named_with_its_author_beside_the_words_it_brings()
    {
        // Ruled and saved long ago in the PM's own words, never written into the FSD: the next write takes it along.
        var writes = new DashboardWrites(Root);
        writes.Rule("shop", [Question("conflict")], null, "A refund sends no email; the shop calls the customer.", PmAnswers.MapId(Map()));
        // Committed as `/stangent:rule` can leave it, or a save from before D760: the page's own Save writes the words too.
        Commit("ruled, words not written");
        TruthMap.Check(Repo, "shop", out _);
        var own = Assert.Single(writes.Changes("shop")["words"]!["ownFrom"]!.AsArray())!;
        Assert.Equal(("1 Orders", "Pat PM"), ((string?)own["where"], (string?)own["by"]));
        Assert.NotNull((string?)own["on"]);

        writes.Words("shop", null, null, null);
        var from = Assert.Single(Assert.Single(writes.Review("shop")["sentences"]!.AsArray())!["from"]!.AsArray())!;
        Assert.Equal("Pat PM", (string?)from["by"]);
    }

    JsonObject Finding(string fsd) => TruthMapPage.Build(Map(), "Shop")["chapters"]!.AsArray().SelectMany(c => c!["rows"]!.AsArray())
        .SelectMany(r => r!["findings"]!.AsArray()).OfType<JsonObject>().Single(f => (string?)f["fsd"] == fsd);
    JsonObject RowOf(string key) => TruthMapPage.Build(Map(), "Shop")["chapters"]!.AsArray().SelectMany(c => c!["rows"]!.AsArray()).OfType<JsonObject>().Single(r => (string?)r["key"] == key);

    /// <summary>D760: Kavita's 9.2 said 500 MB after the PM ruled the app's 100 MB right.</summary>
    [Fact]
    public void The_app_is_right_with_the_new_sentence_changes_the_fsd_in_the_same_save()
    {
        const string old = "A refund sends the customer an email.", now = "A refund sends the customer a text.";
        var writes = new DashboardWrites(Root);
        var before = Chapters();
        var e = Assert.Throws<StangentException>(() => writes.Rule("shop", [Question("conflict")], "code", old, PmAnswers.MapId(Map())));
        Assert.Contains("the sentence the FSD has now", e.Message, StringComparison.Ordinal);
        writes.Rule("shop", [Question("conflict")], "code", now, PmAnswers.MapId(Map()));
        var words = writes.Changes("shop")["words"]!;
        Assert.Equal((1, 0), ((int)words["own"]!, (int)words["toDraft"]!));   // the PM's words, so no AI
        Assert.Equal(("on-save", false, 0), ((string?)Finding(old)["oldWords"], (bool)Finding(old)["needsWords"]!, (int)RowOf("S-0001")["need"]!));

        // Shown old and new before anything is written: the answer can still be undone.
        var sentence = Assert.Single(writes.Review("shop")["sentences"]!.AsArray())!;
        Assert.Equal(("1 Orders", old, now), ((string?)sentence["under"], (string?)sentence["before"]![0], (string?)sentence["after"]![0]));
        Assert.False((bool)sentence["from"]![0]!["drafted"]!);
        Assert.Equal(before, Chapters());

        // A page that showed older answers can't save these.
        Assert.Equal("map_rebuilt", Assert.Throws<StangentException>(() => writes.Save("shop", "00000000")).Code);
        var head = Git("rev-list", "--count", "HEAD").Trim();
        Assert.Equal(1, (int)writes.Save("shop", PmAnswers.MapId(Map()))["words"]!);
        Assert.Equal(int.Parse(head, System.Globalization.CultureInfo.InvariantCulture) + 1, int.Parse(Git("rev-list", "--count", "HEAD"), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(before.Replace(old, now, StringComparison.Ordinal), Chapters());
        Assert.Empty(writes.Changes("shop")["files"]!.AsArray());

        // Settled: the sentence agrees with the app, from the PM's own words, and the next review's refresh keeps it.
        Assert.Equal(("agreed", "Written into the FSD", (string?)null), ((string?)Finding(now)["kind"], (string?)Finding(now)["ruling"], (string?)Finding(now)["oldWords"]));
        Assert.Contains("a ruling that the code is right, in the PM's own words", TruthView.ReadAll(Root, "shop"), StringComparison.Ordinal);
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok);
        Assert.Equal("Written into the FSD", (string?)Finding(now)["ruling"]);
    }

    [Fact]
    public void The_app_is_right_with_no_sentence_says_the_fsd_has_the_old_words_and_waits()
    {
        const string old = "A refund sends the customer an email.";
        var writes = new DashboardWrites(Root);
        writes.Rule("shop", [Question("conflict")], "code", null, PmAnswers.MapId(Map()));
        writes.Save("shop");
        var row = RowOf("S-0001");
        Assert.Equal(("owed", true, 1, TruthMapPage.WordsNeeded), ((string?)Finding(old)["oldWords"], (bool)Finding(old)["needsWords"]!, (int)row["need"]!, (string?)row["sectionStatus"]));
        Assert.Equal("The FSD still has the old words in 1 place where the app was ruled right.", (string?)row["why"]);

        // The sentence given later is a draft on a saved ruling: its author stays, and the next save writes it.
        writes.Rule("shop", [Question("conflict")], "code", "A refund sends the customer a text.", PmAnswers.MapId(Map()));
        Assert.Equal((false, "Pat PM"), ((bool?)Finding(old)["committed"], (string?)Finding(old)["by"]));
        // Left for later again: the saved ruling stands as it was.
        writes.Rule("shop", [Question("conflict")], "code", null, PmAnswers.MapId(Map()));
        Assert.Equal((true, "owed"), ((bool?)Finding(old)["committed"], (string?)Finding(old)["oldWords"]));
        Assert.Empty(writes.Changes("shop")["files"]!.AsArray());
    }

    /// <summary>The app never did it: the FSD shouldn't say it at all.</summary>
    [Fact]
    public void A_sentence_about_something_the_app_doesnt_do_can_be_taken_out()
    {
        const string gap = "Orders ship within two days of payment.";
        var path = Path.Combine(Root, "specs", "fsd", "shop", "review.json");
        var review = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        review["findings"]!.AsArray().Add((JsonNode)F("gap", "1", "S-0001", gap, "No shipping rule.", "src/orders.ts:9"));
        File.WriteAllText(path, review.ToJsonString());
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out _);
        Commit("a gap");
        var writes = new DashboardWrites(Root);
        var before = Chapters();
        // Only for what the app doesn't do: an app that does it differently needs a new sentence.
        Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => writes.Rule("shop", [Question("conflict")], "code", null, PmAnswers.MapId(Map()), takeOut: true)).Code);
        Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => writes.Rule("shop", [Question("gap")], "fsd", null, PmAnswers.MapId(Map()), takeOut: true)).Code);

        writes.Rule("shop", [Question("gap")], "code", null, PmAnswers.MapId(Map()), takeOut: true);
        Assert.Equal((true, "on-save"), ((bool)Finding(gap)["takeOut"]!, (string?)Finding(gap)["oldWords"]));
        var sentence = Assert.Single(writes.Review("shop")["sentences"]!.AsArray())!;
        Assert.Equal((gap, 0), ((string?)sentence["before"]![0], sentence["after"]!.AsArray().Count));
        writes.Rule("shop", [Question("gap")], "clear", null, PmAnswers.MapId(Map()));
        Assert.Empty(writes.Review("shop")["sentences"]!.AsArray());

        writes.Rule("shop", [Question("gap")], "code", null, PmAnswers.MapId(Map()), takeOut: true);
        writes.Save("shop");
        Assert.Equal(before.Replace(gap + "\n\n", "", StringComparison.Ordinal), Chapters());
        // On record: what it said and who ruled, nothing owed.
        var f = Finding(gap);
        Assert.Equal((true, false, "Pat PM", "Ruled: the app is right, and the sentence was taken out of the FSD"), ((bool)f["takenOut"]!, (bool)f["needsWords"]!, (string?)f["by"], (string?)f["ruling"]));
        Assert.Equal((0, 0), ((int)writes.Changes("shop")["words"]!["own"]!, (int)writes.Changes("shop")["words"]!["toDraft"]!));

        // The same review doesn't bring it back; an FSD that says it again asks again.
        Rulings.Refresh(Repo, "shop");
        Assert.Equal((true, (string?)null), (Entry().TakenOut, Entry().Flagged));
        Commit("refresh");
        var chapter = Directory.GetFiles(FsdChapters.Dir(FsdImport.DocDir(Root, "shop")), "*.md").Single(x => File.ReadAllText(x).Contains("A refund sends", StringComparison.Ordinal));
        File.WriteAllText(chapter, File.ReadAllText(chapter).Replace("A refund sends", gap + "\n\nA refund sends", StringComparison.Ordinal));
        Commit("said again");
        Rulings.Refresh(Repo, "shop");
        Assert.Equal((false, (string?)null, Rulings.SaidAgain), (Entry().TakenOut, Entry().Ruling, Entry().Flagged));

        RulingEntry Entry() => Rulings.Load(Root, "shop").File!.All.Single(x => x.KeyQuote == gap);
    }

    [Fact]
    public void A_save_that_fails_half_way_puts_the_fsd_and_the_answers_back()
    {
        var writes = new DashboardWrites(Root);
        writes.Rule("shop", [Question("conflict")], "code", "A refund sends the customer a text.", PmAnswers.MapId(Map()));
        var (chapters, rulings) = (Chapters(), File.ReadAllText(Rulings.PathFor(Root, "shop")));
        // A commit that can't be made: another git is using the repo.
        Write(".git/refs/heads/" + Git("rev-parse", "--abbrev-ref", "HEAD").Trim() + ".lock", "");
        Assert.Equal("git_failed", Assert.Throws<StangentException>(() => writes.Save("shop")).Code);
        Assert.Equal((chapters, rulings), (Chapters(), File.ReadAllText(Rulings.PathFor(Root, "shop"))));
        File.Delete(Assert.Single(Directory.GetFiles(Path.Combine(Root, ".git", "refs", "heads"), "*.lock")));
        Assert.Equal(1, (int)writes.Save("shop")["words"]!);
    }

    [Fact]
    public void Words_about_code_no_section_covers_wait_for_the_section_the_pm_picks()
    {
        var writes = new DashboardWrites(Root);
        var n = Question("undocumented");
        writes.Rule("shop", [n], "keep", "The settings page has a filters screen.", PmAnswers.MapId(Map()));
        var place = Assert.Single(writes.Changes("shop")["words"]!["toPlace"]!.AsArray());
        Assert.Equal((n, "The settings page has a filters screen."), ((int?)place!["question"], (string?)place["words"]));
        // D781: the truth map says so too, and counts it: it isn't in the FSD yet.
        JsonObject Asked() => TruthMapPage.Build(Map(), "shop")["chapters"]!.AsArray().SelectMany(c => c!["rows"]!.AsArray()).Single(r => r!["findings"]!.AsArray().Any(f => (int?)f!["question"] == Question("undocumented")))!.AsObject();
        Assert.Equal((1, true), ((int)Asked()["need"]!, (bool)Asked()["findings"]![0]!["needsPlace"]!));

        // Without a section nothing is placed: it is listed, never guessed.
        Assert.Empty(writes.Words("shop", null, null, null)["written"]!.AsArray());
        Assert.Single(writes.Words("shop", "S-0003", n, PmAnswers.MapId(Map()))["written"]!.AsArray());
        Assert.Contains("The settings page has a filters screen.", string.Concat(Directory.GetFiles(FsdChapters.Dir(FsdImport.DocDir(Root, "shop")), "*.md").Select(File.ReadAllText)), StringComparison.Ordinal);
    }

    /// <summary>D781: the limit to suggest: by similar steps until this document has a drafting run of its own, then by what that cost.</summary>
    [Fact]
    public void The_suggested_spending_limit_goes_by_the_last_drafting_run_when_there_is_one()
    {
        (double, double, int?) Guide(int n)
        {
            var g = FsdWrite.DraftGuide(Root, "shop", n);
            return ((double)g["suggestedUsd"]!, (double)g["eachUsd"]!, (int?)g["lastRun"]?["sentences"]);
        }
        Assert.Equal((2.0, 0.12, null), Guide(16));
        Assert.Equal((0.5, 0.12, null), Guide(1));   // never so low that one call runs out
        var state = Path.Combine(".stangent", "fsd", "shop", "write", "state.json");
        Write(state, new JsonObject { ["entries"] = new JsonArray(1, 2, 3, 4), ["usage"] = (Stangent.Spec.Pages.Usage.None with { Calls = 1, CostUsd = 0.8 }).ToJson() }.ToJsonString());
        Assert.Equal((5.0, 0.2, 4), Guide(16));   // 16 at $0.20, half as much again, to the next half dollar
    }

    /// <summary>Two behaviours: one the review's undocumented finding is about, one it never listed; and shared code.</summary>
    string Flows()
    {
        var flows = new JsonArray();
        foreach (var (id, kind, at) in new[] { ("click-filters", "click", "web/settings.html:3"), ("click-export", "click", "web/settings.html:1"), ("shared-mail", "shared", "src/config.ts:2") })
        {
            Write($"specs/areas/settings/{id}.json", new JsonObject
            {
                ["contract"] = "flows", ["version"] = 9, ["id"] = id, ["name"] = id, ["kind"] = kind, ["start"] = new JsonObject { ["at"] = at },
                ["actor"] = new JsonObject { ["who"] = "anyone" }, ["steps"] = new JsonArray(), ["exits"] = new JsonArray(), ["scenarios"] = new JsonArray(),
            }.ToJsonString());
            flows.Add((JsonNode)new JsonObject { ["id"] = id, ["name"] = id, ["kind"] = kind, ["file"] = $"specs/areas/settings/{id}.json" });
        }
        Write("specs/areas.yaml", "areas:\n- name: 'Settings'\n");
        Write("specs/flows/index.json", new JsonObject { ["flows"] = flows }.ToJsonString());
        Commit("flows");
        return Stangent.Spec.Tests.TestPages.Load(Root).MapId;
    }

    /// <summary>D764: words given on a section's page go into that section at the save; the PM isn't asked again where.</summary>
    [Fact]
    public void Words_about_something_the_review_found_under_a_section_go_into_it_at_the_save()
    {
        var path = Path.Combine(Root, "specs", "fsd", "shop", "review.json");
        var review = JsonNode.Parse(File.ReadAllText(path))!;
        (review["findings"]![2]!["section"], review["findings"]![2]!["sectionId"]) = ("2", "S-0003");
        File.WriteAllText(path, review.ToJsonString());
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out _);
        Commit("found under Settings");
        var writes = new DashboardWrites(Root);
        writes.Rule("shop", [Question("undocumented")], "keep", "The settings page has a filters screen.", PmAnswers.MapId(Map()));
        var words = writes.Changes("shop")["words"]!;
        Assert.Equal((0, 1, "2 Settings"), (words["toPlace"]!.AsArray().Count, (int)words["own"]!, (string?)Assert.Single(words["ownFrom"]!.AsArray())!["where"]));
        // Shown before it is saved, as every sentence is.
        Assert.Contains("The settings page has a filters screen.", writes.Review("shop").ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain("filters screen", Chapters(), StringComparison.Ordinal);
        Assert.Equal(1, (int)writes.Save("shop")["words"]!);
        Assert.Contains("The settings page has a filters screen.", Chapters(), StringComparison.Ordinal);
        Assert.Equal("S-0003", Rulings.Load(Root, "shop").File!.All.Single(e => e.WrittenFrom is not null).KeySection);
    }

    /// <summary>D767: the section the PM picks goes with the answer: nothing is in the FSD until the save, and the answer can be undone.</summary>
    [Fact]
    public void Words_go_into_the_section_picked_with_them_at_the_save_and_not_before()
    {
        var writes = new DashboardWrites(Root);
        const string Says = "The settings page has a filters screen.";
        string Refused(string? section, string answer = "keep", string? words = Says, string state = "undocumented") =>
            Assert.Throws<StangentException>(() => writes.Rule("shop", [Question(state)], answer, words, PmAnswers.MapId(Map()), section: section)).Code;
        var before = File.ReadAllText(Rulings.PathFor(Root, "shop"));
        Assert.Equal("bad_answer", Refused("S-0099"));
        Assert.Equal("bad_answer", Refused("S-0003", "remove", null));
        Assert.Equal("bad_answer", Refused("S-0003", "code", "No email is sent.", "conflict"));
        Assert.Equal(before, File.ReadAllText(Rulings.PathFor(Root, "shop")));

        JsonObject Found() => Map()["undocumented"]!.AsArray().OfType<JsonObject>().Single();
        writes.Rule("shop", [Question("undocumented")], "keep", Says, PmAnswers.MapId(Map()), section: "S-0003");
        Assert.Equal(("S-0003", false), ((string?)Found()["goesIn"], (bool?)Found()["committed"]));
        var words = writes.Changes("shop")["words"]!;
        Assert.Equal((0, "2 Settings"), (words["toPlace"]!.AsArray().Count, (string?)Assert.Single(words["ownFrom"]!.AsArray())!["where"]));
        Assert.DoesNotContain(Says, Chapters(), StringComparison.Ordinal);
        writes.Rule("shop", [Question("undocumented")], "clear", null, PmAnswers.MapId(Map()));
        Assert.Equal((null, null), ((string?)Found()["goesIn"], (string?)Found()["ruling"]));

        // A review in between keeps it; the save puts the sentence at the end of that section.
        writes.Rule("shop", [Question("undocumented")], "keep", Says, PmAnswers.MapId(Map()), section: "S-0003");
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok);
        Assert.Equal("S-0003", (string?)Found()["goesIn"]);
        Assert.Contains(Says, writes.Review("shop").ToJsonString(), StringComparison.Ordinal);
        Assert.Equal(1, (int)writes.Save("shop")["words"]!);
        Assert.Contains(Says, Chapters(), StringComparison.Ordinal);
        var written = Rulings.Load(Root, "shop").File!.All.Single(e => e.WrittenFrom is not null);
        Assert.Equal(("S-0003", null), (written.KeySection, written.GoesIn));
        Assert.Empty(writes.Changes("shop")["files"]!.AsArray());
    }

    /// <summary>D782: a sentence about something its feature lists under a section goes in there at the save; nobody is asked for the section.</summary>
    [Fact]
    public void Words_go_into_the_section_their_feature_is_listed_under_without_asking()
    {
        const string says = "The settings page has a filters screen.";
        Flows();
        Write("specs/groups.yaml", "behaviours:\n  click-filters: 'S-0003'\n");
        Rulings.Refresh(Repo, "shop");   // the review's finding on the filters links to its behaviour, now that there is one
        TruthMap.Check(Repo, "shop", out _);
        Commit("groups");
        var writes = new DashboardWrites(Root);
        writes.Rule("shop", [Question("undocumented")], "keep", says, PmAnswers.MapId(Map()));
        Assert.Null((string?)Map()["undocumented"]![0]!["key"]!["section"]);   // the review found it under none
        var words = writes.Changes("shop")["words"]!;
        Assert.Equal((0, 1, "2 Settings"), (words["toPlace"]!.AsArray().Count, (int)words["own"]!, (string?)Assert.Single(words["ownFrom"]!.AsArray())!["where"]));
        var row = TruthMapPage.Build(Map(), "Shop", TruthMapPage.Features.Read(Repo))["chapters"]!.AsArray().SelectMany(c => c!["rows"]!.AsArray()).Single(r => (string?)r!["key"] == "S-0003")!;
        var f = Assert.Single(row["findings"]!.AsArray(), x => (string?)x!["words"] == says)!;
        Assert.Equal((false, false), ((bool)f["needsPlace"]!, (bool)f["needsWords"]!));

        // Shown before it is saved, as a new sentence; then it is at the end of that section.
        var shown = Assert.Single(writes.Review("shop")["sentences"]!.AsArray())!;
        Assert.Equal(("2 Settings", says), ((string?)shown["under"], (string?)shown["after"]![0]));
        Assert.Empty(shown["before"]!.AsArray());   // the page then says "Nothing: new words."
        Assert.DoesNotContain(says, Chapters(), StringComparison.Ordinal);
        Assert.Equal(1, (int)writes.Save("shop")["words"]!);
        Assert.Contains(says, Chapters()[Chapters().IndexOf("Settings hold", StringComparison.Ordinal)..], StringComparison.Ordinal);
    }

    /// <summary>D764: the same button, named by its words in the review and by what it runs in the flows, is one thing on the page.</summary>
    [Fact]
    public void A_finding_names_the_behaviours_that_start_on_the_lines_it_cites_and_the_pms_own_answer_is_marked()
    {
        var map = Flows();   // the review's finding was linked before there were flows, so only its line says which behaviour it is
        List<JsonObject> Found()
        {
            var page = TruthMapPage.Build(Map(), "Shop", TruthMapPage.Features.Read(Repo));
            return [.. page["chapters"]!.AsArray().SelectMany(c => c!["rows"]!.AsArray()).Concat(page["features"]!.AsArray().Select(f => f!["row"])).SelectMany(r => r!["findings"]!.AsArray()).OfType<JsonObject>()];
        }
        Assert.NotEqual("flow", (string?)Map()["undocumented"]![0]!["link"]!["kind"]);
        var filters = Found().Single(f => (string?)f["kind"] == "not-in-fsd");
        Assert.Equal(("[\"click-filters\"]", false), (filters["flows"]!.ToJsonString(), (bool)filters["own"]!));
        // A finding on a sentence cites lines of many things: never taken for them.
        Assert.All(Found().Where(f => (string?)f["kind"] != "not-in-fsd"), f => Assert.Empty(f["flows"]!.AsArray()));

        new DashboardWrites(Root).RuleOn("shop", "flow:click-export", "remove", map);
        Assert.Equal("[\"click-export\"]", Found().Single(f => (bool)f["own"]!)["flows"]!.ToJsonString());
    }

    string Chapters() => string.Concat(Directory.GetFiles(FsdChapters.Dir(FsdImport.DocDir(Root, "shop")), "*.md").Select(File.ReadAllText));

    [Fact]
    public void A_sentence_for_a_behaviour_the_review_never_listed_links_it_to_the_section_and_outlives_the_next_review()
    {
        var map = Flows();
        var writes = new DashboardWrites(Root);
        Assert.Single(writes.Place("shop", "click-export", "S-0003", " Settings can be exported to a file. ", map)["written"]!.AsArray());
        Assert.Contains("Settings can be exported to a file.", Chapters(), StringComparison.Ordinal);

        // The test map now has it under that section, linked by its own sentence.
        var linked = Stangent.Spec.Tests.TestPages.Load(Root).Areas.SelectMany(a => a.Flows).Single(f => f.Id == "click-export");
        var link = Assert.Single(Stangent.Spec.Tests.TestPages.Linked(linked));
        Assert.Equal(("S-0003", "Settings can be exported to a file."), (link.Section, link.Sentence));

        // Save commits it with the FSD's files, and a refresh from the same review keeps it.
        Assert.True((bool)writes.Review("shop")["ok"]!);
        writes.Save("shop");
        Assert.Empty(writes.Changes("shop")["files"]!.AsArray());
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok);
        Assert.Single(Stangent.Spec.Tests.TestPages.Linked(Stangent.Spec.Tests.TestPages.Load(Root).Areas.SelectMany(a => a.Flows).Single(f => f.Id == "click-export")));
    }

    /// <summary>D759: the section says it, and no ruling holds that sentence: never written a second time.</summary>
    [Fact]
    public void A_sentence_the_section_has_already_is_linked_not_written_again()
    {
        var file = Directory.GetFiles(FsdChapters.Dir(FsdImport.DocDir(Root, "shop")), "*.md").Single(f => File.ReadAllText(f).Contains("S-0003", StringComparison.Ordinal));
        File.AppendAllText(file, "\nSettings can be **exported** to a file. Only an admin can do it.\n\n| Setting | What it does |\n| --- | --- |\n| Export | Saves every setting to a file |\n");
        Commit("the FSD says it");
        Rulings.Refresh(Repo, "shop");
        Commit("rulings");
        var map = Flows();
        var writes = new DashboardWrites(Root);
        var chapters = Chapters();
        StangentException Refused(string words) => Assert.Throws<StangentException>(() => writes.Place("shop", "click-export", "S-0003", words, map));
        // Only part of what is typed is there: which part is said, and nothing is written.
        Assert.Contains("already says “Only an admin can do it.”", Refused("Exports hold every setting. Only an admin can do it.").Message, StringComparison.Ordinal);
        Assert.Equal(chapters, Chapters());

        // The same words, whatever the marks, capitals or last full stop.
        var done = writes.Place("shop", "click-export", "S-0003", "settings can be exported to a file", map);
        Assert.Equal(("linked", chapters), ((string?)done["written"]![0]!["how"], Chapters()));
        Assert.Contains("no words were added", (string?)done["summary"], StringComparison.Ordinal);
        Stangent.Spec.Tests.TestPages.SpecLink Link() => Assert.Single(Stangent.Spec.Tests.TestPages.Linked(Stangent.Spec.Tests.TestPages.Load(Root).Areas.SelectMany(a => a.Flows).Single(f => f.Id == "click-export")));
        Assert.Equal("S-0003", Link().Section);
        Assert.Equal("said_already", Refused("Settings can be exported to a file.").Code);
        Assert.Equal("linked", (string?)writes.Place("shop", "click-filters", "S-0003", "Saves every setting to a file.", map)["written"]![0]!["how"]);

        // Save commits the links, and the next review's refresh keeps them.
        Assert.True((bool)writes.Review("shop")["ok"]!);
        writes.Save("shop");
        Assert.Empty(writes.Changes("shop")["files"]!.AsArray());
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok);
        Assert.Equal("S-0003", Link().Section);
        Assert.Contains("Linked by the PM to a sentence the FSD already had", string.Concat(Directory.GetFiles(Path.Combine(Root, "specs", "fsd", "shop"), "*.md", SearchOption.AllDirectories).Select(File.ReadAllText)), StringComparison.Ordinal);
    }

    /// <summary>D762: one answer for a whole feature the FSD leaves out, here both behaviours under the name a person gave them.</summary>
    [Fact]
    public void An_answer_on_a_whole_feature_is_taken_back_saved_and_outlives_the_next_review()
    {
        var map = Flows();
        Write("specs/groups.yaml", "behaviours:\n  click-export: 'Exporting'\n  click-filters: 'Exporting'\n");
        Rulings.Refresh(Repo, "shop");   // the review's finding on the filters links to its behaviour, now that there is one
        TruthMap.Check(Repo, "shop", out _);
        Commit("groups");
        var writes = new DashboardWrites(Root);
        const string On = "feature:named exporting";
        RulingEntry? Own() => Rulings.Load(Root, "shop").File!.Undocumented.SingleOrDefault(e => e.KeyLink == On);
        JsonObject Feature() => TruthMapPage.Build(Map(), "Shop", TruthMapPage.Features.Read(Repo))["features"]!.AsArray().OfType<JsonObject>().Single();

        // Asked once, before anything is written; the review's own finding on what is in it goes with that answer.
        Assert.Equal((true, 1, true), ((bool)Feature()["question"]!["waiting"]!, (int)Feature()["row"]!["need"]!, (bool)Feature()["row"]!["findings"]![0]!["follows"]!));
        var before = File.ReadAllText(Rulings.PathFor(Root, "shop"));
        writes.RuleOn("shop", On, "remove", map);
        Assert.Equal(("remove", 0), (Own()!.Ruling, (int)Feature()["row"]!["need"]!));
        writes.RuleOn("shop", On, "clear", map);
        Assert.Null(Own());
        Assert.Equal(before[before.IndexOf("contract:", StringComparison.Ordinal)..], File.ReadAllText(Rulings.PathFor(Root, "shop")) is var after ? after[after.IndexOf("contract:", StringComparison.Ordinal)..] : "");

        writes.RuleOn("shop", On, "remove", map);
        Assert.Equal(1, (int)writes.Changes("shop")["unsavedAnswers"]!);
        writes.Save("shop");
        Rulings.Refresh(Repo, "shop");
        TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok);
        Assert.Equal(("remove", null), (Own()!.Ruling, Own()!.NotFound));
        Assert.Equal("Ruled: take it out of the app", (string?)Feature()["question"]!["ruling"]);
        Assert.Empty(FsdWrite.Preview(Repo, "shop")["listed"]!.AsArray());   // no sentence is owed for it

        // Its sentence instead, which changes the saved ruling (D763): the feature is that section's from then on, with everything in it.
        Assert.Single(writes.Place("shop", On, "S-0003", "Settings can be exported to a file.", map)["written"]!.AsArray());
        Assert.Empty(TruthMapPage.Build(Map(), "Shop", TruthMapPage.Features.Read(Repo))["features"]!.AsArray());
        var groups = Stangent.Spec.Groups.BehaviourGroups.Build(Root, Stangent.Spec.Tests.TestPages.Load(Root));
        Assert.All(groups.Places.Values, p => Assert.Equal("shop S-0003", p.Group!.Id));
    }

    /// <summary>Once answered, a behaviour's row is undone by its number, as any ruling is: that too leaves nothing behind that asks.</summary>
    [Fact]
    public void An_answer_on_one_behaviour_taken_back_from_its_row_leaves_no_question_behind()
    {
        var map = Flows();
        var writes = new DashboardWrites(Root);
        const string On = "flow:click-export";
        JsonObject? Row() => Map()["undocumented"]!.AsArray().OfType<JsonObject>().SingleOrDefault(e => (string?)e["key"]!["link"] == On);
        writes.RuleOn("shop", On, "remove", map);
        Assert.Equal("remove", (string?)Row()!["ruling"]);
        writes.Rule("shop", [(int)Row()!["n"]!], "clear", null, PmAnswers.MapId(Map()));
        Assert.Null(Row());
        Assert.DoesNotContain(Rulings.Load(Root, "shop").File!.Undocumented, e => e.KeyLink == On);
        Assert.Equal(0, (int)writes.Changes("shop")["unsavedAnswers"]!);
    }

    /// <summary>Two such answers are the same lines but for the name, so git's line matching gave the new one to whoever saved the one gone.</summary>
    [Fact]
    public void An_answer_where_a_saved_one_was_taken_back_is_not_saved_yet_and_can_be_undone()
    {
        var map = Flows();
        var writes = new DashboardWrites(Root);
        JsonObject? Row(string id) => Map()["undocumented"]!.AsArray().OfType<JsonObject>().SingleOrDefault(e => (string?)e["key"]!["link"] == "flow:" + id);
        writes.RuleOn("shop", "flow:click-export", "remove", map);
        Assert.True((bool)writes.Review("shop")["ok"]!);
        writes.Save("shop");
        Assert.Equal((true, "Pat PM"), ((bool?)Row("click-export")!["committed"], (string?)Row("click-export")!["by"]));

        Git("config", "user.name", "Sam PM");
        writes.RuleOn("shop", "flow:click-export", "clear", map);
        writes.RuleOn("shop", "flow:click-filters", "remove", map);
        Assert.Null(Row("click-export"));
        Assert.Equal((false, null), ((bool?)Row("click-filters")!["committed"], (string?)Row("click-filters")!["by"]));
        Assert.Equal(1, (int)writes.Changes("shop")["unsavedAnswers"]!);
        Assert.True((bool)writes.Review("shop")["ok"]!);
        writes.Save("shop");
        Assert.Equal((true, "Sam PM"), ((bool?)Row("click-filters")!["committed"], (string?)Row("click-filters")!["by"]));
    }

    [Fact]
    public void An_answer_on_a_feature_that_isnt_there_or_isnt_an_answer_is_refused_and_nothing_is_written()
    {
        var map = Flows();
        var writes = new DashboardWrites(Root);
        var rulings = File.ReadAllText(Rulings.PathFor(Root, "shop"));
        string Refused(string? on, string? answer, string? id) => Assert.Throws<StangentException>(() => writes.RuleOn("shop", on, answer, id)).Code;
        Assert.Equal("no_feature", Refused("feature:gone", "remove", map));
        Assert.Equal("no_behaviour", Refused("flow:click-gone", "remove", map));
        Assert.Equal("usage", Refused("click-export", "remove", map));
        Assert.Equal("bad_answer", Refused("flow:click-export", "keep", map));   // keep needs its sentence: that is Place's
        Assert.Equal("bad_answer", Refused("flow:click-export", "keep-silent", map));   // D763: no answer keeps it and says nothing
        Assert.Equal("bad_answer", Refused("flow:click-export", "clear", map));
        Assert.Equal("stale_map", Refused("flow:click-export", "remove", "0ld"));
        Assert.Equal(rulings, File.ReadAllText(Rulings.PathFor(Root, "shop")));
    }

    [Fact]
    public void A_sentence_that_cant_go_in_is_refused_with_why_and_nothing_is_written()
    {
        var map = Flows();
        var writes = new DashboardWrites(Root);
        var (chapters, rulings) = (Chapters(), File.ReadAllText(Rulings.PathFor(Root, "shop")));
        string Refused(string? flow, string? section, string? words, string? id) => Assert.Throws<StangentException>(() => writes.Place("shop", flow, section, words, id)).Code;
        Assert.Equal("usage", Refused("click-export", "", "Words.", map));
        Assert.Equal("usage", Refused("click-export", "S-0003", "  ", map));
        Assert.Equal("usage", Refused("click-export", "S-0099", "Words.", map));
        Assert.Equal("stale_map", Refused("click-export", "S-0003", "Words.", "0ld"));
        Assert.Equal("no_behaviour", Refused("click-gone", "S-0003", "Words.", map));
        Assert.Equal("no_behaviour", Refused("shared-mail", "S-0003", "Words.", map));
        Assert.Equal("bad_words", Refused("click-export", "S-0003", "# A heading", map));
        Assert.Equal("said_already", Refused("click-export", "S-0002", "The order list shows 20 orders per page.", map));
        Assert.Equal((chapters, rulings), (Chapters(), File.ReadAllText(Rulings.PathFor(Root, "shop"))));
    }

    [Fact]
    public void A_sentence_given_later_to_a_committed_keep_counts_as_an_answer_not_saved_yet()
    {
        // A keep ruled before D417 and committed, owing its words: only its statement line changes when the PM answers.
        var path = Rulings.PathFor(Root, "shop");
        var lines = File.ReadAllLines(path).ToList();
        var at = lines.FindIndex(l => l.Contains("state: \"undocumented\"", StringComparison.Ordinal));
        var ruling = lines.FindIndex(at, l => l.TrimStart().StartsWith("ruling:", StringComparison.Ordinal));
        lines[ruling] = lines[ruling][..(lines[ruling].IndexOf("ruling", StringComparison.Ordinal) + 6)] + ": keep";
        File.WriteAllLines(path, lines);
        TruthMap.Check(Repo, "shop", out _);
        Commit("a bare keep, as before D417");

        var writes = new DashboardWrites(Root);
        Assert.Equal(0, (int)writes.Changes("shop")["unsavedAnswers"]!);
        writes.Rule("shop", [Question("undocumented")], "keep", "The settings page has a filters screen.", PmAnswers.MapId(Map()));
        Assert.Equal(1, (int)writes.Changes("shop")["unsavedAnswers"]!);
        // The words are the draft; the keep stays its author's, so the page offers "write again", never an Undo that clears it.
        var entry = Map()["undocumented"]!.AsArray().Single()!;
        Assert.Equal((false, "Pat PM"), ((bool?)entry["committed"], (string?)entry["by"]));
    }

    /// <summary>D676 writes down who made a ruling before code moved it; that says nothing of words given since (D767).</summary>
    [Fact]
    public void New_words_on_a_ruling_code_moved_are_not_saved_until_they_are()
    {
        var path = Rulings.PathFor(Root, "shop");
        var lines = File.ReadAllLines(path).ToList();
        var ruling = lines.FindIndex(lines.FindIndex(l => l.Contains("state: \"undocumented\"", StringComparison.Ordinal)), l => l.TrimStart().StartsWith("ruling:", StringComparison.Ordinal));
        var indent = lines[ruling][..lines[ruling].IndexOf("ruling", StringComparison.Ordinal)];
        lines[ruling] = indent + "ruling: keep";
        lines.Insert(ruling, indent + "carriedFrom: {\"ruling\":\"keep\",\"by\":\"Pat PM\",\"on\":\"2026-11-18\",\"commit\":\"abc1234\"}");
        File.WriteAllLines(path, lines);
        TruthMap.Check(Repo, "shop", out _);
        Commit("moved by code");
        var writes = new DashboardWrites(Root);
        (bool?, string?) Who() => Map()["undocumented"]!.AsArray().Single()! is var e ? ((bool?)e["committed"], (string?)e["by"]) : default;
        Assert.Equal((true, "Pat PM"), Who());
        writes.Rule("shop", [Question("undocumented")], "keep", "The settings page has a filters screen.", PmAnswers.MapId(Map()));
        Assert.Equal((false, "Pat PM"), Who());
        Assert.Equal(1, (int)writes.Changes("shop")["unsavedAnswers"]!);
        Commit("saved");
        TruthMap.Check(Repo, "shop", out _);
        Assert.Equal((true, "Pat PM"), Who());
    }

    [Fact]
    public void A_ruling_code_moved_stays_its_authors_even_with_its_lines_not_committed()
    {
        // D676 re-sorts rulings by page, so a moved entry's lines are new to git blame; its carriedFrom says who ruled.
        var e = new RulingEntry
        {
            State = "conflict", Ruling = "restated", Statement = "The shop calls the customer.", RulingLine = 40, StatementLine = 41,
            CarriedFrom = new JsonObject { ["ruling"] = "restated", ["by"] = "Pat PM", ["on"] = "2026-11-18", ["commit"] = "abc1234" },
        };
        Assert.Equal(new TruthMap.Person(true, "Pat PM", "2026-11-18", "abc1234"), TruthMap.Who(e, null, new Dictionary<int, TruthMap.BlameLine>()));
    }

    [Fact]
    public void Save_needs_a_git_name_and_the_paid_draft_needs_a_typed_limit()
    {
        var writes = new DashboardWrites(Root);
        writes.Rule("shop", [Question("conflict")], "fsd", null, PmAnswers.MapId(Map()));
        Git("config", "user.name", "");
        Assert.Equal("no_git_name", Assert.Throws<StangentException>(() => writes.Save("shop")).Code);
        Assert.Contains("specs/fsd/shop/rulings.yaml", Git("status", "--porcelain"), StringComparison.Ordinal);   // nothing committed

        foreach (var limit in new string?[] { null, "", "0", "-1", "abc", "none", "1000" })
            Assert.Equal("usage", Assert.Throws<StangentException>(() => writes.StartDraft("shop", limit)).Code);
    }

    [Fact]
    public void The_ai_scripts_are_found_beside_a_build_from_stangents_own_repo()
    {
        var scripts = DashboardWrites.ScriptsDir();
        Assert.NotNull(scripts);
        Assert.True(File.Exists(Path.Combine(scripts, "fsd-write-run.sh")));
    }

    static async Task<HttpStatusCode> Post(DashboardServer server, string path, string body, bool header = true, string? origin = null, string type = "application/json")
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server.Url, path)) { Content = new StringContent(body, Encoding.UTF8, type) };
        if (header) request.Headers.Add(DashboardServer.WriteHeader, "dashboard");
        if (origin is not null) request.Headers.Add("Origin", origin);
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        return response.StatusCode;
    }

    [Fact]
    public async Task A_write_is_refused_unless_it_comes_from_the_dashboards_own_pages()
    {
        var pages = Directory.CreateTempSubdirectory("stangent-pages-").FullName;
        try
        {
            await using var server = await DashboardServer.StartAsync(Root, 0, pages, Path.Combine(RepoRoot.Find(), "design", "tokens.css"), TestContext.Current.CancellationToken);
            var body = new JsonObject { ["questions"] = new JsonArray(Question("conflict")), ["answer"] = "fsd", ["mapId"] = PmAnswers.MapId(Map()) }.ToJsonString();
            var yaml = File.ReadAllText(Rulings.PathFor(Root, "shop"));

            // A form on another site can't set the header or send JSON without the browser asking first.
            Assert.Equal(HttpStatusCode.Forbidden, await Post(server, "/api/rule/shop", body, header: false));
            Assert.Equal(HttpStatusCode.Forbidden, await Post(server, "/api/rule/shop", "questions=1", type: "application/x-www-form-urlencoded"));
            Assert.Equal(HttpStatusCode.Forbidden, await Post(server, "/api/rule/shop", body, origin: "http://evil.example"));
            Assert.Equal(HttpStatusCode.Forbidden, await Post(server, "/api/rule/shop", body, origin: "null"));
            // Another server on this machine (a dev server on another port) is another site too.
            Assert.Equal(HttpStatusCode.Forbidden, await Post(server, "/api/rule/shop", body, origin: $"http://localhost:{server.Url.Port + 1}"));
            Assert.Equal(yaml, File.ReadAllText(Rulings.PathFor(Root, "shop")));

            Assert.Equal(HttpStatusCode.NotFound, await Post(server, "/api/rule/other", body));
            Assert.Equal(HttpStatusCode.BadRequest, await Post(server, "/api/words/shop", """{"item":"seven"}"""));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await Post(server, "/api/rule/shop", body.Replace(PmAnswers.MapId(Map()), "00000000", StringComparison.Ordinal)));
            Assert.Equal(HttpStatusCode.OK, await Post(server, "/api/rule/shop", body, origin: $"http://127.0.0.1:{server.Url.Port}"));
            Assert.Contains("ruling: fsd-right", File.ReadAllText(Rulings.PathFor(Root, "shop")), StringComparison.Ordinal);

            using var http = new HttpClient();
            var page = JsonNode.Parse(await http.GetStringAsync(new Uri(server.Url, "/api/truth-map/shop"), TestContext.Current.CancellationToken))!;
            Assert.Equal(PmAnswers.MapId(Map()), (string?)page["mapId"]);
            var changes = JsonNode.Parse(await http.GetStringAsync(new Uri(server.Url, "/api/changes/shop"), TestContext.Current.CancellationToken))!;
            Assert.Equal(1, (int)changes["unsavedAnswers"]!);
        }
        finally
        {
            Directory.Delete(pages, true);
        }
    }
}
