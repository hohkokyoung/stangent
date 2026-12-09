using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets;
using Stangent.Tickets.Secrets;
using Stangent.Tickets.YouTrack;

namespace Stangent.Core.Tests;

/// <summary>
/// D642: YouTrack beside Jira, through its REST API. No network: YT-3 is a made-up ticket in the shape YouTrack's REST
/// docs give, replayed from <c>tests/fixtures/tickets/YT-3</c>, and a fake HTTP handler stands in for the site.
/// </summary>
public class YouTrackAdapterTests
{
    static string Fixtures => Path.Combine(RepoRoot.Find(), "tests", "fixtures", "tickets");
    static string FixtureText(string name) => File.ReadAllText(Path.Combine(Fixtures, "YT-3", "raw", name + ".json"));
    static RawResult Fixture(string name) => RawResult.From(name, JsonNode.Parse(FixtureText(name))!);
    static CancellationToken Ct => TestContext.Current.CancellationToken;
    static readonly StangentConfig.YouTrackConfig Names = new();

    [Fact]
    public async Task Replay_reads_the_saved_YouTrack_ticket_field_by_field()
    {
        await using var tracker = new ReplayTracker(Fixtures);
        var t = await tracker.GetAsync("YT-3", Ct);
        Assert.Equal("youtrack", tracker.Source);
        Assert.Equal("YT-3", t.Key);
        Assert.Equal("2-142", t.Id);
        Assert.Equal("Bug", t.Type);
        Assert.Equal("Open", t.Status);
        Assert.Equal("Major", t.Priority);
        Assert.Equal("Saving a series with a long title fails", t.Summary);
        Assert.StartsWith("## Steps\n1. Open a series", t.Description);
        Assert.Equal("markdown", t.DescriptionFormat);
        Assert.Equal("Pat Reporter", t.Reporter);
        Assert.Equal("2025-12-09T08:00:00.000Z", t.Created);
        Assert.Equal(["stangent-test"], t.Labels);
        Assert.Equal(["4.0", "4.1"], t.Versions);
        // Every other custom field by its name, as text; empty ones left out; the four named ones not repeated.
        Assert.Equal(new Dictionary<string, string>
        {
            ["Assignee"] = "Sam Developer", ["Environment"] = "Linux, SQLite", ["Estimation"] = "2h", ["Build"] = "1042",
        }, t.Fields);
        Assert.Equal([new TicketLink("Depend", "outward", "YT-1", "Series titles are stored in a short column", "Fixed"),
            new TicketLink("Duplicate", "inward", "YT-5", "Long names crash the save", null)], t.Links);
        Assert.Equal(new TicketAttachment("7-2", "error.log", "text/plain", 51), Assert.Single(t.Attachments)); // the removed one left out
        // The deleted comment is left out; one written in YouTrack's wiki markup says so.
        Assert.Equal(["4-10", "4-12"], t.Comments.Select(c => c.Id));
        Assert.Equal(("Pat Reporter", "markdown"), (t.Comments[0].Author, t.Comments[0].Format));
        Assert.Equal(("sam", "youtrack-wiki"), (t.Comments[1].Author, t.Comments[1].Format));
        Assert.Equal([YouTrackParser.IssueName, YouTrackParser.CommentsName + "-0"], t.Raw.Select(r => r.Name));
    }

    [Fact]
    public async Task Replaying_twice_gives_the_same_bytes_and_the_saved_hashes()
    {
        await using var tracker = new ReplayTracker(Fixtures);
        var a = await tracker.GetAsync("YT-3", Ct);
        var b = await tracker.GetAsync("YT-3", Ct);
        Assert.Equal(CanonicalJson.Serialize(a.ToJson()), CanonicalJson.Serialize(b.ToJson()));
        Assert.Equal(Fixture(YouTrackParser.IssueName).Hash, a.Raw[0].Hash);
    }

    [Fact]
    public async Task The_same_replay_folder_still_reads_Jira_tickets()
    {
        await using var tracker = new ReplayTracker(Fixtures);
        await tracker.GetAsync("YT-3", Ct);
        var jira = await tracker.GetAsync("SCRUM-7", Ct);
        Assert.Equal("jira", tracker.Source);
        Assert.Equal("To Do", jira.Status);
    }

    [Theory]
    [InlineData("State", "stateField")]
    [InlineData("Type", "typeField")]
    public void A_missing_state_or_type_fails_and_names_the_setting(string field, string setting)
    {
        var issue = JsonNode.Parse(FixtureText(YouTrackParser.IssueName))!.AsObject();
        var list = issue["customFields"]!.AsArray();
        list.Remove(list.First(f => (string?)f!["name"] == field));
        var e = Assert.Throws<StangentException>(() => YouTrackParser.Parse(RawResult.From(YouTrackParser.IssueName, issue), [], Names));
        Assert.Equal("youtrack_unexpected_output", e.Code);
        Assert.Contains($"tickets.youtrack.{setting}", e.Message);
    }

    [Fact]
    public void Renamed_fields_are_read_by_the_names_in_the_settings()
    {
        var issue = FixtureText(YouTrackParser.IssueName).Replace("\"name\": \"State\"", "\"name\": \"Stage\"");
        var t = YouTrackParser.Parse(RawResult.From(YouTrackParser.IssueName, JsonNode.Parse(issue)!), [], new() { StateField = "Stage" });
        Assert.Equal("Open", t.Status);
        Assert.DoesNotContain("Stage", t.Fields.Keys);
    }

    [Fact]
    public void An_attachment_id_that_isnt_a_YouTrack_id_is_refused()
    {
        var issue = FixtureText(YouTrackParser.IssueName).Replace("\"id\": \"7-2\"", "\"id\": \"../../etc\"");
        var e = Assert.Throws<StangentException>(() => YouTrackParser.Parse(RawResult.From(YouTrackParser.IssueName, JsonNode.Parse(issue)!), [], Names));
        Assert.Equal("youtrack_unexpected_output", e.Code);
    }

    [Fact]
    public async Task The_live_backend_asks_for_named_fields_pages_comments_and_saves_every_answer()
    {
        var full = new JsonArray([.. Enumerable.Range(0, 100).Select(i => (JsonNode)new JsonObject
        {
            ["id"] = $"4-{100 + i}", ["text"] = $"comment {i}", ["usesMarkdown"] = true, ["created"] = 1765267200000L + i, ["author"] = new JsonObject { ["login"] = "pat" },
        })]);
        var http = new FakeHttp(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/issues/YT-3" => Json(FixtureText(YouTrackParser.IssueName)),
            "/api/issues/YT-3/comments" when r.RequestUri.Query.Contains("$skip=0") => Json(full.ToJsonString()),
            "/api/issues/YT-3/comments" => Json(FixtureText(YouTrackParser.CommentsName + "-0")),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        var sink = new Sink();
        await using var tracker = Live(http, sink);
        var t = await tracker.GetAsync("YT-3", Ct);

        Assert.Equal(3, http.Requests.Count); // a page of 100, then a short one
        Assert.All(http.Requests, r => Assert.Equal("Bearer tok", r.Auth));
        Assert.Contains("fields=id,idReadable,summary", Uri.UnescapeDataString(http.Requests[0].Uri.Query));
        Assert.Contains("$skip=100", Uri.UnescapeDataString(http.Requests[2].Uri.Query));
        Assert.Equal([YouTrackParser.IssueName, YouTrackParser.CommentsName + "-0", YouTrackParser.CommentsName + "-100"], sink.Saved);
        Assert.Equal(102, t.Comments.Count);
        Assert.Equal("youtrack", tracker.Source);
    }

    [Fact]
    public async Task Posting_sends_the_text_once_and_returns_the_new_comment_id()
    {
        var http = new FakeHttp(_ => Json("""{"id":"4-20","$type":"IssueComment"}"""));
        await using var tracker = Live(http);
        Assert.Equal(new PostedComment("YT-3", "4-20"), await tracker.PostCommentAsync("YT-3", "**hi**", Ct));
        var r = Assert.Single(http.Requests);
        Assert.Equal(("POST", "/api/issues/YT-3/comments"), (r.Method, r.Uri.AbsolutePath));
        Assert.Equal("**hi**", (string?)JsonNode.Parse(r.Body!)!["text"]);
    }

    [Fact]
    public async Task A_failed_post_is_not_retried()
    {
        var http = new FakeHttp(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        await using var tracker = Live(http);
        Assert.Equal("youtrack_http", (await Assert.ThrowsAsync<StangentException>(() => tracker.PostCommentAsync("YT-3", "x", Ct))).Code);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Status_moves_are_the_state_values_and_a_move_sets_the_State_field_with_its_own_type()
    {
        // The shape the owner's YouTrack sent (2026-12-09): every object carries its $type.
        var http = new FakeHttp(r => r.Method == HttpMethod.Get ? Json("""
            {"customFields":[{"$type":"SingleEnumIssueCustomField","name":"Priority","value":{"name":"Major"}},
              {"$type":"StateIssueCustomField","name":"State","value":{"name":"Open"},"projectCustomField":{"bundle":{"values":[
                {"name":"Open","archived":false},{"name":"In Progress","archived":false},{"name":"Fixed","archived":false},{"name":"Obsolete","archived":true}]}}}]}
            """) : Json("""{"id":"2-142"}"""));
        await using var tracker = Live(http);
        var moves = await tracker.TransitionsAsync("YT-3", Ct);
        Assert.Equal([new TicketTransition("In Progress", "In Progress", "In Progress"), new TicketTransition("Fixed", "Fixed", "Fixed")], moves);

        await tracker.TransitionAsync("YT-3", "In Progress", Ct);
        // D642 (6), changed after the live run: no command words (YouTrack refused `State {In Progress}`), the field is set.
        Assert.DoesNotContain(http.Requests, r => r.Uri.AbsolutePath == "/api/commands");
        Assert.Contains("&customFields=State", http.Requests[^2].Uri.Query);
        var post = http.Requests[^1];
        Assert.Equal(("POST", "/api/issues/YT-3"), (post.Method, post.Uri.AbsolutePath));
        var field = Assert.Single(JsonNode.Parse(post.Body!)!["customFields"]!.AsArray())!;
        Assert.Equal(("State", "StateIssueCustomField", "In Progress"), ((string?)field["name"], (string?)field["$type"], (string?)field["value"]!["name"]));
    }

    [Fact]
    public async Task A_move_on_a_ticket_with_no_State_field_names_the_setting_and_sends_nothing()
    {
        var http = new FakeHttp(_ => Json("""{"customFields":[]}"""));
        await using var tracker = Live(http);
        var e = await Assert.ThrowsAsync<StangentException>(() => tracker.TransitionAsync("YT-3", "Fixed", Ct));
        Assert.Equal("youtrack_unexpected_output", e.Code);
        Assert.Contains("tickets.youtrack.stateField", e.Message);
        Assert.All(http.Requests, r => Assert.Equal("GET", r.Method));
    }

    [Fact]
    public async Task A_download_reads_the_signed_url_then_fetches_it_from_the_site_only()
    {
        var dir = Directory.CreateTempSubdirectory("stangent-yt-").FullName;
        try
        {
            var http = new FakeHttp(r => r.RequestUri!.AbsolutePath switch
            {
                "/api/issues/YT-3/attachments" => Json("""[{"id":"7-2","url":"/api/files/7-2?sign=abc"},{"id":"7-9","url":"https://evil.example/x"}]"""),
                "/api/files/7-2" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent("hello"u8.ToArray()) },
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            });
            await using var tracker = Live(http);
            await using var replay = new ReplayTracker(Fixtures);
            var t = await replay.GetAsync("YT-3", Ct);
            var saved = await tracker.DownloadAsync(t, t.Attachments[0], Path.Combine(dir, "error.log"), Ct);
            Assert.Equal(5, saved.Bytes);
            Assert.Equal("sign=abc", http.Requests[^1].Uri.Query.TrimStart('?'));

            var e = await Assert.ThrowsAsync<StangentException>(() => tracker.DownloadAsync(t, t.Attachments[0] with { Id = "7-9" }, Path.Combine(dir, "x"), Ct));
            Assert.Equal("untrusted_endpoint", e.Code);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task Replay_download_gives_the_saved_bytes_and_posting_is_refused()
    {
        var dir = Directory.CreateTempSubdirectory("stangent-yt-").FullName;
        try
        {
            await using var tracker = new ReplayTracker(Fixtures);
            var t = await tracker.GetAsync("YT-3", Ct);
            var saved = await tracker.DownloadAsync(t, t.Attachments[0], Path.Combine(dir, "error.log"), Ct);
            Assert.Equal(51, saved.Bytes);
            Assert.Equal("sha256:028191614f9a1e3d0f2a30d3e86fbe907508ba932a17f9d28d1c5187447db280", saved.Hash);
            Assert.Equal("replay_read_only", (await Assert.ThrowsAsync<StangentException>(() => tracker.PostCommentAsync("YT-3", "hi", Ct))).Code);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "youtrack_auth")]
    [InlineData(HttpStatusCode.Forbidden, "youtrack_auth")]
    [InlineData(HttpStatusCode.NotFound, "not_found")]
    [InlineData(HttpStatusCode.Found, "youtrack_redirect")]
    public async Task Refusals_say_what_went_wrong(HttpStatusCode status, string code)
    {
        var http = new FakeHttp(_ => new HttpResponseMessage(status) { Content = new StringContent("""{"error":"x","error_description":"Nope"}""") });
        await using var tracker = Live(http);
        Assert.Equal(code, (await Assert.ThrowsAsync<StangentException>(() => tracker.GetAsync("YT-3", Ct))).Code);
    }

    [Fact]
    public async Task A_read_that_gets_a_server_error_is_tried_once_more()
    {
        var calls = 0;
        var http = new FakeHttp(_ => ++calls == 1 ? new HttpResponseMessage(HttpStatusCode.BadGateway) : Json("""{"login":"pat"}"""));
        using var client = new YouTrackClient(YouTrackSite.Parse("acme.youtrack.cloud"), "tok", http);
        Assert.Equal("pat", (string?)(await client.GetAsync("users/me?fields=login", Ct))["login"]);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Keys_outside_the_projects_setting_are_refused_before_any_call()
    {
        var http = new FakeHttp(_ => throw new InvalidOperationException("no call expected"));
        await using var tracker = new YouTrackTracker(new StangentConfig.TicketsConfig { Site = "acme.youtrack.cloud", Projects = ["YT"] },
            () => new YouTrackClient(YouTrackSite.Parse("acme.youtrack.cloud"), "tok", http), null);
        Assert.Equal("other_project", (await Assert.ThrowsAsync<StangentException>(() => tracker.PostCommentAsync("OPS-1", "x", Ct))).Code);
        Assert.Equal("bad_ticket_key", (await Assert.ThrowsAsync<StangentException>(() => tracker.GetAsync("../YT-3", Ct))).Code);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData("acme.youtrack.cloud", "https://acme.youtrack.cloud/", "https://acme.youtrack.cloud/api/issues")]
    [InlineData("https://yt.example.com/youtrack/", "https://yt.example.com/youtrack/", "https://yt.example.com/youtrack/api/issues")]
    [InlineData("http://localhost:8080", "http://localhost:8080/", "http://localhost:8080/api/issues")]
    public void A_site_is_read_as_https_with_its_own_path(string site, string expectedBase, string api)
    {
        var s = YouTrackSite.Parse(site);
        Assert.Equal(expectedBase, s.Base.ToString());
        Assert.Equal(api, s.Api("issues").ToString());
    }

    [Theory]
    [InlineData("http://acme.youtrack.cloud")]
    [InlineData("ftp://acme.youtrack.cloud")]
    [InlineData("https://user:pw@acme.youtrack.cloud")]
    public void A_site_that_would_leak_the_token_is_refused(string site)
    {
        var e = Assert.Throws<StangentException>(() => YouTrackSite.Parse(site));
        Assert.True(e.Code is "untrusted_endpoint" or "bad_youtrack_site", e.Code);
    }

    [Fact]
    public void Attachment_urls_resolve_against_the_sites_origin_and_nowhere_else()
    {
        var s = YouTrackSite.Parse("https://yt.example.com/youtrack");
        Assert.Equal("https://yt.example.com/youtrack/api/files/7-2?sign=a", s.File("/youtrack/api/files/7-2?sign=a").ToString());
        Assert.Equal("untrusted_endpoint", Assert.Throws<StangentException>(() => s.File("https://evil.example/youtrack/api/files/7-2")).Code);
        Assert.Equal("youtrack_unexpected_output", Assert.Throws<StangentException>(() => s.File("//evil.example/x")).Code);
    }

    [Fact]
    public void The_youtrack_settings_read_from_stangent_yaml_and_open_the_youtrack_backend()
    {
        using var repo = new TempRepo("""
            version: 1
            adapters: { tickets: youtrack }
            tickets:
              site: acme.youtrack.cloud
              youtrack: { stateField: Stage, typeField: Kind }
            """);
        var t = repo.Repo.Config.Tickets;
        Assert.Equal(("Stage", "Kind", "Priority", "Affected versions"), (t.Youtrack.StateField, t.Youtrack.TypeField, t.Youtrack.PriorityField, t.Youtrack.VersionsField));
        var tracker = Trackers.Open(repo.Repo, new MemorySecretStore(), TextWriter.Null, null);
        Assert.IsType<YouTrackTracker>(tracker);
        Assert.False(tracker.Replaying);
    }

    [Fact]
    public async Task With_no_token_saved_the_first_read_says_how_to_sign_in()
    {
        using var repo = new TempRepo("version: 1\nadapters: { tickets: youtrack }\ntickets: { site: acme.youtrack.cloud }\n");
        await using var tracker = Trackers.Open(repo.Repo, new MemorySecretStore(), TextWriter.Null, null);
        var e = await Assert.ThrowsAsync<StangentException>(() => tracker.GetAsync("YT-3", Ct));
        Assert.Equal("youtrack_not_signed_in", e.Code);
        Assert.Contains("stangent youtrack login --site https://acme.youtrack.cloud", e.Message);
    }

    [Fact]
    public void With_no_site_the_youtrack_backend_is_refused()
    {
        using var repo = new TempRepo("version: 1\nadapters: { tickets: youtrack }\n");
        Assert.Equal("no_youtrack_site", Assert.Throws<StangentException>(() => Trackers.Open(repo.Repo, new MemorySecretStore(), TextWriter.Null, null)).Code);
    }

    [Fact]
    public async Task A_pulled_YouTrack_ticket_reaches_the_ticket_file_like_a_Jira_one()
    {
        using var repo = new TempRepo("version: 1\ntickets: { replay: replay }\n");
        CopyDir(Path.Combine(Fixtures, "YT-3"), Path.Combine(repo.Root, "replay", "YT-3"));
        await using var tracker = Trackers.Open(repo.Repo, new MemorySecretStore(), TextWriter.Null, new FolderRawSink(TicketPaths.TicketsDir(repo.Root)));
        var t = await TicketPull.RunAsync(repo.Repo, tracker, "YT-3", Ct);
        Assert.Equal("youtrack", (string?)t["source"]);
        Assert.True((bool)t["isBug"]!);
        Assert.Equal("It saves.", (string?)t["bug"]!["expected"]);
        Assert.Equal(2, t["comments"]!.AsArray().Count);
        Assert.True(File.Exists(Path.Combine(TicketPaths.TicketsDir(repo.Root), "YT-3", "attachments", "7-2", "error.log")));
    }

    // ---- Fresh-check fixes (D642) ----

    [Fact]
    public async Task A_site_that_answers_with_a_web_page_is_an_unexpected_answer_not_a_crash()
    {
        var http = new FakeHttp(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>login</html>") });
        await using var tracker = Live(http);
        Assert.Equal("youtrack_unexpected_output", (await Assert.ThrowsAsync<StangentException>(() => tracker.GetAsync("YT-3", Ct))).Code);
    }

    [Fact]
    public async Task A_read_that_cant_connect_is_tried_once_more_then_says_so()
    {
        var http = new FakeHttp(_ => throw new HttpRequestException("Connection refused"));
        using var client = new YouTrackClient(YouTrackSite.Parse("acme.youtrack.cloud"), "tok", http);
        var e = await Assert.ThrowsAsync<StangentException>(() => client.GetAsync("users/me", Ct));
        Assert.Equal("youtrack_unreachable", e.Code);
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task A_post_that_times_out_is_not_retried_and_says_to_check_the_ticket_first()
    {
        var http = new FakeHttp(_ => throw new TaskCanceledException("timed out"));
        await using var tracker = Live(http);
        var e = await Assert.ThrowsAsync<StangentException>(() => tracker.PostCommentAsync("YT-3", "x", Ct));
        Assert.Equal("youtrack_timeout", e.Code);
        Assert.Contains("check the ticket before trying again", e.Message);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task A_posted_comment_is_marked_as_Markdown()
    {
        var http = new FakeHttp(_ => Json("""{"id":"4-21"}"""));
        await using var tracker = Live(http);
        await tracker.PostCommentAsync("YT-3", "**hi**", Ct);
        Assert.True((bool)JsonNode.Parse(http.Requests[0].Body!)!["usesMarkdown"]!);
    }

    [Fact]
    public async Task The_status_list_asks_only_for_the_state_field()
    {
        var http = new FakeHttp(_ => Json("""{"customFields":[{"name":"State","value":{"name":"Open"},"projectCustomField":{"bundle":{"values":[{"name":"Fixed"}]}}}]}"""));
        await using var tracker = Live(http);
        await tracker.TransitionsAsync("YT-3", Ct);
        Assert.Contains("&customFields=State", http.Requests[0].Uri.Query);
        Assert.False(tracker.ExactMoves);
    }

    [Fact]
    public void A_date_field_reads_as_a_time_not_milliseconds()
    {
        var issue = JsonNode.Parse(FixtureText(YouTrackParser.IssueName))!.AsObject();
        issue["customFields"]!.AsArray().Add(JsonNode.Parse("""{"$type":"DateIssueCustomField","name":"Due Date","value":1765267200000}"""));
        var t = YouTrackParser.Parse(RawResult.From(YouTrackParser.IssueName, issue), [], Names);
        Assert.Equal("2025-12-09T08:00:00.000Z", t.Fields["Due Date"]);
        Assert.Equal("1042", t.Fields["Build"]); // a plain number stays a number
    }

    [Fact]
    public void An_attachment_id_with_a_line_break_is_refused()
    {
        var issue = FixtureText(YouTrackParser.IssueName).Replace("\"id\": \"7-2\"", "\"id\": \"7-2\\n\"");
        Assert.Contains("7-2\\n", issue);
        var e = Assert.Throws<StangentException>(() => YouTrackParser.Parse(RawResult.From(YouTrackParser.IssueName, JsonNode.Parse(issue)!), [], Names));
        Assert.Equal("youtrack_unexpected_output", e.Code);
    }

    [Theory]
    [InlineData("http://127.0.0.1:8080")]
    [InlineData("http://[::1]:8080")]
    public void Plain_http_is_allowed_on_loopback_addresses(string site) => Assert.StartsWith("http://", YouTrackSite.Parse(site).Account);

    [Fact]
    public void A_host_named_loopback_is_localhost_itself_so_the_token_stays_on_the_machine() =>
        // .NET's Uri rewrites the name "loopback" to "localhost" before anything resolves it.
        Assert.Equal("http://localhost", YouTrackSite.Parse("http://loopback").Account);

    [Fact]
    public void Plain_http_to_a_name_that_only_starts_like_localhost_is_refused() =>
        Assert.Equal("untrusted_endpoint", Assert.Throws<StangentException>(() => YouTrackSite.Parse("http://localhost.evil.example")).Code);

    [Theory]
    [InlineData("")]
    [InlineData("perm:abc\ndef")]
    [InlineData("perm abc")]
    public void A_token_with_spaces_or_line_breaks_is_refused(string token) =>
        Assert.Equal("youtrack_bad_token", Assert.Throws<StangentException>(() => new YouTrackClient(YouTrackSite.Parse("acme.youtrack.cloud"), token)).Code);

    static void CopyDir(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest);
        }
    }

    static YouTrackTracker Live(FakeHttp http, IRawSink? sink = null) =>
        new(new StangentConfig.TicketsConfig { Site = "acme.youtrack.cloud" }, () => new YouTrackClient(YouTrackSite.Parse("acme.youtrack.cloud"), "tok", http), sink);

    static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    sealed class Sink : IRawSink
    {
        public List<string> Saved { get; } = [];
        public void Save(string key, RawResult raw) => Saved.Add(raw.Name);
    }

    sealed record Sent(string Method, Uri Uri, string? Auth, string? Body);

    sealed class FakeHttp(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Sent> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(new Sent(request.Method.Method, request.RequestUri!, request.Headers.Authorization?.ToString(),
                request.Content is null ? null : await request.Content.ReadAsStringAsync(ct)));
            return answer(request);
        }
    }
}
