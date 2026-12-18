using System.Diagnostics;
using Stangent.Core;

namespace Stangent.Spec.Fsd;

/// <summary>D812, D813: the code the FSD is compared with is prod's. <paramref name="Ref"/> is the branch prod was read from
/// (<c>origin/main</c>, else <c>main</c>), or null when the project has no prod branch yet and the checked-out commit stands in.</summary>
public sealed record ProdCode(string Commit, string? Ref, string Branch)
{
    /// <summary>Stangent's own files: rulings, maps and settings change on any branch and never make the code differ (D812).</summary>
    static readonly string[] Own = ["specs", ".stangent", "stangent.yaml"];

    /// <summary>For a person: "prod: origin/main at 1a2b3c4", or that there is no prod branch yet.</summary>
    public string Shown => Ref is null
        ? $"the checked-out code{(Commit.Length >= 7 ? $" at {Commit[..7]}" : "")} (no prod branch '{Branch}' here yet)"
        : $"prod: {Ref} at {(Commit.Length >= 7 ? Commit[..7] : Commit)}";

    /// <summary>Prod's commit: <c>origin/&lt;release.prod&gt;</c> when it exists, else the local branch, else HEAD with no ref
    /// (until D810's pipeline step names the deployed commit).</summary>
    public static ProdCode Find(StangentRepo repo)
    {
        var branch = repo.Config.Release.Prod;
        // D816: the branch as last fetched (the push webhook and the dashboard's start fetch it), else the local one.
        if (Environments.RefOf(repo.Root, branch) is { } r && Resolve(repo.Root, r) is { } sha) return new ProdCode(sha, r, branch);
        return new ProdCode(Stangent.Graph.Git.Head(repo.Root), null, branch);
    }

    /// <summary>The commit a "has the code changed since?" check compares with (D813): prod's, or null for the working files
    /// when there is no prod branch or prod is what is checked out (then uncommitted edits count, as before).</summary>
    public static string? Against(StangentRepo repo) =>
        Find(repo) is { Ref: not null } prod && prod.Commit != Stangent.Graph.Git.Head(repo.Root) ? prod.Commit : null;

    /// <summary>Prod's code, refused unless the code on disk is prod's: an agent reads the folder it runs in, so what it reads
    /// must be what prod runs (D813). HEAD's files under specs/, .stangent/ and stangent.yaml don't count.</summary>
    public static ProdCode Require(StangentRepo repo, string command)
    {
        var prod = Find(repo);
        if (prod.Ref is null || Differs(repo.Root, prod.Commit) is not { Count: > 0 } files) return prod;
        var shown = files.Take(5).Select(f => $"  {f}").ToList();
        if (files.Count > 5) shown.Add($"  … and {files.Count - 5} more");
        throw new StangentException("not_prod",
            $"`{command}` compares the FSD with prod's code (D812), and the code here isn't prod's ({prod.Ref} at {prod.Commit[..7]}): "
            + $"{files.Count} committed file{(files.Count == 1 ? "" : "s")} outside specs/ and .stangent/ differ{(files.Count == 1 ? "s" : "")}. Run it where prod is checked out "
            + $"(`git fetch && git switch --detach {prod.Ref}`), or commit only rulings and FSD changes on this branch.",
            ExitCodes.Failed, shown);
    }

    /// <summary>The files outside Stangent's own that differ between <paramref name="commit"/> and HEAD. Uncommitted and untracked
    /// files aren't counted: a finding citing one is refused by its own check (the cited file must be in the recorded commit,
    /// FsdReview.FindingChecker), as before D813. Null when git can't tell.</summary>
    public static IReadOnlyList<string>? Differs(string root, string commit)
    {
        if (commit.Length == 0) return null;
        if (Git(root, ["diff", "--name-only", "-z", "--relative", commit, "HEAD", "--", ".", .. Own.Select(o => $":(exclude){o}")]) is not { } changed) return null;
        return [.. changed.Split('\0', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)];
    }

    static string? Resolve(string root, string rev) =>
        Git(root, ["rev-parse", "--verify", "--quiet", $"{rev}^{{commit}}"])?.Trim() is { Length: >= 40 } sha ? sha : null;

    /// <summary>git with each argument passed as is (a pathspec with brackets stays one argument). Null unless it exits 0.</summary>
    static string? Git(string root, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode == 0 ? output.Result : null;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }
}
