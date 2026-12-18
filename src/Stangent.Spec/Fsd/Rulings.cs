using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Pages;
using YamlDotNet.RepresentationModel;

namespace Stangent.Spec.Fsd;

/// <summary>One entry of <c>rulings.yaml</c>: a difference (gap, conflict), code the FSD leaves out (undocumented) or a
/// match, with the PM's ruling. Keyed by its section's permanent id and its quote, or for undocumented code by its D362
/// link (D363, D365 (2)).</summary>
public sealed class RulingEntry
{
    public string? KeySection;
    public string? KeyQuote;
    public string? KeyLink;
    /// <summary>D676: undocumented code linked to a whole screen, split by the page of it its controls are on (<c>#account</c>).</summary>
    public string? KeyPage;
    public string State = "";
    public TruthLink Link = new("file", "", "(no evidence)", CanonicalJson.Hash(""));
    public List<string> Evidence = [];
    public SortedSet<int> Runs = [];
    public List<string> Notes = [];
    public string? Confidence;
    public bool Disagrees;
    public string? NotFound;
    public string? Flagged;
    public bool New;
    /// <summary>Code the checklist left out, every finding a control (D414): listed, not asked; numbered after every question,
    /// asked in Jira when a ticket lands on it. Set by code from the review on each refresh, never by a person.</summary>
    public bool OnDemand;
    /// <summary>D802: found by checking its sentence alone, not by the review; its notes say what the app does, for a match too.
    /// Set by code on each refresh.</summary>
    public bool BySentence;
    /// <summary>D676: the page of its screen every finding is on, when one address shows several; and whether <c>fsd.scope</c>
    /// leaves that page out (listed as not in scope, no words asked for, the ruling kept). Set by code on each refresh.</summary>
    public string? PageAddress;
    public string? PageTitle;
    public bool NotInScope;
    /// <summary>D676: who made this ruling and when, read from git before code moved the entry (re-sorted by page): a moved line
    /// would otherwise be blamed on whoever committed the move. <c>{ruling, by, on, commit}</c>; used only while the ruling is
    /// still that one. Set by code, never by a person.</summary>
    public JsonObject? CarriedFrom;
    public JsonObject? Jira;
    /// <summary>What a ruling written into the FSD replaced (D386, <c>fsd write</c>): the old key, the ruling, the PM's words,
    /// who ruled. Set, the entry is a confirmed match on the new sentence, and no review finding of the old key comes back.</summary>
    public JsonObject? WrittenFrom;
    public string? Ruling;
    public string? Statement;
    /// <summary>D760: with <c>code-right</c> on a gap (the FSD says it, the app doesn't do it): the PM wants the sentence out of the
    /// FSD, not reworded. Not done yet; once it is, <see cref="TakenOut"/>.</summary>
    public bool TakeOut;
    /// <summary>D767: the section the PM's sentence about code the FSD doesn't mention goes in at the next write; null: the one it was found under.</summary>
    public string? GoesIn;
    public string? PmNote;
    /// <summary>The <c>ruling:</c> line's value as the PM typed it, written back unchanged so <c>git blame</c> keeps naming them.</summary>
    public string? RulingRaw;
    /// <summary>The <c>ruling:</c> key's line in the file read (1-based), 0 when not read from a file.</summary>
    public int RulingLine;
    public int KeyLine;
    /// <summary>The <c>statement:</c> and <c>jira:</c> lines (1-based, 0 when absent): a ruling from Jira counts as committed only with them (D374).</summary>
    public int StatementLine;
    public int JiraLine;
    /// <summary>The <c>takeOut:</c> and <c>writtenFrom:</c> lines: a sentence taken out counts as committed only with them (D760).</summary>
    public int TakeOutLine;
    public int GoesInLine;
    public int WrittenLine;
    /// <summary>A problem found reading the entry (no key, an unknown state).</summary>
    public string? Problem;

    public bool IsMatch => State == "match";
    public bool IsUndocumented => State == "undocumented";
    public bool IsDifference => State is "gap" or "conflict";
    /// <summary>Ruled keep with no sentence (D417): counts as blank until the PM says what the kept code should do.</summary>
    public bool NeedsWords => Ruling == "keep" && Statement is null && !NotInScope;
    /// <summary>D760: its sentence was taken out of the FSD (<c>writtenFrom.removed</c>): the entry keeps the old sentence and the
    /// ruling as the record of why.</summary>
    public bool TakenOut => (bool?)WrittenFrom?["removed"] == true;

    /// <summary>The key compared across review runs: a quote as the merge joins it, a link by its kind and id.</summary>
    public string Key => IsUndocumented || (KeyQuote is null && KeyLink is not null)
        ? LinkKey(KeySection, KeyLink, KeyPage)
        : $"{KeySection ?? "-"}\u0001quote\u0001{FsdReview.NormalizeQuote(KeyQuote)}";

    internal static string LinkKey(string? section, string? link, string? page) =>
        $"{section ?? "-"}\u0001link\u0001{link}" + (page is null ? "" : $"\u0001page\u0001{page}");

    /// <summary>D732: what a left-out control's link says after its screen's, so each control the review could only tie to
    /// its screen is its own entry: <c>screen:…|/series|control:button “All”</c>.</summary>
    public const string ControlMark = "|control:";

    /// <summary>D732: the link a left-out control is keyed by: its screen's, then the control by kind and name (its code
    /// name when it shows none). Any other link, or a note that isn't a control's, keeps its link as it is.</summary>
    internal static string ControlLink(string link, string kind, string? note)
    {
        if (kind != "screen" || note is null || FsdReview.ReadLeftOutNote(note) is not { } c) return link;
        return link + ControlMark + c.Kind + " " + (c.Label is { } label ? $"“{label}”" : $"`{c.Code ?? "?"}`");
    }

    /// <summary>D732: the screen's link a control's link was split from, or null for a link that names no control.</summary>
    internal static string? GroupLink(string? link) =>
        link?.IndexOf(ControlMark, StringComparison.Ordinal) is >= 0 and var at ? link[..at] : null;

    /// <summary>For people: "S-0012 · “A refund sends …”" or "S-0012 · screen:page:…".</summary>
    public string Describe(int quoteChars = 60)
    {
        var where = KeySection ?? "no section";
        if (KeyQuote is { } q)
        {
            var n = Quotes.Normalize(q);
            return $"{where} · “{(n.Length > quoteChars ? n[..quoteChars] + "…" : n)}”";
        }
        return $"{where} · {KeyLink}{KeyPage}";
    }
}

/// <summary>One FSD section's block: its matches' confirmation and its entries.</summary>
public sealed class RulingSection
{
    public string Section = "";
    public string SectionId = "";
    public string Title = "";
    public string TextHash = "";
    public string? Matches;
    public string? MatchesRaw;
    public int MatchesLine;
    public List<RulingEntry> Entries = [];
    public bool MatchesConfirmed => Matches == "confirmed";
}

/// <summary><c>specs/fsd/&lt;doc&gt;/rulings.yaml</c> in memory.</summary>
public sealed class RulingsFile
{
    public string Doc = "";
    public string ReviewCommit = "";
    public string FsdVersion = "";
    public string ReviewHash = "";
    /// <summary>D802: the <c>sentences.json</c> the last refresh read, null when there was none.</summary>
    public string? SentencesHash;
    public int Runs;
    public List<RulingSection> Sections = [];
    public List<RulingEntry> Undocumented = [];
    public IEnumerable<RulingEntry> All => Sections.SelectMany(s => s.Entries).Concat(Undocumented);
    public IEnumerable<(RulingSection? Section, RulingEntry Entry)> WithSections =>
        Sections.SelectMany(s => s.Entries.Select(e => ((RulingSection?)s, e))).Concat(Undocumented.Select(e => ((RulingSection?)null, e)));
}

/// <summary>
/// The truth map's rulings (D363, D365, D366; contract <c>rulings</c> v1): <c>stangent fsd rulings &lt;doc&gt;</c> drafts or
/// refreshes <c>specs/fsd/&lt;doc&gt;/rulings.yaml</c> from <c>review.json</c>, grouped by FSD section, carrying each ruling
/// over by its key, keeping an old ruling no run finds again as <c>notFound</c>, blanking a section whose text changed, and
/// flagging a ruled entry whose link's fingerprint changed. Code writes every field but the PM's: <c>ruling</c>,
/// <c>statement</c>, <c>pmNote</c> and a section's <c>matches</c>; the PM deletes a <c>flagged</c> or <c>new</c> line once
/// they have looked. Who ruled and when come from git (<see cref="TruthMap"/>), never from the file.
/// </summary>
public static partial class Rulings
{
    public const string Contract = "rulings";
    public const int Version = 2;
    public const string Schema = "rulings.v2.json";
    /// <summary>A v1 file (before D386: <c>inFsd</c>, no <c>writtenFrom</c>) is still read; the next write makes it v2.</summary>
    const string SchemaV1 = "rulings.v1.json";
    public static readonly string[] DifferenceRulings = ["code-right", "fsd-right", "restated"];
    public static readonly string[] UndocumentedRulings = ["keep", "remove", "restated"];
    public static readonly string[] MatchRulings = ["confirmed", "not-a-match"];
    public const string LinkChanged = "link changed since ruled";
    public const string SaidAgain = "the FSD says this again since it was taken out (ruled code-right)";

    public static string[] RulingsFor(string state) => state switch
    {
        "undocumented" => UndocumentedRulings,
        "match" => MatchRulings,
        _ => DifferenceRulings,
    };

    public static string PathFor(string root, string doc) => Path.Combine(FsdImport.DocDir(root, doc), "rulings.yaml");

    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    // ---- reading ------------------------------------------------------------------------------------------------------

    /// <summary>The file, or null when there is none. Problems: not YAML (thrown), the schema's errors, entries with no key.</summary>
    public static (RulingsFile? File, List<string> Problems) Load(string root, string doc)
    {
        var path = PathFor(root, doc);
        if (!File.Exists(path)) return (null, []);
        return Parse(File.ReadAllText(path));
    }

    public static (RulingsFile File, List<string> Problems) Parse(string yaml)
    {
        var stream = new YamlStream();
        try { stream.Load(new StringReader(yaml)); }
        catch (YamlDotNet.Core.YamlException e)
        {
            throw new StangentException("invalid_rulings", $"rulings.yaml isn't valid YAML at line {e.Start.Line}: {e.Message} Text holding a colon or a # goes in quotes: pmNote: \"a: b\".", ExitCodes.Failed);
        }
        var problems = new List<string>();
        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode rootNode)
            throw new StangentException("invalid_rulings", "rulings.yaml must be a mapping.", ExitCodes.Failed);
        var json = ToJson(rootNode, "") as JsonObject ?? [];
        var schema = json["version"] is JsonValue ver && ver.TryGetValue<int>(out var v) && v == 1 ? SchemaV1 : Schema;
        foreach (var e in SchemaRegistry.Embedded.Validate(schema, json.ToJsonString())) problems.Add($"schema: {e}");
        var lines = yaml.Replace("\r\n", "\n").Split('\n');

        var file = new RulingsFile
        {
            Doc = Str(json["doc"]) ?? "",
            ReviewCommit = Str(json["review"]?["commit"]) ?? "",
            FsdVersion = Str(json["review"]?["fsdVersion"]) ?? "",
            ReviewHash = Str(json["review"]?["hash"]) ?? "",
            SentencesHash = Str(json["review"]?["sentences"]),
            Runs = json["review"]?["runs"] is JsonValue rv && rv.TryGetValue<int>(out var runs) ? runs : 0,
        };
        var sectionNodes = Child(rootNode, "sections") as YamlSequenceNode;
        var sectionsJson = json["sections"] as JsonArray ?? [];
        for (var i = 0; i < sectionsJson.Count; i++)
        {
            if (sectionsJson[i] is not JsonObject s) continue;
            var node = sectionNodes?.Children.ElementAtOrDefault(i) as YamlMappingNode;
            var block = new RulingSection
            {
                Section = Str(s["section"]) ?? "", SectionId = Str(s["sectionId"]) ?? "", Title = Str(s["title"]) ?? "",
                TextHash = Str(s["textHash"]) ?? "", Matches = Str(s["matches"]),
            };
            (block.MatchesLine, block.MatchesRaw) = Raw(node, "matches", lines, block.Matches);
            var entryNodes = node is null ? null : Child(node, "entries") as YamlSequenceNode;
            var entriesJson = s["entries"] as JsonArray ?? [];
            for (var j = 0; j < entriesJson.Count; j++)
                if (entriesJson[j] is JsonObject e) block.Entries.Add(ReadEntry(e, entryNodes?.Children.ElementAtOrDefault(j) as YamlMappingNode, lines));
            file.Sections.Add(block);
        }
        var undocNodes = Child(rootNode, "undocumented") as YamlSequenceNode;
        var undocJson = json["undocumented"] as JsonArray ?? [];
        for (var j = 0; j < undocJson.Count; j++)
            if (undocJson[j] is JsonObject e) file.Undocumented.Add(ReadEntry(e, undocNodes?.Children.ElementAtOrDefault(j) as YamlMappingNode, lines));
        return (file, problems);
    }

    static RulingEntry ReadEntry(JsonObject e, YamlMappingNode? node, string[] lines)
    {
        var entry = new RulingEntry
        {
            State = Str(e["state"]) ?? "",
            Evidence = [.. (e["evidence"] as JsonArray ?? []).Select(x => Str(x) ?? "")],
            Notes = [.. (e["notes"] as JsonArray ?? []).Select(x => Str(x) ?? "")],
            Confidence = Str(e["confidence"]),
            Disagrees = e["disagrees"] is JsonValue d && d.TryGetValue<bool>(out var dv) && dv,
            NotFound = Str(e["notFound"]),
            Flagged = Str(e["flagged"]),
            New = e["new"] is JsonValue n && n.TryGetValue<bool>(out var nv) && nv,
            OnDemand = e["onDemand"] is JsonValue od && od.TryGetValue<bool>(out var odv) && odv,
            BySentence = e["bySentence"] is JsonValue bs && bs.TryGetValue<bool>(out var bsv) && bsv,
            PageAddress = Str(e["page"]?["address"]),
            PageTitle = Str(e["page"]?["title"]),
            NotInScope = e["notInScope"] is JsonValue nis && nis.TryGetValue<bool>(out var nisv) && nisv,
            Jira = e["jira"] as JsonObject is { } j ? (JsonObject)j.DeepClone() : null,
            WrittenFrom = e["writtenFrom"] as JsonObject is { } w ? (JsonObject)w.DeepClone() : null,
            CarriedFrom = e["carriedFrom"] as JsonObject is { } cf ? (JsonObject)cf.DeepClone() : null,
            Ruling = Str(e["ruling"]),
            Statement = Str(e["statement"]),
            TakeOut = e["takeOut"] is JsonValue to && to.TryGetValue<bool>(out var tov) && tov,
            GoesIn = Str(e["goesIn"]),
            PmNote = Str(e["pmNote"]),
        };
        foreach (var r in (e["runs"] as JsonArray ?? []).OfType<JsonValue>()) if (r.TryGetValue<int>(out var run)) entry.Runs.Add(run);
        if (e["key"] is JsonObject key)
        {
            entry.KeySection = Str(key["section"]);
            entry.KeyQuote = Str(key["quote"]);
            entry.KeyLink = Str(key["link"]);
            entry.KeyPage = Str(key["page"]);
            if (entry.KeyQuote is null && entry.KeyLink is null) entry.Problem = "its key has neither a quote nor a link";
        }
        else entry.Problem = "it has no key (an entry is written by `stangent fsd rulings`, never added by hand)";
        if (e["link"] is JsonObject link && Str(link["kind"]) is { } kind)
            entry.Link = new TruthLink(kind, Str(link["id"]) ?? "", Str(link["title"]) ?? "", Str(link["hash"]) ?? "", link["exact"] is JsonValue x && x.TryGetValue<bool>(out var xv) && xv);
        (entry.RulingLine, entry.RulingRaw) = Raw(node, "ruling", lines, entry.Ruling);
        entry.KeyLine = Raw(node, "key", lines, null).Line;
        entry.StatementLine = Raw(node, "statement", lines, null).Line;
        entry.JiraLine = Raw(node, "jira", lines, null).Line;
        entry.TakeOutLine = Raw(node, "takeOut", lines, null).Line;
        entry.GoesInLine = Raw(node, "goesIn", lines, null).Line;
        entry.WrittenLine = Raw(node, "writtenFrom", lines, null).Line;
        return entry;
    }

    /// <summary>A key's line, and its value as typed when it sits on that one line and reads as <paramref name="value"/>.</summary>
    static (int Line, string? Raw) Raw(YamlMappingNode? node, string key, string[] lines, string? value)
    {
        if (node is null) return (0, null);
        foreach (var (k, v) in node.Children)
        {
            if (k is not YamlScalarNode { Value: var name } || name != key) continue;
            var line = (int)k.Start.Line;
            if (value is null || v is not YamlScalarNode sv || sv.Start.Line != k.Start.Line || sv.End.Line != k.Start.Line || line < 1 || line > lines.Length)
                return (line, null);
            var m = RawValue().Match(lines[line - 1]);
            return (line, m.Success && m.Groups["key"].Value == key ? m.Groups["rest"].Value.TrimEnd() : null);
        }
        return (0, null);
    }

    [GeneratedRegex(@"^\s*(?<key>[A-Za-z]+):[ \t]*(?<rest>.*)$")]
    private static partial Regex RawValue();

    static YamlNode? Child(YamlMappingNode node, string key) =>
        node.Children.FirstOrDefault(c => c.Key is YamlScalarNode { Value: var v } && v == key).Value;

    static readonly HashSet<string> IntKeys = ["version", "runs"];
    static readonly HashSet<string> BoolKeys = ["exact", "disagrees", "linked", "new", "inFsd", "onDemand", "bySentence", "notInScope", "takeOut", "removed", "reworded"];

    /// <summary>YAML → the JSON the schema checks: plain scalars typed by their key (numbers in <c>version</c> and <c>runs</c>,
    /// booleans in <c>exact</c>, <c>disagrees</c>, <c>new</c> and a v1 file's <c>inFsd</c>), blanks as null, everything else a string.</summary>
    static JsonNode? ToJson(YamlNode node, string key) => node switch
    {
        YamlMappingNode m => new JsonObject(m.Children.Select(c => KeyValuePair.Create(((YamlScalarNode)c.Key).Value ?? "", ToJson(c.Value, ((YamlScalarNode)c.Key).Value ?? "")))),
        YamlSequenceNode s => new JsonArray([.. s.Children.Select(c => ToJson(c, key))]),
        YamlScalarNode { Style: YamlDotNet.Core.ScalarStyle.Plain, Value: null or "" or "~" or "null" or "Null" or "NULL" } => null,
        YamlScalarNode { Style: YamlDotNet.Core.ScalarStyle.Plain } sc when IntKeys.Contains(key) && int.TryParse(sc.Value, out var i) => i,
        YamlScalarNode { Style: YamlDotNet.Core.ScalarStyle.Plain } sc when BoolKeys.Contains(key) && sc.Value is "true" or "false" => sc.Value == "true",
        YamlScalarNode sc => sc.Value,
        _ => null,
    };

    static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? (string.IsNullOrWhiteSpace(s) ? null : s.Trim()) : null;

    // ---- writing ------------------------------------------------------------------------------------------------------

    /// <summary>The file in one fixed form, so the same rulings give the same bytes and a diff shows only what changed.
    /// Code-written values are JSON strings (valid YAML); the PM's <c>ruling</c> and <c>matches</c> lines keep their text as
    /// typed, so <c>git blame</c> on them keeps naming who ruled.</summary>
    public static string Write(RulingsFile file)
    {
        var sb = new StringBuilder();
        sb.Append($"# The PM's rulings on the FSD review of {file.Doc} (contract rulings v2; D361, D363, D366, D386, D676). Written by `stangent fsd rulings`.\n");
        sb.Append("# Nobody needs to edit this file (D371): read the view (specs/fsd/index.md) and tell Claude the answers (`/stangent:rule " + file.Doc + "`),\n");
        sb.Append("# or run `stangent fsd rule " + file.Doc + " <number> <answer>`. A hand edit is still read; then change only these:\n");
        sb.Append("#   ruling:    a gap or conflict: code-right, fsd-right or restated; undocumented code: keep, remove or restated;\n");
        sb.Append("#              a match: confirmed or not-a-match\n");
        sb.Append("#   statement: the rule in your words; required for restated and keep (say what the kept code should do, D417)\n");
        sb.Append("#   takeOut:   true, with code-right on something the app doesn't do: its sentence goes out of the FSD (D760)\n");
        sb.Append("#   goesIn:    the section (S-0012) a sentence about undocumented code goes in, when not the one it is under (D767)\n");
        sb.Append("#   pmNote:    anything else\n");
        sb.Append("#   matches:   confirmed, once a section's matches look right (a match added later shows `new: true`)\n");
        sb.Append("# and delete a `flagged:` or `new:` line once you have looked. Put text holding a colon or a # in quotes. An entry marked\n");
        sb.Append("# `notFound:` stays until it is dropped. An entry marked `onDemand:` is listed, not asked (D414): it is asked in Jira when\n");
        sb.Append("# a ticket lands on it. An entry marked `notInScope:` is on a page `fsd.scope` leaves out (D676): listed, no words asked\n");
        sb.Append("# for, its ruling kept. Comments outside the ruling and matches lines aren't kept.\n");
        sb.Append("# Who answered and when come from git, never from this file:\n");
        sb.Append("# commit, then run `stangent fsd rulings-check " + file.Doc + "`.\n");
        sb.Append($"contract: {Rulings.Contract}\nversion: {Version}\n");
        sb.Append($"doc: {S(file.Doc)}\n");
        sb.Append($"review: {{ commit: {S(file.ReviewCommit)}, fsdVersion: {S(file.FsdVersion)}, runs: {file.Runs}, hash: {S(file.ReviewHash)}{(file.SentencesHash is null ? "" : $", sentences: {S(file.SentencesHash)}")} }}\n");
        sb.Append("sections:");
        if (file.Sections.Count == 0) sb.Append(" []");
        sb.Append('\n');
        foreach (var s in file.Sections)
        {
            sb.Append($"  - section: {S(s.Section)}\n");
            sb.Append($"    sectionId: {S(s.SectionId)}\n");
            sb.Append($"    title: {S(s.Title)}\n");
            sb.Append($"    textHash: {S(s.TextHash)}\n");
            if (s.Matches is not null || s.Entries.Any(e => e.IsMatch)) sb.Append(Pm("    ", "matches", s.Matches, s.MatchesRaw));
            sb.Append("    entries:");
            if (s.Entries.Count == 0) sb.Append(" []");
            sb.Append('\n');
            foreach (var e in s.Entries) WriteEntry(sb, e, "      ");
        }
        sb.Append("undocumented:");
        if (file.Undocumented.Count == 0) sb.Append(" []");
        sb.Append('\n');
        foreach (var e in file.Undocumented) WriteEntry(sb, e, "  ");
        return sb.ToString();
    }

    static void WriteEntry(StringBuilder sb, RulingEntry e, string indent)
    {
        var key = e.KeyQuote is not null ? $"{{ section: {S(e.KeySection)}, quote: {S(e.KeyQuote)} }}"
            : $"{{ section: {S(e.KeySection)}, link: {S(e.KeyLink)}{(e.KeyPage is null ? "" : $", page: {S(e.KeyPage)}")} }}";
        sb.Append($"{indent}- key: {key}\n");
        var p = indent + "  ";
        sb.Append($"{p}state: {S(e.State)}\n");
        sb.Append($"{p}link: {{ kind: {S(e.Link.Kind)}, id: {S(e.Link.Id)}, title: {S(e.Link.Title)}, hash: {S(e.Link.Hash)}, exact: {(e.Link.Exact ? "true" : "false")} }}\n");
        sb.Append($"{p}evidence: [{string.Join(", ", e.Evidence.Select(S))}]\n");
        sb.Append($"{p}runs: [{string.Join(", ", e.Runs)}]\n");
        if (e.Confidence is not null) sb.Append($"{p}confidence: {S(e.Confidence)}\n");
        if (e.Disagrees) sb.Append($"{p}disagrees: true\n");
        sb.Append($"{p}notes:");
        if (e.Notes.Count == 0) sb.Append(" []");
        sb.Append('\n');
        foreach (var n in e.Notes) sb.Append($"{p}  - {S(n)}\n");
        if (e.NotFound is not null) sb.Append($"{p}notFound: {S(e.NotFound)}\n");
        if (e.Flagged is not null) sb.Append($"{p}flagged: {S(e.Flagged)}\n");
        if (e.New) sb.Append($"{p}new: true\n");
        if (e.OnDemand) sb.Append($"{p}onDemand: true\n");
        if (e.BySentence) sb.Append($"{p}bySentence: true\n");
        if (e.PageAddress is not null) sb.Append($"{p}page: {{ address: {S(e.PageAddress)}, title: {S(e.PageTitle ?? e.PageAddress)} }}\n");
        if (e.NotInScope) sb.Append($"{p}notInScope: true\n");
        if (e.Jira is not null) sb.Append($"{p}jira: {e.Jira.ToJsonString(Json)}\n");
        if (e.WrittenFrom is not null) sb.Append($"{p}writtenFrom: {e.WrittenFrom.ToJsonString(Json)}\n");
        if (e.CarriedFrom is not null) sb.Append($"{p}carriedFrom: {e.CarriedFrom.ToJsonString(Json)}\n");
        sb.Append(Pm(p, "ruling", e.Ruling, e.RulingRaw));
        sb.Append($"{p}statement:{(e.Statement is null ? "" : " " + S(e.Statement))}\n");
        if (e.TakeOut) sb.Append($"{p}takeOut: true\n");
        if (e.GoesIn is not null) sb.Append($"{p}goesIn: {S(e.GoesIn)}\n");
        sb.Append($"{p}pmNote:{(e.PmNote is null ? "" : " " + S(e.PmNote))}\n");
    }

    /// <summary>A PM's one-word value: as typed when it still reads the same, else plain (the words are plain-safe).</summary>
    static string Pm(string indent, string key, string? value, string? raw) =>
        value is null ? $"{indent}{key}:\n" : $"{indent}{key}: {raw ?? (PlainSafe().IsMatch(value) ? value : S(value))}\n";

    [GeneratedRegex(@"^[a-z][a-z-]*$")]
    private static partial Regex PlainSafe();

    static string S(string? s) => s is null ? "null" : JsonSerializer.Serialize(s, Json);

    static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // ---- fsd rulings <doc> --------------------------------------------------------------------------------------------

    /// <summary>Ruled by a person: a ruling, or a match its section's confirmation covers.</summary>
    public static bool Ruled(RulingEntry e, RulingSection? section) =>
        e.Ruling is not null || (e.IsMatch && section is { MatchesConfirmed: true } && !e.New);

    /// <summary>An entry holding a person's work: a ruling, a confirmed match, the PM's words or note, a Jira reply.</summary>
    public static bool PersonWork(RulingEntry e, RulingSection? section) =>
        Ruled(e, section) || e.Statement is not null || e.PmNote is not null || e.Jira is not null;

    /// <summary><c>fsd rulings &lt;doc&gt;</c>: drafts <c>rulings.yaml</c> from <c>review.json</c>, or refreshes it.</summary>
    public static JsonObject Refresh(StangentRepo repo, string doc)
    {
        var root = repo.Root;
        var reviewPath = FsdReview.ReviewJson(root, doc);
        var reviewText = File.Exists(reviewPath) ? File.ReadAllText(reviewPath) : null;
        var review = reviewText is null ? null : JsonNode.Parse(reviewText) as JsonObject;
        if (review is null)
            throw new StangentException("not_reviewed", $"{doc} has no merged review yet. Run `stangent fsd review-merge {doc}` first.", ExitCodes.NotFound);
        JsonObject document;
        try { document = FsdOutline.Load(root, doc); }
        catch (StangentException) { throw new StangentException("not_imported", $"{doc} isn't imported: rulings are kept by FSD section, so `stangent fsd import` it first.", ExitCodes.NotFound); }

        var (old, oldProblems) = Load(root, doc);
        if (old is not null)
        {
            var dup = old.All.Where(e => e.Problem is null).GroupBy(e => e.Key).Where(g => g.Count() > 1).Select(g => g.First().Describe()).ToList();
            var broken = old.All.Where(e => e.Problem is not null).Select(e => $"{e.Describe()}: {e.Problem}").ToList();
            var problems = oldProblems.Concat(broken).Concat(dup.Select(d => $"{d}: two entries have this key")).ToList();
            if (problems.Count > 0)
                throw new StangentException("invalid_rulings", $"{Rel(root, PathFor(root, doc))} needs fixing before it is refreshed (nothing was written).", ExitCodes.Failed, problems);
        }

        var built = Build(repo, doc, review, reviewText!, document);
        var file = built.File;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal) { ["new"] = 0, ["carried"] = 0, ["foundAgain"] = 0, ["notFoundNow"] = 0, ["stillNotFound"] = 0, ["flaggedNow"] = 0, ["writtenByHand"] = 0, ["placedByPage"] = 0, ["splitByPage"] = 0, ["splitByControl"] = 0, ["listedOnce"] = 0, ["descriptionRebuilt"] = 0 };
        var dropped = new JsonArray();
        var changedSections = new JsonArray();
        var oldByKey = (old?.WithSections ?? []).ToDictionary(x => x.Entry.Key, x => x);
        // D732: every old entry by key, for the controls one screen's entry held together: each now its own entry.
        var oldAll = new Dictionary<string, (RulingSection? Section, RulingEntry Entry)>(oldByKey, StringComparer.Ordinal);
        // D676: undocumented code ruled before pages (no section, no page in its key): its ruling goes with each entry it is now
        // re-sorted into by code, placed in a section by its page or split by page; the old entry is then accounted for.
        var unsorted = (old?.WithSections ?? []).Where(x => x.Entry.IsUndocumented && x.Entry.KeySection is null && x.Entry.KeyPage is null && x.Entry.KeyLink is not null)
            .ToDictionary(x => x.Entry.KeyLink!, x => x, StringComparer.Ordinal);
        var resorted = new HashSet<string>(StringComparer.Ordinal);
        var remainders = new List<(RulingEntry Now, RulingEntry Before)>();
        // Who ruled each of them, from git, before their lines move.
        IReadOnlyDictionary<int, TruthMap.BlameLine>? blamed = null;
        IReadOnlyDictionary<int, TruthMap.BlameLine> Blame() => blamed ??= TruthMap.Blame(root, PathFor(root, doc));
        var oldSections = (old?.Sections ?? []).ToDictionary(s => s.SectionId, StringComparer.Ordinal);
        var blocks = file.Sections.ToDictionary(s => s.SectionId, StringComparer.Ordinal);
        var oldHash = new Dictionary<RulingEntry, (string Hash, bool Ruled)>();
        // D683: the old entry each one carries, to find the commit its ruling was made in.
        var oldOf = new Dictionary<RulingEntry, (RulingSection? Section, RulingEntry Entry)>(ReferenceEqualityComparer.Instance);
        // A ruling written into the FSD (D386) replaced its finding: the review that found it, read again, mustn't bring the
        // old sentence back as a blank entry. Its key is the written entry's writtenFrom.
        var written = (old?.All ?? []).Where(e => e.WrittenFrom is not null).Select(e => FsdWrite.FromKey(e)).ToHashSet(StringComparer.Ordinal);
        var superseded = new JsonArray();
        // D793: written into the FSD under either key, a finding listed once is the written one's.
        foreach (var (kept, alone) in built.Twins) if (written.Contains(alone)) written.Add(kept);
        foreach (var block in file.Sections)
            // Only while its old sentence is gone: one the FSD says again (a newer file) is a finding again.
            foreach (var e in block.Entries.Where(e => written.Contains(e.Key) && !(e.KeyQuote is { } q && FsdReview.Quoted(q, built.Texts.GetValueOrDefault(block.SectionId) ?? ""))).ToList())
            { block.Entries.Remove(e); superseded.Add((JsonNode)e.Describe()); }
        foreach (var e in file.Undocumented.Where(e => written.Contains(e.Key)).ToList()) { file.Undocumented.Remove(e); superseded.Add((JsonNode)e.Describe()); }
        file.Sections.RemoveAll(b => b.Entries.Count == 0 && !oldSections.ContainsKey(b.SectionId));

        foreach (var (section, e) in file.WithSections.ToList())
        {
            var oldSection = section is null ? null : oldSections.GetValueOrDefault(section.SectionId);
            if (oldByKey.Remove(e.Key, out var was))
            {
                Carry(was.Entry, e);
                // What stays of an entry split by page (D676) or by control (D732) keeps its key; it records who ruled below.
                if (e.IsUndocumented) remainders.Add((e, was.Entry));
                oldHash[e] = (was.Entry.Link.Hash, Ruled(was.Entry, was.Section));
                oldOf[e] = was;
                // D793: its twin's answer too. One asked in Jira stays listed beside it, as its reply is matched by its own key.
                if (built.Twins.TryGetValue(e.Key, out var alone) && oldByKey.TryGetValue(alone, out var twin) && twin.Entry.Jira is null)
                {
                    oldByKey.Remove(alone);
                    counts["listedOnce"]++;
                    if (TakeTwin(twin.Entry, e))
                    {
                        if (e.CarriedFrom is null && Blame().TryGetValue(twin.Entry.RulingLine, out var tb))
                            e.CarriedFrom = new JsonObject { ["ruling"] = e.Ruling, ["by"] = tb.Author, ["on"] = tb.Date, ["commit"] = tb.Commit };
                        oldHash[e] = (twin.Entry.Link.Hash, Ruled(twin.Entry, twin.Section));
                        oldOf[e] = twin;
                    }
                }
                counts["carried"]++;
                if (was.Entry.NotFound is not null) counts["foundAgain"]++;
            }
            else if (e.IsUndocumented && (e.KeySection is not null || e.KeyPage is not null) && e.KeyLink is not null
                && (unsorted.TryGetValue(e.KeyLink, out var before) || RulingEntry.GroupLink(e.KeyLink) is { } g && unsorted.TryGetValue(g, out before)))
            {
                Carry(before.Entry, e);
                if (e.CarriedFrom is null && e.Ruling is { } r && Blame().TryGetValue(before.Entry.RulingLine, out var b))
                    e.CarriedFrom = new JsonObject { ["ruling"] = r, ["by"] = b.Author, ["on"] = b.Date, ["commit"] = b.Commit };
                oldHash[e] = (before.Entry.Link.Hash, Ruled(before.Entry, before.Section));
                oldOf[e] = before;
                counts[e.KeySection is not null ? "placedByPage" : "splitByPage"]++;
                resorted.Add(before.Entry.Key);
            }
            // D732: a control that one entry for its whole screen held, with the screen's other controls: its own entry now,
            // carrying that entry's ruling and who made it, as D676 carries a ruling into the entries it is re-sorted into.
            else if (e.IsUndocumented && RulingEntry.GroupLink(e.KeyLink) is { } group
                && oldAll.TryGetValue(RulingEntry.LinkKey(e.KeySection, group, e.KeyPage), out var grouped))
            {
                Carry(grouped.Entry, e);
                if (e.CarriedFrom is null && e.Ruling is { } r && Blame().TryGetValue(grouped.Entry.RulingLine, out var b))
                    e.CarriedFrom = new JsonObject { ["ruling"] = r, ["by"] = b.Author, ["on"] = b.Date, ["commit"] = b.Commit };
                oldHash[e] = (grouped.Entry.Link.Hash, Ruled(grouped.Entry, grouped.Section));
                oldOf[e] = grouped;
                counts["splitByControl"]++;
                resorted.Add(grouped.Entry.Key);
            }
            else
            {
                counts["new"]++;
                if (e.IsMatch && oldSection is { MatchesConfirmed: true }) e.New = true;
            }
        }
        foreach (var key in resorted) oldByKey.Remove(key);
        // D793: the kept one was already written into the FSD: its twin asks nothing more, unless the PM said to take the code out.
        foreach (var (kept, alone) in built.Twins)
            if (written.Contains(kept) && oldByKey.TryGetValue(alone, out var left) && left.Entry is { Jira: null, WrittenFrom: null, Ruling: not "remove" })
            {
                oldByKey.Remove(alone);
                superseded.Add((JsonNode)left.Entry.Describe());
            }
        // What stayed of an entry split by page keeps its key, but its lines move with the split: it records who ruled too.
        foreach (var (now, before) in remainders)
            if (resorted.Contains(before.Key) && now.CarriedFrom is null && now.Ruling is { } r && Blame().TryGetValue(before.RulingLine, out var b))
                now.CarriedFrom = new JsonObject { ["ruling"] = r, ["by"] = b.Author, ["on"] = b.Date, ["commit"] = b.Commit };
        // Old entries no run found again: kept when they hold a person's work, marked with the review's commit (D363).
        foreach (var (oldSection, e) in oldByKey.Values)
        {
            if (!PersonWork(e, oldSection))
            {
                dropped.Add((JsonNode)e.Describe());
                continue;
            }
            // An entry a ticket's Jira reply added (D374), or one written into the FSD (D386), was never a review finding, so
            // no run "not finding it again" says anything.
            if (JiraRulings.FromTicket(e) || e.WrittenFrom is not null || Groups.OwnRulings.IsOwn(e)) { }
            else if (e.NotFound is null) { e.NotFound = file.ReviewCommit; counts["notFoundNow"]++; }
            else counts["stillNotFound"]++;
            if (e.KeySection is null || oldSection is null) { file.Undocumented.Add(e); continue; }
            if (!blocks.TryGetValue(oldSection.SectionId, out var block))
            {
                block = new RulingSection { Section = oldSection.Section, SectionId = oldSection.SectionId, Title = oldSection.Title, TextHash = built.TextHashes.GetValueOrDefault(oldSection.SectionId) ?? oldSection.TextHash };
                blocks[block.SectionId] = block;
                file.Sections.Add(block);
            }
            block.Entries.Add(e);
        }
        // A section's matches confirmation carries over by its permanent id.
        foreach (var block in file.Sections)
            if (oldSections.TryGetValue(block.SectionId, out var os)) (block.Matches, block.MatchesRaw) = (os.Matches, os.MatchesRaw);

        // A section whose own text changed drops its rulings to blank, and so does an entry whose quote (perhaps from a
        // subsection) is no longer word for word in it; unless the new text holds a restated statement (D363). The section's
        // own text, not its subsections': an edit in 1.1 doesn't blank 1's rulings on sentences that didn't change.
        foreach (var block in file.Sections)
        {
            if (!oldSections.TryGetValue(block.SectionId, out var os)) continue;
            var full = built.Texts.GetValueOrDefault(block.SectionId) ?? "";
            var own = FsdReading.SectionSentences(full).Select(FsdReview.NormalizeQuote).ToHashSet(StringComparer.Ordinal);
            var changed = os.TextHash.Length > 0 && os.TextHash != block.TextHash;
            var wasConfirmed = block.MatchesConfirmed;
            if (changed)
            {
                changedSections.Add((JsonNode)block.SectionId);
                (block.Matches, block.MatchesRaw) = (null, null);
            }
            foreach (var e in block.Entries)
            {
                // One of the section's own lines is there however short it is ("Users can sort." inside a paragraph, D802).
                var quoteGone = e.KeyQuote is { } q && !FsdReview.Quoted(q, full) && !own.Contains(FsdReview.NormalizeQuote(q));
                // D760: a sentence taken out of the FSD isn't in the section, and that is right; one the FSD says again is asked again.
                if (e.TakenOut)
                {
                    if (quoteGone) continue;
                    e.WrittenFrom = null;
                    (e.Ruling, e.RulingRaw) = (null, null);
                    e.Flagged = SaidAgain;
                    counts["flaggedNow"]++;
                    continue;
                }
                if (!changed && !quoteGone) continue;
                // A restated statement the new text holds is simply a match (D386): written, as `fsd write` would have.
                if (e.Ruling == "restated" && e.Statement is { } st && FsdReview.Quoted(st, full) && !e.IsMatch && e.Jira is null)
                {
                    FsdWrite.MakeWritten(e, block.SectionId, st, null);
                    counts["writtenByHand"]++;
                    continue;
                }
                var why = changed ? "FSD section changed" : "its FSD quote is no longer in the section";
                if (e.Ruling is { } r)
                {
                    e.Flagged = $"{why} since ruled (was {r})";
                    (e.Ruling, e.RulingRaw, e.TakeOut, e.GoesIn) = (null, null, false, null);
                    counts["flaggedNow"]++;
                }
                else if (e.IsMatch && wasConfirmed && !e.New)
                {
                    e.Flagged = $"{why} since its matches were confirmed";
                    counts["flaggedNow"]++;
                }
                if (changed) e.New = false;
            }
        }
        // A ruled entry whose link's fingerprint changed is flagged for the PM (D362 (2), D365 (3)). D683: not when git shows the
        // app's code behind it unchanged since the commit its ruling was made in: then only Stangent's description of the code
        // was rebuilt (Kavita's flow files, 30 Nov), the ruling stands on the same code, and the new fingerprint is taken. A flag
        // made that way before is cleared on the same check.
        var check = new TruthMap.CodeCheck(root, root, ProdCode.Against(repo));   // D813: the code is prod's
        IReadOnlyDictionary<int, TruthMap.BlameLine>? blameAll = null;
        string? CodeSince(RulingEntry e)
        {
            if (!oldOf.TryGetValue(e, out var was)) return null;
            blameAll ??= TruthMap.Blame(root, PathFor(root, doc));
            return check.Since(TruthMap.Who(was.Entry, was.Section, blameAll)?.Commit, e.Evidence, e.Link);
        }
        foreach (var (section, e) in file.WithSections)
        {
            var changedLink = oldHash.TryGetValue(e, out var h) && h.Hash != e.Link.Hash && h.Ruled && Ruled(e, section);
            if (!(changedLink && e.Flagged is null) && e.Flagged != LinkChanged) continue;
            if (CodeSince(e) == "same")
            {
                if (e.Flagged == LinkChanged) e.Flagged = null;
                counts["descriptionRebuilt"]++;
                continue;
            }
            if (e.Flagged is null) { e.Flagged = LinkChanged; counts["flaggedNow"]++; }
        }
        foreach (var block in file.Sections)
        {
            if (!block.MatchesConfirmed) foreach (var e in block.Entries) e.New = false;
            Sort(block.Entries, built.Texts.GetValueOrDefault(block.SectionId) ?? "");
        }
        file.Sections.Sort((a, b) => built.Order.GetValueOrDefault(a.SectionId, int.MaxValue).CompareTo(built.Order.GetValueOrDefault(b.SectionId, int.MaxValue)) is var c and not 0
            ? c : string.CompareOrdinal(a.SectionId, b.SectionId));
        file.Undocumented.Sort((a, b) => string.CompareOrdinal(a.KeyLink, b.KeyLink) is var c and not 0 ? c : string.CompareOrdinal(a.KeyPage, b.KeyPage));

        var path = PathFor(root, doc);
        // Line endings as the file had them: a refresh that rewrote CRLF as LF would change every line, and git blame would
        // then name whoever committed the refresh, not the PM.
        var text = Write(file);
        if (File.Exists(path) && File.ReadAllText(path).Contains("\r\n", StringComparison.Ordinal)) text = text.Replace("\n", "\r\n");
        Quotes.WriteAtomic(path, text);
        var warnings = new JsonArray([.. built.Warnings.Select(w => (JsonNode)w)]);
        var all = file.All.ToList();
        return new JsonObject
        {
            ["doc"] = doc, ["file"] = Rel(root, path), ["created"] = old is null,
            ["entries"] = all.Count, ["sections"] = file.Sections.Count, ["undocumented"] = file.Undocumented.Count,
            ["counts"] = new JsonObject([.. counts.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))]),
            ["blank"] = file.WithSections.Count(x => !Ruled(x.Entry, x.Section)),
            ["flagged"] = all.Count(e => e.Flagged is not null),
            ["sectionsChanged"] = changedSections,
            ["droppedBlank"] = dropped,
            // D676: entries on pages fsd.scope leaves out, by page: listed, never dropped (D111).
            ["notInScope"] = new JsonArray([.. all.Where(e => e.NotInScope).GroupBy(e => (e.PageAddress, e.PageTitle))
                .OrderBy(g => g.Key.PageAddress, StringComparer.Ordinal)
                .Select(g => (JsonNode)new JsonObject { ["page"] = g.Key.PageAddress, ["title"] = g.Key.PageTitle, ["entries"] = g.Count() })]),
            ["supersededByWritten"] = superseded,
            ["summary"] = $"{all.Count} entries in {file.Sections.Count} sections and {file.Undocumented.Count} undocumented; {counts["new"]} new, {counts["carried"]} carried over, "
                + $"{counts["notFoundNow"] + counts["stillNotFound"]} not found again, {all.Count(e => e.Flagged is not null)} flagged"
                + (counts["descriptionRebuilt"] > 0 ? $" ({counts["descriptionRebuilt"]} not: only Stangent's description of their code changed, the app's code didn't)" : "")
                + (counts["placedByPage"] + counts["splitByPage"] > 0 ? $"; {counts["placedByPage"]} placed in a section by their page, {counts["splitByPage"]} split by page, rulings carried" : "")
                + (counts["splitByControl"] > 0 ? $"; {counts["splitByControl"]} {(counts["splitByControl"] == 1 ? "control split out of its screen's entry, ruling" : "controls split out of their screen's entry, rulings")} carried" : "")
                + (counts["listedOnce"] > 0 ? $"; {counts["listedOnce"]} listed twice, now once" : "")
                + (all.Any(e => e.NotInScope) ? $"; {all.Count(e => e.NotInScope)} on pages not in scope" : ""),
            ["warnings"] = warnings,
        };
    }

    static void Carry(RulingEntry from, RulingEntry to)
    {
        to.Ruling = from.Ruling;
        to.RulingRaw = from.RulingRaw;
        to.Statement = from.Statement;
        to.TakeOut = from.TakeOut && to.State == "gap";
        to.GoesIn = to.IsUndocumented ? from.GoesIn : null;
        to.PmNote = from.PmNote;
        to.Flagged = from.Flagged;
        to.New = from.New;
        to.Jira = from.Jira;
        to.WrittenFrom = from.WrittenFrom?.DeepClone().AsObject();
        // Kept only while the ruling is still the one it records (D676).
        to.CarriedFrom = from.CarriedFrom is { } cf && (string?)cf["ruling"] == from.Ruling ? cf.DeepClone().AsObject() : null;
        // A gap that became a match (or the other way) can't keep a ruling of the other kind: blank, and say why.
        if (from.Ruling is { } r && !RulingsFor(to.State).Contains(r) && RulingsFor(from.State).Contains(r))
        {
            (to.Ruling, to.RulingRaw, to.TakeOut) = (null, null, false);
            to.Flagged = $"the review now calls this a {to.State}; it was a {from.State}, ruled {r}";
        }
    }

    /// <summary>Differences in the order their quotes appear in the section, then undocumented code by link, then matches
    /// in reading order: a stable order, so a refresh moves no line and git blame stays with whoever ruled.</summary>
    static void Sort(List<RulingEntry> entries, string sectionText)
    {
        var text = FsdReview.NormalizeQuote(sectionText);
        int Group(RulingEntry e) => e.IsDifference ? 0 : e.IsUndocumented ? 1 : 2;
        int At(RulingEntry e) => e.KeyQuote is { } q && text.IndexOf(FsdReview.NormalizeQuote(q), StringComparison.Ordinal) is var i and >= 0 ? i : int.MaxValue;
        entries.Sort((a, b) =>
        {
            var c = Group(a).CompareTo(Group(b));
            if (c == 0) c = At(a).CompareTo(At(b));
            if (c == 0) c = string.CompareOrdinal(a.Key, b.Key);
            return c;
        });
    }

    /// <summary>D793: one behaviour or control the review found twice, under a section by one finding and under none by another, is one
    /// entry: the section's. The same by its link in the code, never by its name. Left apart: a link to a whole screen, which holds many
    /// different things; code two sections name, as code can't say whose it is; a page <c>fsd.scope</c> leaves out.</summary>
    /// <returns>The entry kept, and the key its twin with no section had.</returns>
    static Dictionary<string, string> ListedOnce(Dictionary<string, List<(JsonObject Finding, TruthLink Link, string? Section, (string Address, string Title)? Page, bool Out)>> groups, List<string> keys)
    {
        var twins = new Dictionary<string, string>(StringComparer.Ordinal);
        const string none = "-\u0001link\u0001";
        foreach (var alone in keys.Where(k => k.StartsWith(none, StringComparison.Ordinal)).ToList())
        {
            var its = groups[alone];
            var what = alone[none.Length..];
            if (its.Any(x => x.Out) || !(what.StartsWith("flow:", StringComparison.Ordinal) || what.Contains(RulingEntry.ControlMark, StringComparison.Ordinal))) continue;
            var housed = keys.Where(k => k != alone && k.EndsWith("\u0001link\u0001" + what, StringComparison.Ordinal)).ToList();
            if (housed.Count != 1) continue;
            var section = groups[housed[0]][0].Section;
            groups[housed[0]].AddRange(its.Select(x => x with { Section = section }));
            groups.Remove(alone);
            keys.Remove(alone);
            twins[housed[0]] = alone;
        }
        return twins;
    }

    /// <summary>D793: what the PM answered on the twin, brought to the one entry kept. The same answer twice is one; one answered alone
    /// stands; two that differ are never chosen between: the entry is asked again, saying both.</summary>
    /// <returns>Whether the twin's answer is now the entry's.</returns>
    static bool TakeTwin(RulingEntry twin, RulingEntry e)
    {
        var note = e.PmNote is null || e.PmNote == twin.PmNote ? twin.PmNote ?? e.PmNote : twin.PmNote is null ? e.PmNote : $"{e.PmNote} {twin.PmNote}";
        var taken = false;
        if (twin.Ruling is not null && (e.Ruling is null && e.Flagged is null || e.Ruling == twin.Ruling && e.Statement is null && twin.Statement is not null))
        {
            var isNew = e.New;
            Carry(twin, e);
            e.New = isNew;
            taken = true;
        }
        else if (twin.Ruling is { } other && e.Ruling is { } own && (own != other || twin.Statement is not null && twin.Statement != e.Statement))
        {
            static string Said(string ruling, string? words) => TruthMap.RulingWords(ruling) + (words is null ? "" : $" (“{words}”)");
            e.Flagged = $"it was listed twice and answered differently: {Said(own, e.Statement)}, and {Said(other, twin.Statement)}. Give one answer";
            (e.Ruling, e.RulingRaw, e.Statement, e.GoesIn, e.CarriedFrom) = (null, null, null, null, null);
        }
        e.PmNote = note;
        return taken;
    }

    sealed record Built(RulingsFile File, Dictionary<string, string> Texts, Dictionary<string, string> TextHashes, Dictionary<string, int> Order, List<string> Warnings, Dictionary<string, string> Twins);

    /// <summary>The entries <c>review.json</c> gives today, linked, grouped by key, in their section blocks.</summary>
    static Built Build(StangentRepo repo, string doc, JsonObject review, string reviewText, JsonObject document)
    {
        var root = repo.Root;
        var sections = document["sections"]!.AsArray().OfType<JsonObject>().ToList();
        var full = FsdReview.SectionTexts(document);
        var permanent = sections.ToDictionary(s => (string)s["id"]!, s => (string?)s["permanentId"] ?? (string)s["id"]!, StringComparer.Ordinal);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (s, i) in sections.Select((s, i) => (s, i)))
        {
            var pid = permanent[(string)s["id"]!];
            texts[pid] = full[(string)s["id"]!];
            hashes[pid] = CanonicalJson.Hash(((string)s["text"]!).Replace("\r\n", "\n"));
            order[pid] = i;
        }
        var warnings = new List<string>();
        if ((string?)document["original"]?["hash"] is { } current && current != (string?)review["fsdVersion"])
            warnings.Add($"review.json was made on an older version of {doc}; its quotes are read against today's sections. Run the review again.");
        var linker = new TruthLinks(root, GraphStore.Load(GraphStore.PathFor(repo)));
        if (!linker.HasFlows) warnings.Add($"No flows in {Stangent.Flows.FlowFiles.Folder}: run `stangent flows build`; nothing links to a flow.");
        if (!linker.HasInventory) warnings.Add($"No {Stangent.Flows.InventoryFiles.JsonFile}: run `stangent inventory`; nothing links to a screen.");
        var reviewRuns = review["runs"]?.AsArray().Count ?? 0;

        // D676: a left-out control's page, by code: as the review recorded it, else from today's inventory by its checklist
        // item's line (a review recorded before pages, re-sorted with no new review). With no section from the reviewer it goes
        // to the section titled as its page, unless fsd.scope leaves its page out: then it is listed as not in scope.
        var pagesByItem = FsdReview.PagesByItem(root, review);
        var titled = sections.Select(x => (permanent[(string)x["id"]!], (string)x["title"]!)).ToList();
        var scope = repo.Config.Fsd.Scope;
        var groups = new Dictionary<string, List<(JsonObject Finding, TruthLink Link, string? Section, (string Address, string Title)? Page, bool Out)>>(StringComparer.Ordinal);
        var keys = new List<string>();
        // D731: a note naming a control as a review recorded it before D731 ("“{{settings.scrobbling}}: {{value}}”") is read
        // as the app's English text says it today ("“Scrobbling: [value]”"): code wrote that name, so code may say it again.
        var translations = new Stangent.Flows.Translations(root, resources: true);
        var noteOf = new Dictionary<JsonObject, string?>(ReferenceEqualityComparer.Instance);
        // D807: what the review says of a sentence already checked goes on that sentence's entry, never beside it.
        string? SectionOf(JsonObject f) => (string?)f["sectionId"] ?? ((string?)f["section"] is { } s ? permanent.GetValueOrDefault(s, s) : null);
        var (onLine, disagree) = FsdSentences.Joined(root, doc, document, [.. review["findings"]!.AsArray().OfType<JsonObject>()
            .Where(f => (string?)f["fsdQuote"] is not null && SectionOf(f) is not null).Select(f => (f, SectionOf(f)!, (string)f["fsdQuote"]!))]);
        // D802: the sentences checked alone, beside the review's findings: a new review never loses them.
        foreach (var f in review["findings"]!.AsArray().OfType<JsonObject>().Concat(FsdSentences.Findings(root, doc, document)))
        {
            var state = (string)f["state"]!;
            var note = noteOf[f] = (string?)f["note"] is { } n ? translations.Words(n) : null;
            var section = SectionOf(f);
            string? quote = (string?)f["fsdQuote"];
            if (onLine.TryGetValue(f, out var line)) (section, quote) = line;
            var link = linker.Link(f).Link;
            (string Address, string Title)? page = state != "undocumented" ? null
                : (string?)f["page"] is { } recorded ? (recorded, (string?)f["pageTitle"] ?? recorded)
                : (string?)f["item"] is { } item && pagesByItem.TryGetValue(item, out var found) ? found : null;
            var outOfScope = page is { } pg && (string?)f["screen"] is { } screen && !FsdReview.PageInScope(scope, screen, pg.Address);
            if (section is null && page is { } p && !outOfScope) section = FsdReview.PageSection(p.Title, titled);
            var key = state == "undocumented"
                ? RulingEntry.LinkKey(section, RulingEntry.ControlLink(link.Key, link.Kind, note), link.Kind == "screen" && page is { } kp ? kp.Address : null)
                : $"{section ?? "-"}\u0001quote\u0001{FsdReview.NormalizeQuote(quote)}";
            if (!groups.TryGetValue(key, out var list)) { groups[key] = list = []; keys.Add(key); }
            list.Add((f, link, section, page, outOfScope));
        }
        var twins = ListedOnce(groups, keys);

        var file = new RulingsFile { Doc = doc, ReviewCommit = (string?)review["commit"] ?? "", FsdVersion = (string?)review["fsdVersion"] ?? "", ReviewHash = CanonicalJson.Hash(reviewText), SentencesHash = FsdSentences.FileHash(root, doc), Runs = reviewRuns };
        var blocks = new Dictionary<string, RulingSection>(StringComparer.Ordinal);
        foreach (var key in keys)
        {
            var list = groups[key];
            var differences = list.Where(x => (string)x.Finding["state"]! is "gap" or "conflict").ToList();
            var matches = list.Where(x => (string)x.Finding["state"]! == "match").ToList();
            var undocumented = list.Where(x => (string)x.Finding["state"]! == "undocumented").ToList();
            var use = undocumented.Count > 0 ? undocumented : differences.Count > 0 ? differences : matches;
            var state = undocumented.Count > 0 ? "undocumented"
                : differences.Count > 0 ? differences.Select(x => (string)x.Finding["state"]!).OrderBy(s => Array.IndexOf(FsdReview.States, s)).First() : "match";
            var first = use[0];
            var e = new RulingEntry
            {
                KeySection = first.Section, State = state,
                KeyQuote = state == "undocumented" ? null : onLine.TryGetValue(first.Finding, out var its) ? its.Words : (string?)first.Finding["fsdQuote"],
                Link = use.Select(x => x.Link).OrderBy(l => l.Precision).ThenBy(l => l.Key, StringComparer.Ordinal).First(),   // not by finding order: a re-review that reorders them mustn't flag
                Disagrees = (differences.Count > 0 && matches.Count > 0) || use.Any(x => (string?)x.Finding["line"] is { } id && disagree.Contains(id)),
                BySentence = use.All(x => (bool?)x.Finding[FsdSentences.BySentence] == true),
            };
            if (state == "undocumented")
            {
                e.KeyLink = RulingEntry.ControlLink(e.Link.Key, e.Link.Kind, noteOf[first.Finding]);
                if (e.Link.Kind == "screen" && use.Select(x => x.Page?.Address).Distinct().Single() is { } keyPage) e.KeyPage = keyPage;
                // D676: the page every finding is on, and whether fsd.scope leaves it out.
                if (use.Select(x => x.Page).Distinct().ToList() is [{ } onePage])
                {
                    (e.PageAddress, e.PageTitle) = onePage;
                    e.NotInScope = use.All(x => x.Out);
                }
                // D414: every finding a control the checklist left out (`S03.012`, not a whole screen `S03`, not the reviewer's own).
                e.OnDemand = use.All(x => (string?)x.Finding["item"] is { } item && item.Contains('.', StringComparison.Ordinal));
            }
            foreach (var (f, _, _, _, _) in use)
            {
                foreach (var ev in f["evidence"]!.AsArray().Select(x => ((string)x!).Trim())) if (!e.Evidence.Contains(ev)) e.Evidence.Add(ev);
                foreach (var r in f["runs"]?.AsArray().Select(x => (int)x!) ?? []) e.Runs.Add(r);
                if (noteOf[f] is { } note && !e.Notes.Contains(note)) e.Notes.Add(note);
            }
            if (e.IsMatch) e.Confidence = Confidence(e.Runs.Count >= reviewRuns && reviewRuns > 0, !e.Link.Fallback);
            if (e.KeySection is null) { file.Undocumented.Add(e); continue; }
            if (!blocks.TryGetValue(e.KeySection, out var block))
            {
                var s = sections.FirstOrDefault(x => permanent[(string)x["id"]!] == e.KeySection);
                block = new RulingSection
                {
                    SectionId = e.KeySection, Section = (string?)s?["id"] ?? e.KeySection, Title = (string?)s?["title"] ?? "",
                    TextHash = hashes.GetValueOrDefault(e.KeySection) ?? "",
                };
                if (s is null) warnings.Add($"review.json names section {e.KeySection}, which today's {doc} doesn't have.");
                blocks[e.KeySection] = block;
                file.Sections.Add(block);
            }
            block.Entries.Add(e);
        }
        return new Built(file, texts, hashes, order, warnings, twins);
    }

    /// <summary>D366 (4): high when every run found the match and its line is on a flow or a screen, medium for one, low for neither.</summary>
    public static string Confidence(bool everyRun, bool flowOrScreen) => (everyRun, flowOrScreen) switch
    {
        (true, true) => "high",
        (false, false) => "low",
        _ => "medium",
    };
}
