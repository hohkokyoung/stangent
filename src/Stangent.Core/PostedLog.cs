using System.Globalization;
using System.Text.Json.Nodes;

namespace Stangent.Core;

/// <summary>AU.7 (D699): everything Stangent posts outside the repo, kept as posted, append-only, in
/// <c>.stangent/posted.jsonl</c>: when, where (the tracker or code host), the target (a ticket key, a PR), what was done
/// (posted, edited), the id the other side gave it, who posted it, the run (the driver's <c>STANGENT_RUN_ID</c>) and the
/// exact text. A draft's record says only that it was posted; this keeps each time and its words. Client data, git-ignored
/// with the rest of <c>.stangent/</c>.</summary>
public static class PostedLog
{
    public const string File = ".stangent/posted.jsonl";

    public static void Add(string root, string where, string target, string action, string? id, string? who, string text, JsonObject? more = null)
    {
        var line = new JsonObject
        {
            ["at"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            ["where"] = where, ["target"] = target, ["action"] = action, ["id"] = id, ["who"] = who,
            ["run"] = Environment.GetEnvironmentVariable("STANGENT_RUN_ID") is { Length: > 0 } run ? run : null,
            ["text"] = text,
        };
        if (more is not null) foreach (var (k, v) in more) line[k] = v?.DeepClone();
        var path = Path.Combine(root, File);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.AppendAllText(path, CanonicalJson.SerializeCompact(line) + "\n");
    }

    /// <summary>Every line about <paramref name="target"/>, oldest first.</summary>
    public static IReadOnlyList<JsonObject> For(string root, string target)
    {
        var path = Path.Combine(root, File);
        if (!System.IO.File.Exists(path)) return [];
        var list = new List<JsonObject>();
        foreach (var l in System.IO.File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(l)) continue;
            try { if (JsonNode.Parse(l) is JsonObject o && (string?)o["target"] == target) list.Add(o); }
            catch (System.Text.Json.JsonException) { }
        }
        return list;
    }
}
