using System.Text.Json.Nodes;
using Stangent.Spec.Fsd;

namespace Stangent.Dashboard;

/// <summary>
/// The truth map page's data (D673, D674), cut from <c>specs/fsd/&lt;doc&gt;/truth-map.json</c> (contract <c>truth-map</c> v3)
/// by code: one list per FSD chapter, each section one row with one status, its findings in words for when the row is
/// opened. Read only; nothing here writes. The page draws it and decides nothing.
/// </summary>
public static class TruthMapPage
{
    /// <summary>A row's one status word, as the page shows it (DESIGN.md's Status words).</summary>
    public const string RulingNeeded = "ruling-needed", WordsNeeded = "words-needed", Settled = "settled", NotChecked = "not-checked";

    /// <summary>The page for <paramref name="map"/>; <paramref name="project"/> names the app in the subtitle.</summary>
    public static JsonObject Build(JsonObject map, string project)
    {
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
            if (entries.Count == 0 && hasChildren) continue;
            var whole = level == 1;   // the chapter heading names it already (the mockup: "The chapter as a whole")
            var row = Row((string?)s["sectionId"] ?? number, number, title, whole, entries);
            rows.Add((JsonNode)row);
            counted++;
            if ((string)row["sectionStatus"]! == Settled) settled++;
            if ((string)row["sectionStatus"]! == RulingNeeded) waiting.Add((JsonNode)Waiting(row, number, title));
        }

        // The code no section covers: its own list after the chapters, not counted among the sections.
        var undocumented = (map["undocumented"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        if (undocumented.Count > 0)
        {
            var row = Row("undocumented", "", "App behaviour the FSD doesn't cover", false, undocumented);
            chapters.Add((JsonNode)new JsonObject { ["number"] = "", ["title"] = "Not in any section", ["extra"] = true, ["rows"] = new JsonArray(row) });
            if ((string)row["sectionStatus"]! == RulingNeeded) waiting.Add((JsonNode)Waiting(row, "", "the code no section covers"));
        }

        var commit = (string?)map["review"]?["commit"];
        return new JsonObject
        {
            ["doc"] = (string?)map["doc"], ["title"] = (string?)map["title"], ["project"] = project,
            ["commit"] = commit is { Length: >= 7 } ? commit[..7] : commit,
            ["sections"] = counted, ["settled"] = settled,
            ["waiting"] = waiting,
            ["chapters"] = chapters,
        };
    }

    static JsonObject Row(string key, string number, string title, bool whole, List<JsonObject> entries)
    {
        var findings = entries.Select(Finding).ToList();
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
            ["needsRuling"] = needsRuling, ["needsWords"] = needsWords,
            ["differsOrMissing"] = findings.Any(f => (string)f["kind"]! is "differs" or "not-in-app"),
            ["findings"] = new JsonArray([.. ordered]),
        };
    }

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

    /// <summary>One finding in words: what the FSD says, what the app does, and its ruling.</summary>
    static JsonObject Finding(JsonObject e)
    {
        var state = (string?)e["state"] ?? "";
        var standing = (string?)e["standing"] ?? "blank";
        var ruling = (string?)e["ruling"];
        var needsWords = (bool?)e["needsWords"] == true;
        var listed = (bool?)e["onDemand"] == true;
        var notes = (e["notes"] as JsonArray ?? []).Select(n => (string?)n).OfType<string>().ToList();
        var kind = state switch
        {
            "conflict" => "differs",
            "gap" => "not-in-app",
            "undocumented" => "not-in-fsd",
            _ => standing == "not-a-match" ? "not-a-match" : "agreed",
        };
        // A listed control nobody has ruled on is asked only when a ticket lands on it (D414): it isn't waiting now.
        var waiting = standing switch
        {
            "blank" => !needsWords && !(listed && ruling is null),
            "flagged" or "not-found" or "unconfirmed" => true,
            _ => false,
        };
        var fsd = (string?)e["key"]?["quote"];
        // The review's notes on a match are its checklist, not the app's behaviour; the FSD's sentence says it all.
        var app = state == "match" ? [] : notes;
        // A left-out control's sentence comes from code in one shape (FsdReview.LeftOutNote): read back into its parts, the
        // page lists "“Next” button: Goes to the next chapter" under its screen once (D677). Other notes stay as written.
        var controls = new JsonArray();
        if (state == "undocumented")
        {
            var read = app.Select(n => (Note: n, Control: FsdReview.ReadLeftOutNote(n))).ToList();
            foreach (var c in read.Select(x => x.Control).OfType<FsdReview.LeftOutControl>())
                controls.Add((JsonNode)new JsonObject { ["kind"] = c.Kind, ["label"] = c.Label, ["code"] = c.Code, ["screen"] = c.Screen, ["does"] = c.Does });
            app = [.. read.Where(x => x.Control is null).Select(x => x.Note)];
            if (app.Count == 0 && controls.Count == 0) app = [(string?)e["link"]?["title"] ?? "(no description)"];
        }
        return new JsonObject
        {
            ["kind"] = kind, ["standing"] = standing, ["waiting"] = waiting, ["needsWords"] = needsWords,
            ["fsd"] = fsd,
            ["app"] = new JsonArray([.. app.Select(a => (JsonNode)a)]),
            ["controls"] = controls,
            ["ruling"] = RulingWords(standing, ruling, needsWords, listed, e),
            ["words"] = (string?)e["statement"],
            // Who answered and when come from git blame on the ruling's line (TruthMap); not committed is a draft.
            ["by"] = (string?)e["by"], ["on"] = (string?)e["on"], ["committed"] = (bool?)e["committed"],
        };
    }

    /// <summary>Where a finding stands, in the PM's words (DESIGN.md rule 9).</summary>
    public static string RulingWords(string standing, string? ruling, bool needsWords, bool listed, JsonObject e) => standing switch
    {
        "blank" when needsWords => "Kept: words still to write",
        "blank" when listed && ruling is null => "Not asked yet: asked when a ticket reaches it",
        "blank" => "Waiting for a ruling",
        "flagged" => "Look again: " + TruthMap.FlagWords((string?)e["flagged"] ?? ""),
        "not-found" => "The last review didn't find this again",
        "unconfirmed" => "To confirm",
        "confirmed" => e["writtenFrom"] is JsonObject ? "Written into the FSD" : "Confirmed",
        "not-a-match" => "Ruled: not a match",
        _ => ruling switch
        {
            "code-right" => "Ruled: the app is right",
            "fsd-right" => "Ruled: the FSD is right, the app changes",
            "restated" => "Ruled: new words",
            "keep" => "Ruled: kept, words written",
            "remove" => "Ruled: take it out of the app",
            _ => "Ruled",
        },
    };
}
