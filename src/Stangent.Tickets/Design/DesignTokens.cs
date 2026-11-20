using System.Text.RegularExpressions;

namespace Stangent.Tickets.Design;

/// <summary>
/// D429 (4): the tokens, read from the app's own central files, never a second copy. CSS custom properties (in
/// <c>:root</c> for the light mode; a selector or media query naming dark for the dark one), SCSS variables, and the
/// number or string members of a TS/JS object (<c>export default { headerHeight: 56 }</c>). References
/// (<c>var(--x)</c>, <c>$x</c>) are resolved within the files, the same mode first.
/// </summary>
public static partial class DesignTokens
{
    public const string Light = "light";
    public const string Dark = "dark";

    /// <summary>A token: its name as the code writes it, its raw and resolved value, the mode it is set in, where.</summary>
    public sealed record Token(string Name, string Value, string Resolved, string Mode, string Kind, string File, int Line)
    {
        public CssColor? Color => CssColor.TryParse(Resolved, out var c) ? c : null;
    }

    public sealed record Parsed(List<Token> Tokens, List<string> Problems, string? DarkSelector);

    public static Parsed Read(string root, IEnumerable<string> files)
    {
        var tokens = new List<Token>();
        var problems = new List<string>();
        string? darkSelector = null;
        foreach (var file in files)
        {
            var path = Path.Combine(root, file);
            if (!File.Exists(path)) { problems.Add($"`{file}` is named as a tokens file but doesn't exist"); continue; }
            var text = File.ReadAllText(path).Replace("\r\n", "\n");
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is ".css" or ".scss" or ".less") ReadCss(file, text, tokens, ref darkSelector);
            else if (ext is ".ts" or ".js" or ".mjs" or ".cjs") ReadScript(file, text, tokens);
            else problems.Add($"`{file}`: stangent reads tokens from .css, .scss, .less, .ts and .js files");
        }
        return new(Resolve(tokens), problems, darkSelector);
    }

    static void ReadCss(string file, string text, List<Token> tokens, ref string? darkSelector)
    {
        var clean = Comments().Replace(text, m => new string('\n', m.Value.Count(c => c == '\n')));
        // The selector or at-rule each `{` opens, as a stack, so a declaration knows its mode.
        var stack = new List<string>();
        var start = 0;
        string? dark = darkSelector;
        void Decl(int end)
        {
            var decl = clean[start..end];
            var line = clean[..(start + decl.Length - decl.TrimStart().Length)].Count(c => c == '\n') + 1;
            var m = Declaration().Match(decl.Trim());
            if (!m.Success) return;
            var name = m.Groups[1].Value;
            if (!name.StartsWith("--", StringComparison.Ordinal) && !name.StartsWith('$') && !name.StartsWith('@')) return;
            if (name.StartsWith('@') && (name is "@import" or "@use" or "@forward" or "@include" or "@custom-media" or "@media")) return;
            var context = string.Join(" ", stack);
            var mode = IsDark(context) ? Dark : Light;
            if (mode == Dark && dark is null) dark = Applicable(context);
            tokens.Add(new(name, m.Groups[2].Value.Trim().Replace("!default", "").Trim(), "", mode, "", file, line));
        }
        var depth = 0;
        char quote = '\0';
        for (var i = 0; i < clean.Length; i++)
        {
            var ch = clean[i];
            // A `{`, `}` or `;` inside a string or url(...) isn't structure.
            if (quote != '\0') { if (ch == '\\') i++; else if (ch == quote) quote = '\0'; continue; }
            if (ch is '"' or '\'') { quote = ch; continue; }
            if (ch == '(') { depth++; continue; }
            if (ch == ')') { if (depth > 0) depth--; continue; }
            if (depth > 0) continue;
            if (ch == '{')
            {
                stack.Add(clean[start..i].Trim());
                start = i + 1;
            }
            else if (ch == '}')
            {
                Decl(i);   // a last declaration with no `;`
                if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                start = i + 1;
            }
            else if (ch == ';')
            {
                Decl(i);
                start = i + 1;
            }
        }
        darkSelector = dark;
    }

    /// <summary>
    /// A dark-mode context: <c>prefers-color-scheme: dark</c>, or an attribute or class whose value is dark
    /// (<c>[data-theme=dark]</c>, <c>.dark</c>, <c>.theme-dark</c>, <c>.dark-mode</c>), never inside <c>:not(…)</c>.
    /// A <c>.btn-dark</c> is a component, not a mode.
    /// </summary>
    static bool IsDark(string context) => DarkContext().IsMatch(NotPart().Replace(context, ""));

    /// <summary>The part of a dark context the screenshot script can set on <c>&lt;html&gt;</c>: <c>[attr=dark]</c> or
    /// <c>.dark</c>, or the media query when it's only that (the browser's colour scheme does it).</summary>
    static string Applicable(string context)
    {
        var c = NotPart().Replace(context, "");
        var a = DarkAttribute().Match(c);
        if (a.Success) return $"[{a.Groups[1].Value}={a.Groups[2].Value}]";
        var k = DarkClass().Match(c);
        return k.Success ? $".{k.Groups[1].Value}" : "@media (prefers-color-scheme: dark)";
    }

    static void ReadScript(string file, string text, List<Token> tokens)
    {
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var m = ScriptMember().Match(lines[i]);
            if (m.Success) tokens.Add(new(m.Groups[1].Value, m.Groups[2].Value.Trim('\'', '"'), "", Light, "", file, i + 1));
        }
    }

    static List<Token> Resolve(List<Token> tokens)
    {
        Token? Find(string name, string mode) =>
            tokens.LastOrDefault(t => t.Name == name && t.Mode == mode) ?? tokens.LastOrDefault(t => t.Name == name && t.Mode == Light);
        string Value(Token t, int depth)
        {
            if (depth > 10) return t.Value;
            var v = VarRef().Replace(t.Value, m => Find(m.Groups[1].Value, t.Mode) is { } r && r != t ? Value(r, depth + 1) : m.Value);
            v = ScssRef().Replace(v, m => Find(m.Value, t.Mode) is { } r && r != t ? Value(r, depth + 1) : m.Value);
            return v;
        }
        var all = tokens.Select(t =>
        {
            var resolved = Value(t, 0);
            return t with { Resolved = resolved, Kind = KindOf(t.Name, resolved) };
        }).ToList();
        // A token set once (`--pageBackground: var(--paper)`) follows what it points at into dark mode.
        foreach (var t in tokens.Where(t => t.Mode == Light && (t.Value.Contains("var(", StringComparison.Ordinal) || t.Value.Contains('$'))))
        {
            if (tokens.Any(d => d.Name == t.Name && d.Mode == Dark)) continue;
            var dark = Value(t with { Mode = Dark }, 0);
            if (dark != all.First(a => a.Name == t.Name && a.Mode == Light && a.Line == t.Line && a.File == t.File).Resolved)
                all.Add(t with { Mode = Dark, Resolved = dark, Kind = KindOf(t.Name, dark) });
        }
        return all;
    }

    /// <summary>colour, font-size, font, spacing, radius, shadow, breakpoint, size or other, by value first and name second.</summary>
    public static string KindOf(string name, string value)
    {
        var n = name.ToLowerInvariant();
        if (CssColor.TryParse(value, out _)) return "colour";
        if (n.Contains("radius")) return "radius";
        if (n.Contains("shadow")) return "shadow";
        if (n.Contains("fontfamily") || n.Contains("font-family") || (n.Contains("font") && value.Contains(','))) return "font";
        if (n.Contains("fontsize") || n.Contains("font-size") || (n.Contains("font") && Length().IsMatch(value))) return "font-size";
        if (n.Contains("breakpoint")) return "breakpoint";
        if ((n.Contains("padding") || n.Contains("margin") || n.Contains("spac") || n.Contains("gap") || n.Contains("gutter")) && Length().IsMatch(value)) return "spacing";
        if (Length().IsMatch(value) || double.TryParse(value, out _)) return "size";
        return "other";
    }

    [GeneratedRegex(@"/\*.*?\*/|(?<![:'""])//[^\n]*", RegexOptions.Singleline)]
    private static partial Regex Comments();

    [GeneratedRegex(@"^([-$@]?[-\w]+)\s*:\s*(.+)$", RegexOptions.Singleline)]
    private static partial Regex Declaration();

    [GeneratedRegex(@"prefers-color-scheme\s*:\s*dark|\[[\w-]+\s*=\s*[""']?dark[""']?\s*\]|\.(?:theme-)?dark(?:-mode|-theme)?(?![\w-])", RegexOptions.IgnoreCase)]
    private static partial Regex DarkContext();

    [GeneratedRegex(@":not\([^)]*\)")]
    private static partial Regex NotPart();

    [GeneratedRegex(@"\[([\w-]+)\s*=\s*[""']?(dark)[""']?\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex DarkAttribute();

    [GeneratedRegex(@"\.((?:theme-)?dark(?:-mode|-theme)?)(?![\w-])", RegexOptions.IgnoreCase)]
    private static partial Regex DarkClass();

    [GeneratedRegex(@"^\s*([A-Za-z_]\w*)\s*:\s*(-?\d+(?:\.\d+)?|'[^']*'|""[^""]*"")\s*,?\s*(?://.*)?$")]
    private static partial Regex ScriptMember();

    [GeneratedRegex(@"var\(\s*(--[-\w]+)\s*(?:,[^)]*)?\)")]
    private static partial Regex VarRef();

    [GeneratedRegex(@"\$[-\w]+")]
    private static partial Regex ScssRef();

    [GeneratedRegex(@"^-?\d*\.?\d+(px|rem|em|%|vh|vw|pt)$")]
    private static partial Regex Length();
}
