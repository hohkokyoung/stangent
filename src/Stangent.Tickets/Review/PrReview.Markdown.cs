using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Stangent.Tickets.Review;

public static partial class PrReview
{
    // ---- summary and Markdown (D560, D561 (4): plain words, what changed first, setup notes last) ---------------------------

    static string Summary(JsonObject r)
    {
        var flows = (int?)r["touches"]?["flows"] ?? 0;
        var callers = (r["impact"]?["dependents"]?.AsArray().Count ?? 0) + ((int?)r["impact"]?["more"] ?? 0);
        var warnings = r["tests"]?["warnings"]?.AsArray().Count ?? 0;
        var flags = r["testChanges"]?.AsArray().Count ?? 0;
        var parts = new List<string> { flows == 0 ? "runs in no known flow of the app" : flows == 1 ? "runs in 1 flow of the app" : $"runs in {flows} flows of the app" };
        if (callers > 0) parts.Add(callers == 1 ? "1 other place calls the changed code" : $"{callers} other places call the changed code");
        parts.Add(warnings == 0 ? "no critical behaviour changed without a test" : $"⚠ {warnings} critical behaviour(s) changed with no real test");
        if (flags > 0) parts.Add($"{flags} test expectation change(s) to confirm");
        if ((bool?)r["standards"]?["checked"] == true) parts.Add((int?)r["standards"]?["findings"] is > 0 and var n ? $"{n} rule finding(s) by AI" : "no rule finding by AI");
        return "This change " + string.Join("; ", parts) + ".";
    }

    /// <summary>The summary comment (D539 (2)) and, below it, the line comments as they'd be posted (D539 (3)); without them
    /// (<paramref name="lineComments"/> false) it is the body the posting step puts on the PR, the line comments going on their
    /// lines (D555). D561 (4): a reader who doesn't know Stangent's words can follow it: what changed first, where it runs by
    /// flow name, what could break as sentences tagged by source, the tests, and what Stangent couldn't do at the bottom.</summary>
    public static string Markdown(JsonObject r, bool lineComments = true)
    {
        var md = new StringBuilder();
        var setup = new List<string>();
        md.Append("## Stangent review\n\n").Append((string?)r["summary"]).Append("\n\n");
        md.Append("_It points at risk; it never says whether the code is right and never blocks._\n\n");
        foreach (var s in r["stale"]?.AsArray() ?? []) setup.Add($"⚠ Unsure: {(string?)s}");

        WhatChanged(md, r["explain"] as JsonObject);
        WhereItRuns(md, r["touches"] as JsonObject, setup);
        WhatCouldBreak(md, r, setup);
        TestsPart(md, r, setup);

        var linters = r["linters"] as JsonObject;
        var standards = r["standards"] as JsonObject;
        var lintFound = (string?)linters?["result"] == "findings";
        var rulesChecked = (bool?)standards?["checked"] == true;
        if (lintFound || rulesChecked)
        {
            md.Append("### Rules\n\n");
            if (lintFound) md.Append("Linters: ").Append((string?)linters!["summary"]).Append(".\n");
            if (rulesChecked) md.Append((string?)standards!["why"]).Append(".\n");
            md.Append('\n');
        }
        if (!lintFound && (string?)linters?["summary"] is { Length: > 0 } ls)
            setup.Add((ls.StartsWith("linter", StringComparison.OrdinalIgnoreCase) ? Capital(ls) : $"Linters: {ls}").TrimEnd('.') + ".");
        if (!rulesChecked && (string?)standards?["why"] is { Length: > 0 } sw) setup.Add(sw.TrimEnd('.') + ".");

        foreach (var f in r["fixRuns"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            md.Append($"### Made by Stangent's fix agent: {f["key"]}\n\n");
            if ((string?)f["report"] == "missing") { md.Append((string?)f["why"]).Append(".\n\n"); continue; }
            foreach (var c in f["checks"]!.AsArray().OfType<JsonObject>()) md.Append($"- {(((string?)c["result"]) == "passed" ? "✅" : "•")} {c["name"]}: {c["summary"]}\n");
            foreach (var p in f["notSame"]!.AsArray().OfType<JsonObject>()) md.Append($"- **Left alone, \"not the same\":** `{p["name"]}`: {p["why"]} (`{p["line"]}`)\n");
            md.Append('\n');
        }

        if (setup.Count > 0)
        {
            md.Append("### Setup notes\n\n_What Stangent couldn't do or isn't sure of here. An input made at another commit can throw off the parts above it names._\n\n");
            foreach (var s in setup) md.Append("- ").Append(s).Append('\n');
            md.Append('\n');
        }

        var comments = r["lineComments"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        if (lineComments && comments.Count > 0)
        {
            md.Append("---\n\n### Line comments\n\n");
            foreach (var c in comments) md.Append($"- `{c["at"]}`: {c["body"]}\n");
        }
        return md.ToString();
    }

    static void WhatChanged(StringBuilder md, JsonObject? explain)
    {
        md.Append("### What changed\n\n");
        if (explain is null) { md.Append("Not explained.\n\n"); return; }
        var why = (string?)explain["why"] ?? "";
        var changes = explain["changes"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        if ((bool?)explain["explained"] != true)
        {
            // Under way (the driver stopped, or the review was made mid-run): said plainly, the command left out of posted text.
            var underWay = Regex.Match(why, @"^being explained by AI \((part \d+ of \d+)\)");
            md.Append(underWay.Success ? $"Not explained yet: the AI's explanation was still under way ({underWay.Groups[1].Value}) when this was made" : Capital(why.TrimEnd('.'))).Append(".\n\n");
            return;
        }
        md.Append('_').Append(why.TrimEnd('.')).Append(". It says what the code does, never whether it's right; a senior still reads the code._\n\n");
        if (changes.Count == 0) md.Append("No change explained.\n");
        foreach (var c in changes)
            md.Append("- **Before:** ").Append((string?)c["before"]).Append("  \n  **After:** ").Append((string?)c["after"]).Append(' ').Append(Cites(c["cites"])).Append('\n');
        md.Append('\n');
    }

    static void WhereItRuns(StringBuilder md, JsonObject? touches, List<string> setup)
    {
        md.Append("### Where it runs\n\n");
        if (touches is null) { md.Append("Not known.\n\n"); return; }
        if ((string?)touches["found"] == "no-flows")
        {
            md.Append("Not known: the app's flows aren't built here.\n\n");
            setup.Add((string?)touches["why"] + ".");
            return;
        }
        var areas = touches["areas"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        if (areas.Count == 0) { md.Append("No known flow of the app runs the changed lines.\n\n"); return; }
        foreach (var a in areas)
            foreach (var f in a["flows"]!.AsArray().OfType<JsonObject>())
                md.Append("- ").Append(FlowWords((string?)f["kind"] ?? "", (string?)f["name"] ?? "", bold: true))
                    .Append($" ({a["area"]}{(f["rank"] is { } rank ? $", ranked {rank} by the PM" : "")}): ").Append(HowWords(f)).Append('\n');
        md.Append('\n');
    }

    static void WhatCouldBreak(StringBuilder md, JsonObject r, List<string> setup)
    {
        md.Append("### What could break\n\n");
        md.Append("_Each line says where it comes from: the AI's reading of the change, or the code map (a proven link, or a guessed one). Neither ran the code: check it where it matters._\n\n");
        foreach (var k in r["explain"]?["risks"]?.AsArray().OfType<JsonObject>() ?? [])
            md.Append("- ").Append((string?)k["text"]).Append(" *(AI's reading)*, at ").Append(Cites(k["cites"], brackets: false)).Append('\n');

        var impact = r["impact"] as JsonObject;
        var deps = impact?["dependents"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var more = (int?)impact?["more"] ?? 0;
        var all = deps.Count + more;
        if (all == 0) md.Append("- Nothing outside this change calls the changed code directly, as far as the code map sees. *(code map)*\n");
        else
        {
            md.Append(all == 1 ? "- Only one place outside this change calls the changed code directly:\n" : $"- {all} places outside this change call the changed code directly:\n");
            foreach (var d in deps)
                md.Append($"  - `{ShortName((string)d["name"]!)}`{(d["at"] is { } at ? $" (`{at}`" : " (")}{PlaceWords(d)}) calls `{d["calls"]}` *(code map, {((string?)d["mark"] == "✅" ? "proven" : "guessed")} link)*\n");
            if (more > 0) md.Append($"  - and {more} more, in {impact!["moreAreas"]} other part(s) of the app\n");
        }
        foreach (var u in impact?["unsure"]?.AsArray().OfType<JsonObject>() ?? [])
            md.Append($"- Callers of `{ShortName((string?)u["name"] ?? "")}` may be missing above: something reaches it in a way the code map can't follow (reflection, a name in a string). *(code map)*\n");
        foreach (var v in impact?["values"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            var places = v["places"]!.AsArray().OfType<JsonObject>().Select(p => $"`{ShortName((string)p["name"]!)}`" + ((p["leaves"]?.AsArray().Count ?? 0) > 0 ? $" (leaves: {string.Join(", ", p["leaves"]!.AsArray().Select(x => (string?)x))})" : "")).ToList();
            md.Append($"- The changed value `{ShortName((string)v["value"]!)}` goes on to {(places.Count == 0 ? "nothing the code map sees" : string.Join(" → ", places))}{((int?)v["more"] is > 0 ? $", and {v["more"]} more" : "")}. *(code map, guessed link)*\n");
        }
        if ((int?)impact?["reach"]?["points"] is > 0 and var reach)
            md.Append($"- In all, counting indirect links (callers of callers, code that uses it), {reach.ToString("N0", CultureInfo.InvariantCulture)} other pieces of code depend on the changed code. *(code map)*\n");

        var rulings = impact?["rulings"] as JsonObject;
        var items = rulings?["items"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        foreach (var i in items)
            md.Append($"- The spec says \"{i["quote"]}\"{(i["section"] is { } s ? $" ({s})" : "")}, and {RulingWords((string?)i["ruling"])}: check the change keeps to it. *(spec)*\n");
        if ((string?)rulings?["found"] == "none" && (string?)rulings["why"] is { } none) setup.Add(Capital(none) + ".");
        if ((string?)rulings?["flowsLeftOut"] is { } leftOut) setup.Add($"Spec rulings: {leftOut}.");
        md.Append('\n');
    }

    static void TestsPart(StringBuilder md, JsonObject r, List<string> setup)
    {
        md.Append("### Tests\n\n");
        var tests = r["tests"] as JsonObject;
        var pick = tests?["pick"] as JsonObject;
        md.Append(TestsToRun(pick, r["stale"] as JsonArray)).Append(" Shown here, not run.\n\n");
        if ((string?)tests?["notRanked"] is { } nr) setup.Add(Capital(nr) + ".");
        foreach (var w in tests?["warnings"]?.AsArray().OfType<JsonObject>() ?? [])
            md.Append($"- ⚠ **Critical behaviour changed with no real test:** {w["area"]} › {w["flow"]}: \"{w["path"]}\" ({w["at"]}), {MarkWords((string)w["mark"]!)}{((bool?)w["unsure"] == true ? " (unsure: the inputs are out of date, see the setup notes)" : "")}\n");
        foreach (var n in tests?["notes"]?.AsArray().OfType<JsonObject>() ?? []) md.Append($"- {n["area"]} › {n["flow"]}: \"{n["path"]}\": {n["why"]}\n");
        foreach (var i in tests?["important"]?.AsArray().OfType<JsonObject>() ?? []) md.Append($"- also changed, {MarkShort((string)i["mark"]!)}: {i["area"]} › {i["flow"]}: \"{i["path"]}\" (ranked important)\n");
        if ((int?)tests?["counts"]?["criticalTested"] is > 0 and var tested) md.Append($"- Changed critical behaviours a test checks ✅: {tested}\n");
        var flags = r["testChanges"]?.AsArray().Count ?? 0;
        if (!md.ToString().EndsWith("\n\n", StringComparison.Ordinal)) md.Append('\n');
        md.Append(flags == 0 ? "No test's expected result changed.\n\n" : $"**Tests whose expected result changed:** {flags}, each on its line: confirm the test was wrong, not the code.\n\n");
    }

    /// <summary>The pick in words: how many tests, and why that many, with no level numbers. No test tied to the change is
    /// "not known" when the code map or coverage is out of date for it, and "none" only when they are up to date (bar 4's
    /// retry, D561: "0 of 6,258 … more than usual" read as untested).</summary>
    internal static string TestsToRun(JsonObject? pick, JsonArray? stale)
    {
        var counts = pick?["counts"] as JsonObject;
        if (counts is null) return "Tests to run: not known.";
        var suite = (int?)counts["suite"] ?? 0;
        var picked = (int?)counts["picked"] ?? 0;
        var level = (int?)pick!["level"] ?? 1;
        string N(int n) => n.ToString("N0", CultureInfo.InvariantCulture);
        if (suite == 0)
        {
            var classes = (pick["targeted"]?.AsArray().Count ?? 0) + (level >= 2 ? pick["related"]?.AsArray().Count ?? 0 : 0);
            return $"Tests to run: {(level >= 3 ? "all of them" : $"{N(classes)} test class(es) the code map links to the change")} (no test coverage recorded, so the number of tests isn't known).";
        }
        if (level >= 3)
        {
            var why = pick["rules"]?.AsArray().OfType<JsonObject>().Select(x => (string?)x["why"]).OfType<string>().Distinct(StringComparer.Ordinal).ToList() ?? [];
            return $"Tests to run: all {N(suite)}, because the change sits on code much of the app runs{(why.Count > 0 ? $" ({string.Join("; ", why)})" : "")}.";
        }
        if (picked == 0)
        {
            var outOfDate = (pick["blindSpots"]?.AsArray().OfType<JsonObject>() ?? []).Any(b => ((string?)b["why"] ?? "").Contains("another commit", StringComparison.Ordinal) || ((string?)b["why"] ?? "").Contains("doesn't know yet", StringComparison.Ordinal))
                || (stale ?? []).Any(s => ((string?)s ?? "") is var t && (t.Contains("code map", StringComparison.Ordinal) || t.Contains("coverage", StringComparison.Ordinal)));
            if (outOfDate) return "Tests to run: not known. No test could be tied to the changed code, because the code map and test coverage were made at another commit and these files changed since (see the setup notes).";
            if ((bool?)pick["raisedByBlindSpots"] == true) return "Tests to run: not known. No test could be tied to the changed code, and the code map can't see every caller of it.";
            return "Tests to run: none. No test in the suite runs the changed code or the code that calls it.";
        }
        var sb = new StringBuilder($"Tests to run: {N(picked)} of {N(suite)}, the ones that run the changed code");
        if (level >= 2) sb.Append(" and the code that calls it");
        if ((bool?)pick["raisedByBlindSpots"] == true) sb.Append("; more than usual, because the code map can't see every caller of the change");
        return sb.Append('.').ToString();
    }

    // ---- words ------------------------------------------------------------------------------------------------------------

    /// <summary>A flow by its kind and name, as a reader says it: "the click **Check out**", "the background job **Refresh
    /// monitored downloads**".</summary>
    internal static string FlowWords(string kind, string name, bool bold)
    {
        string B(string s) => bold ? $"**{s}**" : s;
        switch (kind)
        {
            case "click": return $"the click {B(name)}";
            case "screen-opens": return $"opening the screen {B(name)}";
            case "job": return $"the background job {B(Humanize(name))}";
            case "shared": return $"the shared code {B(name)}, which other flows run";
            case "handler":
                var on = name.IndexOf(" on ", StringComparison.Ordinal);
                return on > 0 ? $"the handler {B(name[..on])}, run on the event {B(Humanize(name[(on + 4)..]))}" : $"the handler {B(name)}";
            default: return B(name);
        }
    }

    static string HowWords(JsonObject f) => (string?)f["how"] switch
    {
        "a step changed" => "the changed code runs in it",
        "an exit changed" => "a way it can end (an error or an early exit) changed",
        _ when (string?)f["through"] is { } via => $"it runs the changed shared code {via}",
        var other => other ?? "",
    };

    static string PlaceWords(JsonObject d) => (string?)d["area"] is null or "on no flow"
        ? ", on no known flow"
        : $", in {d["area"]}{(d["rank"] is { } rank ? $", ranked {rank}" : "")}";

    static string RulingWords(string? ruling) => ruling switch
    {
        null or "" => "the PM hasn't ruled on it yet",
        "agree" or "code-right" => "the PM ruled the code right",
        "code-wrong" => "the PM ruled the code wrong (to be fixed)",
        "fsd-wrong" or "doc-wrong" => "the PM ruled the document wrong",
        "page-wrong" => "the PM ruled the reference page wrong",
        "accepted" => "the PM accepted the difference",
        "defer" => "the PM put the ruling off",
        "not-a-difference" => "the PM ruled it no difference",
        var other => $"the PM's ruling is \"{other}\"",
    };

    /// <summary>A code name in words: the last dotted part, a <c>Command</c> or <c>Event</c> suffix off, words split at capitals
    /// (<c>NzbDrone.Core.Download.RefreshMonitoredDownloadsCommand</c> → "Refresh monitored downloads").</summary>
    internal static string Humanize(string name)
    {
        var last = name.Split('.')[^1];
        foreach (var suffix in new[] { "Command", "Event" })
            if (last.Length > suffix.Length && last.EndsWith(suffix, StringComparison.Ordinal)) last = last[..^suffix.Length];
        var words = CapitalRx().Split(last).Where(w => w.Length > 0).ToList();
        if (words.Count == 0) return name;
        return string.Join(' ', words.Select((w, i) => i == 0 ? w : w.All(char.IsUpper) && w.Length > 1 ? w : w.ToLowerInvariant()));
    }

    [GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex CapitalRx();

    static string Cites(JsonNode? cites, bool brackets = true)
    {
        var list = string.Join(", ", cites?.AsArray().Select(c => $"`{(string?)c}`") ?? []);
        return brackets ? $"({list})" : list;
    }

    static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>The plain lines the explainer reads about where the change runs (D561 (6)).</summary>
    static List<string> RunsWords(JsonObject touches) =>
        [.. (touches["areas"]?.AsArray().OfType<JsonObject>() ?? []).SelectMany(a => a["flows"]!.AsArray().OfType<JsonObject>()
            .Select(f => $"{FlowWords((string?)f["kind"] ?? "", (string?)f["name"] ?? "", bold: false)} ({a["area"]}{(f["rank"] is { } rank ? $", ranked {rank} by the PM" : "")}): {HowWords(f)}"))];

    /// <summary>The plain lines the explainer reads about who calls the changed code, so it can say why one matters (D561 (6)).</summary>
    static List<string> CallerWords(JsonObject impact) =>
        [.. (impact["dependents"]?.AsArray().OfType<JsonObject>() ?? []).Select(d =>
            $"`{ShortName((string)d["name"]!)}`{(d["at"] is { } at ? $" ({at}" : " (")}{PlaceWords(d)}) calls `{d["calls"]}` ({((string?)d["mark"] == "✅" ? "proven" : "guessed")} link)")];

    static string ShortName(string name)
    {
        var bare = name.Split('(')[0];
        var parts = bare.Split('.', '#');
        return parts.Length >= 2 ? $"{parts[^2]}.{parts[^1]}" : bare;
    }

    static string MarkShort(string mark) => mark switch { "none" => "❌ no test", "runs" => "runs only", "read" => "🟡 read", "unmeasured" => "not measured", _ => mark };
}
