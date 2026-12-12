using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;

namespace Stangent.Tickets;

/// <summary>
/// AU.1 (D699): <c>stangent ticket history &lt;KEY&gt;</c>. Every pull of a ticket, from the pull log and the versions kept
/// under <c>pulls/</c>, and what changed from each version to the next: summary, status, the description's lines, comments
/// added, edited and deleted, attachments added, removed and changed. All code, from the kept files; nothing is read live.
/// </summary>
public static class TicketHistory
{
    public static JsonObject Build(string root, string key)
    {
        var paths = new TicketPaths(root, key);
        if (!File.Exists(paths.PullLog))
            throw new StangentException("not_pulled", File.Exists(paths.TicketJson)
                ? $"{key} was pulled before versions were kept: pull it again (`stangent ticket pull {key}`) and its history starts there."
                : $"{key} hasn't been pulled. Run `stangent ticket pull {key}` first.", ExitCodes.NotFound);
        var pulls = new JsonArray();
        var changes = new JsonArray();
        JsonObject? previous = null;
        string? previousVersion = null;
        foreach (var line in File.ReadLines(paths.PullLog).Where(l => l.Trim().Length > 0))
        {
            var entry = JsonNode.Parse(line)!.AsObject();
            var version = (string)entry["version"]!;
            var at = (string)entry["at"]!;
            pulls.Add(new JsonObject { ["version"] = version, ["at"] = at, ["found"] = entry["found"]?.DeepClone(), ["same"] = version == previousVersion });
            if (version == previousVersion) continue;
            var file = Path.Combine(paths.Pulls, version, "ticket.json");
            var current = File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file)) as JsonObject : null;
            if (current is not null && previous is not null) changes.Add(Diff(previousVersion!, previous, version, at, current));
            if (current is not null) { previous = current; previousVersion = version; }
        }
        return new JsonObject
        {
            ["key"] = paths.Key, ["current"] = TicketPull.CurrentVersion(root, key),
            ["pulls"] = pulls, ["versions"] = pulls.OfType<JsonObject>().Select(p => (string)p["version"]!).Distinct().Count(), ["changes"] = changes,
        };
    }

    static JsonObject Diff(string from, JsonObject a, string to, string at, JsonObject b)
    {
        var o = new JsonObject { ["from"] = from, ["to"] = to, ["at"] = at };
        foreach (var field in new[] { "summary", "status", "type", "priority" })
            if ((string?)a["ticket"]?[field] is var x && (string?)b["ticket"]?[field] is var y && x != y)
                o[field] = new JsonObject { ["before"] = x, ["after"] = y };
        var da = Lines((string?)a["description"]);
        var db = Lines((string?)b["description"]);
        if (!da.SequenceEqual(db))
            o["description"] = new JsonObject
            {
                ["removed"] = new JsonArray([.. da.Except(db).Select(l => (JsonNode)l)]),
                ["added"] = new JsonArray([.. db.Except(da).Select(l => (JsonNode)l)]),
            };
        var ca = Comments(a);
        var cb = Comments(b);
        var added = cb.Keys.Except(ca.Keys).ToList();
        var deleted = ca.Keys.Except(cb.Keys).ToList();
        var edited = ca.Keys.Intersect(cb.Keys).Where(id => (string?)ca[id]["text"] != (string?)cb[id]["text"]).ToList();
        if (added.Count + deleted.Count + edited.Count > 0)
            o["comments"] = new JsonObject
            {
                ["added"] = new JsonArray([.. added.Select(id => (JsonNode)Comment(cb[id]))]),
                ["edited"] = new JsonArray([.. edited.Select(id => (JsonNode)new JsonObject
                {
                    ["id"] = id, ["author"] = (string?)cb[id]["author"], ["updated"] = (string?)cb[id]["updated"],
                    ["before"] = (string?)ca[id]["text"], ["after"] = (string?)cb[id]["text"],
                })]),
                ["deleted"] = new JsonArray([.. deleted.Select(id => (JsonNode)Comment(ca[id]))]),
            };
        var aa = Attachments(a);
        var ab = Attachments(b);
        var changedFiles = aa.Keys.Intersect(ab.Keys).Where(id => (string?)aa[id] != (string?)ab[id]).ToList();
        if (!aa.Keys.ToHashSet().SetEquals(ab.Keys) || changedFiles.Count > 0)
            o["attachments"] = new JsonObject
            {
                ["added"] = new JsonArray([.. ab.Keys.Except(aa.Keys).Select(n => (JsonNode)n)]),
                ["removed"] = new JsonArray([.. aa.Keys.Except(ab.Keys).Select(n => (JsonNode)n)]),
                ["changed"] = new JsonArray([.. changedFiles.Select(n => (JsonNode)n)]),
            };
        return o;
    }

    static List<string> Lines(string? text) => [.. (text ?? "").Replace("\r\n", "\n").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Length > 0)];

    static Dictionary<string, JsonObject> Comments(JsonObject t) =>
        (t["comments"] as JsonArray ?? []).OfType<JsonObject>().GroupBy(c => (string)c["id"]!).ToDictionary(g => g.Key, g => g.First());

    static JsonObject Comment(JsonObject c) => new() { ["id"] = (string?)c["id"], ["author"] = (string?)c["author"], ["text"] = (string?)c["text"] };

    /// <summary>Attachments by file name, each with what identifies its content: its hash, else its text.</summary>
    static Dictionary<string, string?> Attachments(JsonObject t) =>
        (t["attachments"] as JsonArray ?? []).OfType<JsonObject>().GroupBy(f => (string)f["fileName"]!)
            .ToDictionary(g => g.Key, g => (string?)g.First()["hash"] ?? (string?)g.First()["text"]);

    public static string Markdown(JsonObject h)
    {
        var sb = new StringBuilder($"# {h["key"]}: ticket history\n\n");
        var pulls = h["pulls"]!.AsArray().OfType<JsonObject>().ToList();
        sb.Append($"{pulls.Count} pull(s), {h["versions"]} version(s); now `{h["current"]}`.\n\n## Pulls\n\n");
        foreach (var p in pulls)
            sb.Append($"- {p["at"]} `{p["version"]}`{((bool?)p["found"] == true ? " (kept when versions began; time is its file's)" : "")}{((bool)p["same"]! ? ": no change" : "")}\n");
        var changes = h["changes"]!.AsArray().OfType<JsonObject>().ToList();
        if (changes.Count == 0) { sb.Append("\nNo change between versions.\n"); return sb.ToString(); }
        foreach (var c in changes)
        {
            sb.Append($"\n## `{c["from"]}` → `{c["to"]}` ({c["at"]})\n\n");
            foreach (var field in new[] { "summary", "status", "type", "priority" })
                if (c[field] is JsonObject f) sb.Append($"- **{field}:** “{f["before"]}” → “{f["after"]}”\n");
            if (c["description"] is JsonObject d)
            {
                sb.Append("- **description:**\n");
                foreach (var l in d["removed"]!.AsArray()) sb.Append($"  - − {l}\n");
                foreach (var l in d["added"]!.AsArray()) sb.Append($"  - + {l}\n");
            }
            if (c["comments"] is JsonObject cm)
            {
                foreach (var a in cm["added"]!.AsArray().OfType<JsonObject>()) sb.Append($"- **comment {a["id"]} added** by {a["author"]}: {Short((string?)a["text"])}\n");
                foreach (var e in cm["edited"]!.AsArray().OfType<JsonObject>())
                    sb.Append($"- **comment {e["id"]} edited**{((string?)e["updated"] is { } u ? $" ({u})" : "")}: “{Short((string?)e["before"])}” → “{Short((string?)e["after"])}”\n");
                foreach (var x in cm["deleted"]!.AsArray().OfType<JsonObject>()) sb.Append($"- **comment {x["id"]} deleted** (by {x["author"]}): {Short((string?)x["text"])}\n");
            }
            if (c["attachments"] is JsonObject at)
                foreach (var (kind, label) in new[] { ("added", "added"), ("removed", "removed"), ("changed", "changed") })
                    foreach (var n in at[kind]!.AsArray()) sb.Append($"- **attachment {label}:** {n}\n");
        }
        return sb.ToString();
    }

    static string Short(string? text)
    {
        var t = (text ?? "").Replace('\n', ' ').Trim();
        return t.Length > 160 ? t[..157] + "…" : t;
    }
}
