using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets;

/// <summary>AU.3 (D697, D698): <c>stangent audit &lt;KEY&gt;</c>, a ticket's story in order from the records Stangent
/// already keeps: every pull and its version (AU.1), every run that named the ticket with its cost and any stop (the run
/// log, <c>.stangent/runs.jsonl</c>), every state change about it (proofs, steps, fix runs, drafts posted), and every earlier
/// run kept when a new one started (AU.2). Then which ticket version each proof, fix and draft used, and whether the ticket
/// changed after it. Reads only.</summary>
public static class TicketAudit
{
    public const string RunLog = ".stangent/runs.jsonl";

    public static JsonObject Build(string root, string key)
    {
        var events = new List<JsonObject>();
        JsonObject history;
        try { history = TicketHistory.Build(root, key); }
        catch (StangentException e) when (e.Code == "not_pulled") { history = new JsonObject { ["pulls"] = new JsonArray(), ["current"] = null }; }
        var current = (string?)history["current"];

        foreach (var p in history["pulls"]!.AsArray().OfType<JsonObject>())
            events.Add(Event((string)p["at"]!, "pull", $"pulled: version `{p["version"]}`" + ((bool)p["same"]! ? ", no change" : ""), new JsonObject { ["version"] = (string)p["version"]! }));

        var runs = Runs(root, key);
        foreach (var r in runs)
        {
            events.Add(Event((string)r["startedAt"]!, "run", $"{r["kind"]} run `{r["run"]}` started by {r["who"] ?? "?"}: `{r["command"]}`", new JsonObject { ["run"] = (string)r["run"]! }));
            if (r["endedAt"] is not null)
                events.Add(Event((string)r["endedAt"]!, "run", $"{r["kind"]} run `{r["run"]}` ended: {Ended(r)}", new JsonObject { ["run"] = (string)r["run"]! }));
        }

        foreach (var m in States(root, key))
            events.Add(Event((string)m["at"]!, "state", $"{m["kind"]} `{m["id"]}`: {m["from"] ?? "—"} → {m["to"]} by {m["who"]?["kind"]} {m["who"]?["name"]}: {m["reason"]}", null));

        foreach (var p in PostedLog.For(root, key))
            events.Add(Event((string)p["at"]!, "posted", $"{p["action"]} to {p["where"]} by {p["who"] ?? "?"}" + (p["id"] is null ? "" : $" (comment {p["id"]})")
                + (p["draft"] is null ? "" : $", draft {p["draft"]}") + $": \"{Clip((string?)p["text"])}\"", new JsonObject { ["run"] = p["run"]?.DeepClone() }));

        foreach (var k in Kept(root, key))
            events.Add(Event((string)k["at"]!, "kept", $"an earlier run's records kept at `{k["to"]}`" + (k["run"] is null ? "" : $" when run `{k["run"]}` started"), null));

        var ordered = events.OrderBy(e => (string)e["at"]!, StringComparer.Ordinal).ToList();
        return new JsonObject
        {
            ["key"] = key, ["current"] = current, ["pulls"] = history["pulls"]!.AsArray().Count,
            ["runs"] = new JsonArray([.. runs]), ["records"] = Records(root, key, current), ["events"] = new JsonArray([.. ordered]),
        };
    }

    static JsonObject Event(string at, string kind, string text, JsonObject? more)
    {
        var e = new JsonObject { ["at"] = at, ["kind"] = kind, ["text"] = text };
        if (more is not null) foreach (var (k, v) in more) e[k] = v?.DeepClone();
        return e;
    }

    /// <summary>The first line of a posted text, cut at 120 characters; the whole text is in <see cref="PostedLog.File"/>.</summary>
    static string Clip(string? text)
    {
        var first = (text ?? "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        return first.Length <= 120 ? first : first[..120] + "…";
    }

    static string Ended(JsonObject r)
    {
        var parts = new List<string> { $"exit {r["exit"]}", $"{r["calls"]} AI call(s), ${(double?)r["spentUsd"] ?? 0:0.00}" + (r["cap"] is { } cap ? $" of cap {cap}" : "") };
        if (r["stop"] is JsonObject stop) parts.Add($"stopped ({stop["code"]}): {stop["why"]}");
        if (r["refused"] is JsonArray { Count: > 0 } refused) parts.Add("refused or failed: " + string.Join(", ", refused.Select(x => (string?)x)));
        if (r["hookRefusals"] is JsonArray { Count: > 0 } hooks)
            parts.Add($"the read-only hook refused {hooks.Count} tool call(s): " + string.Join("; ", hooks.OfType<JsonObject>().Select(h => $"{h["tool"]} ({h["why"]})")));
        return string.Join("; ", parts);
    }

    /// <summary>The run log's runs that named <paramref name="key"/> as a word of their command, start and end joined.</summary>
    public static List<JsonObject> Runs(string root, string key)
    {
        var path = Path.Combine(root, RunLog);
        if (!File.Exists(path)) return [];
        var starts = new List<JsonObject>();
        var ends = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path))
        {
            if (Parse(line) is not JsonObject o || (string?)o["run"] is not { } id) continue;
            if ((string?)o["event"] == "start" && o["args"] is JsonArray args && args.Any(a => (string?)a == key)) starts.Add(o);
            else if ((string?)o["event"] == "end") ends[id] = o;
        }
        return [.. starts.Select(s =>
        {
            var r = new JsonObject
            {
                ["run"] = (string)s["run"]!, ["kind"] = (string?)s["kind"], ["command"] = (string?)s["command"], ["who"] = (string?)s["who"],
                ["startedAt"] = (string?)s["at"], ["cap"] = s["cap"]?.DeepClone(), ["stangent"] = (string?)s["stangent"],
            };
            if (ends.TryGetValue((string)s["run"]!, out var e))
            {
                r["endedAt"] = (string?)e["at"]; r["exit"] = e["exit"]?.DeepClone(); r["calls"] = e["calls"]?.DeepClone(); r["spentUsd"] = e["spentUsd"]?.DeepClone();
                r["stop"] = e["stop"]?.DeepClone(); r["refused"] = e["refused"]?.DeepClone(); r["hookRefusals"] = e["hookRefusals"]?.DeepClone();
                r["ticketVersion"] = (string?)e["ticketVersions"]?[key];
            }
            else r["endedAt"] = null;
            return r;
        })];
    }

    /// <summary>Every state change in .stangent/'s histories whose item id names the ticket (<c>KEY</c>, <c>KEY/…</c>,
    /// <c>fix/KEY</c>).</summary>
    static List<JsonObject> States(string root, string key)
    {
        var list = new List<JsonObject>();
        foreach (var file in StateKinds.All.Select(k => k.HistoryFile).Where(f => f.StartsWith(".stangent/", StringComparison.Ordinal)).Distinct())
        {
            var path = Path.Combine(root, file);
            if (!File.Exists(path)) continue;
            foreach (var line in File.ReadLines(path))
                if (Parse(line) is JsonObject o && (string?)o["kind"] != StateChanges.IdMoved && (string?)o["id"] is { } id && id.Split('/').Contains(key)) list.Add(o);
        }
        return list;
    }

    /// <summary>The earlier runs AU.2 kept for this ticket: its ticket, fix and feature folders.</summary>
    static List<JsonObject> Kept(string root, string key)
    {
        var path = Path.Combine(root, ".stangent", RunShelf.Folder, RunShelf.KeptLog);
        if (!File.Exists(path)) return [];
        return [.. File.ReadLines(path).Select(Parse).OfType<JsonObject>()
            .Where(o => (string?)o["from"] is { } from && from.Split('/') is [_, var k, ..] && k == key)];
    }

    /// <summary>Which ticket version each record used, and whether the ticket has changed since.</summary>
    static JsonArray Records(string root, string key, string? current)
    {
        var paths = new TicketPaths(root, key);
        var list = new JsonArray();
        void Add(string what, string? version, string? at = null) => list.Add(new JsonObject
        {
            ["record"] = what, ["ticketVersion"] = version, ["at"] = at,
            ["changedSince"] = version is not null && current is not null && version != current,
        });
        if (Load(BugProof.File(paths)) is JsonObject proof)
            foreach (var a in (proof["attempts"] as JsonArray ?? []).OfType<JsonObject>())
                Add($"proof attempt {a["n"]}", (string?)a["ticketVersion"]);
        foreach (var (kind, dir) in new[] { ("fix", "fix"), ("feature", "feature") })
            if (Load(Path.Combine(root, ".stangent", dir, key, "fix.json")) is JsonObject fix)
                Add($"{kind} run (branch {fix["branch"]})", (string?)fix["ticketVersion"]);
        if (Directory.Exists(TicketDrafts.Dir(paths)))
            foreach (var f in Directory.GetFiles(TicketDrafts.Dir(paths), "*.json").Order(StringComparer.Ordinal))
                if (Load(f) is JsonObject d && d["kind"] is not null)
                    Add($"draft {d["kind"]}-{d["tone"]}" + (d["posted"] is JsonObject p ? $", posted by {p["by"]} (comment {p["commentId"]})" : ", not posted"),
                        (string?)d["ticketVersion"], (string?)d["posted"]?["at"]);
        return list;
    }

    static JsonNode? Load(string path)
    {
        try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) : null; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    static JsonNode? Parse(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        try { return JsonNode.Parse(line); }
        catch (System.Text.Json.JsonException) { return null; }
    }

    public static string Markdown(JsonObject a)
    {
        var sb = new StringBuilder($"# Audit: {a["key"]}\n\n");
        sb.Append($"{a["pulls"]} pull(s); the ticket now is version `{a["current"] ?? "none"}`. {a["runs"]!.AsArray().Count} run(s) named it.\n\n");
        sb.Append("## In order\n\n");
        var events = a["events"]!.AsArray().OfType<JsonObject>().ToList();
        if (events.Count == 0) sb.Append("Nothing recorded yet.\n");
        foreach (var e in events) sb.Append($"- {e["at"]} · {e["kind"]} · {e["text"]}\n");
        var records = a["records"]!.AsArray().OfType<JsonObject>().ToList();
        if (records.Count > 0)
        {
            sb.Append("\n## Which ticket version each record used\n\n");
            foreach (var r in records)
                sb.Append($"- {r["record"]}: " + ((string?)r["ticketVersion"] is { } v ? $"`{v}`" : "not recorded (made before versions were kept)")
                    + ((bool)r["changedSince"]! ? $" ⚠ the ticket changed after it: `stangent ticket history {a["key"]}`" : "") + "\n");
        }
        return sb.ToString();
    }
}
