using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Spec.Tests;
using Stangent.Tickets.Fix;

namespace Stangent.Tickets.EdgeCases;

/// <summary>
/// D636, D794: a known edge case as a ticket of its own, with no Jira or YouTrack behind it, so bug proof and the fix loop take it as
/// they take any bug: its words are the bug, the PM's note is what should happen, the code it cites is where to start. Read from
/// <c>specs/tests/</c> by its key (<see cref="TestPages.EdgeCaseKey"/>); nothing can be posted to it.
/// </summary>
public sealed class EdgeCaseTracker(StangentRepo repo) : IIssueTracker
{
    public const string Name = "stangent";
    public string Source => Name;
    public bool Replaying => false;

    public Task<Ticket> GetAsync(string key, CancellationToken ct = default)
    {
        var c = EdgeCaseTickets.Find(repo.Root, key);
        return Task.FromResult(new Ticket
        {
            Key = key, Id = key, Type = EdgeCaseTickets.TypeOf(repo), Status = "Open", Summary = EdgeCaseTickets.Summary(c), Description = EdgeCaseTickets.Words(c, code: true),
            DescriptionFormat = "markdown", Priority = c.Call,
        });
    }

    public Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default) =>
        throw new StangentException("not_found", $"{ticket.Key} is an edge case from the dashboard: it has no attachments.", ExitCodes.NotFound);

    public Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default) =>
        throw new StangentException("no_tracker", $"{key} is an edge case from the dashboard, on no tracker: there is nowhere to post to.", ExitCodes.Usage);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public static class EdgeCaseTickets
{
    public static bool Is(string? key) => key?.StartsWith(TestPages.EdgeCaseProject + "-", StringComparison.Ordinal) == true;

    /// <summary>The case a key names. Refused until the PM's answer is committed: who said it matters comes from git, as for every answer.</summary>
    public static TestPages.KnownCase Find(string root, string key)
    {
        var found = TestPages.Known(root).Where(c => c.Key == key).ToList();
        if (found.Count == 0)
            throw new StangentException("not_found", $"{key} isn't a known edge case here: the app may handle it now, or its answer changed. `stangent tests map --of <feature>` lists them.", ExitCodes.NotFound);
        if (found.Count > 1)
            throw new StangentException("ambiguous", $"{key} names {found.Count} edge cases ({string.Join(", ", found.Select(c => c.Number))}) (a stangent bug).", ExitCodes.Failed);
        if (!found[0].Saved)
            throw new StangentException("not_saved", $"The answer on {key} isn't saved yet: press Save on the dashboard (or commit {TestPages.Folder}/{TestPages.AnswersName}) first.", ExitCodes.Usage);
        return found[0];
    }

    public static string TypeOf(StangentRepo repo) => repo.Config.Tickets.BugTypes.FirstOrDefault() ?? "Bug";
    public static string Summary(TestPages.KnownCase c) => $"{c.Behaviour.TrimEnd('.')}: {c.Name}";

    /// <summary>The ticket's words. <paramref name="code"/> false leaves out every line about the code, for a tracker a client reads (<c>tickets.tone: client</c>).</summary>
    public static string Words(TestPages.KnownCase c, bool code)
    {
        var why = code && c.Why is { Length: > 0 } w ? $" Why: {w}" : "";
        var where = code ? $"\n\n### Where in the code\n\n{string.Join("\n", c.Lines.Select(l => $"- `{l.At}`: `{l.Quote.ReplaceLineEndings(" ").Trim()}`"))}" : "";
        return $"""
            An edge case of "{c.Behaviour.TrimEnd('.')}" ({c.Place}) that the app doesn't handle. An AI found it by reading the code; the product manager called it {c.Call}.

            ### Actual result

            {c.Name}. {c.Text}{why}

            ### Expected result

            {(c.Note is { Length: > 0 } note ? note : "The app handles this case: what is described above can't happen. The product manager gave no other words.")}{where}
            """.ReplaceLineEndings("\n");
    }

    /// <summary>D796: which ticket each edge case became, committed, so nobody creates a second one: <c>{"EDGECASE-…": {"ticket": "PROJ-12", "by": …, "at": …}}</c>.</summary>
    public const string TicketsFile = TestPages.Folder + "/tickets.json";

    static JsonObject Created(string root) => PageRun.LoadJson(Path.Combine(root, TicketsFile)) as JsonObject ?? [];
    public static string? TicketOf(string root, string key) => (string?)Created(root)[key]?["ticket"];

    /// <summary>The edge case a tracker's ticket was made from, else null.</summary>
    public static string? CaseOf(string root, string ticket) => Created(root).FirstOrDefault(kv => (string?)kv.Value?["ticket"] == ticket).Key;

    /// <summary>The project keeps its tickets in a tracker, so its edge cases go there too.</summary>
    public static bool HasTracker(StangentRepo repo) => repo.Config.Tickets.Site is { Length: > 0 };

    /// <summary>D796: the edge case as a ticket in the project's own tracker, in the first of <c>tickets.projects</c>, under the person's own login. Once only.</summary>
    public static async Task<JsonObject> CreateAsync(StangentRepo repo, IIssueTracker tracker, string key, string who, CancellationToken ct = default)
    {
        var c = Find(repo.Root, key);
        var created = Created(repo.Root);
        if (TicketOf(repo.Root, key) is { } has) throw new StangentException("already_created", $"{key} is {has} already, created by {(string?)created[key]?["by"]}.", ExitCodes.Usage);
        var settings = repo.Config.Tickets;
        var project = settings.Projects.FirstOrDefault()
            ?? throw new StangentException("no_project", "Say which project new tickets go in: put its key first in tickets.projects in stangent.yaml.", ExitCodes.Usage);
        var words = Words(c, code: !settings.Tone.Equals("client", StringComparison.OrdinalIgnoreCase));
        var ticket = TicketKeys.Check(await tracker.CreateAsync(new NewTicket(project, TypeOf(repo), Summary(c), words), ct));
        created[key] = new JsonObject { ["ticket"] = ticket, ["by"] = who, ["at"] = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
        Quotes.WriteAtomic(Path.Combine(repo.Root, TicketsFile), CanonicalJson.Serialize(created));
        PostedLog.Add(repo.Root, tracker.Source, ticket, "created", ticket, who, words, new JsonObject { ["edgeCase"] = key });
        return new JsonObject
        {
            ["key"] = key, ["ticket"] = ticket, ["file"] = TicketsFile,
            ["summary"] = $"Created {ticket} in {Trackers.Name(tracker.Source)}. Commit {TicketsFile}, so nobody creates it again.",
        };
    }

    /// <summary>What a fix runs on, for <c>fix-run.sh</c>: the ticket an edge case became, or the edge case itself where the project has no tracker;
    /// null for any other ticket. Refused while the project's tracker has no ticket for it.</summary>
    public static string? FixKey(StangentRepo repo, string key)
    {
        if (!Is(key)) return CaseOf(repo.Root, key) is null ? null : key;
        if (TicketOf(repo.Root, key) is { } ticket) return ticket;
        Find(repo.Root, key);
        return !HasTracker(repo) ? key
            : throw new StangentException("no_ticket", $"{key} has no ticket yet: press Create ticket beside it on the dashboard's Tests tab, or run `stangent ticket create {key}`.", ExitCodes.Usage);
    }

    /// <summary><c>ticket pull EDGECASE-…</c>: the ticket, and the code its lines sit in as starting points, so no AI searches for what is known.</summary>
    public static async Task<JsonObject> PullAsync(StangentRepo repo, string key, string who, CancellationToken ct = default)
    {
        await using var tracker = new EdgeCaseTracker(repo);
        var pulled = await TicketPull.RunAsync(repo, tracker, key, ct);
        AddStarts(repo, key, key, who);
        return pulled;
    }

    /// <summary>The methods the case's cited lines are in, as the ticket's starting points, once each; a case no longer known adds none.</summary>
    public static void AddStarts(StangentRepo repo, string key, string edgeCase, string who)
    {
        if (TestPages.Known(repo.Root).FirstOrDefault(c => c.Key == edgeCase) is not { } found) return;
        var context = TicketContext.Load(repo);
        var known = ((PageRun.LoadJson(new TicketPaths(repo.Root, key).PointsJson) as JsonObject)?["changes"] as JsonArray ?? []).Select(c => (string?)c?["id"]).ToHashSet(StringComparer.Ordinal);
        var starts = found.Lines.Select(l => Start(repo.Root, context, l)).OfType<string>().Distinct(StringComparer.Ordinal).Where(s => !known.Contains(s)).ToList();
        TicketPoints.Update(repo, context, key, starts, [], who);
    }

    /// <summary>The smallest method or member holding a cited line (by its quote, wherever it moved to in its file), else the file; null when the file is gone.</summary>
    static string? Start(string root, TicketContext context, TestWords.Looked cited)
    {
        var file = TruthList.FileOf(cited.At);
        if (TicketPoints.RepoFile(root, file) is not { } path) return null;
        var lines = File.ReadAllLines(Path.Combine(root, path));
        var was = int.TryParse(new string([.. cited.At[file.Length..].TrimStart(':').TakeWhile(char.IsDigit)]), out var n) ? n : 1;
        var quote = cited.Quote.Split('\n')[0].Trim();
        var at = Enumerable.Range(1, lines.Length).Where(i => quote.Length > 0 && lines[i - 1].Contains(quote, StringComparison.Ordinal)).OrderBy(i => Math.Abs(i - was)).FirstOrDefault(was);
        var node = context.Analyzer.InFile(path).Where(x => x.Line > 0 && x.Line <= at && at <= x.EndLine && x.Kind is not (NodeKind.Type or NodeKind.File or NodeKind.Project))
            .MinBy(x => x.EndLine - x.Line);
        return node?.Id ?? path;
    }

    /// <summary>D636 (5): the known edge cases on the flows a ticket's own code is on, for its bundle.</summary>
    public static JsonArray On(string root, string key, IReadOnlySet<string> flows)
    {
        if (flows.Count == 0) return [];
        var own = CaseOf(root, key);
        return new JsonArray([.. TestPages.Known(root).Where(c => c.Saved && c.Key != key && c.Key != own && flows.Contains(c.Flow)).Select(c => (JsonNode)new JsonObject
        {
            ["key"] = c.Key, ["call"] = c.Call, ["behaviour"] = c.Behaviour, ["name"] = c.Name, ["text"] = c.Text, ["note"] = c.Note, ["stale"] = c.Stale,
            ["lines"] = new JsonArray([.. c.Lines.Select(l => (JsonNode)l.At)]),
        })]);
    }

    /// <summary>D797: the Tests tab's data (<see cref="TestPages.Overview"/>) with, on each known edge case, its key, its ticket, the tickets pulled on
    /// this machine whose code it is in, and its fix here, if one was tried. One whose behaviour's code changed since is no longer among
    /// the proposed ones, so it is put back here, marked stale, until its behaviour is worded again.</summary>
    public static JsonObject Annotate(StangentRepo repo, JsonObject tests)
    {
        var root = repo.Root;
        var settings = repo.Config.Tickets;
        var source = repo.Config.Adapters.Tickets ?? "jira";
        // Where a new ticket goes; null where the project has no tracker, and its edge cases are fixed by their own key.
        tests["tracker"] = HasTracker(repo) ? Trackers.Name(source) : null;
        var known = TestPages.Known(root);
        if (known.Count == 0) return tests;
        var foundBy = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var dir = TicketPaths.TicketsDir(root);
        if (Directory.Exists(dir))
            foreach (var folder in Directory.GetDirectories(dir).Order(StringComparer.Ordinal))
            {
                var ticket = Path.GetFileName(folder);
                var file = Path.Combine(folder, "bundle.json");
                if (Is(ticket) || !File.Exists(file) || PageRun.LoadJson(file) is not JsonObject bundle) continue;
                foreach (var c in (bundle["knownCases"] as JsonArray ?? []).OfType<JsonObject>())
                    if ((string?)c["key"] is { } k) (foundBy.TryGetValue(k, out var list) ? list : foundBy[k] = []).Add(ticket);
            }
        var behaviours = tests["areas"]!.AsArray().SelectMany(a => a!["behaviours"]!.AsArray()).OfType<JsonObject>().ToDictionary(b => (string)b["id"]!, StringComparer.Ordinal);
        foreach (var c in known)
        {
            if (!behaviours.TryGetValue(c.Flow, out var b) || b["cases"] is not JsonArray cases) continue;
            if (cases.OfType<JsonObject>().FirstOrDefault(x => (string?)x["number"] == c.Number) is not { } row)
                cases.Add((JsonNode)(row = new JsonObject
                {
                    ["saved"] = c.Saved, ["number"] = c.Number, ["name"] = c.Name, ["text"] = c.Text, ["answer"] = c.Call, ["note"] = c.Note,
                    ["own"] = c.CaseKey.Contains(" X", StringComparison.Ordinal), ["stale"] = true, ["weight"] = null, ["weightWhy"] = null, ["weightBy"] = null,
                }));
            var ticket = TicketOf(root, c.Key);
            row["key"] = c.Key;
            row["ticket"] = ticket;
            row["url"] = ticket is null ? null : Trackers.Url(source, settings.Site, ticket);
            row["tickets"] = new JsonArray([.. foundBy.GetValueOrDefault(c.Key, []).Select(t => (JsonNode)t)]);
            row["fix"] = PageRun.LoadJson(new FixPaths(root, ticket ?? c.Key).State) is JsonObject fix
                ? new JsonObject { ["branch"] = (string?)fix["branch"], ["stop"] = (string?)fix["stop"]?["reason"] } : null;
        }
        return tests;
    }
}
