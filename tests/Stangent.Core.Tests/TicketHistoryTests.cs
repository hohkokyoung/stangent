using System.Text.Json.Nodes;
using Stangent.Tickets;

namespace Stangent.Core.Tests;

/// <summary>AU.1 (D699): every pull of a ticket kept by version, and <c>stangent ticket history</c> showing what changed.</summary>
public class TicketHistoryTests
{
    /// <summary>The replay tracker, read as if live: a live pull is what keeps a version (a replay rereads an old one).</summary>
    sealed class Live(IIssueTracker inner) : IIssueTracker
    {
        public string Source => inner.Source;
        public bool Replaying => false;
        public Task<Ticket> GetAsync(string key, CancellationToken ct = default) => inner.GetAsync(key, ct);
        public Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default) =>
            inner.DownloadAsync(ticket, attachment, destination, ct);
        public Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default) => inner.PostCommentAsync(key, markdown, ct);
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    static async Task<JsonObject> Pull(TempRepo repo, string key)
    {
        await using var tracker = new Live(Trackers.Open(repo.Repo, new Stangent.Tickets.Secrets.MemorySecretStore(), TextWriter.Null,
            new FolderRawSink(TicketPaths.TicketsDir(repo.Root))));
        return await TicketPull.RunAsync(repo.Repo, tracker, key, TestContext.Current.CancellationToken);
    }

    /// <summary>The ticket as the tracker answers now: its description and comments (id, text, and when edited, if it was).</summary>
    static void Ticket(TempRepo repo, string description, params (string Id, string Text, string? Updated)[] comments) =>
        TicketFixtures.Make(TicketFixtures.ReplayDir(repo), "SON-1", "Bug", "Prices round wrong", description, fields: f =>
        {
            var list = comments.Select(c =>
            {
                var o = new JsonObject
                {
                    ["id"] = c.Id, ["author"] = new JsonObject { ["displayName"] = "Pat Reporter" }, ["body"] = c.Text,
                    ["created"] = "2026-12-01T10:00:00.000+0800",
                };
                if (c.Updated is not null) o["updated"] = c.Updated;
                return (JsonNode)o;
            }).ToList();
            f["comment"] = new JsonObject { ["comments"] = new JsonArray([.. list]), ["total"] = list.Count, ["maxResults"] = list.Count, ["startAt"] = 0 };
        });

    [Fact]
    public async Task Every_pull_is_kept_and_the_history_shows_an_edited_description_and_comments_added_edited_and_deleted()
    {
        using var repo = TicketFixtures.Repo();
        Ticket(repo, "Prices should round to 2 places.", ("1", "Seen on the cart page.", null), ("2", "Also on invoices.", null));
        await Pull(repo, "SON-1");
        await Pull(repo, "SON-1");   // nothing changed: a second pull, the same version
        var first = TicketPull.CurrentVersion(repo.Root, "SON-1")!;
        Ticket(repo, "Prices should round to 0 places.",
            ("1", "Seen on the cart page and checkout.", "2026-12-10T09:15:00.000+0800"), ("3", "PM: 0 places is right.", null));
        await Pull(repo, "SON-1");

        var h = TicketHistory.Build(repo.Root, "SON-1");

        Assert.Equal(3, h["pulls"]!.AsArray().Count);
        Assert.Equal(2, (int)h["versions"]!);
        Assert.True((bool)h["pulls"]![1]!["same"]!);
        var change = Assert.Single(h["changes"]!.AsArray())!;
        Assert.Equal(first, (string?)change["from"]);
        Assert.Equal(["Prices should round to 2 places."], change["description"]!["removed"]!.AsArray().Select(n => (string)n!));
        Assert.Equal(["Prices should round to 0 places."], change["description"]!["added"]!.AsArray().Select(n => (string)n!));
        var edited = Assert.Single(change["comments"]!["edited"]!.AsArray())!;
        Assert.Equal("1", (string?)edited["id"]);
        Assert.Equal("2026-12-10T09:15:00.000+0800", (string?)edited["updated"]);
        Assert.Equal("3", (string?)Assert.Single(change["comments"]!["added"]!.AsArray())!["id"]);
        Assert.Equal("2", (string?)Assert.Single(change["comments"]!["deleted"]!.AsArray())!["id"]);
        // Each version is kept whole, never replaced by a later pull.
        Assert.True(File.Exists(Path.Combine(new TicketPaths(repo.Root, "SON-1").Pulls, first, "ticket.json")));
        var md = TicketHistory.Markdown(h);
        Assert.Contains("  - − Prices should round to 2 places.", md);
        Assert.Contains("**comment 2 deleted**", md);
    }

    [Fact]
    public async Task A_comment_carries_its_edit_time_only_when_it_was_edited_so_an_unedited_ticket_is_written_as_before()
    {
        using var repo = TicketFixtures.Repo();
        Ticket(repo, "Text.", ("1", "Not edited.", "2026-12-01T10:00:00.000+0800"), ("2", "Edited.", "2026-12-02T11:00:00.000+0800"));

        var t = await Pull(repo, "SON-1");

        var comments = t["comments"]!.AsArray();
        Assert.Null(comments[0]!["updated"]);
        Assert.Equal("2026-12-02T11:00:00.000+0800", (string?)comments[1]!["updated"]);
    }

    [Fact]
    public async Task A_ticket_pulled_before_versions_were_kept_is_kept_on_its_next_pull()
    {
        using var repo = TicketFixtures.Repo();
        Ticket(repo, "Old words.");
        await Pull(repo, "SON-1");
        var paths = new TicketPaths(repo.Root, "SON-1");
        var old = TicketPull.CurrentVersion(repo.Root, "SON-1")!;
        Directory.Delete(paths.Pulls, recursive: true);   // as a pull made before AU.1 left it
        Ticket(repo, "New words.");

        await Pull(repo, "SON-1");

        var h = TicketHistory.Build(repo.Root, "SON-1");
        Assert.True((bool)h["pulls"]![0]!["found"]!);
        Assert.Equal(old, (string?)h["pulls"]![0]!["version"]);
        Assert.Single(h["changes"]!.AsArray());
    }
}
