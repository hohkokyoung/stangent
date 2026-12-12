using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;

namespace Stangent.Tickets.YouTrack;

/// <summary>
/// Turns YouTrack REST answers into a <see cref="Ticket"/> (D642), as <see cref="Jira.JiraParser"/> does for Atlassian's:
/// the live backend and the replay both use it, so a replay gives the same ticket byte for byte. It reads only the
/// fields it names; a required one missing fails with <c>youtrack_unexpected_output</c>, never a quietly emptier ticket.
/// </summary>
public static partial class YouTrackParser
{
    public const string IssueName = "youtrackIssue";
    public const string CommentsName = "youtrackComments";
    public const int PageSize = 100;

    /// <summary>What the issue read asks for (YouTrack always adds each object's <c>$type</c>). Custom field values cover enums and states (<c>name</c>), users
    /// (<c>login</c>, <c>fullName</c>), text fields (<c>text</c>) and periods (<c>presentation</c>).</summary>
    public const string IssueFields =
        "id,idReadable,summary,description,usesMarkdown,created,updated,reporter(login,fullName),tags(name)," +
        "customFields(name,value(name,login,fullName,text,presentation))," +
        "links(direction,linkType(name),issues(idReadable,summary,customFields(name,value(name))))," +
        "attachments(id,name,mimeType,size,removed)";

    public const string CommentFields = "id,text,usesMarkdown,created,updated,deleted,author(login,fullName)";

    public static string IssuePath(string key) => $"issues/{Uri.EscapeDataString(key)}?fields={IssueFields}";

    public static string CommentsPath(string key, int skip) =>
        $"issues/{Uri.EscapeDataString(key)}/comments?fields={CommentFields}&$top={PageSize}&$skip={skip}";

    /// <summary>A page with fewer than <see cref="PageSize"/> comments is the last.</summary>
    public static bool IsLastPage(RawResult page) => Array(page).Count < PageSize;

    public static Ticket Parse(RawResult issue, IReadOnlyList<RawResult> commentPages, StangentConfig.YouTrackConfig names)
    {
        var i = JsonNode.Parse(issue.Json) as JsonObject ?? throw Unexpected(issue.Name, "the answer isn't a JSON object");
        string Need(JsonNode? n, string what) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : throw Unexpected(issue.Name, $"missing {what}");
        var fields = (i["customFields"] as JsonArray ?? throw Unexpected(issue.Name, "missing customFields")).OfType<JsonObject>()
            .Where(f => f["name"] is JsonValue).GroupBy(f => (string)f["name"]!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        string? Field(string name) => fields.TryGetValue(name, out var f) ? Value(f) : null;
        string NeedField(string name, string setting) => Field(name)
            ?? throw Unexpected(issue.Name, $"no value in the '{name}' field (tickets.youtrack.{setting} names another field)");

        var named = new HashSet<string>([names.StateField, names.TypeField, names.PriorityField, names.VersionsField], StringComparer.Ordinal);
        var format = Format(i);
        return new Ticket
        {
            Key = Need(i["idReadable"], "idReadable"),
            Id = Need(i["id"], "id"),
            Type = NeedField(names.TypeField, "typeField"),
            Status = NeedField(names.StateField, "stateField"),
            Summary = Need(i["summary"], "summary"),
            Description = (string?)i["description"] ?? "",
            DescriptionFormat = format,
            Priority = Field(names.PriorityField),
            Reporter = (string?)i["reporter"]?["fullName"] ?? (string?)i["reporter"]?["login"],
            Created = Time(i["created"]),
            Updated = Time(i["updated"]),
            Labels = [.. (i["tags"] as JsonArray ?? []).Select(t => (string?)t?["name"]).OfType<string>()],
            Versions = fields.TryGetValue(names.VersionsField, out var v) ? List(v["value"]) : [],
            Fields = fields.Where(f => !named.Contains(f.Key)).Select(f => (f.Key, Text: Value(f.Value)))
                .Where(f => f.Text is { Length: > 0 }).ToDictionary(f => f.Key, f => f.Text!, StringComparer.Ordinal),
            Comments = [.. commentPages.SelectMany(p => Comments(p, names)).DistinctBy(c => c.Id)],
            Links = Links(issue, i["links"] as JsonArray, names),
            Attachments = Attachments(issue, i["attachments"] as JsonArray),
            Raw = [issue, .. commentPages],
        };
    }

    static List<TicketComment> Comments(RawResult page, StangentConfig.YouTrackConfig names) =>
        [.. Array(page).OfType<JsonObject>().Where(c => (bool?)c["deleted"] != true).Select(c => new TicketComment(
            (string?)c["id"] ?? throw Unexpected(page.Name, "a comment has no id"),
            (string?)c["author"]?["fullName"] ?? (string?)c["author"]?["login"] ?? "",
            Time(c["created"]) ?? "",
            (string?)c["text"] ?? throw Unexpected(page.Name, $"comment {(string?)c["id"]} has no text"),
            Format(c),
            Time(c["updated"])))];

    static JsonArray Array(RawResult page) => JsonNode.Parse(page.Json) as JsonArray ?? throw Unexpected(page.Name, "a comments page isn't a JSON list");

    /// <summary>YouTrack's links come grouped by type and direction; each linked issue is one link. A link with no
    /// direction (<c>BOTH</c>, e.g. "relates to") reads as outward.</summary>
    static List<TicketLink> Links(RawResult raw, JsonArray? list, StangentConfig.YouTrackConfig names)
    {
        var links = new List<TicketLink>();
        foreach (var l in (list ?? []).OfType<JsonObject>())
        {
            var issues = l["issues"] as JsonArray ?? [];
            if (issues.Count == 0) continue;
            var type = (string?)l["linkType"]?["name"] ?? throw Unexpected(raw.Name, "an issue link has no linkType.name");
            var direction = (string?)l["direction"] == "INWARD" ? "inward" : "outward";
            foreach (var other in issues.OfType<JsonObject>())
            {
                var state = (other["customFields"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(f => (string?)f["name"] == names.StateField);
                links.Add(new TicketLink(type, direction, (string?)other["idReadable"] ?? throw Unexpected(raw.Name, "a linked issue has no idReadable"),
                    (string?)other["summary"], Text(state?["value"])));
            }
        }
        return links;
    }

    /// <summary>Ids become folder names: YouTrack's are <c>7-2</c>, so anything else is refused. Removed ones are left out.</summary>
    static List<TicketAttachment> Attachments(RawResult raw, JsonArray? list) =>
        [.. (list ?? []).OfType<JsonObject>().Where(a => (bool?)a["removed"] != true).Select(a => new TicketAttachment(
            (string?)a["id"] is { } id && AttachmentId().IsMatch(id) ? id : throw Unexpected(raw.Name, $"attachment id '{(string?)a["id"]}' isn't a YouTrack id"),
            (string?)a["name"] ?? throw Unexpected(raw.Name, $"attachment {(string?)a["id"]} has no name"),
            (string?)a["mimeType"],
            a["size"] is JsonValue s && s.TryGetValue<long>(out var size) ? size : 0))];

    [GeneratedRegex(@"\A[0-9]+-[0-9]+\z")]
    private static partial Regex AttachmentId();

    /// <summary>Markdown when YouTrack says the text is; otherwise its own wiki markup, kept as written (D642).</summary>
    static string Format(JsonObject o) => (bool?)o["usesMarkdown"] == false ? "youtrack-wiki" : "markdown";

    /// <summary>YouTrack's milliseconds since 1970 as a UTC ISO time.</summary>
    static string? Time(JsonNode? n) => n is JsonValue v && v.TryGetValue<long>(out var ms)
        ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) : null;

    /// <summary>A custom field's value as text; a date field's milliseconds as a UTC ISO time.</summary>
    static string? Value(JsonObject field) =>
        (string?)field["$type"] == "DateIssueCustomField" ? Time(field["value"]) : Text(field["value"]);

    /// <summary>A field's value as text: a string or number as is; an option, state or user by its name; text fields by
    /// their text; a list joined.</summary>
    static string? Text(JsonNode? n) => n switch
    {
        null => null,
        JsonValue v when v.TryGetValue<string>(out var s) => s,
        JsonValue v => v.ToJsonString(),
        JsonArray a => a.Count == 0 ? null : string.Join(", ", a.Select(Text).OfType<string>()),
        JsonObject o => (string?)o["name"] ?? (string?)o["fullName"] ?? (string?)o["login"] ?? (string?)o["text"] ?? (string?)o["presentation"]
            ?? CanonicalJson.SerializeCompact(o),
        _ => n.ToJsonString(),
    };

    static List<string> List(JsonNode? n) => n switch
    {
        JsonArray a => [.. a.Select(Text).OfType<string>()],
        null => [],
        _ => Text(n) is { } s ? [s] : [],
    };

    public static StangentException Unexpected(string what, string detail) =>
        new("youtrack_unexpected_output", $"{what}: {detail}. YouTrack's answer may have changed (D642); the saved raw answer shows what came back.");
}
