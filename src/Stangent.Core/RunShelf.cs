using System.Globalization;
using System.Security.Cryptography;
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

    const string Stangent = ".stangent";

    static readonly Regex IdShape = new(@"^\d{8}T\d{6}Z-[0-9a-f]{4}$", RegexOptions.CultureInvariant);

    /// <summary>Empties <paramref name="dir"/>'s place for a new run: an earlier run there is moved under
    /// <c>.stangent/runs/</c>, never deleted. Returns where it went, or null when nothing was kept.</summary>
    public static string? Clear(string dir)
    {
        if (!Directory.Exists(dir)) return null;
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
        var place = Place(full);
        if (place is null || !Directory.EnumerateFileSystemEntries(full).Any())
        {
            Directory.Delete(full, recursive: true);
            return null;
        }
        string target;
        do target = Path.Combine(place, Id(full));
        while (Directory.Exists(target));
        Directory.CreateDirectory(place);
        Directory.Move(full, target);
        return target;
    }

    /// <summary>The folder that keeps <paramref name="full"/>'s earlier runs, or null when it isn't a run's record: outside
    /// every <c>.stangent</c> folder, or already under <c>.stangent/runs/</c>. The nearest <c>.stangent</c> owns it.</summary>
    static string? Place(string full)
    {
        var sep = Path.DirectorySeparatorChar;
        var marker = sep + Stangent + sep;
        var at = full.LastIndexOf(marker, StringComparison.Ordinal);
        if (at < 0) return null;
        var root = full[..(at + marker.Length - 1)];
        var rel = full[(at + marker.Length)..];
        if (rel.Length == 0 || rel == Folder || rel.StartsWith(Folder + sep, StringComparison.Ordinal)) return null;
        return Path.Combine(root, Folder, rel);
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
        var place = Place(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)));
        return place is not null && Directory.Exists(place)
            ? [.. Directory.GetDirectories(place).Where(d => IdShape.IsMatch(Path.GetFileName(d))).Order(StringComparer.Ordinal)]
            : [];
    }
}
