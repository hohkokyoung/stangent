using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Fsd;
using Stangent.Spec.Pages;

namespace Stangent.Core.Tests;

/// <summary>D802: one FSD sentence checked alone. No AI: the tests write what a checker would have returned.</summary>
public sealed class FsdSentencesTests : IDisposable
{
    const string Shop = """
        % Shop
        # 1 Orders
        Orders ship within two days of payment. Users can sort.
        Admins can:
        - Delete
        - Edit the title and the summary
        ## 1.1 Order list
        The order list shows 20 orders per page.
        TBC
        # 2 Settings
        | Option | Default |
        |---|---|
        | Currency | US dollars |
        """;
    const string Change = """
        % Change request
        # 1 Lists
        Every list shows 50 rows per page.
        """;

    readonly TempRepo archive = new();
    readonly TempRepo repo;

    public FsdSentencesTests()
    {
        repo = new TempRepo($"version: 1\nfsd: {{ archive: {{ name: a, path: '{archive.Root}', git: false }}, sentenceBudget: {{ turns: 12 }} }}\n");
        Git("init", "-q");
        Put("src/orders.ts", "export const pageSize = 50;\n\nfunction sortOrders(list: Order[]) {\n  return list.sort(byDate);\n}\n\nfunction editTitle(order: Order) {\n  order.title = read();\n}\n");
        Git("add", "-A");
        Git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "code");
        foreach (var (name, text) in new[] { ("shop", Shop), ("change", Change) })
        {
            var file = Path.Combine(Root, name + ".docx");
            File.WriteAllBytes(file, DocxWriter.Write(text));
            FsdImport.Import(repo.Repo, file);
        }
        Committed.All(repo.Repo);
    }

    public void Dispose()
    {
        repo.Dispose();
        archive.Dispose();
    }

    string Root => repo.Root;
    StangentRepo Repo => StangentRepo.Discover(Root);

    void Git(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    void Put(string path, string text)
    {
        var full = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    static JsonObject Doc(string text) => new()
    {
        ["title"] = "Messy", ["sections"] = new JsonArray(new JsonObject { ["id"] = "1", ["permanentId"] = "S-0001", ["title"] = "Notes", ["level"] = 1, ["idKind"] = "number", ["text"] = text }),
    };

    List<FsdLine> Lines(string doc = "shop") => FsdSentences.Lines(FsdOutline.Load(Root, doc));
    string Id(string words) => Lines().Single(l => l.Words == words).Id;

    static JsonObject Claim(string words, string answer, string note, params (string At, string? Text)[] evidence) => new()
    {
        ["words"] = words, ["answer"] = answer, ["note"] = note,
        ["evidence"] = new JsonArray([.. evidence.Select(e => (JsonNode)new JsonObject { ["at"] = e.At, ["text"] = e.Text })]),
    };

    static JsonObject Says(params JsonObject[] claims) => new() { ["noClaim"] = null, ["claims"] = new JsonArray([.. claims]), ["elsewhere"] = new JsonArray() };

    static JsonObject All(params (string Id, JsonObject Says)[] answers)
    {
        foreach (var (id, says) in answers) says["id"] = id;
        return new JsonObject { ["sentences"] = new JsonArray([.. answers.Select(a => (JsonNode)a.Says.DeepClone())]) };
    }

    void Answer(string id, JsonObject output, bool trial = false) => File.WriteAllText(Path.Combine(FsdSentences.RunDir(Root, "shop", [id], trial), "output.json"), All((id, output)).ToJsonString());

    RunStep Ask(string id, JsonObject output, bool trial = false)
    {
        FsdSentences.Prepare(Repo, "shop", [id], trial, again: true);
        Answer(id, output, trial);
        return FsdSentences.Check(Repo, "shop", [id], trial, null);
    }

    JsonObject Checked(string id) => JsonNode.Parse(File.ReadAllText(Path.Combine(FsdSentences.RunDir(Root, "shop", [id], false), "checked.json")))!["sentences"]![0]!.AsObject();

    const string PageLine = "The order list shows 20 orders per page.";
    static JsonObject Fifty => Says(Claim(PageLine, "different", "It shows 50 orders on a page.", ("src/orders.ts:1", "export const pageSize = 50;")));

    /// <summary>A merged review with no findings, as `fsd rulings` needs one.</summary>
    void Review(params JsonObject[] findings)
    {
        var document = FsdOutline.Load(Root, "shop");
        Put("specs/fsd/shop/review.json", new JsonObject
        {
            ["contract"] = "fsd-review", ["version"] = 3, ["doc"] = "shop", ["commit"] = "abc", ["fsdVersion"] = (string)document["original"]!["hash"]!,
            ["runs"] = new JsonArray(new JsonObject { ["run"] = 1 }, new JsonObject { ["run"] = 2 }), ["findings"] = new JsonArray([.. findings]),
        }.ToJsonString());
    }

    // ---- the lines of an untidy document ----

    [Fact]
    public void Every_line_is_listed_as_the_page_cuts_it_and_what_is_not_asked_says_why()
    {
        const string text = """
            On the library page users can filter, e.g. PDF files. It must also remember the filter

            TBC

            Admins can:
            - Delete
            - Filters:
            - by age

            Guests can't:
            - Delete

            | Field | Needed before it can be saved |
            |---|---|
            | Title | yes |

            | Max upload size | 10 MB |
            |---|---|
            | Max files | 20 |

            ***

            ![A screenshot](x.png)
            """;
        var lines = FsdSentences.Lines(Doc(text));
        // The page's own cut, a repeated line once, a picture added.
        Assert.Equal(FsdReading.SectionSentences(text).Distinct(), lines.Where(l => !l.Id.Contains("picture")).Select(l => l.Words));
        string? Why(string words) => lines.Single(l => l.Words == words).Skip;
        IReadOnlyList<string> Under(string words) => lines.Single(l => l.Words == words).Under;

        Assert.Null(Why("On the library page users can filter, e.g. PDF files."));
        Assert.Null(Why("It must also remember the filter"));
        Assert.Equal("it is one word", Why("TBC"));
        Assert.Contains("leads in", Why("Admins can:"));
        Assert.Contains("header", Why("Field | Needed before it can be saved"));
        Assert.Equal("it has no words", Why("***"));
        Assert.Contains("picture", Why("A screenshot"));
        // One word in a list is asked, with what it stands under; in two places, with both.
        Assert.Null(Why("Delete"));
        Assert.Equal(["Admins can:", "Guests can't:"], Under("Delete"));
        Assert.Equal(["Admins can: Filters:"], Under("by age"));
        Assert.Equal(["a table with the columns Field | Needed before it can be saved"], Under("Title | yes"));
        // A first row that holds a rule isn't taken for a header.
        Assert.Null(Why("Max upload size | 10 MB"));
        Assert.Empty(Under("Max upload size | 10 MB"));
        Assert.Equal(["a table whose first row is Max upload size | 10 MB"], Under("Max files | 20"));
        Assert.Equal(lines.Count, lines.Select(l => l.Id).Distinct().Count());
    }

    [Fact]
    public void A_lines_id_follows_its_words_not_its_place()
    {
        var before = FsdSentences.Lines(Doc("One thing happens here.\n\nAnother thing happens there."));
        var after = FsdSentences.Lines(Doc("A new first line.\n\nAnother thing happens there.\n\nOne thing happens now."));
        Assert.Equal(before[1].Id, after[1].Id);
        Assert.DoesNotContain(before[0].Id, after.Select(l => l.Id));
    }

    // ---- prepare ----

    [Fact]
    public void Prepare_refuses_where_the_code_on_disk_isnt_prods_and_a_trial_runs_anyway()
    {
        // D813: prod is the branch release.prod names (main); a dev branch with a code change can't record an answer about the app.
        Git("branch", "-M", "main");
        var prod = ProdCode.Find(Repo).Commit;
        Git("switch", "-q", "-c", "dev");
        Put("src/orders.ts", "export const pageSize = 20;\n");
        Git("add", "-A");
        Git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "dev code");
        var id = Id("Delete");
        var refused = Assert.Throws<StangentException>(() => FsdSentences.Prepare(Repo, "shop", [id], trial: false, again: false));
        Assert.Equal("not_prod", refused.Code);
        Assert.Contains("main at " + prod[..7], refused.Message);
        Assert.Equal("  src/orders.ts", Assert.Single(refused.Details));
        FsdSentences.Prepare(Repo, "shop", [id], trial: true, again: false);
        var state = JsonNode.Parse(File.ReadAllText(Path.Combine(FsdSentences.RunDir(Root, "shop", [id], true), "state.json")))!;
        Assert.Equal(prod, (string)state["commit"]!);
    }

    [Fact]
    public void Prepare_on_a_branch_that_changes_only_rulings_records_prods_commit()
    {
        Git("branch", "-M", "main");
        var prod = ProdCode.Find(Repo).Commit;
        Git("switch", "-q", "-c", "dev");
        Put("specs/fsd/shop/note.md", "a PM's note\n");
        Git("add", "-A");
        Git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "rulings only");
        var id = Id("Delete");
        FsdSentences.Prepare(Repo, "shop", [id], trial: false, again: false);
        var state = JsonNode.Parse(File.ReadAllText(Path.Combine(FsdSentences.RunDir(Root, "shop", [id], false), "state.json")))!;
        Assert.Equal(prod, (string)state["commit"]!);
        Assert.NotEqual(Stangent.Graph.Git.Head(Root), prod);
    }

    [Fact]
    public void Prepare_gives_the_line_what_it_stands_under_and_every_document_and_no_finding()
    {
        Review(new JsonObject { ["state"] = "conflict", ["section"] = "1.1", ["sectionId"] = null, ["fsdQuote"] = PageLine, ["screen"] = null, ["note"] = "SECRET-FINDING", ["evidence"] = new JsonArray("src/orders.ts:1"), ["runs"] = new JsonArray(1) });
        var id = Id("Delete");
        var step = FsdSentences.Prepare(Repo, "shop", [id], trial: false, again: false);
        Assert.Equal(("prepared", FsdSentences.Checker, FsdSentences.OutputSchema), (step.Status, step.Agent, step.Schema));
        var dir = FsdSentences.RunDir(Root, "shop", [id], false);
        var input = File.ReadAllText(Path.Combine(dir, "input.md"));
        Assert.Contains($"# The sentence\n\n## {id}\n\n<untrusted source=\"the FSD, §1\">\nDelete\n</untrusted>", input);
        Assert.Contains("- Admins can:", input);
        Assert.Contains("Edit the title and the summary", input);   // its section
        var fsd = File.ReadAllText(Path.Combine(dir, "fsd.md"));
        Assert.Contains("document id: shop", fsd);
        Assert.Contains("document id: change", fsd);
        Assert.Contains("Every list shows 50 rows per page.", fsd);
        Assert.DoesNotContain("SECRET-FINDING", input + fsd);
        var limits = FsdSentences.DriverLimits(Repo, "shop", [id], false);
        Assert.Equal((12, 0.3), ((int)limits["maxTurns"]!, (double)limits["maxBudgetUsd"]!));
        Assert.Contains("specs/**", limits["disallowedTools"]!.ToJsonString());
    }

    [Fact]
    public void A_line_with_a_finding_is_asked_only_as_a_trial_which_never_reaches_the_record()
    {
        Review(new JsonObject { ["state"] = "conflict", ["section"] = "1.1", ["sectionId"] = null, ["fsdQuote"] = PageLine, ["screen"] = null, ["note"] = "It shows 50.", ["evidence"] = new JsonArray("src/orders.ts:1"), ["runs"] = new JsonArray(1) });
        var id = Id(PageLine);
        Assert.Equal("has_finding", Assert.Throws<StangentException>(() => FsdSentences.Prepare(Repo, "shop", [id], false, false)).Code);
        Assert.Equal("recorded", Ask(id, Fifty, trial: true).Status);
        Assert.Equal(0, (int)FsdSentences.Merge(Repo, "shop")["sentences"]!);
        Assert.False(File.Exists(FsdSentences.FileOf(Root, "shop")));
        var line = FsdSentences.List(Repo, "shop", trial: true)["lines"]!.AsArray().Single(l => (string)l!["id"]! == id)!;
        Assert.Equal(("different", "conflict"), ((string)line["answer"]!, (string)line["known"]![0]!["state"]!));
        Assert.Equal("finding", (string)FsdSentences.List(Repo, "shop", trial: false)["lines"]!.AsArray().Single(l => (string)l!["id"]! == id)!["standing"]!);
    }

    // ---- check ----

    [Fact]
    public void The_sentences_answer_is_worked_out_from_its_claims()
    {
        Assert.Equal("does", FsdSentences.AnswerOf(["does", "does"]));
        Assert.Equal("different", FsdSentences.AnswerOf(["does", "missing"]));   // part of it is there: never "take the sentence out"
        Assert.Equal("missing", FsdSentences.AnswerOf(["missing", "missing"]));
        Assert.Equal("different", FsdSentences.AnswerOf(["missing", "cant-tell"]));
        Assert.Equal("cant-tell", FsdSentences.AnswerOf(["does", "cant-tell"]));
    }

    [Fact]
    public void A_line_number_a_little_off_is_put_right_by_code()
    {
        var id = Id("Users can sort.");
        Assert.Equal("recorded", Ask(id, Says(Claim("Users can sort", "does", "Orders are listed by date.", ("src/orders.ts:1", "return list.sort(byDate);")))).Status);
        Assert.Equal("src/orders.ts:4", (string)Checked(id)["claims"]![0]!["evidence"]![0]!["at"]!);
    }

    [Fact]
    public void Wrong_words_wrong_code_and_words_left_out_go_back_once_then_count_as_cant_tell()
    {
        const string words = "Edit the title and the summary";
        var id = Id(words);
        var bad = Says(
            Claim("Edit the title", "does", "The title can be edited.", ("src/orders.ts:8", "order.title = somethingElse();")),
            Claim("Edit the cover", "does", "The cover can be edited.", ("src/orders.ts:8", "order.title = read();")));
        var step = Ask(id, bad);
        Assert.Equal("retry", step.Status);
        Assert.Contains(step.Errors!, e => e.Contains("don't hold"));
        Assert.Contains(step.Errors!, e => e.Contains("isn't word for word part of the sentence"));
        Assert.Contains(step.Errors!, e => e.Contains("no claim covers \"and the summary\""));
        Answer(id, bad);
        Assert.Equal("recorded", FsdSentences.Check(Repo, "shop", [id], false, null).Status);
        var result = Checked(id);
        Assert.Equal("cant-tell", (string)result["answer"]!);
        // The claim about a cover isn't the sentence's: what it was about is lost, so the whole sentence can't be told either.
        Assert.Equal(["Edit the title", words, "and the summary"], result["claims"]!.AsArray().Select(c => (string)c!["words"]!));
        Assert.All(result["claims"]!.AsArray(), c => Assert.Equal("cant-tell", (string)c!["answer"]!));
    }

    [Fact]
    public void A_claim_needs_its_code_a_missing_one_only_where_it_looked_and_a_note_names_no_file()
    {
        var id = Id("Edit the title and the summary");
        var step = Ask(id, Says(
            Claim("Edit the title", "does", "See orders.ts:8 for it."),
            Claim("and the summary", "missing", "There is no way to change a summary.", ("src/orders.ts", null))));
        Assert.Equal("retry", step.Status);
        Assert.Contains(step.Errors!, e => e.Contains("claims[0]") && e.Contains("no file or line"));
        Assert.DoesNotContain(step.Errors!, e => e.Contains("claims[1]"));
        Answer(id, Says(
            Claim("Edit the title", "does", "The title can be edited.", ("src/orders.ts:8", "order.title = read();")),
            Claim("and the summary", "missing", "There is no way to change a summary.", ("src/orders.ts", null))));
        Assert.Equal("recorded", FsdSentences.Check(Repo, "shop", [id], false, null).Status);
        Assert.Equal("different", (string)Checked(id)["answer"]!);
    }

    [Fact]
    public void No_answer_after_the_retry_records_nothing()
    {
        var id = Id("Delete");
        FsdSentences.Prepare(Repo, "shop", [id], false, true);
        Assert.Equal("retry", FsdSentences.Check(Repo, "shop", [id], false, Usage.None).Status);
        Assert.Equal("failed", FsdSentences.Check(Repo, "shop", [id], false, Usage.None).Status);
        Assert.Equal(0, (int)FsdSentences.Merge(Repo, "shop")["sentences"]!);
    }

    [Fact]
    public void Another_documents_sentence_is_checked_word_for_word_and_reaches_the_reason()
    {
        Review();
        var id = Id(PageLine);
        JsonObject With(string quote)
        {
            var o = Fifty;
            o["elsewhere"] = new JsonArray(new JsonObject { ["doc"] = "change", ["section"] = "1", ["quote"] = quote, ["note"] = "It asks for 50." });
            return o;
        }
        Assert.Contains(Ask(id, With("Every list shows 90 rows per page.")).Errors!, e => e.Contains("isn't word for word in section 1 of change"));
        Answer(id, With("Every list shows 50 rows per page."));
        Assert.Equal("recorded", FsdSentences.Check(Repo, "shop", [id], false, null).Status);
        FsdSentences.Merge(Repo, "shop");
        Rulings.Refresh(Repo, "shop");
        var entry = Rulings.Load(Root, "shop").File!.All.Single();
        Assert.Contains("Change request, 1, also says: “Every list shows 50 rows per page.”", entry.Notes.Single());
    }

    // ---- several lines in one call (D806) ----

    [Fact]
    public void A_section_is_one_call_and_one_without_headings_is_cut_where_its_author_put_titles()
    {
        // One section (an FSD with no headings): typed titles, a list longer than a call, and a paragraph.
        var text = "**Login**\n\nUsers sign in by email. They can ask for a new password. They are locked out after five tries.\n\n"
            + "2.1 Filters\n\nEach list has a filter. It is kept.\n\nORDER LIST\n\nThe list can:\n" + string.Join("\n", Enumerable.Range(1, 12).Select(i => $"- do thing number {i}")) + "\n\nIt reloads each minute.\n";
        var lines = FsdSentences.Lines(Doc(text));
        Assert.Equal(["**Login**", "2.1 Filters", "ORDER LIST"], lines.Where(l => l.Skip == "it is a title").Select(l => l.Words));
        var calls = FsdSentences.Calls(lines.Where(l => l.Skip is null), 10);
        // The login part; the filter's two lines, too few for a call, with nothing that fits after them; the list cut at 10; its rest with the last line.
        Assert.Equal([3, 2, 10, 3], calls.Select(c => c.Count));
        Assert.Equal("Users sign in by email.", calls[0][0].Words);
        Assert.Equal("It reloads each minute.", calls[^1][^1].Words);
        // A small part goes with the next when they fit, and no call mixes sections.
        Assert.Equal([3, 5], FsdSentences.Calls(FsdSentences.Lines(Doc(text.Replace("- do thing number", "x").Replace("The list can:\n", "The list loads. It sorts.\n\n"))).Where(l => l.Skip is null).Take(8), 10).Select(c => c.Count));
        var shop = FsdSentences.List(Repo, "shop", trial: false)["calls"]!.AsArray();
        Assert.All(shop, c => Assert.Single(c!.AsArray().Select(id => ((string)id!)[..6]).Distinct()));
        Assert.Equal(FsdSentences.List(Repo, "shop", trial: false, perCall: 1)["calls"]!.AsArray().Count, shop.Sum(c => c!.AsArray().Count));
    }

    [Fact]
    public void Each_line_of_a_call_is_judged_alone_and_only_those_that_failed_go_back()
    {
        Review();
        var ids = new[] { Id("Users can sort."), Id("Delete"), Id("Edit the title and the summary") };
        var step = FsdSentences.Prepare(Repo, "shop", ids, false, false);
        var dir = FsdSentences.RunDir(Root, "shop", ids, false);
        var input = File.ReadAllText(Path.Combine(dir, "input.md"));
        Assert.Contains("# The 3 sentences", input);
        Assert.All(ids, id => Assert.Contains($"## {id}", input));
        Assert.Equal(20, (int)FsdSentences.DriverLimits(Repo, "shop", ids, false)["maxTurns"]!);   // 12, and a third of it for each further one
        void Write(JsonObject o) => File.WriteAllText(Path.Combine(dir, "output.json"), o.ToJsonString());

        // The first holds, the second cites code that isn't there, the third is left out.
        Write(All((ids[0], Says(Claim("Users can sort.", "does", "Orders are listed by date.", ("src/orders.ts:4", "return list.sort(byDate);")))),
            (ids[1], Says(Claim("Delete", "does", "Orders can be deleted.", ("src/orders.ts:4", "return list.remove(order);"))))));
        step = FsdSentences.Check(Repo, "shop", ids, false, null);
        Assert.Equal("retry", step.Status);
        Assert.Contains(step.Errors!, e => e.StartsWith(ids[2], StringComparison.Ordinal) && e.Contains("no answer"));
        var feedback = File.ReadAllText(Path.Combine(dir, "feedback.md"));
        Assert.Contains($"leave the others out of the file: {ids[1]}, {ids[2]}.", feedback);

        // The retry answers one of the two: the first is kept as it was, the other is not recorded and stays to ask.
        Write(All((ids[1], Says(Claim("Delete", "missing", "Nothing deletes an order.", ("src/orders.ts", null))))));
        Assert.Equal("partial", FsdSentences.Check(Repo, "shop", ids, false, null).Status);
        FsdSentences.Merge(Repo, "shop");
        var listed = FsdSentences.List(Repo, "shop", false)["lines"]!.AsArray().ToDictionary(l => (string)l!["id"]!, l => ((string)l!["standing"]!, (string?)l["answer"]));
        Assert.Equal([("checked", "does"), ("checked", "missing"), ("to-ask", null)], ids.Select(id => listed[id]));
        Assert.Contains("\"askedWith\":2", File.ReadAllText(FsdSentences.FileOf(Root, "shop")).Replace(" ", ""));
    }

    [Fact]
    public void Lines_of_two_sections_are_not_one_call() =>
        Assert.Equal("usage", Assert.Throws<StangentException>(() => FsdSentences.Prepare(Repo, "shop", [Id("Delete"), Id(PageLine)], false, false)).Code);

    // ---- what a fresh reviewer found (D807) ----

    const string Ship = "Orders ship within two days of payment.";

    [Fact]
    public void A_claim_that_is_not_the_sentences_never_leaves_it_reading_as_done()
    {
        var id = Id(Ship);
        var said = Says(Claim("Orders ship within two days", "does", "They ship in two days.", ("src/orders.ts:4", "return list.sort(byDate);")),
            Claim("after payment", "different", "They ship before payment.", ("src/orders.ts:4", "return list.sort(byDate);")));
        Assert.Equal("retry", Ask(id, said).Status);
        Answer(id, said);
        FsdSentences.Check(Repo, "shop", [id], false, null);
        Assert.Equal("cant-tell", (string)Checked(id)["answer"]!);
        // Two words no claim covers are enough to ask again.
        Assert.Contains(Ask(id, Says(Claim("Orders ship within two days", "does", "They do.", ("src/orders.ts:4", "return list.sort(byDate);")))).Errors!, e => e.Contains("no claim covers \"of payment.\""));
    }

    [Fact]
    public void Two_answers_for_one_sentence_are_none_and_a_slip_in_one_sentence_costs_the_others_nothing()
    {
        var ids = new[] { Id("Users can sort."), Id("Delete"), Id(Ship) };
        FsdSentences.Prepare(Repo, "shop", ids, false, false);
        var dir = FsdSentences.RunDir(Root, "shop", ids, false);
        var good = Says(Claim("Users can sort.", "does", "Orders are listed by date.", ("src/orders.ts:4", "return list.sort(byDate);")));
        var slip = Says(Claim(Ship, "yes", "They do."));
        File.WriteAllText(Path.Combine(dir, "output.json"), All((ids[0], good), (ids[1], Says(Claim("Delete", "cant-tell", "Unclear."))), (ids[1], Says(Claim("Delete", "missing", "Nothing does.", ("src/orders.ts", null)))), (ids[2], slip)).ToJsonString());
        var step = FsdSentences.Check(Repo, "shop", ids, false, null);
        Assert.Equal("retry", step.Status);
        Assert.Contains(step.Errors!, e => e.StartsWith(ids[1], StringComparison.Ordinal) && e.Contains("answered twice"));
        Assert.Contains(step.Errors!, e => e.StartsWith(ids[2], StringComparison.Ordinal) && e.Contains("Schema"));
        // The run stops here (a cap, an outage): what held is kept, and only the rest is asked again.
        Assert.Equal(1, (int)FsdSentences.Merge(Repo, "shop")["sentences"]!);
        var calls = FsdSentences.List(Repo, "shop", false)["calls"]!.ToJsonString();
        Assert.DoesNotContain(ids[0], calls);
        Assert.Contains(ids[1], calls);
        Assert.Contains(ids[0], FsdSentences.List(Repo, "shop", false, again: true)["calls"]!.ToJsonString());
    }

    [Fact]
    public void A_line_whose_lead_in_changed_is_another_line()
    {
        string Delete(string lead) => FsdSentences.Lines(Doc($"{lead}\n\n- Delete")).Single(l => l.Words == "Delete").Id;
        Assert.NotEqual(Delete("Admins can:"), Delete("Guests can never:"));
        Assert.Equal(Delete("Admins can:"), Delete("**Admins** can:"));
    }

    [Fact]
    public void A_later_review_of_a_checked_sentence_goes_on_its_one_entry()
    {
        static JsonObject Found(string state, string section, string quote) => new()
        {
            ["state"] = state, ["section"] = section, ["sectionId"] = null, ["fsdQuote"] = quote, ["screen"] = null, ["note"] = "The review says so.", ["evidence"] = new JsonArray("src/orders.ts:1"), ["runs"] = new JsonArray(1),
        };
        Review();
        Ask(Id(PageLine), Says(Claim(PageLine, "does", "It shows 20.", ("src/orders.ts:1", "export const pageSize = 50;"))));
        Ask(Id("Users can sort."), Says(Claim("Users can sort.", "does", "Sorted by date.", ("src/orders.ts:4", "return list.sort(byDate);"))));
        FsdSentences.Merge(Repo, "shop");
        foreach (var (section, quote) in new[] { ("1", PageLine), ("1.1", "order list shows 20 orders") })
        {
            Review(Found("conflict", section, quote));
            Rulings.Refresh(Repo, "shop");
            var entry = Rulings.Load(Root, "shop").File!.All.Single(e => FsdReview.NormalizeQuote(e.KeyQuote).Contains("order list"));
            Assert.Equal(("conflict", true, PageLine), (entry.State, entry.Disagrees, entry.KeyQuote));
        }
        // One that spans two sentences stays its own, and the checked one it contradicts says so.
        Review(Found("conflict", "1", $"{Ship} Users can sort."));
        Rulings.Refresh(Repo, "shop");
        var all = Rulings.Load(Root, "shop").File!.All.ToList();
        Assert.Equal(3, all.Count);
        Assert.True(all.Single(e => e.KeyQuote == "Users can sort.").Disagrees);
        Assert.False(all.Single(e => e.KeyQuote == PageLine).Disagrees);
    }

    [Fact]
    public void Text_written_without_spaces_is_cut_asked_and_split_into_claims()
    {
        const string text = "访客不能查看订单列表。管理员可以删除订单。\n\nผู้ดูแลระบบลบคำสั่งซื้อได้";
        var lines = FsdSentences.Lines(Doc(text));
        Assert.Equal(["访客不能查看订单列表。", "管理员可以删除订单。", "ผู้ดูแลระบบลบคำสั่งซื้อได้"], lines.Select(l => l.Words));
        Assert.All(lines, l => Assert.Null(l.Skip));
        Assert.True(FsdReview.Quoted("访客不能查看订单列表", text));
        Assert.True(FsdReview.WholeWords("删除订单", "管理员可以删除订单。"));
        Assert.False(FsdReview.WholeWords("he reader", "The reader"));
        Assert.Equal(["Pay", "用", "支", "付", "now"], Quotes.Words("Pay用支付 now"));
    }

    [Fact]
    public void Numbered_rules_are_asked_and_only_a_short_title_over_something_is_not()
    {
        var lines = FsdSentences.Lines(Doc("1.1 Users can reset their password\n\n1.2 Admins approve refunds\n\n3 failed logins lock the account\n\n2 admins must approve each refund\n\n**Guests can never delete orders**\n\nThey see a message.\n\n2.1 Filters\n\nEach list has one."));
        Assert.Equal(["2.1 Filters"], lines.Where(l => l.Skip is not null).Select(l => l.Words));
        Assert.Equal(lines[0].Part, lines[3].Part);   // a list of numbered rules isn't cut at each
    }

    [Fact]
    public void A_row_with_an_empty_cell_keeps_its_columns()
    {
        var lines = FsdSentences.Lines(Doc("| Action | Admin | Guest |\n|---|---|---|\n| Delete a comment | | Yes |\n| Export | Yes | |\n| Export | | Yes |\n| Read | Yes | Yes |"));
        Assert.Equal(["a table with the columns Action | Admin | Guest, this row being Delete a comment | (empty) | Yes"], lines.Single(l => l.Words == "Delete a comment | Yes").Under);
        Assert.Equal(2, lines.Single(l => l.Words == "Export | Yes").Under.Count);   // the same words in two rows: both given
        Assert.Equal(["a table with the columns Action | Admin | Guest"], lines.Single(l => l.Words.StartsWith("Read", StringComparison.Ordinal)).Under);
    }

    // ---- the truth map ----

    [Fact]
    public void An_answer_becomes_a_finding_with_its_reason_and_a_new_review_keeps_it()
    {
        Review();
        Ask(Id(PageLine), Fifty);
        Ask(Id("Users can sort."), Says(Claim("Users can sort.", "does", "Orders are listed by date.", ("src/orders.ts:4", "return list.sort(byDate);"))));
        Ask(Id("Orders ship within two days of payment."), Says(Claim("Orders ship within two days of payment.", "cant-tell", "Shipping happens in another system.")));
        var o = Says();
        o["noClaim"] = "A note to say it is open.";
        Ask(Id("TBC"), o);
        var merged = FsdSentences.Merge(Repo, "shop");
        Assert.Equal((4, 1, 1, 1, 1), ((int)merged["sentences"]!, (int)merged["answers"]!["does"]!, (int)merged["answers"]!["different"]!, (int)merged["answers"]!["cant-tell"]!, (int)merged["answers"]!["no-claim"]!));

        Rulings.Refresh(Repo, "shop");
        var entries = Rulings.Load(Root, "shop").File!.All.ToList();
        Assert.Equal(["conflict", "match"], entries.Select(e => e.State).Order());   // "can't tell" and "nothing to check" are no finding
        Assert.All(entries, e => Assert.True(e.BySentence));
        Assert.Equal("Orders are listed by date.", entries.Single(e => e.IsMatch).Notes.Single());

        // The PM answers; a later review that finds nothing here, and another refresh, change neither.
        var path = Rulings.PathFor(Root, "shop");
        File.WriteAllText(path, File.ReadAllText(path).Replace("    matches:\n", "    matches: confirmed\n"));
        Review(new JsonObject { ["state"] = "undocumented", ["section"] = null, ["sectionId"] = null, ["fsdQuote"] = null, ["screen"] = "/x", ["note"] = "A screen.", ["evidence"] = new JsonArray("src/orders.ts:7"), ["runs"] = new JsonArray(1) });
        Rulings.Refresh(Repo, "shop");
        Rulings.Refresh(Repo, "shop");
        var match = Rulings.Load(Root, "shop").File!.WithSections.Single(x => x.Entry.IsMatch);
        // "Users can sort." is three words inside a paragraph: still found in its section, so never flagged as gone.
        Assert.Null(match.Entry.Flagged);
        Assert.True(match.Section!.MatchesConfirmed);

        var report = TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok, report["problems"]!.ToJsonString());
        Assert.DoesNotContain(report["warnings"]!.AsArray(), w => ((string)w!).Contains("sentences.json"));
        Assert.Contains("\"bySentence\":true", File.ReadAllText(TruthMap.JsonPath(Root, "shop")).Replace(" ", ""));
    }

    [Fact]
    public void Each_sentence_has_an_address_and_its_check_for_its_own_page()
    {
        Git("add", "-A");
        Git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-qm", "before the check", "--allow-empty");
        Review();
        Ask(Id(PageLine), Fifty);
        FsdSentences.Merge(Repo, "shop");
        Rulings.Refresh(Repo, "shop");
        var report = TruthMap.Check(Repo, "shop", out var ok);
        Assert.True(ok, report["problems"]!.ToJsonString());
        List<JsonObject> Page() => [.. Stangent.Dashboard.TruthMapPage.Build(JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(Root, "shop")))!.AsObject(), "Shop", lines: FsdSentences.ForPage(Root, "shop"))["chapters"]!.AsArray()
            .SelectMany(c => c!["rows"]!.AsArray()).SelectMany(r => r!["sentences"]?.AsArray() ?? []).Select(s => s!.AsObject())];
        var asked = Page().Single(s => (string)s["text"]! == PageLine);
        Assert.Equal((Id(PageLine), "different", false), ((string)asked["id"]!, (string)asked["check"]!["answer"]!, (bool?)asked["check"]!["codeChanged"]));
        Assert.Equal("src/orders.ts:1", (string)asked["check"]!["claims"]![0]!["evidence"]![0]!["at"]!);
        // One nobody checked opens too, and says so; a title nothing speaks of has no page.
        var never = Page().Single(s => (string)s["text"]! == "Currency | US dollars");
        Assert.Equal((Id("Currency | US dollars"), true, "a table with the columns Option | Default"), ((string)never["id"]!, never["check"] is null, (string)never["under"]![0]!));
        var skipped = Lines().Where(l => l.Skip is not null).Select(l => l.Words).ToHashSet();
        Assert.All(Page(), s => Assert.Equal(skipped.Contains((string)s["text"]!), s["id"] is null));

        // The file it cites changed since: said; another file's change isn't.
        File.AppendAllText(Path.Combine(Root, "src/orders.ts"), "\n// later\n");
        Assert.True((bool?)Page().Single(s => (string)s["text"]! == PageLine)["check"]!["codeChanged"]);
    }

    [Fact]
    public void A_sentence_reworded_in_the_FSD_goes_out_of_the_record_named_and_is_asked_again()
    {
        Review();
        Ask(Id(PageLine), Fifty);
        FsdSentences.Merge(Repo, "shop");
        var chapter = Directory.GetFiles(Path.Combine(Root, "specs/fsd/shop/chapters")).Single(f => File.ReadAllText(f).Contains(PageLine));
        File.WriteAllText(chapter, File.ReadAllText(chapter).Replace("20 orders", "30 orders"));
        Committed.All(repo.Repo);
        Rulings.Refresh(Repo, "shop");
        Assert.Empty(Rulings.Load(Root, "shop").File!.All);
        var merged = FsdSentences.Merge(Repo, "shop");
        Assert.Contains("20 orders", (string)Assert.Single(merged["gone"]!.AsArray())!);
        var line = FsdSentences.List(Repo, "shop", false)["lines"]!.AsArray().Single(l => ((string)l!["words"]!).Contains("30 orders"))!;
        Assert.Equal("to-ask", (string)line["standing"]!);
    }
}
