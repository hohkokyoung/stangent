using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;
using Stangent.Spec.Tests;

namespace Stangent.Tickets.Review;

public static partial class PrReview
{
    // ---- summary and Markdown (D560, D561 (4), D563: what's worth checking first, ranked; setup notes last) -----------------

    /// <summary>The review's last line before the line comments (D563 (1)): the one place it says what it isn't.</summary>
    public const string Footer = "_Stangent points at risk; it never says whether the code is right and never blocks._";

    /// <summary>One thing worth checking, for the top line: its rank (lower is worse), its words and where it comes from.</summary>
    sealed record Worth(int Rank, string Text, string Tag, string Marker = "");

    /// <summary>The AI's risks the review ranks (D563 (2)): not cosmetic, data first, then broken, a risk on a critical flow
    /// first within its kind; a risk with no rating last.
    /// D574: a risk both readers named, or the check confirmed, comes before one shown unconfirmed.</summary>
    static List<JsonObject> RankedRisks(JsonObject r) =>
        [.. (r["explain"]?["risks"]?.AsArray().OfType<JsonObject>() ?? []).Where(k => (string?)k["impact"] != "cosmetic")
            .Select((k, i) => (k, i)).OrderBy(x => PrRisks.Unconfirmed(x.k)).ThenBy(x => RiskRank(x.k)).ThenBy(x => x.i).Select(x => x.k)];

    static int RiskRank(JsonObject k)
    {
        var critical = (bool?)k["onCriticalFlow"] == true;
        return (string?)k["impact"] switch
        {
            "data" => critical ? 0 : 1,
            "broken" => critical ? 3 : 4,
            _ => 5,
        };
    }

    static string ImpactWords(string? impact) => impact switch
    {
        "data" => "Data lost or wrong",
        "broken" => "A feature stops working",
        "cosmetic" => "Cosmetic",
        _ => "",
    };

    /// <summary>Everything worth checking, worst first (D563 (1)): data risks (a critical flow's first), a critical behaviour
    /// changed with no real test, broken risks (a critical flow's first), changed test expectations, rule findings, linter
    /// findings, the PM's rulings the change touches.</summary>
    static List<Worth> WorthChecking(JsonObject r)
    {
        var all = new List<Worth>();
        foreach (var a in Against(r))
            all.Add(new Worth(-1, $"goes against the PM's rule \"{a["rule"]}\"", "AI's reading of the PM's rules", "⚖️"));
        foreach (var k in RankedRisks(r))
        {
            var impact = (string?)k["impact"];
            // D574: an unconfirmed risk ranks after the sure ones' kinds and says so.
            var unsure = PrRisks.Unconfirmed(k);
            all.Add(new Worth(RiskRank(k) + (unsure ? 5 : 0), (string?)k["text"] ?? "",
                (impact is "data" or "broken" ? $"AI's reading: {ImpactWords(impact).ToLowerInvariant()}" : "AI's reading") + (unsure ? ", unconfirmed" : ""), Marker(impact)));
        }
        foreach (var w in r["tests"]?["warnings"]?.AsArray().OfType<JsonObject>() ?? [])
            all.Add(new Worth(2, $"a critical behaviour changed with no real test: {w["area"]} › {w["flow"]}", "the PM's ranking and the tests", "⚠"));
        foreach (var f in r["testChanges"]?.AsArray().OfType<JsonObject>() ?? [])
            all.Add(new Worth(6, $"a test's expected result changed at `{f["at"]}`", "the diff"));
        var comments = r["lineComments"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        if ((bool?)r["standards"]?["checked"] == true)
            foreach (var c in comments.Where(c => (string?)c["kind"] == PrStandards.Kind))
                all.Add(new Worth(7, $"a rule finding at `{c["at"]}`", "AI's reading of the repo's rules"));
        foreach (var c in comments.Where(c => (string?)c["kind"] == "linter"))
            all.Add(new Worth(8, $"a linter finding at `{c["at"]}`", "the repo's linter"));
        foreach (var i in r["impact"]?["rulings"]?["items"]?.AsArray().OfType<JsonObject>() ?? [])
            all.Add(new Worth(9, $"the spec says \"{i["quote"]}\"", "spec", "📄"));
        foreach (var p in OtherPrs(r))
            all.Add(new Worth(10, $"another open PR, #{p["number"]}, changes {(((string?)p["overlaps"]![0]!["kind"]) == "sameFile" ? "the same file" : "related code")}", "open PRs", "🔀"));
        return [.. all.Select((w, i) => (w, i)).OrderBy(x => x.w.Rank).ThenBy(x => x.i).Select(x => x.w)];
    }

    /// <summary>D563 (1): the top line, what's worth checking and the worst one, never flow counts. "3 things worth checking (2
    /// risk(s) named by AI, 1 test expectation change(s)). Worst: a failed import deletes the file (AI's reading: data lost or
    /// wrong)."</summary>
    internal static string Summary(JsonObject r)
    {
        var against = Against(r).Count;
        var risks = RankedRisks(r).Count;
        var warnings = r["tests"]?["warnings"]?.AsArray().Count ?? 0;
        var flags = r["testChanges"]?.AsArray().Count ?? 0;
        var rules = (bool?)r["standards"]?["checked"] == true ? (int?)r["standards"]?["findings"] ?? 0 : 0;
        var linters = r["lineComments"]?.AsArray().OfType<JsonObject>().Count(c => (string?)c["kind"] == "linter") ?? 0;
        var rulings = r["impact"]?["rulings"]?["items"]?.AsArray().Count ?? 0;
        var others = OtherPrs(r).Count;
        var total = against + risks + warnings + flags + rules + linters + rulings + others;
        if (total == 0)
            return (bool?)r["explain"]?["explained"] == true ? "Nothing found worth checking." : "Nothing found worth checking (the change wasn't read by AI).";
        // D569 (1): the count and the worst, its first sentence; the tables below show the rest.
        var worst = WorthChecking(r).FirstOrDefault();
        var line = $"{total} {(total == 1 ? "thing" : "things")} to check.";
        return worst is null ? line : $"{line} Worst: {(worst.Marker.Length > 0 ? worst.Marker + " " : "")}{Lower(FirstSentence(worst.Text))}{(worst.Tag.EndsWith(", unconfirmed", StringComparison.Ordinal) ? " (unconfirmed)" : "")}.";
    }

    /// <summary>A text's first sentence, without its full stop.</summary>
    static string FirstSentence(string text)
    {
        var t = text.Trim();
        var end = Regex.Match(t, @"\.(\s|$)");
        return (end.Success ? t[..end.Index] : t).TrimEnd('.');
    }

    static string Marker(string? impact) => impact switch { "data" => "🔴", "broken" => "🟠", "cosmetic" => "⚪", _ => "" };

    /// <summary>D563 (1): one ⚠ line under the top line when an input was made at another commit, naming the sections it may
    /// throw off; the details stay in the setup notes. Null when none was.</summary>
    /// <param name="releaseBranch">Bar 6: on a release branch the remedy is building the release again, not a rebase.</param>
    public static string? StaleWarning(JsonArray? staleInputs, bool releaseBranch = false)
    {
        // D565 (3): from `staleInputs`, which holds an input only when the PR's own files differ at its commit.
        var sentences = new List<string>();
        foreach (var s in staleInputs?.OfType<JsonObject>() ?? [])
        {
            // D570: coverage only throws off "To run", so it is a note there, never a line up top.
            var names = s["inputs"]?.AsArray().Select(x => (string?)x ?? "").Where(n => n != "coverage").ToList() ?? [];
            if (names.Count == 0) continue;
            var nouns = And([.. names.Select(n => InputWords(n).Noun)]);
            var sections = names.SelectMany(n => InputWords(n).Sections).ToHashSet(StringComparer.Ordinal);
            var ordered = And([.. new[] { "Where it runs", "What could break", "Tests" }.Where(sections.Contains).Select(x => $"**{x}**")]);
            var list = (s["files"]?.AsArray() ?? []).Select(f => (string?)f ?? "").ToList();
            // D569: file names, not paths, in the line up top (the setup notes keep the paths).
            var files = Files([.. list.Select(f => Path.GetFileName(f))]);
            var plural = names.Count > 1 || names[0] == "flows";
            sentences.Add((string?)s["when"] switch
            {
                "ahead" => releaseBranch
                    ? $"`{(string?)s["baseRef"] ?? "main"}` changed {files} after this release branch was built, so the review's {ordered} may be off: build the release again to read them afresh."
                    : $"`{(string?)s["baseRef"] ?? "main"}` changed {files} since this PR started, so {ordered} may be off: rebase and the review reruns.",
                "before" => $"{Capital(nouns)} {(plural ? "were" : "was")} made before {files} last changed, so {ordered} may be off.",
                "elsewhere" => $"{Capital(nouns)} {(plural ? "were" : "was")} made on a commit not on `{(string?)s["baseRef"] ?? "main"}`, where {files} {(list.Count == 1 ? "differs" : "differ")}, so {ordered} may be off.",
                _ => $"{Capital(nouns)} {(plural ? "were" : "was")} made at a commit this repo doesn't have, so {ordered} may be off.",
            });
        }
        return sentences.Count == 0 ? null : "⚠ " + string.Join(" ", sentences.Distinct(StringComparer.Ordinal));
    }

    static string And(List<string> items) => items.Count <= 1 ? string.Concat(items) : $"{string.Join(", ", items[..^1])} and {items[^1]}";

    /// <summary>A sentence's first letter made small to sit inside another, unless it starts a name in capitals ("API").</summary>
    static string Lower(string s) => s.Length >= 2 && char.IsUpper(s[0]) && !char.IsUpper(s[1]) ? char.ToLowerInvariant(s[0]) + s[1..] : s;

    /// <summary>The summary comment (D539 (2)) and, below it, the line comments as they'd be posted (D539 (3)); without them
    /// (<paramref name="lineComments"/> false) it is the body the posting step puts on the PR, the line comments going on their
    /// lines (D555). D561 (4), D563: what's worth checking and the worst first, what changed, where it runs by flow name, what
    /// could break ranked with the rest folded into "Also", the tests, what Stangent couldn't do at the bottom, one footer.</summary>
    public static string Markdown(JsonObject r, bool lineComments = true)
    {
        var md = new StringBuilder();
        var setup = new List<string>();
        md.Append("## Stangent review\n\n").Append(BoldFirst((string?)r["summary"] ?? "")).Append('\n');
        // D573: where it runs is the tool's own context, so it goes in the box (D569 (2) had it up top).
        if (RunsIn(r["touches"] as JsonObject, setup) is { } runs) setup.Add(runs);
        if (StaleWarning(r["staleInputs"] as JsonArray) is { } warn) md.Append('\n').Append(warn).Append('\n');
        md.Append('\n');
        foreach (var s in r["stale"]?.AsArray() ?? []) setup.Add($"⚠ Unsure: {(string?)s}");

        WhatChanged(md, r["explain"] as JsonObject, setup, r);
        WhatCouldBreak(md, r, setup);
        TestsPart(md, r, setup);

        // D563 (1): Rules only when a linter or the rules check found something; a clean check is a setup note.
        var linters = r["linters"] as JsonObject;
        var standards = r["standards"] as JsonObject;
        var lintFound = (string?)linters?["result"] == "findings";
        var rulesFound = (bool?)standards?["checked"] == true && (int?)standards?["findings"] is > 0;
        if (lintFound || rulesFound)
        {
            md.Append("### Rules\n\n");
            if (lintFound) md.Append("Linters: ").Append((string?)linters!["summary"]).Append(".\n");
            if (rulesFound) md.Append((string?)standards!["why"]).Append(".\n");
            md.Append('\n');
        }
        // D564 (1): no note when the linters didn't run only because the checkout is at another commit (kept in the JSON).
        if (!lintFound && (string?)linters?["result"] != "not-run" && (string?)linters?["summary"] is { Length: > 0 } ls)
            setup.Add((ls.StartsWith("linter", StringComparison.OrdinalIgnoreCase) ? Capital(ls) : $"Linters: {ls}").TrimEnd('.') + ".");
        if (!rulesFound && (string?)standards?["why"] is { Length: > 0 } sw) setup.Add(sw.TrimEnd('.') + ".");

        foreach (var f in r["fixRuns"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            md.Append($"### Made by Stangent's fix agent: {f["key"]}\n\n");
            if ((string?)f["report"] == "missing") { md.Append((string?)f["why"]).Append(".\n\n"); continue; }
            foreach (var c in f["checks"]!.AsArray().OfType<JsonObject>()) md.Append($"- {(((string?)c["result"]) == "passed" ? "✅" : "•")} {c["name"]}: {c["summary"]}\n");
            foreach (var p in f["notSame"]!.AsArray().OfType<JsonObject>()) md.Append($"- **Left alone, \"not the same\":** `{p["name"]}`: {p["why"]} (`{p["line"]}`)\n");
            md.Append('\n');
        }

        // D565 (2): the `main` the change was laid on; D569 (6): with the setup notes, in a closed box.
        if ((string?)r["reviewedAgainst"]?["commit"] is { Length: > 0 } against)
            setup.Add((string?)r["reviewedAgainst"]?["ref"] is { } refName ? $"Reviewed against `{refName}` at {Short(against)}." : $"Reviewed against the code at {Short(against)}.");
        if (setup.Count > 0)
        {
            md.Append("<details><summary>").Append(HowMade).Append("</summary>\n\n");
            foreach (var s in setup) md.Append("- ").Append(s).Append('\n');
            md.Append("\n</details>\n\n");
        }
        md.Append("---\n\n").Append(Footer).Append('\n');

        var comments = r["lineComments"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        if (lineComments && comments.Count > 0)
        {
            md.Append("\n### Line comments\n\n");
            foreach (var c in comments) md.Append($"- `{c["at"]}`: {c["body"]}\n");
        }
        return md.ToString();
    }

    static List<JsonObject> Against(JsonObject r) => r["explain"]?["rules"]?.AsArray().OfType<JsonObject>().ToList() ?? [];

    static List<JsonObject> OtherPrs(JsonObject r) => r["otherPrs"]?["prs"]?.AsArray().OfType<JsonObject>().ToList() ?? [];

    /// <summary>D564 (2), D566: a setup note when no other open PR is on the same code or none was checked; the ones found are
    /// rows of What could break.</summary>
    static void OtherPrsNote(JsonObject? others, List<string> setup)
    {
        if (others is null) return;
        if ((bool?)others["checkedPrs"] != true) { setup.Add($"Other open PRs not checked: {(string?)others["why"]}."); return; }
        if ((others["prs"]?.AsArray().Count ?? 0) > 0) return;
        setup.Add((int?)others["checked"] is > 0 and var n ? $"No other open PR changes this code or code next to it ({n} checked)." : "No other open PR merges into the same branch.");
    }

    /// <summary>The setup notes' box (D569 (6)).</summary>
    public const string HowMade = "How this review was made";

    /// <summary>The summary's first sentence bold: "**2 things to check.** Worst: …".</summary>
    static string BoldFirst(string summary)
    {
        var end = summary.IndexOf(". ", StringComparison.Ordinal);
        return end > 0 ? $"**{summary[..(end + 1)]}**{summary[(end + 1)..]}" : $"**{summary}**";
    }

    /// <summary>A table cell: one line, its pipes escaped.</summary>
    static string Cell(string? text) => Regex.Replace(text ?? "", @"\s+", " ").Trim().Replace("|", "\\|");

    /// <summary>D571: a table's Where: every cited line, grouped by file name ("`Orders.cs` 3, 12<br>`Queue.cs` 4"); when the
    /// review is posted (<c>diffLink</c>), each line links to its side of the PR's diff in GitHub's files view
    /// (<c>#diff-&lt;sha256 of the path from the repo's top&gt;R12</c>, <c>L</c> for a removed line, from <c>citeSides</c>).</summary>
    static string Where(JsonNode? cites, JsonObject r)
    {
        var all = cites?.AsArray().Select(c => (string?)c).OfType<string>().ToList() ?? [];
        if (all.Count == 0) return "—";
        var url = (string?)r["diffLink"]?["url"];
        var prefix = (string?)r["diffLink"]?["prefix"] ?? "";
        var byFile = new List<(string File, SortedSet<int> Lines)>();
        var odd = new List<string>();
        foreach (var c in all)
        {
            if (Split(c) is not { } x) { if (!odd.Contains(c)) odd.Add(c); continue; }
            var entry = byFile.FirstOrDefault(f => f.File == x.File);
            if (entry.File is null) { entry = (x.File, []); byFile.Add(entry); }
            entry.Lines.Add(x.Line);
        }
        string Line(string file, int line)
        {
            if (url is null) return line.ToString(CultureInfo.InvariantCulture);
            var side = (string?)r["citeSides"]?[$"{file}:{line}"] ?? "R";
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(prefix + file))).ToLowerInvariant();
            return $"[{line}]({url}#diff-{hash}{side}{line})";
        }
        var parts = byFile.Select(f => $"`{Path.GetFileName(f.File)}` {string.Join(", ", f.Lines.Select(l => Line(f.File, l)))}").Concat(odd.Select(o => $"`{o}`"));
        return string.Join("<br>", parts);
    }

    static void WhatChanged(StringBuilder md, JsonObject? explain, List<string> setup, JsonObject r)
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
        // D563 (1): how it was explained, and what the code check dropped, is a setup note.
        setup.Add(why.TrimEnd('.') + ".");
        if (changes.Count == 0) { md.Append("No change explained.\n\n"); return; }
        // D569 (3): a table, one row a change.
        md.Append("| Before | After | Where |\n|---|---|---|\n");
        foreach (var c in changes)
            md.Append($"| {Cell((string?)c["before"])} | {Cell((string?)c["after"])} | {Where(c["cites"], r)} |\n");
        md.Append('\n');
    }

    /// <summary>D569 (2): "Runs in: the click **Save** (Series), …" for the flows the change touches itself (three, then a count),
    /// and how many more reach it through shared code; null when no flow is known (nothing said, not "on no flow").</summary>
    static string? RunsIn(JsonObject? touches, List<string> setup)
    {
        if (touches is null) return null;
        if ((string?)touches["found"] == "no-flows") { setup.Add(Capital((string?)touches["why"] ?? "") + "."); return null; }
        var flows = (touches["areas"]?.AsArray().OfType<JsonObject>() ?? [])
            .SelectMany(a => a["flows"]!.AsArray().OfType<JsonObject>().Select(f => (Area: (string?)a["area"], Flow: f))).ToList();
        var direct = flows.Where(x => x.Flow["through"] is null).ToList();
        var through = flows.Count - direct.Count;
        if (flows.Count == 0) return null;
        var named = direct.Take(3).Select(x => $"{FlowWords((string?)x.Flow["kind"] ?? "", (string?)x.Flow["name"] ?? "", bold: true)}{(x.Flow["rank"] is { } rank ? $" ({rank})" : "")}").ToList();
        if (direct.Count > 3) named.Add($"{direct.Count - 3} more");
        var critical = flows.Count(x => x.Flow["through"] is not null && (string?)x.Flow["rank"] == TestPages.Critical);
        var shared = through == 0 ? "" : $"{(named.Count > 0 ? "; " : "")}{through} more through shared code{(critical > 0 ? $" ({critical} ranked critical)" : "")}";
        return $"Runs in: {string.Join(", ", named)}{shared}.";
    }

    /// <summary>D563: the AI's risks ranked (data, then broken; a critical flow's first within each) and the PM's rulings, then
    /// "Also": cosmetic risks and what the code map knows about callers. Value chains and the reach count stay in the JSON.</summary>
    static void WhatCouldBreak(StringBuilder md, JsonObject r, List<string> setup)
    {
        md.Append("### What could break\n\n");
        var explained = (bool?)r["explain"]?["explained"] == true;
        var rows = new List<string>();
        // D567: a change that seems to go against a PM ruling comes first, above every data risk.
        foreach (var a in Against(r))
            rows.Add($"| ⚖️ | Goes against the PM's rule \"{Cell((string?)a["rule"])}\"{(a["section"] is { } sec ? $" ({sec})" : "")}: {Cell((string?)a["text"])} | The PM | {Where(a["cites"], r)} |");
        // D566: other open PRs on the same code.
        foreach (var p in OtherPrs(r))
        {
            var at = Cell((string?)p["overlaps"]?[0]?["at"]);
            rows.Add($"| 🔀 | {Cell(((string?)p["words"] ?? "").Replace(": merge one, then review the other again.", ""))} | Whoever merges second: review again after the first | {(at.Length > 0 ? $"`{at}`" : "—")} |");
        }
        var risks = RankedRisks(r);
        foreach (var k in risks) rows.Add(RiskRow(k, r));
        var cosmetic = r["explain"]?["risks"]?.AsArray().OfType<JsonObject>().Where(k => (string?)k["impact"] == "cosmetic").OrderBy(PrRisks.Unconfirmed).ToList() ?? [];
        foreach (var k in cosmetic) rows.Add(RiskRow(k, r));
        var impact = r["impact"] as JsonObject;
        var rulings = impact?["rulings"] as JsonObject;
        var items = rulings?["items"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        foreach (var i in items)
            rows.Add($"| 📄 | The spec says \"{Cell((string?)i["quote"])}\"{(i["section"] is { } s ? $" ({s})" : "")}, and {RulingWords((string?)i["ruling"])}: check the change keeps to it | — | — |");
        if ((string?)rulings?["found"] == "none" && (string?)rulings["why"] is { } none) setup.Add(Capital(none) + ".");
        if ((string?)rulings?["flowsLeftOut"] is { } leftOut) setup.Add($"Spec rulings: {leftOut}.");
        OtherPrsNote(r["otherPrs"] as JsonObject, setup);

        if (rows.Count == 0)
            md.Append(!explained ? "No risk named: the change wasn't read by AI.\n" : "No risk named by AI.\n");
        else
        {
            md.Append("| | Risk | Who notices | Where |\n|---|---|---|---|\n");
            foreach (var row in rows) md.Append(row).Append('\n');
            // D573: where each row comes from is in the box, not under the table.
            setup.Add($"What could break: {Legend(rows)[5..^6]}.");
        }
        SecondReadingNotes(r, setup);

        // The code map's callers: one line under the table.
        var deps = impact?["dependents"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var more = (int?)impact?["more"] ?? 0;
        var all = deps.Count + more;
        var map = new List<string>();
        if (impact is not null && all == 0) map.Add("nothing outside this change calls the changed code directly");
        else if (all > 3)
        {
            var areas = deps.Select(d => (string?)d["area"] is null or "on no flow" ? "code on no known flow" : (string)d["area"]!).Distinct(StringComparer.Ordinal).ToList();
            var moreAreas = (int?)impact?["moreAreas"] ?? 0;
            if (moreAreas > 0) areas.Add($"{moreAreas} other part(s) of the app");
            map.Add($"{all} places outside this change call the changed code directly, in {And(areas)}");
        }
        else if (all > 0)
            map.Add("called directly from " + And([.. deps.Select(d =>
                $"`{ShortName((string)d["name"]!)}`{(d["at"] is { } at ? $" (`{at}`)" : "")}{((string?)d["mark"] == "✅" ? "" : " (guessed)")}")]));
        foreach (var u in impact?["unsure"]?.AsArray().OfType<JsonObject>() ?? [])
            map.Add($"callers of `{ShortName((string?)u["name"] ?? "")}` may be missing (reflection, a name in a string)");
        // D573: the code map's callers are the tool's context: in the box.
        if (map.Count > 0) setup.Add("Code map: " + string.Join("; ", map) + ".");
        md.Append('\n');
    }

    /// <summary>D574: in the box, how the second reading went and what the check proved wrong, each with its lines.</summary>
    static void SecondReadingNotes(JsonObject r, List<string> setup)
    {
        if (r["secondRead"] is not JsonObject read) return;
        var line = Capital(((string?)read["why"] ?? "").TrimEnd('.'));
        if (read["compared"] is JsonObject c)
            line += $". Compared by the lines they cite: {c["both"]} named by both at the same rating, {c["bothRatedApart"]} by both rated differently, {c["firstOnly"]} by the first reader only, {c["secondOnly"]} by the second only";
        setup.Add(line + ".");
        if (r["proof"] is JsonObject proof && (string?)proof["why"] is { } why) setup.Add($"Prove-it check: {Lower(why.TrimEnd('.'))}.");
        foreach (var k in r["explain"]?["ruledOut"]?.AsArray().OfType<JsonObject>() ?? [])
            setup.Add($"Ruled out by the check: {Cell((string?)k["text"])} ({Lower(Cell((string?)k["checkWhy"]).TrimEnd('.'))}) {Where(k["cites"], r).Replace("<br>", ", ", StringComparison.Ordinal)}.");
    }

    /// <summary>One line under the table saying where each marker's rows come from, only for the markers shown.</summary>
    static string Legend(List<string> rows)
    {
        bool Has(string m) => rows.Any(r => r.StartsWith($"| {m} |", StringComparison.Ordinal));
        var parts = new List<string>();
        var ai = new[] { "⚖️", "🔴", "🟠", "⚪" }.Where(Has).ToList();
        if (ai.Count > 0) parts.Add($"{string.Concat(ai)} the AI's reading");
        if (Has("🔀")) parts.Add("🔀 the code map and the other PR's diff");
        if (Has("📄")) parts.Add("📄 the spec");
        return $"<sub>{string.Join(" · ", parts)}</sub>";
    }

    /// <summary>"| 🔴 | A failed import deletes the file | Users lose the episode file | `Import.cs:12` |"</summary>
    static string RiskRow(JsonObject k, JsonObject r)
    {
        var marker = Marker((string?)k["impact"]) is { Length: > 0 } m ? m : "•";
        var critical = (bool?)k["onCriticalFlow"] == true ? " (on a flow the PM ranked critical)" : "";
        var who = Cell((string?)k["who"]) is { Length: > 0 } w ? w : "—";
        return $"| {marker} | {Cell((string?)k["text"])}{critical}{Found(k)} | {who} | {Where(k["cites"], r)} |";
    }

    /// <summary>D574: who found a risk and what the check said, after its words: "*(both readers)*", "*(confirmed: …)*",
    /// "*(unconfirmed: …)*". Nothing when there was no second reading.</summary>
    static string Found(JsonObject k)
    {
        var why = Lower(Cell((string?)k["checkWhy"]).TrimEnd('.'));
        var ratings = k["ratings"]?.AsArray().Select(x => Marker((string?)x)).ToList();
        var named = ratings is { Count: 2 } ? $"the readers rated it {ratings[0]} and {ratings[1]}" : (string?)k["found"] == "both" ? "both readers named it" : "one reader named it";
        return (string?)k["check"] switch
        {
            "confirmed" => $" *(confirmed by a check: {why})*",
            "cant-tell" => $" *(unconfirmed: {named}; the check couldn't tell: {why})*",
            "not-checked" => $" *(unconfirmed: {named}; not checked: {why})*",
            _ => (string?)k["found"] == "both" ? " *(both readers)*" : "",
        };
    }

    /// <summary>"🔴 **Data lost or wrong:** A failed import deletes the file. *(AI's reading)* Users lose the episode file.
    /// (`src/App/Import.cs:12`)"</summary>
    static string RiskLine(JsonObject k)
    {
        var sb = new StringBuilder();
        // A coloured marker so the severity shows at a glance (the owner's read of the repost: the bold kind alone went unseen).
        var marker = (string?)k["impact"] switch { "data" => "🔴 ", "broken" => "🟠 ", "cosmetic" => "⚪ ", _ => "" };
        if (ImpactWords((string?)k["impact"]) is { Length: > 0 } words) sb.Append($"{marker}**{words}:** ");
        sb.Append((string?)k["text"]).Append((bool?)k["onCriticalFlow"] == true ? " *(AI's reading; on a flow the PM ranked critical)*" : " *(AI's reading)*");
        if ((string?)k["who"] is { Length: > 0 } who) sb.Append(' ').Append(who);
        return sb.Append(' ').Append(Cites(k["cites"])).ToString();
    }

    static void TestsPart(StringBuilder md, JsonObject r, List<string> setup)
    {
        md.Append("### Tests\n\n");
        var tests = r["tests"] as JsonObject;
        // D563 (1): what the change adds or edits, a fact from the diff, whatever the code map knows.
        var files = tests?["testFiles"]?.AsArray().Select(f => $"`{(string?)f}`").ToList() ?? [];
        // D569 (5): one line: what's added · what to run.
        md.Append(files.Count == 0 ? "Added: none" : $"Added or edited: {string.Join(", ", files)}");
        var toRun = TestsToRun(tests?["pick"] as JsonObject, r["stale"] as JsonArray);
        if (toRun.StartsWith("Tests to run: not known", StringComparison.Ordinal)) { setup.Add(toRun); md.Append('.'); }
        else
        {
            var run = Capital(toRun["Tests ".Length..]).TrimEnd('.');
            // D570, D573: when coverage was recorded on another version of the PR's files the number may be off, so it goes in the
            // box with that said; the body keeps only what is sure.
            var coverageOff = (r["staleInputs"] as JsonArray ?? []).OfType<JsonObject>().Any(x => x["inputs"]?.AsArray().Any(i => (string?)i == "coverage") == true);
            if (coverageOff) { md.Append('.'); setup.Add($"{run} (may be off: the test record is from another version of these files)."); }
            else md.Append(" · ").Append(run).Append('.');
        }
        md.Append("\n\n");
        if ((string?)tests?["notRanked"] is { } nr) setup.Add(Capital(nr) + ".");
        var listed = false;
        foreach (var w in tests?["warnings"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            md.Append($"- ⚠ **Critical behaviour changed with no real test:** {w["area"]} › {w["flow"]}: \"{w["path"]}\" ({w["at"]}), {MarkWords((string)w["mark"]!)}{((bool?)w["unsure"] == true ? " (unsure: the inputs are out of date, see the setup notes)" : "")}\n");
            listed = true;
        }
        // D762: a ruling that this should go or work differently: its tests change in the same pull request.
        foreach (var m in tests?["marked"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            var any = m["tests"]!.AsArray().Count + m["shared"]!.AsArray().Count > 0;
            md.Append(!any || (bool?)m["testsEdited"] == true ? $"- {m["word"]}: {m["flow"]}. {m["why"]} {m["todo"]}\n" : $"- ⚠ **{m["word"]}, and this change edits none of them:** {m["flow"]}. {m["why"]} {m["todo"]}\n");
            listed = true;
        }
        foreach (var n in tests?["notes"]?.AsArray().OfType<JsonObject>() ?? []) { md.Append($"- {n["area"]} › {n["flow"]}: \"{n["path"]}\": {n["why"]}\n"); listed = true; }
        foreach (var i in tests?["important"]?.AsArray().OfType<JsonObject>() ?? []) { md.Append($"- also changed, {MarkShort((string)i["mark"]!)}: {i["area"]} › {i["flow"]}: \"{i["path"]}\" (ranked important)\n"); listed = true; }
        if ((int?)tests?["counts"]?["criticalTested"] is > 0 and var tested) { md.Append($"- Changed critical behaviours a test checks ✅: {tested}\n"); listed = true; }
        if (listed) md.Append('\n');
        var flags = r["testChanges"]?.AsArray().Count ?? 0;
        if (flags > 0) md.Append($"**Tests whose expected result changed:** {flags}, each on its line: confirm the test was wrong, not the code.\n\n");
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
        // D609: what CI runs for this pick, read as `ci tests` reads it, so the two never disagree.
        var runs = TestPick.Runs(pick);
        var ciAll = runs.BlindAll ? " CI runs all of them, since no test could be tied to the change." : "";
        if (suite == 0)
        {
            var classes = runs.Classes.Count;
            // D563 (1): "0 test classes" read as untested; with no coverage and no class linked, it isn't known.
            if (level < 3 && classes == 0) return "Tests to run: not known. No test coverage is recorded and the code map links no test class to the changed code." + ciAll;
            return $"Tests to run: {(level >= 3 ? "all of them" : $"{N(classes)} test class(es) the code map links to the change")} (no test coverage recorded, so the number of tests isn't known).";
        }
        if (level >= 3)
        {
            var why = pick["rules"]?.AsArray().OfType<JsonObject>().Select(x => (string?)x["why"]).OfType<string>().Distinct(StringComparer.Ordinal).ToList() ?? [];
            return $"Tests to run: all {N(suite)}, because the change sits on code much of the app runs{(why.Count > 0 ? $" ({string.Join("; ", why)})" : "")}.";
        }
        if (picked == 0)
        {
            // D609: classes coverage never ran but the code map reaches still run in CI: said, never "none".
            if (runs.Run == "some")
                return $"Tests to run: {N(runs.Classes.Count)} test class(es) the code map links to the change (test coverage never ran them, so the number of tests isn't known).";
            var outOfDate = (pick["blindSpots"]?.AsArray().OfType<JsonObject>() ?? []).Any(b => ((string?)b["why"] ?? "").Contains("another commit", StringComparison.Ordinal) || ((string?)b["why"] ?? "").Contains("doesn't know yet", StringComparison.Ordinal))
                || (stale ?? []).Any(s => ((string?)s ?? "") is var t && (t.Contains("code map", StringComparison.Ordinal) || t.Contains("coverage", StringComparison.Ordinal)));
            if (outOfDate) return "Tests to run: not known. No test could be tied to the changed code, because the code map and test coverage were made at another commit and these files changed since." + ciAll;
            if ((bool?)pick["raisedByBlindSpots"] == true) return "Tests to run: not known. No test could be tied to the changed code, and the code map can't see every caller of it." + ciAll;
            return "Tests to run: none. No test in the suite runs the changed code or the code that calls it.";
        }
        var sb = new StringBuilder($"Tests to run: {N(picked)} of {N(suite)}, the ones that run the changed code");
        if (level >= 2) sb.Append(" and the code that calls it");
        if (runs.FromGraph > 0) sb.Append($", and {N(runs.FromGraph)} more test class(es) the code map links to it that test coverage never ran");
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

    internal static string RulingWords(string? ruling) => ruling switch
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

    /// <summary>D563 (1): cites grouped by file, each file once with its line numbers: (`src/App/Orders.cs:3, 12`, `src/App/Queue.cs:4`).</summary>
    static string Cites(JsonNode? cites)
    {
        var byFile = new List<(string File, SortedSet<int> Lines, List<string> Odd)>();
        foreach (var c in cites?.AsArray().Select(c => (string?)c).OfType<string>() ?? [])
        {
            var at = Split(c);
            var file = at?.File ?? c;
            var entry = byFile.FirstOrDefault(x => x.File == file);
            if (entry.File is null) { entry = (file, [], []); byFile.Add(entry); }
            if (at is { } x) entry.Lines.Add(x.Line); else if (!entry.Odd.Contains(c)) entry.Odd.Add(c);
        }
        var parts = byFile.SelectMany(f => (f.Lines.Count > 0 ? [$"`{f.File}:{string.Join(", ", f.Lines)}`"] : Array.Empty<string>()).Concat(f.Odd.Select(o => $"`{o}`")));
        return $"({string.Join(", ", parts)})";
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
