using System.Text.Json.Nodes;
using Stangent.Core;

namespace Stangent.Tickets.Release;

/// <summary>
/// D624, D637 (6): after a passed deploy, the ticket tracker (Jira or YouTrack, D642) hears about the release. <c>release tickets</c>
/// (D654; <c>release jira</c> is its old name) shows the list (each released ticket's comment and status move, each held-back
/// ticket's comment) and saves it; <c>release tickets --post</c> posts exactly that
/// list under the person's own login, then records it in the release record so nothing is posted twice. A deploy that didn't
/// pass shows nothing to post.
/// </summary>
public static class ReleaseJira
{
    static readonly StringComparer O = StringComparer.Ordinal;

    public static JsonObject Show(StangentRepo repo, ICodeHost host, IIssueTracker tracker, string branch, string? target)
    {
        var (_, path, record) = Locate(repo.Root, host, branch, target);
        if (record["jira"] is JsonObject told) return Told(record, path, told);
        Gate(record, path);
        var items = List(repo, record, tracker);
        var name = Trackers.Name(tracker.Source);
        var file = SavedPath(repo.Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, CanonicalJson.Serialize(new JsonObject { ["record"] = path, ["items"] = items.DeepClone(), ["hash"] = Hash(items) }));
        var targetFlag = target is null ? "" : $" --to {target}";
        return new JsonObject
        {
            ["record"] = path, ["target"] = (string?)record["target"]!["ref"], ["deploy"] = record["deploy"]!.DeepClone(), ["items"] = items,
            ["next"] = $"stangent release tickets --branch {branch}{targetFlag} --post",
            ["summary"] = Summary(items, name) + $" Nothing is posted until you run `stangent release tickets --branch {branch}{targetFlag} --post`, which posts exactly this list under your {name} login.",
        };
    }

    public static JsonObject Post(StangentRepo repo, ICodeHost host, IIssueTracker tracker, string branch, string who, TimeProvider time, string? target = null)
    {
        var root = repo.Root;
        var (src, path, record) = Locate(root, host, branch, target);
        // A replay names its tracker only once it has read a ticket (fresh check): until then, no name.
        var name = Trackers.Name(tracker.Replaying ? "" : tracker.Source);
        if (record["jira"] is JsonObject told)
            throw new StangentException("already_posted", $"{name} was told about this release by {told["by"]} at {told["at"]}: Stangent posts once.", ExitCodes.Usage);
        Gate(record, path);
        var file = SavedPath(root, path);
        if (!File.Exists(file))
            throw new StangentException("not_shown", $"Show the list first with `stangent release tickets --branch {branch}`: --post posts only a list you have seen.", ExitCodes.Usage);
        var saved = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        // A journal in the saved list: each post is noted there the moment it is made, so a run that fails before the record is
        // written (the records branch moved) never posts the same thing again (fresh check).
        var done = saved["posted"] as JsonArray ?? [];
        saved["posted"] = done;
        var postedKeys = done.OfType<JsonObject>().Select(d => (string)d["key"]!).ToHashSet(O);
        JsonArray Left(JsonArray list) => new([.. list.OfType<JsonObject>().Where(i => !postedKeys.Contains((string)i["key"]!)).Select(i => (JsonNode)i.DeepClone())]);
        var shown = saved["items"]!.AsArray();
        if (Hash(Left(List(repo, record, tracker))) != Hash(Left(shown)))
            throw new StangentException("list_changed", "What would be posted has changed since the list was shown (a ticket moved, or the record changed): " +
                $"show it again with `stangent release tickets --branch {branch}`, read it, then post. Nothing more was posted.", ExitCodes.Usage);

        var failed = new JsonArray();
        foreach (var item in Left(shown).OfType<JsonObject>())
        {
            var key = (string)item["key"]!;
            if ((string?)item["error"] is { } readError) { failed.Add(new JsonObject { ["key"] = key, ["error"] = readError }); continue; }
            JsonObject entry;
            try
            {
                var comment = Task.Run(() => tracker.PostCommentAsync(key, (string)item["comment"]!)).GetAwaiter().GetResult();
                entry = new JsonObject { ["key"] = key, ["commentId"] = comment.CommentId, ["moved"] = null };
                // AU.7 (D699): kept as posted.
                PostedLog.Add(root, tracker.Source, key, "posted", comment.CommentId, who, (string)item["comment"]!, new JsonObject { ["release"] = branch });
                done.Add(entry);
                File.WriteAllText(file, CanonicalJson.Serialize(saved));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                failed.Add(new JsonObject { ["key"] = key, ["error"] = e.Message });
                continue;
            }
            if (item["status"] is JsonObject s && (bool)s["reachable"]! && s["transition"] is JsonObject t)
            {
                try
                {
                    Task.Run(() => tracker.TransitionAsync(key, (string)t["id"]!)).GetAwaiter().GetResult();
                    entry["moved"] = new JsonObject { ["from"] = (string?)s["from"], ["to"] = (string?)s["to"] };
                }
                catch (Exception e) when (e is not OperationCanceledException) { entry["moveError"] = e.Message; }
                File.WriteAllText(file, CanonicalJson.Serialize(saved));
            }
        }
        var posted = done;
        record["jira"] = new JsonObject { ["by"] = who, ["at"] = ReleaseHost.Stamp(time), ["posted"] = posted.DeepClone(), ["failed"] = failed.DeepClone() };
        ReleaseHost.Check(record);
        var records = ReleaseRecords.Publish(root, host, src, ReleaseRecords.Files(path, record), $"Release record: {name} told about {branch} by {who}");
        File.Delete(file);
        var moves = posted.OfType<JsonObject>().Count(p => p["moved"] is not null);
        var moveErrors = posted.OfType<JsonObject>().Where(p => p["moveError"] is not null).Select(p => $"{p["key"]}'s move: {p["moveError"]}").ToList();
        return new JsonObject
        {
            ["record"] = path, ["posted"] = posted.DeepClone(), ["failed"] = failed, ["records"] = records,
            ["summary"] = $"Posted {posted.Count} comment(s) and {moves} status move(s) under {who}'s {name} login." +
                (failed.Count > 0 ? $" {failed.Count} failed: {string.Join("; ", failed.OfType<JsonObject>().Select(f => $"{f["key"]}: {f["error"]}"))}." : "") +
                (moveErrors.Count > 0 ? $" Commented, not moved: {string.Join("; ", moveErrors)}." : ""),
        };
    }

    /// <summary>YT.3 (D653): a release already told shows what was posted, from its record: who, when, each comment and move,
    /// each failure. Nothing is read from the tracker, nothing is saved, and there is no next step: Stangent posts once.</summary>
    static JsonObject Told(JsonObject record, string path, JsonObject told)
    {
        var parts = new List<string>();
        foreach (var p in told["posted"] as JsonArray ?? [])
        {
            if (p is not JsonObject e) continue;
            var move = e["moved"] is JsonObject m ? $", {m["from"]} → {m["to"]}"
                : (string?)e["moveError"] is { } me ? $", not moved ({me})" : ", no move";
            parts.Add($"{e["key"]}: comment {e["commentId"]}{move}");
        }
        foreach (var f in told["failed"] as JsonArray ?? [])
            if (f is JsonObject e) parts.Add($"{e["key"]}: failed ({e["error"]})");
        return new JsonObject
        {
            ["record"] = path, ["target"] = (string?)record["target"]!["ref"], ["deploy"] = record["deploy"]?.DeepClone(),
            ["told"] = told.DeepClone(), ["items"] = new JsonArray(), ["next"] = null,
            ["summary"] = $"Already told by {told["by"]} at {told["at"]}: " +
                (parts.Count == 0 ? "nothing was posted." : string.Join("; ", parts) + ".") +
                " Nothing more to post: Stangent posts once, so --post is refused.",
        };
    }

    static (ReleaseRecords.Source Src, string Path, JsonObject Record) Locate(string root, ICodeHost host, string branch, string? target)
    {
        var src = ReleaseRecords.Fetch(root, host);
        var found = ReleaseRecords.All(root, src.At).Where(r => (string?)r.Record["branch"]?["name"] == branch
            && (target is null || (string?)r.Record["target"]?["ref"] == target) && (int?)r.Record["mr"]?["number"] is not null).ToList();
        return found.Count switch
        {
            1 => (src, found[0].Path, found[0].Record),
            0 => throw new StangentException("not_found", $"No opened release of {branch}{(target is null ? "" : $" into {target}")} on {ReleaseRecords.Branch}.", ExitCodes.NotFound),
            _ => throw new StangentException("usage", $"{branch} went to {string.Join(" and ", found.Select(f => f.Record["target"]!["ref"]))}: name one with --to.", ExitCodes.Usage),
        };
    }

    /// <summary>D624 (2): only after a passed deploy. A failed, running or unknown one moves nothing and shows nothing.</summary>
    static void Gate(JsonObject record, string path)
    {
        var result = (string?)record["deploy"]?["result"] ?? "unknown";
        if (result != "passed")
            throw new StangentException("deploy_not_passed", $"The deploy of {record["branch"]!["name"]} into {record["target"]!["ref"]} is {result} ({path}): " +
                "The ticket tracker hears about a release only after its deploy passed (D624). Read it with `stangent release status`.", ExitCodes.Usage);
    }

    /// <summary>The list, read from the tracker now: each released ticket's comment and move, each held-back ticket's comment.</summary>
    static JsonArray List(StangentRepo repo, JsonObject record, IIssueTracker tracker)
    {
        var target = (string)record["target"]!["ref"]!;
        var map = repo.Config.Release.TicketStatus;
        var to = map.GetValueOrDefault(target) ?? map.GetValueOrDefault(target[(target.LastIndexOf('/') + 1)..]);
        var items = new JsonArray();
        foreach (var t in record["tickets"]!.AsArray().OfType<JsonObject>())
        {
            var key = (string)t["key"]!;
            var why = (string?)t["why"];
            if ((bool)t["in"]!)
            {
                var item = new JsonObject { ["key"] = key, ["comment"] = Released(record), ["status"] = null };
                if (to is null) item["note"] = $"release.tickets.status has no status for {target}: a comment only";
                else
                {
                    try { item["status"] = Move(tracker, key, to); }
                    catch (Exception e) when (e is not OperationCanceledException) { item["error"] = $"couldn't read it in {Trackers.Name(tracker.Source)}: {e.Message}"; }
                }
                items.Add(item);
            }
            else if (why is not null && why.StartsWith("held back", StringComparison.Ordinal))
                items.Add(new JsonObject { ["key"] = key, ["comment"] = Held(record, why), ["status"] = null });
        }
        return items;
    }

    /// <summary>From where the ticket is to the mapped status: already there, one transition reaching it, or unreachable
    /// (listed, never forced through other steps, D624 (3)).</summary>
    static JsonObject Move(IIssueTracker tracker, string key, string to)
    {
        var from = Task.Run(() => tracker.GetAsync(key)).GetAwaiter().GetResult().Status;
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
            return new JsonObject { ["from"] = from, ["to"] = to, ["reachable"] = true, ["already"] = true, ["transition"] = null };
        var moves = Task.Run(() => tracker.TransitionsAsync(key)).GetAwaiter().GetResult();
        var hit = moves.FirstOrDefault(m => string.Equals(m.To, to, StringComparison.OrdinalIgnoreCase));
        var status = new JsonObject
        {
            ["from"] = from, ["to"] = to, ["reachable"] = hit is not null, ["already"] = false,
            ["transition"] = hit is null ? null : new JsonObject { ["id"] = hit.Id, ["name"] = hit.Name },
            ["offered"] = new JsonArray([.. moves.Select(m => (JsonNode)m.To).Distinct()]),
        };
        // D642 (6): YouTrack lists every status; its workflow rules decide only when the move is made.
        if (hit is not null && !tracker.ExactMoves) status["note"] = $"{tracker.Source} lists every status; its workflow may still refuse this move at --post";
        return status;
    }

    static string Mr(JsonObject record) => $"[MR !{record["mr"]!["number"]}]({record["mr"]!["url"]})";

    static string Released(JsonObject record)
    {
        var deploy = record["deploy"]!;
        var merged = (string?)record["dates"]!["merged"] is { } at ? $", merged {at}{((string?)record["mergedBy"] is { } by ? $" by {by}" : "")}" : "";
        return $"Released to `{record["target"]!["ref"]}`: {Mr(record)}, branch `{record["branch"]!["name"]}`{merged}. " +
            $"The deploy passed{((string?)deploy["url"] is { } url ? $" ([its check]({url}))" : "")}. _Posted by Stangent from the release record._";
    }

    static string Held(JsonObject record, string why)
    {
        var reason = why.StartsWith("held back: ", StringComparison.Ordinal) ? why["held back: ".Length..] : why;
        return $"Held back from the release to `{record["target"]!["ref"]}` ({Mr(record)}, branch `{record["branch"]!["name"]}`): {reason}. _Posted by Stangent from the release record._";
    }

    static string Summary(JsonArray items, string name)
    {
        var parts = new List<string>();
        foreach (var i in items.OfType<JsonObject>())
        {
            var key = (string)i["key"]!;
            if ((string?)i["error"] is { } e) { parts.Add($"{key}: {e}"); continue; }
            if (i["status"] is not JsonObject s) { parts.Add($"{key}: a comment{((string?)i["note"] is { } n ? $" ({n})" : " (held back, no move)")}"); continue; }
            parts.Add((bool)s["already"]! ? $"{key}: a comment, already {s["to"]}"
                : (bool)s["reachable"]! ? $"{key}: a comment, and {s["from"]} → {s["to"]}"
                : $"{key}: a comment; {s["to"]} is unreachable from {s["from"]} (its workflow offers {string.Join(", ", s["offered"]!.AsArray().Select(x => (string)x!))}): listed, not moved");
        }
        return parts.Count == 0 ? $"Nothing to tell {name}." : string.Join("; ", parts) + ".";
    }

    static string Hash(JsonArray items) => CanonicalJson.Hash(CanonicalJson.Serialize(items));

    static string SavedPath(string root, string recordPath) =>
        Path.Combine(root, ".stangent", "releases", "jira", recordPath.Replace('/', '-') + ".shown.json");
}
