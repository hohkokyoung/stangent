using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;

namespace Stangent.Tickets.Release;

/// <summary>
/// D614 (2), D633 (4): a conflict summarised by code. For each clash: its lines on the branch and in the commit; the commit
/// that last changed the branch's lines (<c>git blame -w</c>) and its ticket; and what the clash is with: an earlier commit
/// of this release, a left-out ticket (the commit's own lines there were last changed by a commit the branch lacks and the
/// release doesn't take), or work already on the target.
/// </summary>
public static partial class ReleaseConflict
{
    static readonly StringComparer O = StringComparer.Ordinal;

    public static JsonObject Summarize(StangentRepo repo, JsonObject state, int index, string top)
    {
        var picks = state["picks"]!.AsArray().OfType<JsonObject>().ToList();
        var pick = picks[index];
        var from = (string)pick["from"]!;
        var baseCommit = (string)state["base"]!;
        var keys = new TicketsOf(repo, state);
        // What the release takes: every commit a pick came from, and each copy on the branch.
        var taken = picks.Where(p => (string)p["status"]! != ReleaseBuild.Dropped)
            .SelectMany(p => new[] { (string)p["from"]!, (string?)p["source"], (string?)p["commit"] }).OfType<string>().ToHashSet(O);
        var onBranch = picks.Where(p => (string)p["status"]! == ReleaseBuild.Applied)
            .ToDictionary(p => (string)p["commit"]!, p => p, O);
        var ancestor = new Dictionary<string, bool>(O);
        bool LeftOut(string c) => !taken.Contains(c) && !(ancestor.TryGetValue(c, out var a) ? a
            : ancestor[c] = ReleaseGit.Run(top, ["merge-base", "--is-ancestor", c, baseCommit]) is not null);

        var files = new JsonArray();
        var notBySide = new JsonArray();
        var withs = new List<string>();
        foreach (var path in ReleaseBuild.Unmerged(top))
        {
            var clashes = new JsonArray();
            var text = File.Exists(Path.Combine(top, path)) ? File.ReadAllText(Path.Combine(top, path)) : null;
            var regions = text is null ? [] : Regions(text);
            var ours = Lines(ReleaseGit.Run(top, ["show", $"HEAD:{path}"]));
            // The commit's own name for the file, when the branch has it under another (a left-out ticket moved it, D628): its
            // lines and blame are read there, so the clash still names the commit that moved it (layer 5's fresh finding).
            var theirPath = TheirPath(top, from, path);
            var theirs = Lines(ReleaseGit.Run(top, ["show", $"{from}:{theirPath}"]));
            var parent = Lines(ReleaseGit.Run(top, ["show", $"{from}^:{theirPath}"]));
            if (regions.Count == 0)
            {
                // Deleted on one side, or added on both: no lines to place, so the whole file is the clash.
                notBySide.Add(path);
                var lastHere = ReleaseGit.Run(top, ["log", "-1", "--format=%H", "HEAD", "--", path])?.Trim();
                var lastThere = ReleaseGit.Run(top, ["log", "-1", "--format=%H", $"{from}^", "--", path])?.Trim();
                var w = With(lastThere is { Length: > 0 } && LeftOut(lastThere), lastHere is { Length: > 0 } && onBranch.ContainsKey(lastHere));
                withs.Add(w);
                clashes.Add(new JsonObject
                {
                    ["branch"] = Range(ours is null ? 0 : 1, ours?.Length ?? 0), ["commit"] = Range(theirs is null ? 0 : 1, theirs?.Length ?? 0),
                    ["with"] = w, ["last"] = lastHere is { Length: > 0 } ? keys.Info(top, lastHere, onBranch) : null,
                    ["leftOut"] = w == "leftOut" ? keys.Info(top, lastThere!, onBranch) : null,
                    ["what"] = ours is null ? "deleted on the branch, changed by the commit" : theirs is null ? "changed on the branch, deleted by the commit" : "added on both sides",
                });
            }
            foreach (var r in regions)
            {
                var b = Locate(ours ?? [], r.Ours, r.AtOurs);
                var c = Locate(theirs ?? [], r.Theirs, r.AtTheirs);
                var p = Locate(parent ?? [], r.Base, r.AtBase);
                // The branch deleted the lines the commit changes: blame can't see a deletion, so the branch's newest commit since
                // the commit's parent that removed one of them is named (fresh check); else the neighbours' blame.
                var blamedHere = b.Count == 0 && Deleted(top, from, path, r.Base) is { } deleting ? [deleting] : Blame(top, "HEAD", path, b, ours?.Length ?? 0);
                var blamedThere = Blame(top, from + "^", theirPath, p, parent?.Length ?? 0);
                // Moved by a commit the branch lacks: that commit is under the commit's lines too.
                if (theirPath != path && ReleaseGit.Run(top, ["log", "-1", "--format=%H", "--diff-filter=R", "-M", from + "^", "--", theirPath, path])?.Trim() is { Length: > 0 } mover
                    && !blamedThere.Contains(mover)) blamedThere = [.. blamedThere, mover];
                var left = blamedThere.Where(LeftOut).ToList();
                var w = With(left.Count > 0, blamedHere.Any(onBranch.ContainsKey));
                withs.Add(w);
                var last = Newest(top, blamedHere);
                clashes.Add(new JsonObject
                {
                    ["branch"] = b.Json(), ["commit"] = c.Json(), ["with"] = w,
                    ["last"] = last is null ? null : keys.Info(top, last, onBranch),
                    ["leftOut"] = left.Count > 0 ? keys.Info(top, Newest(top, left)!, onBranch) : null,
                    ["branchText"] = new JsonArray([.. r.Ours.Take(12).Select(l => (JsonNode)l)]),
                    ["commitText"] = new JsonArray([.. r.Theirs.Take(12).Select(l => (JsonNode)l)]),
                });
            }
            files.Add(new JsonObject { ["path"] = path, ["clashes"] = clashes });
        }

        var tickets = ReleaseBuild.Tickets(pick);
        var dependants = new List<string>();
        foreach (var t in tickets)
        {
            var mine = picks.Select((p, i) => (p, i)).Where(x => ReleaseBuild.Tickets(x.p).Contains(t)).Select(x => x.i).ToList();
            var touched = mine.SelectMany(i => ReleaseBuild.Files(top, ReleaseBuild.Origin(picks[i]))).ToHashSet(O);
            dependants.AddRange(picks.Skip(mine.Min() + 1).Where(p => (string)p["status"]! != ReleaseBuild.Dropped && !ReleaseBuild.Tickets(p).Contains(t)
                && ReleaseBuild.Files(top, ReleaseBuild.Origin(p)).Any(touched.Contains)).SelectMany(ReleaseBuild.Tickets));
        }
        var bySide = notBySide.Count == 0;
        var branch = (string)state["branch"]!;
        var choices = new JsonArray();
        if (bySide)
        {
            choices.Add(new JsonObject { ["choice"] = "ticket", ["what"] = "take the ticket's version of each clash", ["command"] = $"stangent release continue --take ticket --branch {branch}" });
            choices.Add(new JsonObject { ["choice"] = "target", ["what"] = "keep the branch's (the target's) version of each clash", ["command"] = $"stangent release continue --take target --branch {branch}" });
        }
        foreach (var t in tickets)
            choices.Add(new JsonObject
            {
                ["choice"] = "drop", ["what"] = $"drop {t} from the release",
                ["command"] = $"stangent release drop {t} --branch {branch}",
                ["dependants"] = new JsonArray([.. dependants.Distinct(O).Select(d => (JsonNode)d)]),
            });
        choices.Add(new JsonObject { ["choice"] = "hand", ["what"] = $"fix the files by hand in {state["worktree"]}, then carry on", ["command"] = $"stangent release continue --branch {branch}" });
        // D628 (4): the fifth choice, only when the release has a cost cap (D628 (5)).
        if ((string?)state["ai"]?["cap"] is not null && tickets.Count > 0)
            choices.Add(new JsonObject
            {
                ["choice"] = "rewrite",
                ["what"] = $"rewrite {tickets[0]}'s change onto `{state["target"]!["ref"]}`'s code by AI on a scratch copy (paid, under the cap), checked by code; then accept it with `stangent release continue --rewrite --branch {branch}`",
                ["command"] = $"plugin/scripts/release-run.sh rewrite --branch {branch}",
            });

        var origin = ReleaseBuild.Origin(pick);
        return new JsonObject
        {
            ["pick"] = index, ["from"] = from, ["short"] = ReleaseBuild.Short(from), ["subject"] = (string)pick["subject"]!,
            ["source"] = origin == from ? null : origin,
            ["tickets"] = new JsonArray([.. tickets.Select(t => (JsonNode)t)]),
            ["with"] = withs.Contains("leftOut") ? "leftOut" : withs.Contains("release") ? "release" : "target",
            ["files"] = files, ["bySide"] = bySide, ["notBySide"] = notBySide, ["choices"] = choices,
        };
    }

    /// <summary>The commit's lines were built on a commit the branch lacks and the release doesn't take: a left-out ticket. Else
    /// the branch's lines came from this release's own commits, or from the target.</summary>
    static string With(bool leftOut, bool release) => leftOut ? "leftOut" : release ? "release" : "target";

    /// <summary>One clash in a conflicted file: each side's lines, and how many lines of that side come before it.</summary>
    sealed record Region(List<string> Ours, List<string> Base, List<string> Theirs, int AtOurs, int AtBase, int AtTheirs);

    /// <summary>The clashes in a file git left with diff3 markers. Lines outside them are on every side (git merged them), so
    /// each side's count before a clash is an estimate the lookup corrects.</summary>
    static List<Region> Regions(string text)
    {
        var result = new List<Region>();
        int ours = 0, bas = 0, theirs = 0;
        List<string>? o = null, b = null, t = null;
        var part = 0;   // 0 outside, 1 ours, 2 base, 3 theirs
        foreach (var line in text.Split('\n'))
        {
            // In a file with CRLF line endings git writes its markers with CRLF too (fresh check); the sides keep theirs, as the
            // versions they are placed in do.
            var marker = line.TrimEnd('\r');
            if (marker.StartsWith("<<<<<<< ", StringComparison.Ordinal) && part == 0) { (o, b, t, part) = ([], [], [], 1); continue; }
            if (marker.StartsWith("||||||| ", StringComparison.Ordinal) && part == 1) { part = 2; continue; }
            if (marker == "=======" && part is 1 or 2) { part = 3; continue; }
            if (marker.StartsWith(">>>>>>> ", StringComparison.Ordinal) && part == 3)
            {
                result.Add(new Region(o!, b!, t!, ours, bas, theirs));
                ours += o!.Count; bas += b!.Count; theirs += t!.Count;
                part = 0;
                continue;
            }
            switch (part)
            {
                case 0: ours++; bas++; theirs++; break;
                case 1: o!.Add(line); break;
                case 2: b!.Add(line); break;
                default: t!.Add(line); break;
            }
        }
        return result;
    }

    sealed record Span(int From, int To, int Count)
    {
        public JsonObject Json() => Range(From, Count);
    }

    static JsonObject Range(int from, int count) => new() { ["from"] = from, ["to"] = count == 0 ? Math.Max(0, from - 1) : from + count - 1, ["count"] = count };

    /// <summary>Where <paramref name="seq"/> sits in <paramref name="file"/>: the match nearest the estimate. An empty side is
    /// placed at the estimate (count 0: that side has no line there).</summary>
    static Span Locate(string[] file, List<string> seq, int estimate)
    {
        if (seq.Count == 0) return new Span(Math.Min(estimate, file.Length) + 1, Math.Min(estimate, file.Length), 0);
        var best = -1;
        for (var i = 0; i + seq.Count <= file.Length; i++)
        {
            var match = true;
            for (var j = 0; j < seq.Count && match; j++) match = file[i + j] == seq[j];
            if (match && (best < 0 || Math.Abs(i - estimate) < Math.Abs(best - estimate))) best = i;
        }
        if (best < 0) best = Math.Clamp(estimate, 0, Math.Max(0, file.Length - seq.Count));
        return new Span(best + 1, best + seq.Count, seq.Count);
    }

    /// <summary>The commits that last changed the lines, spaces ignored; for a side with no line there, its neighbours.</summary>
    static List<string> Blame(string top, string at, string path, Span s, int length)
    {
        if (length == 0) return [];
        var (from, to) = s.Count > 0 ? (s.From, s.To) : (Math.Max(1, s.From - 1), Math.Min(length, s.From));
        if (from > to || to > length) return [];
        var text = ReleaseGit.Run(top, ["blame", "-w", "--porcelain", "-L", $"{from},{to}", at, "--", path]) ?? "";
        return [.. text.Split('\n').Select(l => BlameHeader().Match(l)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct(O)];
    }

    /// <summary>The newest commit on the branch, not under the commit's parent, that removed one of <paramref name="lines"/>
    /// from <paramref name="path"/> (<c>git log -S</c>, the first line with words in it).</summary>
    static string? Deleted(string top, string from, string path, List<string> lines)
    {
        var probe = lines.Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        if (probe is null) return null;
        var found = ReleaseGit.Run(top, ["log", "-1", "--format=%H", "-S" + probe, "HEAD", "^" + from + "^", "--", path])?.Trim();
        return found is { Length: >= 40 } ? found : null;
    }

    [GeneratedRegex(@"^([0-9a-f]{40}) \d+ \d+")]
    private static partial Regex BlameHeader();

    /// <summary>The most recent of <paramref name="commits"/> by commit time.</summary>
    static string? Newest(string top, List<string> commits) => commits.Count <= 1 ? commits.FirstOrDefault()
        : ReleaseGit.Run(top, ["log", "--no-walk=sorted", "--format=%H", .. commits])?.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? commits[0];

    /// <summary>The path <paramref name="path"/> (the branch's name for a clashing file) has in <paramref name="from"/>: the
    /// same, unless the commit's side has it under another name git's rename detection matched (the branch lacks a move).</summary>
    static string TheirPath(string top, string from, string path)
    {
        if (ReleaseGit.Run(top, ["cat-file", "-e", $"{from}:{path}"]) is not null) return path;
        foreach (var line in (ReleaseGit.Run(top, ["diff", "-M", "--name-status", "HEAD", from + "^"]) ?? "").Split('\n'))
        {
            var parts = line.Split('\t');
            if (parts.Length == 3 && parts[0].StartsWith('R') && parts[1] == path) return parts[2];
        }
        return path;
    }

    static string[]? Lines(string? text) => text is null ? null : text.EndsWith('\n') ? text[..^1].Split('\n') : text.Split('\n');

    /// <summary>The ticket keys a commit names: this release's picks (by the commit, its source or its branch copy), the plan's
    /// keys (found through merges too), the tested branch's record for a promotion, else its own message.</summary>
    sealed class TicketsOf
    {
        readonly Dictionary<string, List<string>> known = new(O);
        readonly ReleaseKeys parser;

        public TicketsOf(StangentRepo repo, JsonObject state)
        {
            var projects = state["tickets"]!.AsArray().Select(t => ReleaseKeys.Project((string)t!["key"]!)).Concat(repo.Config.Tickets.Projects).ToList();
            if (state["plan"] is JsonObject plan)
            {
                foreach (var p in plan["picked"]!.AsArray().Concat(plan["skipped"]!.AsArray()).OfType<JsonObject>())
                    known[(string)p["commit"]!] = [.. p["tickets"]!.AsArray().Select(t => (string)t!)];
                foreach (var g in plan["leftOut"]!.AsArray().OfType<JsonObject>())
                    foreach (var c in g["commits"]!.AsArray().OfType<JsonObject>())
                        (known.TryGetValue((string)c["commit"]!, out var l) ? l : known[(string)c["commit"]!] = []).Add((string)g["key"]!);
                projects.AddRange(plan["keys"]!.AsArray().Select(k => ReleaseKeys.Project((string)k!)));
            }
            if (state["promotes"]?["record"] is JsonValue path && File.Exists(Path.Combine(repo.Root, (string)path!)))
            {
                var record = JsonNode.Parse(File.ReadAllText(Path.Combine(repo.Root, (string)path!)))!;
                foreach (var c in record["commits"]!.AsArray().OfType<JsonObject>())
                {
                    var t = c["tickets"]!.AsArray().Select(x => (string)x!).ToList();
                    known[(string)c["commit"]!] = t;
                    known.TryAdd((string)c["from"]!, t);
                }
            }
            foreach (var p in state["picks"]!.AsArray().OfType<JsonObject>())
                foreach (var c in new[] { (string?)p["from"], (string?)p["source"] }.OfType<string>())
                    known.TryAdd(c, ReleaseBuild.Tickets(p));
            parser = new ReleaseKeys(projects.Distinct(O));
        }

        public JsonObject Info(string top, string sha, Dictionary<string, JsonObject> onBranch)
        {
            var parts = (ReleaseGit.Run(top, ["log", "-1", "--format=%s%x1f%B", sha]) ?? "").Split('\x1f');
            var tickets = onBranch.TryGetValue(sha, out var p) ? ReleaseBuild.Tickets(p)
                : known.TryGetValue(sha, out var k) ? k : parser.In(parts.Length > 1 ? parts[1] : "");
            return new JsonObject
            {
                ["commit"] = sha, ["short"] = ReleaseBuild.Short(sha), ["subject"] = parts[0].Trim(),
                ["tickets"] = new JsonArray([.. tickets.Select(t => (JsonNode)t)]),
            };
        }
    }

    /// <summary>The summary in plain words, with the four choices (D614), the fifth under a cap (D628), and the AI's words, advice
    /// and rewrite once checked (layer 5). <paramref name="choices"/> false: the clashes only (the adviser's input).</summary>
    public static string Markdown(JsonObject c, JsonObject state, bool choices = true)
    {
        var sb = new StringBuilder();
        var tickets = string.Join(", ", c["tickets"]!.AsArray().Select(t => (string)t!));
        var target = (string)state["target"]!["ref"]!;
        sb.Append($"## Stopped: a conflict on `{c["short"]}` ({(tickets.Length > 0 ? tickets : "no ticket")})\n\n");
        sb.Append($"Building `{state["branch"]}` for `{target}`: cherry-picking `{c["short"]}` \"{c["subject"]}\"");
        if ((string?)c["source"] is { } source) sb.Append($" (first picked from `{ReleaseBuild.Short(source)}`)");
        sb.Append($" clashed with {WithWords((string)c["with"]!, target)}. Nothing is pushed; the branch waits in `{state["worktree"]}`.\n\n");
        foreach (var f in c["files"]!.AsArray().OfType<JsonObject>())
            foreach (var x in f["clashes"]!.AsArray().OfType<JsonObject>())
            {
                sb.Append($"- **`{f["path"]}`**, {Lines(x["branch"]!, "on the branch")}, {Lines(x["commit"]!, "in the commit")}");
                if ((string?)x["what"] is { } what) sb.Append($" ({what})");
                sb.Append($": with {WithWords((string)x["with"]!, target)}.");
                if (x["last"] is JsonObject last) sb.Append($" The branch's lines were last changed by `{last["short"]}` \"{last["subject"]}\"{Keys(last)}.");
                if (x["leftOut"] is JsonObject left) sb.Append($" The commit was written on `{left["short"]}` \"{left["subject"]}\"{Keys(left)}, which this release leaves out.");
                sb.Append('\n');
            }
        if (!choices) return sb.ToString();
        Advice(sb, c);
        sb.Append("\n**Your choice:**\n\n");
        foreach (var ch in Choices(c))
        {
            sb.Append($"- {Capital((string)ch["what"]!)}: `{ch["command"]}`");
            if (ch["dependants"] is JsonArray { Count: > 0 } d) sb.Append($". After it, {string.Join(", ", d.Select(x => (string)x!))} {ReleaseBuild.Verb(d.Count)} the same files");
            sb.Append('\n');
        }
        if (c["notBySide"] is JsonArray { Count: > 0 } n)
            sb.Append($"\nTaking one side isn't offered: {string.Join(", ", n.Select(x => $"`{x}`"))} was deleted on one side.\n");
        Rewritten(sb, c, state);
        return sb.ToString();
    }

    /// <summary>D628: the stop before a ticket <c>--rewrite</c> named, with its two choices and, once made, the rewrite's checks.</summary>
    public static string RewriteMarkdown(JsonObject c, JsonObject state)
    {
        var sb = new StringBuilder();
        var key = (string)c["ticket"]!;
        sb.Append($"## Stopped before {key}, for its rewrite\n\n");
        sb.Append($"Building `{state["branch"]}` for `{state["target"]!["ref"]}`: {key} goes without {c["needs"]} ({c["why"]}), so its change is to be rewritten onto the " +
            $"target's code by AI before `{c["short"]}` \"{c["subject"]}\" is picked (D628). Nothing is pushed; the branch waits in `{state["worktree"]}`.\n\n**Your choice:**\n\n");
        foreach (var ch in Choices(c)) sb.Append($"- {Capital((string)ch["what"]!)}: `{ch["command"]}`\n");
        Rewritten(sb, c, state);
        return sb.ToString();
    }

    /// <summary>Layer 5: what each side does and the recommendation, each kept by code's check (D614 (4), D629).</summary>
    static void Advice(StringBuilder sb, JsonObject c)
    {
        if (c["advice"] is not JsonObject advice) return;
        if (advice["sides"] is JsonObject sides && sides.Count > 0)
        {
            sb.Append("\n**What each side does (by AI, each tied to a changed line):**\n\n");
            if (sides["branch"] is JsonObject b) sb.Append($"- On the branch: {b["text"]} ({ReleaseAi.Cites(b["cites"])})\n");
            if (sides["commit"] is JsonObject m) sb.Append($"- In the commit: {m["text"]} ({ReleaseAi.Cites(m["cites"])})\n");
        }
        if (advice["recommendation"] is JsonObject rec)
        {
            var what = c["choices"]!.AsArray().OfType<JsonObject>().FirstOrDefault(x => (string)x["choice"]! == (string)rec["choice"]!)?["what"];
            sb.Append($"\n{ReleaseAi.Recommended(rec, what is null ? (string)rec["choice"]! : (string)what!)}. You decide.\n");
        }
        else sb.Append("\nNo recommendation kept: the AI's didn't pass code's check, so the choices are shown bare.\n");
    }

    /// <summary>D628 (3): the checked rewrite, for the person to read beside the original.</summary>
    static void Rewritten(StringBuilder sb, JsonObject c, JsonObject state)
    {
        if (c["rewrite"] is not JsonObject r) return;
        if ((string)r["result"]! == "notPossible") { NotPossible(sb, r, state); return; }
        var passed = (string)r["result"]! == "passed";
        sb.Append($"\n**The AI's rewrite of {r["ticket"]}: {(passed ? "passed code's four checks" : "failed code's checks, so it isn't offered")}.** {r["summary"]}\n\n");
        foreach (var x in r["checks"]!.AsArray().OfType<JsonObject>())
            sb.Append($"- {((string)x["result"]! is "failed" ? "❌" : "✅")} {x["check"]}: {x["detail"]}\n");
        if (passed)
            sb.Append($"\nRead it beside the original (`git -C {r["scratch"]} diff --cached HEAD`, and `git show {string.Join(" ", r["from"]!.AsArray().Select(f => ReleaseBuild.Short((string)f!)))}`): " +
                $"accept it with `stangent release continue --rewrite --branch {state["branch"]}`, or reject it with `stangent release drop {r["ticket"]} --branch {state["branch"]}`.\n");
    }

    /// <summary>RL.3: the adapter said the ticket can't be written without the other one: never offered; hold it back or add the other.</summary>
    static void NotPossible(StringBuilder sb, JsonObject r, JsonObject state)
    {
        var key = (string)r["ticket"]!;
        var branch = (string)state["branch"]!;
        var needs = state["stopped"] is JsonObject s ? ReleaseRewrite.NeedsKeys(state, s) : [];
        var other = needs.Count == 0 ? "the ticket it was built on" : string.Join(", ", needs);
        // Fresh check: the release planned again keeps every ticket still in it, not just these two.
        var all = state["tickets"]!.AsArray().OfType<JsonObject>().Where(t => (bool)t["in"]!).Select(t => (string)t["key"]!)
            .Concat(needs.Count == 0 ? ["<the other>"] : needs).Distinct(StringComparer.Ordinal);
        sb.Append($"\n**The AI's rewrite of {key}: it can't be rewritten without {other}, so it isn't offered.** {r["summary"]}\n\n");
        sb.Append($"Hold {key} back: `stangent release drop {key} --branch {branch}`; or add {other} to the release, planning it again with every ticket: " +
            $"`stangent release plan {string.Join(" ", all)} --source {state["source"]!["ref"]} --to {state["target"]!["ref"]}`.\n");
    }

    /// <summary>The stop's choices as words; once a rewrite was made at this stop (passed, failed or not possible), the choice to
    /// make one is gone: it isn't made again, and what was made is shown below with what to do.</summary>
    static IEnumerable<JsonObject> Choices(JsonObject c) =>
        c["choices"]!.AsArray().OfType<JsonObject>().Where(ch => c["rewrite"] is null || (string)ch["choice"]! != "rewrite");

    internal static string WithWords(string with, string target) => with switch
    {
        "release" => "an earlier commit of this release",
        "leftOut" => "a ticket this release leaves out",
        _ => $"work already on `{target}`",
    };

    static string Lines(JsonNode r, string where) => (int)r["count"]! switch
    {
        0 => $"no line {where}",
        1 => $"line {r["from"]} {where}",
        _ => $"lines {r["from"]}–{r["to"]} {where}",
    };

    static string Keys(JsonNode c) => c["tickets"]!.AsArray().Count is 0 ? ", naming no ticket" : $" ({string.Join(", ", c["tickets"]!.AsArray().Select(t => (string)t!))})";

    static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
