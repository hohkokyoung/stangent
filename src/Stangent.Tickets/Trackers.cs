using Stangent.Core;
using Stangent.Tickets.Jira;
using Stangent.Tickets.Secrets;
using Stangent.Tickets.YouTrack;

namespace Stangent.Tickets;

/// <summary>Jira through Atlassian's MCP server (D73, D82). Opens the connection on first use, so code paths that never
/// reach Jira never sign in.</summary>
public sealed class JiraTracker(StangentConfig.TicketsConfig settings, Func<CancellationToken, Task<IJiraTools>> connect, IRawSink? sink)
    : IIssueTracker
{
    IJiraTools? connection;
    public string Source => "jira";
    public bool Replaying => false;
    string Site => settings.Site ?? throw new StangentException("no_jira_site", "Set tickets.site in stangent.yaml (e.g. acme.atlassian.net).", ExitCodes.Usage);

    async Task<IJiraTools> Connect(CancellationToken ct) => connection ??= await connect(ct);

    public async Task<Ticket> GetAsync(string key, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, key);
        var c = await Connect(ct);
        var issue = Raw(key, JiraParser.IssueTool, await c.CallAsync(JiraParser.IssueTool, new Dictionary<string, object?>
        {
            ["cloudId"] = Site, ["issueIdOrKey"] = key, ["view"] = "full", ["responseContentFormat"] = "markdown",
        }, ct));
        var pages = new List<RawResult>();
        var (total, embedded) = JiraParser.CommentCounts(issue);
        for (var start = 0; total > embedded; )
        {
            var page = Raw(key, $"{JiraParser.CommentsOperation}-{start}", await c.CallAsync("executeRead", new Dictionary<string, object?>
            {
                ["cloudId"] = Site, ["name"] = JiraParser.CommentsOperation,
                ["inputs"] = new Dictionary<string, object?>
                {
                    ["cloudId"] = Site, ["issueIdOrKey"] = key, ["startAt"] = start, ["maxResults"] = 100,
                    ["orderBy"] = "created", ["responseContentFormat"] = "markdown",
                },
            }, ct));
            pages.Add(page);
            if (JiraParser.IsLastPage(page) || pages.Count >= 50) break;
            start += 100;
        }
        return JiraParser.Parse(issue, pages);
    }

    RawResult Raw(string key, string name, ToolResult result)
    {
        var raw = RawResult.From(name, result.Raw);
        sink?.Save(key, raw);
        return raw;
    }

    public async Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default)
    {
        var d = await (await Connect(ct)).DownloadAttachmentAsync(Site, attachment.Id, destination, ct);
        return new SavedFile(d.Path, d.Bytes, d.Hash);
    }

    public async Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, key);
        var r = await (await Connect(ct)).CallAsync("addOrEditJiraIssueComment", new Dictionary<string, object?>
        {
            ["cloudId"] = Site, ["issueIdOrKey"] = key, ["commentBody"] = markdown, ["contentFormat"] = "markdown",
        }, ct);
        var id = (string?)JiraParser.Payload(RawResult.From("addOrEditJiraIssueComment", r.Raw))["data"]?["commentId"]
            ?? throw new StangentException("jira_unexpected_output", "addOrEditJiraIssueComment returned no data.commentId; check the ticket before posting again.");
        return new PostedComment(key, id);
    }

    /// <summary>D796: called as the benchmark's copy of Sonarr's issues was made (D77). A write, so never tried twice.</summary>
    public async Task<string> CreateAsync(NewTicket ticket, CancellationToken ct = default)
    {
        var r = await (await Connect(ct)).CallAsync("createJiraIssue", new Dictionary<string, object?>
        {
            ["cloudId"] = Site, ["projectKey"] = ticket.Project, ["issueType"] = ticket.Type, ["summary"] = ticket.Summary, ["description"] = ticket.Description,
        }, ct);
        return (string?)JiraParser.Payload(RawResult.From("createJiraIssue", r.Raw))["data"]?["key"]
            ?? throw new StangentException("jira_unexpected_output", $"createJiraIssue returned no data.key; look in {ticket.Project} before creating it again.");
    }

    public const string TransitionsOperation = "getTransitionsForJiraIssue";
    public const string TransitionOperation = "transitionJiraIssue";

    /// <summary>D624, D637 (6): the moves from where the ticket is, by Atlassian's <c>getTransitionsForJiraIssue</c>, called
    /// directly when the server lists it, else through its read catalog tool.</summary>
    public async Task<IReadOnlyList<TicketTransition>> TransitionsAsync(string key, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, key);
        var c = await Connect(ct);
        var names = await c.ToolNamesAsync(ct);
        var r = names.Contains(TransitionsOperation)
            ? await c.CallAsync(TransitionsOperation, new Dictionary<string, object?> { ["cloudId"] = Site, ["issueIdOrKey"] = key }, ct)
            : await c.CallAsync("executeRead", new Dictionary<string, object?>
            {
                // As the comments read does, which works live: cloudId beside the name and inside the inputs.
                ["cloudId"] = Site, ["name"] = TransitionsOperation, ["inputs"] = new Dictionary<string, object?> { ["cloudId"] = Site, ["issueIdOrKey"] = key },
            }, ct);
        var payload = JiraParser.Payload(RawResult.From(TransitionsOperation, r.Raw));
        var list = (payload["data"]?["transitions"] ?? payload["transitions"]) as System.Text.Json.Nodes.JsonArray
            ?? throw new StangentException("jira_unexpected_output", $"{TransitionsOperation} for {key} returned no transitions list.");
        return [.. list.OfType<System.Text.Json.Nodes.JsonObject>().Select(t => new TicketTransition(
            (string?)t["id"] ?? "", (string?)t["name"] ?? "", (string?)t["to"]?["name"] ?? ""))
            .Where(t => t.Id.Length > 0)];
    }

    /// <summary>D624 (4): one move under the person's login, by <c>transitionJiraIssue</c>, directly when listed, else through
    /// the catalog's write tool (<c>executeWrite</c>, or <c>execute</c> where the client has one). Tried once.</summary>
    public async Task TransitionAsync(string key, string transitionId, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, key);
        var c = await Connect(ct);
        var names = await c.ToolNamesAsync(ct);
        var transition = new Dictionary<string, object?> { ["id"] = transitionId };
        if (names.Contains(TransitionOperation))
            await c.CallAsync(TransitionOperation, new Dictionary<string, object?> { ["cloudId"] = Site, ["issueIdOrKey"] = key, ["transition"] = transition }, ct);
        else
            await c.CallAsync(names.Contains("execute") && !names.Contains("executeWrite") ? "execute" : "executeWrite", new Dictionary<string, object?>
            {
                ["cloudId"] = Site, ["name"] = TransitionOperation, ["inputs"] = new Dictionary<string, object?> { ["cloudId"] = Site, ["issueIdOrKey"] = key, ["transition"] = transition },
            }, ct);
    }

    public ValueTask DisposeAsync() => connection?.DisposeAsync() ?? ValueTask.CompletedTask;
}

/// <summary>YouTrack through its REST API (D642), under the person's own permanent token. Opens the client on first use,
/// so code paths that never reach YouTrack never need a token.</summary>
public sealed class YouTrackTracker(StangentConfig.TicketsConfig settings, Func<IYouTrackApi> open, IRawSink? sink) : IIssueTracker
{
    IYouTrackApi? api;
    public string Source => "youtrack";
    public bool Replaying => false;
    public bool ExactMoves => false;
    StangentConfig.YouTrackConfig Names => settings.Youtrack;

    IYouTrackApi Api => api ??= open();

    public async Task<Ticket> GetAsync(string key, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, key);
        var issue = Raw(key, YouTrackParser.IssueName, await Api.GetAsync(YouTrackParser.IssuePath(key), ct));
        var pages = new List<RawResult>();
        for (var skip = 0; ; skip += YouTrackParser.PageSize)
        {
            var page = Raw(key, $"{YouTrackParser.CommentsName}-{skip}", await Api.GetAsync(YouTrackParser.CommentsPath(key, skip), ct));
            pages.Add(page);
            if (YouTrackParser.IsLastPage(page) || pages.Count >= 50) break;
        }
        return YouTrackParser.Parse(issue, pages, Names);
    }

    RawResult Raw(string key, string name, System.Text.Json.Nodes.JsonNode json)
    {
        var raw = RawResult.From(name, json);
        sink?.Save(key, raw);
        return raw;
    }

    /// <summary>The attachment's signed URL is read fresh, then fetched from the site's own origin only.</summary>
    public async Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, ticket.Key);
        var list = await Api.GetAsync($"issues/{Uri.EscapeDataString(ticket.Key)}/attachments?fields=id,url", ct) as System.Text.Json.Nodes.JsonArray
            ?? throw YouTrackParser.Unexpected("attachments", $"{ticket.Key}'s attachments aren't a JSON list");
        var url = list.OfType<System.Text.Json.Nodes.JsonObject>().FirstOrDefault(a => (string?)a["id"] == attachment.Id)?["url"]?.GetValue<string>()
            ?? throw new StangentException("not_found", $"Attachment {attachment.Id} ({attachment.FileName}) is no longer on {ticket.Key}.", ExitCodes.NotFound);
        return await Api.DownloadAsync(url, destination, ct);
    }

    public async Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, key);
        var r = await Api.PostAsync($"issues/{Uri.EscapeDataString(key)}/comments?fields=id", new() { ["text"] = markdown, ["usesMarkdown"] = true }, ct);
        var id = (string?)r?["id"]
            ?? throw new StangentException("youtrack_unexpected_output", $"Posting to {key} returned no comment id; check the ticket before posting again.");
        return new PostedComment(key, id);
    }

    /// <summary>D796: a new issue names its project by YouTrack's own id, read first from the project's short name; its type goes in the field
    /// <c>tickets.youtrack.typeField</c> names.</summary>
    public async Task<string> CreateAsync(NewTicket ticket, CancellationToken ct = default)
    {
        string? project = null;
        for (var skip = 0; project is null; skip += 100)
        {
            var list = await Api.GetAsync($"admin/projects?fields=id,shortName&$skip={skip}&$top=100", ct) as System.Text.Json.Nodes.JsonArray ?? throw YouTrackParser.Unexpected("projects", "the projects aren't a JSON list");
            project = (string?)list.OfType<System.Text.Json.Nodes.JsonObject>().FirstOrDefault(p => (string?)p["shortName"] == ticket.Project)?["id"];
            if (project is null && list.Count < 100) throw new StangentException("not_found", $"YouTrack shows you no project {ticket.Project} (the first of tickets.projects).", ExitCodes.NotFound);
        }
        var r = await Api.PostAsync("issues?fields=idReadable", new()
        {
            ["project"] = new System.Text.Json.Nodes.JsonObject { ["id"] = project }, ["summary"] = ticket.Summary, ["description"] = ticket.Description, ["usesMarkdown"] = true,
            ["customFields"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject
            {
                ["name"] = Names.TypeField, ["$type"] = "SingleEnumIssueCustomField", ["value"] = new System.Text.Json.Nodes.JsonObject { ["name"] = ticket.Type },
            }),
        }, ct);
        return (string?)r?["idReadable"]
            ?? throw new StangentException("youtrack_unexpected_output", $"Creating the issue returned no id; look in {ticket.Project} before creating it again.");
    }

    /// <summary>D642 (6): YouTrack has no list of named moves. The moves offered are the State field's values, archived
    /// ones left out, other than the current one; each move's id is the value itself.</summary>
    public async Task<IReadOnlyList<TicketTransition>> TransitionsAsync(string key, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, key);
        // Only the State field's values are asked for (customFields=…), not every field's whole bundle.
        var issue = await Api.GetAsync($"issues/{Uri.EscapeDataString(key)}?fields=customFields(name,value(name),projectCustomField(bundle(values(name,archived))))" +
            $"&customFields={Uri.EscapeDataString(Names.StateField)}", ct);
        var state = (issue["customFields"] as System.Text.Json.Nodes.JsonArray ?? []).OfType<System.Text.Json.Nodes.JsonObject>()
            .FirstOrDefault(f => (string?)f["name"] == Names.StateField)
            ?? throw new StangentException("youtrack_unexpected_output", $"{key} has no '{Names.StateField}' field (tickets.youtrack.stateField).");
        var now = (string?)state["value"]?["name"];
        var values = state["projectCustomField"]?["bundle"]?["values"] as System.Text.Json.Nodes.JsonArray
            ?? throw new StangentException("youtrack_unexpected_output", $"{key}'s '{Names.StateField}' field lists no values.");
        return [.. values.OfType<System.Text.Json.Nodes.JsonObject>()
            .Where(v => (bool?)v["archived"] != true && (string?)v["name"] is { Length: > 0 } n && !string.Equals(n, now, StringComparison.Ordinal))
            .Select(v => (string)v["name"]!).Distinct(StringComparer.Ordinal).Select(n => new TicketTransition(n, n, n))];
    }

    /// <summary>D642 (6): one move, by setting the State field to the value under the person's token, the field sent with
    /// the type YouTrack gives it. Not a command: a typed command's words are parsed, and `{In Progress}` in braces is
    /// search syntax a command refuses (found live). YouTrack's workflow rules refuse a move they don't allow; that refusal
    /// is the error. Sent once.</summary>
    public async Task TransitionAsync(string key, string transitionId, CancellationToken ct = default)
    {
        Trackers.CheckProject(settings, key);
        var issue = await Api.GetAsync($"issues/{Uri.EscapeDataString(key)}?fields=customFields(name)&customFields={Uri.EscapeDataString(Names.StateField)}", ct);
        var type = (issue["customFields"] as System.Text.Json.Nodes.JsonArray ?? []).OfType<System.Text.Json.Nodes.JsonObject>()
            .FirstOrDefault(f => (string?)f["name"] == Names.StateField)?["$type"]?.GetValue<string>()
            ?? throw new StangentException("youtrack_unexpected_output", $"{key} has no '{Names.StateField}' field (tickets.youtrack.stateField).");
        await Api.PostAsync($"issues/{Uri.EscapeDataString(key)}?fields=id", new()
        {
            ["customFields"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject
            {
                ["name"] = Names.StateField, ["$type"] = type, ["value"] = new System.Text.Json.Nodes.JsonObject { ["name"] = transitionId },
            }),
        }, ct);
    }

    public ValueTask DisposeAsync()
    {
        api?.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Tickets from saved results (D77): Atlassian MCP results or YouTrack REST answers (D642), whichever the ticket's
/// folder holds: <c>&lt;dir&gt;/&lt;KEY&gt;/raw/*.json</c> and <c>&lt;dir&gt;/&lt;KEY&gt;/attachments/&lt;id&gt;/&lt;file&gt;</c>,
/// the layout a live pull leaves in <c>.stangent/tickets/</c>. Read only: posting is refused.
/// </summary>
public sealed class ReplayTracker(string dir, IRawSink? sink = null, StangentConfig.YouTrackConfig? youtrack = null) : IIssueTracker
{
    /// <summary>The tracker the last ticket read was saved from: <c>jira</c> until a YouTrack one is read.</summary>
    public string Source { get; private set; } = "jira";
    public bool Replaying => true;

    public Task<Ticket> GetAsync(string key, CancellationToken ct = default)
    {
        var raw = Path.Combine(dir, TicketKeys.Check(key), "raw");
        var issuePath = Path.Combine(raw, JiraParser.IssueTool + ".json");
        if (!File.Exists(issuePath) && File.Exists(Path.Combine(raw, YouTrackParser.IssueName + ".json")))
            return Task.FromResult(YouTrackTicket(key, raw));
        if (!File.Exists(issuePath))
            throw new StangentException("not_found", $"No saved result for {key} in {dir} (expected {key}/raw/{JiraParser.IssueTool}.json, or {YouTrackParser.IssueName}.json).", ExitCodes.NotFound);
        Source = "jira";
        var issue = Load(issuePath);
        // As the live backend does: comment pages only when the issue doesn't embed every comment.
        var (total, embedded) = JiraParser.CommentCounts(issue);
        var pages = total <= embedded ? [] : Directory.EnumerateFiles(raw, JiraParser.CommentsOperation + "-*.json")
            .Select(p => (Start: int.TryParse(Path.GetFileNameWithoutExtension(p).Split('-')[^1], out var s) ? s : -1, Path: p))
            .Where(p => p.Start >= 0).OrderBy(p => p.Start).Select(p => Load(p.Path)).ToList();
        foreach (var r in pages.Prepend(issue)) sink?.Save(key, r);
        return Task.FromResult(JiraParser.Parse(issue, pages));
    }

    Ticket YouTrackTicket(string key, string raw)
    {
        Source = "youtrack";
        var issue = Load(Path.Combine(raw, YouTrackParser.IssueName + ".json"));
        var pages = Directory.EnumerateFiles(raw, YouTrackParser.CommentsName + "-*.json")
            .Select(p => (Skip: int.TryParse(Path.GetFileNameWithoutExtension(p).Split('-')[^1], out var s) ? s : -1, Path: p))
            .Where(p => p.Skip >= 0).OrderBy(p => p.Skip).Select(p => Load(p.Path)).ToList();
        foreach (var r in pages.Prepend(issue)) sink?.Save(key, r);
        return YouTrackParser.Parse(issue, pages, youtrack ?? new());
    }

    /// <summary>The saved file is re-read and stored as canonical JSON, so its hash is the same as when it was first read.</summary>
    static RawResult Load(string path) =>
        RawResult.From(Path.GetFileNameWithoutExtension(path), System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!);

    public async Task<SavedFile> DownloadAsync(Ticket ticket, TicketAttachment attachment, string destination, CancellationToken ct = default)
    {
        var folder = Path.Combine(dir, ticket.Key, "attachments", attachment.Id);
        var source = Directory.Exists(folder) ? Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal).FirstOrDefault() : null;
        if (source is null)
            throw new StangentException("not_found", $"Attachment {attachment.Id} ({attachment.FileName}) of {ticket.Key} wasn't saved in {dir}.", ExitCodes.NotFound);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        if (Path.GetFullPath(source) != Path.GetFullPath(destination)) File.Copy(source, destination, overwrite: true);
        var bytes = await File.ReadAllBytesAsync(destination, ct);
        return new SavedFile(destination, bytes.LongLength, Trackers.Hash(bytes));
    }

    public Task<PostedComment> PostCommentAsync(string key, string markdown, CancellationToken ct = default) =>
        throw new StangentException("replay_read_only", "Tickets come from saved results (tickets.replay), which can't be posted to.", ExitCodes.Usage);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public static class Trackers
{
    /// <summary>D654: the tracker's name in messages, from <see cref="IIssueTracker.Source"/>.</summary>
    public static string Name(string source) => source switch { "youtrack" => "YouTrack", "jira" => "Jira", _ => "the ticket tracker" };

    /// <summary>The ticket in its own tracker, for "Open in Jira": Jira's <c>/browse/KEY</c>, YouTrack's <c>/issue/KEY</c>.
    /// None when the pull recorded no site, or the site is a replay's made-up address.</summary>
    public static string? Url(string? source, string? site, string key)
    {
        if (string.IsNullOrWhiteSpace(site) || site.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase)) return null;
        var host = site.Contains("://", StringComparison.Ordinal) ? site.TrimEnd('/') : "https://" + site.TrimEnd('/');
        return source == "youtrack" ? $"{host}/issue/{Uri.EscapeDataString(key)}" : $"{host}/browse/{Uri.EscapeDataString(key)}";
    }

    /// <summary>The tracker <c>stangent.yaml</c> asks for: the replay folder when <c>tickets.replay</c> is set (or
    /// <c>adapters.tickets: file</c>), YouTrack with <c>adapters.tickets: youtrack</c> (D642), otherwise Jira.</summary>
    public static IIssueTracker Open(StangentRepo repo, ISecretStore secrets, TextWriter log, IRawSink? sink)
    {
        var t = repo.Config.Tickets;
        var adapter = repo.Config.Adapters.Tickets ?? (t.Replay is null ? "jira" : "file");
        switch (adapter)
        {
            case "file":
                if (t.Replay is null) throw new StangentException("no_replay_dir", "adapters.tickets is file: set tickets.replay to the folder of saved results.", ExitCodes.Usage);
                return new ReplayTracker(Path.GetFullPath(Path.Combine(repo.Root, t.Replay)), sink, t.Youtrack);
            case "youtrack":
                var site = YouTrackSite.Parse(t.Site);
                return new YouTrackTracker(t, () => YouTrackClient.Open(site, secrets), sink);
            case "jira":
                var options = ConnectionOptions(t);
                return new JiraTracker(t, async ct => await JiraConnection.OpenAsync(options, secrets, log, ct), sink);
            default:
                throw new StangentException("unknown_adapter", $"adapters.tickets: '{adapter}' isn't one stangent has (jira, youtrack, file).", ExitCodes.Usage);
        }
    }

    public static JiraConnectionOptions ConnectionOptions(StangentConfig.TicketsConfig t) => new()
    {
        Endpoint = new Uri(t.Endpoint),
        Auth = t.Auth.Equals("apiToken", StringComparison.OrdinalIgnoreCase) ? JiraAuth.ApiToken : JiraAuth.OAuth,
        Email = t.Email,
    };

    /// <summary>With <c>tickets.projects</c> set, keys from other projects are refused (no reading or posting elsewhere by mistake).</summary>
    public static void CheckProject(StangentConfig.TicketsConfig t, string key)
    {
        TicketKeys.Check(key);
        var project = key[..key.LastIndexOf('-')];
        if (t.Projects.Count > 0 && !t.Projects.Contains(project, StringComparer.Ordinal))
            throw new StangentException("other_project", $"{key} isn't in tickets.projects ({string.Join(", ", t.Projects)}).", ExitCodes.Usage);
    }

    public static string Hash(byte[] bytes) => "sha256:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
}
