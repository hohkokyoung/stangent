using System.Text.Json.Nodes;
using Stangent.Spec.Tests;

namespace Stangent.Core.Tests;

/// <summary>Phase 5 layer 5 (D507, D508): the gates code sets for the six edge-case kinds, the paid writer's answer checked by
/// code (a fake answer, no AI), the PM's page in business words beside the developer page, and answers on edge cases.</summary>
public sealed class TestCasesTests : IDisposable
{
    readonly TempRepo repo = new();
    string Root => repo.Root;

    public void Dispose() => repo.Dispose();

    void Write(string rel, string text)
    {
        var path = Path.Combine(Root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    void Git(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }

    static JsonObject Tested(int count, params string[] checks) => new()
    {
        ["measured"] = true, ["grain"] = "test-class", ["count"] = count,
        ["classes"] = new JsonArray([.. Enumerable.Range(1, count).Select(i => (JsonNode)$"App.Tests.C{i}Fixture")]),
        ["checks"] = new JsonArray([.. checks.Select(c => (JsonNode)c)]),
    };

    static JsonObject Cond(string code, string kind) => new() { ["code"] = code, ["kind"] = kind };

    /// <summary>Kavita's Want to Read add, in small: a star button with no disabled binding, an access check answering NotFound,
    /// a filter skipping series already on the list before the save.</summary>
    void WantToRead()
    {
        Write("specs/areas.yaml", "areas:\n- name: 'Want To Read'\n");
        Write("web/drawer.html", "<div>\n  <button class=\"btn\"\n    (click)=\"toggle()\"\n    title=\"x\">\n  </button>\n</div>\n");
        Write("src/WantController.cs", string.Join("\n",
            "public class WantController {",
            "  public async Task<ActionResult> AddSeries(Dto dto)",
            "  {",
            "    var user = await users.Get();",
            "    if (user == null) return Unauthorized();",
            "    if (!await users.HasAccessToSeries(user.Id, dto.SeriesIds)) return NotFound();",
            "    var existing = user.WantToRead.Select(s => s.SeriesId).ToList();",
            "    var idsToAdd = dto.SeriesIds.Except(existing);",
            "    foreach (var id in idsToAdd) user.WantToRead.Add(new Want { SeriesId = id });",
            "    await db.CommitAsync();",
            "    return Ok();",
            "  }",
            "}") + "\n");
        var flow = new JsonObject
        {
            ["contract"] = "flows", ["version"] = 7, ["id"] = "click-toggle", ["name"] = "Remove from Want to Read", ["kind"] = "click",
            ["start"] = new JsonObject { ["at"] = "web/drawer.html:3", ["code"] = "(click)=\"toggle()\"", ["what"] = "button click" },
            ["actor"] = new JsonObject { ["who"] = "signed-in user", ["why"] = "[Authorize] (class BaseApiController)" },
            ["inputs"] = new JsonArray("Dto.SeriesIds"), ["checks"] = new JsonArray(),
            ["steps"] = new JsonArray(
                new JsonObject { ["kind"] = "http", ["what"] = "calls POST /api/want/add", ["at"] = "web/drawer.ts:9" },
                new JsonObject { ["kind"] = "call", ["what"] = "runs WantController.AddSeries", ["at"] = "src/WantController.cs:2" },
                new JsonObject { ["kind"] = "database", ["what"] = "saves AppUserWantToRead", ["at"] = "src/WantController.cs:9", ["code"] = "user.WantToRead.Add(new Want { SeriesId = id });" }),
            ["exits"] = new JsonArray(
                new JsonObject { ["kind"] = "Unauthorized", ["what"] = "answers Unauthorized", ["at"] = "src/WantController.cs:5", ["code"] = "if (user == null) return Unauthorized();",
                    ["conditions"] = new JsonArray(Cond("user == null", "if")) },
                new JsonObject { ["kind"] = "NotFound", ["what"] = "answers NotFound", ["at"] = "src/WantController.cs:6", ["code"] = "if (!await users.HasAccessToSeries(user.Id, dto.SeriesIds)) return NotFound();",
                    ["conditions"] = new JsonArray(Cond("!await users.HasAccessToSeries(user.Id, dto.SeriesIds)", "if"), Cond("user == null", "unless")) }),
            ["scenarios"] = new JsonArray(
                new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(1) },
                new JsonObject { ["name"] = "a", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) },
                new JsonObject { ["name"] = "b", ["exit"] = 2, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(1, "App.Tests.C1Fixture") }),
        };
        Write("specs/areas/want-to-read/click-toggle.json", flow.ToJsonString());
        Write("specs/flows/index.json", """{ "flows": [ { "id": "click-toggle", "file": "specs/areas/want-to-read/click-toggle.json", "kind": "click" } ] }""");
    }

    TestCases.Picks Picks()
    {
        var map = TestPages.Load(Root);
        return TestCases.For(Root, map.Areas[0].Flows[0], map.IsShared)!;
    }

    [Fact]
    public void A_kind_the_code_handles_is_closed_by_its_exit_or_guard_and_the_rest_are_open_on_facts()
    {
        WantToRead();
        var p = Picks();
        Assert.Equal(["B", "A", "H1", "H2", "G1"], p.Items.Select(i => i.Id));
        Assert.StartsWith("answers NotFound: ", p.Get("H1")!.Code, StringComparison.Ordinal);   // 🔒 first, then by name
        var g = p.Gates.ToDictionary(x => x.Kind);
        // E1: the filter at line 8 skips what is already there (D508: closed by code, never proposed).
        Assert.Equal(TestCases.Handled, g[1].State);
        Assert.Equal(["G1"], g[1].By);
        Assert.Equal("src/WantController.cs:8", p.Get("G1")!.At);
        Assert.Contains("Except(existing)", p.Get("G1")!.Code, StringComparison.Ordinal);
        // E2: a list of ids with no rule on it.
        Assert.Equal(TestCases.Open, g[2].State);
        Assert.Contains("series ids (SeriesIds)", g[2].Facts[0].Text, StringComparison.Ordinal);
        // E3 and E5: the access check that answers NotFound closes both.
        Assert.Equal((TestCases.Handled, "H1"), (g[3].State, g[3].By.Single()));
        Assert.Equal((TestCases.Handled, "H1"), (g[5].State, g[5].By.Single()));
        // E4: any signed-in user, no role.
        Assert.Equal(TestCases.Open, g[4].State);
        // E6: the star stays clickable while it saves.
        Assert.Equal(TestCases.Open, g[6].State);
        Assert.Equal("E6.1", Assert.Single(g[6].Facts).Id);
        Assert.Contains("stays clickable", g[6].Facts[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_button_that_spins_and_a_duplicate_validator_close_the_same_action_twice()
    {
        Write("specs/areas.yaml", "areas:\n- name: 'Add New'\n");
        Write("web/AddNew.tsx", "<div>\n  <SpinnerErrorButton\n    isSpinning={isAdding}\n    onPress={handleAdd}\n  >\n    Add\n  </SpinnerErrorButton>\n</div>\n");
        var flow = new JsonObject
        {
            ["id"] = "click-add", ["name"] = "Add {title}", ["kind"] = "click",
            ["start"] = new JsonObject { ["at"] = "web/AddNew.tsx:4", ["code"] = "onPress={handleAdd}", ["what"] = "SpinnerErrorButton onPress" },
            ["actor"] = new JsonObject { ["who"] = "signed-in user", ["why"] = "no access rule on the action; the app's fallback policy requires a signed-in user" },
            ["inputs"] = new JsonArray("SeriesResource.TvdbId", "SeriesResource.Path"),
            ["checks"] = new JsonArray(
                new JsonObject { ["rule"] = "SetValidator", ["at"] = "src/SeriesController.cs:115", ["code"] = "PostValidator.RuleFor(s => s.TvdbId).SetValidator(seriesExistsValidator);",
                    ["what"] = "SeriesResource.TvdbId: SetValidator(seriesExistsValidator: SeriesExistsValidator)" },
                new JsonObject { ["rule"] = "NotEmpty", ["at"] = "src/SeriesController.cs:88", ["code"] = ".NotEmpty()", ["what"] = "SeriesResource.Path: NotEmpty" }),
            ["steps"] = new JsonArray(new JsonObject { ["kind"] = "database", ["what"] = "saves Series", ["at"] = "src/SeriesService.cs:84" },
                // A default saved only when none exists (Sonarr's NamingConfig): a guard of its own, not a duplicate risk.
                new JsonObject { ["kind"] = "database", ["what"] = "saves NamingConfig", ["at"] = "src/NamingConfigService.cs:30",
                    ["conditions"] = new JsonArray(new JsonObject { ["at"] = "src/NamingConfigService.cs:28", ["code"] = "config == null", ["kind"] = "if" }) }),
            ["exits"] = new JsonArray(new JsonObject { ["kind"] = "throw", ["what"] = "throws SeriesNotFoundException", ["at"] = "src/Proxy.cs:60", ["code"] = "throw new SeriesNotFoundException(id);", ["conditions"] = new JsonArray() }),
            ["scenarios"] = new JsonArray(
                new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) },
                new JsonObject { ["name"] = "a", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }),
        };
        Write("specs/areas/add-new/click-add.json", flow.ToJsonString());
        Write("specs/flows/index.json", """{ "flows": [ { "id": "click-add", "file": "specs/areas/add-new/click-add.json", "kind": "click" } ] }""");
        var g = Picks().Gates.ToDictionary(x => x.Kind);
        Assert.Equal(TestCases.Handled, g[1].State);   // SeriesExists: the saved thing's own exists check
        Assert.Equal(TestCases.Handled, g[2].State);   // the path's NotEmpty rule
        Assert.Equal(TestCases.Impossible, g[3].State); // ids, but no data kept per user: one library
        Assert.Equal(TestCases.Open, g[4].State);      // "fallback policy" is no role
        Assert.Equal(TestCases.Handled, g[5].State);   // a not-found exit
        Assert.Equal(TestCases.Handled, g[6].State);   // spinning while adding, and a duplicate check behind it
    }

    [Fact]
    public void Ways_keep_their_own_conditions_a_passed_negation_reads_plainly_and_a_screens_request_stays_open_for_the_writer()
    {
        // D509's fresh check: conditions of two ways were one list, and "!x is false" was misread. D512 undid D510's narrowing
        // (a read-only screen's fields opened nothing): the request may carry query parameters `inputs` doesn't list (D511),
        // so empty input and no-longer-exists stay open for the writer, who reads the request.
        Write("specs/areas.yaml", "areas:\n- name: 'Notes'\n");
        var save = new JsonObject
        {
            ["id"] = "click-save", ["name"] = "Save note", ["kind"] = "click", ["inputs"] = new JsonArray("NoteDto.Text"),
            ["actor"] = new JsonObject { ["who"] = "signed-in user" },
            ["steps"] = new JsonArray(new JsonObject { ["kind"] = "database", ["what"] = "saves Note", ["at"] = "src/A.cs:5",
                ["conditions"] = new JsonArray(Cond("dto.Pinned", "if")) }),
            ["exits"] = new JsonArray(
                new JsonObject { ["kind"] = "BadRequest", ["what"] = "answers BadRequest", ["at"] = "src/A.cs:10", ["code"] = "return BadRequest();",
                    ["conditions"] = new JsonArray(Cond("await db.CommitAsync()", "unless"), Cond("!db.HasChanges()", "unless")) },
                new JsonObject { ["kind"] = "BadRequest", ["what"] = "answers BadRequest", ["at"] = "src/A.cs:20", ["code"] = "return BadRequest();",
                    ["conditions"] = new JsonArray(Cond("dto.Text == null", "if")) }),
            ["scenarios"] = new JsonArray(new JsonObject { ["name"] = "main", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) },
                new JsonObject { ["name"] = "a", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) },
                new JsonObject { ["name"] = "b", ["exit"] = 2, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }),
        };
        var screen = new JsonObject
        {
            ["id"] = "screen-notes", ["name"] = "Notes (/notes)", ["kind"] = "screen-opens", ["inputs"] = new JsonArray("FilterDto.Name", "FilterDto.Id"),
            ["actor"] = new JsonObject { ["who"] = "signed-in user" },
            ["steps"] = new JsonArray(new JsonObject { ["kind"] = "database", ["what"] = "reads AppUserNotes", ["at"] = "src/B.cs:3" }),
            ["exits"] = new JsonArray(),
            ["scenarios"] = new JsonArray(new JsonObject { ["name"] = "main", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(1) }),
        };
        Write("specs/areas/notes/click-save.json", save.ToJsonString());
        Write("specs/areas/notes/screen-notes.json", screen.ToJsonString());
        Write("specs/flows/index.json", """{ "flows": [ { "id": "click-save", "file": "specs/areas/notes/click-save.json" }, { "id": "screen-notes", "file": "specs/areas/notes/screen-notes.json" } ] }""");
        var map = TestPages.Load(Root);
        var p = TestCases.For(Root, map.Areas[0].Flows.Single(f => f.Id == "click-save"), map.IsShared)!;
        var h = p.Get("H1")!;
        Assert.EndsWith("(2 ways)", h.Code, StringComparison.Ordinal);
        Assert.Contains("(way 1) only if `db.HasChanges()` (an earlier guard)", h.Conditions);
        Assert.Contains("(way 2) only if `dto.Text == null`", h.Conditions);
        Assert.Contains("changes: saves Note (only if `dto.Pinned`)", p.Get("B")!.Code, StringComparison.Ordinal);
        var g = TestCases.For(Root, map.Areas[0].Flows.Single(f => f.Id == "screen-notes"), map.IsShared)!.Gates.ToDictionary(x => x.Kind);
        Assert.Equal(TestCases.Open, g[2].State);   // D512: the writer judges a screen's Name
        Assert.Equal(TestCases.Open, g[5].State);   // and its request's Id
        Assert.Equal(TestCases.Open, g[3].State);   // an id, and data kept per user (AppUserNotes)
    }

    void Answer(string json) => Write(".stangent/tests/words/output.json", json);

    /// <summary>The page's script (cited by the flow's request step) and a file off the flow's way, for the writer to cite.</summary>
    void Sources()
    {
        Write("web/drawer.ts", "export class Drawer {\n  toggle() {\n    if (!this.account.canChangeLists()) { return; }\n    this.api.add(this.ids);\n  }\n}\n");
        Write("src/Roles.cs", "public static class Roles { public const string Admin = \"Admin\"; }\n");
    }

    static string Looked(string at, string quote) => $$"""{ "at": "{{at}}", "quote": "{{quote.Replace("\"", "\\\"", StringComparison.Ordinal)}}" }""";

    const string Lines = """
        "lines": [ { "item": "B", "text": "Add a series to your Want to Read list." },
                   { "item": "A", "text": "Any signed-in user." },
                   { "item": "H1", "text": "Someone who may not see the series is told it doesn't exist." },
                   { "item": "H2", "text": "Someone not signed in is refused." },
                   { "item": "G1", "text": "A series already on the list isn't added again." } ]
        """;

    [Fact]
    public void The_writer_words_behaviours_and_proposes_only_open_kinds_checked_by_code_and_the_pm_answers_by_number()
    {
        WantToRead();
        Sources();
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=x@x", "commit", "-q", "-m", "setup");
        var mapId = TestPages.Load(Root).MapId;

        // D743, changed on purpose (it was refused): no area ranked and none named, code's suggestion picks the area whose
        // behaviour saves data; with no cost choice it is counted, nothing prepared (rule 9). Named, the same.
        var (byCode, nothing) = TestWords.Run(repo.Repo, mapId, [], null);
        Assert.Null(nothing);
        Assert.Equal(1, (int)byCode["waiting"]!);
        Assert.Equal("map_needed", Assert.Throws<StangentException>(() => TestWords.Run(repo.Repo, null, [1], "1")).Code);
        var (counted, none) = TestWords.Run(repo.Repo, mapId, [1], null);
        Assert.Null(none);
        Assert.Equal(1, (int)counted["waiting"]!);
        Assert.Contains("--area 1", (string)counted["next"]!, StringComparison.Ordinal);

        var (_, step) = TestWords.Run(repo.Repo, mapId, [1], "1");
        Assert.Equal("words", step!.Action);
        var input = File.ReadAllText(Path.Combine(Root, ".stangent/tests/words/input.md"));
        Assert.Contains("- **G1** (guard): `filtered before saving: var idsToAdd = dto.SeriesIds.Except(existing);`", input, StringComparison.Ordinal);
        Assert.Contains("- **E6** The same action twice, fast:", input, StringComparison.Ordinal);
        Assert.DoesNotContain("- **E1**", input, StringComparison.Ordinal);   // handled: never offered
        Assert.Equal("Read,Grep,Glob", (string)TestWords.DriverLimits(repo.Repo)["tools"]!);   // D512: it reads the code

        // D513 (2): a kind code closed, a quote not on its line, a case with no line on the flow's way, a case citing a guard
        // against its own kind, and a code name in a line: one retry, nothing kept.
        Answer("{ \"flows\": [ { \"flow\": \"T1\", \"name\": \"Add to Want to Read\", " + Lines.Replace("Someone not signed in is refused.", "HasAccessToSeries refuses it.", StringComparison.Ordinal) + $$"""
            , "answers": [ { "kind": "E1", "answer": "case", "text": "Adding a series twice adds it twice.", "why": "no check", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("src/WantController.cs:9", "user.WantToRead.Add(new Want")}} ] },
                           { "kind": "E2", "answer": "case", "text": "An empty list is accepted.", "why": "no rule on the ids", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("src/WantController.cs:3", "var idsToAdd = dto.SeriesIds")}} ] },
                           { "kind": "E4", "answer": "case", "text": "A read-only account can change its list.", "why": "no role check", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("src/Roles.cs:1", "public const string Admin")}} ] },
                           { "kind": "E6", "answer": "case", "text": "Clicking twice quickly may add it twice.", "why": "nothing stops a second request", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("src/WantController.cs:8", "var idsToAdd = dto.SeriesIds.Except(existing);")}} ] } ] } ] }
            """);
        var (_, retry) = TestWords.Check(repo.Repo, null);
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.Contains("E1: the code already closes this kind here (G1)", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.Contains("E2: `src/WantController.cs:3`: line 3 doesn't hold the quote; line 8 does", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.Contains("E4: none of its lines is on this flow's way", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.Contains("E6: `src/WantController.cs:8`", StringComparison.Ordinal) && e.Contains("is a guard against this kind", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.Contains("H2: it names `HasAccessToSeries`", StringComparison.Ordinal));
        Assert.False(File.Exists(TestWords.WordsPath(Root)));

        Answer("{ \"flows\": [ { \"flow\": \"T1\", \"name\": \"Add to Want to Read\", " + Lines + $$"""
            , "answers": [ { "kind": "E2", "answer": "case", "text": "Sending an empty list may still say it worked.", "why": "nothing checks the ids list is non-empty", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("src/WantController.cs:8", "dto.SeriesIds.Except(existing)")}} ] },
                           { "kind": "E4", "answer": "none", "text": "The app has no role that may not keep a list.", "looked": [ {{Looked("src/Roles.cs:1", "public const string Admin")}} ] },
                           { "kind": "E6", "answer": "case", "text": "Clicking the star twice quickly may add and remove it in the wrong order.", "why": "the button has no busy binding", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("web/drawer.html:3", "(click)=\"toggle()\"")}} ] } ] } ] }
            """);
        var (done, check) = TestWords.Check(repo.Repo, null);
        Assert.Equal("checked", check.Status);
        Assert.Equal(["click-toggle"], done["worded"]!.AsArray().Select(x => (string)x!));
        Assert.Empty(SchemaRegistry.Embedded.Validate(TestWords.Schema, File.ReadAllText(TestWords.WordsPath(Root))));

        // The PM's page leads with the behaviour; the developer page keeps the exits.
        var page = File.ReadAllText(Path.Combine(Root, "specs/tests/want-to-read.md"));
        Assert.Contains("## 1.1 Add a series to your Want to Read list.", page, StringComparison.Ordinal);
        Assert.Contains("Started by: Any signed-in user. · call: not ranked yet", page, StringComparison.Ordinal);
        // D715: each rule line carries its tag (changed on purpose).
        Assert.Contains("- ✅ tested · Access · Someone who may not see the series is told it doesn't exist.", page, StringComparison.Ordinal);
        Assert.Contains("- ❌ not tested · Access · Someone not signed in is refused.", page, StringComparison.Ordinal);
        // D774, changed on purpose: each case says why it matters (here the AI's reason), and its weight only when it looks serious.
        Assert.Contains("- **1.1 E6** The same action twice, fast: Clicking the star twice quickly may add and remove it in the wrong order. · It is a small annoyance for the user. (the AI's) — your answer: not yet", page, StringComparison.Ordinal);
        Assert.Contains("- Already handled by the app:\n  - The same thing added twice: A series already on the list isn't added again.\n", page, StringComparison.Ordinal);
        Assert.Contains("- Judged no real risk here: a role that shouldn't get in (the reasons on the [developer page](dev/want-to-read.md))", page, StringComparison.Ordinal);
        Assert.DoesNotContain("WantController.cs", page, StringComparison.Ordinal);
        var dev = File.ReadAllText(Path.Combine(Root, "specs/tests/dev/want-to-read.md"));
        Assert.Contains("`src/WantController.cs:6`", dev, StringComparison.Ordinal);
        Assert.Contains("**E1** The same thing added twice: handled", dev, StringComparison.Ordinal);
        Assert.Contains("[flow file](../../areas/want-to-read/click-toggle.md)", dev, StringComparison.Ordinal);
        Assert.Contains("- **E4** none: The app has no role that may not keep a list.\n  - `src/Roles.cs:1` `public const string Admin`", dev, StringComparison.Ordinal);
        Assert.Contains("- **E6** case: Clicking the star twice quickly may add and remove it in the wrong order. Why unhandled: the button has no busy binding", dev, StringComparison.Ordinal);

        // Reused while nothing changed: nothing to word, nothing paid.
        Assert.Null(TestWords.Run(repo.Repo, mapId, [1], "1").Step);

        // Answers: one case, a kind for the area, a case never proposed refused, a gone flow refused by `tests map`.
        // D774, changed on purpose: the scale everything is ranked on; "gap" alone doesn't say how much it matters, and "fine" is not needed.
        Assert.Contains("important, not handled (\"should toggle once\")", (string)TestPages.Answer(Root, "1.1 E6", "important", mapId, "should toggle once")["summary"]!, StringComparison.Ordinal);
        Assert.Contains("not needed, fine as it is", (string)TestPages.Answer(Root, "1 E2", "fine", mapId)["summary"]!, StringComparison.Ordinal);
        Assert.Contains("critical or important", Assert.Throws<StangentException>(() => TestPages.Answer(Root, "1.1 E6", "gap", mapId)).Message, StringComparison.Ordinal);
        Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => TestPages.Answer(Root, "1.1 E1", "critical", mapId)).Code);
        Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => TestPages.Answer(Root, "1", "critical", mapId, "a note")).Code);
        TestPages.Write(Root);
        page = File.ReadAllText(Path.Combine(Root, "specs/tests/want-to-read.md"));
        Assert.Contains("❌ **important, not handled**: you said “should toggle once” (not committed yet)", page, StringComparison.Ordinal);
        Assert.Contains("Sending an empty list may still say it worked. · It is a small annoyance for the user. (the AI's) — not needed, fine as it is (not committed yet) (your answer for the area)", page, StringComparison.Ordinal);
        var map = TestPages.Load(Root);
        Assert.Equal(("important", "should toggle once"), (map.CaseCalls["flow:click-toggle E6"].Call, map.CaseCalls["flow:click-toggle E6"].Note));
        File.AppendAllText(TestPages.AnswersPath(Root), "  'flow:click-gone E6': critical\n");
        var refused = Assert.Throws<StangentException>(() => TestPages.Write(Root));
        Assert.Contains(refused.Details, d => d.Contains("no flow 'click-gone'", StringComparison.Ordinal));
    }

    [Fact]
    public void The_dashboard_shows_each_proposed_case_numbered_with_its_answer_and_whether_it_is_saved()
    {
        // D708: the Tests page's data holds the behaviour in business words and its edge cases as `tests answer` numbers them.
        WantToRead();
        Sources();
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=x@x", "commit", "-q", "-m", "setup");
        var mapId = TestPages.Load(Root).MapId;
        TestWords.Run(repo.Repo, mapId, [1], "1");
        Answer("{ \"flows\": [ { \"flow\": \"T1\", \"name\": \"Add to Want to Read\", " + Lines + $$"""
            , "answers": [ { "kind": "E2", "answer": "case", "text": "Sending an empty list may still say it worked.", "why": "nothing checks the ids list is non-empty", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("src/WantController.cs:8", "dto.SeriesIds.Except(existing)")}} ] },
                           { "kind": "E4", "answer": "none", "text": "The app has no role that may not keep a list.", "looked": [ {{Looked("src/Roles.cs:1", "public const string Admin")}} ] },
                           { "kind": "E6", "answer": "case", "text": "Clicking the star twice quickly may add and remove it in the wrong order.", "why": "the button has no busy binding", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("web/drawer.html:3", "(click)=\"toggle()\"")}} ] } ] } ] }
            """);
        Assert.Equal("checked", TestWords.Check(repo.Repo, null).Item2.Status);

        var page = TestPages.Overview(Root);
        Assert.Equal(2, (int)page["casesWaiting"]!);
        var b = page["areas"]![0]!["behaviours"]![0]!;
        Assert.Equal(("Add a series to your Want to Read list.", false), ((string)b["name"]!, (bool)b["codeName"]!));
        Assert.Equal(["1.1 E2", "1.1 E6"], b["cases"]!.AsArray().Select(c => (string)c!["number"]!));
        Assert.Null((string?)b["cases"]![1]!["answer"]);

        // A behaviour's own answer, and a kind for the whole area given in Claude Code, shown on the behaviour as the area's.
        TestPages.Answer(Root, "1.1 E6", "critical", mapId, "should toggle once");
        TestPages.Answer(Root, "1 E2", "not-needed", mapId);
        page = TestPages.Overview(Root);
        var cases = page["areas"]![0]!["behaviours"]![0]!["cases"]!.AsArray();
        Assert.Equal(("not-needed", true, false), ((string)cases[0]!["answer"]!, (bool)cases[0]!["ofArea"]!, (bool)cases[0]!["saved"]!));
        Assert.Equal(("critical", "should toggle once", false), ((string)cases[1]!["answer"]!, (string)cases[1]!["note"]!, (bool)cases[1]!["saved"]!));
        Assert.Equal((0, 2), ((int)page["casesWaiting"]!, (int)page["unsaved"]!));

        Git("add", "-A");
        Git("-c", "user.name=Pat", "-c", "user.email=p@x", "commit", "-q", "-m", "answers");
        cases = TestPages.Overview(Root)["areas"]![0]!["behaviours"]![0]!["cases"]!.AsArray();
        Assert.Equal((true, "Pat"), ((bool)cases[1]!["saved"]!, (string?)cases[1]!["by"]));

        // Fresh check: the behaviour's own saved answer taken back leaves the area's showing; it is still a change, not saved.
        TestPages.Answer(Root, "1 E6", "not-needed", mapId);
        Git("add", "-A");
        Git("-c", "user.name=Pat", "-c", "user.email=p@x", "commit", "-q", "-m", "area answer");
        TestPages.Answer(Root, "1.1 E6", "clear", mapId);
        page = TestPages.Overview(Root);
        var e6 = page["areas"]![0]!["behaviours"]![0]!["cases"]!.AsArray()[1]!;
        Assert.Equal(("not-needed", true, false), ((string)e6["answer"]!, (bool)e6["ofArea"]!, (bool)e6["saved"]!));
        Assert.Equal(1, (int)page["unsaved"]!);
    }

    [Fact]
    public void The_pm_ranks_one_rule_and_one_edge_case_on_the_same_scale()
    {
        // D773: "i cant say which one is critical or not", said of the single rules and cases of one behaviour.
        WantToRead();
        Sources();
        Git("init", "-q");
        var mapId = TestPages.Load(Root).MapId;
        TestWords.Run(repo.Repo, mapId, [1], "1");
        Answer("{ \"flows\": [ { \"flow\": \"T1\", \"name\": \"Add to Want to Read\", " + Lines + $$"""
            , "answers": [ { "kind": "E2", "answer": "case", "text": "Sending an empty list may still say it worked.", "why": "nothing checks the ids list is non-empty", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("src/WantController.cs:8", "dto.SeriesIds.Except(existing)")}} ] },
                           { "kind": "E4", "answer": "none", "text": "The app has no role that may not keep a list.", "looked": [ {{Looked("src/Roles.cs:1", "public const string Admin")}} ] },
                           { "kind": "E6", "answer": "case", "text": "Clicking the star twice quickly may add and remove it in the wrong order.", "why": "the button has no busy binding", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("web/drawer.html:3", "(click)=\"toggle()\"")}} ] } ] } ] }
            """);
        Assert.Equal("checked", TestWords.Check(repo.Repo, null).Item2.Status);
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=x@x", "commit", "-q", "-m", "setup");
        JsonObject First() => TestPages.Overview(Root)["areas"]![0]!["behaviours"]![0]!.AsObject();
        List<JsonObject> Rules() => [.. First()["parts"]!["does"]!.AsArray().Concat(First()["parts"]!["access"]!.AsArray()).OfType<JsonObject>()];

        // Every rule of the opened row has a number of its own, and none is ranked yet.
        var rules = Rules();
        Assert.True(rules.Count > 2);
        Assert.Equal(rules.Count, rules.Select(r => (string)r["number"]!).Distinct().Count());
        Assert.All(rules, r => Assert.Equal(("", true), ((string)r["priority"]!, (bool)r["saved"]!)));

        // Each can be ranked; the others stay as they are, and each counts as one answer to save.
        foreach (var r in rules) TestPages.Answer(Root, (string)r["number"]!, "critical", mapId);
        Assert.All(Rules(), r => Assert.Equal(("critical", false), ((string)r["priority"]!, (bool)r["saved"]!)));
        Assert.Equal(rules.Count, TestPages.Unsaved(Root));
        foreach (var r in rules.Skip(1)) TestPages.Answer(Root, (string)r["number"]!, "clear", mapId);
        TestPages.Answer(Root, (string)rules[0]["number"]!, "not needed", mapId);
        Assert.Equal(["not-needed", .. rules.Skip(1).Select(_ => "")], Rules().Select(r => (string)r["priority"]!));
        Assert.Contains("rules:\n  'flow:", File.ReadAllText(TestPages.AnswersPath(Root)));
        TestPages.Write(Root);
        Assert.Contains("the usual way, start to finish · your call: not needed", File.ReadAllText(Path.Combine(Root, TestPages.Folder, "want-to-read.md")));
        Assert.Throws<StangentException>(() => TestPages.Answer(Root, "1.1 Rdeadbeef", "critical", mapId));

        // D774: an edge case takes the same three, and changing the call is one answer; taken back, it waits again.
        JsonObject E6() => First()["cases"]!.AsArray().OfType<JsonObject>().Single(c => (string)c["number"]! == "1.1 E6");
        Assert.Equal((null, "minor", "ai"), ((string?)E6()["answer"], (string)E6()["weight"]!, (string)E6()["weightBy"]!));
        TestPages.Answer(Root, "1.1 E6", "critical", mapId, "should toggle once");
        Assert.Equal(("critical", "should toggle once", false), ((string)E6()["answer"]!, (string)E6()["note"]!, (bool)E6()["saved"]!));
        TestPages.Answer(Root, "1.1 E6", "clear", mapId);
        Assert.Null((string?)E6()["answer"]);
        Assert.Equal(2, (int)TestPages.Overview(Root)["casesWaiting"]!);

        // Answers written before it are read on the scale, a weight alone still waiting; a weight on today's words is refused.
        var before = File.ReadAllText(TestPages.AnswersPath(Root));
        TestPages.Given? Given(string old) { File.WriteAllText(TestPages.AnswersPath(Root), before + $"cases:\n  'flow:click-toggle E6': {old}\n"); return TestPages.Load(Root).CaseCalls.GetValueOrDefault("flow:click-toggle E6"); }
        Assert.Equal(["critical", "important", "important", "not-needed", null],
            new[] { "gap serious 'should toggle once'", "gap minor", "gap", "fine serious", "not-answered serious" }.Select(old => Given(old)?.Call));
        Assert.Equal("should toggle once", Given("gap serious 'should toggle once'")!.Note);
        Assert.Equal("bad_answers", Assert.Throws<StangentException>(() => Given("critical minor")).Code);
        File.WriteAllText(TestPages.AnswersPath(Root), before);

        // A rule whose words left the code is listed, never refused or dropped.
        var answers = TestPages.AnswersPath(Root);
        File.WriteAllText(answers, File.ReadAllText(answers).Replace("rule the usual way", "rule answers 418", StringComparison.Ordinal));
        Assert.EndsWith("rule answers 418", (string)Assert.Single(TestPages.Write(Root)["rulesGone"]!.AsArray())!);
        Assert.Contains("answers 418", File.ReadAllText(answers));
    }

    [Fact]
    public void A_kind_the_writer_finds_handled_closes_it_on_both_pages_with_its_line()
    {
        // D512 (3): a handled answer whose line is on the flow's way (the page's script) closes the kind, marked as the writer's.
        WantToRead();
        Sources();
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=x@x", "commit", "-q", "-m", "setup");
        var mapId = TestPages.Load(Root).MapId;
        TestWords.Run(repo.Repo, mapId, [1], "1");
        Answer("{ \"flows\": [ { \"flow\": \"T1\", \"name\": \"Add to Want to Read\", " + Lines + $$"""
            , "answers": [ { "kind": "E2", "answer": "none", "text": "The star always sends the one series shown.", "looked": [ {{Looked("web/drawer.ts:4", "this.api.add(this.ids);")}} ] },
                           { "kind": "E4", "answer": "handled", "text": "Accounts that may not change lists can't use the star.", "looked": [ {{Looked("web/drawer.ts:3", "if (!this.account.canChangeLists())")}} ] },
                           { "kind": "E6", "answer": "case", "text": "Clicking the star twice quickly may add it and take it off again.", "why": "no busy binding on the button", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("web/drawer.html:3", "(click)=\"toggle()\"")}} ] } ] } ] }
            """);
        Assert.Equal("checked", TestWords.Check(repo.Repo, null).Step.Status);
        var page = File.ReadAllText(Path.Combine(Root, "specs/tests/want-to-read.md"));
        Assert.Contains("  - A role that shouldn't get in: Accounts that may not change lists can't use the star. *(found by the writer, line checked by code)*", page, StringComparison.Ordinal);
        Assert.Contains("- Judged no real risk here: empty or too much input", page, StringComparison.Ordinal);
        Assert.DoesNotContain("1.1 E4", page, StringComparison.Ordinal);
        Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => TestPages.Answer(Root, "1.1 E4", "critical", mapId)).Code);
        var dev = File.ReadAllText(Path.Combine(Root, "specs/tests/dev/want-to-read.md"));
        Assert.Contains("- **E4** handled: Accounts that may not change lists can't use the star.\n  - `web/drawer.ts:3` `if (!this.account.canChangeLists())`", dev, StringComparison.Ordinal);
        Assert.Contains("1 case proposed, 1 found handled, 1 judged no risk, 0 dropped", dev, StringComparison.Ordinal);
    }

    /// <summary>D512 (6): a graph with a handler's declaration, a queue whose implementation drops an equal command, and
    /// access rules with or without a role policy.</summary>
    void SaveGraph(bool withRole)
    {
        var f = new Stangent.Graph.ProjectFragment { ProjectId = "App", Fingerprint = "x" };
        f.Nodes.Add(new Stangent.Graph.Node("App|M:ListController.Get", "method", "ListController.Get", "App", "src/ListController.cs", 2, 5));
        f.Nodes.Add(new Stangent.Graph.Node("App|M:Handler.Handle", "method", "Handler.Handle", "App", "src/Handler.cs", 2, 4));
        f.Nodes.Add(new Stangent.Graph.Node("App|M:IQueue.Push", "method", "IQueue.Push", "App", "src/IQueue.cs", 1, 1));
        f.Nodes.Add(new Stangent.Graph.Node("App|M:Queue.Push", "method", "Queue.Push", "App", "src/Queue.cs", 2, 8));
        f.Edges.Add(new Stangent.Graph.Edge("App|M:Handler.Handle", "App|M:IQueue.Push", Stangent.Graph.EdgeKind.Calls, Stangent.Graph.Label.Certain));
        f.Edges.Add(new Stangent.Graph.Edge("App|M:IQueue.Push", "App|M:Queue.Push", Stangent.Graph.EdgeKind.DispatchesTo, Stangent.Graph.Label.Certain));
        f.Facts.Add(new Stangent.Graph.Fact("compiler", "auth", "App|M:ListController.Get", "src/ListController.cs", 1,
            new Dictionary<string, string> { ["rule"] = "authorize", ["from"] = "method", ["roles"] = "", ["policy"] = withRole ? "RequireAdminRole" : "UI" }));
        var g = new Stangent.Graph.CodeGraph { Commit = "x" };
        g.Fragments["App"] = f;
        Stangent.Graph.GraphStore.Save(g, Stangent.Graph.GraphStore.PathFor(repo.Repo));
    }

    [Fact]
    public void The_gates_read_the_graph_for_query_parameters_a_queue_that_drops_equal_commands_and_whether_roles_exist()
    {
        Write("specs/areas.yaml", "areas:\n- name: 'Lists'\n");
        Write("src/ListController.cs", "public class ListController {\n  public ActionResult Get(\n      [FromQuery] Filter filter, int? userId,\n      CancellationToken ct = default)\n  { return Ok(lists.For(userId)); }\n}\n");
        Write("src/Handler.cs", "public class Handler {\n  public void Handle(AddedEvent e)\n  {\n    _queue.Push(new RefreshCommand(e.Id));\n  }\n}\n");
        Write("src/Queue.cs", string.Join("\n", "public class Queue {", "  public Command Push(Command command)", "  {", "    _logger.Trace(\"already queued?\");",
            "    var existing = queued.FirstOrDefault(c => Comparer.Equals(c, command));", "    if (existing != null) return existing;", "    queued.Add(command); return command;", "  }", "}") + "\n");
        var get = new JsonObject
        {
            ["id"] = "screen-lists", ["name"] = "Lists (/lists)", ["kind"] = "screen-opens", ["inputs"] = new JsonArray(),
            ["actor"] = new JsonObject { ["who"] = "signed-in user", ["why"] = "[Authorize] (method)" },
            ["steps"] = new JsonArray(new JsonObject { ["kind"] = "call", ["what"] = "runs ListController.Get", ["at"] = "src/ListController.cs:2", ["point"] = "App|M:ListController.Get" },
                new JsonObject { ["kind"] = "database", ["what"] = "reads AppUserLists", ["at"] = "src/ListController.cs:5" }),
            ["exits"] = new JsonArray(),
            ["scenarios"] = new JsonArray(new JsonObject { ["name"] = "main", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }),
        };
        var handler = new JsonObject
        {
            ["id"] = "handler-added", ["name"] = "Handler.Handle on AddedEvent", ["kind"] = "handler", ["inputs"] = new JsonArray(),
            ["actor"] = new JsonObject { ["who"] = "the app itself" },
            ["steps"] = new JsonArray(new JsonObject { ["kind"] = "queue", ["what"] = "queues RefreshCommand, which runs later, in the background", ["at"] = "src/Handler.cs:4" }),
            ["exits"] = new JsonArray(),
            ["scenarios"] = new JsonArray(new JsonObject { ["name"] = "main", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }),
        };
        Write("specs/areas/lists/screen-lists.json", get.ToJsonString());
        Write("specs/areas/lists/handler-added.json", handler.ToJsonString());
        Write("specs/flows/index.json", """{ "flows": [ { "id": "screen-lists", "file": "specs/areas/lists/screen-lists.json" }, { "id": "handler-added", "file": "specs/areas/lists/handler-added.json" } ] }""");
        Dictionary<int, TestCases.Gate> Gates(string id)
        {
            var map = TestPages.Load(Root);
            return TestCases.For(Root, map.Areas[0].Flows.Single(f => f.Id == id), map.IsShared)!.Gates.ToDictionary(x => x.Kind);
        }

        // No graph: the gates read the flow files only, and say so.
        Assert.Contains("No code graph is built", TestCases.GraphNote(Root), StringComparison.Ordinal);
        Assert.Equal(TestCases.Open, Gates("handler-added")[6].State);
        Assert.Equal(TestCases.Open, Gates("screen-lists")[4].State);

        SaveGraph(withRole: false);
        Assert.Null(TestCases.GraphNote(Root));
        var g = Gates("screen-lists");
        Assert.Contains(g[3].Facts, f => f.Text.Contains("user id (UserId)", StringComparison.Ordinal));   // the query parameter
        Assert.Equal(TestCases.Open, g[3].State);
        Assert.DoesNotContain(g[3].Facts, f => f.Text.Contains("CancellationToken", StringComparison.OrdinalIgnoreCase) || f.Text.Contains("(Ct)", StringComparison.Ordinal));
        Assert.Equal(TestCases.Impossible, g[4].State);   // a sign-in policy is no role: one kind of account
        Assert.Contains("no role", g[4].Why, StringComparison.Ordinal);
        var h = TestCases.For(Root, TestPages.Load(Root).Areas[0].Flows.Single(f => f.Id == "handler-added"), TestPages.Load(Root).IsShared)!;
        var e6 = h.Gates.Single(x => x.Kind == 6);
        Assert.Equal(TestCases.Handled, e6.State);   // the queue returns an equal command already there
        var guard = h.Get(Assert.Single(e6.By))!;
        Assert.Equal("src/Queue.cs:5", guard.At);
        Assert.Contains("FirstOrDefault(c => Comparer.Equals(c, command))", guard.Code, StringComparison.Ordinal);

        SaveGraph(withRole: true);
        Assert.Equal(TestCases.Open, Gates("screen-lists")[4].State);   // a role policy exists somewhere
    }

    [Fact]
    public void A_role_rule_on_an_endpoint_the_flow_runs_marks_it_locked_from_the_graph_without_changing_the_picks()
    {
        // D518: [Authorize(Policy = "RequireAdminRole")] refuses before the app's code runs, so the flow file has no exit for it.
        Write("specs/areas.yaml", "areas:\n- name: 'Lists'\n");
        Write("src/ListController.cs", "public class ListController {\n  public ActionResult Get(int? userId)\n  { return Ok(lists.For(userId)); }\n}\n");
        var flow = new JsonObject
        {
            ["id"] = "screen-lists", ["name"] = "Lists (/lists)", ["kind"] = "screen-opens", ["inputs"] = new JsonArray(),
            ["actor"] = new JsonObject { ["who"] = "signed-in user", ["why"] = "[Authorize] (method)" },
            ["steps"] = new JsonArray(new JsonObject { ["kind"] = "database", ["what"] = "saves AppUserLists", ["at"] = "src/ListController.cs:3" },
                new JsonObject { ["kind"] = "call", ["what"] = "runs ListController.Get", ["at"] = "src/ListController.cs:2", ["point"] = "App|M:ListController.Get" }),
            ["exits"] = new JsonArray(),
            ["scenarios"] = new JsonArray(new JsonObject { ["name"] = "main", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }),
        };
        Write("specs/areas/lists/screen-lists.json", flow.ToJsonString());
        Write("specs/flows/index.json", """{ "flows": [ { "id": "screen-lists", "file": "specs/areas/lists/screen-lists.json" } ] }""");
        TestPages.FlowRow Row() => TestPages.Load(Root).Areas[0].Flows.Single();
        TestCases.Picks Picks() { var map = TestPages.Load(Root); return TestCases.For(Root, map.Areas[0].Flows.Single(), map.IsShared)!; }

        // No graph: code sees a save and no refusal.
        Assert.Equal("💼", Row().Kind);

        // A sign-in policy names no role: nothing is added.
        SaveGraph(withRole: false);
        Assert.Equal("💼", Row().Kind);
        Assert.DoesNotContain(Row().Paths, p => p.Rule);

        SaveGraph(withRole: true);
        var row = Row();
        Assert.Equal("🔒", row.Kind);
        var rule = Assert.Single(row.Paths, p => p.Rule);
        Assert.Equal(("🔒", "only users meeting policy RequireAdminRole may run ListController.Get", "unmeasured", "src/ListController.cs:2"),
            (rule.Kind, rule.Name, rule.Mark, rule.Place));
        Assert.Equal("[Authorize(Policy = \"RequireAdminRole\")] on the method", rule.Code);
        Assert.Equal(TestPages.RuleWhy, rule.Why);
        // Not one of the writer's items (its hash changes only through D514's gates): kept words stay valid.
        var picks = Picks();
        Assert.DoesNotContain(picks.Items, i => i.Kind == "handled");
        Assert.DoesNotContain(picks.Paths.Values.SelectMany(x => x), p => p.Rule);

        TestPages.Write(Root);
        var page = File.ReadAllText(Path.Combine(Root, "specs/tests/lists.md"));
        var who = page[page.IndexOf("## Who may do it, not tested", StringComparison.Ordinal)..];
        Assert.Contains("- ⚪ not measured · **1.1** `only users meeting policy RequireAdminRole may run ListController.Get` *(the code's words)*", who, StringComparison.Ordinal);
        var dev = File.ReadAllText(Path.Combine(Root, "specs/tests/dev/lists.md"));
        Assert.Contains("- ⚪ **1.1** Lists (/lists): only users meeting policy RequireAdminRole may run ListController.Get (`src/ListController.cs:2`)", dev, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_words_the_page_shows_the_codes_labels_marked_and_how_to_write_them()
    {
        WantToRead();
        TestPages.Write(Root);
        var page = File.ReadAllText(Path.Combine(Root, "specs/tests/want-to-read.md"));
        Assert.Contains("## 1.1 Remove from Want to Read *(the code's name)*", page, StringComparison.Ordinal);
        Assert.Contains("`answers NotFound` *(the code's words)*", page, StringComparison.Ordinal);
        Assert.Contains("plugin/scripts/tests-words-run.sh --max-cost 1 --map ", page, StringComparison.Ordinal);
        Assert.Contains("Possible here, not proposed yet: empty or too much input, a role that shouldn't get in, the same action twice, fast", page, StringComparison.Ordinal);
    }

    /// <summary>The kinds' answers that pass the check, for tests about the writer's own cases (D634).</summary>
    static string PassingAnswers => $$"""
        , "answers": [ { "kind": "E2", "answer": "case", "text": "Sending an empty list may still say it worked.", "why": "nothing checks the ids list is non-empty", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("src/WantController.cs:8", "dto.SeriesIds.Except(existing)")}} ] },
                       { "kind": "E4", "answer": "none", "text": "The app has no role that may not keep a list.", "looked": [ {{Looked("src/Roles.cs:1", "public const string Admin")}} ] },
                       { "kind": "E6", "answer": "case", "text": "Clicking the star twice quickly may add and remove it in the wrong order.", "why": "the button has no busy binding", "weight": "minor", "weightWhy": "It is a small annoyance for the user.", "looked": [ {{Looked("web/drawer.html:3", "(click)=\"toggle()\"")}} ] } ]
        """;

    // D717, D741: the writer's answers give a short name and each case a weight, as version 4 of its output asks.
    static string Own(string name, string text, string at, string quote) =>
        $$"""{ "name": "{{name}}", "text": "{{text}}", "why": "nothing in the handler looks at it", "weight": "serious", "weightWhy": "The user could lose what they meant to keep.", "looked": [ {{Looked(at, quote)}} ] }""";

    [Fact]
    public void The_writers_own_cases_are_line_checked_refused_as_one_of_the_six_numbered_for_good_and_answered_per_flow()
    {
        // D634: beside the six kinds, up to 3 cases of the writer's own per flow, checked by code as far as it can; the PM decides.
        WantToRead();
        Sources();
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=Dev", "-c", "user.email=x@x", "commit", "-q", "-m", "setup");
        var mapId = TestPages.Load(Root).MapId;
        TestWords.Run(repo.Repo, mapId, [1], "1");
        Assert.Contains("Your own cases (up to 3, or none): none proposed here yet.", File.ReadAllText(Path.Combine(Root, ".stangent/tests/words/input.md")), StringComparison.Ordinal);

        var scan = Own("Adding a series while the library is being scanned", "The star may say the series was added before the save is done.", "src/WantController.cs:10", "await db.CommitAsync();");
        var rating = Own("A series hidden by the age rating", "A series the user can't open because of its rating can still be put on the list.", "src/WantController.cs:9", "user.WantToRead.Add(new Want");
        var restart = Own("Adding during a server restart", "The list may lose a series added while the server restarts.", "src/WantController.cs:10", "await db.CommitAsync();");
        var spare = Own("A list shared between two devices", "Two devices may show different lists for a while.", "src/WantController.cs:10", "await db.CommitAsync();");

        // One of the six in other words, and one off the flow's way: refused, sent back once; the fourth is past the cap, never checked.
        Answer("{ \"flows\": [ { \"flow\": \"T1\", \"name\": \"Add to Want to Read\", " + Lines + PassingAnswers + ", \"free\": [ " + string.Join(", ",
            scan,
            Own("Clicking the star twice", "The series may be added and taken off again.", "web/drawer.html:3", "(click)=\"toggle()\""),
            Own("A role the app forgot", "Some accounts may keep a list they shouldn't.", "src/Roles.cs:1", "public const string Admin"),
            spare) + " ] } ] }");
        var (_, retry) = TestWords.Check(repo.Repo, null);
        Assert.Equal("retry", retry.Status);
        Assert.Contains(retry.Errors!, e => e.Contains("own case 2 (\"Clicking the star twice\"): it reads as E6, the same action twice, fast", StringComparison.Ordinal) && e.Contains("answer it under E6", StringComparison.Ordinal));
        Assert.Contains(retry.Errors!, e => e.Contains("own case 3", StringComparison.Ordinal) && e.Contains("none of its lines is on this flow's way", StringComparison.Ordinal));
        Assert.DoesNotContain(retry.Errors!, e => e.Contains("own case 4", StringComparison.Ordinal));
        Assert.False(File.Exists(TestWords.WordsPath(Root)));

        // Four good ones: the first three kept as X1–X3, the fourth dropped and counted.
        Answer("{ \"flows\": [ { \"flow\": \"T1\", \"name\": \"Add to Want to Read\", " + Lines + PassingAnswers + ", \"free\": [ " + string.Join(", ", scan, rating, restart, spare) + " ] } ] }");
        Assert.Equal("checked", TestWords.Check(repo.Repo, null).Step.Status);
        Assert.Empty(SchemaRegistry.Embedded.Validate(TestWords.Schema, File.ReadAllText(TestWords.WordsPath(Root))));
        var entry = JsonNode.Parse(File.ReadAllText(TestWords.WordsPath(Root)))!["flows"]!["click-toggle"]!;
        Assert.Equal([1, 2, 3], entry["free"]!.AsArray().Select(c => (int)c!["n"]!));
        Assert.Equal(4, (int)entry["freeNext"]!);
        Assert.Equal(1, (int)entry["dropped"]!);
        var page = File.ReadAllText(Path.Combine(Root, "specs/tests/want-to-read.md"));
        // D774, changed on purpose: the own case says it looks serious, and why.
        Assert.Contains("- **1.1 X1** Adding a series while the library is being scanned: The star may say the series was added before the save is done. · looks **serious** · The user could lose what they meant to keep. (the AI's) — your answer: not yet *(the AI's own case: lines checked by code, not gated by a code fact)*", page, StringComparison.Ordinal);
        Assert.Contains("Cases numbered X (\"1.1 X1\") are the AI's own", page, StringComparison.Ordinal);
        Assert.Contains("Edge cases: 5 to decide", page, StringComparison.Ordinal);
        Assert.DoesNotContain("two devices", page, StringComparison.Ordinal);
        var dev = File.ReadAllText(Path.Combine(Root, "specs/tests/dev/want-to-read.md"));
        Assert.Contains("- **X2** A series hidden by the age rating: A series the user can't open because of its rating can still be put on the list. Why unhandled: nothing in the handler looks at it\n  - `src/WantController.cs:9`", dev, StringComparison.Ordinal);
        Assert.Contains("; 3 cases of its own.", dev, StringComparison.Ordinal);

        // Answered on its flow only; a number the page doesn't show is refused.
        Assert.Contains("critical, not handled", (string)TestPages.Answer(Root, "1.1 X1", "critical", mapId, "should wait for the scan")["summary"]!, StringComparison.Ordinal);
        Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => TestPages.Answer(Root, "1 X1", "not-needed", mapId)).Code);
        Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => TestPages.Answer(Root, "1.1 X9", "not-needed", mapId)).Code);
        TestPages.Write(Root);
        Assert.Contains("1.1 X1** Adding a series while the library is being scanned: The star may say the series was added before the save is done. · looks **serious** · The user could lose what they meant to keep. (the AI's) — ❌ **critical, not handled**: you said “should wait for the scan”", File.ReadAllText(Path.Combine(Root, "specs/tests/want-to-read.md")), StringComparison.Ordinal);
        Assert.Contains("'flow:click-toggle X1': critical 'should wait for the scan'", File.ReadAllText(TestPages.AnswersPath(Root)), StringComparison.Ordinal);
        File.AppendAllText(TestPages.AnswersPath(Root), "  'area:Want To Read X1': not-needed\n");
        Assert.Contains(Assert.Throws<StangentException>(() => TestPages.Write(Root)).Details, d => d.Contains("answered on its flow, never for an area", StringComparison.Ordinal));
        File.WriteAllText(TestPages.AnswersPath(Root), File.ReadAllText(TestPages.AnswersPath(Root)).Replace("  'area:Want To Read X1': not-needed\n", "", StringComparison.Ordinal));

        // Worded again (its line moved, so X1's quote no longer holds): the answered X1 is carried, marked stale, listed as never
        // to propose again; X2 and X3 were unanswered, so they go and their numbers are retired: the new case is X4.
        Write("src/WantController.cs", File.ReadAllText(Path.Combine(Root, "src/WantController.cs")).Replace("    await db.CommitAsync();", "    await db.SaveAllAsync();", StringComparison.Ordinal));
        var file = JsonNode.Parse(File.ReadAllText(TestWords.WordsPath(Root)))!;
        file["flows"]!["click-toggle"]!["itemsHash"] = "older";
        File.WriteAllText(TestWords.WordsPath(Root), file.ToJsonString());
        TestWords.Run(repo.Repo, mapId, [1], "1");
        Assert.Contains("Already proposed here and answered, kept, never propose again: X1 Adding a series while the library is being scanned.", File.ReadAllText(Path.Combine(Root, ".stangent/tests/words/input.md")), StringComparison.Ordinal);
        Answer("{ \"flows\": [ { \"flow\": \"T1\", \"name\": \"Add to Want to Read\", " + Lines + PassingAnswers + ", \"free\": [ " + rating + " ] } ] }");
        Assert.Equal("checked", TestWords.Check(repo.Repo, null).Step.Status);
        entry = JsonNode.Parse(File.ReadAllText(TestWords.WordsPath(Root)))!["flows"]!["click-toggle"]!;
        Assert.Equal([1, 4], entry["free"]!.AsArray().Select(c => (int)c!["n"]!));
        Assert.True((bool)entry["free"]![0]!["stale"]!);
        Assert.Equal(5, (int)entry["freeNext"]!);
        page = File.ReadAllText(Path.Combine(Root, "specs/tests/want-to-read.md"));
        Assert.Contains("the code it cited has changed since; check it still holds", page, StringComparison.Ordinal);
        Assert.Contains("- **1.1 X4** A series hidden by the age rating", page, StringComparison.Ordinal);

        // A version 2 file is still read for the pages, and its flows are worded again so they get cases of their own.
        file = JsonNode.Parse(File.ReadAllText(TestWords.WordsPath(Root)))!;
        file["version"] = 2;
        var flow = file["flows"]!["click-toggle"]!.AsObject();
        flow.Remove("free");
        flow.Remove("freeNext");
        File.WriteAllText(TestWords.WordsPath(Root), file.ToJsonString());
        Assert.Equal(1, (int)TestWords.Run(repo.Repo, mapId, [1], null).Result["waiting"]!);
        TestPages.Write(Root);
        Assert.Contains("## 1.1 Add a series to your Want to Read list.", File.ReadAllText(Path.Combine(Root, "specs/tests/want-to-read.md")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Clicking Add twice quickly may add it twice", 6)]
    [InlineData("A double-click on Save", 6)]
    [InlineData("The same series added twice", 1)]
    [InlineData("A blank title is accepted", 2)]
    [InlineData("Someone else's list can be read", 3)]
    [InlineData("A user without the role can open it", 4)]
    [InlineData("A payment charged twice", 1)]
    [InlineData("Admin impersonation expires mid-session", null)]
    [InlineData("Too many retries to the payment provider", null)]
    [InlineData("An empty warehouse still takes orders", null)]
    [InlineData("A series that was deleted meanwhile", 5)]
    [InlineData("Cancelling an order that has already shipped", null)]
    [InlineData("Two people saving the same record at once", null)]
    [InlineData("A total split three ways loses a cent", null)]
    [InlineData("A subscription ending at midnight in another time zone", null)]
    public void A_case_of_the_writers_own_that_reads_as_one_of_the_six_kinds_is_told_apart_by_the_kinds_plain_words(string words, int? kind) =>
        Assert.Equal(kind, TestWords.SixKindOf(words));

    [Fact]
    public void A_cases_weight_is_serious_for_access_kinds_else_the_ais()
    {
        // D742: E3 (another user's data) and E4 (a role) are serious by code whatever the AI said; else the AI's. The PM's own call is the answer (D774).
        Assert.Equal(("serious", TestWords.AccessWhy, "code"), TestWords.WeightOf(3, "minor", "rare"));
        Assert.Equal(("serious", TestWords.AccessWhy, "code"), TestWords.WeightOf(4, null, null));
        Assert.Equal(("minor", "rare", "ai"), TestWords.WeightOf(6, "minor", "rare"));
        Assert.Null(TestWords.WeightOf(0, null, null));   // worded before weights: none shown
        // D741: the writer's weight is one of two, with a plain reason.
        Assert.Contains("serious or minor", TestWords.WeightProblem("E6", "high", "why", "context")!, StringComparison.Ordinal);
        Assert.Contains("`weightWhy`", TestWords.WeightProblem("E6", "minor", " ", "context")!, StringComparison.Ordinal);
        Assert.Null(TestWords.WeightProblem("E6", "minor", "Few users click that fast.", "context"));
    }

    [Fact]
    public void A_behaviours_short_name_is_a_few_words_of_its_own()
    {
        // D717: present, about five words, no code names, never its B line cut off.
        const string B = "Add a series to your Want to Read list, or take it off if it's already there.";
        Assert.Null(TestWords.NameProblem("Add or remove from Want to Read", B, ""));
        Assert.Contains("`name`", TestWords.NameProblem(null, B, "")!, StringComparison.Ordinal);
        Assert.Contains("about five words", TestWords.NameProblem("Add a series that the user picked to their own Want to Read list now", B, "")!, StringComparison.Ordinal);
        Assert.Contains("cut off", TestWords.NameProblem("Add a series to your Want", B, "")!, StringComparison.Ordinal);
        Assert.Null(TestWords.NameProblem("Save the order", "Save the order.", ""));   // the whole line, short, is fine
    }
}
