using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Tickets.Fix;

namespace Stangent.Tickets.Design;

/// <summary>
/// D429 (3): every colour and length the app's style files write as a literal, with counts and <c>file:line</c>;
/// near-identical colours grouped (OKLab distance), the most-used proposed as the group's token, the rest legacy. Code
/// only: a developer keeps, picks another or splits a group (D424 (3)'s walk) by editing <c>DESIGN.md</c>.
/// </summary>
public static partial class DesignScan
{
    public static readonly string[] StyleExtensions = [".css", ".scss", ".sass", ".less"];

    /// <summary>Colours closer than this in OKLab are one group: about the step the eye stops telling apart on a page.</summary>
    public const double NearColour = 0.02;

    public sealed record Use(string File, int Line);

    public sealed record Value(string Text, string Kind, List<Use> Uses)
    {
        public int Count => Uses.Count;
    }

    /// <summary>A group: the proposed token value (its most-used member), every member, the token already holding it.</summary>
    public sealed record Group(string Kind, Value Head, List<Value> Members, string? Token)
    {
        public int Count => Members.Sum(m => m.Count);
        public IEnumerable<Value> Rest => Members.Where(m => m != Head);
    }

    public sealed record Result(List<Group> Groups, List<string> Files, List<string> TokenFiles);

    /// <summary>The style files git tracks under <paramref name="root"/>, the tokens files left out (they define, not use).</summary>
    public static List<string> StyleFiles(string root, IEnumerable<string> tokenFiles)
    {
        var skip = tokenFiles.ToHashSet(StringComparer.Ordinal);
        var r = Git.Run(root, "ls-files", "-z");
        var files = r.Ok ? r.Out.Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList() : [];
        return [.. files.Where(f => StyleExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()) && !skip.Contains(f)
            && !Vendored(f) && File.Exists(Path.Combine(root, f)))
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>Third-party or built CSS: not the app's own design, so it never proposes tokens or legacy values.</summary>
    public static bool Vendored(string file)
    {
        var parts = file.Split('/');
        return parts.Any(p => p is "node_modules" or "dist" or "vendor" or "vendors" or "_output" or "third_party" or "bower_components" or "build")
            || file.Contains("wwwroot/lib/", StringComparison.Ordinal) || file.EndsWith(".min.css", StringComparison.OrdinalIgnoreCase);
    }

    public static Result Run(string root, IReadOnlyList<string> tokenFiles, DesignTokens.Parsed tokens)
    {
        var files = StyleFiles(root, tokenFiles);
        var values = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var lines = Strip(File.ReadAllText(Path.Combine(root, file))).Split('\n');
            for (var i = 0; i < lines.Length; i++)
                foreach (var (text, kind) in Literals(lines[i]))
                {
                    var key = kind + "\u0001" + DesignDoc.Normal(text);
                    if (!values.TryGetValue(key, out var v)) values[key] = v = new(DesignDoc.Normal(text), kind, []);
                    v.Uses.Add(new(file, i + 1));
                }
        }
        var groups = new List<Group>();
        foreach (var kind in new[] { "colour", "length" })
        {
            var ordered = values.Values.Where(v => v.Kind == kind).OrderByDescending(v => v.Count).ThenBy(v => v.Text, StringComparer.Ordinal).ToList();
            var open = new List<(Value Head, List<Value> Members, CssColor? Colour)>();
            foreach (var v in ordered)
            {
                CssColor? c = kind == "colour" && CssColor.TryParse(v.Text, out var parsed) ? parsed : null;
                var home = kind == "colour" && c is { } cc
                    ? open.FirstOrDefault(g => g.Colour is { } gc && CssColor.Distance(gc, cc) < NearColour)
                    : open.FirstOrDefault(g => SameLength(g.Head.Text, v.Text));
                if (home.Head is not null) home.Members.Add(v);
                else open.Add((v, [v], c));
            }
            foreach (var (head, members, colour) in open)
                groups.Add(new(kind, head, members, TokenFor(tokens, kind, head.Text, colour)));
        }
        return new([.. groups.OrderBy(g => g.Kind, StringComparer.Ordinal).ThenByDescending(g => g.Count)], files, [.. tokenFiles]);
    }

    static string? TokenFor(DesignTokens.Parsed tokens, string kind, string text, CssColor? colour)
    {
        foreach (var t in tokens.Tokens.Where(t => t.Mode == DesignTokens.Light))
        {
            if (kind == "colour" && colour is { } c && t.Color is { } tc && CssColor.Distance(c, tc) < 0.005) return t.Name;
            if (kind == "length" && SameLength(DesignDoc.Normal(t.Resolved), text)) return t.Name;
        }
        return null;
    }

    static bool SameLength(string a, string b) => a == b || (IsZero(a) && IsZero(b));

    static bool IsZero(string s) => ZeroLength().IsMatch(s);

    /// <summary>The colour and length literals in one line of CSS, outside custom-property definitions' names.</summary>
    public static IEnumerable<(string Text, string Kind)> Literals(string line)
    {
        var colon = line.IndexOf(':');
        if (colon < 0 || line.TrimStart().StartsWith('@')) yield break;
        var value = line[(colon + 1)..];
        foreach (var (text, _) in CssColor.Literals(value)) yield return (text, "colour");
        foreach (Match m in LengthLiteral().Matches(CssColor.Literals(value).Aggregate(value, (s, l) => s.Replace(l.Text, " "))))
            if (!IsZero(m.Value)) yield return (m.Value, "length");
    }

    static string Strip(string text) =>
        Comments().Replace(text.Replace("\r\n", "\n"), m => new string('\n', m.Value.Count(c => c == '\n')));

    /// <summary>The scan as JSON (saved beside the page, never committed) and as Markdown for the developer.</summary>
    public static JsonObject Json(Result r) => new()
    {
        ["files"] = r.Files.Count,
        ["tokenFiles"] = new JsonArray([.. r.TokenFiles.Select(f => (JsonNode)f)]),
        ["groups"] = new JsonArray([.. r.Groups.Select(g => (JsonNode)new JsonObject
        {
            ["kind"] = g.Kind, ["proposed"] = g.Head.Text, ["uses"] = g.Count, ["token"] = g.Token,
            ["members"] = new JsonArray([.. g.Members.Select(m => (JsonNode)new JsonObject
            {
                ["value"] = m.Text, ["uses"] = m.Count,
                ["at"] = new JsonArray([.. m.Uses.Take(5).Select(u => (JsonNode)$"{u.File}:{u.Line}")]),
            })]),
        })]),
    };

    public static string Markdown(Result r, int top = 40)
    {
        var sb = new StringBuilder();
        foreach (var kind in new[] { "colour", "length" })
        {
            var list = r.Groups.Where(g => g.Kind == kind).ToList();
            sb.Append($"### Hard-coded {kind}s: {list.Count} group(s), {list.Sum(g => g.Count)} use(s)\n\n");
            if (list.Count == 0) { sb.Append("None.\n\n"); continue; }
            sb.Append("| proposed | uses | a token with this value | near-identical, would be legacy | e.g. |\n|---|---|---|---|---|\n");
            foreach (var g in list.Take(top))
                sb.Append($"| `{g.Head.Text}` | {g.Count} | {(g.Token is { } t ? $"`{t}`" : "no")} | {string.Join(", ", g.Rest.Select(m => $"`{m.Text}` ×{m.Count}"))} | {g.Head.Uses[0].File}:{g.Head.Uses[0].Line} |\n");
            if (list.Count > top) sb.Append($"\n…and {list.Count - top} more in `.stangent/design/scan.json`.\n");
            sb.Append('\n');
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"(?<![-\w.#])-?\d*\.?\d+(px|rem|em)\b")]
    private static partial Regex LengthLiteral();

    [GeneratedRegex(@"^-?0*\.?0+(px|rem|em)?$")]
    private static partial Regex ZeroLength();
}
