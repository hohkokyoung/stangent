using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;
using Stangent.Tickets.Fix;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Review;

public static partial class PrReview
{
    // ---- linters (D542 (1)) -----------------------------------------------------------------------------------------------

    sealed record LintFinding(string At, string Tool, string Rule, string Message);
    sealed record Lint(string Result, string Summary, List<LintFinding> Findings);

    /// <summary>The repo's linters and <c>DESIGN.md</c>'s legacy values on the changed files (D431, D429), as the fix loop's style
    /// check runs them, only reading. The files on disk must be the head's: the working tree, or a checkout at the head.</summary>
    static Lint Linters(string root, TestPick.Change change, ICommandRunner? runner)
    {
        if (change.HeadSha is { } head && Stangent.Graph.Git.Head(root) != head)
            return new("not-run", "linters not run: the checkout isn't at the head commit (check it out, or review the working tree)", []);
        var files = change.Files.Where(f => File.Exists(Path.Combine(root, f))).ToList();
        if (files.Count == 0) return new("skipped", "no changed file left to lint", []);
        var prefix = Stangent.Graph.Git.Run(root, "rev-parse --show-prefix")?.Trim() ?? "";
        var work = Path.Combine(root, ".stangent", "pr", "lint");
        var outcome = StyleCheck.RunAsync(root, root, prefix, change.BaseSha, files, work, runner ?? new ShellRunner(), CancellationToken.None, format: false)
            .GetAwaiter().GetResult();
        var found = (outcome.Added ?? []).Select(a => new LintFinding($"{a.File}:{Math.Max(1, a.Line)}", a.Tool, a.Rule, a.Message)).ToList();
        var result = outcome.Result switch { "failed" => "findings", var r => r };
        return new(result, outcome.Summary.Replace("the fix added", "this change adds", StringComparison.Ordinal), found);
    }

    // ---- the fix agent's run (D543) ---------------------------------------------------------------------------------------

    static class FixRuns
    {
        public static JsonArray Find(string root, TestPick.Change change)
        {
            var range = $"{change.BaseSha}..{change.HeadSha ?? "HEAD"}";
            var log = Stangent.Graph.Git.Run(root, $"log --format=%B%x00 {range}") ?? "";
            var keys = TrailerRx().Matches(log).Select(m => m.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();
            var result = new JsonArray();
            foreach (var key in keys)
            {
                string? path = null;
                try { path = FixPaths.For(root, key).AgentRun; }
                catch (Stangent.Core.StangentException) { }
                if (path is null || !File.Exists(path))
                {
                    result.Add(new JsonObject { ["key"] = key, ["report"] = "missing", ["why"] = "fix agent's report not available here (it stays in the machine that ran `stangent fix`)" });
                    continue;
                }
                var run = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                var checks = (run["checks"] as JsonArray ?? []).OfType<JsonObject>()
                    .GroupBy(c => (string?)c["name"] ?? "?", StringComparer.Ordinal).Select(g => g.Last())
                    .Select(c => (JsonNode)new JsonObject { ["name"] = (string?)c["name"], ["result"] = (string?)c["result"], ["summary"] = (string?)c["summary"] });
                var notSame = (run["looks"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(l => l["places"] as JsonArray ?? []).OfType<JsonObject>()
                    .Where(p => (string?)p["answer"] == "not-same")
                    .Select(p => (JsonNode)new JsonObject { ["name"] = (string?)p["name"], ["why"] = (string?)p["why"], ["line"] = (string?)p["line"] });
                result.Add(new JsonObject
                {
                    ["key"] = key, ["report"] = "found", ["stop"] = (string?)run["stop"]?["reason"],
                    ["checks"] = new JsonArray([.. checks]), ["notSame"] = new JsonArray([.. notSame]),
                    ["testDisputed"] = run["testDisputed"]?.DeepClone(),
                });
            }
            return result;
        }
    }

    [GeneratedRegex(@"(?m)^Stangent-Fix:\s*([A-Za-z][A-Za-z0-9_]*-\d+)\s*$")]
    private static partial Regex TrailerRx();

    // ---- summary and Markdown ---------------------------------------------------------------------------------------------

    static string Summary(JsonObject r)
    {
        var areas = r["touches"]?["areas"]?.AsArray().Count ?? 0;
        var flows = (int?)r["touches"]?["flows"] ?? 0;
        var warnings = r["tests"]?["warnings"]?.AsArray().Count ?? 0;
        var flags = r["testChanges"]?.AsArray().Count ?? 0;
        var level = (int?)r["tests"]?["pick"]?["level"];
        var parts = new List<string> { flows == 0 ? "touches no flow" : $"touches {flows} flow(s) in {areas} area(s)" };
        parts.Add(warnings == 0 ? "no ⚠" : $"{warnings} ⚠ untested critical path(s)");
        if (flags > 0) parts.Add($"{flags} test expectation change(s) to confirm");
        if (level is not null) parts.Add($"tests: level {level}");
        if ((bool?)r["standards"]?["checked"] == true) parts.Add((int?)r["standards"]?["findings"] is > 0 and var n ? $"{n} rule finding(s) by AI" : "no rule finding by AI");
        return "This change " + string.Join("; ", parts) + ".";
    }

    /// <summary>The summary comment (D539 (2)) and, below it, the line comments as they'd be posted (D539 (3)); without them
    /// (<paramref name="lineComments"/> false) it is the body the posting step puts on the PR, the line comments going on their
    /// lines (D555).</summary>
    public static string Markdown(JsonObject r, bool lineComments = true)
    {
        var md = new StringBuilder();
        md.Append("## Stangent review\n\n").Append((string?)r["summary"]).Append("\n\n");
        md.Append("_Points at risk; never says whether the code is right, never blocks (D438)._\n\n");
        foreach (var s in r["stale"]?.AsArray() ?? []) md.Append("> ⚠ Unsure: ").Append((string?)s).Append('\n');
        if ((r["stale"]?.AsArray().Count ?? 0) > 0) md.Append('\n');

        md.Append("### What it touches\n\n");
        var touches = r["touches"]!.AsObject();
        if ((string?)touches["found"] == "no-flows") md.Append((string?)touches["why"]).Append("\n\n");
        else if ((touches["areas"]?.AsArray().Count ?? 0) == 0) md.Append("No flow runs the changed lines.\n\n");
        foreach (var a in touches["areas"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            md.Append("- **").Append((string?)a["area"]).Append("**\n");
            foreach (var f in a["flows"]!.AsArray().OfType<JsonObject>())
                md.Append("  - ").Append((string?)f["name"]).Append(f["rank"] is null ? "" : $" ({f["rank"]})").Append(": ").Append((string?)f["how"]).Append('\n');
        }
        md.Append('\n');

        var impact = r["impact"]!.AsObject();
        md.Append("### Impact: what else depends on it (not changed here)\n\n");
        if (impact["dependentsNote"] is { } note) md.Append('_').Append((string?)note).Append("._\n\n");
        var deps = impact["dependents"]!.AsArray().OfType<JsonObject>().ToList();
        if (deps.Count == 0) md.Append("No caller outside the change.\n");
        foreach (var g in deps.GroupBy(d => (string?)d["area"] ?? "", StringComparer.Ordinal))
        {
            md.Append("- **").Append(g.Key).Append("**").Append(g.First()["rank"] is { } rk ? $" ({rk})" : "").Append(": ");
            md.Append(string.Join(", ", g.Select(d => $"{d["mark"]} `{ShortName((string)d["name"]!)}`{(d["at"] is { } at ? $" ({at})" : "")} calls `{d["calls"]}`"))).Append('\n');
        }
        if ((int?)impact["more"] is > 0) md.Append($"- + {impact["more"]} more in {impact["moreAreas"]} area(s)\n");
        foreach (var u in impact["unsure"]!.AsArray().OfType<JsonObject>()) md.Append("- ❓ ").Append((string?)u["why"]).Append('\n');
        md.Append($"\nIn all the change reaches {impact["reach"]?["points"]} point(s) in {impact["reach"]?["areas"]} area(s). ✅ proven call, 🟡 guessed, ❓ the graph can't see.\n\n");
        foreach (var v in impact["values"]!.AsArray().OfType<JsonObject>())
        {
            md.Append($"**Where `{ShortName((string)v["value"]!)}` goes** (🟡, D458): ");
            md.Append(string.Join(" → ", v["places"]!.AsArray().OfType<JsonObject>().Select(p => $"`{ShortName((string)p["name"]!)}`" + ((p["leaves"]?.AsArray().Count ?? 0) > 0 ? $" (leaves: {string.Join(", ", p["leaves"]!.AsArray().Select(x => (string?)x))})" : ""))));
            md.Append((int?)v["more"] is > 0 ? $", + {v["more"]} more" : "").Append("\n\n");
        }
        var rulings = impact["rulings"]!.AsObject();
        md.Append("**The PM's rulings it touches:** ");
        var items = rulings["items"]!.AsArray().OfType<JsonObject>().ToList();
        if (rulings["flowsLeftOut"] is { } left) md.Append('(').Append((string?)left).Append(") ");
        if (items.Count == 0) md.Append((string?)rulings["found"] == "none" ? "none (no truth map).\n\n" : "none.\n\n");
        else
        {
            md.Append('\n');
            foreach (var i in items) md.Append($"- \"{i["quote"]}\"{(i["section"] is { } s ? $" ({s})" : "")}, ruling `{i["ruling"]}`\n");
            md.Append('\n');
        }

        var tests = r["tests"]!.AsObject();
        var pick = tests["pick"]!.AsObject();
        md.Append("### Tests\n\n").Append((string?)pick["summary"]).Append(' ').Append($"Not in the pick: {pick["leftOut"]} test(s). ").Append((string?)pick["note"]).Append(".\n\n");
        if (tests["notRanked"] is { } nr) md.Append((string?)nr).Append(".\n\n");
        foreach (var w in tests["warnings"]!.AsArray().OfType<JsonObject>())
            md.Append($"- ⚠ **Critical behaviour changed with no real test:** {w["area"]} › {w["flow"]}: \"{w["path"]}\" ({w["at"]}), {MarkWords((string)w["mark"]!)}{((bool?)w["unsure"] == true ? " (unsure: stale inputs)" : "")}\n");
        foreach (var n in tests["notes"]!.AsArray().OfType<JsonObject>()) md.Append($"- {n["area"]} › {n["flow"]}: \"{n["path"]}\": {n["why"]}\n");
        foreach (var i in tests["important"]!.AsArray().OfType<JsonObject>()) md.Append($"- also changed, {MarkShort((string)i["mark"]!)}: {i["area"]} › {i["flow"]}: \"{i["path"]}\" (important)\n");
        var counts = tests["counts"]!.AsObject();
        if ((int?)counts["criticalTested"] is > 0) md.Append($"- Changed critical behaviours tested ✅: {counts["criticalTested"]}\n");
        md.Append('\n');

        var flags = r["testChanges"]!.AsArray().OfType<JsonObject>().ToList();
        md.Append("### Test expectations changed (D447)\n\n");
        md.Append(flags.Count == 0 ? "None.\n\n" : $"{flags.Count}, each on its line below: confirm the test was wrong, not the code.\n\n");

        md.Append("### Rules\n\n").Append("Linters: ").Append((string?)r["linters"]?["summary"]).Append(".\n");
        md.Append((string?)r["standards"]?["why"]).Append(".\n\n");

        foreach (var f in r["fixRuns"]!.AsArray().OfType<JsonObject>())
        {
            md.Append($"### Made by Stangent's fix agent: {f["key"]}\n\n");
            if ((string?)f["report"] == "missing") { md.Append((string?)f["why"]).Append(".\n\n"); continue; }
            foreach (var c in f["checks"]!.AsArray().OfType<JsonObject>()) md.Append($"- {(((string?)c["result"]) == "passed" ? "✅" : "•")} {c["name"]}: {c["summary"]}\n");
            foreach (var p in f["notSame"]!.AsArray().OfType<JsonObject>()) md.Append($"- **Left alone, \"not the same\":** `{p["name"]}`: {p["why"]} (`{p["line"]}`)\n");
            md.Append('\n');
        }

        var comments = r["lineComments"]!.AsArray().OfType<JsonObject>().ToList();
        if (lineComments && comments.Count > 0)
        {
            md.Append("---\n\n### Line comments\n\n");
            foreach (var c in comments) md.Append($"- `{c["at"]}`: {c["body"]}\n");
        }
        return md.ToString();
    }

    static string ShortName(string name)
    {
        var bare = name.Split('(')[0];
        var parts = bare.Split('.', '#');
        return parts.Length >= 2 ? $"{parts[^2]}.{parts[^1]}" : bare;
    }

    static string MarkShort(string mark) => mark switch { "none" => "❌ no test", "runs" => "runs only", "read" => "🟡 read", "unmeasured" => "not measured", _ => mark };
}
