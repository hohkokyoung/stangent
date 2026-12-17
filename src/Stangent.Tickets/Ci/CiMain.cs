using System.Text;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Review;

namespace Stangent.Tickets.Ci;

/// <summary>
/// Phase 7 layer 1 (D588, D591–D593, D565 (4), D581 (2)): <c>stangent ci main</c>, the Stangent job after a merge to the base.
/// The saved files code makes are rebuilt from `main` as it is now, each by its own command (so they are exactly what a person
/// running them gets): the graph, flows (keeping "tested by" where its code didn't change, D592 (2)), areas, each FSD's truth
/// map and view, the check of the PM's answers on tests, the inventory; a project that has none of a file skips its step. What changed goes on
/// one standing branch, <c>stangent/saved</c>, and one PR, opened or updated, never two; a person merges it. Its description
/// lists what needs a person and what went stale that CI doesn't pay to refresh (D593). Every open PR into the base is
/// reviewed again, free, its AI sections kept (D581 (2)). The full suite is <c>ci tests --full</c>, the other job.
/// </summary>
public static partial class CiMain
{
    public const string Branch = "stangent/saved";
    public const string Bot = "github-actions[bot]";
    public const string BotEmail = "41898282+github-actions[bot]@users.noreply.github.com";
    static readonly TimeSpan StepTimeout = TimeSpan.FromMinutes(30);

    /// <summary>One rebuild: the stangent arguments and the saved file that tells the project uses it.</summary>
    public sealed record Step(string Name, string Args, string Uses);

    /// <param name="Stangent">How to run stangent itself (its own path; quoted).</param>
    /// <param name="Push">Push the branch and open or update the PR; without it nothing leaves the machine (a local dry run).</param>
    /// <param name="ReReview">Reviews one open PR again and posts it, free; null: no re-reviews.</param>
    /// <param name="Me">The posting account, whose tests line on a PR says whether its tests failed (D610); null: any account's.</param>
    public sealed record Options(ICommandRunner Runner, string Stangent, bool Push, IGitHubApi? Api, string? Repo, string BaseBranch,
        Func<PrPost.Pull, JsonObject>? ReReview = null, Action<string>? Log = null, string? Me = null);

    /// <summary>The rebuilds this project uses, in order: each later one reads what the earlier ones wrote.</summary>
    public static List<Step> Steps(string root)
    {
        bool Has(string rel) => File.Exists(Path.Combine(root, rel)) || Directory.Exists(Path.Combine(root, rel));
        var steps = new List<Step> { new("graph", "graph build", ".") };
        if (Has("specs/flows/index.json")) steps.Add(new("flows", "flows build", "specs/flows/index.json"));
        if (Has("specs/areas.yaml")) steps.Add(new("areas", "areas check", "specs/areas.yaml"));
        var fsd = Path.Combine(root, "specs", "fsd");
        if (Directory.Exists(fsd))
            foreach (var doc in Directory.GetDirectories(fsd).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
                if (File.Exists(Path.Combine(fsd, doc, "rulings.yaml"))) steps.Add(new($"truth map {doc}", $"fsd rulings-check {CiTests.Quote(doc)}", $"specs/fsd/{doc}/rulings.yaml"));
        // D791: whether the PM's answers still name what the app has; it also takes away the test pages written before.
        if (new[] { "specs/tests/answers.yaml", "specs/tests/index.md" }.FirstOrDefault(Has) is { } answers) steps.Add(new("test answers", "tests map", answers));
        if (Has("specs/inventory.json")) steps.Add(new("inventory", "inventory", "specs/inventory.json"));
        return steps;
    }

    public static JsonObject Run(StangentRepo repo, Options o)
    {
        var root = repo.Root;
        var log = o.Log ?? (_ => { });
        var head = Git.Head(root);
        var faults = new List<string>();
        var needsPerson = new List<string>();

        // 1. The saved files, rebuilt. A step that fails is a Stangent fault: listed, the rest go on.
        var steps = new JsonArray();
        foreach (var step in Steps(root))
        {
            log($"rebuild: {step.Name}");
            var r = o.Runner.RunAsync($"{o.Stangent} {step.Args}", root, StepTimeout).GetAwaiter().GetResult();
            var json = Envelope(r.Output);
            var ok = r.ExitCode == 0;
            // A check that needs a person (areas: a new flow in no area; rulings: an entry to fix) is the PR's to say, not a fault.
            var needs = r.ExitCode == ExitCodes.Failed && json?["result"] is JsonObject res ? Problems(res) : [];
            if (!ok && needs.Count == 0) faults.Add($"{step.Name}: {Message(json, r)}");
            foreach (var n in needs) needsPerson.Add($"{step.Name}: {n}");
            foreach (var g in json?["result"]?["flowsGone"]?.AsArray().Select(x => (string?)x).OfType<string>() ?? []) needsPerson.Add($"{step.Name}: {g}; re-link it");
            steps.Add(new JsonObject { ["step"] = step.Name, ["ok"] = ok, ["exitCode"] = r.ExitCode, ["ms"] = r.Ms });
        }

        // 2. What went stale that CI doesn't pay to refresh (D593): AI words reused while their inputs hash the same.
        var stale = new List<string>();
        if (File.Exists(Path.Combine(root, "specs", "tests", "words.json")))
        {
            var w = Envelope(o.Runner.RunAsync($"{o.Stangent} tests words", root, StepTimeout).GetAwaiter().GetResult().Output);
            if ((int?)w?["result"]?["waiting"] is > 0 and var n)
                stale.Add($"{n} behaviour(s) lost their plain words and edge cases on the Tests tab: `plugin/scripts/tests-words-run.sh --max-cost 0.5` (paid; `stangent tests words` counts them free)");
        }
        var docs = Directory.Exists(Path.Combine(root, "specs", "fsd"))
            ? Directory.GetDirectories(Path.Combine(root, "specs", "fsd")).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal).ToList() : [];
        foreach (var doc in docs)
            if (File.Exists(Path.Combine(root, "specs", "fsd", doc, "flow-words.json")))
            {
                var v = Envelope(o.Runner.RunAsync($"{o.Stangent} fsd view {CiTests.Quote(doc)}", root, StepTimeout).GetAwaiter().GetResult().Output);
                if ((int?)v?["result"]?["waiting"] is > 0 and var n)
                    stale.Add($"{n} flow(s) in {doc}'s PM view lost their plain words: `plugin/scripts/fsd-view-run.sh --max-cost 1 {doc}` (paid)");
            }

        // D704 (2): pinned skill packs whose own files changed upstream, grew old, or whose repo was archived. Listed for a
        // developer to update and read (`skills add --update`); CI never updates one, as an update can carry new instructions.
        if (Directory.Exists(Path.Combine(root, ".claude", "skills")))
        {
            var sk = Envelope(o.Runner.RunAsync($"{o.Stangent} skills check", root, StepTimeout).GetAwaiter().GetResult().Output);
            var upstream = (sk?["result"]?["upstream"] as JsonArray ?? []).OfType<JsonObject>().ToList();
            foreach (var u in upstream.Where(u => (bool?)u["attention"] == true))
                stale.Add($"skill pack `{u["copy"]}`: {(string?)u["says"]}");
            // Unread is never "current": say it, so a run that hit GitHub's limit doesn't pass for a clean one.
            if (upstream.Where(u => (string?)u["status"] == "unreachable").ToList() is { Count: > 0 } unread)
                stale.Add($"{unread.Count} skill pack(s) couldn't be checked upstream: {(string?)unread[0]["says"]}");
        }

        // 3. What changed, and the one PR.
        var changed = ChangedSpecs(root);
        JsonObject? pr = null;
        if (o.Push)
        {
            try { pr = changed.Count > 0 ? Publish(repo, o, head, changed, needsPerson, stale) : CloseStale(o, head); }
            catch (StangentException e) { faults.Add($"saved-files PR: {e.Message}"); }
        }

        // 4. Every open PR into the base, reviewed again, free (D565 (4), D581 (2)); one failing never stops the others.
        var reviews = new JsonArray();
        if (o.ReReview is not null && o.Api is not null && o.Repo is not null)
        {
            IEnumerable<JsonObject> open = [];
            try { open = PrPost.All(o.Api, $"repos/{o.Repo}/pulls?state=open&base={Uri.EscapeDataString(o.BaseBranch)}").ToList(); }
            catch (StangentException e) { faults.Add($"open PRs: {e.Message}"); }
            foreach (var p in open)
            {
                var number = (int)p["number"]!;
                if ((string?)p["head"]?["ref"] == Branch) continue;   // the bot's own PR changes only specs/
                try
                {
                    var pull = PrPost.Open(o.Api, o.Repo, number);
                    // D610: D579's review runs only once a PR's tests pass, a re-review too: a PR whose latest tests line
                    // says failed is skipped, and its next passing push posts the review.
                    if (CiComment.FailedOn((string?)CiComment.Find(o.Api, o.Repo, number, CiTests.Mark, o.Me)?["body"]) is { } failedOn)
                    {
                        reviews.Add(new JsonObject { ["pr"] = number, ["skipped"] = $"its tests failed on `{failedOn}`: the review runs once they pass", ["testsFailed"] = failedOn });
                        continue;
                    }
                    if (Git.Run(root, $"fetch -q origin {pull.HeadSha}") is null && Git.Run(root, $"cat-file -e {pull.HeadSha}^{{commit}}") is null)
                        throw new StangentException("not_found", $"can't fetch its head {pull.HeadSha[..Math.Min(10, pull.HeadSha.Length)]}", ExitCodes.NotFound);
                    var posted = o.ReReview(pull);
                    reviews.Add(new JsonObject { ["pr"] = number, ["summary"] = (string?)posted["github"]?["summary"], ["kept"] = posted["kept"] is not null });
                }
                catch (StangentException e) when (e.Code == "fork_pr") { reviews.Add(new JsonObject { ["pr"] = number, ["skipped"] = "a fork's PR" }); }
                catch (Exception e) when (e is not OperationCanceledException) { reviews.Add(new JsonObject { ["pr"] = number, ["failed"] = e.Message }); faults.Add($"re-review of #{number}: {e.Message}"); }
            }
        }

        var red = reviews.OfType<JsonObject>().Where(r => r["testsFailed"] is not null).Select(r => (int)r["pr"]!).ToList();
        var reviewed = reviews.Count - red.Count;
        var parts = new List<string>
        {
            changed.Count == 0 ? "saved files up to date" + (pr is not null ? $", stale PR #{pr["number"]} closed" : "") : pr is not null ? $"saved files: {changed.Count} changed, PR #{pr["number"]} {pr["state"]}" : $"saved files: {changed.Count} changed{(o.Push ? "" : ", not pushed (no --push)")}",
            $"{reviewed} open PR(s) reviewed again, AI $0",
        };
        if (red.Count > 0) parts.Add($"{red.Count} not reviewed, their tests failed ({string.Join(", ", red.Select(n => $"#{n}"))})");
        if (needsPerson.Count > 0) parts.Add($"{needsPerson.Count} thing(s) need a person (in the PR)");
        if (faults.Count > 0) parts.Add($"Stangent failed: {string.Join("; ", faults.Take(3))}");
        var line = CiSummary.Write($"Merge run on `{Short(head)}`: {string.Join("; ", parts)}.", faults.Count > 0 ? "error" : "notice");
        return new JsonObject
        {
            ["head"] = head, ["steps"] = steps,
            ["changed"] = new JsonArray([.. changed.Select(c => (JsonNode)c)]),
            ["needsPerson"] = new JsonArray([.. needsPerson.Select(c => (JsonNode)c)]),
            ["stale"] = new JsonArray([.. stale.Select(c => (JsonNode)c)]),
            ["pr"] = pr, ["reviews"] = reviews,
            ["faults"] = new JsonArray([.. faults.Select(c => (JsonNode)c)]), ["ok"] = faults.Count == 0, ["summary"] = line,
        };
    }

    /// <summary>The files under <c>specs/</c> that differ from HEAD, tracked or new, relative to the stangent root.</summary>
    public static List<string> ChangedSpecs(string root)
    {
        var prefix = Git.Run(root, "rev-parse --show-prefix")?.Trim() ?? "";
        List<string> changed = [.. (Git.Run(root, "-c core.quotePath=false status --porcelain=v1 --untracked-files=all -- specs") ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l[3..].Trim())
            .Select(p => prefix.Length > 0 && p.StartsWith(prefix, StringComparison.Ordinal) ? p[prefix.Length..] : p).Order(StringComparer.Ordinal)];
        // D603: the commit a file was built at (`"commit": "…"`, flows' index.json) changes on every merge. When every changed
        // line in every changed file is such a stamp, nothing a person would read changed: no saved-files PR (the fork trial's
        // PR #8 opened for that one line). With a real change the stamps go along with it.
        return changed.All(f => StampOnly(root, f)) ? [] : changed;
    }

    /// <summary>A tracked file whose changed lines (both sides) are all a <c>"commit": "…"</c> stamp.</summary>
    static bool StampOnly(string root, string path)
    {
        var diff = Git.Run(root, $"-c core.quotePath=false diff -U0 --no-color -- \"{path}\"");
        if (string.IsNullOrEmpty(diff)) return false;   // untracked (new) or unreadable: a real change
        var lines = diff.Split('\n').Where(l => (l.StartsWith('+') || l.StartsWith('-')) && !l.StartsWith("+++") && !l.StartsWith("---")).ToList();
        return lines.Count > 0 && lines.All(l => StampRx().IsMatch(l[1..]));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*""commit""\s*:\s*""[0-9a-f]{7,40}""\s*,?\s*$")]
    private static partial System.Text.RegularExpressions.Regex StampRx();

    /// <summary>Nothing differs from the base any more (the PR was merged, or a developer's own change caught up): an open bot
    /// PR is out of date, so it's closed with a note; null when there is none.</summary>
    static JsonObject? CloseStale(Options o, string head)
    {
        if (o.Api is null || o.Repo is null) return null;
        var owner = o.Repo.Split('/')[0];
        if (PrPost.All(o.Api, $"repos/{o.Repo}/pulls?state=open&head={Uri.EscapeDataString(owner + ":" + Branch)}").FirstOrDefault() is not { } open) return null;
        var number = (int)open["number"]!;
        o.Api.Send("POST", $"repos/{o.Repo}/issues/{number}/comments", new JsonObject { ["body"] = $"Closed by Stangent: `{o.BaseBranch}` at `{Short(head)}` already holds every saved file as rebuilt, so this PR has nothing left to add." });
        o.Api.Send("PATCH", $"repos/{o.Repo}/pulls/{number}", new JsonObject { ["state"] = "closed" });
        return new JsonObject { ["number"] = number, ["url"] = (string?)open["html_url"], ["state"] = "closed" };
    }

    /// <summary>The changed files committed on top of HEAD without touching the checkout (a tree from the index, a commit from
    /// it), force-pushed to <see cref="Branch"/>, and the one PR opened or its description updated.</summary>
    static JsonObject Publish(StangentRepo repo, Options o, string head, List<string> changed, List<string> needsPerson, List<string> stale)
    {
        var root = repo.Root;
        if (o.Api is null || o.Repo is null) throw new StangentException("usage", "pushing needs the GitHub repo", ExitCodes.Usage);
        var title = $"Update Stangent's saved files to `{o.BaseBranch}` at {Short(head)}";
        string Must(string args, string what) => Git.Run(root, args)?.Trim() ?? throw new StangentException("git_failed", $"git couldn't {what}", ExitCodes.Failed);
        Must("add -A -- specs", "stage specs/");
        try
        {
            var tree = Must("write-tree", "write the tree");
            // Git.Run's arguments are split as .NET splits a command line: double quotes, never single.
            var commit = Must($"-c user.name={Bot} -c user.email={BotEmail} commit-tree {tree} -p {head} -m \"{title.Replace("\"", "'")}\"", "make the commit");
            Must($"push -q --force origin {commit}:refs/heads/{Branch}", $"push {Branch} (the job needs `contents: write`)");
        }
        finally { Git.Run(root, "reset -q -- specs"); }

        var owner = o.Repo.Split('/')[0];
        var body = Body(head, changed, needsPerson, stale, o.BaseBranch, FlowNames(repo.Root));
        var existing = PrPost.All(o.Api, $"repos/{o.Repo}/pulls?state=open&head={Uri.EscapeDataString(owner + ":" + Branch)}").FirstOrDefault();
        if (existing is null)
        {
            var made = o.Api.Send("POST", $"repos/{o.Repo}/pulls", new JsonObject { ["title"] = title, ["head"] = Branch, ["base"] = o.BaseBranch, ["body"] = body });
            return new JsonObject { ["number"] = (int?)made["number"], ["url"] = (string?)made["html_url"], ["state"] = "opened" };
        }
        var number = (int)existing["number"]!;
        o.Api.Send("PATCH", $"repos/{o.Repo}/pulls/{number}", new JsonObject { ["title"] = title, ["body"] = body });
        return new JsonObject { ["number"] = number, ["url"] = (string?)existing["html_url"], ["state"] = "updated" };
    }

    /// <summary>The PR's description: what it is, what changed by kind, what needs a person, what went stale (D588, D591–D593).</summary>
    /// <summary>Each flow's saved file (`specs/flows/…json`, or an area's) → its name, from the flows index the run just wrote.</summary>
    public static Dictionary<string, string> FlowNames(string root)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (JsonNode.Parse(File.ReadAllText(Path.Combine(root, "specs", "flows", "index.json")))?["flows"] is JsonArray flows)
                foreach (var f in flows.OfType<JsonObject>())
                    if ((string?)f["file"] is { Length: > 0 } file && (string?)f["name"] is { Length: > 0 } name)
                        names[file.EndsWith(".json", StringComparison.Ordinal) ? file : file + ".json"] = name;
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException) { }
        return names;
    }

    public static string Body(string head, IReadOnlyList<string> changed, IReadOnlyList<string> needsPerson, IReadOnlyList<string> stale, string baseBranch,
        IReadOnlyDictionary<string, string>? flowNames = null)
    {
        var sb = new StringBuilder();
        sb.Append($"Stangent rebuilt the files it saves from `{baseBranch}` at `{Short(head)}`. Merge it when you like: it changes only `specs/`, and its diff shows the behaviour that changed, in steps. ");
        sb.Append("Each merge to the base updates this PR; there is never more than one.\n\n");
        sb.Append($"**Changed:** {changed.Count} file(s)");
        var kinds = changed.GroupBy(Kind).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}");
        sb.Append($" ({string.Join(", ", kinds)}).\n\n");
        // D606: which behaviours changed, by name, so a reader knows before opening the diff (the fork trial's PR #10 said
        // only "flows 16").
        var named = changed.Where(c => flowNames?.ContainsKey(c) == true).Select(c => (Name: flowNames![c], Id: Path.GetFileNameWithoutExtension(c)))
            .OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
        if (named.Count > 0)
        {
            sb.Append("**Flows whose steps changed:**\n\n");
            foreach (var f in named.Take(30)) sb.Append($"- {f.Name} (`{f.Id}`)\n");
            if (named.Count > 30) sb.Append($"- and {named.Count - 30} more\n");
            sb.Append('\n');
        }
        if (needsPerson.Count > 0)
        {
            sb.Append("**Needs a person:**\n\n");
            foreach (var n in needsPerson.Take(30)) sb.Append($"- {n}\n");
            if (needsPerson.Count > 30) sb.Append($"- and {needsPerson.Count - 30} more\n");
            sb.Append('\n');
        }
        if (stale.Count > 0)
        {
            sb.Append("**Went stale, not refreshed here** (CI doesn't pay for AI after a merge, and never updates a skill pack; AI words show the code's own until refreshed):\n\n");
            foreach (var s in stale) sb.Append($"- {s}\n");
            sb.Append('\n');
        }
        sb.Append("\"Tested by\" is kept where the code under it didn't change; elsewhere it says \"not measured since\" until a coverage run (`stangent tests coverage`).\n");
        return sb.ToString();
    }

    static string Kind(string path) => path switch
    {
        _ when path.StartsWith("specs/flows/", StringComparison.Ordinal) => "flows",
        _ when path.StartsWith("specs/areas", StringComparison.Ordinal) && path.EndsWith("page.md", StringComparison.Ordinal) => "area pages",
        _ when path.StartsWith("specs/areas", StringComparison.Ordinal) => "flows",
        _ when path.StartsWith("specs/fsd/", StringComparison.Ordinal) => "truth map and PM view",
        _ when path.StartsWith("specs/tests/", StringComparison.Ordinal) => "tests",
        _ when path.StartsWith("specs/inventory", StringComparison.Ordinal) => "inventory",
        _ => "other",
    };

    static JsonObject? Envelope(string output)
    {
        var start = output.IndexOf("{\"ok\"", StringComparison.Ordinal);
        if (start < 0) return null;
        try { return JsonNode.Parse(output[start..].Split('\n')[0]) as JsonObject; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    static List<string> Problems(JsonObject result) =>
        [.. result["problems"]?.AsArray().Select(p => p is JsonValue ? (string?)p : p?.ToJsonString()).OfType<string>() ?? []];

    static string Message(JsonObject? json, CommandResult r) =>
        (string?)json?["error"]?["message"] ?? (r.TimedOut ? "timed out" : $"exit {r.ExitCode}: {Tail(r.Output)}");

    static string Tail(string s) { s = s.Trim(); return s.Length > 200 ? "…" + s[^200..] : s; }
    static string Short(string sha) => sha.Length > 10 ? sha[..10] : sha;
}
