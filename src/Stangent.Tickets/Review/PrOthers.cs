using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;
using Stangent.Graph.Impact;

namespace Stangent.Tickets.Review;

/// <summary>
/// D564 (2), D566: other open PRs that change the same code as this one, code that calls it, or code it calls, found from the
/// map (the base's tip, D565) and their diffs, free. Named only in this PR's review ("#14 also changes `RemoveCompleted`, which
/// this PR changes: merge one, then review the other again"); nothing is ever posted on the other PR. A call one side adds
/// that the map can't see yet (D564's example: #6 adds a call to `Orders.Total`) is read from the added lines by name and
/// marked guessed.
/// </summary>
public static class PrOthers
{
    /// <summary>At most this many open PRs, the most recently updated, are read (one GitHub call each for its files).</summary>
    public const int Limit = 30;

    public sealed record OtherFile(string? OldFile, string? NewFile, string? Patch);
    /// <summary>Another open PR: <paramref name="BaseSha"/> the base its patches are against (GitHub's <c>base.sha</c>), to move
    /// their lines to the map's commit; <paramref name="Unread"/> files GitHub shows no lines for (too large, binary).</summary>
    public sealed record Other(int Number, string Title, bool Draft, IReadOnlyList<OtherFile> Files, string? BaseSha = null, int Unread = 0);

    /// <summary>Moves a base-side line of a file from another PR's base to the map's commit; null when the base changed that
    /// line since (it can't be placed).</summary>
    public delegate int? Shift(string? baseSha, string file, int line);

    /// <summary>How strong each overlap is, strongest first: the PR's line shows the strongest.</summary>
    static readonly string[] Order = ["same", "calls", "calledBy", "addsCall", "weAddCall", "sameFile"];

    /// <summary>Names too short or too common to find a call by text (<c>Run</c>, <c>Handle</c>): never matched that way.</summary>
    static readonly HashSet<string> Common = new(StringComparer.Ordinal)
        { "Handle", "Execute", "Invoke", "Dispose", "Equals", "ToString", "GetHashCode", "Configure", "Process", "Main", "Build", "Create", "Update", "Delete", "Get", "Set", "Add", "Remove" };

    /// <summary>The branch to ask GitHub for: <c>origin/main</c> and <c>main</c> are <c>main</c>; a commit names none (every
    /// open PR is read).</summary>
    public static string? BranchOf(string baseRef)
    {
        var name = baseRef.StartsWith("origin/", StringComparison.Ordinal) ? baseRef["origin/".Length..] : baseRef;
        return Regex.IsMatch(name, "^[0-9a-f]{7,40}$") ? null : name;
    }

    /// <summary>The open PRs into <paramref name="baseBranch"/> (all, when null) but <paramref name="self"/>, with each file's
    /// patch, paths relative to the stangent root (<paramref name="prefix"/>, git's <c>--show-prefix</c>; files outside it
    /// left out). Reads only.</summary>
    public static IReadOnlyList<Other> FromGitHub(IGitHubApi api, string repo, int self, string? baseBranch, string prefix)
    {
        var query = $"state=open{(baseBranch is null ? "" : $"&base={Uri.EscapeDataString(baseBranch)}")}&sort=updated&direction=desc&per_page={Limit}";
        var list = new List<Other>();
        foreach (var p in api.Get($"repos/{repo}/pulls?{query}").AsArray().OfType<JsonObject>())
        {
            if ((int?)p["number"] is not { } n || n == self) continue;
            string? Local(string? path) => path is null ? null : prefix.Length == 0 ? path : path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : null;
            var files = new List<OtherFile>();
            var unread = 0;
            // Every page (GitHub lists at most 3,000 files, 100 a page; fresh check: a big PR was cut at 100).
            for (var page = 1; page <= 30; page++)
            {
                var batch = api.Get($"repos/{repo}/pulls/{n}/files?per_page=100&page={page}").AsArray().OfType<JsonObject>().ToList();
                foreach (var f in batch)
                {
                    var status = (string?)f["status"];
                    var name = Local((string?)f["filename"]);
                    var old = status == "added" ? null : Local((string?)f["previous_filename"] ?? (string?)f["filename"]);
                    if (name is null && old is null) continue;
                    if (f["patch"] is null && status is not "renamed" and not "removed") unread++;
                    files.Add(new OtherFile(old, status == "removed" ? null : name, (string?)f["patch"]));
                }
                if (batch.Count < 100) break;
            }
            list.Add(new Other(n, (string?)p["title"] ?? "", (bool?)p["draft"] ?? false, files, (string?)p["base"]?["sha"], unread));
        }
        return list;
    }

    /// <summary>A unified diff's base-side lines it removes or replaces (an insertion: the base line before it, as the review's
    /// own change is read) and the text of the lines it adds.</summary>
    public static (HashSet<int> Lines, List<string> Added) ReadPatch(string? patch)
    {
        var lines = new HashSet<int>();
        var added = new List<string>();
        var old = 0;
        foreach (var raw in (patch ?? "").Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("@@", StringComparison.Ordinal))
            {
                var m = Regex.Match(line, @"^@@ -(\d+)(?:,(\d+))? \+");
                old = m.Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
                // A hunk adding only (",0") starts after its line; one replacing starts at it.
                if (m.Success && m.Groups[2].Value == "0") old++;
                continue;
            }
            if (line.StartsWith('-')) { lines.Add(Math.Max(1, old)); old++; }
            else if (line.StartsWith('+')) { lines.Add(Math.Max(1, old - 1)); added.Add(line[1..]); }
            else if (line.StartsWith(' ') || line.Length == 0) old++;
        }
        return (lines, added);
    }

    /// <summary>The review's <c>otherPrs</c>: each other open PR whose change overlaps this one, strongest overlap first, with a
    /// plain sentence (<c>words</c>). <paramref name="others"/> null: not checked, and <paramref name="why"/> says why.</summary>
    public static JsonObject Section(CodeGraph graph, IReadOnlyList<PrReview.Point> ours, IReadOnlyCollection<string> ourFiles,
        IReadOnlyList<string> ourAdded, IReadOnlyList<Other>? others, string? why, Shift? shift = null)
    {
        shift ??= (_, _, line) => line;
        if (others is null) return new JsonObject { ["checkedPrs"] = false, ["why"] = why, ["prs"] = new JsonArray() };
        var impact = new ImpactAnalyzer(graph);
        var calls = graph.AllEdges.Where(e => e.Kind == EdgeKind.Calls).ToList();
        var callers = calls.ToLookup(e => e.Target, e => e.Source, StringComparer.Ordinal);
        var callees = calls.ToLookup(e => e.Source, e => e.Target, StringComparer.Ordinal);
        var mine = ours.Where(p => !p.Node.IsTest).Select(p => p.Node).DistinctBy(n => n.Id).ToList();
        var mineIds = mine.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        var files = ourFiles.ToHashSet(StringComparer.Ordinal);

        var prs = new List<JsonObject>();
        foreach (var o in others)
        {
            var overlaps = new List<JsonObject>();
            void Add(string kind, string? theirs, string? oursName, string? at = null, bool guessed = false)
            {
                if (overlaps.Any(x => (string?)x["kind"] == kind && (string?)x["theirs"] == theirs && (string?)x["ours"] == oursName)) return;
                overlaps.Add(new JsonObject { ["kind"] = kind, ["theirs"] = theirs, ["ours"] = oursName, ["at"] = at, ["guessed"] = guessed });
            }
            var theirNodes = new List<Node>();
            var theirAdded = new List<(string File, string Text)>();
            foreach (var f in o.Files)
            {
                var (lines, added) = ReadPatch(f.Patch);
                // Their lines are against their base; the map is the base's tip now (fresh check): moved there first.
                if (f.OldFile is { } oldFile)
                    foreach (var l in lines)
                        if (shift(o.BaseSha, oldFile, l) is { } at)
                            theirNodes.AddRange(impact.AtLines(oldFile, at, at).Where(n => n.Kind is not NodeKind.Type and not NodeKind.File and not NodeKind.Project && !n.IsTest));
                if (f.NewFile is { } newFile && CallSite(newFile))
                    theirAdded.AddRange(added.Select(a => (newFile, a)));
            }
            theirNodes = [.. theirNodes.DistinctBy(n => n.Id)];
            foreach (var t in theirNodes)
            {
                if (mineIds.Contains(t.Id)) Add("same", Short(t), Short(t));
                foreach (var m in mine.Where(m => callees[t.Id].Contains(m.Id))) Add("calls", Short(t), Short(m));
                foreach (var m in mine.Where(m => callers[t.Id].Contains(m.Id))) Add("calledBy", Short(t), Short(m));
            }
            foreach (var m in mine.Where(Searchable))
                if (theirAdded.FirstOrDefault(a => Calls(a.Text, Short(m))) is { File.Length: > 0 } hit)
                    Add("addsCall", null, Short(m), hit.File, guessed: true);
            foreach (var t in theirNodes.Where(t => !mineIds.Contains(t.Id) && Searchable(t)))
                if (ourAdded.Any(a => Calls(a, Short(t))))
                    Add("weAddCall", Short(t), null, guessed: true);
            foreach (var f in o.Files.Select(f => f.OldFile ?? f.NewFile).OfType<string>().Where(files.Contains).Distinct(StringComparer.Ordinal))
                Add("sameFile", null, null, f);
            if (overlaps.Count == 0) continue;
            var sorted = overlaps.OrderBy(x => Array.IndexOf(Order, (string?)x["kind"])).ToList();
            prs.Add(new JsonObject
            {
                ["number"] = o.Number, ["title"] = o.Title, ["draft"] = o.Draft,
                ["overlaps"] = new JsonArray([.. sorted]), ["unread"] = o.Unread, ["words"] = Words(o, sorted[0]),
            });
        }
        var ordered = prs.OrderBy(p => Array.IndexOf(Order, (string?)p["overlaps"]![0]!["kind"])).ThenBy(p => (int)p["number"]!).ToList();
        return new JsonObject { ["checkedPrs"] = true, ["checked"] = others.Count, ["prs"] = new JsonArray([.. ordered]) };
    }

    static string Short(Node n) => ValuePath.ShortName(n);

    static readonly Regex Declaration = new(@"\b(public|private|protected|internal|static|override|virtual|abstract|def|function|func|fn|sub)\b", RegexOptions.Compiled);
    static readonly Regex CodeFile = new(@"\.(cs|vb|fs|ts|tsx|js|jsx|mjs|vue|svelte|py|java|kt|go|rb|php|razor|cshtml)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>A file whose added lines may hold a call: app code, not tests or docs (fresh check: a README's `Total(`).</summary>
    static bool CallSite(string path) => CodeFile.IsMatch(path) && !TestFlags.IsTestFile(path, new HashSet<string>(StringComparer.Ordinal));

    /// <summary>A line that seems to call <paramref name="name"/>: after a dot, <c>new</c>, an operator, <c>return</c> or
    /// <c>await</c>, or at the start; never a declaration (<c>public decimal Total(</c>).</summary>
    static bool Calls(string line, string name) =>
        !Declaration.IsMatch(line) && Regex.IsMatch(line, $@"(?:\.|\bnew\s+|[=(,!&|?:+\-*/]\s*|\breturn\s+|\bawait\s+|^\s*){Regex.Escape(name)}\s*\(");

    /// <summary>A <see cref="Shift"/> by git: the other PR's base to <paramref name="mapCommit"/>, one diff per file; a base
    /// this clone doesn't have leaves the lines as they are.</summary>
    public static Shift Shifter(string root, string mapCommit)
    {
        var cache = new Dictionary<(string, string), List<(int OldFrom, int OldCount, int NewCount)>?>();
        return (baseSha, file, line) =>
        {
            if (baseSha is null || baseSha == mapCommit) return line;
            if (!cache.TryGetValue((baseSha, file), out var hunks))
            {
                var diff = Git.Run(root, $"cat-file -e {baseSha}^{{commit}}") is null ? null
                    : Git.Run(root, $"-c core.quotePath=false diff --no-color --no-ext-diff --no-renames -U0 {baseSha} {mapCommit} -- \"{file}\"");
                hunks = diff is null ? null : [.. Regex.Matches(diff, @"^@@ -(\d+)(?:,(\d+))? \+\d+(?:,(\d+))? @@", RegexOptions.Multiline)
                    .Select(m => (int.Parse(m.Groups[1].Value), m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : 1, m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 1))];
                cache[(baseSha, file)] = hunks;
            }
            if (hunks is null) return line;
            var moved = 0;
            foreach (var (oldFrom, oldCount, newCount) in hunks)
            {
                if (oldCount > 0 && line >= oldFrom && line < oldFrom + oldCount) return null;
                var end = oldCount == 0 ? oldFrom : oldFrom + oldCount - 1;
                if (end < line) moved += newCount - oldCount;
            }
            return line + moved;
        };
    }

    static bool Searchable(Node n) => Short(n) is { Length: >= 4 } s && !Common.Contains(s) && !s.StartsWith('.') && n.Kind == NodeKind.Method;

    static string Words(Other o, JsonObject x)
    {
        // The title in a code span, so another PR's words can never mention a person or link an issue here (fresh check).
        var who = $"#{o.Number}{(o.Title.Length > 0 ? $" `{o.Title.Replace('`', '\'').Replace("\n", " ")}`" : "")}{(o.Draft ? " (draft)" : "")}";
        var what = (string?)x["kind"] switch
        {
            "same" => $"also changes `{x["theirs"]}`, which this PR changes",
            "calls" => $"changes `{x["theirs"]}`, which calls `{x["ours"]}`, which this PR changes",
            "calledBy" => $"changes `{x["theirs"]}`, which `{x["ours"]}` calls (changed here)",
            "addsCall" => $"adds a line that seems to call `{x["ours"]}`, which this PR changes (`{x["at"]}`, guessed from the text)",
            "weAddCall" => $"changes `{x["theirs"]}`, and this PR adds a line that seems to call it (guessed from the text)",
            _ => $"also edits `{x["at"]}` (other lines)",
        };
        var unread = o.Unread > 0 ? $" ({o.Unread} of its files GitHub doesn't show line by line)" : "";
        return $"{who} {what}{unread}: merge one, then review the other again.";
    }
}
