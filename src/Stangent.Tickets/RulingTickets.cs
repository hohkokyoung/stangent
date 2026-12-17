using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Spec.Fsd;
using Stangent.Spec.Groups;
using Stangent.Spec.Pages;
using Stangent.Tickets.EdgeCases;

namespace Stangent.Tickets;

/// <summary>
/// D799: a saved ruling that the app must change ("the FSD is right", "take it out of the app") as a ticket in the project's own
/// tracker, on a person's click and under their login, once. Which ticket each became is committed in
/// <c>specs/fsd/&lt;doc&gt;/tickets.json</c>: <c>{"&lt;entry&gt;": {"ticket": "PROJ-12", "by": …, "at": …}}</c>. How far the ticket is, is never kept.
/// </summary>
public static class RulingTickets
{
    public static string FileFor(string doc) => $"specs/fsd/{doc}/tickets.json";

    /// <summary>Which ticket each entry became, by the entry's identity.</summary>
    public static IReadOnlyList<(string Entry, string Ticket)> All(string root, string doc) =>
        [.. Load(root, doc).Where(kv => (string?)kv.Value?["ticket"] is not null).Select(kv => (kv.Key, (string)kv.Value!["ticket"]!))];

    static JsonObject Load(string root, string doc) => PageRun.LoadJson(Path.Combine(root, FileFor(doc))) as JsonObject ?? [];

    /// <summary>A ruling that asks a developer to change the app, saved and still standing. Any other has nothing to make a ticket of.</summary>
    public static bool AsksForChange(JsonObject e) =>
        (string?)e["ruling"] is "fsd-right" or "remove" && (string?)e["standing"] == "ruled" && (bool?)e["notInScope"] != true;

    /// <param name="e">The entry in <c>truth-map.json</c>.</param>
    /// <param name="section">Its section there; null for code no section covers.</param>
    public static async Task<JsonObject> CreateAsync(StangentRepo repo, IIssueTracker tracker, string doc, string entry, JsonObject e, JsonObject? section, string who, CancellationToken ct = default)
    {
        if (!AsksForChange(e)) throw new StangentException("no_change_asked", "Only a ruling that the app must change becomes a ticket.", ExitCodes.Usage);
        if ((bool?)e["committed"] != true) throw new StangentException("not_saved", "Save the ruling first: only a saved ruling becomes a ticket.", ExitCodes.Usage);
        var created = Load(repo.Root, doc);
        if ((string?)created[entry]?["ticket"] is { } has) throw new StangentException("already_created", $"This ruling is {has} already, created by {(string?)created[entry]!["by"]}.", ExitCodes.Usage);
        var settings = repo.Config.Tickets;
        var project = settings.Projects.FirstOrDefault()
            ?? throw new StangentException("no_project", "Say which project new tickets go in: put its key first in tickets.projects in stangent.yaml.", ExitCodes.Usage);
        var words = Words(e, section, code: !settings.Tone.Equals("client", StringComparison.OrdinalIgnoreCase));
        var ticket = TicketKeys.Check(await tracker.CreateAsync(new NewTicket(project, EdgeCaseTickets.TypeOf(repo), Summary(e), words), ct));
        created[entry] = new JsonObject { ["ticket"] = ticket, ["by"] = who, ["at"] = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
        Quotes.WriteAtomic(Path.Combine(repo.Root, FileFor(doc)), CanonicalJson.Serialize(created));
        PostedLog.Add(repo.Root, tracker.Source, ticket, "created", ticket, who, words, new JsonObject { ["ruling"] = entry });
        return new JsonObject { ["entry"] = entry, ["ticket"] = ticket, ["file"] = FileFor(doc), ["summary"] = $"Created {ticket} in {Trackers.Name(tracker.Source)}." };
    }

    public static string Summary(JsonObject e)
    {
        var text = (string?)e["ruling"] == "remove" ? $"Take out of the app: {Name(e)}"
            : $"{((string?)e["state"] == "gap" ? "The app doesn't do what the FSD says" : "The app differs from the FSD")}: {(string?)e["key"]?["quote"] ?? Name(e)}";
        text = Regex.Replace(text, @"\s+", " ").Trim().TrimEnd('.');
        return text.Length <= 180 ? text : text[..(text.LastIndexOf(' ', 179) is > 0 and var cut ? cut : 179)] + "…";
    }

    /// <summary>The ticket's words. <paramref name="code"/> false leaves out everything about the code and the PM's own note, for a tracker a client reads.</summary>
    public static string Words(JsonObject e, JsonObject? section, bool code)
    {
        var remove = (string?)e["ruling"] == "remove";
        var where = section is null ? "" : $" ({$"{(string?)section["section"]} {(string?)section["title"]}".Trim()})";
        var on = DateOnly.TryParseExact((string?)e["on"], "yyyy-MM-dd", out var d) ? $" on {d.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}" : "";
        var notes = Notes(e).Where(n => code || !n.Contains('`')).ToList();
        var parts = new List<string>
        {
            $"{(string?)e["by"] ?? "The product manager"} ruled{on}: {(remove ? "take it out of the app" : "the FSD is right, and the app changes to match it")}.",
            $"### Actual result\n\n{(notes.Count > 0 ? string.Join("\n\n", notes) : remove ? $"The app has {Name(e)}." : "The app doesn't do what the FSD says.")}",
            $"### Expected result\n\n{(remove ? $"The app no longer has this: {Name(e)}.{(Whole(e) ? " All of it goes, except what the product manager answered on its own." : "")}" : $"The app does what the FSD says{where}:\n\n> {((string?)e["key"]?["quote"] ?? Name(e)).ReplaceLineEndings(" ")}")}",
        };
        if (code && (string?)e["pmNote"] is { Length: > 0 } note) parts.Add($"### The product manager's note\n\n{note}");
        if (code && e["evidence"] is JsonArray { Count: > 0 } lines) parts.Add($"### Where in the code\n\n{string.Join("\n", lines.Select(l => $"- `{(string?)l}`"))}");
        return string.Join("\n\n", parts).ReplaceLineEndings("\n");
    }

    static bool Whole(JsonObject e) => ((string?)e["key"]?["link"])?.StartsWith(OwnRulings.Feature, StringComparison.Ordinal) == true;

    static List<string> Notes(JsonObject e) => [.. (e["notes"] as JsonArray ?? []).Select(n => (string?)n).OfType<string>()];

    /// <summary>What an entry is about, in a few words: a control by its label, a feature or behaviour by the name in its own note, else what the note says.</summary>
    static string Name(JsonObject e)
    {
        var note = Notes(e).FirstOrDefault();
        var name = note is null ? null
            : FsdReview.ReadLeftOutNote(note) is { } c ? c.Label is { Length: > 0 } label ? $"“{label.Trim().TrimEnd('.', ':')}” {c.Kind}" : c.Does ?? c.Code
            : (string?)e["key"]?["link"] is { } k && (k.StartsWith(OwnRulings.Feature, StringComparison.Ordinal) || k.StartsWith(OwnRulings.Behaviour, StringComparison.Ordinal))
                && Regex.Match(note, "“(.+?)”") is { Success: true } m ? m.Groups[1].Value
            : note;
        return (name ?? (string?)e["link"]?["title"] ?? "this").Replace("`", "").Trim().TrimEnd('.');
    }
}
