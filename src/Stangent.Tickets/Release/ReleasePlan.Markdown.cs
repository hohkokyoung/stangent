using System.Text;
using System.Text.Json.Nodes;

namespace Stangent.Tickets.Release;

public static partial class ReleasePlan
{
    /// <summary>Commits naming no ticket shown before "and N more" (all of them stay in the JSON, D111).</summary>
    const int NoTicketShown = 20;

    /// <summary>The plan in plain words, for the person running the release (<c>--format md</c>).</summary>
    public static string Markdown(JsonObject plan)
    {
        var src = (string)plan["source"]!["ref"]!;
        var tgt = (string)plan["target"]!["ref"]!;
        var sb = new StringBuilder();
        sb.Append($"# Release plan: {string.Join(", ", plan["keys"]!.AsArray().Select(k => (string)k!))}, from `{src}` to `{tgt}`\n\n");
        sb.Append($"{plan["summary"]}\n\nNothing was changed: this is a plan to read.\n\n");

        sb.Append("## Tickets\n\n| Ticket | Title | Commits to pick | Already on ").Append(tgt).Append(" | State |\n|---|---|---|---|---|\n");
        foreach (var t in plan["tickets"]!.AsArray())
        {
            var title = (string?)t!["title"] ?? $"_{t["titleNote"]}_";
            sb.Append($"| {t["key"]} | {Cell(title)} | {t["commits"]!.AsArray().Count} | {t["alreadyOnTarget"]!.AsArray().Count} | {State((string)t["status"]!, tgt)} |\n");
        }

        var picked = plan["picked"]!.AsArray();
        sb.Append($"\n## Commits to pick, in `{src}`'s order\n\n");
        if (picked.Count == 0) sb.Append("None.\n");
        foreach (var c in picked)
            sb.Append($"- `{c!["short"]}` {c["subject"]} ({string.Join(", ", c["tickets"]!.AsArray().Select(k => (string)k!))})\n");

        var skipped = plan["skipped"]!.AsArray();
        if (skipped.Count > 0)
        {
            sb.Append($"\n## Already on `{tgt}` under another id (skipped)\n\n");
            foreach (var c in skipped)
                sb.Append($"- `{c!["short"]}` {c["subject"]} ({string.Join(", ", c["tickets"]!.AsArray().Select(k => (string)k!))}): " +
                    ((string?)c["onTargetAs"] is { } there ? $"the same change is `{there[..10]}` on `{tgt}`" : $"the same change is on `{tgt}`") + "\n");
        }

        var unplaced = plan["unplaced"]!;
        var notFound = unplaced["keysNotFound"]!.AsArray();
        var others = unplaced["otherTickets"]!.AsArray();
        var part = unplaced["partShipped"]!.AsArray();
        var none = unplaced["noTicket"]!.AsArray();
        var merges = unplaced["mergesWithOwnChanges"]!.AsArray();
        if (notFound.Count + others.Count + part.Count + none.Count + merges.Count > 0)
        {
            sb.Append("\n## For you to decide: what code couldn't place\n\n");
            foreach (var k in notFound)
                sb.Append($"- **{k}** is named by no commit on `{src}` or `{tgt}`: check the key, or add its commits by id.\n");
            foreach (var c in others)
                sb.Append($"- `{c!["short"]}` {c["subject"]}: picked for {Keys(c["tickets"])}, but it also names {Keys(c["others"])}, which isn't in this release.\n");
            foreach (var p in part)
                sb.Append($"- **{p!["key"]}** is partly on `{tgt}` already ({Keys(p["onTarget"])}); the rest ({Keys(p["toPick"])}) would go now.\n");
            foreach (var m in merges)
                sb.Append($"- Merge `{m!["short"]}` {m["subject"]} holds changes of its own (a conflict fixed in it); merges are never picked, so they don't go unless you add them.\n");
            if (none.Count > 0)
            {
                sb.Append($"- {none.Count} commit(s) on `{src}` that `{tgt}` lacks name no ticket, so no release takes them unless you add them:\n");
                foreach (var c in none.Take(NoTicketShown)) sb.Append($"  - `{c!["short"]}` {c["subject"]}\n");
                if (none.Count > NoTicketShown) sb.Append($"  - and {none.Count - NoTicketShown} more (all in the JSON).\n");
            }
        }

        var deps = plan["dependencies"]!;
        var findings = deps["findings"]!.AsArray();
        sb.Append("\n## Does a released ticket need one left out?\n\n");
        if ((string?)deps["skipped"] is { } why) sb.Append($"Not checked: {why}.\n");
        else if (findings.Count == 0) sb.Append("No: on the code map, no released ticket uses code a left-out ticket added or changed.\n");
        else sb.Append($"{findings.Count} place(s) where it may. For each, pick one of the three choices.\n");
        if ((string?)deps["map"]?["note"] is { } note) sb.Append($"\n⚠ {note}.\n");
        foreach (var f in findings)
        {
            sb.Append($"\n{f!["mark"]} **{f["ticket"]} needs {f["needs"]}** ({f["kind"]}): {f["what"]}\n");
            sb.Append($"`{f["from"]!["at"]}` → `{f["to"]!["at"]}` ({f["how"]})");
            if ((int)f["otherCallers"]! > 0) sb.Append($", and {f["otherCallers"]} more use(s) in {f["ticket"]}");
            sb.Append("\n\n");
            var n = 1;
            foreach (var choice in f["choices"]!.AsArray()) sb.Append($"{n++}. {choice!["text"]}\n");
        }
        if (deps["notMapped"] is JsonArray unmapped && unmapped.Count > 0)
            sb.Append($"\nNot on the map, so not checked: {string.Join(", ", unmapped.Select(f => $"`{f}`"))}.\n");
        sb.Append("\nThe map can't see: ").Append(string.Join("; ", deps["blindSpots"]!.AsArray().Select(b => (string)b!))).Append(".\n");

        var migrations = plan["migrations"]!;
        var missing = migrations["missing"]!.AsArray();
        if (missing.Count > 0)
        {
            sb.Append($"\n## Migrations `{tgt}` lacks, in order\n\n");
            foreach (var m in missing)
                sb.Append($"- {m!["number"]}: {string.Join(", ", m["files"]!.AsArray().Select(f => $"`{f}`"))}, {In((string)m["in"]!)}" +
                    (m["tickets"]!.AsArray().Count > 0 ? $" ({Keys(m["tickets"])})" : $" (commit `{m["short"]}`)") + "\n");
            foreach (var o in migrations["outOfOrder"]!.AsArray())
                sb.Append($"\n⚠ **Out of order:** {o!["what"]} Left out: {string.Join(", ", o["after"]!.AsArray().Select(a => $"{a!["number"]} ({a["needs"]})"))}.\n");
        }

        var targetOnly = plan["targetOnly"]!.AsArray();
        sb.Append($"\n## Changes on `{tgt}` that `{src}` lacks\n\n");
        if (targetOnly.Count == 0) sb.Append("None.\n");
        else
        {
            sb.Append($"Bring these back into `{src}`, or the next release from `{src}` loses them:\n\n");
            foreach (var c in targetOnly)
                sb.Append($"- `{c!["short"]}` {c["subject"]}" + (c["tickets"]!.AsArray().Count > 0 ? $" ({Keys(c["tickets"])})" : "") + "\n");
        }

        var leftOut = plan["leftOut"]!.AsArray();
        if (leftOut.Count > 0)
        {
            sb.Append($"\n## Left out: other tickets on `{src}` that `{tgt}` lacks\n\n");
            foreach (var g in leftOut) sb.Append($"- {g!["key"]}: {g["commits"]!.AsArray().Count} commit(s)\n");
        }
        sb.Append($"\n_{plan["mergeRequests"]}._\n");
        return sb.ToString();
    }

    static string State(string status, string target) => status switch
    {
        "ready" => "ready",
        "partShipped" => $"partly on {target} already",
        "onTarget" => $"already on {target}",
        "notFound" => "**not found**",
        _ => status,
    };

    static string In(string where) => where switch
    {
        "released" => "in this release",
        "leftOut" => "left out",
        _ => "names no ticket",
    };

    static string Keys(JsonNode? list) => string.Join(", ", list!.AsArray().Select(k => (string)k!));

    static string Cell(string text) => text.Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
}
