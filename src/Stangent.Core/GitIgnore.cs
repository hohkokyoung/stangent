using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Stangent.Core;

/// <summary>The .gitignore lines <c>stangent init</c> writes (D690) and the files git already tracks that they would ignore.</summary>
public static class GitIgnore
{
    /// <summary><c>.stangent/*</c>, then the store let back in: <c>!.stangent/store/</c> by default. A store deeper inside
    /// (<c>.stangent/a/b</c>) gets each folder on the way let in and its other files ignored; a store outside <c>.stangent/</c>
    /// needs no line.</summary>
    public static IReadOnlyList<string> LinesFor(string root, string storeRoot)
    {
        var rel = Path.GetRelativePath(root, storeRoot).Replace('\\', '/').TrimEnd('/');
        if (rel == ".stangent")
            throw new StangentException("store_root_conflict",
                "store.root can't be .stangent itself: everything directly under .stangent/ is run data and git-ignored (D690). Use .stangent/store.",
                ExitCodes.Usage);
        var lines = new List<string> { ".stangent/*" };
        if (!rel.StartsWith(".stangent/", StringComparison.Ordinal)) return lines;
        var parts = rel.Split('/');
        var path = parts[0];
        for (var i = 1; i < parts.Length; i++)
        {
            path += "/" + parts[i];
            lines.Add($"!{path}/");
            if (i < parts.Length - 1) lines.Add($"{path}/*");
        }
        return lines;
    }

    /// <summary>Appends the lines the file lacks, under one comment. Lines already there (old per-folder ones too) stay.</summary>
    public static void Add(string path, IReadOnlyList<string> lines)
    {
        var existing = File.Exists(path) ? File.ReadAllLines(path) : [];
        var missing = lines.Where(l => !existing.Contains(l)).ToList();
        if (missing.Count == 0) return;
        var prefix = existing.Length > 0 && !File.ReadAllText(path).EndsWith('\n') ? "\n" : "";
        File.AppendAllText(path, prefix + string.Join("\n", ["# stangent: run and derived data; only the store is committed (D690)", .. missing]) + "\n");
    }

    /// <summary>What <c>init</c> and <c>status</c> say (D690): the lines the .gitignore lacks; whether git ignores the store
    /// anyway (an older <c>.stangent/</c> line stops git letting anything inside back in), with the line that does it; files
    /// under <c>.stangent/</c> git already tracks, and the command that stops tracking them. A person runs it; Stangent never
    /// removes anything from git.</summary>
    public static JsonObject Status(StangentRepo repo)
    {
        var path = Path.Combine(repo.Root, ".gitignore");
        var existing = File.Exists(path) ? File.ReadAllLines(path) : [];
        var result = new JsonObject
        {
            ["linesMissing"] = new JsonArray([.. repo.GitIgnoreLines.Where(l => !existing.Contains(l)).Select(l => (JsonNode)l)]),
        };
        var storeRel = Path.GetRelativePath(repo.Root, repo.StoreRoot).Replace('\\', '/').TrimEnd('/');
        if (storeRel.StartsWith(".stangent/", StringComparison.Ordinal)
            && Run(repo.Root, ["check-ignore", "-v", "--no-index", storeRel + "/probe.json"], [0, 1]) is { } why && why.Length > 0
            // Some git versions also name a `!` line that let the path back in; that one keeps the store, not ignores it.
            && !why.Split('\t')[0].Split(':', 3)[^1].StartsWith('!'))
        {
            var source = why.Split('\t')[0];
            result["storeIgnored"] = source;
            result["storeNote"] = $"git ignores the store ({storeRel}) because of {source}; a line that ignores .stangent/ as a whole stops git letting the store back in. Replace it with the lines stangent init writes.";
        }
        var tracked = TrackedButIgnored(repo.Root);
        result["tracked"] = tracked is null ? null : new JsonArray([.. tracked.Select(t => (JsonNode)t)]);
        if (tracked is { Count: > 0 })
        {
            // One path per folder under .stangent/, except a folder the store sits inside: its files one by one, so the store stays.
            var store = storeRel + "/";
            var paths = tracked.Select(t => string.Join('/', t.Split('/').Take(2)) is var f && !store.StartsWith(f + "/", StringComparison.Ordinal) ? f : t)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
            result["fix"] = "git rm -r --cached -- " + string.Join(' ', paths.Select(Quote));
            result["note"] = $"{tracked.Count} file(s) under .stangent/ are in git but are run data; the command above stops tracking them (the files stay on disk). Stangent doesn't run it.";
        }
        return result;
    }

    /// <summary>A path for a POSIX shell: in single quotes, a quote inside written <c>'\''</c>.</summary>
    public static string Quote(string path) => "'" + path.Replace("'", "'\\''") + "'";

    /// <summary>Files under <c>.stangent/</c> git tracks although the .gitignore ignores them (a .gitignore never untracks);
    /// null when git can't be asked (not a repo, no git).</summary>
    public static IReadOnlyList<string>? TrackedButIgnored(string root)
    {
        var output = Run(root, ["ls-files", "-z", "-c", "-i", "--exclude-standard", "--", ".stangent"], [0]);
        return output?.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    static string? Run(string root, string[] args, int[] okCodes)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var process = Process.Start(psi)!;
            process.ErrorDataReceived += (_, _) => { };
            process.BeginErrorReadLine();
            var output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return okCodes.Contains(process.ExitCode) ? output : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
