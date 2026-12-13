using System.Text.RegularExpressions;

namespace Stangent.Spec.Tests;

/// <summary>
/// D710: a behaviour's name and screen in the app's own words, built by code from its flow file, for the Tests page until
/// an AI words it (D507). The button's text when it reads as a label, else the function it calls in words; the screen from
/// the folder its code starts in.
/// </summary>
public static partial class TestPages
{
    public const string OpeningScreen = "Opening a page", JobsScreen = "Background jobs", OtherScreen = "Other";

    /// <summary>The screen a behaviour starts on, in words: "Customize dashboard streams", "Import cbl dialog".</summary>
    public static string Screen(FlowRow f)
    {
        if (f.FlowKind == "job") return JobsScreen;
        if (f.FlowKind == "screen-opens") return OpeningScreen;
        var part = (f.Home ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault(p => !p.StartsWith('_'));
        if (part is null) return OtherScreen;
        var words = part.Replace('-', ' ').Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Equals("modal", StringComparison.OrdinalIgnoreCase) ? "dialog" : w).ToList();
        return words.Count == 0 ? OtherScreen : Capital(string.Join(' ', words));
    }

    /// <summary>Screens in the order the page lists them: A–Z, then pages that open, then background jobs.</summary>
    public static int ScreenRank(string screen) => screen switch { OpeningScreen => 1, JobsScreen => 2, OtherScreen => 3, _ => 0 };

    /// <summary>D710 (1): the name a behaviour shows when no AI has worded it. <paramref name="screenLabels"/> are the button
    /// texts of the clicks on its screen (for jobs, their methods in words: <see cref="ScreenLabel"/>), so a label two share
    /// ("Add", "Sync") gives way to something that tells them apart.</summary>
    public static string BehaviourName(FlowRow f, IReadOnlyCollection<string> screenLabels)
    {
        var function = FunctionOf(f.Point);
        switch (f.FlowKind)
        {
            case "screen-opens":
                var m = PageNameRx().Match(f.Name);
                if (!m.Success) return f.Name;
                var title = m.Groups["t"].Value.Trim();
                return Placeholder(title) ? $"Opens {m.Groups["r"].Value}" : $"Opens {title} ({m.Groups["r"].Value})";
            case "job":
                // Two jobs calling a method of one name ("Sync") fall back to their own job names ("Kavita+ want to read sync").
                var said = function is { } job ? Words(job) : null;
                return said is not null && screenLabels.Count(l => l == said) <= 1 ? said : Capital(f.Name.Replace('-', ' '));
            default:
                var label = f.Name.Trim();
                var isLabel = label.Length > 0 && char.IsUpper(label[0]) && !Placeholder(label) && label != function;
                if (isLabel && screenLabels.Count(l => l == label) <= 1) return label;
                return function is { } fn ? Words(fn) : label;
        }
    }

    /// <summary>What a behaviour is first called on its screen, before telling it apart: a click's button text, a job's method
    /// in words.</summary>
    public static string ScreenLabel(FlowRow f) =>
        f.FlowKind == "job" ? FunctionOf(f.Point) is { } fn ? Words(fn) : f.Name : f.Name.Trim();

    /// <summary>A title or text that isn't one: a template, or a placeholder shown while loading.</summary>
    static bool Placeholder(string text) =>
        text.Length == 0 || text.Contains("{{", StringComparison.Ordinal) || text.EndsWith('…') || text.EndsWith("...", StringComparison.Ordinal);

    /// <summary>The function a code point names: <c>ts|…#Component.addFilterToStream</c> → <c>addFilterToStream</c>,
    /// <c>cs|…|M:Ns.TaskScheduler.BackupDatabase(System.Int32)</c> → <c>BackupDatabase</c>.</summary>
    public static string? FunctionOf(string? point)
    {
        if (string.IsNullOrEmpty(point)) return null;
        var p = point;
        var paren = p.IndexOf('(', StringComparison.Ordinal);
        if (paren >= 0) p = p[..paren];
        var cut = Math.Max(p.LastIndexOf('.'), Math.Max(p.LastIndexOf('#'), p.LastIndexOf(':')));
        var name = (cut >= 0 ? p[(cut + 1)..] : p).Split('`')[0];
        return IdentifierRx().IsMatch(name) ? name : null;
    }

    /// <summary>A function's name in words, "Async" dropped: <c>addExternalSourceToStream</c> → "Add external source to
    /// stream", <c>clearOidcLink</c> → "Clear oidc link", <c>CheckForUpdate</c> → "Check for update"; an acronym stays.</summary>
    public static string Words(string identifier)
    {
        var name = identifier.EndsWith("Async", StringComparison.Ordinal) && identifier.Length > 5 ? identifier[..^5] : identifier;
        var parts = CamelRx().Split(name.Replace('_', ' ')).SelectMany(w => w.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(w => w.Length > 1 && w.All(char.IsUpper) ? w : w.ToLowerInvariant()).ToList();
        return parts.Count == 0 ? identifier : Capital(string.Join(' ', parts));
    }

    static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    [GeneratedRegex(@"^(?<t>.*?)\s*\((?<r>/[^)]*)\)$")]
    private static partial Regex PageNameRx();

    [GeneratedRegex(@"^[A-Za-z_$][\w$]*$")]
    private static partial Regex IdentifierRx();

    [GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex CamelRx();
}
