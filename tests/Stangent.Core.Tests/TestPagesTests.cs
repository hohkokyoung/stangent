using System.Text.Json.Nodes;
using Stangent.Spec.Tests;

namespace Stangent.Core.Tests;

/// <summary>Phase 5 layer 3 (D506): the app's test map from committed flow files, and answers by number; no pages since D791.</summary>
public class TestPagesTests
{
    static JsonObject Exit(string kind, string what, string at, string code) =>
        new() { ["kind"] = kind, ["what"] = what, ["at"] = at, ["code"] = code, ["conditions"] = new JsonArray() };

    static JsonObject Tested(int count, params string[] checks) => new()
    {
        ["measured"] = true, ["grain"] = "test-class", ["count"] = count,
        ["classes"] = new JsonArray([.. Enumerable.Range(1, count).Select(i => (JsonNode)$"App.Tests.C{i}Fixture")]),
        ["checks"] = new JsonArray([.. checks.Select(c => (JsonNode)c)]),
    };

    static void Flow(string root, string slug, string id, string name, string kind, JsonArray exits, JsonArray scenarios, JsonArray? steps = null)
    {
        var flow = new JsonObject
        {
            ["contract"] = "flows", ["version"] = 7, ["id"] = id, ["name"] = name, ["kind"] = kind,
            ["actor"] = new JsonObject { ["who"] = "signed-in user" }, ["steps"] = steps ?? new JsonArray(), ["exits"] = exits, ["scenarios"] = scenarios,
        };
        var dir = Path.Combine(root, "specs", "areas", slug);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, id + ".json"), flow.ToJsonString());
    }

    /// <summary>Two areas: Orders (a save with an access check checked by a test, a not-found run only, a shared check) and
    /// Admin (a role refusal no test runs); ten more flows put the shared check over D506 (4)'s line.</summary>
    internal static string Repo(string? at = null)
    {
        var root = at ?? Directory.CreateTempSubdirectory("stangent-testpages-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "specs", "flows"));
        File.WriteAllText(Path.Combine(root, "specs", "areas.yaml"), "areas:\n- name: 'Orders'\n- name: 'Admin'\n");
        var flows = new JsonArray();
        void Add(string slug, string id) => flows.Add(new JsonObject { ["id"] = id, ["file"] = $"specs/areas/{slug}/{id}.json", ["kind"] = "click" });

        Flow(root, "orders", "click-save-order", "Save order", "click",
            new JsonArray(Exit("Forbid", "answers Forbid", "src/Orders.cs:10", "return Forbid();"),
                Exit("NotFound", "answers NotFound", "src/Orders.cs:12", "return NotFound();"),
                Exit("throw", "throws BadRequestException", "src/Rest.cs:5", "throw new BadRequestException();")),
            new JsonArray(new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(2) },
                new JsonObject { ["name"] = "x", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(1, "App.Tests.C1Fixture") },
                new JsonObject { ["name"] = "y", ["exit"] = 2, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(1) },
                new JsonObject { ["name"] = "z", ["exit"] = 3, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }),
            new JsonArray(new JsonObject { ["kind"] = "database", ["what"] = "saves Order" }));
        Add("orders", "click-save-order");
        Flow(root, "admin", "click-delete-user", "Delete user", "click",
            new JsonArray(Exit("StatusCode", "answers 400 for DisallowRole(roles = [\"Read Only\"])", "src/Admin.cs:3", "[DisallowRole]")),
            new JsonArray(new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = new JsonObject { ["measured"] = false, ["why"] = "no coverage run yet" } },
                new JsonObject { ["name"] = "a", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }));
        Add("admin", "click-delete-user");
        for (var i = 0; i < 9; i++)
        {
            Flow(root, "admin", $"click-other-{i}", $"Other {i}", "click",
                new JsonArray(Exit("throw", "throws BadRequestException", "src/Rest.cs:5", "throw new BadRequestException();")),
                new JsonArray(new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) },
                    new JsonObject { ["name"] = "z", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }));
            Add("admin", $"click-other-{i}");
        }
        File.WriteAllText(Path.Combine(root, "specs", "flows", "index.json"), new JsonObject { ["flows"] = flows }.ToJsonString());
        return root;
    }

    [Fact]
    public void Paths_are_marked_by_the_switch_off_check_and_kinded_by_code()
    {
        var root = Repo();
        try
        {
            var map = TestPages.Load(root);
            Assert.Equal(["Orders", "Admin"], map.Areas.Select(a => a.Name));
            var save = map.Areas[0].Flows.Single();
            Assert.Equal(["runs", "checks", "runs", "none"], save.Paths.Select(p => p.Mark));
            Assert.Equal(["💼", "🔒", "💼", "💼"], save.Paths.Select(p => p.Kind));
            Assert.True(map.IsShared(save.Paths[3]));
            var delete = map.Areas[1].Flows.First(f => f.Id == "click-delete-user");
            Assert.Equal("unmeasured", delete.Paths[0].Mark);
            Assert.Equal("🔒", delete.Paths[1].Kind);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void The_map_gives_the_numbers_an_answer_takes_and_writes_no_page()
    {
        // D791: the written pages are gone; what `/stangent:tests` read from them, the command says.
        var root = Repo();
        try
        {
            var result = TestPages.Map(root);
            Assert.Equal((2, TestPages.Load(root).MapId), ((int)result["areas"]!, (string)result["map"]!));
            Assert.Equal([(1, "Orders", 1), (2, "Admin", 10)], result["parts"]!.AsArray().Select(p => ((int)p!["number"]!, (string)p["name"]!, (int)p["behaviours"]!)));
            Assert.Null(result["of"]);
            Assert.False(Directory.Exists(Path.Combine(root, "specs", "tests")));

            var admin = TestPages.Map(root, "2")["of"]!;
            Assert.Equal("Admin", (string?)admin["name"]);
            Assert.Equal(10, admin["behaviours"]!.AsArray().Count);
            var delete = admin["behaviours"]!.AsArray()[0]!;
            Assert.Equal(("2.1", "Delete user", "none", null), ((string)delete["number"]!, (string)delete["name"]!, (string)delete["tests"]!, (string?)delete["call"]));
            TestPages.Answer(root, (string)delete["number"]!, "critical", (string)result["map"]!);
            delete = TestPages.Map(root, "2")["of"]!["behaviours"]![0]!;
            Assert.Equal(("critical", true), ((string)delete["call"]!, (bool)delete["ownCall"]!));
            Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => TestPages.Map(root, "9")).Code);
            Assert.Contains("There's no feature Nothing", Assert.Throws<StangentException>(() => TestPages.Map(root, "Nothing")).Message, StringComparison.Ordinal);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Pages_written_before_are_taken_away_each_named_and_one_written_by_hand_stays()
    {
        var root = Repo();
        try
        {
            var dir = Path.Combine(root, "specs", "tests");
            Directory.CreateDirectory(Path.Combine(dir, "dev"));
            const string written = "<!-- Generated by `stangent tests map` (D506): never read back. The PM answers by number (`/stangent:tests`). -->\n\n# x\n";
            File.WriteAllText(Path.Combine(dir, "index.md"), written);
            File.WriteAllText(Path.Combine(dir, "dev", "orders.md"), written);
            File.WriteAllText(Path.Combine(dir, "README.md"), "How we test.\n");
            var result = TestPages.Map(root);
            Assert.Equal(["specs/tests/index.md", "specs/tests/dev/orders.md"], result["removedPages"]!.AsArray().Select(p => (string)p!));
            Assert.Contains("Took away 2 written test pages", (string)result["summary"]!, StringComparison.Ordinal);
            Assert.Equal(["README.md"], Directory.GetFileSystemEntries(dir).Select(Path.GetFileName));
            Assert.Empty(TestPages.Map(root)["removedPages"]!.AsArray());
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void Answers_by_number_are_checked_and_an_old_map_is_refused()
    {
        var root = Repo();
        try
        {
            var mapId = TestPages.Load(root).MapId;
            Assert.Equal("area 1, Orders: critical.", (string)TestPages.Answer(root, "1", "critical", mapId)["summary"]!);
            TestPages.Answer(root, "2.1", "not needed", mapId);
            var map = TestPages.Load(root);
            Assert.Equal("critical", map.CallOf(map.Areas[0]));
            Assert.Equal("not-needed", map.CallOf(map.Areas[1], map.Areas[1].Flows.First(f => f.Id == "click-delete-user")));
            Assert.Equal("", map.CallOf(map.Areas[1]));
            Assert.Equal("stale_map", Assert.Throws<StangentException>(() => TestPages.Answer(root, "1", "important", "00000000")).Code);
            Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => TestPages.Answer(root, "1", "urgent", mapId)).Code);
            Assert.Equal("bad_answer", Assert.Throws<StangentException>(() => TestPages.Answer(root, "9", "critical", mapId)).Code);
            TestPages.Answer(root, "1", "clear", mapId);
            Assert.Empty(TestPages.Load(root).AreaCalls);

            File.AppendAllText(TestPages.AnswersPath(root), "  click-gone: important\n");
            var refused = Assert.Throws<StangentException>(() => TestPages.Map(root));
            Assert.Equal("answers_stale", refused.Code);
            Assert.Contains(refused.Details, d => d.Contains("no flow 'click-gone'", StringComparison.Ordinal));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void A_shared_check_counts_once_and_a_group_shows_its_weakest_way()
    {
        var root = Repo();
        try
        {
            var map = TestPages.Load(root);
            var all = map.Areas.SelectMany(a => a.Flows).SelectMany(f => f.Paths).ToList();
            // 11 main paths, 3 own exits, and src/Rest.cs:5 reached by 10 flows; counted once, that check is 1 path.
            Assert.Equal(11 + 3 + 10, all.Count);
            Assert.Equal(11 + 3 + 1, TestPages.Counted(map, all).Count);
            Assert.Equal(1, (int)TestPages.Map(root)["checks"]!);

            // Two NotFound ways in one flow, one checked: the line is not tested, never tested.
            Flow(root, "orders", "click-save-order", "Save order", "click",
                new JsonArray(Exit("NotFound", "answers NotFound", "src/Orders.cs:12", "return NotFound();"),
                    Exit("NotFound", "answers NotFound", "src/Orders.cs:14", "return NotFound();")),
                new JsonArray(new JsonObject { ["name"] = "main path", ["conditions"] = new JsonArray(), ["testedBy"] = Tested(1) },
                    new JsonObject { ["name"] = "a", ["exit"] = 1, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(1, "App.Tests.C1Fixture") },
                    new JsonObject { ["name"] = "b", ["exit"] = 2, ["conditions"] = new JsonArray(), ["testedBy"] = Tested(0) }));
            var rule = TestPages.Overview(root)["areas"]![0]!["behaviours"]![0]!["parts"]!["does"]!.AsArray().Single(r => ((string)r!["text"]!).Contains("2 places", StringComparison.Ordinal))!;
            Assert.Equal(("Answers that it doesn't exist (in 2 places).", "none"), ((string)rule["text"]!, (string)rule["mark"]!));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void An_answer_needs_the_map_id()
    {
        var root = Repo();
        try
        {
            Assert.Equal("map_needed", Assert.Throws<StangentException>(() => TestPages.Answer(root, "1", "critical", null)).Code);
        }
        finally { Directory.Delete(root, true); }
    }
}
