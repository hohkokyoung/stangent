using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;

namespace Stangent.Tickets.Review;

/// <summary>
/// D581 (2), Phase 7: a review's AI sections kept on the PR itself. CI keeps nothing between runs (D582), so the summary
/// Stangent posts carries its AI sections (what changed, the second reading, the check, the rules check and its line
/// findings), compressed in one hidden comment with the change's key. A later review of the same change (GitHub's Re-run on
/// the same push, or a re-review after another PR merged) reads them back and spends nothing. The key is the diff from the
/// merge base, so a push that changes the PR's code makes a new key and the AI runs again; one that only merges `main` in
/// keeps it.
/// </summary>
public static partial class PrKept
{
    const string Open = "<!-- stangent:kept ";
    const string Close = " -->";
    /// <summary>A kept block bigger than this isn't written: the summary's own text matters more (GitHub's 65,536 limit).</summary>
    public const int MaxChars = 24_000;
    static readonly string[] Sections = ["explain", "secondRead", "proof", "standards"];

    /// <summary>The change's key: its hunks (both files, both ranges, the text) and the files it names, hashed. Two pushes with
    /// the same diff from their merge base have the same key, whichever commits they are.</summary>
    public static string KeyOf(TestPick.Change change)
    {
        var sb = new StringBuilder();
        foreach (var h in change.Hunks)
        {
            sb.Append(h.OldFile).Append('\0').Append(h.NewFile).Append('\0').Append(h.OldFrom).Append(',').Append(h.OldCount)
                .Append(' ').Append(h.NewFrom).Append(',').Append(h.NewCount).Append('\n');
            foreach (var line in h.Text) sb.Append(line).Append('\n');
        }
        foreach (var f in change.Files.Order(StringComparer.Ordinal)) sb.Append(f).Append('\n');
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16];
    }

    /// <summary>The hidden block for <paramref name="review"/>'s AI sections, or "" when no AI step ran under a cap (none was
    /// chosen, or the sections were themselves kept and are already in the block), one is still under way, or they don't fit.
    /// A cap that ran out keeps what it got: a Re-run doesn't pay again for the same change.</summary>
    public static string Block(JsonObject review)
    {
        var ran = review["explain"]?["cap"] is not null || review["standards"]?["cap"] is not null || review["kept"] is not null;
        if (!ran || review["next"] is not null || (string?)review["changeKey"] is not { Length: > 0 } key) return "";
        var kept = new JsonObject { ["key"] = key, ["head"] = (string?)review["head"] };
        foreach (var s in Sections) if (review[s] is { } n) kept[s] = n.DeepClone();
        kept["standardsComments"] = new JsonArray([.. (review["lineComments"]?.AsArray() ?? []).OfType<JsonObject>()
            .Where(c => (string?)c["kind"] == PrStandards.Kind).Select(c => (JsonNode)c.DeepClone())]);
        var data = Pack(kept.ToJsonString());
        return data.Length > MaxChars ? "" : $"{Open}{key} {data}{Close}";
    }

    /// <summary>The kept sections in a posted body, or null (none, or unreadable: then the AI simply runs again).</summary>
    public static JsonObject? Read(string? body)
    {
        if (body is null || KeptRx().Match(body) is not { Success: true } m) return null;
        try { return JsonNode.Parse(Unpack(m.Groups[2].Value)) is JsonObject o && (string?)o["key"] == m.Groups[1].Value ? o : null; }
        catch (Exception e) when (e is FormatException or InvalidDataException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>Where the sections read from the PR wait for the next <c>pr review</c> of this checkout (<c>stangent ci kept</c>
    /// writes it before the review driver runs; posting refreshes it): <c>.stangent/pr/kept.json</c>. Used only when its key is
    /// the change's, so a file left from another PR changes nothing.</summary>
    public static string FileFor(string root) => System.IO.Path.Combine(root, ".stangent", "pr", "kept.json");

    public static JsonObject? Load(string root)
    {
        var path = FileFor(root);
        try { return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>Writes <paramref name="kept"/> (none: removes the file).</summary>
    public static void Save(string root, JsonObject? kept)
    {
        var path = FileFor(root);
        // Nothing kept: no file. A fresh CI checkout has no .stangent/pr/ folder, and deleting a file in a missing folder
        // throws (the fork trial's first merge run: every re-review failed).
        if (kept is null) { if (File.Exists(path)) File.Delete(path); return; }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, kept.ToJsonString());
    }

    /// <summary>Puts the kept AI sections (all but the rules check) into <paramref name="result"/>, saying where they came from.</summary>
    public static void Restore(JsonObject kept, JsonObject result)
    {
        foreach (var s in Sections.Where(s => s != "standards")) if (kept[s] is { } n) result[s] = n.DeepClone();
        result["kept"] = new JsonObject
        {
            ["from"] = "the summary already on the PR", ["head"] = (string?)kept["head"],
            ["why"] = "the PR's change from its merge base is the same as when it was reviewed, so its AI sections were kept and nothing was spent",
        };
    }

    /// <summary>The kept rules check and its line findings.</summary>
    public static void RestoreStandards(JsonObject kept, JsonObject result, JsonArray lineComments)
    {
        result["standards"] = kept["standards"]?.DeepClone() ?? new JsonObject { ["checked"] = false, ["why"] = "not kept" };
        foreach (var c in kept["standardsComments"]?.AsArray().OfType<JsonObject>() ?? []) lineComments.Add(c.DeepClone());
    }

    static string Pack(string json)
    {
        using var output = new MemoryStream();
        using (var gz = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            gz.Write(Encoding.UTF8.GetBytes(json));
        return Convert.ToBase64String(output.ToArray());
    }

    static string Unpack(string data)
    {
        using var input = new GZipStream(new MemoryStream(Convert.FromBase64String(data)), CompressionMode.Decompress);
        using var reader = new StreamReader(input, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"<!-- stangent:kept ([0-9a-f]{16}) ([A-Za-z0-9+/=]+) -->")]
    private static partial Regex KeptRx();
}
