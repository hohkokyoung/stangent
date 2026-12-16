using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Stangent.Spec.Tests;

/// <summary>
/// D754, D755, D757: which FSD section each behaviour belongs to. <b>Linked</b>: a sentence of the section links to it. Else a
/// <b>suggestion</b> by code, with its reason, or none: a suggestion is never a link and counts as nothing until the PM writes
/// the sentence. A section's rank covers the behaviours its sentences link to.
/// </summary>
public static partial class TestPages
{
    /// <summary>One FSD section of a truth map. <paramref name="HasText"/> false: a chapter heading whose sentences all sit in the
    /// sections under it, so nothing is suggested there.</summary>
    public sealed record SectionRow(string Doc, string Id, string Number, string Title, string? Chapter, bool HasText)
    {
        public string Key => SectionKey(Doc, Id);
        public string Label => $"{Number} {Title}".Trim();
    }

    /// <summary>D755: the sections a behaviour with no sentence looks like it belongs to, and why, in the PM's words.</summary>
    public sealed record Fit(IReadOnlyList<SectionRow> Sections, string Why);

    /// <summary>How <c>answers.yaml</c> names a section (D757): its document, then its permanent id.</summary>
    public static string SectionKey(string doc, string id) => $"{doc} {id}";

    /// <summary>A behaviour that could be one of this many sections' is suggested to none: the PM is better off picking.</summary>
    const int MaxFits = 3;

    public const string NotAMatch = "not-a-match";

    /// <summary>D754: the sections whose own sentences link to this behaviour. A link the PM said doesn't match is none.</summary>
    public static IEnumerable<SpecLink> Linked(FlowRow f) => f.Spec.Where(l => l.Quote && l.Section is not null && l.Ruling != NotAMatch);

    /// <summary>What the truth maps say about sections, read once.</summary>
    sealed class SectionFacts
    {
        public readonly List<SectionRow> Sections = [];
        /// <summary>Each code folder a section's findings cite, or a behaviour it links to starts in, with those sections.</summary>
        public readonly Dictionary<string, SortedSet<string>> Folders = new(O);
        /// <summary>Each page a section's findings link to as a whole, with those sections.</summary>
        public readonly Dictionary<string, SortedSet<string>> Pages = new(O);

        public static void Add(Dictionary<string, SortedSet<string>> to, string key, string section) =>
            (to.TryGetValue(key, out var set) ? set : to[key] = new SortedSet<string>(O)).Add(section);
    }

    static SectionFacts ReadSections(string root)
    {
        var facts = new SectionFacts();
        var fsd = Path.Combine(root, "specs", "fsd");
        if (!Directory.Exists(fsd)) return facts;
        foreach (var dir in Directory.GetDirectories(fsd).Order(O))
        {
            var path = Path.Combine(dir, "truth-map.json");
            if (!File.Exists(path)) continue;
            var map = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            var doc = (string?)map["doc"] ?? Path.GetFileName(dir);
            var above = new Stack<(int Level, string Title)>();
            foreach (var s in (map["sections"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if ((string?)s["sectionId"] is not { } id) continue;
                var level = (int?)s["level"] ?? 1;
                var title = (string?)s["title"] ?? "";
                while (above.Count > 0 && above.Peek().Level >= level) above.Pop();
                var row = new SectionRow(doc, id, (string?)s["section"] ?? "", title, above.Count > 0 ? above.Peek().Title : null, !string.IsNullOrWhiteSpace((string?)s["text"]));
                above.Push((level, title));
                facts.Sections.Add(row);
                foreach (var e in (s["entries"] as JsonArray ?? []).OfType<JsonObject>())
                {
                    if ((string?)e["ruling"] == NotAMatch || (bool?)e["writtenFrom"]?["removed"] == true) continue;
                    foreach (var at in e["evidence"] as JsonArray ?? [])
                        if (FolderOf((string?)at) is { } folder) SectionFacts.Add(facts.Folders, folder, row.Key);
                    if ((string?)e["link"]?["kind"] == "screen" && (string?)e["link"]?["id"] is { } page) SectionFacts.Add(facts.Pages, page, row.Key);
                }
            }
        }
        return facts;
    }

    /// <summary>The folder of <c>path:line</c>, or null for a file at the repo's top.</summary>
    static string? FolderOf(string? at)
    {
        if (string.IsNullOrEmpty(at)) return null;
        var colon = at.LastIndexOf(':');
        var path = (colon > 0 ? at[..colon] : at).Replace('\\', '/');
        return path.LastIndexOf('/') is var cut and > 0 ? path[..cut] : null;
    }

    /// <summary>
    /// D755 (1): each behaviour no sentence links to, with the sections it looks like it belongs to. In order, the first that
    /// answers: the review of the FSD placed it; its screen's code folder is one that only this section's findings cite; it opens
    /// the one page only this section is about; its screen, then its part of the app, has the section's name; most of its part
    /// belongs to one section. A behaviour with none of these fits no section, by code.
    /// </summary>
    public static IReadOnlyDictionary<string, Fit> Fits(TestMap map)
    {
        var fits = new Dictionary<string, Fit>(O);
        if (map.Sections.Count == 0) return fits;
        var byKey = map.Sections.ToDictionary(s => s.Key, O);
        var folders = map.SectionFolders.ToDictionary(kv => kv.Key, kv => new SortedSet<string>(kv.Value, O), O);
        var starts = map.Areas.SelectMany(a => a.Flows.Where(f => !f.IsShared).Select(f => (Area: a, Flow: f))).ToList();
        foreach (var (_, f) in starts)
            if (f.FlowKind == "click" && f.Home is { Length: > 0 } home)
                foreach (var l in Linked(f)) SectionFacts.Add(folders, home.Replace('\\', '/'), SectionKey(l.Doc, l.Section!));

        var names = new Dictionary<string, List<SectionRow>>(O);
        foreach (var s in map.Sections.Where(s => s.HasText))
            foreach (var name in new[] { NameWords(s.Title), s.Chapter is { } c ? NameWords(c + " " + s.Title) : "" }.Where(n => n.Length > 0).Distinct(O))
                (names.TryGetValue(name, out var list) ? list : names[name] = []).Add(s);

        Fit? Of(IEnumerable<string> keys, string why)
        {
            var rows = keys.Where(byKey.ContainsKey).Select(k => byKey[k]).ToList();
            return rows.Count is > 0 and <= MaxFits ? new Fit(rows, why) : null;
        }
        Fit? Named(string name, string why) => NameWords(name) is { Length: > 0 } n && names.TryGetValue(n, out var rows) && rows.Count <= MaxFits ? new Fit(rows, why) : null;

        foreach (var (a, f) in starts)
        {
            if (Linked(f).Any()) continue;
            var fit = Of(f.Spec.Where(l => !l.Quote && l.Section is not null).Select(l => SectionKey(l.Doc, l.Section!)).Distinct(O), "The review of the FSD found it under this section.");
            if (f.FlowKind == "click" && f.Home is { Length: > 0 } home)
            {
                home = home.Replace('\\', '/');
                // A folder two sections cite says which two, not which one: still worth offering, both named.
                fit ??= folders.TryGetValue(home, out var owners) ? Of(owners, "Its screen is one this section is about.") : null;
                fit ??= Named(Screen(f), "Its screen has this section's name.");
            }
            if (f.FlowKind == "screen-opens" && f.Point is { } page && map.SectionPages.TryGetValue(page, out var about) && about.Count == 1)
                fit ??= Of(about, "It opens the page this section is about.");
            fit ??= Named(a.Name, "Its part of the app has this section's name.");
            if (fit is not null) fits[f.Id] = fit;
        }

        // The rest of a part whose behaviours mostly go to one section, and to no other.
        foreach (var a in map.Areas)
        {
            var own = a.Flows.Where(f => !f.IsShared).ToList();
            var placed = own.Select(f => Linked(f).Select(l => SectionKey(l.Doc, l.Section!)).Distinct(O).ToList() is { Count: > 0 } l ? l
                : fits.TryGetValue(f.Id, out var fit) ? [.. fit.Sections.Select(s => s.Key)] : []).Where(k => k.Count > 0).ToList();
            if (placed.Count * 2 <= own.Count || placed.SelectMany(k => k).Distinct(O).ToList() is not [var only]) continue;
            foreach (var f in own.Where(f => !fits.ContainsKey(f.Id) && !Linked(f).Any()))
                if (Of([only], "Most of its part of the app belongs to this section.") is { } fit) fits[f.Id] = fit;
        }
        return fits;
    }

    /// <summary>A name as two are compared: its words, small, one form for singular and plural, without the words that only say
    /// "a page about it" ("Series details" and "series-detail" are both <c>series</c>).</summary>
    static string NameWords(string name) =>
        string.Join(' ', WordCutRx().Split(CamelRx().Replace(name, " ").ToLowerInvariant()).Where(w => w.Length > 0).Select(Singular).Where(w => w is not ("detail" or "page" or "screen")));

    static string Singular(string w) =>
        w is "series" or "news" or "status" || w.EndsWith("ss", StringComparison.Ordinal) || !w.EndsWith('s') || w.Length < 4 ? w
        : w.EndsWith("ies", StringComparison.Ordinal) ? w[..^3] + "y" : w[..^1];

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+")]
    private static partial Regex WordCutRx();
}
