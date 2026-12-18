using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Pages;
using Stangent.Tickets;
using Stangent.Tickets.Proof;

namespace Stangent.Dashboard;

/// <summary>
/// D721: the tickets linked to one FSD's truth map, for the main page. Three ways in, all read only: one created from a ruling
/// on the dashboard (<see cref="RulingTickets"/>, committed, D799), a ruling that came from
/// a ticket's reply (its <c>jira:</c> line in <c>rulings.yaml</c>, carried into <c>truth-map.json</c>, committed, so every
/// machine sees it), and a ticket pulled on this machine (<c>.stangent/tickets/&lt;KEY&gt;/</c>) whose latest bug proof
/// stopped on an entry. Each ticket says which entries it is linked to (by the entry's identity,
/// <see cref="TruthMapPage.EntryKey"/>), whether Stangent's question to the PM was posted on it and is still open, the latest
/// comment after that question (Stangent's own left out), when it was pulled, and the ruling posted back to it (D722).
/// A ticket's status isn't given (D799): it is as old as the last pull, and the tracker says it.
/// No tracker is called here: "Check for new comments" is a pull (<see cref="DashboardWrites.PullTicket"/>).
/// </summary>
public static class TicketLinks
{
    public static JsonObject Build(string root, string doc, JsonObject map)
    {
        var entries = (map["sections"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(s => (s["entries"] as JsonArray ?? []).OfType<JsonObject>())
            .Concat((map["undocumented"] as JsonArray ?? []).OfType<JsonObject>()).ToList();
        var byKey = entries.Where(e => TruthMapPage.EntryKey(e["key"] as JsonObject) is not null)
            .GroupBy(e => TruthMapPage.EntryKey(e["key"] as JsonObject)!).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        // D760: Save writes a ruling into the FSD in the same commit, and the entry is then keyed by its new sentence: a ticket that
        // asked about the old one is linked to the entry it became.
        var became = entries.Where(e => e["writtenFrom"] is JsonObject w && TruthMapPage.EntryKey(w) is not null)
            .GroupBy(e => TruthMapPage.EntryKey(e["writtenFrom"] as JsonObject)!).ToDictionary(g => g.Key, g => TruthMapPage.EntryKey(g.First()["key"] as JsonObject), StringComparer.Ordinal);
        string? Now(string? entry) => entry is not null && !byKey.ContainsKey(entry) && became.GetValueOrDefault(entry) is { } now ? now : entry;
        var tickets = new SortedDictionary<string, JsonObject>(Comparer<string>.Create(CompareKeys));

        JsonObject Ticket(string key) => tickets.TryGetValue(key, out var t) ? t : tickets[key] = new JsonObject
        {
            ["key"] = key, ["title"] = null, ["url"] = null, ["pulled"] = null,
            ["entries"] = new JsonArray(), ["question"] = null, ["comment"] = null, ["waiting"] = false, ["posted"] = new JsonArray(),
        };
        static void Link(JsonObject t, string entry, string how)
        {
            var list = t["entries"]!.AsArray();
            if (!list.OfType<JsonObject>().Any(l => (string?)l["entry"] == entry)) list.Add((JsonNode)new JsonObject { ["entry"] = entry, ["how"] = how });
        }

        // D799: created from a ruling, on any machine. No title until it is pulled here; its address from the project's own settings.
        foreach (var (entry, key) in RulingTickets.All(root, doc))
            if (Now(entry) is { } now && byKey.ContainsKey(now))
            {
                Link(Ticket(key), now, "created");
                var config = StangentRepo.TryDiscover(root)?.Config;
                tickets[key]["url"] = Trackers.Url(config?.Adapters.Tickets ?? "jira", config?.Tickets.Site, key);
            }

        // A ruling drafted from a ticket's reply: its jira line, committed or not.
        foreach (var e in entries)
            if ((string?)e["jira"]?["key"] is { } key && TruthMapPage.EntryKey(e["key"] as JsonObject) is { } entry)
                Link(Ticket(key), entry, "ruling");

        // Tickets pulled on this machine.
        var dir = TicketPaths.TicketsDir(root);
        if (Directory.Exists(dir))
            foreach (var folder in Directory.GetDirectories(dir).Order(StringComparer.Ordinal))
            {
                var key = Path.GetFileName(folder);
                if (Stangent.Tickets.EdgeCases.EdgeCaseTickets.Is(key)) continue;   // D794: no ticket of a tracker's; its own page lists it
                var file = Path.Combine(folder, "ticket.json");
                if (!File.Exists(file) || PageRun.LoadJson(file) is not JsonObject pulled) continue;
                var paths = new TicketPaths(root, key);
                var stop = BugProof.Load(paths)?["attempts"]?.AsArray().LastOrDefault() as JsonObject;
                var verdict = stop?["verdict"] as JsonObject;
                var stoppedOn = verdict?["entry"] as JsonObject;
                // Only this FSD's entries; a proof that stopped on nothing ("not covered") links to no entry.
                var entry = stoppedOn is not null && ((string?)stoppedOn["doc"] ?? doc) == doc ? Now(TruthMapPage.EntryKey(stoppedOn["key"] as JsonObject)) : null;
                var question = Question(paths, pulled);
                // A ticket that neither stopped on this FSD nor asked anything here isn't linked to it.
                if (entry is null && !tickets.ContainsKey(key) && (question is null || stoppedOn is not null)) continue;

                var t = Ticket(key);
                var ticket = pulled["ticket"] as JsonObject;
                t["title"] = (string?)ticket?["summary"];
                t["url"] = Url((string?)pulled["source"], (string?)pulled["site"], key) ?? (string?)t["url"];
                t["pulled"] = File.GetLastWriteTimeUtc(file).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
                if (entry is not null) Link(t, entry, "proof");
                if (question is not null)
                {
                    t["question"] = question.Value.Asked;
                    t["comment"] = question.Value.Latest;
                    // The question is open while the entry it asked about still waits, or, asked about nothing in the FSD,
                    // while no ruling of the ticket's own exists (ticket:<KEY>).
                    t["waiting"] = entry is not null
                        ? byKey.TryGetValue(entry, out var e) && TruthMapPage.IsWaiting(e)
                        : stoppedOn is null && !entries.Any(x => (string?)x["key"]?["link"] == $"ticket:{key}");
                    if (entry is null && stoppedOn is null) t["notCovered"] = true;
                }
                t["posted"] = new JsonArray([.. RulingPosts.Load(paths).Select(p => (JsonNode)new JsonObject
                {
                    ["entry"] = Now((string?)p["entry"]), ["by"] = (string?)p["by"], ["at"] = (string?)p["at"], ["commentId"] = (string?)p["commentId"],
                })]);
            }

        // D816: where each ticket's change is: the environments whose branch holds a commit naming it, prod last.
        if (StangentRepo.TryDiscover(root) is { } project)
        {
            var envs = Stangent.Spec.Fsd.Environments.Of(project);
            foreach (var (key, t) in tickets) t["where"] = Stangent.Spec.Fsd.Environments.Where(root, envs, key);
        }
        return new JsonObject { ["doc"] = doc, ["tickets"] = new JsonArray([.. tickets.Values]) };
    }

    /// <summary>Stangent's posted question to the PM on this ticket (the questions draft ending in <see cref="RulingReplies.Asked"/>):
    /// when it was posted, and the latest comment after it that isn't one of Stangent's own posts.</summary>
    static (JsonObject Asked, JsonObject? Latest)? Question(TicketPaths paths, JsonObject pulled)
    {
        var drafts = Directory.Exists(TicketDrafts.Dir(paths))
            ? Directory.GetFiles(TicketDrafts.Dir(paths), "questions-*.json").Select(f => PageRun.LoadJson(f) as JsonObject).OfType<JsonObject>().ToList()
            : [];
        var askers = drafts.Where(d => d["posted"] is JsonObject && ((string?)d["text"])?.Contains(RulingReplies.Asked, StringComparison.Ordinal) == true)
            .OrderBy(d => (string?)d["posted"]!["at"], StringComparer.Ordinal).ToList();
        if (askers.Count == 0) return null;
        var ours = drafts.Select(d => (string?)d["posted"]?["commentId"]).Concat(RulingPosts.Load(paths).Select(p => (string?)p["commentId"]))
            .OfType<string>().ToHashSet(StringComparer.Ordinal);
        var comments = (pulled["comments"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var place = askers.Select(d => comments.FindIndex(c => (string?)c["id"] == (string?)d["posted"]!["commentId"])).Where(i => i >= 0).DefaultIfEmpty(-1).Min();
        var after = place >= 0 ? comments.Skip(place + 1)
            : comments.Where(c => string.CompareOrdinal((string?)c["created"], (string?)askers[0]["posted"]!["at"]) > 0);
        var latest = after.LastOrDefault(c => !ours.Contains((string?)c["id"] ?? "") && !RulingPosts.IsPost((string?)c["text"]));
        var asked = new JsonObject { ["at"] = (string?)askers[0]["posted"]!["at"], ["by"] = (string?)askers[0]["posted"]!["by"] };
        return (asked, latest is null ? null : new JsonObject
        {
            ["author"] = (string?)latest["author"], ["created"] = (string?)latest["created"], ["text"] = (string?)latest["text"],
        });
    }

    /// <summary>The ticket in its own tracker (<see cref="Trackers.Url"/>).</summary>
    public static string? Url(string? source, string? site, string key) => Trackers.Url(source, site, key);

    /// <summary>KAVR-2 before KAVR-10: the project, then the number.</summary>
    static int CompareKeys(string a, string b)
    {
        int Num(string k) => int.TryParse(k[(k.LastIndexOf('-') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue;
        var p = string.CompareOrdinal(a[..Math.Max(0, a.LastIndexOf('-'))], b[..Math.Max(0, b.LastIndexOf('-'))]);
        return p != 0 ? p : Num(a) != Num(b) ? Num(a).CompareTo(Num(b)) : string.CompareOrdinal(a, b);
    }
}
