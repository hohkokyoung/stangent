using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets.Ci;

namespace Stangent.Tickets.Release;

/// <summary>
/// D625, D637 (4): release records reach the default branch (<c>dev</c>) through one standing branch and MR,
/// <c>stangent/releases</c>, which only adds files under <c>specs/releases/</c>. Each change is committed without touching the
/// person's checkout (a scratch index), on top of the branch while its MR is open, else on the default branch's tip.
/// </summary>
public static class ReleaseRecords
{
    public const string Branch = "stangent/releases";
    public const string RemoteRef = "refs/remotes/origin/" + Branch;
    static readonly StringComparer O = StringComparer.Ordinal;

    /// <summary>Where records are read from: the records branch when it is on <c>origin</c>, else the default branch.</summary>
    public sealed record Source(string DefaultBranch, string DefaultHead, string? BranchHead)
    {
        public string At => BranchHead ?? DefaultHead;
    }

    /// <summary>Fetches the default branch and the records branch from <c>origin</c>.</summary>
    public static Source Fetch(string root, ICodeHost host)
    {
        var def = host.DefaultBranch();
        var fetched = ReleaseGit.Exec(root, ["fetch", "-q", "origin", $"+refs/heads/{def}:refs/remotes/origin/{def}"]);
        if (fetched.Code != 0) throw new StangentException("git_failed", $"git fetch origin {def} failed: {fetched.Err.Trim()}", ExitCodes.Failed);
        var defaultHead = ReleaseGit.RunOrFail(root, "rev-parse", $"refs/remotes/origin/{def}").Trim();
        var branchHead = CodeHosts.RemoteHead(root, Branch);
        if (branchHead is not null)
        {
            var r = ReleaseGit.Exec(root, ["fetch", "-q", "origin", $"+refs/heads/{Branch}:{RemoteRef}"]);
            if (r.Code != 0) throw new StangentException("git_failed", $"git fetch origin {Branch} failed: {r.Err.Trim()}", ExitCodes.Failed);
        }
        else ReleaseGit.Run(root, ["update-ref", "-d", RemoteRef]);
        return new Source(def, defaultHead, branchHead);
    }

    /// <summary>Every record under <c>specs/releases/</c> at <paramref name="at"/>, by its path from the stangent root.</summary>
    public static List<(string Path, JsonObject Record)> All(string root, string at)
    {
        var list = new List<(string, JsonObject)>();
        var names = ReleaseGit.Run(root, ["ls-tree", "-r", "--name-only", at, "--", "specs/releases"]) ?? "";
        foreach (var name in names.Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(n => n.EndsWith(".json", StringComparison.Ordinal)).Order(O))
        {
            try
            {
                if (ReleaseGit.Show(root, at, name) is { } text && JsonNode.Parse(text) is JsonObject r && r["branch"] is JsonObject) list.Add((name, r));
            }
            catch (System.Text.Json.JsonException) { }
        }
        return list;
    }

    /// <summary>The record of the release on <paramref name="branch"/> into <paramref name="target"/> (any target when null).</summary>
    public static (string Path, JsonObject Record)? Find(string root, string at, string branch, string? target) =>
        All(root, at).Where(r => (string?)r.Record["branch"]?["name"] == branch && (target is null || (string?)r.Record["target"]?["ref"] == target))
            .Select(r => ((string, JsonObject)?)r).FirstOrDefault();

    /// <summary>A record's two files, by their paths from the stangent root.</summary>
    public static Dictionary<string, string?> Files(string path, JsonObject record) => new(O)
    {
        [path] = CanonicalJson.Serialize(record),
        [Path.ChangeExtension(path, ".md").Replace('\\', '/')] = ReleaseRecord.Markdown(record),
    };

    /// <summary>
    /// Commits <paramref name="files"/> (path from the stangent root → content, or null to remove) onto the records branch,
    /// pushes it with a lease and opens or edits its one MR into the default branch. Null when nothing changed and no MR is open,
    /// or when <paramref name="onlyOntoOpen"/> and no MR is open.
    /// </summary>
    public static JsonObject? Publish(string root, ICodeHost host, Source src, IReadOnlyDictionary<string, string?> files, string message, bool onlyOntoOpen = false)
    {
        var existing = host.Find(Branch, src.DefaultBranch);
        // RL.4: a change that only moves read times goes onto the open records MR, never opens one (ReleaseHost.Status).
        if (onlyOntoOpen && existing?.State != "open") return null;
        // Start again from the default branch only when everything on the records branch is already there (its MR merged);
        // else build on it, whatever its MR's state: a closed MR, or one that failed to open, never loses a record (fresh check).
        var merged = src.BranchHead is null || ReleaseGit.Exec(root, ["merge-base", "--is-ancestor", src.BranchHead, src.DefaultHead]).Code == 0;
        var parent = merged ? src.DefaultHead : src.BranchHead!;
        var top = ReleaseGit.RunOrFail(root, "rev-parse", "--show-toplevel").Trim();
        var prefix = ReleaseGit.Run(root, ["rev-parse", "--show-prefix"])?.Trim() ?? "";
        var index = Path.Combine(Path.GetTempPath(), $"stangent-records-{Guid.NewGuid():N}.index");
        var env = new Dictionary<string, string> { ["GIT_INDEX_FILE"] = index };
        string Must(IEnumerable<string> args, string what, string? input = null) =>
            ReleaseGit.Run(top, args, input, env)?.Trim() ?? throw new StangentException("git_failed", $"git couldn't {what} for {Branch}.", ExitCodes.Failed);
        string commit;
        try
        {
            Must(["read-tree", parent], "read the base tree");
            foreach (var (path, content) in files.OrderBy(f => f.Key, O))
            {
                var full = prefix + path;
                if (content is null) { Must(["update-index", "--force-remove", "--", full], $"remove {path}"); continue; }
                var blob = Must(["hash-object", "-w", "--stdin"], $"store {path}", content);
                Must(["update-index", "--add", "--cacheinfo", $"100644,{blob},{full}"], $"stage {path}");
            }
            var tree = Must(["write-tree"], "write the tree");
            if (tree == ReleaseGit.RunOrFail(top, "rev-parse", parent + "^{tree}").Trim())
                return existing?.State == "open" ? Result(existing, "unchanged", src.BranchHead) : null;
            var who = ReleaseGit.Run(top, ["config", "user.name"])?.Trim() is { Length: > 0 } ? new List<string>()
                : ["-c", $"user.name={CiMain.Bot}", "-c", $"user.email={CiMain.BotEmail}"];
            commit = Must([.. who, "commit-tree", tree, "-p", parent, "-m", message], "make the commit");
        }
        finally { File.Delete(index); }

        CodeHosts.Push(root, commit, Branch, src.BranchHead);
        ReleaseGit.Run(root, ["update-ref", RemoteRef, commit]);
        var body = Body(root, commit, src.DefaultBranch);
        const string title = "Stangent's release records";
        var text = body.TrimEnd() + "\n\n" + CodeHosts.Marker(Branch, src.DefaultBranch) + "\n";
        // One standing MR open at a time (D625): the open one edited; else a new one (a merged one is done, and GitHub won't
        // reopen one whose branch was pushed over).
        var (mr, how) = existing is { State: "open" }
            ? (host.Edit(existing.Number, title, text, reopen: false), "edited")
            : (host.Open(Branch, src.DefaultBranch, title, text), "opened");
        return Result(mr, how, commit);
    }

    static JsonObject Result(MergeRequestInfo mr, string how, string? commit) =>
        new() { ["number"] = mr.Number, ["url"] = mr.Url, ["state"] = how, ["commit"] = commit };

    /// <summary>The records MR's description: what it is, then each record with its MR, merge and deploy.</summary>
    static string Body(string root, string at, string defaultBranch)
    {
        var sb = new StringBuilder();
        sb.Append($"Stangent's release records (D612, D625): one file per release under `specs/releases/`, its Markdown twin beside it. ");
        sb.Append($"Merge it into `{defaultBranch}` when you like; it changes nothing else, and every release and `stangent release status` updates it. There is never more than one.\n\n");
        foreach (var (path, r) in All(root, at).OrderByDescending(r => (string?)r.Record["dates"]?["built"], O))
        {
            var mr = r["mr"]!;
            var link = (int?)mr["number"] is { } n ? $"[!{n}]({mr["url"]})" : "no MR yet";
            var merged = (string?)r["dates"]?["merged"] is { } at2 ? $"merged {at2}{((string?)r["mergedBy"] is { } by ? $" by {by}" : "")}" : (string?)mr["state"] == "closed" ? "closed unmerged" : "not merged";
            var read = ReleaseRecord.StatusRead(r) is { } at3 ? $"status read {at3}" : "status not read yet";
            sb.Append($"- `{path}`: {mr["title"]}, {link}, {merged} ({read}), deploy {r["deploy"]?["result"]}\n");
        }
        return sb.ToString();
    }
}
