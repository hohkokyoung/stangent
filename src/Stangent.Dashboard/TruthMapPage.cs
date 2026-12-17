using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Spec.Fsd;
using Stangent.Spec.Groups;
using Stangent.Spec.Tests;

namespace Stangent.Dashboard;

/// <summary>
/// The truth map page's data (D673, D674), cut from <c>specs/fsd/&lt;doc&gt;/truth-map.json</c> (contract <c>truth-map</c> v3)
/// by code: one list per FSD chapter, each section one row with one status, its findings in words for when the row is
/// opened. Read only; nothing here writes. The page draws it and decides nothing.
/// </summary>
public static class TruthMapPage
{
    /// <summary>A row's one status word, as the page shows it (DESIGN.md's Status words).</summary>
    public const string RulingNeeded = "ruling-needed", WordsNeeded = "words-needed", Settled = "settled", NotChecked = "not-checked",
        // D694: a page the FSD leaves out (D676) has nothing to settle: its own word, never "Settled".
        OutOfScope = "out-of-scope";

    /// <summary>The page for <paramref name="map"/>; <paramref name="project"/> names the app in the subtitle.</summary>
    /// <param name="features">D762: which feature each ruling on code no section covers sits with, as <c>stangent groups</c> decided;
    /// null when the app's behaviours can't be read, and they are then one list, as before.</param>
    /// <param name="lines">D803: the FSD's lines as they are asked about one by one (<see cref="FsdSentences.ForPage"/>), so each sentence has a
    /// page of its own; null when they can't be read, and no sentence opens.</param>
    public static JsonObject Build(JsonObject map, string project, Features? features = null, ILookup<string, FsdSentences.PageLine>? lines = null)
    {
        var doc = (string?)map["doc"] ?? "";
        var all = (map["undocumented"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        BehaviourGroups.RulingPlace? PlaceOf(JsonObject e) => features?.Groups.Rulings.GetValueOrDefault(TestPages.RulingKey(doc, e["key"] as JsonObject));
        // D762: what a feature of this FSD holds, and what no feature does.
        var ofSection = all.Where(e => PlaceOf(e)?.Group?.Section?.Doc == doc).ToLookup(e => PlaceOf(e)!.Group!.Section!.Id);
        var ofFeature = all.Where(e => PlaceOf(e)?.Group is { Section: null }).ToLookup(e => PlaceOf(e)!.Group!.Id);
        var unplaced = all.Where(e => PlaceOf(e)?.Group is not { } g || g.Section is { } s && s.Doc != doc).ToList();
        JsonObject Found(JsonObject e) => About(Finding(e), e, features);
        var sections = (map["sections"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var chapters = new JsonArray();
        JsonArray? rows = null;
        int counted = 0, settled = 0;
        var waiting = new JsonArray();

        for (var i = 0; i < sections.Count; i++)
        {
            var s = sections[i];
            var level = (int?)s["level"] ?? 1;
            var hasChildren = i + 1 < sections.Count && ((int?)sections[i + 1]["level"] ?? 1) > level;
            var number = (string?)s["section"] ?? "";
            var title = (string?)s["title"] ?? "";
            if (level == 1 || rows is null)
            {
                rows = [];
                chapters.Add((JsonNode)new JsonObject
                {
                    ["number"] = level == 1 ? number : "", ["title"] = level == 1 ? title : "Sections", ["extra"] = false, ["rows"] = rows,
                });
            }
            var entries = (s["entries"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            // A heading whose sentences all sit in the sections under it has nothing of its own to show or count.
            var moved = ofSection[(string?)s["sectionId"] ?? ""].ToList();
            if (entries.Count == 0 && moved.Count == 0 && hasChildren) continue;
            var whole = level == 1;   // the chapter heading names it already (the mockup: "The chapter as a whole")
            // One whose whole feature the PM put into the FSD here goes with that sentence.
            var row = Row((string?)s["sectionId"] ?? number, number, title, whole, [.. entries.Select(Found), .. moved.Select(e => PlaceOf(e)!.Feature is null ? Housed(Found(e)) : Follows(Found(e), FollowsWords))]);
            // D723, D724: the section's own sentences as the FSD has them (the committed text, D380), each with its mark.
            row["sentences"] = SentenceMarks((string?)s["text"] ?? "", row["findings"]!.AsArray().OfType<JsonObject>().ToList());
            if (lines is not null) Pages(row["sentences"]!.AsArray(), (string)row["key"]!, [.. lines[(string)row["key"]!]]);
            // D733: The text tab shows the section clean, laid out as the FSD page lays it out; marks stay in Rulings.
            row["blocks"] = FsdReading.SectionBlocks((string?)s["text"] ?? "");
            rows.Add((JsonNode)row);
            counted++;
            if ((string)row["sectionStatus"]! == Settled) settled++;
            if ((string)row["sectionStatus"]! == RulingNeeded) waiting.Add((JsonNode)Waiting(row, number, title));
        }

        // The code no section covers: its own list after the chapters, not counted among the sections. D676: what sits on a page
        // fsd.scope leaves out is listed apart, one row per page, never waiting and never counted.
        var undocumented = unplaced.Where(e => (bool?)e["notInScope"] != true).ToList();
        var outOfScope = unplaced.Where(e => (bool?)e["notInScope"] == true).ToList();
        if (undocumented.Count > 0)
        {
            var row = Row("undocumented", "", "App behaviour the FSD doesn't cover", false, [.. undocumented.Select(Found)]);
            // D727 (5): what no section says is a backlog, not waiting on the PM: its count is shown grey, never in "Needs you".
            row["backlog"] = true;
            chapters.Add((JsonNode)new JsonObject { ["number"] = "", ["title"] = "Not in any section", ["extra"] = true, ["rows"] = new JsonArray(row) });
            if ((string)row["sectionStatus"]! == RulingNeeded) waiting.Add((JsonNode)Waiting(row, "", "the code no section covers"));
        }
        if (outOfScope.Count > 0)
        {
            // D679: under the heading the app's own menu lists each page under, headings A–Z, pages with none last ("Other pages");
            // with no heading at all the list reads as before, one flat row per page.
            var pages = outOfScope.GroupBy(e => (Address: (string?)e["page"]?["address"] ?? "", Title: (string?)e["page"]?["title"] ?? "",
                    Group: (string?)e["page"]?["group"]))
                .OrderBy(g => g.Key.Group is null ? 1 : 0).ThenBy(g => g.Key.Group, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.Key.Title, StringComparer.Ordinal).ThenBy(g => g.Key.Address, StringComparer.Ordinal).ToList();
            var grouped = pages.Any(g => g.Key.Group is not null);
            // Two pages the app titles alike under one heading (Kavita's "Metadata Controls", when no heading tells them apart)
            // are told apart by their address.
            var alike = pages.GroupBy(g => (g.Key.Group, g.Key.Title)).Where(t => t.Count() > 1).Select(t => t.Key).ToHashSet();
            chapters.Add((JsonNode)new JsonObject
            {
                ["number"] = "", ["title"] = "Not in scope: pages the FSD leaves out", ["extra"] = true,
                ["rows"] = new JsonArray([.. pages.Select(g =>
                {
                    var row = Row("not-in-scope:" + g.Key.Address, "",
                        alike.Contains((g.Key.Group, g.Key.Title)) ? $"{g.Key.Title} ({g.Key.Address})" : g.Key.Title, false, [.. g.Select(Found)]);
                    row["sectionStatus"] = OutOfScope;
                    if (grouped) row["group"] = g.Key.Group ?? OtherPages;
                    return (JsonNode)row;
                })]),
            });
        }

        var commit = (string?)map["review"]?["commit"];
        return new JsonObject
        {
            ["doc"] = (string?)map["doc"], ["title"] = (string?)map["title"], ["project"] = project,
            ["commit"] = commit is { Length: >= 7 } ? commit[..7] : commit,
            ["sections"] = counted, ["settled"] = settled,
            ["waiting"] = waiting,
            ["chapters"] = chapters,
            ["features"] = features is null ? null : new JsonArray([.. features.Groups.Groups.Where(g => g.Section is null).Select(g => (JsonNode)Feature(g, [.. ofFeature[g.Id]], features))]),
        };
    }

    /// <summary>D762: where each ruling belongs, and which features the project's own <c>fsd.scope</c> leaves out.</summary>
    /// <param name="StartsAt">D764: the behaviours that start on a code line ("a.html:52"): a finding citing it is about them.</param>
    public sealed record Features(BehaviourGroups.Result Groups, IReadOnlySet<string> LeftOut, ILookup<string, string> StartsAt)
    {
        /// <summary>Read from the repo; null when there are no flows to read.</summary>
        public static Features? Read(StangentRepo repo)
        {
            try
            {
                var map = TestPages.Load(repo.Root);
                var groups = map.Features;
                return new Features(groups, groups.Groups.Where(g => g.Section is null && BehaviourGroups.LeftOut(map, groups, g, repo.Config.Fsd.Scope)).Select(g => g.Id).ToHashSet(StringComparer.Ordinal),
                    map.Areas.SelectMany(a => a.Flows).Where(f => !f.IsShared).SelectMany(f => (f.Starts ?? []).Select(at => (at, f.Id))).ToLookup(x => x.at, x => x.Id, StringComparer.Ordinal));
            }
            catch (StangentException e) when (e.Code == "no_flows") { return null; }
        }
    }

    /// <summary>D764: the review names a button by its words and its line, the flows by what it runs: the same button when it is the same
    /// line, so the page lists it once. Only what the FSD doesn't mention: a finding on a sentence cites lines of many things.</summary>
    static JsonObject About(JsonObject f, JsonObject e, Features? features)
    {
        if (features is null || (string)f["kind"]! != "not-in-fsd") return f;
        var flows = f["flows"]!.AsArray();
        var lines = (e["evidence"] as JsonArray ?? []).Select(v => (string?)v).OfType<string>();
        foreach (var id in lines.SelectMany(l => features.StartsAt[l]).Distinct(StringComparer.Ordinal).Where(id => !flows.Any(x => (string?)x == id)).ToList()) flows.Add((JsonNode)id);
        return f;
    }

    public const string FollowsWords = "Goes with the answer on the whole feature";

    /// <summary>D762: a feature the FSD has no section for: the one question on it (its entry when the PM answered, else asked here),
    /// and the rulings on what is in it. Those nobody answered on their own go with the feature's answer, so a feature asks once.</summary>
    static JsonObject Feature(BehaviourGroups.Group g, List<JsonObject> entries, Features features)
    {
        var key = OwnRulings.Feature + g.Id;
        var own = entries.FirstOrDefault(e => (string?)e["key"]?["link"] == key);
        var leftOut = own is null && features.LeftOut.Contains(g.Id);
        var question = Finding(own ?? new JsonObject { ["state"] = "undocumented", ["standing"] = "blank", ["key"] = new JsonObject { ["section"] = null, ["link"] = key }, ["notes"] = new JsonArray("The FSD says nothing about it.") });
        if (leftOut) { question["waiting"] = false; question["ruling"] = "Left out of the FSD by this project's settings (fsd.scope)"; }
        var row = Row(g.Id, "", g.Title, false, [.. entries.Where(e => e != own).Select(e => Follows(About(Finding(e), e, features), FollowsWords))]);
        row["need"] = (int)row["need"]! + ((bool)question["waiting"]! || (bool)question["needsWords"]! ? 1 : 0);
        return new JsonObject { ["id"] = g.Id, ["title"] = g.Title, ["screen"] = g.Screen, ["menu"] = g.Menu, ["part"] = g.Part, ["leftOut"] = leftOut, ["question"] = question, ["row"] = row };
    }

    /// <summary>D782: listed under a section of the FSD, so its sentence goes in there at the save (<see cref="FsdWrite.Homes"/>): no section to ask for.</summary>
    static JsonObject Housed(JsonObject f)
    {
        if ((bool)f["needsPlace"]!) (f["needsPlace"], f["needsWords"]) = (false, false);
        return f;
    }

    /// <summary>D762: a finding with no answer of its own, under an answer that covers it: nothing to do here, said so.</summary>
    static JsonObject Follows(JsonObject f, string words)
    {
        if ((string)f["standing"]! != "blank") return f;
        (f["follows"], f["waiting"], f["needsWords"], f["ruling"]) = (true, false, false, words);
        (f["by"], f["on"], f["committed"]) = (null, null, null);   // who once kept it without a word isn't who answers now
        return f;
    }

    static JsonObject Row(string key, string number, string title, bool whole, List<JsonObject> findings)
    {
        // The person's job first (DESIGN.md rule 1): what waits for a ruling, then what differs, then the rest.
        var ordered = findings.Select((f, i) => (f, i))
            .OrderBy(x => (bool)x.f["waiting"]! ? 0 : 1).ThenBy(x => KindOrder((string)x.f["kind"]!)).ThenBy(x => x.i)
            .Select(x => (JsonNode)x.f).ToList();
        var needsRuling = findings.Any(f => (bool)f["waiting"]!);
        var needsWords = findings.Any(f => (bool)f["needsWords"]!);
        return new JsonObject
        {
            ["key"] = key, ["number"] = number, ["title"] = title, ["whole"] = whole,
            ["sectionStatus"] = Status(needsRuling, needsWords, findings.Count),
            // D727 (1): the one count of what waits on the PM here: rulings waiting plus kept findings owing the FSD's words.
            ["need"] = findings.Count(f => (bool)f["waiting"]! || (bool)f["needsWords"]!),
            ["why"] = Why(findings),
            ["needsRuling"] = needsRuling, ["needsWords"] = needsWords,
            ["differsOrMissing"] = findings.Any(f => (string)f["kind"]! is "differs" or "not-in-app" && (bool?)f["takenOut"] != true),
            ["findings"] = new JsonArray([.. ordered]),
        };
    }

    /// <summary>
    /// D680: why a row has its status, in one line under its name: "3 of 5 findings wait for a ruling"; "2 findings, both
    /// answered by Planter PM on 18 Nov 2026"; with some never asked (a listed control, a page not in scope) or a draft, so.
    /// </summary>
    public static string Why(List<JsonObject> findings)
    {
        var n = findings.Count;
        if (n == 0) return "No code found to compare these sentences with.";
        string Findings(int k) => k == 1 ? "1 finding" : $"{k} findings";
        var waiting = findings.Count(f => (bool)f["waiting"]!);
        if (waiting > 0) return n == 1 ? "Its one finding waits for a ruling." : $"{waiting} of {n} findings wait for a ruling.";
        // D760: a ruling that the app is right isn't finished while the FSD still says the old thing.
        var old = findings.Count(f => (string?)f["oldWords"] == "owed");
        var homeless = findings.Count(f => (bool?)f["needsPlace"] == true);
        var words = findings.Count(f => (bool)f["needsWords"]!) - old - homeless;
        var owed = new List<string>();
        if (words > 0) owed.Add($"{(words == 1 ? "1 kept finding still needs" : $"{words} kept findings still need")} the PM's words of what the code should do.");
        if (homeless > 0) owed.Add($"{(homeless == 1 ? "1 sentence has" : $"{homeless} sentences have")} no section of the FSD to go in yet.");
        if (old > 0) owed.Add($"The FSD still has the old words in {(old == 1 ? "1 place" : $"{old} places")} where the app was ruled right.");
        if (owed.Count > 0) return string.Join(' ', owed);
        var answered = findings.Where(f => (string?)f["by"] is not null).ToList();
        var line = Findings(n);
        if (answered.Count > 0)
        {
            var people = answered.GroupBy(f => (string)f["by"]!).OrderByDescending(g => g.Max(f => (string?)f["on"] ?? ""), StringComparer.Ordinal)
                .Select(g => g.Key).ToList();
            var who = people.Count switch { 1 => people[0], 2 => $"{people[0]} and {people[1]}", _ => $"{people[0]}, {people[1]} and {people.Count - 2} more" };
            var dates = answered.Select(f => (string?)f["on"]).OfType<string>().Distinct().ToList();
            var when = dates.Count == 0 ? "" : dates.Count == 1 ? $" on {Day(dates[0])}" : $", latest {Day(dates.Max(StringComparer.Ordinal)!)}";
            line += answered.Count == n
                ? (n == 1 ? $", answered by {who}{when}" : n == 2 ? $", both answered by {who}{when}" : $", all answered by {who}{when}")
                : $": {answered.Count} answered by {who}{when}";
        }
        var notAsked = n - answered.Count;
        if (notAsked > 0) line += answered.Count == 0 ? (n == 1 ? ", not asked: nothing to answer now" : ", none asked: nothing to answer now") : $"; {notAsked} not asked";
        var drafts = findings.Count(f => (bool?)f["committed"] == false);
        if (drafts > 0) line += $"; {(drafts == 1 ? "1 answer is" : $"{drafts} answers are")} not saved yet";
        return line + ".";
    }

    static string Day(string iso) => DateOnly.TryParseExact(iso, "yyyy-MM-dd", out var d) ? d.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) : iso;

    /// <summary>D679: the heading for pages the app's menu lists under no heading, when others have one.</summary>
    public const string OtherPages = "Other pages";

    /// <summary>The status rule (D674): a finding waiting for a ruling, then words still owed, then anything compared.</summary>
    public static string Status(bool needsRuling, bool needsWords, int findings) =>
        needsRuling ? RulingNeeded : needsWords ? WordsNeeded : findings > 0 ? Settled : NotChecked;

    static int KindOrder(string kind) => kind switch
    {
        "differs" => 0, "not-in-app" => 1, "not-in-fsd" => 2, "not-a-match" => 3, _ => 4,
    };

    static JsonObject Waiting(JsonObject row, string number, string title)
    {
        var first = row["findings"]!.AsArray().OfType<JsonObject>().First(f => (bool)f["waiting"]!);
        var count = row["findings"]!.AsArray().OfType<JsonObject>().Count(f => (bool)f["waiting"]!);
        return new JsonObject
        {
            ["key"] = (string?)row["key"], ["number"] = number, ["title"] = title,
            ["what"] = count == 1 ? WaitingWords(first) : $"{count} findings wait for a ruling.",
        };
    }

    static string WaitingWords(JsonObject f) => (string)f["standing"]! switch
    {
        "flagged" => "A ruling needs another look.",
        "not-found" => "The last review didn't find a ruled finding again.",
        "unconfirmed" => "A match waits to be confirmed.",
        _ => (string)f["kind"]! switch
        {
            "differs" => "The FSD and the app disagree.",
            "not-in-app" => "The FSD says it; the app doesn't do it.",
            "not-in-fsd" => "The app does something the FSD doesn't say.",
            _ => "A finding waits for a ruling.",
        },
    };

    /// <summary>Whether an entry waits for the PM's ruling. A listed control nobody has ruled on is asked only when a ticket
    /// lands on it (D414): it isn't waiting now; nor is anything on a page the FSD leaves out.</summary>
    public static bool IsWaiting(JsonObject e) =>
        (bool?)e["notInScope"] != true && ((string?)e["standing"] ?? "blank") switch
        {
            "blank" => (bool?)e["needsWords"] != true && !((bool?)e["onDemand"] == true && (string?)e["ruling"] is null),
            "flagged" or "not-found" or "unconfirmed" => true,
            _ => false,
        };

    /// <summary>One finding in words: what the FSD says, what the app does, and its ruling.</summary>
    static JsonObject Finding(JsonObject e)
    {
        var state = (string?)e["state"] ?? "";
        var standing = (string?)e["standing"] ?? "blank";
        var ruling = (string?)e["ruling"];
        var keepNeedsWords = (bool?)e["needsWords"] == true;
        var takeOut = (bool?)e["takeOut"] == true;
        var takenOut = (bool?)e["writtenFrom"]?["removed"] == true;
        // D760: ruled so that the FSD changes, and it hasn't: "owed" while nobody has said to what, "on-save" once they have.
        var oldWords = state is "gap" or "conflict" && standing == "ruled" && e["writtenFrom"] is not JsonObject && (bool?)e["notInScope"] != true && ruling is "code-right" or "restated"
            ? (string?)e["statement"] is null && !takeOut ? "owed" : "on-save" : null;
        // D781: the PM's sentence about code the FSD doesn't mention, with no section to go in (what Changes calls `toPlace`): it
        // isn't in the FSD until they pick one, so it still waits on them.
        var needsPlace = state == "undocumented" && standing == "ruled" && ruling is "keep" or "restated" && (string?)e["statement"] is not null
            && (string?)e["goesIn"] is null && (string?)e["key"]?["section"] is null && e["writtenFrom"] is not JsonObject && (bool?)e["notInScope"] != true;
        var needsWords = keepNeedsWords || oldWords == "owed" || needsPlace;
        var listed = (bool?)e["onDemand"] == true;
        var outOfScope = (bool?)e["notInScope"] == true;
        var notes = (e["notes"] as JsonArray ?? []).Select(n => (string?)n).OfType<string>().ToList();
        var kind = state switch
        {
            "conflict" => "differs",
            "gap" => "not-in-app",
            "undocumented" => "not-in-fsd",
            _ => standing == "not-a-match" ? "not-a-match" : "agreed",
        };
        var waiting = IsWaiting(e);
        var fsd = (string?)e["key"]?["quote"];
        // The review's notes on a match are its checklist, not the app's behaviour; the FSD's sentence says it all. A sentence
        // checked alone (D802) says what the app does, so its reason shows.
        var app = state == "match" && (bool?)e["bySentence"] != true ? [] : notes;
        // A left-out control's sentence comes from code in one shape (FsdReview.LeftOutNote): read back into its parts, the
        // page lists "“Next” button: Goes to the next chapter" under its screen once (D677). Other notes stay as written.
        var controls = new JsonArray();
        if (state == "undocumented")
        {
            var read = app.Select(n => (Note: n, Control: FsdReview.ReadLeftOutNote(n))).ToList();
            foreach (var c in read.Select(x => x.Control).OfType<FsdReview.LeftOutControl>())
                controls.Add((JsonNode)new JsonObject
                {
                    ["kind"] = c.Kind, ["label"] = c.Label, ["code"] = c.Code, ["screen"] = c.Screen, ["does"] = c.Does,
                    // D676: the page of the screen it is on, when one address shows several.
                    ["page"] = (string?)e["page"]?["address"], ["pageTitle"] = (string?)e["page"]?["title"],
                });
            app = [.. read.Where(x => x.Control is null).Select(x => x.Note)];
            if (app.Count == 0 && controls.Count == 0) app = [(string?)e["link"]?["title"] ?? "(no description)"];
        }
        return new JsonObject
        {
            ["kind"] = kind, ["standing"] = standing, ["waiting"] = waiting, ["needsWords"] = needsWords, ["needsPlace"] = needsPlace,
            ["fsd"] = fsd,
            ["app"] = new JsonArray([.. app.Select(a => (JsonNode)a)]),
            ["controls"] = controls,
            // D803: the code lines behind it, for a developer, on its sentence's page.
            ["evidence"] = e["evidence"]?.DeepClone() ?? new JsonArray(),
            ["ruling"] = outOfScope ? OutOfScopeWords(ruling) : RulingWords(standing, ruling, keepNeedsWords, listed, e),
            ["words"] = (string?)e["statement"],
            ["oldWords"] = oldWords, ["takeOut"] = takeOut, ["takenOut"] = takenOut, ["goesIn"] = (string?)e["goesIn"],
            // Who answered and when come from git blame on the ruling's line (TruthMap); not committed is a draft.
            ["by"] = (string?)e["by"], ["on"] = (string?)e["on"], ["committed"] = (bool?)e["committed"],
            // D693: the question's number in truth-map.json, the one the PM says to Claude ("28 the FSD is right", D371).
            ["question"] = (int?)e["n"],
            // D721: the ticket a ruling came from (its `jira:` line in rulings.yaml), and the entry's identity, which a pulled
            // ticket's bug proof names when it stopped on this entry.
            ["ticket"] = (string?)e["jira"]?["key"],
            ["entry"] = EntryKey(e["key"] as JsonObject),
            ["rulingCode"] = ruling,
            // D762: the behaviour it is about, so the page never asks about one twice (D764 adds those its code lines start).
            ["own"] = e["runs"] is JsonArray { Count: 0 } && ((string?)e["key"]?["link"])?.StartsWith(OwnRulings.Behaviour, StringComparison.Ordinal) == true,
            ["flows"] = (string?)e["link"]?["kind"] == "flow" ? new JsonArray((string?)e["link"]?["id"]) : new JsonArray(),
        };
    }

    /// <summary>An entry's identity, as <c>truth-map.json</c>'s <c>key</c> and a bug proof's <c>verdict.entry.key</c> both
    /// write it: its section, then its FSD sentence or its link. Stable across reviews; the question number is not.</summary>
    public static string? EntryKey(JsonObject? key) =>
        key is null ? null : $"{(string?)key["section"] ?? ""}|{(string?)key["quote"] ?? (string?)key["link"] ?? ""}{(string?)key["page"]}";

    /// <summary>
    /// D724: each sentence of a section (a list item and a table row are one each) with its mark, from the findings whose FSD sentence it is: <c>needs-you</c> (a ruling
    /// waits, or the new sentence a ruling owes, D760), <c>agreed</c>, <c>ruled-app</c>, <c>ruled-fsd</c>, <c>ruled-words</c>, <c>ruled</c>, <c>not-a-match</c>, or
    /// <c>none</c> when no finding quotes it ("No finding"). Several findings on one sentence: the one that waits wins. Each
    /// finding quoting a sentence gets that sentence's index (<c>sentence</c>), so the page can show them together.
    /// </summary>
    public static JsonArray SentenceMarks(string text, List<JsonObject> findings)
    {
        // Cut as the reading copy cuts it (FsdReading.SectionSentences): each list item and table row on its own line, never
        // a whole list run into one sentence that a finding on one item would mark.
        var sentences = string.IsNullOrWhiteSpace(text) ? [] : FsdReading.SectionSentences(text);
        var plain = sentences.Select(FsdReading.Plain).ToList();
        var on = sentences.Select(_ => new List<JsonObject>()).ToList();
        foreach (var f in findings)
        {
            if ((string?)f["fsd"] is not { } q) continue;
            var hit = FsdReading.Quoting(plain, q);
            foreach (var i in hit) on[i].Add(f);
            if (hit.Count > 0) (f["sentence"], f["sentences"]) = (hit[0], new JsonArray([.. hit.Select(i => (JsonNode)i)]));
        }
        var marks = new JsonArray();
        for (var i = 0; i < sentences.Count; i++)
            marks.Add((JsonNode)new JsonObject { ["text"] = sentences[i], ["mark"] = on[i].Count == 0 ? "none" : on[i].Select(Mark).OrderBy(MarkOrder).First() });
        return marks;
    }

    /// <summary>D803: what a sentence's own page needs: its address (<c>id</c>, the same while its words are), what it stands under, and its
    /// check when it was asked alone. A title, a lead-in or a table's header that nothing speaks of has no page: there is nothing to say.</summary>
    static void Pages(JsonArray sentences, string section, List<FsdSentences.PageLine> lines)
    {
        var byWords = lines.GroupBy(l => FsdReading.Plain(l.Line.Words), StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var (s, i) in sentences.OfType<JsonObject>().Select((s, i) => (s, i)))
        {
            var line = byWords.GetValueOrDefault(FsdReading.Plain((string)s["text"]!));
            // A map older than the FSD's words: the sentence still opens, by its place.
            if (line is null) { s["id"] = $"{section}-{i + 1}"; continue; }
            if (line.Line.Skip is not null && line.Check is null && (string)s["mark"]! == "none") continue;
            s["id"] = line.Line.Id;
            if (line.Line.Under.Count > 0) s["under"] = new JsonArray([.. line.Line.Under.Select(u => (JsonNode)u)]);
            s["check"] = line.Check?.DeepClone();
        }
    }

    static string Plain(string s) => System.Text.RegularExpressions.Regex.Replace(s.Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"'), @"\s+", " ").Trim();

    static string Mark(JsonObject f)
    {
        if ((bool)f["waiting"]! || (bool?)f["needsWords"] == true) return "needs-you";
        if ((string)f["kind"]! == "not-a-match") return "not-a-match";
        if ((string)f["kind"]! == "agreed") return "agreed";
        return (string?)f["rulingCode"] switch { "code-right" => "ruled-app", "fsd-right" => "ruled-fsd", "restated" => "ruled-words", _ => "ruled" };
    }

    static int MarkOrder(string mark) => mark switch { "needs-you" => 0, "ruled-fsd" => 1, "ruled-app" => 2, "ruled-words" => 3, "ruled" => 4, "not-a-match" => 5, _ => 6 };

    /// <summary>D676: a finding on a page the FSD leaves out: nothing asked, an earlier ruling kept on record.</summary>
    public static string OutOfScopeWords(string? ruling) => ruling switch
    {
        null => "Not in scope: nothing to answer",
        "keep" => "Not in scope: kept on record (ruled kept earlier)",
        "remove" => "Not in scope: kept on record (ruled take it out earlier)",
        _ => $"Not in scope: kept on record (ruled {ruling} earlier)",
    };

    /// <summary>Where a finding stands, in the PM's words (DESIGN.md rule 9).</summary>
    public static string RulingWords(string standing, string? ruling, bool needsWords, bool listed, JsonObject e) => standing switch
    {
        "blank" when needsWords => "Kept: words still to write",
        "blank" when listed && ruling is null => "Not asked yet: asked when a ticket reaches it",
        "blank" => "Waiting for a ruling",
        "flagged" => "Look again: " + TruthMap.FlagWords((string?)e["flagged"] ?? "", (string?)e["codeSince"]),
        "not-found" => "The last review didn't find this again",
        "unconfirmed" => "To confirm",
        "confirmed" => e["writtenFrom"] is JsonObject w ? (bool?)w["linked"] == true ? "Linked to this sentence" : "Written into the FSD" : "Confirmed",
        "not-a-match" => "Ruled: not a match",
        _ => ruling switch
        {
            "code-right" => (bool?)e["writtenFrom"]?["removed"] == true ? "Ruled: the app is right, and the sentence was taken out of the FSD" : "Ruled: the app is right",
            "fsd-right" => "Ruled: the FSD is right, the app changes",
            "restated" => "Ruled: new words",
            "keep" => "Ruled: kept, words written",
            "remove" => "Ruled: take it out of the app",
            _ => "Ruled",
        },
    };
}
