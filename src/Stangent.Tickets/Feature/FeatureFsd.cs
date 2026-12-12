using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Spec.Fsd;
using Stangent.Spec.Pages;
using Stangent.Tickets.Fix;

namespace Stangent.Tickets.Feature;

/// <summary>
/// D426 (4): the FSD follows the feature. From the approved acceptance tests, <c>stangent-feature-fsd-writer</c> drafts
/// new or changed sentences in one FSD section the ticket touches; code checks them as <c>fsd write</c> checks its drafts
/// (the section is real; each sentence one plain line citing approved tests; a replaced sentence word for word, once) and
/// writes them on the feature's branch: the chapter edit, and <c>specs/fsd/&lt;doc&gt;/features/&lt;KEY&gt;.json</c>. The PM
/// approves both in the pull request (a <c>CODEOWNERS</c> line on <c>specs/fsd/</c> makes it required); until the commit
/// is on the default branch, tickets read those sentences as <c>pending</c>, never settled.
/// </summary>
public static partial class FeatureFsd
{
    public const string Schema = "feature-fsd.v1.json";
    public const string Writer = "stangent-feature-fsd-writer";
    public static readonly StepSpec Step = new("fsd", Writer, "feature-fsd-output.v1.json", "feature-fsd-writer.md");
    public const int MaxSentence = 400;

    public static string RecordPath(string root, string doc, string key) => Path.Combine(FsdImport.DocDir(root, doc), "features", key + ".json");

    /// <summary>The sections the ticket touches: the bundle's FSD sections and its truth map's.</summary>
    static List<(string Doc, string Id, string Title, string Text)> Sections(JsonObject bundle)
    {
        var list = (bundle["sections"] as JsonArray ?? []).OfType<JsonObject>()
            .Select(s => ((string)s["doc"]!, (string)s["id"]!, (string?)s["title"] ?? "", (string?)s["text"] ?? "")).ToList();
        foreach (var s in (bundle["truth"]?["sections"] as JsonArray ?? []).OfType<JsonObject>())
            if ((string?)s["sectionId"] is { } id && !list.Any(x => x.Item1 == (string)s["doc"]! && x.Item2 == id))
                list.Add(((string)s["doc"]!, id, (string?)s["title"] ?? "", (string?)s["text"] ?? ""));
        return list;
    }

    public static RunStep Prepare(StangentRepo repo, string key)
    {
        var tpaths = new TicketPaths(repo.Root, key);
        var tests = AcceptanceTests.LoadApproved(repo.Root, key);
        var run = new FixPaths(repo.Root, key, feature: true);
        if (!Directory.Exists(run.Worktree))
            throw new StangentException("no_feature_run", $"{key} has no feature branch yet: run `stangent fix start {key} --feature` first; the FSD change lands on that branch (D426 (4)).", ExitCodes.Usage);
        if ((string?)FixLoop.Load(run)?["stop"]?["reason"] != "fixed")
            throw new StangentException("feature_not_built", $"{key}'s feature run hasn't finished `fixed`: the FSD change is drafted after the build, so it isn't counted as an unplanned edit of a slice (D426 (4)).", ExitCodes.Usage);
        var bundle = TicketBundle.LoadOrFail(repo.Root, key);
        var sections = Sections(bundle);
        if (sections.Count == 0)
            throw new StangentException("no_fsd_section", $"{key}'s bundle names no FSD section, so there's nowhere to write the feature: the PM adds it by hand, or link the ticket to a section first.", ExitCodes.Usage);
        var sb = AiStep.Header(Step);
        sb.Append($"# The approved acceptance tests for {key}\n\n");
        foreach (var t in tests["tests"]!.AsArray().OfType<JsonObject>())
            sb.Append($"- **{t["n"]}** ({t["level"]}) `{t["testName"]}` shows: \"{t["criterion"]}\"\n");
        sb.Append("\n# The FSD sections the ticket touches\n\n");
        foreach (var (doc, id, title, text) in sections)
            sb.Append(Untrusted.Section($"## doc `{doc}`, section `{id}`: {title}", $"FSD {doc} §{id}", text));
        var input = sb.ToString();
        AiPolicy.EnsureAllowed(repo.Config, "feature fsd");
        return AiStep.Start(tpaths, Step, input, CanonicalJson.Hash(input), new JsonObject
        {
            ["sections"] = new JsonArray([.. sections.Select(s => (JsonNode)new JsonObject { ["doc"] = s.Doc, ["id"] = s.Id, ["title"] = s.Title, ["text"] = s.Text })]),
        });
    }

    /// <summary>The limits: read only, its answer as structured output, the drafter's own cap (as <c>fsd write</c>'s).</summary>
    public static JsonObject DriverLimits(StangentRepo repo, string key) => new()
    {
        ["allowedTools"] = new JsonArray("Read", "Glob", "Grep"), ["permissionMode"] = "dontAsk", ["maxTurns"] = 10,
        ["maxBudgetUsd"] = 1.0, ["multiTurn"] = false,
    };

    /// <summary>Code's checks on the draft, then the edit on the feature's branch, committed there. One retry.</summary>
    public static RunStep Check(StangentRepo repo, string key, Usage? usage)
    {
        var tpaths = new TicketPaths(repo.Root, key);
        var state = AiStep.State(tpaths, Step);
        var (output, errors) = AiStep.Read(tpaths, Step, state, usage);
        var tests = AcceptanceTests.LoadApproved(repo.Root, key)["tests"]!.AsArray().OfType<JsonObject>().ToList();
        var run = new FixPaths(repo.Root, key, feature: true);
        var fix = FixLoop.Load(run);
        var wtRoot = fix is null ? run.Worktree : string.IsNullOrEmpty((string?)fix["prefix"]) ? run.Worktree : Path.Combine(run.Worktree, ((string)fix["prefix"]!).TrimEnd('/'));
        if (output is not null)
        {
            var doc = (string)output["doc"]!;
            var sectionId = (string)output["section"]!;
            var known = state["sections"]!.AsArray().OfType<JsonObject>().FirstOrDefault(s => (string)s["doc"]! == doc && (string)s["id"]! == sectionId);
            if (known is null) errors.Add($"doc `{doc}` section `{sectionId}` isn't one of the input's sections");
            var sentences = output["sentences"]!.AsArray().OfType<JsonObject>().ToList();
            for (var i = 0; i < sentences.Count; i++)
            {
                var s = sentences[i];
                if (Plain((string)s["text"]!) is { } bad) errors.Add($"sentences[{i}]: {bad}");
                foreach (var n in s["tests"]!.AsArray().Select(x => (int)x!))
                    if (!tests.Any(t => (int)t["n"]! == n)) errors.Add($"sentences[{i}]: no approved test {n}");
                if ((string?)s["replaces"] is { } old && known is not null && !Quotes.InText(old, (string)known["text"]!))
                    errors.Add($"sentences[{i}]: the sentence it replaces isn't in section `{sectionId}` word for word");
            }
            if (errors.Count == 0)
            {
                var placed = Place(FsdImport.DocDir(wtRoot, doc), sectionId, [.. sentences.Select(s => ((string)s["text"]!, (string?)s["replaces"]))]);
                if (placed is not null) errors.Add(placed);
            }
            if (errors.Count == 0)
            {
                var record = Record(repo, run, wtRoot, key, doc, sectionId, (string)known!["title"]!, sentences, tests, fix);
                var file = RecordPath(wtRoot, doc, key);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, CanonicalJson.Serialize(record));
                var prefix = (string?)fix?["prefix"] ?? "";
                Git.Must(run.Worktree, "add", "--", prefix + Path.GetRelativePath(wtRoot, FsdImport.DocDir(wtRoot, doc)).Replace('\\', '/'));
                if (!Git.Run(run.Worktree, "diff", "--cached", "--quiet").Ok)
                {
                    var sha = Git.Commit(run.Worktree, $"docs: FSD for {key}, from its approved acceptance tests\n\nDrafted by stangent-feature-fsd-writer and checked by code (D426 (4)). The PM approves it in the pull request; until it merges, tickets read it as pending.");
                    if (fix is not null) { fix["commits"]!.AsArray().Add(sha); File.WriteAllText(run.State, CanonicalJson.Serialize(fix)); }
                }
                AiStep.Finish(tpaths, Step, state, "done", "FSD change written on the feature branch");
                return new RunStep("recorded", "none", Warning: CodeOwners(repo.Root) ? null
                    : "no CODEOWNERS line covers specs/fsd/: add one naming the PM, so the PM's approval of the FSD part is required in the pull request (D426 (4))");
            }
        }
        if (AiStep.Retry(tpaths, Step, state, errors) is { } retry) return retry;
        AiStep.Finish(tpaths, Step, state, "failed", string.Join("; ", errors.Take(3)));
        return new RunStep("failed", "none", Errors: errors);
    }

    /// <summary>A sentence as <c>fsd write-check</c> takes one: one line, not empty, no heading, list, table, fence or marker.</summary>
    public static string? Plain(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return "the sentence is empty";
        if (t.Length > MaxSentence) return $"the sentence is over {MaxSentence} characters";
        if (t.Contains('\n') || t.Contains('\r')) return "the sentence holds a line break";
        if (t.Contains("<!--") || t.Contains("-->")) return "the sentence holds a marker (`<!--` or `-->`)";
        if (Layout().IsMatch(t)) return "the sentence would change the layout (a heading, list, quote, table, rule or code fence)";
        if (Regex.IsMatch(t, @"<[A-Za-z/][^>]*>")) return "the sentence holds an HTML tag";
        return null;
    }

    [GeneratedRegex(@"^(#|[-*+]\s|\d+[.)]\s|>|\||```|~~~|---|\*\*\*|___)")]
    private static partial Regex Layout();

    /// <summary>
    /// The edit, in the chapter file holding the section: a replaced sentence where it stands (found once, in the section's
    /// own lines, before any sub-heading), a new one as a paragraph at the end of the section's own text. Refused, and the
    /// file put back, when after it any section but this one and those above it reads differently, or a heading came or went.
    /// </summary>
    public static string? Place(string docDir, string sectionId, IReadOnlyList<(string Text, string? Replaces)> sentences)
    {
        if (!FsdChapters.Has(docDir)) return $"no chapter files at {docDir}: the FSD isn't imported as chapters on this branch";
        var before = FsdChapters.Read(FsdChapters.Files(docDir));
        var sec = before.Sections.FirstOrDefault(s => s.Id == sectionId || s.PermanentId == sectionId);
        if (sec is null) return $"no section `{sectionId}` in the chapter files";
        var path = Path.Combine(FsdChapters.Dir(docDir), sec.File);
        var original = File.ReadAllText(path);
        if (original.Contains("\r\n") && original.Replace("\r\n", "").Contains('\n')) return $"`{sec.File}` mixes CRLF and LF line endings";
        var nl = original.Contains("\r\n") ? "\r\n" : "\n";
        var lines = original.Split(nl).ToList();
        var head = sec.FileLine - 1;
        if (head < 0 || head >= lines.Count || !FsdChapters.IsHeading(lines[head])) return $"section `{sectionId}`'s heading isn't where the chapter read put it";
        var end = head + 1;
        while (end < lines.Count && !FsdChapters.IsHeading(lines[end])) end++;
        foreach (var (text, replaces) in sentences.Where(s => s.Replaces is not null))
        {
            var hits = Enumerable.Range(head + 1, end - head - 1).Where(i => lines[i].Contains(replaces!, StringComparison.Ordinal)).ToList();
            var count = hits.Sum(i => Regex.Matches(lines[i], Regex.Escape(replaces!)).Count);
            if (count != 1) return $"the sentence to replace is found {count} times in section `{sectionId}`'s own lines, not once (exactly as written, on one line)";
            lines[hits[0]] = lines[hits[0]].Replace(replaces!, text.Trim(), StringComparison.Ordinal);
        }
        var added = sentences.Where(s => s.Replaces is null).Select(s => s.Text.Trim()).ToList();
        if (added.Count > 0)
        {
            var last = end - 1;
            while (last > head && lines[last].Trim().Length == 0) last--;
            var insert = new List<string>();
            foreach (var a in added) { insert.Add(""); insert.Add(a); }
            lines.InsertRange(last + 1, insert);
        }
        File.WriteAllText(path, string.Join(nl, lines));

        var after = FsdChapters.Read(FsdChapters.Files(docDir));
        var above = new HashSet<string>(StringComparer.Ordinal) { sec.Id };
        for (var p = sec.Parent; p is not null; p = before.Sections.FirstOrDefault(s => s.Id == p)?.Parent) above.Add(p);
        string? problem = null;
        if (after.Sections.Count != before.Sections.Count || after.Sections.Select(s => s.Id).Where(i => !before.Sections.Any(b => b.Id == i)).Any())
            problem = "the edit would add or take away a heading";
        else if (before.Sections.Where(s => !above.Contains(s.Id)).FirstOrDefault(s => after.Sections.First(a => a.Id == s.Id).Text != s.Text) is { } moved)
            problem = $"the edit would change section `{moved.Id}`, not only `{sectionId}`";
        else if (sentences.Any(s => !Quotes.Normalize(after.Sections.First(a => a.Id == sec.Id).Text).Contains(Quotes.Normalize(s.Text.Trim()), StringComparison.Ordinal)))
            problem = $"a sentence doesn't read back in section `{sectionId}` after the edit";
        if (problem is not null) File.WriteAllText(path, original);
        return problem;
    }

    static JsonObject Record(StangentRepo repo, FixPaths run, string wtRoot, string key, string doc, string sectionId, string title, List<JsonObject> sentences, List<JsonObject> tests, JsonObject? fix)
    {
        var testFiles = tests.Select(t => (string)t["testFile"]!);
        var baseCommit = (string?)fix?["baseCommit"];
        var prefix = (string?)fix?["prefix"] ?? "";
        var changed = baseCommit is { Length: > 0 }
            ? Git.Run(run.Worktree, "diff", "--name-only", baseCommit, "HEAD").Out.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p.StartsWith(prefix, StringComparison.Ordinal)).Select(p => p[prefix.Length..])
            : [];
        var record = new JsonObject
        {
            ["schemaVersion"] = 1, ["key"] = key, ["doc"] = doc, ["sectionId"] = sectionId, ["title"] = title,
            ["sentences"] = new JsonArray([.. sentences.Select(s => (JsonNode)new JsonObject
            {
                ["text"] = ((string)s["text"]!).Trim(), ["replaces"] = (string?)s["replaces"],
                ["tests"] = new JsonArray([.. s["tests"]!.AsArray().Select(x => (int)x!).Distinct().Select(n => tests.First(t => (int)t["n"]! == n))
                    .Select(t => (JsonNode)new JsonObject { ["n"] = (int)t["n"]!, ["name"] = (string)t["testName"]!, ["file"] = (string)t["testFile"]! })]),
            })]),
            ["evidence"] = new JsonArray([.. testFiles.Concat(changed).Where(f => !f.StartsWith("specs/", StringComparison.Ordinal) && !f.StartsWith(".stangent/", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(f => (JsonNode)f)]),
            ["branch"] = run.Branch, ["testsApprovedBy"] = (string?)AcceptanceTests.LoadApproved(repo.Root, key)["approvedBy"],
        };
        var errors = SchemaRegistry.Embedded.Validate(Schema, record.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_feature_fsd", "The feature's FSD record broke its contract (a stangent bug).", ExitCodes.Failed, errors);
        return record;
    }

    /// <summary>A <c>CODEOWNERS</c> file (root, <c>.github/</c> or <c>docs/</c>) with a line covering <c>specs/fsd/</c>.</summary>
    public static bool CodeOwners(string root) =>
        new[] { "CODEOWNERS", ".github/CODEOWNERS", "docs/CODEOWNERS" }.Select(f => Path.Combine(root, f)).Where(File.Exists)
            .SelectMany(File.ReadAllLines).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))
            .Any(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries) is { Length: >= 2 } p && p[0].TrimStart('/') is "*" or "specs/" or "specs/fsd/" or "specs/fsd/*" or "specs/fsd/**" or "specs/**");

    // ---- pending, for tickets (D426 (4)) ----

    /// <summary>
    /// Whether a feature's FSD record is settled: the last commit touching it is on the default branch (the PR merged, so
    /// the PM approved it). Uncommitted, or only on a branch: pending. No default branch to tell by: pending.
    /// </summary>
    public static bool Settled(string root, string recordPath)
    {
        var rel = Path.GetRelativePath(root, recordPath).Replace('\\', '/');
        var commit = Git.Run(root, "log", "-n", "1", "--format=%H", "--", rel).Out.Trim();
        if (commit.Length == 0 || !Git.Run(root, "diff", "--quiet", "HEAD", "--", rel).Ok) return false;
        return DefaultBranch(root) is { } main && Git.Run(root, "merge-base", "--is-ancestor", commit, main).Ok;
    }

    /// <summary>origin's default branch, else a local <c>main</c> or <c>master</c>; null when there's none.</summary>
    public static string? DefaultBranch(string root)
    {
        var origin = Git.Run(root, "symbolic-ref", "--quiet", "--short", "refs/remotes/origin/HEAD");
        if (origin.Ok && origin.Out.Trim().Length > 0) return origin.Out.Trim();
        foreach (var b in new[] { "main", "master" })
            if (Git.Run(root, "rev-parse", "--verify", "--quiet", "refs/heads/" + b).Ok) return b;
        return null;
    }
}
