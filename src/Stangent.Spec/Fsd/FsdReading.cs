using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Stangent.Spec.Fsd;

/// <summary>
/// D706: a reading copy of the FSD as last committed: a title, a version line, a contents list, then each section, every
/// paragraph one sentence per line with its words unchanged. Drawn by the dashboard's FSD page (and printed to PDF there) and
/// written by <c>fsd export --read</c>. Generated, never read back; the chapters are the FSD.
/// </summary>
public static partial class FsdReading
{
    [GeneratedRegex(@"^(#{1,6})\s+(.*)$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^\s*([-*+]|\d+[.)])\s+(.*)$")]
    private static partial Regex ListItem();

    [GeneratedRegex(@"^\d+(\.\d+)*\.?$")]
    private static partial Regex Number();

    /// <summary>A sentence ends at <c>.</c>, <c>!</c> or <c>?</c> (a closing quote or bracket may follow) before a space and a
    /// capital, a digit or an opening quote; and at a full-width <c>。！？</c>, which no space follows (D807).</summary>
    [GeneratedRegex(@"(?<=[.!?][”""’')\]]?)\s+(?=[“""‘'(\[]?[\p{Lu}\d])|(?<=[。！？][」』”’）]?)(?![」』”’）。！？])\s*(?=\S)")]
    private static partial Regex SentenceBreak();

    /// <summary>Words after which a full stop doesn't end a sentence.</summary>
    static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "e.g.", "i.e.", "etc.", "vs.", "cf.", "approx.", "no.", "nos.", "fig.", "figs.", "mr.", "mrs.", "ms.", "dr.", "st.", "p.", "pp.",
        "vol.", "ch.", "sec.", "incl.", "excl.", "min.", "max.", "dept.", "jan.", "feb.", "mar.", "apr.", "jun.", "jul.", "aug.", "sep.",
        "sept.", "oct.", "nov.", "dec.", "inc.", "ltd.", "co.", "corp.", "a.m.", "p.m.",
    };

    /// <summary>A paragraph's sentences. Joined with one space they give the paragraph back, its spaces aside: only line breaks are chosen.</summary>
    public static List<string> Sentences(string paragraph)
    {
        var text = Regex.Replace(paragraph.Trim(), @"\s+", " ");
        var result = new List<string>();
        var start = 0;
        foreach (Match m in SentenceBreak().Matches(text))
        {
            var before = text[start..m.Index];
            var last = before[(before.LastIndexOf(' ') + 1)..].TrimEnd('”', '"', '’', '\'', ')', ']');
            // "e.g." or an initial ("J. Smith"): the full stop belongs to the word, not the sentence.
            if (Abbreviations.Contains(last) || (last.Length == 2 && char.IsUpper(last[0]) && last[1] == '.')) continue;
            result.Add(before);
            start = m.Index + m.Length;
        }
        if (start < text.Length) result.Add(text[start..]);
        return result;
    }

    /// <summary>The reading copy of <paramref name="doc"/>: the committed chapters (D380), cut into sections and blocks.</summary>
    public static JsonObject Build(string root, string doc, DateOnly? today = null)
    {
        var outline = FsdOutline.Load(root, doc);
        var markdown = FsdDocument.Markdown(root, doc);
        // The last commit that changed the chapters: the one whose author approved the words shown (D380).
        var log = Stangent.Graph.Git.Run(root, $"log -1 --format=%h%x09%cs%x09%an -- \"specs/fsd/{doc}/chapters\"")?.Trim().Split('\t');
        var front = new JsonArray();
        var sections = new JsonArray();
        var contents = new JsonArray();
        var n = 0;
        Cut(markdown.Split('\n'), front, h =>
        {
            var words = h.Groups[2].Value.Trim();
            var first = words.Split(' ', 2);
            var (number, name) = first.Length == 2 && Number().IsMatch(first[0]) ? (first[0].TrimEnd('.'), first[1]) : ("", words);
            var id = $"s{++n}";
            var section = new JsonObject { ["id"] = id, ["level"] = h.Groups[1].Value.Length, ["number"] = number, ["title"] = name, ["blocks"] = new JsonArray() };
            sections.Add((JsonNode)section);
            contents.Add((JsonNode)new JsonObject { ["id"] = id, ["level"] = h.Groups[1].Value.Length, ["number"] = number, ["title"] = name });
            return section["blocks"]!.AsArray();
        });
        // The FSD's own first line is often its title, already the copy's heading: not said twice.
        var title = (string?)outline["title"] ?? doc;
        if (front.Count > 0 && front[0] is JsonObject { } lead && (string?)lead["kind"] == "sentences"
            && lead["sentences"]!.AsArray() is { Count: 1 } one && string.Equals(((string?)one[0])?.Trim(), title.Trim(), StringComparison.Ordinal))
            front.RemoveAt(0);

        return new JsonObject
        {
            ["doc"] = doc, ["title"] = title,
            ["commit"] = log is { Length: 3 } ? log[0] : null, ["date"] = log is { Length: 3 } ? log[1] : null, ["by"] = log is { Length: 3 } ? log[2] : null,
            ["made"] = (today ?? DateOnly.FromDateTime(DateTime.Now)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["contents"] = contents, ["front"] = front, ["sections"] = sections,
        };
    }

    /// <summary>
    /// The things a section's text says, one per line on the page, cut as the reading copy cuts them: a paragraph's sentences,
    /// each list item (cut into sentences too, when it has several), each table row with its cells joined by <c> | </c> as the
    /// review quotes a row (D99). Pictures aren't sentences. A heading inside the text is its own line, so nothing is lost.
    /// </summary>
    public static List<string> SectionSentences(string text)
    {
        var result = new List<string>();
        foreach (var b in SectionBlocks(text).OfType<JsonObject>())
        {
            switch ((string)b["kind"]!)
            {
                case "sentences": result.AddRange(b["sentences"]!.AsArray().Select(s => (string)s!)); break;
                case "list": result.AddRange(b["items"]!.AsArray().SelectMany(i => Sentences((string)i!))); break;
                case "table": result.AddRange(b["rows"]!.AsArray().Select(r => string.Join(" | ", r!.AsArray().Select(c => (string)c!).Where(c => c.Length > 0)))); break;
            }
        }
        return [.. result.Where(s => s.Length > 0)];
    }

    /// <summary>A sentence and a quote as they are compared on the page: quotes straightened, spaces collapsed.</summary>
    public static string Plain(string s) => Regex.Replace(s.Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"'), @"\s+", " ").Trim();

    /// <summary>D724: which of a section's sentences (<see cref="Plain"/>) a quote speaks of: the whole sentence it is (the usual
    /// case); else the sentences it spans, whole; else the one it is part of. A short sentence ("Yes.") never takes a longer
    /// quote that merely contains it.</summary>
    public static List<int> Quoting(IReadOnlyList<string> plain, string quote)
    {
        if (Plain(quote) is not { Length: > 0 } pq) return [];
        var whole = Enumerable.Range(0, plain.Count).Where(i => plain[i] == pq).Take(1).ToList();
        if (whole.Count > 0) return whole;
        var spans = Enumerable.Range(0, plain.Count).Where(i => plain[i].Length >= 12 && pq.Contains(plain[i], StringComparison.Ordinal)).ToList();
        if (spans.Count >= 2) return spans;
        return pq.Length >= 12 ? [.. Enumerable.Range(0, plain.Count).Where(i => plain[i].Contains(pq, StringComparison.Ordinal)).Take(1)] : [];
    }

    /// <summary>
    /// D733: a section's text as the reading copy lays it out (sentences, lists, tables, pictures), for the dashboard's "The
    /// text" tab, so a section reads there as it does on the FSD page. A heading inside the text is a line of its own.
    /// </summary>
    public static JsonArray SectionBlocks(string text)
    {
        var blocks = new JsonArray();
        if (string.IsNullOrWhiteSpace(text)) return blocks;
        Cut(text.Replace("\r\n", "\n").Split('\n'), blocks, h =>
        {
            blocks.Add((JsonNode)new JsonObject { ["kind"] = "sentences", ["sentences"] = new JsonArray((JsonNode)h.Groups[2].Value.Trim()) });
            return blocks;
        });
        return blocks;
    }

    /// <summary>
    /// FSD Markdown cut into blocks: paragraphs as sentences, lists, tables and pictures, added to <paramref name="blocks"/>. At a
    /// heading, <paramref name="heading"/> says where the blocks after it go. The one cut the reading copy and the dashboard share.
    /// </summary>
    static void Cut(IEnumerable<string> lines, JsonArray blocks, Func<Match, JsonArray> heading)
    {
        var paragraph = new List<string>();
        JsonObject? list = null;
        JsonObject? table = null;

        void EndParagraph()
        {
            if (paragraph.Count > 0)
                blocks.Add((JsonNode)new JsonObject { ["kind"] = "sentences", ["sentences"] = new JsonArray([.. Sentences(string.Join(' ', paragraph)).Select(s => (JsonNode)s)]) });
            paragraph.Clear();
        }
        void EndAll()
        {
            EndParagraph();
            list = null;
            table = null;
        }

        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.Trim().Length == 0) { EndAll(); continue; }
            if (line.StartsWith("<!--", StringComparison.Ordinal) && line.EndsWith("-->", StringComparison.Ordinal)) continue;
            if (Heading().Match(line) is { Success: true } h)
            {
                EndAll();
                blocks = heading(h);
                continue;
            }
            if (line.TrimStart().StartsWith('|'))
            {
                EndParagraph();
                list = null;
                var cells = line.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToList();
                if (cells.All(c => Regex.IsMatch(c, @"^:?-{3,}:?$"))) continue;   // the line under a table's header
                if (table is null) { table = new JsonObject { ["kind"] = "table", ["rows"] = new JsonArray() }; blocks.Add((JsonNode)table); }
                table["rows"]!.AsArray().Add((JsonNode)new JsonArray([.. cells.Select(c => (JsonNode)c)]));
                continue;
            }
            if (line.TrimStart().StartsWith("![", StringComparison.Ordinal))
            {
                EndAll();
                var caption = Regex.Match(line, @"!\[([^\]]*)\]").Groups[1].Value;
                blocks.Add((JsonNode)new JsonObject { ["kind"] = "picture", ["caption"] = caption.Length == 0 ? "A picture" : caption });
                continue;
            }
            if (ListItem().Match(line) is { Success: true } li)
            {
                EndParagraph();
                table = null;
                var ordered = char.IsDigit(li.Groups[1].Value[0]);
                if (list is null || (bool)list["ordered"]! != ordered)
                {
                    list = new JsonObject { ["kind"] = "list", ["ordered"] = ordered, ["items"] = new JsonArray() };
                    blocks.Add((JsonNode)list);
                }
                list["items"]!.AsArray().Add((JsonNode)li.Groups[2].Value.Trim());
                continue;
            }
            // A line under a list item, indented: it continues that item.
            if (list is not null && raw.StartsWith(' '))
            {
                var items = list["items"]!.AsArray();
                items[^1] = (string)items[^1]! + " " + line.Trim();
                continue;
            }
            list = null;
            table = null;
            paragraph.Add(line.Trim());
        }
        EndAll();
    }

    static string Day(string? iso) => DateOnly.TryParseExact(iso, "yyyy-MM-dd", out var d) ? d.ToString("d MMM yyyy", CultureInfo.InvariantCulture) : iso ?? "";

    /// <summary>The version line both copies print: "Last changed on 13 Dec 2026 by Pat (commit abc1234). Made on 13 Dec 2026."</summary>
    public static string VersionLine(JsonObject reading) =>
        ((string?)reading["commit"] is { } commit
            ? $"Last changed on {Day((string?)reading["date"])} by {(string?)reading["by"]} (commit {commit})."
            : "Not committed yet.")
        + $" Made on {Day((string?)reading["made"])}.";

    /// <summary>The reading copy as Markdown: the title as the one top heading, the version, contents, each section a level down,
    /// each sentence its own paragraph.</summary>
    public static string Markdown(JsonObject reading)
    {
        var sb = new StringBuilder();
        sb.Append("# ").Append((string?)reading["title"]).Append("\n\n");
        sb.Append(VersionLine(reading)).Append("\n\n");
        sb.Append("## Contents\n\n");
        foreach (var c in reading["contents"]!.AsArray().OfType<JsonObject>())
            sb.Append(new string(' ', 2 * ((int)c["level"]! - 1))).Append("- ").Append(Heading(c)).Append('\n');
        sb.Append('\n');
        Blocks(sb, reading["front"]!.AsArray(), asList: false);
        foreach (var s in reading["sections"]!.AsArray().OfType<JsonObject>())
        {
            sb.Append(new string('#', Math.Min(6, (int)s["level"]! + 1))).Append(' ').Append(Heading(s)).Append("\n\n");
            Blocks(sb, s["blocks"]!.AsArray(), asList: true);
        }
        return sb.ToString().TrimEnd('\n') + "\n";
    }

    static string Heading(JsonObject s) => (string?)s["number"] is { Length: > 0 } number ? $"{number} {(string?)s["title"]}" : (string?)s["title"] ?? "";

    /// <summary>A section's sentences are its requirements, one bullet each (owner: "if it's a list of requirement, we should
    /// show it that way"); the text before the first heading is an introduction, so stays paragraphs.</summary>
    static void Blocks(StringBuilder sb, JsonArray blocks, bool asList)
    {
        foreach (var b in blocks.OfType<JsonObject>())
        {
            switch ((string?)b["kind"])
            {
                case "sentences" when asList:
                    foreach (var s in b["sentences"]!.AsArray()) sb.Append("- ").Append((string?)s).Append('\n');
                    sb.Append('\n');
                    break;
                case "sentences":
                    foreach (var s in b["sentences"]!.AsArray()) sb.Append((string?)s).Append("\n\n");
                    break;
                case "list":
                    var ordered = (bool)b["ordered"]!;
                    var i = 0;
                    foreach (var item in b["items"]!.AsArray()) sb.Append(ordered ? $"{++i}. " : "- ").Append((string?)item).Append('\n');
                    sb.Append('\n');
                    break;
                case "table":
                    var rows = b["rows"]!.AsArray().OfType<JsonArray>().ToList();
                    for (var r = 0; r < rows.Count; r++)
                    {
                        sb.Append("| ").Append(string.Join(" | ", rows[r].Select(c => (string?)c))).Append(" |\n");
                        if (r == 0) sb.Append('|').Append(string.Concat(rows[0].Select(_ => " --- |"))).Append('\n');
                    }
                    sb.Append('\n');
                    break;
                case "picture":
                    sb.Append("*Picture: ").Append((string?)b["caption"]).Append("*\n\n");
                    break;
            }
        }
    }
}
