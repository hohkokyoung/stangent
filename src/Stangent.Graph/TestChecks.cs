using System.Text.Json;
using System.Text.Json.Nodes;

namespace Stangent.Graph;

/// <summary>
/// One switch-off verdict (D492, D497): whether a test class fails with an exit switched off. <see cref="ExitFileHash"/> is
/// the exit's file when it was checked (a reader drops a verdict whose file has changed); <see cref="Fingerprint"/> adds the
/// class's own files, for <c>stangent tests check</c> to reuse it.
/// </summary>
public sealed record CheckVerdict(string File, int Line, string Class, string Verdict, string? Why, bool AssertNamesError, string ExitFileHash, string Fingerprint)
{
    public const string Checks = "checks", RunsOnly = "runs-only", CantSwitchOff = "cant-switch-off", DoesntCompile = "doesnt-compile",
        FailsToday = "fails-today", NotRun = "not-run";
}

/// <summary>D497: <c>specs/tests/checked.json</c> (contract <c>test-map</c> v1), written by <c>stangent tests check</c>.</summary>
public sealed class TestChecks
{
    public const string Contract = "test-map";
    public const int Version = 1;
    public const string RelativePath = "specs/tests/checked.json";

    public List<CheckVerdict> Items { get; } = [];

    public static string PathFor(string root) => Path.Combine(root, RelativePath);

    /// <summary>The classes that <see cref="CheckVerdict.Checks"/> the exit at <paramref name="file"/>:<paramref name="line"/>,
    /// counting only verdicts made on the file as it is now.</summary>
    public IReadOnlyList<string> ChecksAt(string root, string file, int line, Dictionary<string, string?>? hashes = null)
    {
        hashes ??= [];
        if (!hashes.TryGetValue(file, out var now))
        {
            var path = Path.Combine(root, file);
            try { now = File.Exists(path) ? TestCoverage.Hash(File.ReadAllText(path)) : null; }
            catch (IOException) { now = null; }
            hashes[file] = now;
        }
        return [.. Items.Where(v => v.File == file && v.Line == line && v.Verdict == CheckVerdict.Checks && v.ExitFileHash == now)
            .Select(v => v.Class).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    public JsonObject ToJson() => new()
    {
        ["contract"] = Contract, ["version"] = Version,
        ["checks"] = new JsonArray([.. Items.OrderBy(v => v.File, StringComparer.Ordinal).ThenBy(v => v.Line).ThenBy(v => v.Class, StringComparer.Ordinal)
            .Select(v =>
            {
                var o = new JsonObject
                {
                    ["file"] = v.File, ["line"] = v.Line, ["class"] = v.Class, ["verdict"] = v.Verdict, ["assertNamesError"] = v.AssertNamesError,
                    ["exitFileHash"] = v.ExitFileHash, ["fingerprint"] = v.Fingerprint,
                };
                if (v.Why is not null) o["why"] = v.Why;
                return (JsonNode)o;
            })]),
    };

    public void Save(string root)
    {
        var path = PathFor(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, ToJson().ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    public static TestChecks? Load(string root)
    {
        var path = PathFor(root);
        if (!File.Exists(path)) return null;
        JsonNode? json;
        try { json = JsonNode.Parse(File.ReadAllText(path)); }
        catch (JsonException) { return null; }
        if (json is null || (string?)json["contract"] != Contract || (int?)json["version"] != Version) return null;
        var checks = new TestChecks();
        foreach (var v in json["checks"]?.AsArray() ?? [])
            checks.Items.Add(new CheckVerdict((string)v!["file"]!, (int)v["line"]!, (string)v["class"]!, (string)v["verdict"]!, (string?)v["why"],
                (bool?)v["assertNamesError"] ?? false, (string)v["exitFileHash"]!, (string)v["fingerprint"]!));
        return checks;
    }
}
