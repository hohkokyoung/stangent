using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets.Ci;

namespace Stangent.Tickets.Release;

/// <summary>
/// GitLab's REST API (v4) as Phase 7b's code host uses it (D643), behind an interface so tests answer from memory and never
/// reach the network. Paths are the API's own, relative to <c>/api/v4</c>, queries included; a project is named by its
/// URL-encoded path.
/// </summary>
public interface IGitLabApi
{
    /// <summary>A GET; the parsed answer.</summary>
    JsonNode Get(string path);

    /// <summary>A write (<c>POST</c>, <c>PUT</c>) with a JSON body; the parsed answer.</summary>
    JsonNode Send(string method, string path, JsonObject body);
}

/// <summary>
/// The API through the person's own <c>glab</c> sign-in (D643 (1)), as GitHub goes through <c>gh</c>: <c>glab api</c>, which
/// in CI reads <c>GITLAB_TOKEN</c> from the environment by itself. Stangent never reads, asks for or stores a token.
/// <paramref name="hostname"/> is the GitLab server, from the <c>origin</c> remote (gitlab.com, or a team's own).
/// </summary>
public sealed partial class GlabApi(string hostname, TimeSpan? timeout = null) : IGitLabApi
{
    readonly TimeSpan wait = timeout ?? TimeSpan.FromSeconds(60);

    public JsonNode Get(string path) => Call(["api", "--hostname", hostname, path], null);

    public JsonNode Send(string method, string path, JsonObject body) =>
        Call(["api", "--hostname", hostname, "-X", method, path, "-H", "Content-Type: application/json", "--input", "-"], body.ToJsonString());

    JsonNode Call(string[] args, string? input)
    {
        var psi = new ProcessStartInfo("glab")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GLAB_CHECK_UPDATE"] = "false";
        psi.Environment["NO_PROMPT"] = "true";
        Process process;
        try { process = Process.Start(psi) ?? throw new Win32Exception(); }
        catch (Win32Exception)
        {
            throw new StangentException("glab_missing",
                $"Releases on GitLab need GitLab's CLI (`glab`): install it and run `glab auth login --hostname {hostname}`, or in CI set GITLAB_TOKEN for it. Nothing was changed.",
                ExitCodes.Usage);
        }
        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (input is not null) process.StandardInput.Write(input);
            process.StandardInput.Close();
            if (!process.WaitForExit(wait))
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw new StangentException("gitlab_failed", $"`glab api {Path(args)}` took longer than {wait.TotalSeconds:0} s.", ExitCodes.Failed);
            }
            var output = stdout.Result;
            if (process.ExitCode != 0) throw Failure(hostname, args, output, stderr.Result);
            try { return JsonNode.Parse(output.Length == 0 ? "{}" : output) ?? new JsonObject(); }
            catch (JsonException) { throw new StangentException("gitlab_failed", $"`glab api` answered with something that isn't JSON: {Clip(output)}", ExitCodes.Failed); }
        }
    }

    static string Path(string[] args) => args.FirstOrDefault(a => a.StartsWith("projects/", StringComparison.Ordinal)) ?? args[^1];

    /// <summary>glab prints GitLab's answer on stdout and, on stderr, GitLab's own message when the answer is JSON (<c>glab: 404
    /// Project Not Found</c>, <c>glab: 500 Internal Server Error</c>), else <c>glab: HTTP 502</c>. The code is put back as
    /// <c>HTTP NNN</c> so a passing fault (5xx, 429) is recognised and retried (fresh check). A refusal (401, 403, 404) is named;
    /// anything else is <c>gitlab_failed</c>.</summary>
    internal static StangentException Failure(string hostname, string[] args, string stdout, string stderr)
    {
        var code = CodeRx().Match(stderr) is { Success: true } c ? c.Groups[1].Value : null;
        string? message = null;
        try
        {
            var answer = JsonNode.Parse(stdout);
            message = answer?["message"] is JsonNode m ? m is JsonValue ? (string?)m : m.ToJsonString() : (string?)answer?["error"];
        }
        catch (JsonException) { }
        var what = $"GitLab refused `glab api {Path(args)}`{(code is null ? "" : $" (HTTP {code})")}: {message ?? Clip(stderr.Trim())}.";
        bool Says(string want) => code == want;
        if (Says("401") || stderr.Contains("glab auth login", StringComparison.Ordinal) || stderr.Contains("not authenticated", StringComparison.OrdinalIgnoreCase))
            return new StangentException("glab_auth", what + $" Sign in with `glab auth login --hostname {hostname}`, or in CI set GITLAB_TOKEN.", ExitCodes.Usage);
        if (Says("404"))
            return new StangentException("not_found", what + " Check the project and the MR number, and that your sign-in can see the project.", ExitCodes.NotFound);
        if (Says("403"))
            return new StangentException("gitlab_forbidden", what + " Your sign-in can read the project but not do this (a Developer role or higher opens merge requests).", ExitCodes.Failed);
        return new StangentException("gitlab_failed", what, ExitCodes.Failed);
    }

    static string Clip(string s) => s.Length > 300 ? s[..300] + "…" : s;

    [System.Text.RegularExpressions.GeneratedRegex(@"^glab: (?:HTTP )?([1-5]\d\d)\b", System.Text.RegularExpressions.RegexOptions.Multiline)]
    private static partial System.Text.RegularExpressions.Regex CodeRx();
}

/// <summary>D643 (1): GitLab's API with one more try on a passing fault, as <see cref="RetryingGitHubApi"/> does for GitHub; a
/// write only when GitLab said it was busy, so nothing is made twice.</summary>
public sealed class RetryingGitLabApi(IGitLabApi inner, TimeSpan? wait = null, Action<string>? log = null) : IGitLabApi
{
    public JsonNode Get(string path) => Once(() => inner.Get(path), write: false);
    public JsonNode Send(string method, string path, JsonObject body) => Once(() => inner.Send(method, path, body), write: true);

    JsonNode Once(Func<JsonNode> call, bool write)
    {
        try { return call(); }
        catch (StangentException e) when (e.Code == "gitlab_failed" && Transient.Is(e.Message) && (!write || Transient.IsBusy(e.Message)))
        {
            log?.Invoke($"GitLab: a passing fault ({Transient.What(e.Message)}); trying once more");
            Thread.Sleep(wait ?? TimeSpan.FromSeconds(10));
            return call();
        }
    }
}

/// <summary>
/// GitLab merge requests and pipelines behind the code-host contract (D613, D643). An MR's number is its project number
/// (<c>iid</c>, shown as <c>!12</c>); the checks on a commit are its commit statuses: every pipeline job on it, and any status
/// another tool posted.
/// </summary>
public sealed class GitLabHost(IGitLabApi api, string project) : ICodeHost
{
    const int PerPage = 100;
    readonly string id = Uri.EscapeDataString(project);
    string Mrs => $"projects/{id}/merge_requests";

    public string Name => "gitlab";
    public string Repo => project;

    public string DefaultBranch() => (string?)api.Get($"projects/{id}")["default_branch"]
        ?? throw new StangentException("gitlab_failed", $"GitLab didn't say {project}'s default branch.", ExitCodes.Failed);

    /// <summary>Every page of a list, <see cref="PerPage"/> at a time, up to 50 pages.</summary>
    IEnumerable<JsonObject> All(string path, Func<JsonObject, bool>? stop = null)
    {
        var sep = path.Contains('?') ? '&' : '?';
        for (var page = 1; page <= 50; page++)
        {
            var items = api.Get($"{path}{sep}per_page={PerPage}&page={page}").AsArray().OfType<JsonObject>().ToList();
            foreach (var item in items)
            {
                if (stop?.Invoke(item) == true) yield break;
                yield return item;
            }
            if (items.Count < PerPage) yield break;
        }
    }

    public MergeRequestInfo? Find(string head, string target)
    {
        var marker = CodeHosts.Marker(head, target);
        var all = All($"{Mrs}?state=all&source_branch={Uri.EscapeDataString(head)}&target_branch={Uri.EscapeDataString(target)}")
            .Where(m => ((string?)m["description"] ?? "").Contains(marker, StringComparison.Ordinal)).Select(Info).ToList();
        return all.FirstOrDefault(m => m.State == "open")
            ?? all.Where(m => m.State == "merged").OrderByDescending(m => m.Number).FirstOrDefault()
            ?? all.OrderByDescending(m => m.Number).FirstOrDefault();
    }

    /// <summary>The release branch is kept when the MR merges (D643 (4)): a shared branch is promoted to prod from it later.</summary>
    public MergeRequestInfo Open(string head, string target, string title, string body) =>
        Info(api.Send("POST", Mrs, new JsonObject
        {
            ["source_branch"] = head, ["target_branch"] = target, ["title"] = title, ["description"] = body, ["remove_source_branch"] = false,
        }).AsObject());

    public MergeRequestInfo Edit(int number, string title, string body, bool reopen)
    {
        var put = new JsonObject { ["title"] = title, ["description"] = body };
        if (reopen) put["state_event"] = "reopen";
        var mr = Info(api.Send("PUT", $"{Mrs}/{number}", put).AsObject());
        // GitLab answers 200 and leaves an MR closed when it can't reopen it (its source branch gone): a failure, so the caller
        // opens a new one rather than editing a closed one (fresh check).
        if (reopen && mr.State != "open")
            throw new StangentException("gitlab_failed", $"GitLab didn't reopen !{number} (it is {mr.State}).", ExitCodes.Failed);
        return mr;
    }

    public MergeRequestInfo Read(int number) => Info(api.Get($"{Mrs}/{number}").AsObject());

    public IReadOnlyList<string> Commits(int number) =>
        [.. All($"{Mrs}/{number}/commits").Select(c => (string?)c["id"]).OfType<string>()];

    public IReadOnlyList<ReleasePlan.MergeRequest> Merged(string into, DateTimeOffset since)
    {
        var result = new List<ReleasePlan.MergeRequest>();
        var after = Uri.EscapeDataString(since.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture));
        bool Older(JsonObject m) => DateTimeOffset.TryParse((string?)m["updated_at"], out var updated) && updated < since;
        foreach (var m in All($"{Mrs}?state=merged&target_branch={Uri.EscapeDataString(into)}&order_by=updated_at&sort=desc&updated_after={after}", Older))
        {
            var title = (string?)m["title"] ?? "";
            var branch = (string?)m["source_branch"] ?? "";
            if (!CodeHosts.KeyLike().IsMatch(title) && !CodeHosts.KeyLike().IsMatch(branch)) continue;
            var number = (int)m["iid"]!;
            var commits = Commits(number).ToList();
            foreach (var landed in new[] { (string?)m["merge_commit_sha"], (string?)m["squash_commit_sha"] })
                if (landed is not null && !commits.Contains(landed)) commits.Add(landed);
            result.Add(new ReleasePlan.MergeRequest($"!{number}", title, branch, commits));
        }
        return result;
    }

    /// <summary>Only the jobs run for <paramref name="target"/>: a fast-forward merge's commit also carries the release branch's own
    /// pipeline, and GitLab's docs say the list is the default branch's when no <c>ref</c> is given (fresh check).</summary>
    public CheckResult Checks(string sha, string target, IReadOnlyList<string> names) =>
        Combine([.. All($"projects/{id}/repository/commits/{Uri.EscapeDataString(sha)}/statuses?ref={Uri.EscapeDataString(target)}")], names);

    /// <summary>
    /// D643 (3): a commit's statuses as one result, GitLab's words mapped to GitHub's: <c>success</c> and <c>skipped</c> pass (a named
    /// job skipped fails: it didn't run);
    /// <c>failed</c> and <c>canceled</c> fail, except a job allowed to fail that isn't named (GitLab's pipeline passes with it);
    /// <c>manual</c> (a job a person must start) is left out unless named, then waited for; every other status is still to
    /// come. Then as on GitHub (<see cref="CodeHosts.Combine"/>): with <paramref name="names"/> only those, a named one not
    /// there yet waited for; else all but Stangent's own <c>release-status</c>.
    /// </summary>
    public static CheckResult Combine(IReadOnlyList<JsonObject> statuses, IReadOnlyList<string> names)
    {
        var checks = new List<CommitCheck>();
        foreach (var s in statuses)
        {
            var name = (string?)s["name"] ?? "";
            var named = names.Contains(name, StringComparer.Ordinal);
            var result = (string?)s["status"] switch
            {
                "skipped" when named => "failed",   // a named deploy skipped (a stage before it failed) didn't deploy
                "success" or "skipped" => "passed",
                "failed" when (bool?)s["allow_failure"] == true && !named => "passed",
                "failed" or "canceled" => "failed",
                "manual" when !named => null,
                _ => "running",
            };
            if (result is not null) checks.Add(new CommitCheck(name, result, (string?)s["target_url"], (string?)s["finished_at"]));
        }
        return CodeHosts.Combine(checks, names, (n, want) => n == want, n => n == "release-status");
    }

    static MergeRequestInfo Info(JsonObject m)
    {
        var state = (string?)m["state"] switch { "merged" => "merged", "opened" or "locked" => "open", _ => "closed" };
        var merged = state == "merged";
        // The commit the merge left on the target: a merge commit, else the squashed commit, else (a fast-forward) the MR's head.
        var landed = merged ? (string?)m["merge_commit_sha"] ?? (string?)m["squash_commit_sha"] ?? (string?)m["sha"] : null;
        return new MergeRequestInfo((int)m["iid"]!, (string?)m["web_url"] ?? "", state, (string?)m["source_branch"] ?? "", (string?)m["sha"],
            (string?)m["target_branch"] ?? "", (string?)m["title"] ?? "", (string?)m["description"] ?? "", (string?)m["created_at"],
            (string?)m["merged_at"], (string?)m["merge_user"]?["username"] ?? (string?)m["merged_by"]?["username"], landed);
    }
}
