using System.Text.Json;
using System.Text.RegularExpressions;

namespace Stangent.Flows;

/// <summary>
/// A click flow's name from its button's text key, through the app's English translation file (D176 item 2): every <c>en.json</c>,
/// <c>en-US.json</c> or <c>en_US.json</c> in the repo (outside build output and packages), flat or nested, read in path order;
/// the first file holding the key wins.
/// </summary>
public sealed partial class Translations
{
    static readonly HashSet<string> Names = new(["en.json", "en-us.json", "en_us.json"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Skip = new(["node_modules", ".git", "bin", "obj", "dist", ".stangent", "specs", "artifacts"], StringComparer.OrdinalIgnoreCase);
    readonly string root;
    readonly bool resources;
    List<Dictionary<string, string>>? files;

    /// <param name="resources">Also .NET-style XML resources, after the JSON files (D228, areas only): a neutral or English <c>.resx</c>, or an
    /// <c>.xml</c> file named for resources (nopCommerce's <c>defaultResources.nopres.xml</c>), each element with a name and a value child.</param>
    public Translations(string root, bool resources = false) => (this.root, this.resources) = (root, resources);

    static bool IsResource(string name)
    {
        var lower = name.ToLowerInvariant();
        if (lower.EndsWith(".resx", StringComparison.Ordinal))
        {
            var parts = lower[..^5].Split('.');
            return parts.Length == 1 || parts[^1] is "en" or "en-us" or "en_us";
        }
        return lower.EndsWith(".xml", StringComparison.Ordinal) && lower.Contains("resource", StringComparison.Ordinal);
    }

    /// <summary>
    /// The words for the first of these <c>|</c>-separated keys any file holds; null when none does. D731: words that hold
    /// <c>{{…}}</c> are said as a user reads them: another key's words put in its place (transloco's
    /// <c>"{{settings.scrobbling}}: {{value}}"</c> → <c>Scrobbling: [value]</c>), and a value the app fills in as it runs named
    /// in plain words in square brackets (<c>{{seriesName}} Details</c> → <c>[series name] Details</c>). A value that is only a
    /// reference stays as written: <see cref="Labels.Text"/> follows it, and one to a key no file holds is no words (D333).
    /// </summary>
    public string? Text(string keys)
    {
        var text = Raw(keys);
        return text is null || WholeReference().IsMatch(text.Trim()) ? text : Expand(text, 0);
    }

    string? Raw(string keys)
    {
        if (keys == "") return null;
        files ??= Load();
        foreach (var key in keys.Split('|'))
            foreach (var f in files)
                if (f.TryGetValue(key, out var text)) return text;
        return null;
    }

    /// <summary>D731: words already looked up, as stored before D731 (a review's notes), said as <see cref="Text"/> says them now.
    /// Words that hold no <c>{{…}}</c> come back unchanged, and no translation file is read for them.</summary>
    public string Words(string text) => !text.Contains("{{", StringComparison.Ordinal) || WholeReference().IsMatch(text.Trim()) ? text : Expand(text, 0);

    /// <summary>Each <c>{{key}}</c> in words: that key's words (three hops at most), else what it stands for in brackets.</summary>
    string Expand(string text, int depth) => Reference().Replace(text, m =>
        depth < 3 && Raw(m.Groups[1].Value) is { } inner ? Expand(inner, depth + 1) : $"[{Spoken(m.Groups[1].Value)}]");

    /// <summary>A value's name as words: <c>seriesName</c>, <c>series_name</c> and <c>series.name</c> are "series name".</summary>
    static string Spoken(string name) =>
        string.Join(' ', Humps().Replace(name, "$1 $2").Split(['.', '_', '-', ' '], StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    [GeneratedRegex(@"\{\{\s*([A-Za-z0-9_.-]+)\s*\}\}")]
    private static partial Regex Reference();

    [GeneratedRegex(@"^\{\{\s*([A-Za-z0-9_.-]+)\s*\}\}$")]
    private static partial Regex WholeReference();

    [GeneratedRegex(@"([a-z0-9])([A-Z])")]
    private static partial Regex Humps();

    List<Dictionary<string, string>> Load()
    {
        var found = new List<string>();
        void Walk(string dir)
        {
            IEnumerable<string> entries;
            try { entries = Directory.EnumerateFileSystemEntries(dir).Order(StringComparer.Ordinal).ToList(); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            foreach (var e in entries)
            {
                var name = Path.GetFileName(e);
                if (Directory.Exists(e)) { if (!Skip.Contains(name)) Walk(e); }
                else if (Names.Contains(name) || resources && IsResource(name)) found.Add(e);
            }
        }
        Walk(root);
        var result = new List<Dictionary<string, string>>();
        foreach (var path in found.OrderBy(p => p.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(p => Path.GetRelativePath(root, p).Replace('\\', '/'), StringComparer.Ordinal))
        {
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                var xml = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // resource keys are looked up ignoring case (nopCommerce lowers them)
                try
                {
                    foreach (var el in System.Xml.Linq.XDocument.Load(path).Descendants())
                    {
                        var key = el.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals("name", StringComparison.OrdinalIgnoreCase))?.Value;
                        var value = el.Elements().FirstOrDefault(c => c.Name.LocalName.Equals("value", StringComparison.OrdinalIgnoreCase))?.Value;
                        if (key is not null && value is not null) xml.TryAdd(key, value.Trim());
                    }
                }
                catch (System.Xml.XmlException) { continue; }
                result.Add(xml);
                continue;
            }
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                Flatten(doc.RootElement, "", map);
            }
            catch (JsonException) { continue; }
            result.Add(map);
        }
        return result;
    }

    static void Flatten(JsonElement e, string prefix, Dictionary<string, string> map)
    {
        if (e.ValueKind == JsonValueKind.Object)
            foreach (var p in e.EnumerateObject()) Flatten(p.Value, prefix == "" ? p.Name : $"{prefix}.{p.Name}", map);
        else if (e.ValueKind == JsonValueKind.String) map.TryAdd(prefix, e.GetString()!);
    }
}
