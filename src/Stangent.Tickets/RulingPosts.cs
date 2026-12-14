using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Pages;

namespace Stangent.Tickets;

/// <summary>
/// D722: after the PM's ruling is saved, one comment tells the ticket that asked it, posted by the PM's click on the
/// dashboard under their own tracker login (D74), never by itself and once per entry. Recorded beside the ticket
/// (<c>.stangent/tickets/&lt;KEY&gt;/ruling-posted.json</c>, git-ignored like the rest of the run data) and in the posted log
/// (AU.7). A later <c>ticket pull</c> reads that comment as <c>already</c> (<see cref="RulingReplies"/>), so the ruling it
/// states is never drafted into <c>rulings.yaml</c> a second time.
/// </summary>
public static class RulingPosts
{
    public const string FileName = "ruling-posted.json";

    /// <summary>The words every post ends with: on any machine, a pulled comment carrying them is the dashboard's own post,
    /// even where <see cref="FileName"/> isn't (it is run data, never committed).</summary>
    public const string Marker = "Posted from Stangent's dashboard.";

    /// <summary>A pulled comment that is one of the dashboard's posts.</summary>
    public static bool IsPost(string? text) => text?.TrimEnd().EndsWith(Marker, StringComparison.Ordinal) == true;

    static string PathOf(TicketPaths paths) => Path.Combine(paths.Dir, FileName);

    /// <summary>Every ruling posted to this ticket from the dashboard, oldest first: <c>entry</c>, <c>commentId</c>, <c>by</c>, <c>at</c>, <c>text</c>.</summary>
    public static IReadOnlyList<JsonObject> Load(TicketPaths paths) =>
        (PageRun.LoadJson(PathOf(paths)) as JsonObject)?["posts"]?.AsArray().OfType<JsonObject>().ToList() ?? [];

    /// <summary>The post of <paramref name="entry"/>'s ruling, if one was made.</summary>
    public static JsonObject? For(TicketPaths paths, string entry) => Load(paths).LastOrDefault(p => (string?)p["entry"] == entry);

    /// <summary>The post that made comment <paramref name="commentId"/>, if the dashboard made it.</summary>
    public static JsonObject? ByComment(TicketPaths paths, string commentId) => Load(paths).LastOrDefault(p => (string?)p["commentId"] == commentId);

    /// <summary>
    /// The comment's words: the ruling as a <c>Ruling:</c> line, then who ruled and when, and the FSD section and sentence
    /// it is about. Plain words, no code names, so it reads the same to a client.
    /// </summary>
    public static string Text(string ruling, string? by, string? on, string section, string? sentence)
    {
        var when = DateOnly.TryParseExact(on, "yyyy-MM-dd", out var d) ? $" on {d.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}" : "";
        var about = sentence is null ? $"in the FSD's §{section}" : $"in the FSD's §{section}, on “{sentence}”";
        return $"Ruling: {ruling}\n\nRuled by {by ?? "the PM"}{when}, {about}. {Marker}";
    }

    /// <summary>Posts <paramref name="text"/> once for <paramref name="entry"/>; a second time is refused with who posted it and when.</summary>
    public static async Task<JsonObject> PostAsync(StangentRepo repo, IIssueTracker tracker, string key, string entry, string text, string who, TimeProvider time, CancellationToken ct = default)
    {
        Trackers.CheckProject(repo.Config.Tickets, key);
        var paths = new TicketPaths(repo.Root, key);
        if (For(paths, entry) is { } done)
            throw new StangentException("already_posted", $"This ruling was posted to {paths.Key} by {(string?)done["by"]} at {(string?)done["at"]} (comment {(string?)done["commentId"]}).", ExitCodes.Usage);
        // Posted from another machine: the last pull here shows the same words already on the ticket.
        if ((PageRun.LoadJson(Path.Combine(paths.Dir, "ticket.json")) as JsonObject)?["comments"]?.AsArray().OfType<JsonObject>()
                .FirstOrDefault(c => IsPost((string?)c["text"]) && ((string?)c["text"])?.Trim() == text.Trim()) is { } seen)
            throw new StangentException("already_posted", $"This ruling is already on {paths.Key}: {(string?)seen["author"]} posted it at {(string?)seen["created"]} (comment {(string?)seen["id"]}).", ExitCodes.Usage);
        var posted = await tracker.PostCommentAsync(paths.Key, text, ct);
        PostedLog.Add(repo.Root, tracker.Source, paths.Key, "posted", posted.CommentId, who, text, new JsonObject { ["ruling"] = entry });
        var record = new JsonObject
        {
            ["entry"] = entry, ["commentId"] = posted.CommentId, ["by"] = who,
            ["at"] = time.GetUtcNow().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), ["text"] = text,
        };
        var all = new JsonArray([.. Load(paths).Select(p => p.DeepClone()), record]);
        Directory.CreateDirectory(paths.Dir);
        Quotes.WriteAtomic(PathOf(paths), CanonicalJson.Serialize(new JsonObject { ["posts"] = all }));
        return (JsonObject)record.DeepClone();
    }
}
