using System.Text;
using Stangent.Core;

namespace Stangent.Tickets.Design;

/// <summary>
/// D429 (1), (3), (4): the first <c>DESIGN.md</c>, drafted by code from the app's own CSS and left uncommitted for a
/// developer to read, edit and commit (the commit is the confirmation, D7). Never designed fresh, never written over an
/// existing one.
/// </summary>
public static class DesignInit
{
    /// <summary>
    /// The app's central variables or theme files: tracked style or script files whose path says tokens, variables or
    /// themes, or whose declarations are mostly custom properties or SCSS variables (at least 10).
    /// </summary>
    public static List<string> FindTokenFiles(string root)
    {
        var found = new List<string>();
        var r = Fix.Git.Run(root, "ls-files", "-z");
        if (!r.Ok) return found;
        foreach (var f in r.Out.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            if (DesignScan.Vendored(f) || f.Split('/').Any(p => p is "test" or "tests" or "e2e") || !File.Exists(Path.Combine(root, f))) continue;
            var ext = Path.GetExtension(f).ToLowerInvariant();
            var lower = f.ToLowerInvariant();
            var named = lower.Contains("variables") || lower.Contains("tokens") || lower.Contains("theme");
            if (DesignScan.StyleExtensions.Contains(ext))
            {
                var parsed = DesignTokens.Read(root, [f]);
                var decls = File.ReadAllLines(Path.Combine(root, f)).Count(l => l.Contains(':') && l.TrimEnd().EndsWith(';'));
                if (parsed.Tokens.Count >= 10 && (named || parsed.Tokens.Count * 10 >= decls * 7)) found.Add(f);
            }
            else if (ext is ".ts" or ".js" && named && lower.Contains("styles"))
                if (DesignTokens.Read(root, [f]).Tokens.Count >= 5) found.Add(f);
        }
        return found;
    }

    public static string Draft(string root, List<string> tokenFiles, DesignTokens.Parsed tokens, DesignScan.Result scan)
    {
        var legacy = scan.Groups.SelectMany(g => g.Rest).Where(v => v.Count > 0).Select(v => v.Text).Distinct().ToList();
        var sb = new StringBuilder("---\n");
        sb.Append("# Read by stangent (D429): the app's own token files, and values new code may not use.\n");
        sb.Append("tokens:\n");
        foreach (var f in tokenFiles) sb.Append($"  - {f}\n");
        if (tokenFiles.Count == 0) sb.Append("  []\n");
        sb.Append("legacy:\n");
        foreach (var v in legacy) sb.Append($"  - \"{v}\"\n");
        if (legacy.Count == 0) sb.Append("  []\n");
        sb.Append("---\n\n# Design system\n\n");
        sb.Append("Drafted by `stangent design init` from this app's own CSS (D429). **Nothing here is decided until a developer reads, edits\n");
        sb.Append("and commits it.** The tokens live in the files above; this page says when to use them and what not to copy.\n");
        sb.Append("`stangent design page` shows them (swatches, contrast, type, spacing, and each screen light and dark).\n\n");
        foreach (var kind in new[] { "colour", "font", "font-size", "spacing", "radius", "shadow", "breakpoint", "size", "other" })
        {
            var list = tokens.Tokens.Where(t => t.Kind == kind).GroupBy(t => t.Name).ToList();
            if (list.Count == 0) continue;
            sb.Append($"## {Title(kind)} ({list.Count})\n\n");
            sb.Append(kind == "colour" ? "| token | light | dark | when to use |\n|---|---|---|---|\n" : "| token | value | when to use |\n|---|---|---|\n");
            foreach (var g in list)
            {
                var light = g.FirstOrDefault(t => t.Mode == DesignTokens.Light);
                var dark = g.FirstOrDefault(t => t.Mode == DesignTokens.Dark);
                sb.Append(kind == "colour"
                    ? $"| `{g.Key}` | {Show(light)} | {Show(dark)} | _to write_ |\n"
                    : $"| `{g.Key}` | `{(light ?? dark)!.Resolved}` | _to write_ |\n");
            }
            sb.Append('\n');
        }
        sb.Append("## Hard-coded values in the CSS\n\n");
        sb.Append("Each group's most-used value is proposed as its token; the rest are listed as `legacy` above, so new code doesn't copy\n");
        sb.Append("them (stangent's style check fails new uses only, never old ones). Keep, pick another, or split a group by editing\n");
        sb.Append("the front matter.\n\n");
        sb.Append(DesignScan.Markdown(scan));
        sb.Append("## Components\n\n_To write: the app's buttons, forms, tables, modals: which to reuse, and what not to copy._\n");
        return sb.ToString();
    }

    static string Show(DesignTokens.Token? t) => t is null ? "" : t.Color is { } c ? $"`{t.Resolved}` ({c.Hex})" : $"`{t.Resolved}`";

    static string Title(string kind) => kind switch
    {
        "colour" => "Colours", "font" => "Fonts", "font-size" => "Type sizes", "spacing" => "Spacing", "radius" => "Radii",
        "shadow" => "Shadows", "breakpoint" => "Breakpoints", "size" => "Sizes", _ => "Other tokens",
    };

    /// <summary>Writes the draft, or refuses: an existing DESIGN.md is the developers' and is never overwritten.</summary>
    public static string Write(string root, string draft)
    {
        var path = Path.Combine(root, DesignDoc.FileName);
        if (File.Exists(path))
            throw new StangentException("design_exists", $"{DesignDoc.FileName} exists; stangent never writes over it. The scan is in `.stangent/design/scan.md`.", ExitCodes.Usage);
        File.WriteAllText(path, draft);
        return DesignDoc.FileName;
    }
}
