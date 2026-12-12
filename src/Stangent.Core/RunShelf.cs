using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Stangent.Core;

/// <summary>AU.2 (D699): a run never wipes an earlier one. Where a new run used to empty its folder, the earlier run's
/// folder is moved under <c>.stangent/runs/&lt;its path below .stangent&gt;/&lt;id&gt;/</c> instead: its report, state,
/// plan, checks and transcripts stay. A folder outside a <c>.stangent</c> folder is scratch, not a run's record, and is
/// still deleted, as is an empty one.</summary>
public static class RunShelf
{
    /// <summary>The folder below <c>.stangent</c> that holds earlier runs.</summary>
    public const string Folder = "runs";

    /// <summary>AU.3: one line for each folder kept, in <c>.stangent/runs/</c>: when, from where, to where (both below
    /// <c>.stangent</c>), and the run that started (the driver's <c>STANGENT_RUN_ID</c>, null outside a driver).</summary>
    public const string KeptLog = "kept.jsonl";

    const string Stangent = ".stangent";

    static readonly Regex IdShape = new(@"^\d{8}T\d{6}Z-[0-9a-f]{4}$", RegexOptions.CultureInvariant);

    /// <summary>Empties <paramref name="dir"/>'s place for a new run: an earlier run there is moved under
    /// <c>.stangent/runs/</c>, never deleted, and a line goes in <see cref="KeptLog"/>. Returns where it went, or null when
    /// nothing was kept.</summary>
    public static string? Clear(string dir)
    {
        if (!Directory.Exists(dir)) return null;
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        var where = Where(full);
        if (where is not { } w || !Directory.EnumerateFileSystemEntries(full).Any())
        {
            Directory.Delete(full, recursive: true);
            return null;
        }
        string target;
        do target = Path.Combine(w.Place, Id(full));
        while (Directory.Exists(target));
        Directory.CreateDirectory(w.Place);
        Directory.Move(full, target);
        var line = new JsonObject
        {
            ["at"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["from"] = Below(w.Stangent, full), ["to"] = Below(w.Stangent, target),
            ["run"] = Environment.GetEnvironmentVariable("STANGENT_RUN_ID") is { Length: > 0 } run ? run : null,
        };
        File.AppendAllText(Path.Combine(w.Stangent, Folder, KeptLog), CanonicalJson.SerializeCompact(line) + "\n");
        return target;
    }

    static string Below(string stangent, string path) => Path.GetRelativePath(stangent, path).Replace('\\', '/');

    /// <summary>The <c>.stangent</c> folder that owns <paramref name="full"/> (the nearest) and the folder that keeps its
    /// earlier runs; null when it isn't a run's record: outside every <c>.stangent</c> folder, or already under
    /// <c>.stangent/runs/</c>.</summary>
    static (string Stangent, string Place)? Where(string full)
    {
        var sep = Path.DirectorySeparatorChar;
        var marker = sep + Stangent + sep;
        var at = full.LastIndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return null;
        var root = full[..(at + marker.Length - 1)];
        var rel = full[(at + marker.Length)..];
        if (rel.Length == 0 || rel == Folder || rel.StartsWith(Folder + sep, StringComparison.Ordinal)) return null;
        return (root, Path.Combine(root, Folder, rel));
    }

    /// <summary>An earlier run's id: when it last wrote anything (UTC), then a short random part, so two runs kept in the
    /// same second never meet and the ids sort by time.</summary>
    public static string Id(string dir)
    {
        var last = Directory.GetLastWriteTimeUtc(dir);
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            var t = File.GetLastWriteTimeUtc(f);
            if (t > last) last = t;
        }
        return last.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) + "-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(2));
    }

    /// <summary>The earlier runs kept for <paramref name="dir"/>, oldest first: the folders under its place in
    /// <c>.stangent/runs/</c>.</summary>
    public static IReadOnlyList<string> Kept(string dir)
    {
        var where = Where(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)));
        return where is { } w && Directory.Exists(w.Place)
            ? [.. Directory.GetDirectories(w.Place).Where(d => IdShape.IsMatch(Path.GetFileName(d))).Order(StringComparer.Ordinal)]
            : [];
    }
}
