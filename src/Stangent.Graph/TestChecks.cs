using System.Text.Json;
using System.Text.Json.Nodes;

namespace Stangent.Graph;

/// <summary>D523 (4): what the reader quoted for a <see cref="CheckVerdict.ReadChecks"/> verdict: the test method, where its assert
/// line is (<c>path:line</c>) and the line's text.</summary>
public sealed record ReadQuote(string Test, string At, string Line);

/// <summary>
/// One switch-off verdict (D492, D497): whether a test class fails with an exit switched off. <see cref="ExitFileHash"/> is
/// the exit's file when it was checked (a reader drops a verdict whose file has changed); <see cref="Fingerprint"/> adds the
/// class's own files, for <c>stangent tests check</c> to reuse it. D523 (4): a verdict made by reading the test instead
/// (<see cref="ReadChecks"/>, <see cref="ReadDoesnt"/>) carries the reader's <see cref="Quote"/>, or its reason in <see cref="Why"/>.
/// </summary>
public sealed record CheckVerdict(string File, int Line, string Class, string Verdict, string? Why, bool AssertNamesError, string ExitFileHash, string Fingerprint,
    ReadQuote? Quote = null)
{
    public const string Checks = "checks", RunsOnly = "runs-only", CantSwitchOff = "cant-switch-off", DoesntCompile = "doesnt-compile",
        FailsToday = "fails-today", NotRun = "not-run", ReadChecks = "read-checks", ReadDoesnt = "read-doesnt";

    /// <summary>D523 (4): a verdict the AI reader made (6b), not the switch-off check.</summary>
    public bool IsRead => Verdict is ReadChecks or ReadDoesnt;
}

/// <summary>D497: <c>specs/tests/checked.json</c> (contract <c>test-map</c> v2, D523 (4); v1 still read), written by
/// <c>stangent tests check</c> and <c>stangent tests read-check</c>.</summary>
public sealed class TestChecks
{
    public const string Contract = "test-map";
    public const int Version = 2;
    public const string RelativePath = "specs/tests/checked.json";

    public List<CheckVerdict> Items { get; } = [];

    public static string PathFor(string root) => Path.Combine(root, RelativePath);

    /// <summary>The classes that <see cref="CheckVerdict.Checks"/> the exit at <paramref name="file"/>:<paramref name="line"/>,
    /// counting only verdicts made on the file as it is now.</summary>
    public IReadOnlyList<string> ChecksAt(string root, string file, int line, Dictionary<string, string?>? hashes = null) =>
        At(root, file, line, CheckVerdict.Checks, hashes);

    /// <summary>D523 (4): the <see cref="CheckVerdict.ReadChecks"/> verdicts on the place made on its file as it is now. A reader of
    /// them also compares each one's fingerprint (D528: the test may have changed since it was read).</summary>
    public IReadOnlyList<CheckVerdict> ReadAt(string root, string file, int line, Dictionary<string, string?>? hashes = null)
    {
        var now = HashNow(root, file, hashes ?? []);
        return [.. Items.Where(v => v.File == file && v.Line == line && v.Verdict == CheckVerdict.ReadChecks && v.ExitFileHash == now).OrderBy(v => v.Class, StringComparer.Ordinal)];
    }

    IReadOnlyList<string> At(string root, string file, int line, string verdict, Dictionary<string, string?>? hashes)
    {
        var now = HashNow(root, file, hashes ?? []);
        return [.. Items.Where(v => v.File == file && v.Line == line && v.Verdict == verdict && v.ExitFileHash == now)
            .Select(v => v.Class).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>The hash part of a fingerprint (<see cref="Fingerprint"/>): the place's file when the verdict was made.</summary>
    public static string PlaceHash(string fingerprint) => fingerprint.IndexOf(':') is var i and >= 0 ? fingerprint[..i] : fingerprint;

    /// <summary>The file's hash as it is now (null when gone), memoised in <paramref name="hashes"/>.</summary>
    public static string? HashNow(string root, string file, Dictionary<string, string?> hashes)
    {
        if (hashes.TryGetValue(file, out var now)) return now;
        var path = Path.Combine(root, file);
        try { now = File.Exists(path) ? TestCoverage.Hash(File.ReadAllText(path)) : null; }
        catch (IOException) { now = null; }
        return hashes[file] = now;
    }

    /// <summary>D499: a verdict's fingerprint: the place's file, then the class's own files and every file its coverage run went
    /// through, sorted, each by its hash. A verdict is reused only while this stays the same.</summary>
    public static string Fingerprint(string placeHash, IEnumerable<string> files, Func<string, string> hash) =>
        placeHash + ":" + string.Join(",", files.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(hash));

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
                if (v.Quote is { } q) o["quote"] = new JsonObject { ["test"] = q.Test, ["at"] = q.At, ["line"] = q.Line };
                return (JsonNode)o;
            })]),
    };

    public void Save(string root)
    {
        var path = PathFor(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, ToJson().ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    /// <summary>The file, version 1 or 2 (v1 has no read verdicts); null when missing, unreadable or another contract.</summary>
    public static TestChecks? Load(string root)
    {
        var path = PathFor(root);
        if (!File.Exists(path)) return null;
        JsonNode? json;
        try { json = JsonNode.Parse(File.ReadAllText(path)); }
        catch (JsonException) { return null; }
        if (json is null || (string?)json["contract"] != Contract || (int?)json["version"] is not (1 or Version)) return null;
        var checks = new TestChecks();
        foreach (var v in json["checks"]?.AsArray() ?? [])
        {
            var q = v!["quote"] as JsonObject;
            checks.Items.Add(new CheckVerdict((string)v["file"]!, (int)v["line"]!, (string)v["class"]!, (string)v["verdict"]!, (string?)v["why"],
                (bool?)v["assertNamesError"] ?? false, (string)v["exitFileHash"]!, (string)v["fingerprint"]!,
                q is null ? null : new ReadQuote((string?)q["test"] ?? "", (string?)q["at"] ?? "", (string?)q["line"] ?? "")));
        }
        return checks;
    }
}
