using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Spec.Tests;

namespace Stangent.Tickets.Review;

public static partial class PrReview
{
    // ---- summary and Markdown (D560, D561 (4), D563: what's worth checking first, ranked; setup notes last) -----------------

    /// <summary>The review's last line before the line comments (D563 (1)): the one place it says what it isn't.</summary>
    public const string Footer = "_Stangent points at risk; it never says whether the code is right and never blocks._";

    /// <summary>One thing worth checking, for the top line: its rank (lower is worse), its words and where it comes from.</summary>
    sealed record Worth(int Rank, string Text, string Tag);

    /// <summary>The AI's risks the review ranks (D563 (2)): not cosmetic, data first, then broken, a risk on a critical flow
    /// first within its kind; a risk with no rating last.</summary>
    static List<JsonObject> RankedRisks(JsonObject r) =>
        [.. (r["explain"]?["risks"]?.AsArray().OfType<JsonObject>() ?? []).Where(k => (string?)k["impact"] != "cosmetic")
            .Select((k, i) => (k, i)).OrderBy(x => RiskRank(x.k)).ThenBy(x => x.i).Select(x => x.k)];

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
            all.Add(new Worth(-1, $"goes against the PM's rule \"{a["rule"]}\": {a["text"]}", "AI's reading of the PM's rules"));
        foreach (var k in RankedRisks(r))
        {
            var impact = (string?)k["impact"];
            all.Add(new Worth(RiskRank(k), (string?)k["text"] ?? "",
                impact is "data" or "broken" ? $"AI's reading: {ImpactWords(impact).ToLowerInvariant()}" : "AI's reading"));
        }
        foreach (var w in r["tests"]?["warnings"]?.AsArray().OfType<JsonObject>() ?? [])
            all.Add(new Worth(2, $"a critical behaviour changed with no real test: {w["area"]} › {w["flow"]}", "the PM's ranking and the tests"));
        foreach (var f in r["testChanges"]?.AsArray().OfType<JsonObject>() ?? [])
            all.Add(new Worth(6, $"a test's expected result changed at `{f["at"]}`", "the diff"));
        var comments = r["lineComments"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        if ((bool?)r["standards"]?["checked"] == true)
            foreach (var c in comments.Where(c => (string?)c["kind"] == PrStandards.Kind))
                all.Add(new Worth(7, $"a rule finding at `{c["at"]}`", "AI's reading of the repo's rules"));
        foreach (var c in comments.Where(c => (string?)c["kind"] == "linter"))
            all.Add(new Worth(8, $"a linter finding at `{c["at"]}`", "the repo's linter"));
        foreach (var i in r["impact"]?["rulings"]?["items"]?.AsArray().OfType<JsonObject>() ?? [])
            all.Add(new Worth(9, $"the spec says \"{i["quote"]}\"", "spec"));
        foreach (var p in OtherPrs(r))
            all.Add(new Worth(10, $"another open PR, #{p["number"]}, changes {(((string?)p["overlaps"]![0]!["kind"]) == "sameFile" ? "the same file" : "related code")}", "open PRs"));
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
        var parts = new List<string>();
        if (against > 0) parts.Add($"{against} PM rule(s) the change seems to go against");
        if (risks > 0) parts.Add($"{risks} risk(s) named by AI");
        if (warnings > 0) parts.Add($"{warnings} critical behaviour(s) changed with no real test");
        if (flags > 0) parts.Add($"{flags} test expectation change(s)");
        if (rules > 0) parts.Add($"{rules} rule finding(s) by AI");
        if (linters > 0) parts.Add($"{linters} linter finding(s)");
        if (rulings > 0) parts.Add($"{rulings} spec ruling(s) to keep to");
        if (others > 0) parts.Add($"{others} other open PR(s) on the same code");
        var total = against + risks + warnings + flags + rules + linters + rulings + others;
        if (total == 0)
            return (bool?)r["explain"]?["explained"] == true ? "Nothing found worth checking." : "Nothing found worth checking (the change wasn't read by AI).";
        var worst = WorthChecking(r).FirstOrDefault();
        var line = $"{total} {(total == 1 ? "thing" : "things")} worth checking ({string.Join(", ", parts)}).";
        return worst is null ? line : $"{line} Worst: {Lower(worst.Text.Trim().TrimEnd('.'))} ({worst.Tag}).";
    }

    /// <summary>D563 (1): one ⚠ line under the top line when an input was made at another commit, naming the sections it may
    /// throw off; the details stay in the setup notes. Null when none was.</summary>
    internal static string? StaleWarning(JsonArray? staleInputs)
    {
        // D565 (3): from `staleInputs`, which holds an input only when the PR's own files differ at its commit.
        var sentences = new List<string>();
        foreach (var s in staleInputs?.OfType<JsonObject>() ?? [])
        {
            var names = s["inputs"]?.AsArray().Select(x => (string?)x ?? "").ToList() ?? [];
            if (names.Count == 0) continue;
            var nouns = And([.. names.Select(n => InputWords(n).Noun)]);
            var sections = names.SelectMany(n => InputWords(n).Sections).ToHashSet(StringComparer.Ordinal);
            var ordered = And([.. new[] { "Where it runs", "What could break", "Tests" }.Where(sections.Contains).Select(x => $"**{x}**")]);
            var list = (s["files"]?.AsArray() ?? []).Select(f => (string?)f ?? "").ToList();
            var files = Files(list);
            var plural = names.Count > 1 || names[0] == "flows";
            sentences.Add((string?)s["when"] switch
            {
                "ahead" => $"`{(string?)s["baseRef"] ?? "main"}` changed {files} since this PR started, so {ordered} may be off: rebase and the review reruns.",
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
        md.Append("## Stangent review\n\n").Append((string?)r["summary"]).Append('\n');
        if (StaleWarning(r["staleInputs"] as JsonArray) is { } warn) md.Append('\n').Append(warn).Append('\n');
        md.Append('\n');
        foreach (var s in r["stale"]?.AsArray() ?? []) setup.Add($"⚠ Unsure: {(string?)s}");

        WhatChanged(md, r["explain"] as JsonObject, setup);
        WhereItRuns(md, r["touches"] as JsonObject, setup);
        WhatCouldBreak(md, r, setup);
        OtherPrsPart(md, r["otherPrs"] as JsonObject, setup);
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

        if (setup.Count > 0)
        {
            md.Append("### Setup notes\n\n");
            foreach (var s in setup) md.Append("- ").Append(s).Append('\n');
            md.Append('\n');
        }
        // D565 (2): the `main` the change was laid on.
        if ((string?)r["reviewedAgainst"]?["commit"] is { Length: > 0 } against)
            md.Append((string?)r["reviewedAgainst"]?["ref"] is { } refName ? $"Reviewed against `{refName}` at {Short(against)}.\n\n" : $"Reviewed against the code at {Short(against)}.\n\n");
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

    /// <summary>D564 (2), D566: other open PRs on the same code, strongest first, only when there are any; else a setup note.</summary>
    static void OtherPrsPart(StringBuilder md, JsonObject? others, List<string> setup)
    {
        if (others is null) return;
        var prs = others["prs"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        if ((bool?)others["checkedPrs"] != true) { setup.Add($"Other open PRs not checked: {(string?)others["why"]}."); return; }
        if (prs.Count == 0)
        {
            setup.Add((int?)others["checked"] is > 0 and var n ? $"No other open PR changes this code or code next to it ({n} checked)." : "No other open PR merges into the same branch.");
            return;
        }
        md.Append("### Other open PRs\n\n");
        foreach (var p in prs)
        {
            var kind = (string?)p["overlaps"]?[0]?["kind"];
            var source = kind == "sameFile" ? "their diff" : kind is "addsCall" or "weAddCall" ? "their diff, guessed" : "code map and their diff";
            md.Append("- ").Append((string?)p["words"]).Append($" *({source})*\n");
        }
        md.Append('\n');
    }

    static void WhatChanged(StringBuilder md, JsonObject? explain, List<string> setup)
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
        if (changes.Count == 0) md.Append("No change explained.\n");
        foreach (var c in changes)
            md.Append("- **Before:** ").Append((string?)c["before"]).Append("  \n  **After:** ").Append((string?)c["after"]).Append(' ').Append(Cites(c["cites"])).Append('\n');
        md.Append('\n');
    }

    /// <summary>D563 (1): only the flows the change touches itself; those reaching it through shared code as one count.</summary>
    static void WhereItRuns(StringBuilder md, JsonObject? touches, List<string> setup)
    {
        md.Append("### Where it runs\n\n");
        if (touches is null) { md.Append("Not known.\n\n"); return; }
        if ((string?)touches["found"] == "no-flows")
        {
            md.Append("Not known: the app's flows aren't built here.\n\n");
            setup.Add(Capital((string?)touches["why"] ?? "") + ".");
            return;
        }
        var flows = (touches["areas"]?.AsArray().OfType<JsonObject>() ?? [])
            .SelectMany(a => a["flows"]!.AsArray().OfType<JsonObject>().Select(f => (Area: (string?)a["area"], Flow: f))).ToList();
        if (flows.Count == 0) { md.Append("Not placed on any flow of the app the code map knows; that doesn't mean nothing runs it.\n\n"); return; }
        foreach (var (area, f) in flows.Where(x => x.Flow["through"] is null))
            md.Append("- ").Append(FlowWords((string?)f["kind"] ?? "", (string?)f["name"] ?? "", bold: true))
                .Append($" ({area}{(f["rank"] is { } rank ? $", ranked {rank} by the PM" : "")}): ").Append(HowWords(f)).Append('\n');
        var through = flows.Where(x => x.Flow["through"] is not null).ToList();
        if (through.Count > 0)
        {
            var critical = through.Count(x => (string?)x.Flow["rank"] == TestPages.Critical);
            var direct = through.Count < flows.Count;
            md.Append(direct ? "\n" : "").Append(through.Count == 1 ? $"1 {(direct ? "other " : "")}flow reaches" : $"{through.Count} {(direct ? "other " : "")}flows reach")
                .Append(direct ? " the changed code only through the shared code above" : " the changed code only through shared code")
                .Append(critical > 0 ? $" ({critical} ranked critical by the PM)" : "").Append(".\n");
        }
        md.Append('\n');
    }

    /// <summary>D563: the AI's risks ranked (data, then broken; a critical flow's first within each) and the PM's rulings, then
    /// "Also": cosmetic risks and what the code map knows about callers. Value chains and the reach count stay in the JSON.</summary>
    static void WhatCouldBreak(StringBuilder md, JsonObject r, List<string> setup)
    {
        md.Append("### What could break\n\n");
        var explained = (bool?)r["explain"]?["explained"] == true;
        var risks = RankedRisks(r);
        // D567: a change that seems to go against a PM ruling comes first, above every data risk.
        var against = Against(r);
        foreach (var a in against)
            md.Append($"- ⚖️ **Goes against the PM's rule** \"{a["rule"]}\"{(a["section"] is { } sec ? $" ({sec})" : "")}: {a["text"]} *(AI's reading of the PM's rules)* {Cites(a["cites"])}\n");
        foreach (var k in risks) md.Append("- ").Append(RiskLine(k)).Append('\n');

        var impact = r["impact"] as JsonObject;
        var rulings = impact?["rulings"] as JsonObject;
        var items = rulings?["items"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        foreach (var i in items)
            md.Append($"- The spec says \"{i["quote"]}\"{(i["section"] is { } s ? $" ({s})" : "")}, and {RulingWords((string?)i["ruling"])}: check the change keeps to it. *(spec)*\n");
        if ((string?)rulings?["found"] == "none" && (string?)rulings["why"] is { } none) setup.Add(Capital(none) + ".");
        if ((string?)rulings?["flowsLeftOut"] is { } leftOut) setup.Add($"Spec rulings: {leftOut}.");
        var cosmetic = r["explain"]?["risks"]?.AsArray().OfType<JsonObject>().Where(k => (string?)k["impact"] == "cosmetic").ToList() ?? [];
        if (risks.Count == 0 && items.Count == 0 && against.Count == 0)
            md.Append(!explained ? "No risk named: the change wasn't read by AI.\n"
                : cosmetic.Count > 0 ? "The AI named only cosmetic ones, under **Also**.\n" : "No risk named by AI.\n");

        var also = new List<string>();
        foreach (var k in cosmetic) also.Add("- " + RiskLine(k));
        var deps = impact?["dependents"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        var more = (int?)impact?["more"] ?? 0;
        var all = deps.Count + more;
        if (impact is not null && all == 0) also.Add("- Nothing outside this change calls the changed code directly, as far as the code map sees. *(code map)*");
        else if (all > 3)
        {
            var areas = deps.Select(d => (string?)d["area"] is null or "on no flow" ? "code on no known flow" : (string)d["area"]!).Distinct(StringComparer.Ordinal).ToList();
            var moreAreas = (int?)impact?["moreAreas"] ?? 0;
            if (moreAreas > 0) areas.Add($"{moreAreas} other part(s) of the app");
            also.Add($"- {all} places outside this change call the changed code directly, in {And(areas)}. *(code map)*");
        }
        else if (all > 0)
        {
            var lines = new StringBuilder(all == 1 ? "- Only one place outside this change calls the changed code directly:" : $"- {all} places outside this change call the changed code directly:");
            foreach (var d in deps)
                lines.Append($"\n  - `{ShortName((string)d["name"]!)}`{(d["at"] is { } at ? $" (`{at}`" : " (")}{PlaceWords(d)}) calls `{d["calls"]}` *(code map, {((string?)d["mark"] == "✅" ? "proven" : "guessed")} link)*");
            also.Add(lines.ToString());
        }
        foreach (var u in impact?["unsure"]?.AsArray().OfType<JsonObject>() ?? [])
            also.Add($"- Callers of `{ShortName((string?)u["name"] ?? "")}` may be missing: something reaches it in a way the code map can't follow (reflection, a name in a string). *(code map)*");
        if (also.Count > 0)
        {
            md.Append("\n**Also**\n\n");
            foreach (var a in also) md.Append(a).Append('\n');
        }
        md.Append('\n');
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
        md.Append(files.Count == 0 ? "Tests added: none." : $"Tests added or edited: {string.Join(", ", files)}.");
        var toRun = TestsToRun(tests?["pick"] as JsonObject, r["stale"] as JsonArray);
        if (toRun.StartsWith("Tests to run: not known", StringComparison.Ordinal)) setup.Add(toRun);
        else md.Append(' ').Append(toRun);
        md.Append("\n\n");
        if ((string?)tests?["notRanked"] is { } nr) setup.Add(Capital(nr) + ".");
        var listed = false;
        foreach (var w in tests?["warnings"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            md.Append($"- ⚠ **Critical behaviour changed with no real test:** {w["area"]} › {w["flow"]}: \"{w["path"]}\" ({w["at"]}), {MarkWords((string)w["mark"]!)}{((bool?)w["unsure"] == true ? " (unsure: the inputs are out of date, see the setup notes)" : "")}\n");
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
        if (suite == 0)
        {
            var classes = (pick["targeted"]?.AsArray().Count ?? 0) + (level >= 2 ? pick["related"]?.AsArray().Count ?? 0 : 0);
            // D563 (1): "0 test classes" read as untested; with no coverage and no class linked, it isn't known.
            if (level < 3 && classes == 0) return "Tests to run: not known. No test coverage is recorded and the code map links no test class to the changed code.";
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
            if (outOfDate) return "Tests to run: not known. No test could be tied to the changed code, because the code map and test coverage were made at another commit and these files changed since.";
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
