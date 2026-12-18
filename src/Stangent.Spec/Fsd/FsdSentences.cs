using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Spec.Pages;

namespace Stangent.Spec.Fsd;

/// <summary>One line of the FSD as the page shows it (a sentence, a list item, a table row): what can be asked about (D802).</summary>
/// <param name="Id">Its section's permanent id and a fingerprint of its words and what it stands under: the same while they are, wherever
/// it moves in the section. "Delete" under "Admins can:" and, later, under "Guests can't:" are two lines, each with its own answer.</param>
/// <param name="Under">What it stands under, where it says little alone: a list's lead-in, a table's columns. Several when its
/// words are in the section more than once.</param>
/// <param name="Skip">Why it isn't asked unless named, or null.</param>
/// <param name="Part">Which part of its section it is in, where the text has titles that aren't headings (D806).</param>
/// <param name="Block">Which paragraph, list or table of the section it is in, a lead-in counted with what it leads in to.</param>
public sealed record FsdLine(string Id, string Section, string SectionId, string Title, string Words, IReadOnlyList<string> Under, string? Skip, int Part = 0, int Block = 0);

/// <summary>
/// D802, D806: FSD sentences checked one by one, each with its reason, a section's lines in one call. <c>fsd sentences</c> lists the
/// lines, where each stands and the calls that would ask them; <c>fsd sentence</c> prepares a call; <see cref="Checker"/> reads the source in a throwaway worktree, as the reviewer does, told
/// nothing of a ruling, a test or a fix; <c>fsd sentence-check</c> checks what it cites and works out the sentence's answer from its
/// claims; <c>fsd sentences-merge</c> writes <c>specs/fsd/&lt;doc&gt;/sentences.json</c>, which <see cref="Rulings"/> reads beside
/// <c>review.json</c>, so a new review never loses an answer. A trial run stays in <c>.stangent/</c>.
/// </summary>
public static partial class FsdSentences
{
    public const string Checker = "stangent-sentence-checker";
    public const string OutputSchema = "fsd-sentence-output.v1.json";
    public const string Contract = "fsd-sentences";
    public const int Version = 1;
    public const string Does = "does", Different = "different", Missing = "missing", CantTell = "cant-tell", NoClaim = "no-claim";
    public static readonly string[] Answers = [Does, Different, Missing, CantTell, NoClaim];

    /// <summary>The section's text given with the line, at most: a longer section is cut around it (the whole FSD is a file beside).</summary>
    const int SectionChars = 8000;
    const string InputFile = "input.md", OutputFile = "output.json", CheckedFile = "checked.json";
    /// <summary>A header's cell is a label: longer than this and it may be a rule.</summary>
    const int LabelWords = 6;
    /// <summary>A typed title's most words: longer is a sentence. One of more than <see cref="SureTitleWords"/> still cuts the calls but is
    /// asked: "1.1 Users can reset their password" may be a title or a rule, and a rule not asked costs more than a title asked.</summary>
    const int TitleWords = 8, SureTitleWords = 2;
    /// <summary>Fewer lines than this in one part of a section don't make a call of their own: they go with the next part's.</summary>
    const int SmallPart = 3;

    public static string FileOf(string root, string doc) => Path.Combine(FsdImport.DocDir(root, doc), "sentences.json");
    public static string RunsDir(string root, string doc, bool trial) => Path.Combine(root, ".stangent", "fsd", doc, trial ? "sentences-trial" : "sentences");
    /// <summary>A call's folder: the line's id, or for several their section's and a fingerprint of which.</summary>
    public static string RunDir(string root, string doc, IReadOnlyList<string> ids, bool trial) => Path.Combine(RunsDir(root, doc, trial), CallKey(ids));
    static string CallKey(IReadOnlyList<string> ids) => ids.Count == 1 ? ids[0]
        : $"{ids[0][..ids[0].LastIndexOf('-')]}-{ids.Count}x{Fingerprint(string.Join(' ', ids.Order(StringComparer.Ordinal)))}";
    static string Fingerprint(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..8];

    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    // ---- the lines --------------------------------------------------------------------------------------------------------

    [GeneratedRegex(@"(?m)^\s{0,3}#{1,6}\s+(.*)$")]
    private static partial Regex HeadingLine();

    static string LineId(string sectionId, string words, IEnumerable<string> under) =>
        sectionId + "-" + Fingerprint(string.Join('\n', under.Prepend(words).Select(FsdReview.NormalizeQuote)));

    static bool LeadsIn(string words) => words.TrimEnd('*', '`', '_', ' ').EndsWith(':');
    static int WordCount(string words) => Quotes.Words(words).Count(w => w.Any(char.IsLetterOrDigit));

    [GeneratedRegex(@"^\d+(?:(?:\.\d+)+[.)]?|[.)])\s+(?=\p{L})")]
    private static partial Regex Numbered();

    [GeneratedRegex(@"^(\*\*|__)(?!\s)[^*_]+(\*\*|__):?$")]
    private static partial Regex AllBold();

    /// <summary>D806: a paragraph of its own that titles what follows, where the document's author typed a title without making it a
    /// heading: all bold, all capitals, or numbered; short, and not ending as a sentence does.</summary>
    static bool IsTitle(string words)
    {
        if (WordCount(words) is 0 or > TitleWords || words.TrimEnd('*', '_', ' ') is not { Length: > 0 } w || w[^1] is '.' or '!' or '?' or ';') return false;
        return AllBold().IsMatch(words) || Numbered().IsMatch(words) || (WordCount(words) > 1 && words.Any(char.IsLetter) && !words.Any(char.IsLower) && words.Any(char.IsUpper));
    }

    /// <summary>A first row of short labels with no figures, over rows of its own. Word doesn't say whether a first row is a header
    /// (D99), so one that could be a rule is asked, and one taken for a header is listed as such and can be asked by name.</summary>
    static bool IsHeader(List<List<string>> rows) =>
        rows.Count > 1 && rows[0].Count(c => c.Length > 0) > 1 && rows[0].All(c => !c.Any(char.IsDigit) && WordCount(c) <= LabelWords && !c.EndsWith('.'));

    /// <summary>Every line of the document, section by section, cut as the page cuts it (<see cref="FsdReading.SectionBlocks"/>). Nothing
    /// is left out: what isn't asked says why, a picture included.</summary>
    public static List<FsdLine> Lines(JsonObject document)
    {
        var result = new List<FsdLine>();
        foreach (var s in document["sections"]!.AsArray().OfType<JsonObject>())
        {
            var (number, title) = ((string)s["id"]!, (string)s["title"]!);
            var pid = (string?)s["permanentId"] ?? number;
            var text = (string?)s["text"] ?? "";
            var headings = HeadingLine().Matches(text).Select(m => m.Groups[1].Value.Trim()).ToHashSet(StringComparer.Ordinal);
            var at = new Dictionary<string, int>(StringComparer.Ordinal);
            var (part, block) = (0, 0);
            var from = result.Count;

            void Add(string words, string? under, string? skip)
            {
                if (words.Length == 0) return;
                var key = FsdReview.NormalizeQuote(words);
                if (at.TryGetValue(key, out var i))
                {
                    // The same words again under something else ("Delete" for admins, then for guests): one line, every place it stands.
                    var first = result[i];
                    result[i] = first with { Under = under is null || first.Under.Contains(under) ? first.Under : [.. first.Under, under], Skip = first.Skip is null || skip is null ? null : first.Skip };
                    return;
                }
                at[key] = result.Count;
                result.Add(new FsdLine("", number, pid, title, words, under is null ? [] : [under], skip ?? (WordCount(words) == 0 ? "it has no words" : null), part, block));
            }

            var blocks = FsdReading.SectionBlocks(text).OfType<JsonObject>().ToList();
            // A title has something under it: one followed by another is an item of a numbered list of rules.
            bool Titles(int b) => Alone(b) is { } words && (headings.Contains(words) || IsTitle(words)) && b + 1 < blocks.Count && (headings.Contains(words) || !(Alone(b + 1) is { } after && IsTitle(after)) && !(b > 0 && Numbered().IsMatch(words) && Alone(b - 1) is { } before && Numbered().IsMatch(before)));
            string? Alone(int b) => (string?)blocks[b]["kind"] == "sentences" && blocks[b]["sentences"]!.AsArray() is { Count: 1 } one ? (string)one[0]! : null;
            string? lead = null;
            for (var b = 0; b < blocks.Count; b++)
            {
                if (lead is null) block++;
                var next = b + 1 < blocks.Count ? (string?)blocks[b + 1]["kind"] : null;
                switch ((string)blocks[b]["kind"]!)
                {
                    case "sentences":
                        var sentences = blocks[b]["sentences"]!.AsArray().Select(x => (string)x!).ToList();
                        lead = null;
                        foreach (var (words, i) in sentences.Select((w, i) => (w, i)))
                        {
                            if (i == sentences.Count - 1 && next is "list" or "table" && LeadsIn(words)) { lead = words; Add(words, null, $"it leads in to the {next} under it, and is given with each line there"); }
                            else if (Titles(b)) { part++; Add(words, null, headings.Contains(words) || WordCount(Numbered().Replace(words, "")) <= SureTitleWords ? "it is a title" : null); }
                            else Add(words, null, WordCount(words) == 1 ? "it is one word" : null);
                        }
                        break;
                    case "list":
                        var items = blocks[b]["items"]!.AsArray().Select(x => (string)x!).ToList();
                        string? parent = null;
                        foreach (var (item, i) in items.Select((x, i) => (x, i)))
                        {
                            var under = string.Join(" ", new[] { lead, parent }.OfType<string>()) is { Length: > 0 } u ? u : null;
                            if (i < items.Count - 1 && LeadsIn(item)) { parent = item; Add(item, lead, "it leads in to the items after it, and is given with each of them"); continue; }
                            foreach (var words in FsdReading.Sentences(item)) Add(words, under, null);
                        }
                        // A list broken in two by a blank line still stands under its lead-in.
                        if (next != "list") lead = null;
                        break;
                    case "table":
                        var rows = blocks[b]["rows"]!.AsArray().Select(r => r!.AsArray().Select(c => (string)c!).ToList()).ToList();
                        var header = IsHeader(rows);
                        // Given with each row even when it isn't surely a header: "Comic | Archive" says little without it.
                        static string Cells(List<string> row) => string.Join(" | ", row.Select(c => c.Length == 0 ? "(empty)" : c));
                        // A row with an empty cell is given whole too: its words alone would slide under the wrong columns.
                        string? Columns(List<string> row) => rows.Count < 2 ? null : (header ? "a table with the columns " : "a table whose first row is ") + Cells(rows[0])
                            + (row.Any(c => c.Length == 0) ? ", this row being " + Cells(row) : "");
                        foreach (var (row, i) in rows.Select((r, i) => (r, i)))
                        {
                            var words = string.Join(" | ", row.Where(c => c.Length > 0));
                            if (i == 0 && header) Add(words, lead, "it is a table's header, and is given with each row");
                            else Add(words, string.Join(" ", new[] { lead, i == 0 ? null : Columns(row) }.OfType<string>()) is { Length: > 0 } u ? u : null, null);
                        }
                        lead = null;
                        break;
                    default:
                        // Never dropped silently (D111): what a screenshot says isn't checked, and the list says so.
                        result.Add(new FsdLine($"{pid}-picture-{b}", number, pid, title, (string?)blocks[b]["caption"] ?? "A picture", [], "it is a picture: what it shows isn't read"));
                        lead = null;
                        break;
                }
            }
            for (var i = from; i < result.Count; i++) if (result[i].Id.Length == 0) result[i] = result[i] with { Id = LineId(pid, result[i].Words, result[i].Under) };
        }
        return result;
    }

    /// <summary>D806: the lines to ask as calls. A section is one call, since its lines are read against the same code. One with titles of its
    /// own is cut at them, as it would be at headings; one still over <paramref name="size"/> is cut between paragraphs, lists and
    /// tables, and only a block itself over it is cut inside.</summary>
    public static List<List<FsdLine>> Calls(IEnumerable<FsdLine> asked, int size)
    {
        var calls = new List<List<FsdLine>>();
        foreach (var section in asked.GroupBy(l => l.SectionId))
        {
            var call = new List<FsdLine>();
            void Close() { if (call.Count > 0) calls.Add(call); call = []; }
            foreach (var block in section.GroupBy(l => l.Block).SelectMany(b => b.Chunk(size)))
            {
                if (call.Count + block.Length > size || (call.Count >= SmallPart && block[0].Part != call[^1].Part)) Close();
                call.AddRange(block);
            }
            Close();
        }
        return calls;
    }

    /// <summary>The findings that already speak of each line: the review's and the PM's rulings, joined to a line as the page joins them.</summary>
    static Dictionary<string, List<JsonObject>> Known(string root, string doc, JsonObject document, List<FsdLine> lines)
    {
        var permanent = document["sections"]!.AsArray().OfType<JsonObject>().ToDictionary(s => (string)s["id"]!, s => (string?)s["permanentId"] ?? (string)s["id"]!, StringComparer.Ordinal);
        var findings = new List<(string Section, string Quote, JsonObject Finding)>();
        var ruled = Rulings.Load(root, doc).File?.All.Where(e => e is { KeyQuote: not null, KeySection: not null, BySentence: false }).ToList() ?? [];
        var said = ruled.Select(e => (e.KeySection!, FsdReview.NormalizeQuote(e.KeyQuote))).ToHashSet();
        if (PageRun.LoadJson(FsdReview.ReviewJson(root, doc)) is JsonObject review)
            foreach (var f in review["findings"]!.AsArray().OfType<JsonObject>())
                if ((string?)f["fsdQuote"] is { } q && ((string?)f["sectionId"] ?? ((string?)f["section"] is { } n ? permanent.GetValueOrDefault(n, n) : null)) is { } pid
                    && !said.Contains((pid, FsdReview.NormalizeQuote(q))))
                    findings.Add((pid, q, new JsonObject { ["state"] = (string?)f["state"], ["note"] = (string?)f["note"] }));
        foreach (var e in ruled)
            findings.Add((e.KeySection!, e.KeyQuote!, new JsonObject { ["state"] = e.State, ["ruling"] = e.Ruling, ["note"] = e.Notes.FirstOrDefault() }));
        var known = new Dictionary<string, List<JsonObject>>(StringComparer.Ordinal);
        foreach (var (hits, f) in SpokenOf(document, lines, findings.Select(f => (f.Section, f.Quote))).Zip(findings))
            foreach (var l in hits) (known.TryGetValue(l.Id, out var list) ? list : known[l.Id] = []).Add(f.Finding);
        return known;
    }

    /// <summary>The lines each quote speaks of, joined as the page joins them: in its own section, or one under it.</summary>
    static List<List<FsdLine>> SpokenOf(JsonObject document, List<FsdLine> lines, IEnumerable<(string Section, string Quote)> quotes)
    {
        var above = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var open = new List<(int Level, string Id)>();
        foreach (var s in document["sections"]!.AsArray().OfType<JsonObject>())
        {
            var (level, pid) = ((int)s["level"]!, (string?)s["permanentId"] ?? (string)s["id"]!);
            open.RemoveAll(o => o.Level >= level);
            open.Add((level, pid));
            above[pid] = [.. open.Select(o => o.Id)];
        }
        var sections = lines.GroupBy(l => l.SectionId).Select(g => (Above: above.GetValueOrDefault(g.Key) ?? [], Lines: g.ToList(), Plain: g.Select(l => FsdReading.Plain(l.Words)).ToList())).ToList();
        return [.. quotes.Select(q => sections.Where(s => s.Above.Contains(q.Section)).SelectMany(s => FsdReading.Quoting(s.Plain, q.Quote).Select(i => s.Lines[i])).ToList())];
    }

    /// <summary>A review's findings that speak of a sentence already checked, for <see cref="Rulings"/> (D807): one that quotes part of it, or
    /// quotes it under a section above, is put on the sentence's own entry, so a person is never asked twice, with two answers; one
    /// spanning several sentences can't be, and the sentences it contradicts are marked as disagreeing.</summary>
    internal static (Dictionary<JsonObject, (string SectionId, string Words)> On, HashSet<string> Disagree) Joined(string root, string doc, JsonObject document, List<(JsonObject Finding, string Section, string Quote)> review)
    {
        var on = new Dictionary<JsonObject, (string, string)>(ReferenceEqualityComparer.Instance);
        var disagree = new HashSet<string>(StringComparer.Ordinal);
        var recorded = Recorded(root, doc).Values.Where(i => (string)i["answer"]! is Does or Different or Missing).ToDictionary(i => (string)i["id"]!, i => (string)i["answer"]!, StringComparer.Ordinal);
        if (recorded.Count == 0) return (on, disagree);
        foreach (var (hits, f) in SpokenOf(document, Lines(document), review.Select(r => (r.Section, r.Quote))).Zip(review))
        {
            if (hits is [var only]) { if (recorded.ContainsKey(only.Id)) on[f.Finding] = (only.SectionId, only.Words); continue; }
            foreach (var l in hits)
                if (recorded.TryGetValue(l.Id, out var answer) && (answer == Does) != ((string)f.Finding["state"]! == "match")) disagree.Add(l.Id);
        }
        return (on, disagree);
    }

    static Dictionary<string, JsonObject> Recorded(string root, string doc) =>
        ((PageRun.LoadJson(FileOf(root, doc)) as JsonObject)?["sentences"]?.AsArray().OfType<JsonObject>() ?? []).ToDictionary(i => (string)i["id"]!, StringComparer.Ordinal);

    /// <summary>Every line answered in a run still here, the newest answer where a line was asked more than once.</summary>
    static Dictionary<string, JsonObject> CheckedRuns(string root, string doc, bool trial)
    {
        var result = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        var dir = RunsDir(root, doc, trial);
        if (!Directory.Exists(dir)) return result;
        foreach (var run in Directory.GetDirectories(dir).Order(StringComparer.Ordinal))
            foreach (var item in (PageRun.LoadJson(Path.Combine(run, CheckedFile)) as JsonObject)?["sentences"]?.AsArray().OfType<JsonObject>() ?? [])
                if (!result.TryGetValue((string)item["id"]!, out var other) || string.CompareOrdinal((string)other["at"]!, (string)item["at"]!) < 0) result[(string)item["id"]!] = item;
        return result;
    }

    /// <summary><c>fsd sentences &lt;doc&gt;</c>: every line and where it stands: <c>to-ask</c>, <c>checked</c> (with its answer),
    /// <c>finding</c> (the review or a ruling already speaks of it) or <c>not-asked</c> (with why). Reads only. With
    /// <paramref name="trial"/>, the trial's answers beside what is already known of each line. <c>calls</c> is how they would be asked:
    /// a section's lines together, <c>fsd.sentencesPerCall</c> (or <paramref name="perCall"/>) at most; the lines named, or every one to
    /// ask, and for a trial also those with a finding, since those are what it is compared with.</summary>
    public static JsonObject List(StangentRepo repo, string doc, bool trial, string? section = null, IReadOnlyList<string>? named = null, int? perCall = null, bool again = false)
    {
        var size = perCall ?? repo.Config.Fsd.SentencesPerCall;
        if (size < 1) throw new StangentException("usage", "A call takes at least one sentence.", ExitCodes.Usage);
        var document = FsdOutline.Load(repo.Root, doc);
        var all = Lines(document);
        var known = Known(repo.Root, doc, document, all);
        var answers = trial ? CheckedRuns(repo.Root, doc, trial: true) : Recorded(repo.Root, doc);
        // Checked and not merged yet (an interrupted batch): not asked twice.
        if (!trial) foreach (var (id, c) in CheckedRuns(repo.Root, doc, trial: false)) answers.TryAdd(id, c);
        var lines = all.Where(l => section is null || l.SectionId == section || l.Section == section).ToList();
        if (section is not null && lines.Count == 0 && !document["sections"]!.AsArray().Any(s => (string?)s!["permanentId"] == section || (string?)s["id"] == section))
            throw new StangentException("no_section", $"{doc} has no section {section}; `stangent fsd outline {doc}` lists them.", ExitCodes.NotFound);
        var listed = new JsonArray();
        foreach (var l in lines)
        {
            var answer = answers.GetValueOrDefault(l.Id);
            var standing = answer is not null ? "checked" : known.ContainsKey(l.Id) ? "finding" : l.Skip is not null ? "not-asked" : "to-ask";
            var o = new JsonObject { ["id"] = l.Id, ["section"] = l.Section, ["sectionId"] = l.SectionId, ["words"] = l.Words, ["standing"] = standing };
            if (standing == "not-asked") o["why"] = l.Skip;
            if (answer is not null) foreach (var k in new[] { "answer", "why", "claims", "elsewhere", "commit" }) if (answer[k] is { } v) o[k] = v.DeepClone();
            if (known.TryGetValue(l.Id, out var ks)) o["known"] = new JsonArray([.. ks.Select(k => (JsonNode)k.DeepClone())]);
            listed.Add((JsonNode)o);
        }
        var asked = named is { Count: > 0 } ? named.Select(id => Line(doc, all, id)).DistinctBy(l => l.Id).ToList()
            : lines.Where(l => l.Skip is null && (again || !answers.ContainsKey(l.Id)) && (trial || !known.ContainsKey(l.Id))).ToList();
        var calls = Calls(asked, size).Select(c => (JsonNode)new JsonArray([.. c.Select(l => (JsonNode)l.Id)]));
        int Standing(string s) => listed.Count(l => (string)l!["standing"]! == s);
        return new JsonObject
        {
            ["doc"] = doc, ["trial"] = trial,
            ["counts"] = new JsonObject
            {
                ["lines"] = listed.Count, ["toAsk"] = Standing("to-ask"), ["checked"] = Standing("checked"), ["finding"] = Standing("finding"), ["notAsked"] = Standing("not-asked"),
                ["answers"] = new JsonObject([.. Answers.Select(a => KeyValuePair.Create(a, (JsonNode?)listed.Count(l => (string?)l!["answer"] == a)))]),
            },
            ["calls"] = new JsonArray([.. calls]),
            ["lines"] = listed,
        };
    }

    /// <summary>What a sentence's answer says, in words.</summary>
    public static string AnswerWords(string answer) => answer switch
    {
        Does => "The app does this",
        Different => "The app does something else",
        Missing => "The app doesn't do this",
        CantTell => "Can't tell from the code",
        _ => "Nothing to check: it says nothing the app could do",
    };

    /// <summary><see cref="List"/> to read: each section's lines, the answer and its reason under each.</summary>
    public static string ListText(JsonNode result)
    {
        var sb = new StringBuilder();
        var c = result["counts"]!;
        sb.Append($"{(int)c["lines"]!} lines: {(int)c["checked"]!} checked, {(int)c["finding"]!} with a finding already, {(int)c["toAsk"]!} to ask, {(int)c["notAsked"]!} not asked\n");
        string? section = null;
        foreach (var l in result["lines"]!.AsArray().OfType<JsonObject>())
        {
            if ((string)l["section"]! != section) sb.Append($"\n## {section = (string)l["section"]!}\n\n");
            sb.Append($"- {(string)l["words"]!}  (`{(string)l["id"]!}`)\n");
            if ((string?)l["answer"] is { } answer)
            {
                sb.Append($"  - **{AnswerWords(answer)}.** {(string?)l["why"]}".TrimEnd()).Append('\n');
                foreach (var claim in l["claims"]?.AsArray().OfType<JsonObject>() ?? [])
                    sb.Append($"    - “{(string)claim["words"]!}”: {AnswerWords((string)claim["answer"]!).ToLowerInvariant()}. {(string)claim["note"]!} {string.Join(", ", claim["evidence"]!.AsArray().Select(e => $"`{(string)e!["at"]!}`"))}".TrimEnd()).Append('\n');
                foreach (var e in l["elsewhere"]?.AsArray().OfType<JsonObject>() ?? []) sb.Append($"    - {ElsewhereWords(e)}\n");
            }
            else sb.Append((string)l["standing"]! switch { "to-ask" => "  - To ask.\n", "not-asked" => $"  - Not asked: {(string?)l["why"]}.\n", _ => "" });
            foreach (var k in l["known"]?.AsArray().OfType<JsonObject>() ?? [])
                sb.Append($"  - Already known: {TruthMap.StateWords((string)k["state"]!)}{((string?)k["ruling"] is { } r ? $"; ruled: {TruthMap.RulingWords(r)}" : "")}. {(string?)k["note"]}".TrimEnd()).Append('\n');
        }
        return sb.ToString();
    }

    static string ElsewhereWords(JsonObject e) => $"{(string)e["title"]!}, {(string)e["section"]!}, also says: “{Quotes.Normalize((string)e["quote"]!)}” {(string)e["note"]!}".TrimEnd();

    // ---- prepare ----------------------------------------------------------------------------------------------------------

    static FsdLine Line(string doc, List<FsdLine> lines, string id) =>
        lines.FirstOrDefault(l => l.Id == id && !l.Id.Contains("-picture-", StringComparison.Ordinal))
        ?? throw new StangentException("no_line", $"{doc} has no line {id} to ask about (a line's id changes with its words). `stangent fsd sentences {doc}` lists them.", ExitCodes.NotFound);

    /// <summary>The lines of one call, in the FSD's order: one section's, since they are read against the same code.</summary>
    static List<FsdLine> Lines(string doc, List<FsdLine> all, IReadOnlyList<string> ids)
    {
        if (ids.Count == 0) throw new StangentException("usage", "Name the sentence(s) to ask.", ExitCodes.Usage);
        var lines = ids.Select(id => Line(doc, all, id)).DistinctBy(l => l.Id).OrderBy(all.IndexOf).ToList();
        if (lines.Select(l => l.SectionId).Distinct().Count() > 1)
            throw new StangentException("usage", "One call asks the sentences of one section; `stangent fsd sentences` gives the calls.", ExitCodes.Usage);
        return lines;
    }

    /// <summary>Every imported FSD the line may be read against: its own first, then the rest, since requirements come in several
    /// documents. One that can't be read is left out of the file and named in it.</summary>
    static string Documents(string root, string doc, JsonObject document)
    {
        var sb = new StringBuilder($"<!-- document id: {doc} -->\n").Append(FsdReview.Markdown(document));
        foreach (var other in FsdImport.Documents(root).Where(d => (string)d["id"]! != doc).OrderBy(d => (string)d["id"]!, StringComparer.Ordinal))
            sb.Append($"\n<!-- document id: {(string)other["id"]!} -->\n").Append(FsdReview.Markdown(other));
        return sb.ToString();
    }

    static string Around(string text, IReadOnlyList<FsdLine> asked)
    {
        if (text.Length <= SectionChars) return text;
        var lines = text.Split('\n');
        // A table row's words are its cells joined, so its first cell finds it.
        var at = asked.Select(l => FsdReading.Plain(l.Words.Split(" | ")[0]) is var w ? w[..Math.Min(w.Length, 30)] : "")
            .Select(start => Array.FindIndex(lines, l => FsdReading.Plain(l).Contains(start, StringComparison.Ordinal))).Where(i => i >= 0).DefaultIfEmpty(0).ToList();
        var (from, to) = (at.Min(), at.Max());
        var size = lines[from..(to + 1)].Sum(l => l.Length + 1);
        while (size < SectionChars && (from > 0 || to < lines.Length - 1))
        {
            if (from > 0) size += lines[--from].Length + 1;
            if (to < lines.Length - 1) size += lines[++to].Length + 1;
        }
        return (from > 0 ? "[cut: the section starts earlier]\n" : "") + string.Join('\n', lines[from..(to + 1)]) + (to < lines.Length - 1 ? "\n[cut: the section goes on]" : "");
    }

    /// <summary>The agent's prompt: what to do, then each line with what it stands under, and their section. No ruling, finding, test or
    /// fix is in it: the answer must not be led.</summary>
    static string Input(JsonObject document, IReadOnlyList<FsdLine> lines)
    {
        var sections = document["sections"]!.AsArray().OfType<JsonObject>().ToList();
        var at = sections.FindIndex(s => ((string?)s["permanentId"] ?? (string)s["id"]!) == lines[0].SectionId);
        var path = new List<string>();
        for (int i = at, level = int.MaxValue; i >= 0; i--)
            if ((int)sections[i]["level"]! < level) { level = (int)sections[i]["level"]!; path.Insert(0, (string)sections[i]["title"]!); }
        var source = $"the FSD, §{lines[0].Section}";
        var sb = new StringBuilder(Bundles.Instructions("sentence-checker.md").TrimEnd('\n')).Append("\n\n");
        sb.Append(lines.Count == 1 ? "# The sentence\n\n" : $"# The {lines.Count} sentences\n\n");
        foreach (var line in lines)
        {
            sb.Append(Untrusted.Section($"## {line.Id}", source, line.Words));
            if (line.Under.Count > 0)
                sb.Append(Untrusted.Section(line.Under.Count == 1 ? "It stands under:" : "It stands in more than one place, under each of these:", source, string.Join("\n", line.Under.Select(u => $"- {u}"))));
        }
        sb.Append(Untrusted.Section("# Their section", source, string.Join(" > ", path) + "\n\n" + Around((string?)sections[at]["text"] ?? "", lines)));
        return sb.ToString();
    }

    /// <summary><c>fsd sentence &lt;doc&gt; &lt;line&gt;...</c>: writes a call's input and names the agent, or says it is current (the same words,
    /// section and commit, already checked) unless <paramref name="again"/>.</summary>
    public static RunStep Prepare(StangentRepo repo, string doc, IReadOnlyList<string> ids, bool trial, bool again)
    {
        var document = FsdOutline.Load(repo.Root, doc);
        AiPolicy.EnsureAllowed(repo.Config, "fsd sentence");
        var all = Lines(document);
        var lines = Lines(doc, all, ids);
        if (!trial && Known(repo.Root, doc, document, all) is var known && lines.Where(l => known.ContainsKey(l.Id)).ToList() is { Count: > 0 } spoken)
            throw new StangentException("has_finding", $"{string.Join(", ", spoken.Select(l => l.Id))} already has a finding, so a second answer would stand beside it. Pass --trial to ask it without recording the answer.", ExitCodes.Usage);
        var input = Input(document, lines);
        var hash = "sha256:" + CanonicalJson.Hash(Untrusted.Plain(input));
        // D813: a recorded answer is about prod's code, so it runs only where that is on disk; a trial records nothing and runs anywhere.
        var commit = (trial ? ProdCode.Find(repo) : ProdCode.Require(repo, "fsd sentence")).Commit;
        var dir = RunDir(repo.Root, doc, ids, trial);
        if (!again && PageRun.LoadJson(Path.Combine(dir, "state.json")) is JsonObject old
            && (string?)old["stage"] == "checked" && (string?)old["inputs"] == hash && (string?)old["commit"] == commit)
            return new RunStep("current", "none");
        RunShelf.Clear(dir);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, InputFile), input);
        File.WriteAllText(Path.Combine(dir, FsdReview.FsdFile), Documents(repo.Root, doc, document));
        var state = new JsonObject
        {
            ["doc"] = doc, ["call"] = CallKey(ids), ["lines"] = new JsonArray([.. lines.Select(l => (JsonNode)l.Id)]), ["trial"] = trial,
            ["inputs"] = hash, ["commit"] = commit, ["retryUsed"] = false, ["accepted"] = new JsonObject(), ["usage"] = Usage.None.ToJson(),
        };
        Move(repo.Root, state, "prepared", "prepared");
        SaveState(dir, state);
        return Next(repo.Root, dir, "prepared");
    }

    static RunStep Next(string root, string dir, string status) => new(status, "sentence", Checker,
        $"Input: {Rel(root, Path.Combine(dir, InputFile))}\nFSD: {Rel(root, Path.Combine(dir, FsdReview.FsdFile))}\nWrite your JSON to: {Rel(root, Path.Combine(dir, OutputFile))}",
        Rel(root, Path.Combine(dir, OutputFile)), Schema: OutputSchema);

    static void Move(string root, JsonObject state, string to, string reason) =>
        StateChanges.Apply(root, state, StateKinds.FsdSentenceRun, $"{(string)state["doc"]!}/{((bool)state["trial"]! ? "sentences-trial" : "sentences")}/{(string)state["call"]!}", to, StateActor.Code("stangent fsd sentence"), reason);

    static void SaveState(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, "state.json"), CanonicalJson.Serialize(state));

    /// <summary>The reviewer's limits (D101, D401) under <c>fsd.sentenceBudget</c>, which is for one sentence: each further one in the call
    /// adds a third of it, as they share the code read. A retry gets what is left.</summary>
    public static JsonObject DriverLimits(StangentRepo repo, string doc, IReadOnlyList<string> ids, bool trial)
    {
        var (budget, share) = (repo.Config.Fsd.SentenceBudget, 1 + (ids.Count - 1) / 3.0);
        return FsdReview.SearchLimits(repo, (int)Math.Ceiling(budget.Turns * share), Math.Round(budget.Usd * share, 2), PageRun.LoadJson(Path.Combine(RunDir(repo.Root, doc, ids, trial), "state.json")) as JsonObject);
    }

    // ---- check ------------------------------------------------------------------------------------------------------------

    [GeneratedRegex(@"[\w-]+\.\w+:\d+")]
    private static partial Regex CodePlace();

    /// <summary>Text as a line and a claim's words are compared: emphasis gone, a table's bars as spaces.</summary>
    static string Comparable(string s) => FsdReview.NormalizeQuote(s.Replace('|', ' '));

    /// <summary>One line's answer as checked: its record when it holds (with what was let go), or the problems.</summary>
    sealed record Judged(JsonObject? Item, List<string> Problems);

    /// <summary><c>fsd sentence-check &lt;doc&gt; &lt;line&gt;...</c>: the schema, then each line's claims: its words are the sentence's, its
    /// lines hold what it quotes. One retry, for the lines that failed only, with every error; after it, a claim that still fails counts
    /// as "can't tell", never as an answer, and a line with no answer at all is not recorded and asked again next time. Each sentence's
    /// answer is code's, from its claims.</summary>
    public static RunStep Check(StangentRepo repo, string doc, IReadOnlyList<string> ids, bool trial, Usage? usage)
    {
        var dir = RunDir(repo.Root, doc, ids, trial);
        var named = string.Join(' ', ids);
        var state = PageRun.LoadJson(Path.Combine(dir, "state.json")) as JsonObject
            ?? throw new StangentException("not_prepared", $"{named} of {doc} isn't prepared. Run `stangent fsd sentence {doc} {named}` first.", ExitCodes.Usage);
        if ((string?)state["stage"] == "checked") return new RunStep("current", "none");
        if ((string?)state["stage"] == "failed")
            return new RunStep("failed", "none", Errors: [.. (state["errors"] as JsonArray ?? []).Select(e => (string)e!), $"`stangent fsd sentence {doc} {named}` starts it again."]);
        var file = Path.Combine(dir, OutputFile);
        if ((string?)state["stage"] == "retry" && usage is null && !File.Exists(file))
            throw new StangentException("no_output", $"The retry has no answer yet ({Rel(repo.Root, file)}). Run the checker with the retry's prompt, or pass --usage for a call that returned nothing.", ExitCodes.Usage);
        var document = FsdOutline.Load(repo.Root, doc);
        var lines = Lines(doc, Lines(document), ids);
        if ((string)state["inputs"]! != "sha256:" + CanonicalJson.Hash(Untrusted.Plain(Input(document, lines))))
            throw new StangentException("fsd_changed", $"The section changed since {named} was prepared. Prepare it again: `stangent fsd sentence {doc} {named}`.", ExitCodes.Usage);
        state["usage"] = Usage.FromJson(state["usage"]).Add(usage ?? Usage.None).ToJson();
        var retried = (bool?)state["retryUsed"] == true;

        var errors = new List<string>();
        var output = PageChecks.Parse(File.Exists(file) ? File.ReadAllText(file) : "", errors) as JsonObject;
        if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
        if (errors.Count == 0 && output!["sentences"] is not JsonArray) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep(OutputSchema, output.ToJsonString()).Select(e => $"Schema: {e}"));
        if (output is null && (!File.Exists(file) || new FileInfo(file).Length == 0))
            errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, answer with what you have backed with code so far; \"cant-tell\" is an answer.");

        var accepted = state["accepted"]!.AsObject();
        var waiting = lines.Where(l => !accepted.ContainsKey(l.Id)).ToList();
        // Each sentence is read on its own, so a slip in one costs the others nothing.
        var given = new Dictionary<string, List<JsonObject>>(StringComparer.Ordinal);
        if (errors.Count == 0)
            foreach (var s in output!["sentences"]!.AsArray())
                if (s is JsonObject o && o["id"] is JsonValue v && v.TryGetValue<string>(out var id)) (given.TryGetValue(id.Trim(), out var list) ? list : given[id.Trim()] = []).Add(o);
                else errors.Add("an answer has no id; give the one from the sentence's heading");
        foreach (var id in given.Keys.Where(id => lines.All(l => l.Id != id))) errors.Add($"there is no sentence \"{Short(id)}\" here; give the id from the sentence's heading");
        var source = new FsdReview.FindingChecker(repo.Root, document, (string)state["commit"]!);
        var problems = new List<string>(errors);
        foreach (var line in waiting)
        {
            var judged = !given.TryGetValue(line.Id, out var said) ? new Judged(null, ["it has no answer; answer every sentence (\"cant-tell\" is an answer)"])
                // Which of two answers was meant isn't for code to pick.
                : said.Count > 1 ? new Judged(null, ["it is answered twice; give it one answer"])
                : SchemaRegistry.Embedded.ValidateDeep(OutputSchema, new JsonObject { ["sentences"] = new JsonArray(said[0].DeepClone()) }.ToJsonString()) is { Count: > 0 } slips
                    ? new Judged(null, [.. slips.Select(e => $"Schema: {e}")])
                : Judge(repo.Root, doc, document, line, said[0], source);
            problems.AddRange(judged.Problems.Select(p => $"{line.Id}: {p}"));
            if (judged.Item is not null && (judged.Problems.Count == 0 || retried)) accepted[line.Id] = judged.Item;
        }

        var open = lines.Where(l => !accepted.ContainsKey(l.Id)).ToList();
        if (open.Count > 0 && !retried)
        {
            state["retryUsed"] = true;
            // What holds is kept now: a run stopped before its retry ends loses none of it.
            if (accepted.Count > 0) Record(dir, state, lines);
            Move(repo.Root, state, "retry", "the code check failed");
            SaveState(dir, state);
            var sb = new StringBuilder("# The code check failed\n\n");
            if (accepted.Count > 0) sb.Append($"{accepted.Count} of your answers are accepted and kept. ");
            sb.Append($"Answer {(open.Count == 1 ? "this one" : "these")} again, whole, and leave the others out of the file: {string.Join(", ", open.Select(l => l.Id))}. ");
            sb.Append("After one more check, a claim that still fails counts as \"can't tell\".\n\n");
            foreach (var p in problems.Take(60)) sb.Append($"- {p}\n");
            File.WriteAllText(Path.Combine(dir, "feedback.md"), sb.ToString());
            var previous = Path.Combine(dir, "previous-" + OutputFile);
            if (File.Exists(file)) File.Move(file, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
            var next = Next(repo.Root, dir, "retry");
            return next with
            {
                Errors = problems,
                Prompt = next.Prompt + $"\nYour previous attempt: {Rel(repo.Root, previous)}\nWhat to fix: {Rel(repo.Root, Path.Combine(dir, "feedback.md"))}",
            };
        }
        // Nothing usable for any line: nothing is recorded, and they are asked again next time.
        if (accepted.Count == 0)
        {
            Move(repo.Root, state, "failed", "no answer after the retry");
            state["errors"] = new JsonArray([.. problems.Take(10).Select(e => (JsonNode)e)]);
            SaveState(dir, state);
            return new RunStep("failed", "none", Errors: problems);
        }

        Record(dir, state, lines);
        Move(repo.Root, state, "checked", open.Count > 0 ? $"recorded, {open.Count} with no answer" : "recorded");
        SaveState(dir, state);
        // "partial": some lines have no answer, so a driver doesn't read it as all done.
        return new RunStep(open.Count > 0 ? "partial" : "recorded", "none", Errors: problems.Count > 0 ? [.. problems.Select(p => $"not accepted: {p}")] : null);
    }

    /// <summary>The call's accepted answers so far, for the list and the merge to read.</summary>
    static void Record(string dir, JsonObject state, List<FsdLine> lines)
    {
        var accepted = state["accepted"]!.AsObject();
        var spent = Usage.FromJson(state["usage"]);
        var at = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        var items = new JsonArray();
        foreach (var line in lines.Where(l => accepted.ContainsKey(l.Id)))
        {
            var item = accepted[line.Id]!.DeepClone().AsObject();
            item["commit"] = (string)state["commit"]!;
            item["at"] = at;
            item["model"] = spent.Run?.Model ?? spent.Model ?? "unknown";
            item["effort"] = spent.Run?.Effort ?? "unknown";
            // The call's cost shared evenly, so the record adds up to what was paid, and how many it was shared with.
            item["costUsd"] = Math.Round(spent.CostUsd / accepted.Count, 6);
            item["askedWith"] = lines.Count - 1;
            items.Add((JsonNode)item);
        }
        Quotes.WriteAtomic(Path.Combine(dir, CheckedFile), CanonicalJson.Serialize(new JsonObject { ["sentences"] = items, ["unanswered"] = new JsonArray([.. lines.Where(l => !accepted.ContainsKey(l.Id)).Select(l => (JsonNode)l.Id)]), ["costUsd"] = spent.CostUsd }));
    }

    /// <summary>One line's answer: each claim, the words no claim covers, and the sentences named elsewhere.</summary>
    static Judged Judge(string root, string doc, JsonObject document, FsdLine line, JsonObject said, FsdReview.FindingChecker source)
    {
        var problems = new List<string>();
        var claims = new List<JsonObject>();
        var elsewhere = new JsonArray();
        var noClaim = string.IsNullOrWhiteSpace((string?)said["noClaim"]) ? null : ((string)said["noClaim"]!).Trim();
        var given = said["claims"]!.AsArray().OfType<JsonObject>().ToList();
        if (noClaim is not null && given.Count > 0) problems.Add("noClaim is for a sentence with nothing to check; with claims, it is null");
        if (noClaim is null && given.Count == 0) problems.Add("give the sentence's claims, or say in noClaim why it has none");
        for (var i = 0; i < given.Count; i++)
        {
            var (claim, wrong) = CheckClaim(given[i], line, source);
            problems.AddRange(wrong.Select(p => $"claims[{i}]: {p}"));
            if (wrong.Count == 0) claims.Add(claim);
            // Its words stay, so the sentence never reads as fully answered without them.
            else if (InLine((string)given[i]["words"]!, line))
                claims.Add(Unanswered((string)given[i]["words"]!, "The check's answer for this didn't hold: " + string.Join("; ", wrong) + "."));
            // Nor without a claim whose words aren't the sentence's: what it was about isn't known, so neither is the whole.
            else claims.Add(Unanswered(line.Words, $"Part of the check's answer didn't hold: it answered for \"{Short((string)given[i]["words"]!)}\", which the sentence doesn't say."));
        }
        if (given.Count > 0)
            foreach (var words in Uncovered(line, given.Select(c => (string)c["words"]!)).Where(w => WordCount(w) > 0))
            {
                problems.Add($"no claim covers \"{Short(words)}\"; every word of the sentence belongs to a claim");
                claims.Add(Unanswered(words, "The check gave no answer for these words."));
            }
        foreach (var (e, i) in said["elsewhere"]!.AsArray().OfType<JsonObject>().Select((e, i) => (e, i)))
            if (Elsewhere(root, doc, document, line, e, out var found) is { } p) problems.Add($"elsewhere[{i}]: {p}");
            else elsewhere.Add((JsonNode)found!);
        // Claims win over a "nothing to check" said beside them.
        if (claims.Count > 0) noClaim = null;
        else if (noClaim is null) return new Judged(null, problems);
        return new Judged(new JsonObject
        {
            ["id"] = line.Id, ["section"] = line.Section, ["sectionId"] = line.SectionId, ["words"] = line.Words,
            ["answer"] = noClaim is not null ? NoClaim : AnswerOf([.. claims.Select(c => (string)c["answer"]!)]), ["why"] = noClaim,
            ["claims"] = new JsonArray([.. claims]), ["elsewhere"] = elsewhere,
        }, problems);
    }

    /// <summary>Any difference makes the sentence differ; "missing" only when the app does none of it, since the PM may then take the whole
    /// sentence out of the FSD (D760); all done is "does"; anything else is "can't tell".</summary>
    public static string AnswerOf(IReadOnlyList<string> claims) =>
        claims.All(c => c == Missing) ? Missing : claims.Any(c => c is Missing or Different) ? Different : claims.All(c => c == Does) ? Does : CantTell;

    static JsonObject Unanswered(string words, string note) => new() { ["words"] = words.Trim(), ["answer"] = CantTell, ["note"] = note, ["evidence"] = new JsonArray() };

    static bool InLine(string words, FsdLine line) => FsdReview.WholeWords(Comparable(words), Comparable(line.Words));

    static (JsonObject Claim, List<string> Problems) CheckClaim(JsonObject c, FsdLine line, FsdReview.FindingChecker source)
    {
        var problems = new List<string>();
        var (words, answer, note) = ((string)c["words"]!, (string)c["answer"]!, ((string)c["note"]!).Trim());
        if (!InLine(words, line)) problems.Add($"\"{Short(words)}\" isn't word for word part of the sentence (copy one run of its words)");
        if (note.Length == 0) problems.Add("say in note what the app does");
        if (CodePlace().IsMatch(note)) problems.Add("the note is for a product manager: no file or line in it, those go in evidence");
        var evidence = new JsonArray();
        foreach (var e in c["evidence"]!.AsArray().OfType<JsonObject>())
        {
            var (at, text) = (((string)e["at"]!).Trim(), ((string?)e["text"] ?? "").Trim());
            if (source.EvidenceProblem(at) is { } p) { problems.Add(p); continue; }
            if (text.Length == 0)
            {
                if (answer is Does or Different) { problems.Add($"evidence \"{at}\": copy the code of that line in text"); continue; }
            }
            else if (source.Place(at, text) is { } place) at = place;
            else { problems.Add($"evidence \"{at}\": those lines don't hold \"{Short(text)}\" (copy the code as it is in the file, at least {Quotes.MinSourceChars} characters)"); continue; }
            evidence.Add((JsonNode)new JsonObject { ["at"] = at, ["text"] = text });
        }
        if (evidence.Count == 0 && answer != CantTell && problems.Count == 0)
            problems.Add(answer == Missing ? "a missing claim names where you looked: the file it would be in" : $"a claim answered \"{answer}\" names the line(s) that show it");
        return (new JsonObject { ["words"] = words.Trim(), ["answer"] = answer, ["note"] = note, ["evidence"] = evidence }, problems);
    }

    /// <summary>The runs of the sentence's words that no claim holds.</summary>
    static List<string> Uncovered(FsdLine line, IEnumerable<string> claims)
    {
        var words = Quotes.Words(Comparable(line.Words));
        var covered = new bool[words.Count];
        foreach (var claim in claims.Select(c => Quotes.Words(Comparable(c))).Where(c => c.Count > 0))
            for (var i = 0; i + claim.Count <= words.Count; i++)
                if (claim.Select((w, j) => Bare(w) == Bare(words[i + j])).All(x => x)) Array.Fill(covered, true, i, claim.Count);
        var result = new List<string>();
        for (var i = 0; i < words.Count; i++)
        {
            if (covered[i]) continue;
            var from = i;
            while (i < words.Count && !covered[i]) i++;
            result.Add(string.Join(' ', words.GetRange(from, i - from)));
        }
        return result;
        static string Bare(string w) => w.Trim('.', ',', ';', ':', '!', '?', '(', ')', '"', '\'');
    }

    /// <summary>Another sentence that changes or contradicts this one, in this document or another: its words checked as any FSD quote's.</summary>
    static string? Elsewhere(string root, string doc, JsonObject document, FsdLine line, JsonObject e, out JsonObject? found)
    {
        found = null;
        var (inDoc, section, quote) = (((string)e["doc"]!).Trim(), ((string)e["section"]!).Trim(), (string)e["quote"]!);
        var other = inDoc == doc ? document : FsdImport.Documents(root).FirstOrDefault(d => (string)d["id"]! == inDoc);
        if (other is null) return $"there's no document \"{Short(inDoc)}\"; give the id in the comment above its title";
        if (!FsdReview.SectionTexts(other).TryGetValue(section, out var text)) return $"there's no section \"{Short(section)}\" in {inDoc}; give the id exactly as in its heading's brackets";
        if (!FsdReview.Quoted(quote, text)) return $"\"{Short(quote)}\" isn't word for word in section {section} of {inDoc}";
        if (inDoc == doc && Comparable(quote) == Comparable(line.Words)) return "that is the sentence itself";
        found = new JsonObject { ["doc"] = inDoc, ["title"] = (string)other["title"]!, ["section"] = section, ["quote"] = quote.Trim(), ["note"] = ((string)e["note"]!).Trim() };
        return null;
    }

    static string Short(string s) => s.Length > 80 ? s[..80] + "…" : s;

    // ---- merge ------------------------------------------------------------------------------------------------------------

    /// <summary><c>fsd sentences-merge &lt;doc&gt;</c>: every checked line into <c>specs/fsd/&lt;doc&gt;/sentences.json</c>, the newer answer
    /// kept where there are two. A line whose words left the FSD goes out, named (git keeps it). Code only.</summary>
    public static JsonObject Merge(StangentRepo repo, string doc)
    {
        var document = FsdOutline.Load(repo.Root, doc);
        var lines = Lines(document);
        var order = lines.Select((l, i) => (l.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var items = Recorded(repo.Root, doc);
        var added = 0;
        foreach (var (id, c) in CheckedRuns(repo.Root, doc, trial: false))
        {
            if (items.TryGetValue(id, out var old) && string.CompareOrdinal((string)old["at"]!, (string)c["at"]!) >= 0) continue;
            items[id] = c;
            added++;
        }
        var gone = items.Values.Where(i => !order.ContainsKey((string)i["id"]!)).ToList();
        var kept = items.Values.Except(gone).OrderBy(i => order[(string)i["id"]!]).ToList();
        // A section renumbered since: its line reads by today's number.
        foreach (var i in kept) i["section"] = lines[order[(string)i["id"]!]].Section;
        var file = new JsonObject { ["contract"] = Contract, ["version"] = Version, ["doc"] = doc, ["sentences"] = new JsonArray([.. kept.Select(i => (JsonNode)i.DeepClone())]) };
        var errors = SchemaRegistry.Embedded.Validate($"fsd-sentences.v{Version}.json", file.ToJsonString());
        if (errors.Count > 0) throw new StangentException("bad_sentences", $"sentences.json doesn't match its contract: {errors[0]}");
        var path = FileOf(repo.Root, doc);
        if (kept.Count > 0 || File.Exists(path)) Quotes.WriteAtomic(path, CanonicalJson.Serialize(file));
        return new JsonObject
        {
            ["doc"] = doc, ["file"] = Rel(repo.Root, path), ["sentences"] = kept.Count, ["added"] = added,
            ["answers"] = new JsonObject([.. Answers.Select(a => KeyValuePair.Create(a, (JsonNode?)kept.Count(i => (string)i["answer"]! == a)))]),
            ["gone"] = new JsonArray([.. gone.Select(g => (JsonNode)$"{(string)g["sectionId"]!}: “{Short((string)g["words"]!)}”")]),
            ["next"] = $"stangent fsd rulings {doc}",
        };
    }

    // ---- the truth map ----------------------------------------------------------------------------------------------------

    /// <summary>The recorded answers as findings, for <see cref="Rulings"/> to read beside the review's: one per claim that says something,
    /// all in the sentence's one state. "Can't tell" and "nothing to check" are no finding: they stay in the list. A line the FSD no
    /// longer has gives none, so its entry is dropped, or kept as not found again where a person worked on it.</summary>
    internal static List<JsonObject> Findings(string root, string doc, JsonObject document)
    {
        var recorded = Recorded(root, doc);
        if (recorded.Count == 0) return [];
        var findings = new List<JsonObject>();
        foreach (var line in Lines(document))
        {
            if (!recorded.TryGetValue(line.Id, out var item) || (string)item["answer"]! is not (Does or Different or Missing)) continue;
            var answer = (string)item["answer"]!;
            var claims = item["claims"]!.AsArray().OfType<JsonObject>().Where(c => answer == Does || (string)c["answer"]! is Different or Missing).ToList();
            var also = string.Concat((item["elsewhere"]?.AsArray().OfType<JsonObject>() ?? []).Select(e => " " + ElsewhereWords(e)));
            foreach (var (c, i) in claims.Select((c, i) => (c, i)))
                findings.Add(new JsonObject
                {
                    ["state"] = answer switch { Does => "match", Missing => "gap", _ => "conflict" },
                    ["section"] = line.Section, ["sectionId"] = line.SectionId, ["fsdQuote"] = line.Words, ["screen"] = null,
                    ["note"] = (string)c["note"]! + (i == claims.Count - 1 ? also : ""),
                    ["evidence"] = new JsonArray([.. c["evidence"]!.AsArray().Select(e => (JsonNode)(string)e!["at"]!)]),
                    ["runs"] = new JsonArray(), [BySentence] = true, ["line"] = line.Id,
                });
        }
        return findings;
    }

    internal const string BySentence = "bySentence";

    /// <summary>D803: the document's lines for the page about each, by their section's permanent id.</summary>
    /// <param name="Line">The line, with what it stands under and why it isn't asked.</param>
    /// <param name="Check">Its recorded answer, with <c>codeChanged</c>: whether a file it cites changed since it was read (null when git can't tell);
    /// null when it was never checked alone.</param>
    public sealed record PageLine(FsdLine Line, JsonObject? Check);

    /// <inheritdoc cref="PageLine"/>
    public static ILookup<string, PageLine> ForPage(string root, string doc)
    {
        var recorded = Recorded(root, doc);
        string? against = null;
        try { against = ProdCode.Against(StangentRepo.Discover(root)); }   // D813: changed on prod, not on this branch
        catch (StangentException) { }
        var code = new TruthMap.CodeCheck(root, "", against);
        JsonObject? Check(FsdLine line)
        {
            if (recorded.GetValueOrDefault(line.Id) is not { } item) return null;
            var check = new JsonObject([.. new[] { "answer", "why", "claims", "elsewhere", "at" }.Select(k => KeyValuePair.Create(k, item[k]?.DeepClone()))]);
            var cited = item["claims"]!.AsArray().SelectMany(c => c!["evidence"]!.AsArray()).Select(e => (string)e!["at"]!);
            check["codeChanged"] = code.Since((string?)item["commit"], cited, new TruthLink("file", "", "", "")) switch { "changed" => true, "same" => false, _ => null };
            return check;
        }
        return Lines(FsdOutline.Load(root, doc)).ToLookup(l => l.SectionId, l => new PageLine(l, Check(l)), StringComparer.Ordinal);
    }

    /// <summary>The fingerprint of <c>sentences.json</c>, or null when there is none.</summary>
    internal static string? FileHash(string root, string doc) => File.Exists(FileOf(root, doc)) ? CanonicalJson.Hash(File.ReadAllText(FileOf(root, doc))) : null;
}
