using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Dashboard;
using Stangent.Spec.Tests;

namespace Stangent.Core.Tests;

/// <summary>D708: the dashboard's Tests page. One coverage word per area and behaviour, decided by code; the PM's answers
/// through <c>tests answer</c>'s code with the map id; Save, one commit of <c>specs/tests/answers.yaml</c> under the
/// PM's git name, never pushed; writes refused from anywhere but the dashboard's own pages.</summary>
public sealed class DashboardTestsPageTests : IDisposable
{
    // TestPagesTests' map: Orders (a save, one exit checked by a test, the rest run or not) and Admin (nothing tested).
    readonly string root = TestPagesTests.Repo();

    public DashboardTestsPageTests()
    {
        Git("init", "-q");
        Git("config", "user.name", "Pat PM");
        Git("config", "user.email", "pat@example.com");
        Git("add", "-A");
        Git("commit", "-q", "-m", "flows");
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    string Git(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output;
    }

    static TestPages.PathRow P(string mark) => new("🖥", "x", mark, null, [], [], false, null, null, null, true);
    static string Word(params string[] marks) => TestPages.Coverage([.. marks.Select(P)]);

    [Fact]
    public void Coverage_is_one_word_from_the_share_of_measured_paths_a_test_checks()
    {
        Assert.Equal("not-measured", Word());
        Assert.Equal("not-measured", Word("unmeasured", "unmeasured"));
        Assert.Equal("none", Word("none", "none", "unmeasured"));
        Assert.Equal("very-low", Word("runs", "none", "none"));
        Assert.Equal("low", Word("checks", "runs", "none", "none"));
        Assert.Equal("medium", Word("checks", "runs"));
        Assert.Equal("medium", Word([.. Enumerable.Repeat("checks", 8), "none", "none"]));
        Assert.Equal("high", Word([.. Enumerable.Repeat("checks", 9), "none"]));
        Assert.Equal("high", Word("checks", "unmeasured", "unmeasured"));   // not measured is left out, not counted against
        Assert.Equal("low", Word("read", "none", "none"));   // read as checked (D534) counts: a break would likely be noticed
    }

    [Fact]
    public void An_opened_row_says_the_counts_in_one_sentence()
    {
        // D740 (1): changed on purpose, the owner's plainer words.
        Assert.Equal("This code can go 5 ways. Tests prove 1 of them works, pass through 2 without checking the result, and never try 1. The other one couldn't be measured.",
            TestPages.CoverageSaid([P("checks"), P("runs"), P("runs"), P("none"), P("unmeasured")]));
        Assert.Equal("This code can go 3 ways. Tests never try any of the 3.", TestPages.CoverageSaid([P("none"), P("none"), P("none")]));
        Assert.Equal("This code can go 2 ways. Tests prove 1 of them works. For 1 more, an AI read the test as checking it, but that isn't proven.",
            TestPages.CoverageSaid([P("checks"), P("read")]));
        Assert.Equal("This code can go 2 ways. None of them has been measured by a coverage run yet.", TestPages.CoverageSaid([P("unmeasured"), P("unmeasured")]));
        // The fresh check of D749: "all" only when that kind is every way there is, never "all 1" or "all 2" of 7.
        Assert.Equal("This code can go 2 ways. Tests prove 1 of them works. The other one couldn't be measured.", TestPages.CoverageSaid([P("checks"), P("unmeasured")]));
        Assert.Equal("This code can go 7 ways. Tests prove 2 of them work. The other 5 couldn't be measured.",
            TestPages.CoverageSaid([P("checks"), P("checks"), .. Enumerable.Repeat(P("unmeasured"), 5)]));
        Assert.Equal("This code can go 3 ways. Tests prove all 3 work.", TestPages.CoverageSaid([P("checks"), P("checks"), P("checks")]));
        Assert.Equal("This code can go 1 way. Tests never try it.", TestPages.CoverageSaid([P("none")]));
        Assert.Equal("No ways through this code were found yet.", TestPages.CoverageSaid([]));
    }

    [Fact]
    public void The_page_shows_each_area_and_behaviour_numbered_as_tests_answer_takes_them()
    {
        var page = new DashboardWrites(root).Tests();
        Assert.Equal(TestPages.Load(root).MapId, (string?)page["mapId"]);
        var areas = page["areas"]!.AsArray();
        Assert.Equal(["Orders", "Admin"], areas.Select(a => (string)a!["name"]!));
        Assert.Equal(["low", "none"], areas.Select(a => (string)a!["coverage"]!));
        var orders = areas[0]!;
        Assert.Equal("1", (string?)orders["number"]);
        // Its four paths: the main path run, an exit checked, one run, and the shared exit no test runs (counted once).
        Assert.Equal("This code can go 4 ways. Tests prove 1 of them works, pass through 2 without checking the result, and never try 1.", (string?)orders["said"]);
        var save = orders["behaviours"]!.AsArray().Single()!;
        Assert.Equal(("1.1", "Save order", true), ((string)save["number"]!, (string)save["name"]!, (bool)save["codeName"]!));
        Assert.Equal(("", true), ((string)orders["priority"]!, (bool)orders["saved"]!));
        Assert.Equal("Pat PM", (string?)page["user"]);
        Assert.Equal(Git("rev-parse", "--abbrev-ref", "HEAD").Trim(), (string?)page["branch"]);
        Assert.Equal(0, (int)page["unsaved"]!);
    }

    [Fact]
    public void Code_suggests_each_areas_priority_from_its_risks_and_says_why_but_answers_nothing()
    {
        var page = new DashboardWrites(root).Tests();
        var orders = page["areas"]![0]!;
        // Save order saves an Order and refuses someone with Forbid: data and access in one behaviour.
        Assert.Equal(("critical", "A behaviour saves data and checks who's allowed."),
            ((string)orders["suggested"]!["call"]!, (string)orders["suggested"]!["why"]!));
        var save = orders["behaviours"]![0]!;
        Assert.Equal(["access", "data"], save["risks"]!.AsArray().Select(r => (string)r!));
        Assert.Equal("Worth testing: it saves data and checks who's allowed.", (string?)save["risksSaid"]);
        // Admin: a role rule on Delete user, nothing saved: important; the other nine only show things.
        var admin = page["areas"]![1]!;
        Assert.Equal(("important", "1 behaviour checks who's allowed.", "Checks who's allowed."),
            ((string)admin["suggested"]!["call"]!, (string)admin["suggested"]!["why"]!, (string)admin["suggested"]!["brief"]!));
        Assert.Null((string?)admin["behaviours"]![1]!["risksSaid"]);
        // A suggestion is never an answer: nothing is written, nothing is unsaved, the priority stays unset.
        Assert.Equal(("", 0), ((string)orders["priority"]!, (int)page["unsaved"]!));
        Assert.False(File.Exists(TestPages.AnswersPath(root)));

        // Tests that already check most of an area lower it one step.
        var map = TestPages.Load(root);
        // D743, D752: `tests words` takes the areas code suggests while none is named; naming one words that one alone.
        Assert.Equal(["Orders", "Admin"], TestWords.Chosen(map, [], suggested: true).Select(a => a.Name));
        Assert.Equal(["Admin"], TestWords.Chosen(map, [2], suggested: true).Select(a => a.Name));
        Assert.Equal("important", (string?)TestPages.Suggest(map, map.Areas[0], TestPages.CoverageHigh)!["call"]);
        Assert.Equal("Worth testing: it saves data, checks who's allowed and talks to services outside the app.",
            TestPages.RisksSaid([TestPages.RiskData, TestPages.RiskAccess, TestPages.RiskOutside]));
    }

    static TestPages.PathRow Exit(string kind, string what, bool rule = false) =>
        new(kind, what, "none", null, [], [], false, "a.cs:1", what, null, false, Rule: rule);

    [Fact]
    public void Code_tags_each_rule_access_input_check_or_business_rule()
    {
        // D715: a 🔒 path or role rule is Access; an exit refusing input is an Input check; the rest are Business rules.
        Assert.Equal(TestPages.TagAccess, TestPages.TagOf([Exit("💼", "throws ValidationException"), Exit("🔒", "answers Forbid")]));
        Assert.Equal(TestPages.TagAccess, TestPages.TagOf([Exit("🔒", "only users Admin may run X", rule: true)]));
        Assert.Equal(TestPages.TagInput, TestPages.TagOf([Exit("💼", "throws ValidationException")]));
        Assert.Equal(TestPages.TagInput, TestPages.TagOf([Exit("🖥", "answers 400")]));
        Assert.Equal(TestPages.TagBusiness, TestPages.TagOf([Exit("💼", "answers NotFound")]));
        TestCases.Item Guard(string kind) => new("G1", "guard", $"{kind}: x != null", "a.cs:1", []);
        Assert.Equal(TestPages.TagInput, TestPages.TagOf(Guard("an input rule")));
        Assert.Equal(TestPages.TagAccess, TestPages.TagOf(Guard("who may start it")));
        Assert.Equal(TestPages.TagBusiness, TestPages.TagOf(Guard("a check before saving")));
    }

    [Fact]
    public void A_behaviour_no_AI_has_worded_still_shows_its_rules()
    {
        // D791: the code's rules, said from a fixed table, each with its mark; nothing claimed about edge cases.
        var areas = new DashboardWrites(root).Tests()["areas"]!.AsArray();
        var save = areas[0]!["behaviours"]!.AsArray().Single()!;
        var parts = save["parts"]!;
        Assert.False((bool)parts["worded"]!);
        static (string, string)[] Said(JsonNode list) => [.. list.AsArray().Select(r => ((string)r!["text"]!, (string)r["mark"]!))];
        Assert.Equal([("The usual way, start to finish", "runs"), ("Answers that it doesn't exist.", "runs")], Said(parts["does"]!));
        Assert.Equal([("Refuses someone not allowed.", "checks")], Said(parts["access"]!));
        // The error ten flows share is counted, not listed (rule 10).
        Assert.Equal(1, (int)parts["moreShared"]!);
        var delete = areas[1]!["behaviours"]!.AsArray().Single(b => (string?)b!["id"] == "click-delete-user")!;
        Assert.Equal([("Refuses the request: the `DisallowRole` check (Read Only).", "none")], Said(delete["parts"]!["access"]!));
    }

    [Fact]
    public void The_codes_words_for_a_rule_are_said_as_a_sentence_and_what_isnt_known_stays_as_it_is()
    {
        Assert.Equal(("Refuses someone not signed in, or not allowed (in 2 places).", false), TestPages.Plain("answers Unauthorized (2 ways)"));
        Assert.Equal(("Answers that it doesn't exist: the `SeriesAccess` check.", false), TestPages.Plain("answers NotFound for SeriesAccess(failOnMissing = true, seriesIdKey = \"seriesId\")"));
        Assert.Equal(("Stops with an error (in 3 places): `KavitaException`.", false), TestPages.Plain("throws KavitaException (3 ways)"));
        Assert.Equal(("Stops with an error.", false), TestPages.Plain("throws an exception"));
        Assert.Equal(("Sends the user to `/login`.", false), TestPages.Plain("sends the user elsewhere (['/login'])"));
        Assert.Equal(("Sends the user to another page: `'lists/' + id`.", false), TestPages.Plain("sends the user elsewhere ('lists/' + id)"));
        Assert.Equal(("Only users with `RequireAdminRole` may do this.", false), TestPages.Plain("only users meeting policy RequireAdminRole"));
        Assert.Equal(("Only users with `Admin` may run `Users.Delete`.", false), TestPages.Plain("only users in role Admin may run Users.Delete"));
        Assert.Equal(("A check before saving: `if (x != null)`", false), TestPages.Plain("a check before saving: if (x != null)"));
        Assert.Equal(("answers Teapot", true), TestPages.Plain("answers Teapot"));
    }

    static TestPages.FlowRow Flow(string kind, string name, string? point, string? home) =>
        new("f-" + name, name, kind, "user", "f.json", "🖥", [], [], Point: point, Home: home);

    [Fact]
    public void A_behaviour_is_named_from_the_apps_own_words_and_placed_on_its_screen()
    {
        const string Home = "UI/Web/src/app/sidenav/_components/customize-sidenav-streams";
        var filter = Flow("click", "Add", "ts|x.ts#CustomizeSidenavStreamsComponent.addFilterToStream", Home);
        var source = Flow("click", "Add", "ts|x.ts#CustomizeSidenavStreamsComponent.addExternalSourceToStream", Home);
        // Two buttons say "Add" on one screen: each gives way to the function it calls, in words.
        Assert.Equal("Add filter to stream", TestPages.BehaviourName(filter, ["Add", "Add"]));
        Assert.Equal("Add external source to stream", TestPages.BehaviourName(source, ["Add", "Add"]));
        // A real label unique on its screen is kept as the app shows it.
        Assert.Equal("Remove OIDC link", TestPages.BehaviourName(Flow("click", "Remove OIDC link", "ts|x.ts#C.clearOidcLink", Home), ["Remove OIDC link"]));
        // Not a label: the function's own name, a template, a placeholder, lower case.
        Assert.Equal("Update filter", TestPages.BehaviourName(Flow("click", "updateFilter", "ts|x.ts#C.updateFilter", Home), ["updateFilter"]));
        Assert.Equal("Save", TestPages.BehaviourName(Flow("click", "{{seriesName}} Details", "ts|x.ts#C.save", Home), []));
        Assert.Equal("Search", TestPages.BehaviourName(Flow("click", "Searching…", "ts|x.ts#C.search", Home), []));
        Assert.Equal("Load image", TestPages.BehaviourName(Flow("click", "image", "ts|x.ts#C.loadImage", Home), []));
        // A page opening, a placeholder title, a background job.
        Assert.Equal("Opens Reading Lists (/lists)", TestPages.BehaviourName(Flow("screen-opens", "Reading Lists (/lists)", null, "UI/Web/src/app"), []));
        Assert.Equal("Opens /lists/:readingListId", TestPages.BehaviourName(Flow("screen-opens", "Loading... (/lists/:readingListId)", null, "UI/Web/src/app"), []));
        Assert.Equal("Backup database", TestPages.BehaviourName(Flow("job", "backup", "cs|Kavita.Services|M:Kavita.Services.TaskScheduler.BackupDatabaseAsync(System.Int32)", "Kavita.Services"), []));

        // Fresh check of D710: two jobs calling a method named Sync keep their own job names.
        var stack = Flow("job", "kavita+-stack-sync", "cs|K|M:K.ISmartCollectionSyncService.Sync(System.Threading.CancellationToken)", "Kavita.Services");
        var want = Flow("job", "kavita+-want-to-read-sync", "cs|K|M:K.IWantToReadSyncService.Sync(System.Threading.CancellationToken)", "Kavita.Services");
        IReadOnlyCollection<string> jobs = [TestPages.ScreenLabel(stack), TestPages.ScreenLabel(want)];
        Assert.Equal(("Kavita+ stack sync", "Kavita+ want to read sync"), (TestPages.BehaviourName(stack, jobs), TestPages.BehaviourName(want, jobs)));

        Assert.Equal("Customize sidenav streams", TestPages.Screen(filter));
        Assert.Equal("Import cbl dialog", TestPages.Screen(Flow("click", "x", null, "UI/Web/src/app/user-settings/_modals/import-cbl-modal")));
        Assert.Equal("Home", TestPages.Screen(Flow("click", "x", null, "UI/Web/src/app/home/_components")));
        Assert.Equal(TestPages.OpeningScreen, TestPages.Screen(Flow("screen-opens", "x", null, "UI/Web/src/app/_routes")));
        Assert.Equal(TestPages.JobsScreen, TestPages.Screen(Flow("job", "x", null, "Kavita.Services")));
        Assert.Equal(TestPages.OtherScreen, TestPages.Screen(Flow("click", "x", null, null)));
        Assert.Equal("Check expired or expiring auth keys", TestPages.Words("CheckExpiredOrExpiringAuthKeys"));
        Assert.Equal("Sync CBL file", TestPages.Words("SyncCBLFile"));
    }

    [Fact]
    public void An_important_area_whose_risks_sit_in_different_behaviours_doesnt_read_as_critical()
    {
        // Fresh check of D709: data in one behaviour and access in another is Important, and its short reason says so.
        var root2 = TestPagesTests.Repo();
        try
        {
            var path = Path.Combine(root2, "specs/areas/admin/click-other-0.json");
            var flow = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            flow["steps"] = new JsonArray(new JsonObject { ["kind"] = "database", ["what"] = "reads or saves the Identity user store through UserManager.Foo" });
            File.WriteAllText(path, flow.ToJsonString());
            var admin = TestPages.Overview(root2)["areas"]![1]!;
            // "reads or saves" counts as a save (D291), so Other 0 changes saved data; Delete user decides who may do it.
            Assert.Equal(("important", "Some behaviours save data or check who's allowed."),   // D740 (2), on purpose
                ((string)admin["suggested"]!["call"]!, (string)admin["suggested"]!["brief"]!));
        }
        finally
        {
            Directory.Delete(root2, recursive: true);
        }
    }

    [Fact]
    public void An_answer_is_written_as_tests_answer_writes_it_and_save_commits_only_the_test_answers()
    {
        var writes = new DashboardWrites(root);
        var mapId = (string)writes.Tests()["mapId"]!;
        // Something else staged in the repo stays out of the commit.
        File.WriteAllText(Path.Combine(root, "notes.txt"), "mine\n");
        Git("add", "notes.txt");

        Assert.Equal("area 1, Orders: critical.", (string?)writes.TestAnswer("1", "critical", null, mapId)["summary"]);
        writes.TestAnswer("2.1", "important", null, mapId);
        var page = writes.Tests();
        Assert.Equal(2, (int)page["unsaved"]!);
        var orders = page["areas"]![0]!;
        Assert.Equal(("critical", false), ((string)orders["priority"]!, (bool)orders["saved"]!));
        Assert.Null(orders["by"]);

        var saved = writes.SaveTests();
        Assert.True((bool)saved["saved"]!);
        Assert.Equal(2, (int)saved["answers"]!);
        Assert.Equal("Pat PM", Git("log", "-1", "--format=%an").Trim());
        var files = Git("show", "--name-only", "--format=", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(["specs/tests/answers.yaml"], files);   // D791: no pages with it
        Assert.Contains("A  notes.txt", Git("status", "--porcelain"), StringComparison.Ordinal);   // still staged, not committed
        Assert.Contains("Test priorities, saved from the Stangent dashboard", Git("log", "-1", "--format=%B"), StringComparison.Ordinal);

        page = writes.Tests();
        orders = page["areas"]![0]!;
        Assert.Equal(0, (int)page["unsaved"]!);
        Assert.Equal(("critical", true, "Pat PM"), ((string)orders["priority"]!, (bool)orders["saved"]!, (string?)orders["by"]));
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", (string?)orders["on"]);
        Assert.Equal("important", (string?)page["areas"]![1]!["behaviours"]![0]!["priority"]);
        Assert.False((bool)writes.SaveTests()["saved"]!);   // nothing left to save

        // Taking a saved priority back is an answer too, not saved until Save.
        writes.TestAnswer("1", "clear", null, mapId);
        page = writes.Tests();
        Assert.Equal(1, (int)page["unsaved"]!);
        Assert.Equal(("", false), ((string)page["areas"]![0]!["priority"]!, (bool)page["areas"]![0]!["saved"]!));
    }

    [Fact]
    public void Save_takes_away_the_pages_written_before_never_one_written_by_hand_beside_them()
    {
        Directory.CreateDirectory(Path.Combine(root, "specs/tests"));
        File.WriteAllText(Path.Combine(root, "specs/tests/README.md"), "How we test.\n");
        File.WriteAllText(Path.Combine(root, "specs/tests/index.md"), "<!-- Generated by `stangent tests map` (D506): never read back. The PM answers by number (`/stangent:tests`). -->\n");
        Git("add", "specs/tests");
        Git("commit", "-q", "-m", "readme");
        File.AppendAllText(Path.Combine(root, "specs/tests/README.md"), "More.\n");
        var writes = new DashboardWrites(root);
        writes.TestAnswer("1", "critical", null, TestPages.Load(root).MapId);
        Assert.True((bool)writes.SaveTests()["saved"]!);
        Assert.Equal("A\tspecs/tests/answers.yaml\nD\tspecs/tests/index.md", Git("show", "--name-status", "--format=", "HEAD").Trim());
        Assert.Contains(" M specs/tests/README.md", Git("status", "--porcelain"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_in_a_subfolder_of_its_git_repo_saves_and_then_has_nothing_left_to_save()
    {
        // Fresh check (2026-12-13): `HEAD:path` is read from the repo's top, so every answer stayed "not saved" and the
        // second save failed in git.
        var top = Directory.CreateTempSubdirectory("stangent-top-").FullName;
        try
        {
            var app = TestPagesTests.Repo(Path.Combine(top, "app"));
            void G(params string[] args)
            {
                var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = top, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var a in args) psi.ArgumentList.Add(a);
                using var p = System.Diagnostics.Process.Start(psi)!;
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit();
                Assert.Equal(0, p.ExitCode);
            }
            G("init", "-q");
            G("config", "user.name", "Pat PM");
            G("config", "user.email", "pat@example.com");
            G("add", "-A");
            G("commit", "-q", "-m", "app");
            var writes = new DashboardWrites(app);
            writes.TestAnswer("1", "critical", null, TestPages.Load(app).MapId);
            Assert.Equal(1, (int)writes.Tests()["unsaved"]!);
            Assert.True((bool)writes.SaveTests()["saved"]!);
            var page = writes.Tests();
            Assert.Equal(0, (int)page["unsaved"]!);
            Assert.Equal(("critical", true), ((string)page["areas"]![0]!["priority"]!, (bool)page["areas"]![0]!["saved"]!));
            Assert.False((bool)writes.SaveTests()["saved"]!);
        }
        finally
        {
            Directory.Delete(top, recursive: true);
        }
    }

    [Fact]
    public void An_answer_against_an_older_map_or_with_no_map_is_refused_and_nothing_is_written()
    {
        var writes = new DashboardWrites(root);
        Assert.Equal("stale_map", Assert.Throws<StangentException>(() => writes.TestAnswer("1", "critical", null, "00000000")).Code);
        Assert.Equal("map_needed", Assert.Throws<StangentException>(() => writes.TestAnswer("1", "critical", null, null)).Code);
        Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => writes.TestAnswer("9", "critical", null, TestPages.Load(root).MapId)).Code);
        Assert.False(File.Exists(TestPages.AnswersPath(root)));
    }

    [Fact]
    public void Save_needs_a_git_name()
    {
        var writes = new DashboardWrites(root);
        writes.TestAnswer("1", "critical", null, TestPages.Load(root).MapId);
        Git("config", "user.name", "");
        Assert.Equal("no_git_name", Assert.Throws<StangentException>(writes.SaveTests).Code);
        Assert.Contains("specs/tests/", Git("status", "--porcelain"), StringComparison.Ordinal);   // nothing committed
    }

    static async Task<(HttpStatusCode Status, string Body)> Post(DashboardServer server, string path, string body, bool header = true, string? origin = null)
    {
        using var http = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(server.Url, path)) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (header) request.Headers.Add(DashboardServer.WriteHeader, "dashboard");
        if (origin is not null) request.Headers.Add("Origin", origin);
        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_api_reads_the_map_and_takes_answers_only_from_the_dashboards_own_pages()
    {
        var pages = Directory.CreateTempSubdirectory("stangent-pages-").FullName;
        try
        {
            await using var server = await DashboardServer.StartAsync(root, 0, pages, Path.Combine(RepoRoot.Find(), "design", "tokens.css"), TestContext.Current.CancellationToken);
            using var http = new HttpClient();
            var page = JsonNode.Parse(await http.GetStringAsync(new Uri(server.Url, "/api/tests"), TestContext.Current.CancellationToken))!;
            var mapId = (string)page["mapId"]!;
            var body = new JsonObject { ["number"] = "1", ["call"] = "critical", ["mapId"] = mapId }.ToJsonString();

            Assert.Equal(HttpStatusCode.Forbidden, (await Post(server, "/api/tests/answer", body, header: false)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(server, "/api/tests/answer", body, origin: "http://evil.example")).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(server, "/api/tests/save", "{}", header: false)).Status);
            Assert.False(File.Exists(TestPages.AnswersPath(root)));

            var stale = await Post(server, "/api/tests/answer", body.Replace(mapId, "00000000", StringComparison.Ordinal));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, stale.Status);
            Assert.Contains("stale_map", stale.Body, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.BadRequest, (await Post(server, "/api/tests/answer", """{"number":1,"call":"critical"}""")).Status);
            // A number too big for the map's own: said, never a crash.
            Assert.Equal(HttpStatusCode.BadRequest, (await Post(server, "/api/tests/answer", body.Replace("\"1\"", "\"99999999999\"", StringComparison.Ordinal))).Status);

            Assert.Equal(HttpStatusCode.OK, (await Post(server, "/api/tests/answer", body, origin: $"http://127.0.0.1:{server.Url.Port}")).Status);
            var saved = await Post(server, "/api/tests/save", "{}");
            Assert.Equal(HttpStatusCode.OK, saved.Status);
            Assert.Contains("Nothing was pushed", saved.Body, StringComparison.Ordinal);
            Assert.Equal("Pat PM", Git("log", "-1", "--format=%an").Trim());
        }
        finally
        {
            Directory.Delete(pages, true);
        }
    }

    [Fact]
    public async Task With_no_test_map_the_page_is_told_how_to_make_one()
    {
        var empty = Directory.CreateTempSubdirectory("stangent-notests-").FullName;
        var pages = Directory.CreateTempSubdirectory("stangent-pages-").FullName;
        try
        {
            await using var server = await DashboardServer.StartAsync(empty, 0, pages, Path.Combine(RepoRoot.Find(), "design", "tokens.css"), TestContext.Current.CancellationToken);
            using var http = new HttpClient();
            using var response = await http.GetAsync(new Uri(server.Url, "/api/tests"), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Contains("flows build", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(empty, true);
            Directory.Delete(pages, true);
        }
    }
}
