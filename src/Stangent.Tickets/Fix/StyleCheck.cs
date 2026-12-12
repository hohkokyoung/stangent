using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Fix;

/// <summary>
/// D424 (2), D431: the repo's own linters as a fix-loop check, run by code on the files the fix changed. eslint, stylelint
/// and prettier where the repo configures them (each file is linted from the checkout, where the tools and their plugins
/// are installed, with the worktree's text on stdin); <c>dotnet format whitespace</c> for C# under an <c>.editorconfig</c>.
/// Each file is linted twice, as the base had it and as the fix left it, and only problems the fix added fail: a repo full
/// of old warnings doesn't fail every fix. Analyzers already run in the build check.
/// </summary>
public static class StyleCheck
{
    /// <summary><see cref="Added"/>: each problem the change adds, for the PR review's line comments (D542 (1)).</summary>
    public sealed record Outcome(string Result, string Summary, string Output, IReadOnlyList<Added>? Added = null);

    /// <summary>A problem a linter finds on the changed file that the base didn't have, at its line on the new side.</summary>
    public sealed record Added(string File, int Line, string Tool, string Rule, string Message);

    sealed record Finding(string Tool, string Rule, string Message, int Line)
    {
        public string Key => $"{Tool}\u0001{Rule}\u0001{Message}";
    }

    sealed record Tool(string Name, string[] Extensions, string[] Configs, string Bin);

    static readonly string[] Js = [".js", ".jsx", ".ts", ".tsx", ".mjs", ".cjs", ".vue"];
    static readonly string[] Css = [".css", ".scss", ".less"];

    static readonly Tool[] NodeTools =
    [
        new("eslint", Js, ["eslint.config.js", "eslint.config.mjs", "eslint.config.cjs", "eslint.config.ts", ".eslintrc", ".eslintrc.js", ".eslintrc.cjs", ".eslintrc.json", ".eslintrc.yml", ".eslintrc.yaml"], "eslint"),
        new("stylelint", Css, [".stylelintrc", ".stylelintrc.json", ".stylelintrc.js", ".stylelintrc.cjs", ".stylelintrc.yml", ".stylelintrc.yaml", "stylelint.config.js", "stylelint.config.cjs", "stylelint.config.mjs"], "stylelint"),
        new("prettier", [.. Js, .. Css], [".prettierrc", ".prettierrc.json", ".prettierrc.js", ".prettierrc.cjs", ".prettierrc.yml", ".prettierrc.yaml", ".prettierrc.toml", "prettier.config.js", "prettier.config.cjs", "prettier.config.mjs"], "prettier"),
    ];

    static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    /// <param name="checkout">The repo's own folder (tools, configs, and git for the base text).</param>
    /// <param name="worktree">The fix's folder, holding the changed files.</param>
    /// <param name="gitPrefix">The repo's path inside its git root ("" at the root).</param>
    /// <param name="files">Changed files, relative to the repo.</param>
    /// <param name="work">A scratch folder for inputs and reports.</param>
    /// <param name="format">D481: put the change's own whitespace right with the repo's formatter (the fix loop); the PR review
    /// passes false, since it only reads.</param>
    public static async Task<Outcome> RunAsync(string checkout, string worktree, string gitPrefix, string baseCommit,
        IReadOnlyList<string> files, string work, ICommandRunner runner, CancellationToken ct, bool format = true)
    {
        Stangent.Core.RunShelf.Clear(work);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(work);
        var lines = new List<string>();
        var notRun = new List<string>();
        var ran = 0;
        var added = new List<(string File, Finding F)>();
        var n = 0;
        // D429 (3): DESIGN.md's legacy values, as the fix's base has it (a fix that edits DESIGN.md doesn't excuse itself).
        var legacy = Legacy(checkout, gitPrefix, baseCommit);
        foreach (var file in files.Where(f => File.Exists(Path.Combine(worktree, f))))
        {
            var after = File.ReadAllText(Path.Combine(worktree, file));
            var before = Git.Run(checkout, "show", $"{baseCommit}:{gitPrefix}{file}") is { Ok: true } g ? g.Out : null;
            var ext = Path.GetExtension(file).ToLowerInvariant();
            foreach (var tool in NodeTools.Where(t => t.Extensions.Contains(ext)))
            {
                if (Up(checkout, file, d => tool.Configs.Any(c => File.Exists(Path.Combine(d, c)))) is not { } configDir) continue;
                // Prettier wired into eslint (plugin:prettier/...) reports through eslint already.
                if (tool.Name == "prettier" && Js.Contains(ext) && EslintRunsPrettier(checkout, file)) continue;
                if (Up(checkout, Path.GetRelativePath(checkout, configDir) + "/x", d => File.Exists(Path.Combine(d, "node_modules", ".bin", tool.Bin))) is not { } binDir)
                {
                    notRun.Add($"{tool.Name} for {file}: configured, but no node_modules/.bin/{tool.Bin} in the checkout (install the repo's packages)");
                    continue;
                }
                var bin = Path.Combine(binDir, "node_modules", ".bin", tool.Bin);
                var path = Path.Combine(checkout, file);
                var a = await Lint(tool.Name, bin, configDir, path, after, Path.Combine(work, $"{++n}"), runner, ct);
                if (a.Error is not null) { notRun.Add($"{tool.Name} for {file}: {a.Error}"); continue; }
                var b = before is null ? new Linted([], null) : await Lint(tool.Name, bin, configDir, path, before, Path.Combine(work, $"{++n}"), runner, ct);
                if (b.Error is not null) { notRun.Add($"{tool.Name} for {file} at the base: {b.Error}"); continue; }
                ran++;
                Compare(file, tool.Name, a.Findings, b.Findings, lines, added);
            }
            if (legacy.Count > 0 && (Css.Contains(ext) || Js.Contains(ext) || ext is ".sass" or ".html"))
            {
                ran++;
                Compare(file, "design", LegacyUses(after, legacy), before is null ? [] : LegacyUses(before, legacy), lines, added);
            }
            if (ext == ".cs" && Up(worktree, file, d => File.Exists(Path.Combine(d, ".editorconfig"))) is not null)
            {
                var a = await DotnetWhitespace(worktree, file, after, Path.Combine(work, $"{++n}"), runner, ct);
                if (a.Error is not null) { notRun.Add($"dotnet format whitespace for {file}: {a.Error}"); continue; }
                var b = before is null ? new Linted([], null) : await DotnetWhitespace(worktree, file, before, Path.Combine(work, $"{++n}"), runner, ct);
                if (b.Error is not null) { notRun.Add($"dotnet format whitespace for {file} at the base: {b.Error}"); continue; }
                // D481: the fix's own whitespace, in a file the base had clean, is put right by the repo's formatter, not a
                // fixer round: with nothing to fix at the base, the formatter can change only the fix's lines.
                if (format && a.Findings.Count > 0 && b.Findings.Count == 0
                    && await DotnetWhitespaceFix(worktree, file, after, Path.Combine(work, $"{++n}"), runner, ct) is { } fixedText)
                {
                    var again = await DotnetWhitespace(worktree, file, fixedText, Path.Combine(work, $"{++n}"), runner, ct);
                    if (again.Error is null && again.Findings.Count == 0)
                    {
                        File.WriteAllText(Path.Combine(worktree, file), fixedText);
                        lines.Add($"formatted by code (D481): {file}, {a.Findings.Count} whitespace problem(s) the fix added, put right by `dotnet format whitespace`");
                        a = again;
                    }
                }
                ran++;
                Compare(file, "dotnet-format", a.Findings, b.Findings, lines, added);
            }
        }
        var output = new StringBuilder();
        foreach (var l in lines) output.Append(l).Append('\n');
        foreach (var l in notRun) output.Append("not run: ").Append(l).Append('\n');
        if (ran == 0)
            return notRun.Count == 0
                ? new("skipped", "no linter the repo configures covers the changed files", output.ToString())
                : new("not-checked", $"the repo's linters couldn't run: {notRun[0]}", output.ToString());
        var tail = notRun.Count > 0 ? $"; {notRun.Count} not run" : "";
        var list = added.Select(x => new Added(x.File, x.F.Line, x.F.Tool, x.F.Rule, x.F.Message)).ToList();
        return added.Count == 0
            ? new("passed", $"{ran} linter run(s) on the changed files, no problem the fix added{tail}", output.ToString(), list)
            : new("failed", $"{added.Count} problem(s) the fix added: {added[0].File}:{added[0].F.Line} {added[0].F.Tool} {added[0].F.Rule}: {Short(added[0].F.Message)}{tail}", output.ToString(), list);
    }

    static void Compare(string file, string tool, List<Finding> after, List<Finding> before, List<string> lines, List<(string, Finding)> added)
    {
        var left = before.GroupBy(f => f.Key).ToDictionary(g => g.Key, g => g.Count());
        var fresh = 0;
        foreach (var f in after.OrderBy(f => f.Line))
        {
            if (left.TryGetValue(f.Key, out var c) && c > 0) { left[f.Key] = c - 1; lines.Add($"was there  {file}:{f.Line}  {f.Tool} {f.Rule}: {f.Message}"); continue; }
            fresh++;
            added.Add((file, f));
            lines.Add($"ADDED      {file}:{f.Line}  {f.Tool} {f.Rule}: {f.Message}");
        }
        if (after.Count == 0) lines.Add($"clean      {file}  {tool}");
        else if (fresh == 0) lines.Add($"no new     {file}  {tool} ({after.Count} old)");
    }

    sealed record Linted(List<Finding> Findings, string? Error);

    static async Task<Linted> Lint(string tool, string bin, string cwd, string path, string text, string dir, ICommandRunner runner, CancellationToken ct)
    {
        Directory.CreateDirectory(dir);
        var input = Path.Combine(dir, "input");
        var report = Path.Combine(dir, "report");
        File.WriteAllText(input, text);
        var command = tool switch
        {
            "eslint" => $"{Q(bin)} --stdin --stdin-filename {Q(path)} --format json --output-file {Q(report)} < {Q(input)}",
            "stylelint" => $"{Q(bin)} --stdin-filename {Q(path)} --formatter json --output-file {Q(report)} < {Q(input)}",
            _ => $"{Q(bin)} --stdin-filepath {Q(path)} < {Q(input)} > {Q(report)}",
        };
        var r = await runner.RunAsync(command, cwd, Timeout, null, ct);
        if (r.TimedOut) return new([], "timed out");
        if (!File.Exists(report) || (tool != "prettier" && new FileInfo(report).Length == 0))
            return new([], $"gave no report (exit {r.ExitCode}): {Short(r.Output.Trim())}");
        var body = File.ReadAllText(report);
        if (tool == "prettier")
        {
            if (r.ExitCode != 0) return new([], $"exit {r.ExitCode}: {Short(r.Output.Trim())}");
            return new(body == text ? [] : [new("prettier", "format", "not formatted as prettier formats it", 1)], null);
        }
        try
        {
            var findings = new List<Finding>();
            foreach (var entry in JsonNode.Parse(body)!.AsArray().OfType<JsonObject>())
                if (tool == "eslint")
                {
                    foreach (var m in entry["messages"]!.AsArray().OfType<JsonObject>())
                        if ((int?)m["severity"] == 2)
                            findings.Add(new("eslint", (string?)m["ruleId"] ?? "parse", (string?)m["message"] ?? "", (int?)m["line"] ?? 0));
                }
                else
                    foreach (var w in entry["warnings"]!.AsArray().OfType<JsonObject>())
                        if ((string?)w["severity"] == "error")
                            findings.Add(new("stylelint", (string?)w["rule"] ?? "", (string?)w["text"] ?? "", (int?)w["line"] ?? 0));
            return new(findings, null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException)
        {
            return new([], $"its report isn't the JSON it should be: {Short(body)}");
        }
    }

    /// <summary>The file alone in a scratch folder with the worktree's <c>.editorconfig</c> files along its path, so the run
    /// sees only it and its base text gets the same rules.</summary>
    /// <summary>D481: <c>dotnet format whitespace</c> run to fix, on the same kind of mirror; the fixed text, or null.</summary>
    static async Task<string?> DotnetWhitespaceFix(string worktree, string file, string text, string dir, ICommandRunner runner, CancellationToken ct)
    {
        var mirror = Mirror(worktree, file, text, dir);
        var r = await runner.RunAsync($"dotnet format whitespace {Q(mirror)} --folder --include {Q(file)}", dir, Timeout, null, ct);
        if (r.TimedOut || r.ExitCode != 0) return null;
        var path = Path.Combine(mirror, file);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    static string Mirror(string worktree, string file, string text, string dir)
    {
        var mirror = Path.Combine(dir, "src");
        var target = Path.Combine(mirror, file);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, text);
        var folder = Path.GetDirectoryName(file) ?? "";
        while (true)
        {
            var ec = Path.Combine(worktree, folder, ".editorconfig");
            if (File.Exists(ec)) File.Copy(ec, Path.Combine(mirror, folder, ".editorconfig"), overwrite: true);
            if (folder.Length == 0) break;
            folder = Path.GetDirectoryName(folder) ?? "";
        }
        return mirror;
    }

    static async Task<Linted> DotnetWhitespace(string worktree, string file, string text, string dir, ICommandRunner runner, CancellationToken ct)
    {
        var mirror = Mirror(worktree, file, text, dir);
        var reports = Path.Combine(dir, "report");
        var r = await runner.RunAsync($"dotnet format whitespace {Q(mirror)} --folder --verify-no-changes --include {Q(file)} --report {Q(reports)}", dir, Timeout, null, ct);
        if (r.TimedOut) return new([], "timed out");
        var report = Path.Combine(reports, "format-report.json");
        if (!File.Exists(report)) return new([], $"gave no report (exit {r.ExitCode}): {Short(r.Output.Trim())}");
        try
        {
            var findings = new List<Finding>();
            foreach (var entry in JsonNode.Parse(File.ReadAllText(report))!.AsArray().OfType<JsonObject>())
                foreach (var c in entry["FileChanges"]?.AsArray().OfType<JsonObject>() ?? [])
                    findings.Add(new("dotnet-format", (string?)c["DiagnosticId"] ?? "", (string?)c["FormatDescription"] ?? "", (int?)c["LineNumber"] ?? 0));
            return new(findings, null);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or NullReferenceException)
        {
            return new([], "its report isn't the JSON it should be");
        }
    }

    /// <summary>DESIGN.md's <c>legacy</c> list at the base commit, normalised; empty without one.</summary>
    static List<string> Legacy(string checkout, string gitPrefix, string baseCommit)
    {
        var r = Git.Run(checkout, "show", $"{baseCommit}:{gitPrefix}{Design.DesignDoc.FileName}");
        if (!r.Ok) return [];
        var dir = Path.Combine(Path.GetTempPath(), "stangent-design-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, Design.DesignDoc.FileName), r.Out);
            return Design.DesignDoc.Load(dir)?.Front.Legacy.Select(Design.DesignDoc.Normal).Where(v => v.Length > 0).Distinct().ToList() ?? [];
        }
        catch (Stangent.Core.StangentException) { return []; }
        finally { try { Directory.Delete(dir, recursive: true); } catch (IOException) { } }
    }

    /// <summary>Each use of a legacy value in a file's text, as a finding on its line (a value inside a longer one doesn't count).</summary>
    static List<Finding> LegacyUses(string text, List<string> legacy)
    {
        var found = new List<Finding>();
        var lines = text.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = System.Text.RegularExpressions.Regex.Replace(lines[i].ToLowerInvariant(), @"\s+", " ");
            foreach (var v in legacy)
                foreach (System.Text.RegularExpressions.Match _ in System.Text.RegularExpressions.Regex.Matches(line, $@"(?<![\w.#-]){System.Text.RegularExpressions.Regex.Escape(v)}(?![\w])"))
                    found.Add(new("design", "legacy", $"`{v}` is a legacy value in DESIGN.md: use a token", i + 1));
        }
        return found;
    }

    /// <summary>The nearest folder from <paramref name="file"/>'s up to <paramref name="root"/> that <paramref name="has"/>.</summary>
    static string? Up(string root, string file, Func<string, bool> has)
    {
        var dir = Path.GetDirectoryName(Path.Combine(root, file));
        var top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        while (dir is not null && Path.GetFullPath(dir).StartsWith(top, StringComparison.Ordinal))
        {
            if (has(dir)) return dir;
            if (Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) == top) break;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    static bool EslintRunsPrettier(string checkout, string file) =>
        Up(checkout, file, d => NodeTools[0].Configs.Any(c => File.Exists(Path.Combine(d, c)))) is { } dir
        && NodeTools[0].Configs.Select(c => Path.Combine(dir, c)).Where(File.Exists).Any(p => File.ReadAllText(p).Contains("prettier", StringComparison.Ordinal));

    static string Q(string s) => "'" + s.Replace("'", "'\\''") + "'";

    static string Short(string s) => s.Length <= 160 ? s : s[..157] + "…";
}
