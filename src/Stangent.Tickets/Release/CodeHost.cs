using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Tickets.Ci;
using Stangent.Tickets.Review;

namespace Stangent.Tickets.Release;

/// <summary>An MR as the code host reports it. <c>State</c> is <c>open</c>, <c>merged</c> or <c>closed</c> (closed unmerged).</summary>
public sealed record MergeRequestInfo(int Number, string Url, string State, string Head, string? HeadSha, string Base, string Title, string Body,
    string? OpenedAt, string? MergedAt, string? MergedBy, string? MergeCommit);

/// <summary>One check on a commit: its name, <c>passed</c>, <c>failed</c> or <c>running</c>, its link and when it ended.</summary>
public sealed record CommitCheck(string Name, string Result, string? Url, string? At);

/// <summary>The checks on a commit combined (D623): <c>passed</c>, <c>failed</c>, <c>running</c>, or <c>unknown</c> when none.</summary>
public sealed record CheckResult(string Result, string? At, string? Url, IReadOnlyList<CommitCheck> Checks);

/// <summary>
/// Contract <c>code-host</c> v1 (D613, D637 (1), D643): what Phase 7b asks of GitHub and GitLab. Pushing is git's and the
/// same on every host (<see cref="CodeHosts.Push"/>); everything else goes through this.
/// </summary>
public interface ICodeHost
{
    /// <summary><c>github</c> or <c>gitlab</c>.</summary>
    string Name { get; }
    /// <summary><c>owner/name</c>.</summary>
    string Repo { get; }
    string DefaultBranch();
    /// <summary>The MR from <paramref name="head"/> into <paramref name="target"/> whose description holds Stangent's hidden key
    /// for them: an open one first, else the newest merged, else the newest closed; null when there is none.</summary>
    MergeRequestInfo? Find(string head, string target);
    MergeRequestInfo Open(string head, string target, string title, string body);
    /// <summary>A new title and description; <paramref name="reopen"/> reopens a closed one.</summary>
    MergeRequestInfo Edit(int number, string title, string body, bool reopen);
    MergeRequestInfo Read(int number);
    IReadOnlyList<string> Commits(int number);
    /// <summary>The MRs merged into <paramref name="into"/> since <paramref name="since"/>, each with the commits it brought (its
    /// merge commit too, for a squash), for the plan's third place to find a key (D615 (1)). Only MRs whose title or branch
    /// looks like it names a ticket have their commits read.</summary>
    IReadOnlyList<ReleasePlan.MergeRequest> Merged(string into, DateTimeOffset since);
    /// <summary>The checks on a commit (D623): those named, else every one but Stangent's own <c>release-status</c> job. Where the
    /// host can tell, only those run for <paramref name="target"/>, the branch the MR merged into (D643 (3)): a fast-forward merge's
    /// commit also carries the release branch's own jobs.</summary>
    CheckResult Checks(string sha, string target, IReadOnlyList<string> names);
}

/// <summary>What every host shares: the hidden key, opening or editing the one MR, and pushing.</summary>
public static partial class CodeHosts
{
    /// <summary>The hidden key in an MR's description (D637 (2)): one MR per head and target, never two.</summary>
    public static string Marker(string head, string target) => $"<!-- stangent-release: {head} -> {target} -->";

    /// <summary>An MR's description with its hidden key at the end.</summary>
    public static string Body(string head, string target, string body) => body.TrimEnd() + "\n\n" + Marker(head, target) + "\n";

    /// <summary>A merged MR is refused: the release went out, and a new MR would be a second.</summary>
    public static void RefuseMerged(MergeRequestInfo? found, string head, string target)
    {
        if (found?.State == "merged")
            throw new StangentException("already_merged", $"{head}'s MR into {target} (!{found.Number}) was merged{(found.MergedBy is { } by ? $" by {by}" : "")}: " +
                "it went out, so Stangent won't push to it or open a second. Read the deploy with `stangent release status`.", ExitCodes.Usage);
    }

    /// <summary>
    /// D618, D637 (1): pushes <paramref name="sha"/> to <paramref name="branch"/> on <c>origin</c>, only a <c>release/…</c> branch or
    /// the records branch, with a lease: the remote must be at <paramref name="expected"/> (absent when null), so a push Stangent
    /// didn't make is never overwritten.
    /// </summary>
    public static void Push(string root, string sha, string branch, string? expected)
    {
        if (!branch.StartsWith("release/", StringComparison.Ordinal) && branch != ReleaseRecords.Branch)
            throw new StangentException("push_refused", $"Stangent pushes only release/… branches and {ReleaseRecords.Branch} (D618), not {branch}.", ExitCodes.Usage);
        var r = ReleaseGit.Exec(root, ["push", "-q", $"--force-with-lease=refs/heads/{branch}:{expected ?? ""}", "origin", $"{sha}:refs/heads/{branch}"]);
        if (r.Code == 0) return;
        if (r.Err.Contains("stale info", StringComparison.Ordinal) || r.Err.Contains("rejected", StringComparison.Ordinal))
            throw new StangentException("push_refused", $"{branch} on origin isn't where Stangent last left it ({(expected is null ? "absent" : ReleaseBuild.Short(expected))}): " +
                "someone else pushed to it. Nothing was overwritten; look at what they pushed, then build the release again on another branch.", ExitCodes.Failed);
        throw new StangentException("git_failed", $"git push of {branch} failed: {r.Err.Trim()}", ExitCodes.Failed);
    }

    /// <summary>Where <paramref name="branch"/> is on <c>origin</c> now, or null when it isn't there.</summary>
    public static string? RemoteHead(string root, string branch)
    {
        var line = ReleaseGit.Run(root, ["ls-remote", "origin", "refs/heads/" + branch])?.Trim();
        return string.IsNullOrEmpty(line) ? null : line.Split('\t')[0];
    }

    /// <summary>Which host a project is on (D643 (2)): <c>Kind</c> <c>github</c> or <c>gitlab</c>, the server's <c>Host</c> name and the
    /// project's <c>Repo</c> path (<c>owner/name</c>, or deeper on GitLab).</summary>
    public sealed record Picked(string Kind, string Host, string Repo);

    /// <summary>
    /// D643 (2): the code host from <c>adapters.codeHost</c> in stangent.yaml when set, else from the <c>origin</c> remote's address:
    /// github.com is GitHub; gitlab.com, or a server whose name says gitlab, is GitLab; a team's own GitLab under another name
    /// sets <c>codeHost: gitlab</c>. In a GitHub job, <c>GITHUB_REPOSITORY</c> names the repo. Anything else is refused,
    /// naming the setting. A sign-in written into the address (<c>https://user:token@…</c>) is never kept.
    /// </summary>
    public static Picked Pick(string? setting, string? origin, string? githubRepository)
    {
        var kind = setting?.Trim().ToLowerInvariant();
        if (kind is not (null or "" or "github" or "gitlab"))
            throw new StangentException("unknown_code_host", $"adapters.codeHost is `{setting}`: Stangent's releases work on `github` or `gitlab`.", ExitCodes.Usage);
        var at = Address(origin ?? "");
        if (kind == "github") return new Picked("github", "github.com", PrSlug(origin, githubRepository));
        if (at is { } a)
        {
            if (kind == "gitlab" || a.Host == "gitlab.com" || a.Host.Contains("gitlab", StringComparison.OrdinalIgnoreCase)) return new Picked("gitlab", a.Host, a.Path);
            if (a.Host == "github.com") return new Picked("github", a.Host, githubRepository is { Length: > 0 } env ? env : a.Path);
        }
        if (kind != "gitlab" && githubRepository is { Length: > 0 }) return new Picked("github", "github.com", githubRepository);
        if (kind == "gitlab")
            throw new StangentException("unknown_code_host",
                $"adapters.codeHost is gitlab, but the `origin` remote ({(string.IsNullOrEmpty(origin) ? "none" : Clean(origin))}) names no server glab can sign in to " +
                "(an ssh alias, or a local path). Point origin at the server's own address: `https://gitlab.example.com/team/shop.git` or `git@gitlab.example.com:team/shop.git`.",
                ExitCodes.Usage);
        throw new StangentException("unknown_code_host",
            $"Can't tell where this project's merge requests live: the `origin` remote ({(string.IsNullOrEmpty(origin) ? "none" : Clean(origin))}) is neither on " +
            "github.com nor on a server named gitlab. A team's own GitLab under another name: write `adapters: { codeHost: gitlab }` in stangent.yaml.",
            ExitCodes.Usage);
    }

    static string PrSlug(string? origin, string? githubRepository) =>
        githubRepository is { Length: > 0 } env ? env : Address(origin ?? "") is { } a ? a.Path
            : throw new StangentException("unknown_code_host", "adapters.codeHost is github, but the `origin` remote has no repo path and GITHUB_REPOSITORY isn't set.", ExitCodes.Usage);

    /// <summary>A remote's server and project path: <c>https://[user[:token]@]host[:port]/a/b(.git)</c>,
    /// <c>ssh://[user@]host[:port]/a/b(.git)</c> or <c>[user@]host:a/b(.git)</c>; null for a local path. An https port is kept
    /// (it's the API's too) unless it is the default; an ssh port isn't.</summary>
    internal static (string Host, string Path)? Address(string url)
    {
        url = url.Trim();
        var m = UrlRx().Match(url);
        if (m.Success)
        {
            var host = m.Groups["host"].Value;
            // An https port is the API's too, but the default one isn't part of the name glab signed in to.
            if (m.Groups["port"].Success && m.Groups["scheme"].Value.StartsWith("http", StringComparison.OrdinalIgnoreCase) && m.Groups["port"].Value is not ("443" or "80"))
                host += ":" + m.Groups["port"].Value;
            return Path(host, m.Groups["path"].Value);
        }
        var scp = ScpRx().Match(url);
        return scp.Success ? Path(scp.Groups["host"].Value, scp.Groups["path"].Value) : null;

        static (string, string)? Path(string host, string path)
        {
            path = path.Trim('/');
            if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) path = path[..^4];
            return path.Contains('/') ? (host.ToLowerInvariant(), path) : null;
        }
    }

    /// <summary>A remote's address with any sign-in in it taken out, for messages.</summary>
    static string Clean(string url) => Regex.Replace(url, @"//[^/@]+@", "//");

    [GeneratedRegex(@"^(?<scheme>https?|ssh|git)://(?:[^@/]+@)?(?<host>[^:/]+)(?::(?<port>\d+))?/(?<path>.+)$", RegexOptions.IgnoreCase)]
    private static partial Regex UrlRx();

    [GeneratedRegex(@"^(?:[^@/]+@)?(?<host>[A-Za-z0-9.-]+\.[A-Za-z]{2,}):(?<path>[^/].*)$")]
    private static partial Regex ScpRx();

    /// <summary>The project's code host (D613, D643): GitHub through the person's own <c>gh</c> sign-in (CI's token in a job),
    /// GitLab through their own <c>glab</c> sign-in, each picked by <see cref="Pick"/>.</summary>
    public static ICodeHost Open(string root, string? setting, Action<string>? log = null)
    {
        var origin = ReleaseGit.Run(root, ["remote", "get-url", "origin"])?.Trim();
        var picked = Pick(setting, origin, Environment.GetEnvironmentVariable("GITHUB_REPOSITORY"));
        return picked.Kind == "gitlab"
            ? new GitLabHost(new RetryingGitLabApi(new GlabApi(picked.Host), log: log), picked.Repo)
            : new GitHubHost(new RetryingGitHubApi(new GhApi(), log: log), picked.Repo);
    }

    /// <summary>
    /// D637 (5), D643 (3): the checks on a commit as one result, after each host has said what each of its checks is. With
    /// <paramref name="names"/> only those (<paramref name="named"/> says when a check is one), and a named one not started yet
    /// is waited for, never read as passed; else every one but Stangent's own (<paramref name="own"/>). Any failed: failed;
    /// any still to come: running; all done: passed; none: unknown.
    /// </summary>
    public static CheckResult Combine(List<CommitCheck> checks, IReadOnlyList<string> names, Func<string, string, bool> named, Func<string, bool> own)
    {
        if (names.Count > 0)
        {
            var kept = checks.Where(c => names.Any(w => named(c.Name, w))).ToList();
            foreach (var w in names.Where(w => !kept.Any(c => named(c.Name, w)))) kept.Add(new CommitCheck(w, "running", null, null));
            checks = kept;
        }
        else checks = [.. checks.Where(c => !own(c.Name))];
        if (checks.Count == 0) return new CheckResult("unknown", null, null, checks);
        var overall = checks.Any(c => c.Result == "failed") ? "failed" : checks.Any(c => c.Result == "running") ? "running" : "passed";
        var lead = checks.FirstOrDefault(c => c.Result == overall) ?? checks[0];
        var at = overall == "running" ? null : checks.Select(c => c.At).OfType<string>().Order(StringComparer.Ordinal).LastOrDefault();
        return new CheckResult(overall, at, lead.Url, checks);
    }

    [GeneratedRegex(@"(?i)\b[a-z][a-z0-9]+-\d+\b")]
    internal static partial Regex KeyLike();
}

/// <summary>GitHub pull requests and checks behind the code-host contract (D613), through Phase 6's <see cref="IGitHubApi"/>.</summary>
public sealed class GitHubHost(IGitHubApi api, string repo) : ICodeHost
{
    public string Name => "github";
    public string Repo => repo;
    string Owner => repo.Split('/')[0];

    public string DefaultBranch() => (string?)api.Get($"repos/{repo}")["default_branch"]
        ?? throw new StangentException("github_failed", $"GitHub didn't say {repo}'s default branch.", ExitCodes.Failed);

    public MergeRequestInfo? Find(string head, string target)
    {
        var marker = CodeHosts.Marker(head, target);
        var all = PrPost.All(api, $"repos/{repo}/pulls?state=all&head={Uri.EscapeDataString(Owner + ":" + head)}&base={Uri.EscapeDataString(target)}")
            .Where(p => ((string?)p["body"] ?? "").Contains(marker, StringComparison.Ordinal)).Select(Info).ToList();
        return all.FirstOrDefault(p => p.State == "open")
            ?? all.Where(p => p.State == "merged").OrderByDescending(p => p.Number).FirstOrDefault()
            ?? all.OrderByDescending(p => p.Number).FirstOrDefault();
    }

    public MergeRequestInfo Open(string head, string target, string title, string body) =>
        Info(api.Send("POST", $"repos/{repo}/pulls", new JsonObject { ["title"] = title, ["head"] = head, ["base"] = target, ["body"] = body }).AsObject());

    public MergeRequestInfo Edit(int number, string title, string body, bool reopen)
    {
        var patch = new JsonObject { ["title"] = title, ["body"] = body };
        if (reopen) patch["state"] = "open";
        return Info(api.Send("PATCH", $"repos/{repo}/pulls/{number}", patch).AsObject());
    }

    public MergeRequestInfo Read(int number) => Info(api.Get($"repos/{repo}/pulls/{number}").AsObject());

    public IReadOnlyList<string> Commits(int number) =>
        [.. PrPost.All(api, $"repos/{repo}/pulls/{number}/commits").Select(c => (string?)c["sha"]).OfType<string>()];

    public IReadOnlyList<ReleasePlan.MergeRequest> Merged(string into, DateTimeOffset since)
    {
        var result = new List<ReleasePlan.MergeRequest>();
        foreach (var p in PrPost.All(api, $"repos/{repo}/pulls?state=closed&base={Uri.EscapeDataString(into)}&sort=updated&direction=desc"))
        {
            if (DateTimeOffset.TryParse((string?)p["updated_at"], out var updated) && updated < since) break;
            if ((string?)p["merged_at"] is null) continue;
            var title = (string?)p["title"] ?? "";
            var branch = (string?)p["head"]?["ref"] ?? "";
            if (!CodeHosts.KeyLike().IsMatch(title) && !CodeHosts.KeyLike().IsMatch(branch)) continue;
            var number = (int)p["number"]!;
            var commits = Commits(number).ToList();
            if ((string?)p["merge_commit_sha"] is { } merge && !commits.Contains(merge)) commits.Add(merge);
            result.Add(new ReleasePlan.MergeRequest($"#{number}", title, branch, commits));
        }
        return result;
    }

    /// <summary>GitHub's check runs don't say which branch they ran for, so <paramref name="target"/> isn't used: name the deploy's
    /// checks in <c>release.deployChecks</c>.</summary>
    public CheckResult Checks(string sha, string target, IReadOnlyList<string> names)
    {
        // Every page (fresh check: a failure on page 2 read as passed).
        var runs = new List<JsonObject>();
        for (var page = 1; page <= 50; page++)
        {
            var answer = api.Get($"repos/{repo}/commits/{sha}/check-runs?per_page=100&page={page}");
            var items = answer["check_runs"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
            runs.AddRange(items);
            if (items.Count == 0 || runs.Count >= ((int?)answer["total_count"] ?? 0)) break;
        }
        var statuses = api.Get($"repos/{repo}/commits/{sha}/status")["statuses"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        return Combine(runs, names, statuses);
    }

    /// <summary>
    /// D637 (5): check runs and commit statuses as one result. With <paramref name="names"/>, only those checks (a reusable
    /// workflow's job shows as <c>caller / job</c>, so the name may be its last part); else every one except Stangent's own
    /// <c>release-status</c> job, which is still running while it reads. Any failed: failed; any still queued or running:
    /// running; all done (success, skipped, neutral): passed; none: unknown.
    /// </summary>
    public static CheckResult Combine(IReadOnlyList<JsonObject> runs, IReadOnlyList<string> names, IReadOnlyList<JsonObject>? statuses)
    {
        bool Named(string n, string want) => n == want || n.EndsWith(" / " + want, StringComparison.Ordinal);
        var checks = new List<CommitCheck>();
        foreach (var r in runs)
        {
            // A named check that was skipped didn't run: the deploy didn't happen, so it never reads as passed (D643 (3)).
            var skippedNamed = (string?)r["conclusion"] == "skipped" && names.Any(w => Named((string?)r["name"] ?? "", w));
            var result = (string?)r["status"] != "completed" ? "running"
                : !skippedNamed && (string?)r["conclusion"] is "success" or "skipped" or "neutral" ? "passed" : "failed";
            checks.Add(new CommitCheck((string?)r["name"] ?? "", result, (string?)r["html_url"], (string?)r["completed_at"]));
        }
        foreach (var s in statuses ?? [])
        {
            var result = (string?)s["state"] switch { "success" => "passed", "pending" => "running", _ => "failed" };
            checks.Add(new CommitCheck((string?)s["context"] ?? "", result, (string?)s["target_url"], (string?)s["updated_at"]));
        }
        // Stangent's own main.yml jobs aren't the deploy: release-status is still running while it reads, and a newer merge can
        // cancel a waiting `stangent` job (fresh check). As a called workflow's jobs they show as `caller / job`.
        bool Own(string n) => n == "release-status" || new[] { "release-status", "stangent", "suite" }.Any(j => n.EndsWith(" / " + j, StringComparison.Ordinal));
        return CodeHosts.Combine(checks, names, Named, Own);
    }

    static MergeRequestInfo Info(JsonObject p)
    {
        var merged = (bool?)p["merged"] == true || (string?)p["merged_at"] is not null;
        var state = merged ? "merged" : (string?)p["state"] == "open" ? "open" : "closed";
        return new MergeRequestInfo((int)p["number"]!, (string?)p["html_url"] ?? "", state, (string?)p["head"]?["ref"] ?? "", (string?)p["head"]?["sha"],
            (string?)p["base"]?["ref"] ?? "", (string?)p["title"] ?? "", (string?)p["body"] ?? "", (string?)p["created_at"],
            (string?)p["merged_at"], (string?)p["merged_by"]?["login"], merged ? (string?)p["merge_commit_sha"] : null);
    }
}
