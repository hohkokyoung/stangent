using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Graph;

namespace Stangent.Tickets.Review;

/// <summary>
/// Phase 6 layer 2 (D539, D555): <c>stangent pr review --pr &lt;n&gt; --post</c> puts the review on the GitHub PR. One review in the
/// COMMENT state (never approve, never request changes): its body is the summary, its comments the line findings at their
/// head-side <c>path:line</c>. A re-run edits the summary in place and never posts a line finding twice: each comment carries
/// its key (kind and the finding's text, not its line number) hidden in its body, read back from the PR's comments. A finding
/// whose line isn't in the PR's diff can't take a line comment; it goes in the summary, said so. A fork's PR is refused.
/// </summary>
public static partial class PrPost
{
    /// <summary>Hidden in the summary review's body, so a re-run finds it to edit.</summary>
    public const string SummaryMark = "<!-- stangent:summary -->";
    /// <summary>Hidden in the body of a later review that only carries new line comments.</summary>
    public const string MoreMark = "<!-- stangent:more -->";
    /// <summary>GitHub's limit on a review's body is 65,536 characters; the rest of the body stays under it.</summary>
    public const int BodyLimit = 65_000;
    const int PageSize = 100;
    static readonly StringComparer O = StringComparer.Ordinal;

    /// <summary>The PR as GitHub has it, once it's known it can be posted to.</summary>
    public sealed record Pull(string Repo, int Number, string HeadSha, string BaseSha, string BaseRef, string Url);

    /// <summary>A line finding's place in this run: posted, already on the PR, or moved to the summary.</summary>
    public sealed record Finding(string Key, string At, string Path, int Line, string Body, string? Why = null);

    public sealed record Plan(List<Finding> Post, List<Finding> Already, List<Finding> Moved);

    // ---- which repo, which PR ---------------------------------------------------------------------------------------------

    /// <summary><c>owner/name</c>: CI's <c>GITHUB_REPOSITORY</c> when set, else the <c>origin</c> remote's github.com address.</summary>
    public static string Repo(string root, string? githubRepository)
    {
        if (githubRepository is { } env && SlugRx().IsMatch(env)) return env;
        var url = Git.Run(root, "remote get-url origin")?.Trim() ?? "";
        return RemoteRx().Match(url) is { Success: true } m ? $"{m.Groups[1].Value}/{m.Groups[2].Value}"
            : throw new StangentException("no_github_repo",
                $"Can't tell which GitHub repo to post to: the `origin` remote ({(url.Length == 0 ? "none" : url)}) isn't on github.com. Set GITHUB_REPOSITORY=owner/name. Nothing was posted.",
                ExitCodes.Usage);
    }

    /// <summary>Reads the PR and refuses a fork's (D555 (4)): its code and its token aren't the repo's own.</summary>
    public static Pull Open(IGitHubApi api, string repo, int number)
    {
        var p = api.Get($"repos/{repo}/pulls/{number}").AsObject();
        var baseRepo = (string?)p["base"]?["repo"]?["full_name"] ?? repo;
        var headRepo = (string?)p["head"]?["repo"]?["full_name"];
        if (headRepo is null || !string.Equals(headRepo, baseRepo, StringComparison.OrdinalIgnoreCase))
            throw new StangentException("fork_pr",
                $"PR #{number} comes from a fork ({(headRepo is null ? "one since deleted" : headRepo)}), not from {baseRepo} itself, so Stangent doesn't post to it. " +
                "A fork's code isn't the repo's own: in CI its token can't write to the PR, and giving it one would let a stranger's code act on the repo. " +
                $"Nothing was posted. Read the review here with `--format md`, or push the branch to {baseRepo} and open the PR from there.",
                ExitCodes.Failed);
        return new Pull(baseRepo, number, (string?)p["head"]?["sha"] ?? "", (string?)p["base"]?["sha"] ?? "", (string?)p["base"]?["ref"] ?? "",
            (string?)p["html_url"] ?? $"https://github.com/{baseRepo}/pull/{number}");
    }

    // ---- posting ----------------------------------------------------------------------------------------------------------

    /// <summary>Posts <paramref name="review"/> (contract <c>pr-review</c>) to the PR and says what it did. <paramref name="prefix"/>
    /// is the stangent root's folder inside the git repo (<c>git rev-parse --show-prefix</c>): the review's paths are below it,
    /// GitHub's from the repo's top.</summary>
    public static JsonObject Post(IGitHubApi api, Pull pull, JsonObject review, string prefix = "", string? me = null, string? root = null)
    {
        var head = (string?)review["head"] ?? "";
        if (head != pull.HeadSha)
            throw new StangentException("head_mismatch",
                $"PR #{pull.Number}'s head on GitHub is {Short(pull.HeadSha)}; the review is of {(head.Length == 40 ? Short(head) : head)}. Push the branch, or pass --head {Short(pull.HeadSha)}. Nothing was posted.",
                ExitCodes.Failed);
        var at = $"repos/{pull.Repo}/pulls/{pull.Number}";
        var diff = DiffLines(All(api, $"{at}/files"));
        var reviews = All(api, $"{at}/reviews").ToList();
        // D585: with two accounts posting (CI's and a developer's), each edits only its own summary and posts one beside another's.
        var summary = Summary(reviews, me);
        // Keys count only in comments of Stangent's own reviews: a key pasted into anyone else's comment hides nothing (fresh check).
        var mine = reviews.Where(r => ((string?)r["body"] ?? "") is var b && (b.Contains(SummaryMark, StringComparison.Ordinal) || b.Contains(MoreMark, StringComparison.Ordinal)))
            .Where(r => By(r, me)).Select(r => (long?)r["id"]).OfType<long>().ToHashSet();
        var onPr = All(api, $"{at}/comments").Where(c => (long?)c["pull_request_review_id"] is { } id && mine.Contains(id))
            .SelectMany(c => Keys((string?)c["body"] ?? "")).ToHashSet(O);
        var plan = Planned(review, diff, onPr, prefix);
        // D571: the PR's files view, so each cited line in the review's tables links to it.
        review["diffLink"] = new JsonObject { ["url"] = $"{pull.Url.TrimEnd('/')}/files", ["prefix"] = prefix };
        var body = SummaryBody(review, plan, pull, onPr.Count + plan.Post.Count);

        var comments = new JsonArray([.. plan.Post.Select(f => (JsonNode)new JsonObject
        {
            ["path"] = f.Path, ["line"] = f.Line, ["side"] = "RIGHT", ["body"] = $"{f.Body}\n\n{Mark(f.Key)}",
        })]);
        string state;
        JsonNode? posted = null;
        if (summary is null)
        {
            posted = api.Send("POST", $"{at}/reviews", new JsonObject { ["commit_id"] = head, ["event"] = "COMMENT", ["body"] = body, ["comments"] = comments });
            state = "posted";
            Log("review posted", posted, body, comments);
        }
        else
        {
            // New line findings first, in a review of their own (GitHub takes line comments only inside a review); then the summary.
            if (comments.Count > 0)
            {
                var more = $"{MoreMark}\nStangent: {plan.Post.Count} new line finding(s) for `{Short(head)}`. The summary is Stangent's first review on this PR, edited in place.";
                posted = api.Send("POST", $"{at}/reviews", new JsonObject { ["commit_id"] = head, ["event"] = "COMMENT", ["comments"] = comments, ["body"] = more });
                Log("line findings posted", posted, more, comments);
            }
            if (Same((string?)summary["body"], body)) state = "unchanged";
            else
            {
                api.Send("PUT", $"{at}/reviews/{(long)summary["id"]!}", new JsonObject { ["body"] = body });
                state = "edited";
                Log("summary edited", summary, body, null);
            }
        }
        // AU.7 (D699): each write to the PR kept as sent, the line comments with it.
        void Log(string action, JsonNode? on, string text, JsonArray? lines)
        {
            if (root is null) return;
            PostedLog.Add(root, "github", $"{pull.Repo}#{pull.Number}", action, on?["id"] is JsonValue id ? id.ToString() : null, me, text,
                new JsonObject { ["head"] = head, ["lineComments"] = lines?.DeepClone() });
        }

        if (posted is not null && (string?)posted["state"] is { } s && s != "COMMENTED")
            throw new StangentException("github_failed", $"GitHub kept the review as {s}, not COMMENTED.", ExitCodes.Failed);

        JsonArray List(IEnumerable<Finding> fs, bool why = false) => new([.. fs.Select(f =>
        {
            var o = new JsonObject { ["key"] = f.Key, ["at"] = f.At };
            if (why) o["why"] = f.Why;
            return (JsonNode)o;
        })]);
        return new JsonObject
        {
            ["repo"] = pull.Repo, ["pr"] = pull.Number, ["head"] = head,
            ["summary"] = state,
            ["url"] = (string?)(summary ?? posted)?["html_url"] ?? pull.Url,
            ["lineComments"] = new JsonObject
            {
                ["added"] = List(plan.Post), ["already"] = List(plan.Already), ["moved"] = List(plan.Moved, why: true),
            },
        };
    }

    /// <summary>Stangent's summary review on the PR posted by <paramref name="me"/> (any account when not known).</summary>
    public static JsonObject? Summary(IEnumerable<JsonObject> reviews, string? me) =>
        reviews.FirstOrDefault(r => ((string?)r["body"] ?? "").Contains(SummaryMark, StringComparison.Ordinal) && By(r, me));

    static bool By(JsonObject r, string? me) => me is null || string.Equals((string?)r["user"]?["login"], me, StringComparison.OrdinalIgnoreCase);

    /// <summary>D581 (2): the AI sections kept in <paramref name="me"/>'s summary on the PR (<see cref="PrKept"/>), or null.</summary>
    public static JsonObject? Kept(IGitHubApi api, Pull pull, string? me) =>
        PrKept.Read((string?)Summary(All(api, $"repos/{pull.Repo}/pulls/{pull.Number}/reviews"), me)?["body"]);

    /// <summary>D585: the account this run posts as: <c>STANGENT_GITHUB_LOGIN</c>, else the signed-in user, asked once; in GitHub
    /// Actions, when GitHub won't say (its built-in token can't), <c>github-actions[bot]</c>; else null (then any account's summary
    /// is edited, as before).</summary>
    public static string? Me(IGitHubApi api, Func<string, string?>? env = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        if (env("STANGENT_GITHUB_LOGIN") is { Length: > 0 } login) return login;
        string? user = null;
        try { user = (string?)api.Get("user")["login"]; }
        catch (StangentException) { }
        // Actions' built-in token can't ask (`user` is refused for it): what it posts is github-actions[bot]'s.
        return user ?? (env("GITHUB_ACTIONS") == "true" ? "github-actions[bot]" : null);
    }

    /// <summary>Each line finding of the review, in order: already on the PR (its key read back), postable (its line is on the
    /// head side of the PR's diff), or moved to the summary. A key met twice in one review (the same finding's text on two
    /// lines) takes <c>~2</c>, <c>~3</c>, … in file order, which a line shift doesn't change.</summary>
    public static Plan Planned(JsonObject review, IReadOnlyDictionary<string, HashSet<int>?> diff, IReadOnlySet<string> onPr, string prefix = "")
    {
        var plan = new Plan([], [], []);
        var seen = new Dictionary<string, int>(O);
        foreach (var c in review["lineComments"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            var baseKey = (string)c["key"]!;
            var n = seen[baseKey] = seen.GetValueOrDefault(baseKey) + 1;
            var key = n == 1 ? baseKey : $"{baseKey}~{n}";
            var at = (string)c["at"]!;
            var body = (string)c["body"]!;
            var (file, line) = PrReview.Split(at) ?? (at, 0);
            var path = prefix + file;
            var f = new Finding(key, at, path, line, body);
            if (onPr.Contains(key)) plan.Already.Add(f);
            else if (!diff.TryGetValue(path, out var lines)) plan.Moved.Add(f with { Why = $"`{path}` isn't changed in the PR's diff" });
            else if (lines is null) plan.Moved.Add(f with { Why = $"GitHub shows no diff for `{path}` (too large or binary)" });
            else if (!lines.Contains(line)) plan.Moved.Add(f with { Why = $"line {line} isn't in the PR's diff" });
            else plan.Post.Add(f);
        }
        return plan;
    }

    /// <summary>The summary review's body (D539 (2)): the Markdown view without its line-comment part, the findings that
    /// couldn't take a line comment, and a footer. Kept under GitHub's limit, said so when cut.</summary>
    public static string SummaryBody(JsonObject review, Plan plan, Pull pull, int onPrAfter)
    {
        var md = new StringBuilder(SummaryMark).Append('\n');
        // D563 (1): the review ends in its footer; what couldn't go on a line goes above it, the posting's own words after it.
        var view = PrReview.Markdown(review, lineComments: false);
        var footer = view.LastIndexOf("---\n\n" + PrReview.Footer, StringComparison.Ordinal);
        md.Append(footer >= 0 ? view[..footer] : view);
        if (plan.Moved.Count > 0)
        {
            md.Append("### Not on a line of the diff\n\n");
            md.Append("GitHub takes a line comment only on a line the PR's diff shows, so these are here instead:\n\n");
            foreach (var f in plan.Moved) md.Append($"- `{f.At}` ({f.Why}): {f.Body}\n");
            md.Append('\n');
        }
        if (footer >= 0) md.Append(view[footer..]).Append('\n');
        var foot = $"_Stangent, for head `{Short(pull.HeadSha)}`. Line comments from Stangent on this PR: {onPrAfter}" +
            (plan.Moved.Count > 0 ? $"; {plan.Moved.Count} above, off the diff" : "") +
            ". A re-run after a push edits this comment and never posts a line finding twice._\n";
        // D581 (2): the AI sections kept, hidden, so a later review of the same change spends nothing; left out when it won't fit.
        var kept = PrKept.Block(review);
        if (kept.Length > 0) foot += kept + "\n";
        var text = md.ToString();
        if (text.Length + foot.Length > BodyLimit && kept.Length > 0) foot = foot[..^(kept.Length + 1)];
        if (text.Length + foot.Length > BodyLimit)
        {
            var cut = BodyLimit - foot.Length - 400;   // room for the cut note, the rule and the footer
            if (char.IsLowSurrogate(text[cut])) cut--;   // never split an emoji (🟡, ⚠) in two
            text = text[..cut] + "\n\n… _cut at GitHub's length limit: the whole review is `stangent pr review --format md`._\n\n---\n\n" + PrReview.Footer + "\n\n";
        }
        return text + foot;
    }

    // ---- reading GitHub's answers -----------------------------------------------------------------------------------------

    /// <summary>Every item of a list endpoint, page by page.</summary>
    public static IEnumerable<JsonObject> All(IGitHubApi api, string path)
    {
        for (var page = 1; ; page++)
        {
            var items = api.Get($"{path}{(path.Contains('?') ? '&' : '?')}per_page={PageSize}&page={page}") as JsonArray ?? [];
            foreach (var x in items.OfType<JsonObject>()) yield return x;
            if (items.Count < PageSize) yield break;
        }
    }

    /// <summary>Per file of the PR (<c>pulls/n/files</c>), the head-side lines its diff shows, which are the lines GitHub takes a
    /// comment on (added and context lines); null for a file GitHub shows no patch for.</summary>
    public static Dictionary<string, HashSet<int>?> DiffLines(IEnumerable<JsonObject> files)
    {
        var lines = new Dictionary<string, HashSet<int>?>(O);
        foreach (var f in files)
            if ((string?)f["filename"] is { } name)
                lines[name] = (string?)f["patch"] is { } patch ? PatchLines(patch) : null;
        return lines;
    }

    public static HashSet<int> PatchLines(string patch)
    {
        var set = new HashSet<int>();
        var line = 0;
        var inHunk = false;
        foreach (var raw in patch.Split('\n'))
        {
            if (HunkRx().Match(raw) is { Success: true } m) { line = int.Parse(m.Groups[1].Value); inHunk = true; continue; }
            if (!inHunk || raw.Length == 0) continue;
            if (raw[0] is '+' or ' ') set.Add(line++);
        }
        return set;
    }

    /// <summary>The keys hidden in a comment's body.</summary>
    public static IEnumerable<string> Keys(string body) => KeyRx().Matches(body).Select(m => m.Groups[1].Value);

    public static string Mark(string key) => $"<!-- stangent:key={key} -->";

    static bool Same(string? a, string b) => (a ?? "").Replace("\r\n", "\n", StringComparison.Ordinal) == b;

    static string Short(string sha) => sha.Length > 10 ? sha[..10] : sha;

    [GeneratedRegex(@"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex SlugRx();

    [GeneratedRegex(@"github\.com[:/]+([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+?)(?:\.git)?/?$")]
    private static partial Regex RemoteRx();

    [GeneratedRegex(@"^@@ -\d+(?:,\d+)? \+(\d+)(?:,\d+)? @@")]
    private static partial Regex HunkRx();

    [GeneratedRegex(@"<!-- stangent:key=([A-Za-z0-9:_~.-]+) -->")]
    private static partial Regex KeyRx();
}
