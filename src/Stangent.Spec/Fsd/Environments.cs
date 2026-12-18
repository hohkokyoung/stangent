using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;

namespace Stangent.Spec.Fsd;

/// <summary>One environment and its branch (D816). <paramref name="Ref"/> is where it was read (<c>origin/uat</c>, else <c>uat</c>), or
/// null when the repo has no such branch.</summary>
public sealed record EnvBranch(string Name, string Branch, string? Ref);

/// <summary>
/// D812, D816: where a change is. Each environment is a branch; a commit is in it once the branch holds it, deployed or not
/// (the owner: "if a change is prod branch, not necessarily deployed, we can clear already"). Prod is <c>release.prod</c>, read
/// last. A ticket's change is found by its key in commit messages, as releases find it (D615), so a commit copied onto a
/// release branch counts where its copy is. GitHub's push webhook (<c>GitHubWebhook</c>) fetches a branch as it moves; the
/// dashboard fetches them all when it starts, so a missed message is caught up.
/// </summary>
public static class Environments
{
    /// <summary>The environments in order, prod last, each with where its branch was found.</summary>
    public static IReadOnlyList<EnvBranch> Of(StangentRepo repo)
    {
        var list = repo.Config.Release.Environments.Select(e => (e.Key, e.Value)).Append(("prod", repo.Config.Release.Prod));
        return [.. list.Select(e => new EnvBranch(e.Item1, e.Item2, RefOf(repo.Root, e.Item2)))];
    }

    /// <summary><c>origin/&lt;branch&gt;</c> when it exists, else the local branch, else null.</summary>
    public static string? RefOf(string root, string branch) =>
        new[] { $"origin/{branch}", branch }.FirstOrDefault(r => Git(root, ["rev-parse", "--verify", "--quiet", $"refs/{(r.StartsWith("origin/", StringComparison.Ordinal) ? "remotes/" : "heads/")}{r}^{{commit}}"]) is not null);

    /// <summary>For each environment whose branch is here: whether a commit on it names <paramref name="key"/> (<c>PROJ-12</c>), and
    /// the newest such commit. Environments with no branch here are left out; none at all gives an empty list.</summary>
    public static JsonArray Where(string root, IReadOnlyList<EnvBranch> envs, string key)
    {
        var pattern = $"(^|[^A-Za-z0-9]){Regex.Escape(key)}([^0-9]|$)";
        var result = new JsonArray();
        foreach (var env in envs.Where(e => e.Ref is not null))
        {
            var sha = Git(root, ["log", env.Ref!, "-E", "-i", $"--grep={pattern}", "-n", "1", "--format=%H"])?.Trim();
            result.Add((JsonNode)new JsonObject
            {
                ["env"] = env.Name, ["branch"] = env.Ref, ["on"] = sha is { Length: > 0 }, ["commit"] = sha is { Length: > 0 } ? sha : null,
            });
        }
        return result;
    }

    /// <summary>Fetches each branch from <c>origin</c> into <c>origin/&lt;branch&gt;</c>, one at a time so a branch the remote lacks
    /// doesn't stop the others; never asks for a password. Returns the branches fetched.</summary>
    public static List<string> Fetch(string root, IEnumerable<string> branches)
    {
        var fetched = new List<string>();
        if (Git(root, ["remote", "get-url", "origin"]) is null) return fetched;
        foreach (var b in branches.Distinct(StringComparer.Ordinal))
            if (Git(root, ["fetch", "--quiet", "--no-tags", "origin", $"+refs/heads/{b}:refs/remotes/origin/{b}"], TimeSpan.FromSeconds(60)) is not null)
                fetched.Add(b);
        return fetched;
    }

    static string? Git(string root, IEnumerable<string> args, TimeSpan? timeout = null)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var a in args) psi.ArgumentList.Add(a);
        try
        {
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEndAsync();
            var error = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(timeout ?? TimeSpan.FromSeconds(30)))
            {
                try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                return null;
            }
            p.WaitForExit();
            _ = error.Result;
            return p.ExitCode == 0 ? output.Result : null;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }
}
