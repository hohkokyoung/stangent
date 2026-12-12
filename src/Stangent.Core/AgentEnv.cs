using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Stangent.Core;

/// <summary>
/// The environment an agent that builds and runs code starts with (G.1, D686): only the variables the committed code and
/// build files read by name, what build tools always need, and Claude's own login. Read from HEAD with <c>git grep</c>,
/// never from the working files, so a test the agent writes that reads <c>YOUTRACK_TOKEN</c> can't add that name.
/// </summary>
public static partial class AgentEnv
{
    /// <summary>What build tools and test runners need on any machine, by exact name.</summary>
    public static readonly string[] Basics =
    [
        "PATH", "HOME", "USER", "LOGNAME", "SHELL", "LANG", "TERM", "TZ", "TMPDIR", "TMP", "TEMP",
        "SystemRoot", "windir", "ComSpec", "PATHEXT", "USERPROFILE", "APPDATA", "LOCALAPPDATA", "ProgramData", "ProgramFiles",
        "NODE_ENV", "NODE_OPTIONS", "NODE_PATH", "CI", "ASPNETCORE_ENVIRONMENT", "PLAYWRIGHT_BROWSERS_PATH",
        "JAVA_HOME", "PYTHONPATH", "VIRTUAL_ENV", "XDG_CONFIG_HOME", "XDG_CACHE_HOME", "XDG_DATA_HOME",
    ];

    /// <summary>Families build tools read, by prefix. None of them is a place secrets are usually kept.</summary>
    public static readonly string[] BasicPrefixes = ["LC_", "DOTNET_", "NUGET_", "MSBUILD"];

    /// <summary>Claude Code's own sign-in and settings. Passed to Claude, hidden from the commands it runs by the sandbox.</summary>
    public static readonly string[] ClaudeLogin =
        ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN", "CLAUDE_CODE_OAUTH_TOKEN", "ANTHROPIC_BASE_URL", "CLAUDE_CONFIG_DIR"];

    public sealed record Found(string Name, string Where);
    public sealed record Scan(IReadOnlyList<Found> Named, IReadOnlyList<string> Unnamed, bool GitAnswered);

    // Each pattern's first group is the name. ERE for git grep, .NET for taking the name out of the matched text.
    static readonly (string Ere, Regex Name, string[] Files)[] NamedPatterns =
    [
        ("GetEnvironmentVariable\\( *\"[A-Za-z_][A-Za-z0-9_]*\"", CsName(), ["*.cs"]),
        ("process\\.env\\.[A-Za-z_][A-Za-z0-9_]*", JsDot(), ["*.ts", "*.tsx", "*.js", "*.jsx", "*.mjs", "*.cjs"]),
        ("process\\.env\\[ *['\"][A-Za-z_][A-Za-z0-9_]*['\"]", JsIndex(), ["*.ts", "*.tsx", "*.js", "*.jsx", "*.mjs", "*.cjs"]),
        ("import\\.meta\\.env\\.[A-Za-z_][A-Za-z0-9_]*", MetaEnv(), ["*.ts", "*.tsx", "*.js", "*.jsx", "*.mjs", "*.vue", "*.svelte"]),
        ("os\\.(environ\\.get\\(|environ\\[|getenv\\() *['\"][A-Za-z_][A-Za-z0-9_]*['\"]", PyName(), ["*.py"]),
        ("\\$\\([A-Za-z_][A-Za-z0-9_]*\\)", MsBuild(), ["*.csproj", "*.props", "*.targets", "*.fsproj", "*.vbproj"]),
        ("\\$\\{?[A-Z_][A-Z0-9_]*\\}?", ShellVar(), ["package.json"]),
    ];

    // Reads Stangent can't put a name to: every variable at once, or a name made while the code runs.
    static readonly (string Ere, string[] Files)[] UnnamedPatterns =
    [
        ("GetEnvironmentVariables\\(|GetEnvironmentVariable\\( *[^\" )]", ["*.cs"]),
        ("process\\.env\\[ *[^'\" ]|\\.\\.\\.process\\.env|Object\\.(keys|entries|values)\\(process\\.env", ["*.ts", "*.tsx", "*.js", "*.jsx", "*.mjs", "*.cjs"]),
        ("os\\.environ\\.(items|keys|values|copy)\\(|os\\.getenv\\( *[^'\" )]|os\\.environ\\[ *[^'\" ]", ["*.py"]),
    ];

    /// <summary>Every variable HEAD's code and build files read by name, the first place each is read, and the lines that read
    /// variables Stangent can't name (at most 50).</summary>
    public static Scan Read(string root)
    {
        var named = new Dictionary<string, string>(StringComparer.Ordinal);
        var answered = true;
        foreach (var (ere, name, files) in NamedPatterns)
        {
            var hits = GitGrep(root, ere, files);
            if (hits is null) { answered = false; continue; }
            foreach (var (where, text) in hits)
                foreach (Match m in name.Matches(text))
                    named.TryAdd(m.Groups[1].Value, where);
        }
        foreach (var (key, where) in AppSettingsNames(root)) named.TryAdd(key, where);
        var unnamed = new List<string>();
        foreach (var (ere, files) in UnnamedPatterns)
        {
            var hits = GitGrep(root, ere, files);
            if (hits is null) { answered = false; continue; }
            unnamed.AddRange(hits.Select(h => h.Where));
        }
        return new Scan(
            [.. named.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => new Found(kv.Key, kv.Value))],
            [.. unnamed.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Take(50)],
            answered);
    }

    /// <summary>The <c>env</c> block of an agent's limits: the names to pass (when set), the prefixes, the login names the
    /// sandbox hides from commands, and what the report says about them.</summary>
    public static JsonObject Limits(StangentRepo repo)
    {
        var scan = Read(repo.Root);
        var pass = scan.Named.Select(f => f.Name).Concat(repo.Config.Agents.Env).Concat(Basics).Concat(ClaudeLogin)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return new JsonObject
        {
            ["names"] = new JsonArray([.. pass.Select(n => (JsonNode)n)]),
            ["prefixes"] = new JsonArray([.. BasicPrefixes.Select(p => (JsonNode)p)]),
            ["hiddenFromCommands"] = new JsonArray([.. ClaudeLogin.Select(n => (JsonNode)n)]),
            ["readByCode"] = new JsonArray([.. scan.Named.Select(f => (JsonNode)new JsonObject { ["name"] = f.Name, ["where"] = f.Where })]),
            ["fromSettings"] = new JsonArray([.. repo.Config.Agents.Env.Select(n => (JsonNode)n)]),
            ["unnamedReads"] = new JsonArray([.. scan.Unnamed.Select(u => (JsonNode)u)]),
            ["gitAnswered"] = scan.GitAnswered,
        };
    }

    /// <summary>The record the driver writes beside a run (ai-run.sh <c>agent_env</c>): what was passed, by name only.</summary>
    public const string RecordFile = "agent-env.json";

    /// <summary>D686: the run report's list of every variable the agent's commands got and why each was given (read by the
    /// code where, named in <c>agents.env</c>, a build basic, Claude's login), from the record beside the run; null when the
    /// run passed none (no record: an older run, or an agent that runs no code).</summary>
    public static string? ReportSection(string record)
    {
        if (!File.Exists(record)) return null;
        JsonObject r;
        try { r = JsonNode.Parse(File.ReadAllText(record))!.AsObject(); }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or NullReferenceException) { return null; }
        var passed = (r["passed"] as JsonArray ?? []).Select(n => (string)n!).ToList();
        var read = (r["readByCode"] as JsonArray ?? []).OfType<JsonObject>().GroupBy(o => (string)o["name"]!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(o => (string)o["where"]!).ToList(), StringComparer.Ordinal);
        var settings = (r["fromSettings"] as JsonArray ?? []).Select(n => (string)n!).ToHashSet(StringComparer.Ordinal);
        var hidden = (r["hidden"] as JsonArray ?? []).Select(n => (string)n!).ToHashSet(StringComparer.Ordinal);
        var sandbox = (bool?)r["sandbox"] == true;
        var sb = new System.Text.StringBuilder("## What the agent's commands could see (D686)\n\n");
        sb.Append(passed.Count == 0 ? "No environment variable from this machine.\n"
            : $"{passed.Count} environment variable(s) from this machine, by name; nothing else was passed:\n\n");
        foreach (var n in passed)
        {
            var why = hidden.Contains(n)
                ? sandbox ? "Claude's login, hidden from its commands by the sandbox" : "Claude's login: this run had no sandbox, so its commands could read it"
                : read.TryGetValue(n, out var at) ? $"the code reads it at {string.Join(", ", at.Take(2).Select(w => $"`{w}`"))}{(at.Count > 2 ? $" and {at.Count - 2} more" : "")}"
                : settings.Contains(n) ? "named in stangent.yaml `agents.env`"
                : "a build basic";
            sb.Append($"- `{n}`: {why}\n");
        }
        if ((int?)r["unnamedReads"] is > 0 and var unnamed)
            sb.Append($"\nThe code also reads {unnamed} variable(s) by a name built at run time; none of those was passed (add one to `agents.env` if a run needs it).\n");
        return sb.ToString();
    }

    /// <summary>.NET reads configuration from every variable, naming each by its settings key with <c>__</c> for <c>:</c>
    /// (<c>ConnectionStrings:Default</c> → <c>ConnectionStrings__Default</c>): those names, from HEAD's <c>appsettings*.json</c>.</summary>
    static IEnumerable<(string Name, string Where)> AppSettingsNames(string root)
    {
        var list = Git(root, "ls-tree", "-r", "--name-only", "HEAD");
        if (list is null) yield break;
        foreach (var path in list.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var file = path.Split('/')[^1];
            if (!file.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase) || !file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            if (Git(root, "show", $"HEAD:{path}") is not { } text) continue;
            JsonNode? node;
            try { node = JsonNode.Parse(text, documentOptions: new() { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true }); }
            catch (System.Text.Json.JsonException) { continue; }
            foreach (var key in Leaves(node, "")) yield return (key, path);
        }
    }

    static IEnumerable<string> Leaves(JsonNode? node, string prefix)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (k, v) in o)
                    foreach (var leaf in Leaves(v, prefix.Length == 0 ? k : prefix + "__" + k)) yield return leaf;
                break;
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                    foreach (var leaf in Leaves(a[i], prefix + "__" + i)) yield return leaf;
                break;
            default:
                if (prefix.Length > 0) yield return prefix;
                break;
        }
    }

    /// <summary><c>git grep</c> over HEAD: each hit's <c>path:line</c> and its line; null when git couldn't answer.</summary>
    static List<(string Where, string Text)>? GitGrep(string root, string ere, string[] files)
    {
        // Exit 1 is "no match", an answer; anything else is not.
        var output = Git(root, ["grep", "-I", "-n", "-E", "-e", ere, "HEAD", "--", .. files.Select(f => $":(glob)**/{f}")], okCodes: [0, 1]);
        if (output is null) return null;
        var hits = new List<(string, string)>();
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            // HEAD:path:line:text
            var rest = line.StartsWith("HEAD:", StringComparison.Ordinal) ? line[5..] : line;
            var m = Hit().Match(rest);
            if (m.Success) hits.Add(($"{m.Groups[1].Value}:{m.Groups[2].Value}", m.Groups[3].Value));
        }
        return hits;
    }

    static string? Git(string root, params string[] args) => Git(root, args, okCodes: [0]);

    static string? Git(string root, string[] args, int[] okCodes)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi)!;
            p.ErrorDataReceived += (_, _) => { };
            p.BeginErrorReadLine();
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return okCodes.Contains(p.ExitCode) ? output : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or DirectoryNotFoundException)
        {
            return null;
        }
    }

    [GeneratedRegex("^(.+?):(\\d+):(.*)$")] private static partial Regex Hit();
    [GeneratedRegex("GetEnvironmentVariable\\( *\"([A-Za-z_][A-Za-z0-9_]*)\"")] private static partial Regex CsName();
    [GeneratedRegex("process\\.env\\.([A-Za-z_][A-Za-z0-9_]*)")] private static partial Regex JsDot();
    [GeneratedRegex("process\\.env\\[ *['\"]([A-Za-z_][A-Za-z0-9_]*)['\"]")] private static partial Regex JsIndex();
    [GeneratedRegex("import\\.meta\\.env\\.([A-Za-z_][A-Za-z0-9_]*)")] private static partial Regex MetaEnv();
    [GeneratedRegex("os\\.(?:environ\\.get\\(|environ\\[|getenv\\() *['\"]([A-Za-z_][A-Za-z0-9_]*)['\"]")] private static partial Regex PyName();
    [GeneratedRegex("\\$\\(([A-Za-z_][A-Za-z0-9_]*)\\)")] private static partial Regex MsBuild();
    [GeneratedRegex("\\$\\{?([A-Z_][A-Z0-9_]*)\\}?")] private static partial Regex ShellVar();
}
