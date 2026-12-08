using System.Diagnostics;
using System.Text.RegularExpressions;
using Stangent.Core;

namespace Stangent.Tickets.Release;

/// <summary>One commit as a release reads it: its id, parents, subject and whole message.</summary>
public sealed record ReleaseCommit(string Sha, IReadOnlyList<string> Parents, string Subject, string Message)
{
    public string Short => Sha[..Math.Min(10, Sha.Length)];
    public bool IsMerge => Parents.Count > 1;
}

/// <summary>
/// The git reads layer 1 makes (D615, D621), all read-only, run in the stangent root so paths come back relative to it
/// (<c>--relative</c>). Nothing here writes to the repo.
/// </summary>
public static partial class ReleaseGit
{
    /// <summary>Runs git with <paramref name="args"/> (one argument each, never split), optional stdin; null when git fails.</summary>
    public static string? Run(string root, IEnumerable<string> args, string? input = null, IReadOnlyDictionary<string, string>? env = null)
    {
        try
        {
            var psi = new ProcessStartInfo("git")
            {
                WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = input is not null,
                UseShellExecute = false,
            };
            foreach (var (k, v) in env ?? new Dictionary<string, string>()) psi.Environment[k] = v;
            psi.ArgumentList.Add("-c");
            psi.ArgumentList.Add("core.quotePath=false");
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var process = Process.Start(psi)!;
            // stdin is written on its own task so a large output can't deadlock against a large input.
            var writer = input is null ? Task.CompletedTask : Task.Run(() =>
            {
                process.StandardInput.Write(input);
                process.StandardInput.Close();
            });
            var stderr = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEnd();
            writer.Wait();
            process.WaitForExit();
            _ = stderr.Result;
            return process.ExitCode == 0 ? output : null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>Runs git and returns its exit code, output and errors, for the steps that write (layer 2's cherry-picks):
    /// a failure there is read, not just refused.</summary>
    public static (int Code, string Out, string Err) Exec(string root, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("core.quotePath=false");
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var process = Process.Start(psi)!;
        var stderr = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output, stderr.Result);
    }

    public static string RunOrFail(string root, params string[] args) => Run(root, args)
        ?? throw new StangentException("git_failed", $"git {string.Join(' ', args)} failed in {root}.", ExitCodes.Failed);

    /// <summary>The commit a ref names, or a usage error naming the option it came from.</summary>
    public static string Resolve(string root, string reference, string option)
    {
        if (reference.Length == 0 || reference.StartsWith('-') || reference.Any(char.IsWhiteSpace)
            || Run(root, ["rev-parse", "--verify", "--quiet", reference + "^{commit}"])?.Trim() is not { Length: >= 40 } sha)
            throw new StangentException("usage", $"{option} '{reference}' isn't a branch or commit in this repo.", ExitCodes.Usage);
        return sha;
    }

    /// <summary>Every commit reachable from <paramref name="head"/> and not from <paramref name="upstream"/>, merges included,
    /// with parents and whole message.</summary>
    public static Dictionary<string, ReleaseCommit> Commits(string root, string upstream, string head)
    {
        var text = RunOrFail(root, "log", "--format=%H%x1f%P%x1f%s%x1f%B%x1e", $"{upstream}..{head}");
        var result = new Dictionary<string, ReleaseCommit>(StringComparer.Ordinal);
        foreach (var record in text.Split('\x1e'))
        {
            var parts = record.TrimStart('\n').Split('\x1f');
            if (parts.Length < 4 || parts[0].Length < 40) continue;
            result[parts[0]] = new ReleaseCommit(parts[0], parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries), parts[2], parts[3].TrimEnd());
        }
        return result;
    }

    /// <summary>
    /// The non-merge commits on one side of <c>target...source</c> in that branch's order (oldest first, parents before
    /// children), each with whether the other side holds the same change under another id (<c>--cherry-mark</c>, patch ids).
    /// </summary>
    public static List<(string Sha, bool Equivalent)> OneSide(string root, string target, string source, bool right)
    {
        var text = RunOrFail(root, "rev-list", "--cherry-mark", "--no-merges", "--topo-order", "--reverse",
            right ? "--right-only" : "--left-only", $"{target}...{source}");
        return [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => (l[1..].Trim(), l[0] == '='))];
    }

    /// <summary>Stable patch ids of the non-merge commits in <paramref name="range"/>: patch id → commits.</summary>
    public static Dictionary<string, List<string>> PatchIds(string root, string range)
    {
        var log = Run(root, ["log", "--no-merges", "-p", "--no-color", "--no-ext-diff", "--format=commit %H", range]) ?? "";
        var ids = Run(root, ["patch-id", "--stable"], log) ?? "";
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var line in ids.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(' ');
            if (parts.Length != 2) continue;
            if (!result.TryGetValue(parts[0], out var list)) result[parts[0]] = list = [];
            list.Add(parts[1]);
        }
        return result;
    }

    /// <summary>The non-merge commits a merge brought: reachable from it, not from its first parent.</summary>
    public static List<string> Brought(string root, string merge) =>
        [.. RunOrFail(root, "rev-list", "--no-merges", $"{merge}^1..{merge}").Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>A change: files each commit added, changed or removed, relative to the stangent root.</summary>
    public sealed record FileChange(string Status, string Path);

    /// <summary>The files each non-merge commit in <paramref name="range"/> touched, relative to the stangent root (files
    /// outside it are left out).</summary>
    public static Dictionary<string, List<FileChange>> Files(string root, string range)
    {
        var text = RunOrFail(root, "log", "--no-merges", "--relative", "--no-renames", "--name-status", "--format=commit %H", range);
        var result = new Dictionary<string, List<FileChange>>(StringComparer.Ordinal);
        List<FileChange>? current = null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("commit ", StringComparison.Ordinal)) result[line[7..].Trim()] = current = [];
            else if (current is not null && line.Split('\t') is { Length: >= 2 } parts) current.Add(new FileChange(parts[0][..1], parts[^1].Normalize()));
        }
        return result;
    }

    /// <summary>The lines a commit adds, by file (relative to the stangent root).</summary>
    public static Dictionary<string, List<string>> AddedLines(string root, string commit)
    {
        var text = Run(root, ["show", "--relative", "--no-renames", "--no-color", "--no-ext-diff", "-U0", "--format=", commit]) ?? "";
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("+++ ", StringComparison.Ordinal))
                current = line == "+++ /dev/null" ? null : result.TryGetValue(Path2(line), out var have) ? have : result[Path2(line)] = [];
            else if (current is not null && line.StartsWith('+')) current.Add(line[1..]);
        }
        return result;

        static string Path2(string line) => (line[4..].StartsWith("b/", StringComparison.Ordinal) ? line[6..] : line[4..]).Normalize();
    }

    /// <summary>Which commit last changed each line of <paramref name="file"/> at <paramref name="at"/>, whitespace changes
    /// ignored (<c>git blame -w</c>); index 0 is line 1. Null when the file isn't there.</summary>
    public static string[]? Blame(string root, string at, string file)
    {
        var text = Run(root, ["blame", "-w", "--porcelain", at, "--", file]);
        if (text is null) return null;
        var lines = new List<string>();
        foreach (var line in text.Split('\n'))
            if (BlameHeader().Match(line) is { Success: true } m)
            {
                var final = int.Parse(m.Groups[2].Value);
                while (lines.Count < final) lines.Add("");
                lines[final - 1] = m.Groups[1].Value;
            }
        return [.. lines];
    }

    [GeneratedRegex(@"^([0-9a-f]{40}) \d+ (\d+)(?: \d+)?$")]
    private static partial Regex BlameHeader();

    /// <summary>Whether a merge holds changes of its own, beyond what either side brought (a conflict fixed in it):
    /// <c>git diff-tree --cc</c> shows only such hunks.</summary>
    public static bool HasOwnChanges(string root, string merge) =>
        (Run(root, ["diff-tree", "--cc", "--no-color", "--relative", "--format=", merge]) ?? "").Contains("\n@@@", StringComparison.Ordinal);

    /// <summary>A file's text at a commit, or null when it isn't there.</summary>
    public static string? Show(string root, string at, string file) => Run(root, ["show", $"{at}:./{file}"]);

    /// <summary>The newest commit reachable from <paramref name="at"/> whose message names <paramref name="key"/>.</summary>
    public static ReleaseCommit? Find(string root, string at, string key)
    {
        var text = Run(root, ["log", "-1", "-i", "-E", $"--grep=(^|[^A-Za-z0-9]){Regex.Escape(key)}([^0-9]|$)", "--format=%H%x1f%P%x1f%s", at]);
        var parts = text?.Trim().Split('\x1f');
        return parts is { Length: 3 } && parts[0].Length >= 40 ? new ReleaseCommit(parts[0], parts[1].Split(' ', StringSplitOptions.RemoveEmptyEntries), parts[2], parts[2]) : null;
    }
}
