using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Tickets.Ci;
using Stangent.Tickets.Proof;

namespace Stangent.Tickets.Release;

/// <summary>
/// <c>stangent release build | continue | drop</c>, Phase 7b layer 2 (D614, D616, D617, D619, D633): the release branch made
/// locally from a plan, in a worktree of its own under <c>.stangent/releases/</c> (the person's checkout is never touched),
/// the plan's commits cherry-picked with <c>-x</c> in the source's order; a conflict stops with a summary by code and four
/// choices; the full suite on the branch; the release check and the record. Nothing is pushed: layer 3 pushes.
/// </summary>
public static partial class ReleaseBuild
{
    /// <summary>What a build runs that tests replace: the suite's runner, Phase 6's review of the branch against its target
    /// (target ref, branch → its Markdown and headline), the clock, and a progress log.</summary>
    public sealed record Hooks(ICommandRunner Runner, Func<string, string, BranchReview?>? Review = null, TimeProvider? Time = null, Action<string>? Log = null);

    /// <summary>Phase 6's review of the branch as the release check shows it (bar 6): its Markdown, its one-line summary, its ⚠
    /// line when an input was made at another commit, and whether it found anything worth checking. A review that found nothing
    /// folds into the check's details; the ⚠ line goes up top either way.</summary>
    public sealed record BranchReview(string Markdown, string? Summary = null, string? Stale = null, bool Found = false)
    {
        public static implicit operator BranchReview(string markdown) => new(markdown);
    }

    /// <param name="Target">The branch the release goes into (<c>--to</c>).</param>
    /// <param name="Plan">Layer 1's plan (<c>release plan</c>'s result); null for a promotion.</param>
    /// <param name="Promote">A promotion (D617 (3)): the tested release branch whose commits a separate prod branch copies.</param>
    /// <param name="Hold">D627: tickets held back, each with why.</param>
    /// <param name="Without">D627: tickets released without the left-out ticket a finding names, each with why.</param>
    /// <param name="Commits">D615: commits naming no ticket, added by id.</param>
    /// <param name="Branches">D617: shared or separate, over <c>release.branches</c>.</param>
    /// <param name="Rewrite">D628: tickets released without the left-out ticket a finding names, their change rewritten onto the
    /// target by AI (layer 5): the build stops before each one's first commit for <c>release-run.sh rewrite</c>. Needs a cap.</param>
    /// <param name="MaxCost">D126, D647 (2): the release's cap for its AI steps, over <c>release.maxCost</c>; none chosen, no AI
    /// step and no rewrite.</param>
    public sealed record Options(string Target, JsonObject? Plan = null, string? Promote = null,
        IReadOnlyDictionary<string, string>? Hold = null, IReadOnlyDictionary<string, string>? Without = null,
        IReadOnlyList<string>? Commits = null, string? Branch = null, string? Branches = null, DateOnly? Date = null,
        IReadOnlyDictionary<string, string>? Rewrite = null, string? MaxCost = null);

    static readonly StringComparer O = StringComparer.Ordinal;
    public const string Pending = "pending", Applied = "applied", Dropped = "dropped";

    /// <summary>Makes the branch and picks until it is built or a conflict stops it.</summary>
    public static JsonObject Start(StangentRepo repo, Options o, Hooks h)
    {
        var root = repo.Root;
        var mode = o.Branches ?? repo.Config.Release.Branches;
        if (mode is not ("shared" or "separate")) throw new StangentException("usage", $"--branches is shared or separate, not '{mode}'.", ExitCodes.Usage);
        var date = o.Date ?? DateOnly.FromDateTime((h.Time ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        var state = o.Promote is not null ? Promotion(repo, o, mode) : FromPlan(repo, o, mode);
        var target = (string)state["target"]!["ref"]!;
        // Layer 5 (D647 (2)): the release's ledger and cap; a rewrite asked for with no cap is refused before anything is made.
        var aiId = ReleaseAi.IdOfState(state);
        var cap = ReleaseAi.Resolve(repo, ReleaseAi.Dir(root, aiId), o.MaxCost);
        if (cap is null && (o.Rewrite?.Count ?? 0) > 0)
            throw new StangentException("no_cap", $"--rewrite is an AI step and runs only under a cost cap (D628 (5)): {ReleaseAi.NoCapHint}.", ExitCodes.Usage);
        state["ai"] = new JsonObject { ["id"] = aiId, ["cap"] = cap?.Text };

        var branch = o.Branch ?? (mode == "shared" && o.Promote is null
            ? $"release/{date:yyyy-MM-dd}"
            : $"release/{target[(target.LastIndexOf('/') + 1)..]}-{date:yyyy-MM-dd}");
        if (!branch.StartsWith("release/", StringComparison.Ordinal) || ReleaseGit.Run(root, ["check-ref-format", "--branch", branch]) is null)
            throw new StangentException("usage", $"'{branch}' isn't a branch name Stangent makes: a release branch is release/<name> (D618).", ExitCodes.Usage);
        if (ReleaseGit.Run(root, ["rev-parse", "--verify", "--quiet", "refs/heads/" + branch]) is not null)
            throw new StangentException("branch_exists", $"{branch} already exists. Stangent never reuses or moves a release branch: name another with --branch, " +
                "or carry on the one stopped with `stangent release continue`.", ExitCodes.Usage);

        var slug = branch.Replace('/', '-');
        var dir = Dir(root, slug);
        var worktree = Path.Combine(dir, "worktree");
        if (Directory.Exists(dir))
        {
            // A run that never made its branch (stopped before, or the branch deleted since): its folder is cleared.
            ReleaseGit.Run(root, ["worktree", "remove", "--force", worktree]);
            Directory.Delete(dir, recursive: true);
            ReleaseGit.Run(root, ["worktree", "prune"]);
        }
        Directory.CreateDirectory(dir);
        var made = ReleaseGit.Exec(root, ["worktree", "add", "-q", "-b", branch, worktree, (string)state["base"]!]);
        if (made.Code != 0) throw new StangentException("git_failed", $"git worktree add {branch} failed: {made.Err.Trim()}", ExitCodes.Failed);

        state["schemaVersion"] = 1;
        state["branch"] = branch;
        state["slug"] = slug;
        state["mode"] = mode;
        state["date"] = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        state["worktree"] = Path.GetRelativePath(root, worktree).Replace('\\', '/');
        state["prefix"] = ReleaseGit.Run(root, ["rev-parse", "--show-prefix"])?.Trim() ?? "";
        state["conflicts"] = new JsonArray();
        state["stopped"] = null;
        StateChanges.Apply(root, state, StateKinds.ReleaseBuild, slug, "building", StateActor.Code("release build"), $"{branch} from {Short((string)state["base"]!)}");
        Save(root, state);
        h.Log?.Invoke($"release: {branch} cut from {state["baseRef"]} at {Short((string)state["base"]!)} in {state["worktree"]}");
        return Advance(repo, state, h);
    }

    /// <summary>A release from layer 1's plan: the picks, the tickets in and out, the dependency findings answered (D627).</summary>
    static JsonObject FromPlan(StangentRepo repo, Options o, string mode)
    {
        var root = repo.Root;
        var plan = o.Plan ?? throw new StangentException("usage", "release build needs a plan: ticket keys with --source, or --plan <file> (release plan's JSON).", ExitCodes.Usage);
        if ((int?)plan["schemaVersion"] != 1 || plan["picked"] is not JsonArray || plan["target"]?["commit"] is null)
            throw new StangentException("usage", "That isn't a release plan: give `stangent release plan … ` JSON (its result).", ExitCodes.Usage);
        var targetRef = (string)plan["target"]!["ref"]!;
        var sourceRef = (string)plan["source"]!["ref"]!;
        if (o.Target != targetRef) throw new StangentException("usage", $"The plan is for {targetRef}, not {o.Target}.", ExitCodes.Usage);
        // A saved plan is read against the branches as they were: if either moved, the plan says something else now.
        foreach (var (side, option) in new[] { ("target", "--to"), ("source", "--source") })
        {
            var now = ReleaseGit.Resolve(root, (string)plan[side]!["ref"]!, option);
            if (now != (string)plan[side]!["commit"]!)
                throw new StangentException("plan_stale", $"{plan[side]!["ref"]} has moved since the plan ({Short((string)plan[side]!["commit"]!)} → {Short(now)}): make the plan again.", ExitCodes.Failed);
        }
        var keys = plan["keys"]!.AsArray().Select(k => (string)k!).ToList();
        var hold = o.Hold ?? new Dictionary<string, string>();
        var without = o.Without ?? new Dictionary<string, string>();
        var rewrite = o.Rewrite ?? new Dictionary<string, string>();
        foreach (var k in hold.Keys.Concat(without.Keys).Concat(rewrite.Keys))
            if (!keys.Contains(k)) throw new StangentException("usage", $"{k} isn't in this release ({string.Join(", ", keys)}).", ExitCodes.Usage);
        foreach (var k in hold.Keys.Intersect(without.Keys).Concat(hold.Keys.Intersect(rewrite.Keys)).Concat(without.Keys.Intersect(rewrite.Keys)).Distinct())
            throw new StangentException("usage", $"{k} is given two of --hold, --without and --rewrite: pick one.", ExitCodes.Usage);

        // D627: every dependency finding needs the person's choice before anything is made.
        var findings = plan["dependencies"]?["findings"]?.AsArray().OfType<JsonObject>().ToList() ?? [];
        bool Chosen(string t) => hold.ContainsKey(t) || without.ContainsKey(t) || rewrite.ContainsKey(t);
        var open = findings.Where(f => !Chosen((string)f["ticket"]!)).ToList();
        if (open.Count > 0)
            throw new StangentException("decision_needed",
                $"{open.Count} dependency finding(s) need your choice first (D627): add the left-out ticket to the keys, --hold <KEY>=<why>, --without <KEY>=<why>, " +
                "or with a cost cap --rewrite <KEY>=<why> (D628).",
                ExitCodes.Usage,
                [.. open.Select(f => $"{f["ticket"]} needs {f["needs"]} ({f["kind"]}): {f["to"]?["name"]}")]);
        // D629 (3): the AI's kept recommendation on each finding, beside the person's choice.
        var advice = ReleaseAi.PlanAdvice(repo, plan).OfType<JsonObject>().ToDictionary(r => (string)r["item"]!, StringComparer.Ordinal);
        var decisions = new JsonArray([.. findings.Select((f, i) =>
        {
            var t = (string)f["ticket"]!;
            var (choice, why) = hold.TryGetValue(t, out var h) ? ("hold", h) : rewrite.TryGetValue(t, out var r) ? ("rewrite", r) : ("without", without[t]);
            var d = new JsonObject { ["ticket"] = t, ["needs"] = (string)f["needs"]!, ["kind"] = (string)f["kind"]!, ["choice"] = choice, ["why"] = why };
            if (advice.TryGetValue($"finding-{i + 1}", out var rec))
                d["recommendation"] = new JsonObject { ["choice"] = rec["choice"]!.DeepClone(), ["why"] = rec["why"]!.DeepClone(), ["cites"] = rec["cites"]!.DeepClone() };
            if (choice == "rewrite") d["rewrite"] = null;
            return (JsonNode)d;
        })]);

        // The source's order (D616): parents before children.
        var source = (string)plan["source"]!["commit"]!;
        var target = (string)plan["target"]!["commit"]!;
        var order = ReleaseGit.RunOrFail(root, "rev-list", "--reverse", "--topo-order", "--no-merges", source, "^" + target)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Select((s, i) => (s, i)).ToDictionary(x => x.s, x => x.i, O);
        var picks = new List<JsonObject>();
        foreach (var p in plan["picked"]!.AsArray().OfType<JsonObject>())
        {
            var tickets = p["tickets"]!.AsArray().Select(t => (string)t!).Where(t => !hold.ContainsKey(t)).ToList();
            if (tickets.Count == 0) continue;
            picks.Add(Pick((string)p["commit"]!, (string)p["subject"]!, tickets, x: true));
        }
        foreach (var c in o.Commits ?? [])
        {
            var sha = ReleaseGit.Resolve(root, c, "--commit");
            if (!order.ContainsKey(sha)) throw new StangentException("usage", $"--commit {c} isn't a commit on {sourceRef} that {targetRef} lacks (merges are never picked).", ExitCodes.Usage);
            if (picks.Any(p => (string)p["from"]! == sha)) continue;
            picks.Add(Pick(sha, ReleaseGit.RunOrFail(root, "log", "-1", "--format=%s", sha).Trim(), [], x: true));
        }
        picks.Sort((a, b) => order[(string)a["from"]!].CompareTo(order[(string)b["from"]!]));

        var ticketList = new JsonArray();
        foreach (var t in plan["tickets"]!.AsArray().OfType<JsonObject>())
        {
            var key = (string)t["key"]!;
            var status = (string)t["status"]!;
            string? why = hold.TryGetValue(key, out var h) ? $"held back: {h}"
                : status == "notFound" ? $"named by no commit on {sourceRef} or {targetRef}"
                : status == "onTarget" ? $"already on {targetRef}"
                : null;
            ticketList.Add(new JsonObject { ["key"] = key, ["title"] = (string?)t["title"], ["in"] = why is null, ["why"] = why });
        }

        var baseRef = mode == "shared" ? repo.Config.Release.Prod : targetRef;
        return new JsonObject
        {
            ["kind"] = (string?)plan["kind"] ?? "release",
            ["target"] = new JsonObject { ["ref"] = targetRef, ["commit"] = target },
            ["source"] = new JsonObject { ["ref"] = sourceRef, ["commit"] = source },
            ["baseRef"] = baseRef,
            ["base"] = mode == "shared" ? ReleaseGit.Resolve(root, baseRef, "release.prod") : target,
            ["plan"] = plan.DeepClone(),
            ["promotes"] = null,
            ["picks"] = new JsonArray([.. picks]),
            ["tickets"] = ticketList,
            ["decisions"] = decisions,
            ["rewriteKeys"] = new JsonArray([.. rewrite.Keys.Order(StringComparer.Ordinal).Select(k => (JsonNode)k)]),
        };
    }

    /// <summary>
    /// D621, D637 (7): the target's own changes the source lacks (by change: a hotfix on uat, a conflict fix), brought back. The
    /// person running it is the yes. A branch <c>release/back-merge-&lt;from&gt;-&lt;date&gt;</c> cut from <paramref name="into"/>,
    /// those commits cherry-picked with <c>-x</c>, then exactly a build: a conflict stops with its summary, the suite, the check,
    /// a record of kind <c>backMerge</c>. <c>release open</c> then opens its MR into <paramref name="into"/>.
    /// </summary>
    public static JsonObject BackMerge(StangentRepo repo, string from, string into, DateOnly? date, Hooks h)
    {
        var root = repo.Root;
        var fromSha = ReleaseGit.Resolve(root, from, "--from");
        var intoSha = ReleaseGit.Resolve(root, into, "--into");
        var commits = ReleaseGit.Commits(root, intoSha, fromSha);
        // A release MR squash-merged into the target is one commit no patch id matches, but it came from the source: its subject is
        // the MR's title Stangent wrote ("Release release/… into …", "Back-merge … into …"), so it is left out (fresh check).
        var own = ReleaseGit.OneSide(root, intoSha, fromSha, right: true).Where(c => !c.Equivalent && commits.TryGetValue(c.Sha, out var rc) && !rc.IsMerge)
            .Select(c => commits[c.Sha])
            .Where(c => !c.Subject.StartsWith("Release release/", StringComparison.Ordinal) && !c.Subject.StartsWith("Back-merge ", StringComparison.Ordinal)).ToList();
        if (own.Count == 0)
            throw new StangentException("nothing_to_back_merge", $"{from} holds no change {into} lacks (compared by change): nothing to bring back.", ExitCodes.NotFound);
        var parser = new ReleaseKeys(repo.Config.Tickets.Projects);
        var picked = new JsonArray();
        var bare = new List<string>();
        var keys = new List<string>();
        foreach (var c in own)
        {
            var named = parser.In(c.Message);
            if (named.Count == 0) { bare.Add(c.Sha); continue; }
            picked.Add(new JsonObject { ["commit"] = c.Sha, ["subject"] = c.Subject, ["tickets"] = new JsonArray([.. named.Select(k => (JsonNode)k)]) });
            keys.AddRange(named.Where(k => !keys.Contains(k)));
        }
        var plan = new JsonObject
        {
            ["schemaVersion"] = 1, ["kind"] = "backMerge",
            ["source"] = new JsonObject { ["ref"] = from, ["commit"] = fromSha },
            ["target"] = new JsonObject { ["ref"] = into, ["commit"] = intoSha },
            ["keys"] = new JsonArray([.. keys.Select(k => (JsonNode)k)]),
            ["picked"] = picked,
            ["tickets"] = new JsonArray([.. keys.Select(k => (JsonNode)new JsonObject { ["key"] = k, ["title"] = null, ["status"] = "ready" })]),
            ["dependencies"] = new JsonObject { ["findings"] = new JsonArray(), ["skipped"] = $"a back-merge brings {from}'s own changes back into {into}; no dependency check" },
            ["targetOnly"] = new JsonArray(),
        };
        var day = date ?? DateOnly.FromDateTime((h.Time ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        return Start(repo, new Options(into, plan, Commits: bare, Branch: $"release/back-merge-{from[(from.LastIndexOf('/') + 1)..]}-{day:yyyy-MM-dd}",
            Branches: "separate", Date: day), h);
    }

    /// <summary>D617 (3): a separate prod branch copies the tested release branch's commits, never the source's again.</summary>
    static JsonObject Promotion(StangentRepo repo, Options o, string mode)
    {
        var root = repo.Root;
        if (mode != "separate")
            throw new StangentException("usage", "With shared release branches (release.branches: shared) prod gets the same tested branch: nothing to build here; " +
                "its MR into prod opens with layer 3 (D617).", ExitCodes.Usage);
        var tested = o.Promote!;
        var head = ReleaseGit.Resolve(root, tested, "--promote");
        var (recordPath, record) = ReleaseRecord.FindByBranch(root, tested)
            ?? throw new StangentException("not_found", $"No release record names {tested} under specs/releases/: build it with `stangent release build` first.", ExitCodes.NotFound);
        if ((string)record["branch"]!["head"]! != head)
            throw new StangentException("record_stale", $"{tested} has moved since its record ({Short((string)record["branch"]!["head"]!)} → {Short(head)}): " +
                "prod copies only what was tested, so build and test it again first.", ExitCodes.Failed);
        var target = ReleaseGit.Resolve(root, o.Target, "--to");
        var hold = o.Hold ?? new Dictionary<string, string>();
        var tickets = new JsonArray();
        foreach (var t in record["tickets"]!.AsArray().OfType<JsonObject>())
        {
            var key = (string)t["key"]!;
            var why = hold.TryGetValue(key, out var h) ? $"held back: {h}" : (bool)t["in"]! ? null : $"not on {tested}: {t["why"]}";
            tickets.Add(new JsonObject { ["key"] = key, ["title"] = (string?)t["title"], ["in"] = why is null, ["why"] = why });
        }
        foreach (var k in hold.Keys)
            if (!tickets.Any(t => (string)t!["key"]! == k)) throw new StangentException("usage", $"{k} isn't on {tested}.", ExitCodes.Usage);
        var picks = new List<JsonObject>();
        foreach (var c in record["commits"]!.AsArray().OfType<JsonObject>())
        {
            var keys = c["tickets"]!.AsArray().Select(t => (string)t!).ToList();
            var left = keys.Where(k => !hold.ContainsKey(k)).ToList();
            // Copied from the tested branch's commit, which its -x line names and the comparison reads (never dev's again). A held
            // ticket's commit stays in the list as dropped, so the comparison names it as not copied (fresh check).
            var held = keys.Count > 0 && left.Count == 0;
            picks.Add(Pick((string)c["commit"]!, (string)c["subject"]!, held ? keys : left, x: true, held ? Dropped : Pending));
        }
        return new JsonObject
        {
            ["kind"] = "promotion",
            ["target"] = new JsonObject { ["ref"] = o.Target, ["commit"] = target },
            ["source"] = new JsonObject { ["ref"] = tested, ["commit"] = head },
            ["baseRef"] = o.Target,
            ["base"] = target,
            ["plan"] = null,
            ["promotes"] = new JsonObject { ["branch"] = tested, ["record"] = recordPath, ["base"] = (string)record["branch"]!["base"]!, ["migrations"] = record["migrations"]!.DeepClone() },
            ["picks"] = new JsonArray([.. picks]),
            ["tickets"] = tickets,
            ["decisions"] = new JsonArray(),
        };
    }

    static JsonObject Pick(string from, string subject, List<string> tickets, bool x, string status = Pending) => new()
    {
        ["from"] = from, ["subject"] = subject, ["tickets"] = new JsonArray([.. tickets.Select(t => (JsonNode)t)]),
        ["x"] = x, ["status"] = status, ["commit"] = null, ["conflict"] = null,
    };

    /// <summary>Cherry-picks every pending commit in order (D616); stops at the first conflict (D614); else finishes.</summary>
    static JsonObject Advance(StangentRepo repo, JsonObject state, Hooks h)
    {
        var root = repo.Root;
        var top = Top(root, state);
        var picks = state["picks"]!.AsArray().OfType<JsonObject>().ToList();
        for (var i = 0; i < picks.Count; i++)
        {
            var p = picks[i];
            if ((string)p["status"]! != Pending) continue;
            var from = (string)p["from"]!;
            // D628: a ticket to be rewritten stops before its first commit, for the rewrite on a scratch copy.
            if (RewriteStop(state, p, i) is { } stop)
            {
                stop["stop"] = NextStop(state);
                state["stopped"] = stop;
                StateChanges.Apply(root, state, StateKinds.ReleaseBuild, (string)state["slug"]!, "stopped", StateActor.Code("release build"),
                    $"before {stop["ticket"]}'s commits, for its rewrite");
                Save(root, state);
                h.Log?.Invoke($"release: stopped before {stop["ticket"]} for its rewrite (plugin/scripts/release-run.sh rewrite)");
                return Result(root, state);
            }
            // diff3 markers carry the commit's own base, which says whether the clash is with a left-out ticket.
            List<string> args = ["-c", "merge.conflictStyle=diff3", "cherry-pick", "--allow-empty", "--keep-redundant-commits"];
            if ((bool)p["x"]!) args.Add("-x");
            args.Add(from);
            var r = ReleaseGit.Exec(top, args);
            if (r.Code != 0)
            {
                if (Unmerged(top).Count > 0)
                {
                    var summary = ReleaseConflict.Summarize(repo, state, i, top);
                    summary["stop"] = NextStop(state);
                    state["stopped"] = summary;
                    StateChanges.Apply(root, state, StateKinds.ReleaseBuild, (string)state["slug"]!, "stopped", StateActor.Code("release build"),
                        $"conflict on {Short(from)} ({string.Join(", ", Tickets(p))})");
                    Save(root, state);
                    h.Log?.Invoke($"release: conflict on {Short(from)}, stopped for your choice");
                    return Result(root, state);
                }
                if (!InProgress(top)) throw new StangentException("git_failed", $"git cherry-pick {Short(from)} failed: {r.Err.Trim()}", ExitCodes.Failed);
                Commit(top, p);
            }
            p["status"] = Applied;
            p["commit"] = Head(top);
            Save(root, state);
        }
        return Finish(repo, state, h);
    }

    /// <summary>Each stop's own number in the build, so an AI step made at one stop is never taken for the next one at the same
    /// commit (a ticket dropped there makes the stop again, its advice and rewrite gone: fresh check).</summary>
    static int NextStop(JsonObject state)
    {
        var n = ((int?)state["stops"] ?? 0) + 1;
        state["stops"] = n;
        return n;
    }

    /// <summary>D628: the stop before a ticket <c>--rewrite</c> named, at its first commit still to pick; null for any other pick.</summary>
    static JsonObject? RewriteStop(JsonObject state, JsonObject pick, int index)
    {
        var keys = (state["rewriteKeys"] as JsonArray ?? []).Select(k => (string)k!).ToHashSet(O);
        var key = Tickets(pick).FirstOrDefault(keys.Contains);
        if (key is null) return null;
        var decisions = state["decisions"]!.AsArray().OfType<JsonObject>().Where(d => (string)d["ticket"]! == key && (string)d["choice"]! == "rewrite").ToList();
        if (decisions.Any(d => d["rewrite"] is not null)) return null;
        var branch = (string)state["branch"]!;
        var from = (string)pick["from"]!;
        return new JsonObject
        {
            ["kind"] = "rewrite", ["pick"] = index, ["from"] = from, ["short"] = Short(from), ["subject"] = (string)pick["subject"]!,
            ["tickets"] = pick["tickets"]!.DeepClone(), ["ticket"] = key,
            ["needs"] = string.Join(", ", decisions.Select(d => (string)d["needs"]!).Distinct(O)),
            ["why"] = string.Join("; ", decisions.Select(d => (string)d["why"]!).Distinct(O)),
            ["choices"] = new JsonArray(
                new JsonObject
                {
                    ["choice"] = "rewrite", ["what"] = $"rewrite {key}'s change onto `{state["target"]!["ref"]}`'s code by AI on a scratch copy (paid, under the cap), checked by code; then accept it or drop {key}",
                    ["command"] = $"plugin/scripts/release-run.sh rewrite --branch {branch}",
                },
                new JsonObject { ["choice"] = "drop", ["what"] = $"hold {key} back after all", ["command"] = $"stangent release drop {key} --branch {branch}" }),
        };
    }

    /// <summary>
    /// D614 (3), the three choices that carry on from the stopped commit: <paramref name="take"/> <c>ticket</c> takes the
    /// commit's side of every clash, <c>target</c> keeps the branch's (both through <c>git merge-file</c> on the three versions,
    /// the rest of each file merged as git did), null after the person fixed the files by hand.
    /// </summary>
    public static JsonObject Continue(StangentRepo repo, string? branch, string? take, Hooks h)
    {
        var root = repo.Root;
        var state = Load(root, branch);
        if ((string)state["state"]! != "stopped" || state["stopped"] is not JsonObject stopped)
            throw new StangentException("not_stopped", $"{state["branch"]} isn't stopped on a conflict: it is {state["state"]}.", ExitCodes.Usage);
        if ((string?)stopped["kind"] == "rewrite")
            throw new StangentException("not_conflict", $"{state["branch"]} stopped before {stopped["ticket"]} for its rewrite, not on a conflict: run plugin/scripts/release-run.sh rewrite, " +
                $"then `stangent release continue --rewrite`, or `stangent release drop {stopped["ticket"]}`.", ExitCodes.Usage);
        if (take is not (null or "ticket" or "target")) throw new StangentException("usage", "--take is ticket or target; leave it out after fixing the files by hand.", ExitCodes.Usage);
        var top = Top(root, state);
        var index = (int)stopped["pick"]!;
        var pick = state["picks"]![index]!.AsObject();
        var files = stopped["files"]!.AsArray().Select(f => (string)f!["path"]!).ToList();
        if (take is not null)
        {
            if (stopped["bySide"] is JsonValue v && !(bool)v)
                throw new StangentException("not_by_side", "A file in this conflict was deleted on one side, so there's no side to take line by line: fix it by hand, or drop the ticket.", ExitCodes.Usage, [.. stopped["notBySide"]!.AsArray().Select(f => (string)f!)]);
            foreach (var file in Unmerged(top)) TakeSide(top, file, take == "ticket" ? "--theirs" : "--ours");
        }
        else
        {
            // By hand: every file of the conflict must hold no marker left.
            var left = files.SelectMany(f => Markers(top, f).Select(l => $"{f}:{l}")).ToList();
            if (left.Count > 0)
                throw new StangentException("conflict_left", $"{left.Count} conflict marker(s) are still in the files: fix them in {state["worktree"]}, then run this again.", ExitCodes.Usage, left);
            foreach (var f in files.Where(f => Unmerged(top).Contains(f))) Git(top, "add", "-A", "--", f);
        }
        var still = Unmerged(top);
        if (still.Count > 0) throw new StangentException("conflict_left", $"{still.Count} file(s) still unmerged: fix them by hand, `git add` them in {state["worktree"]}, then run this again.", ExitCodes.Usage, still);
        Commit(top, pick);
        pick["status"] = Applied;
        pick["commit"] = Head(top);
        pick["conflict"] = take ?? "hand";
        Settle(state, stopped, take ?? "hand");
        StateChanges.Apply(root, state, StateKinds.ReleaseBuild, (string)state["slug"]!, "building", StateActor.Code("release continue"),
            $"{Short((string)pick["from"]!)}: {(take is null ? "fixed by hand" : take == "ticket" ? "the ticket's version taken" : "the target's version kept")}");
        Save(root, state);
        return Advance(repo, state, h);
    }

    /// <summary>
    /// D614 (3): drop a ticket from the release, stopped or built. Its commits come off the branch: the branch goes back to
    /// before the first of them and the later picks are applied again as they were, their conflict fixes kept. A commit that
    /// also names a ticket still in the release stays with it. The tickets after it that change the same files are named.
    /// </summary>
    public static JsonObject Drop(StangentRepo repo, string key, string? branch, string? why, Hooks h)
    {
        var root = repo.Root;
        var state = Load(root, branch);
        var top = Top(root, state);
        var picks = state["picks"]!.AsArray().OfType<JsonObject>().ToList();
        var ticket = state["tickets"]!.AsArray().OfType<JsonObject>().FirstOrDefault(t => (string)t["key"]! == key);
        if (ticket is null || !(bool)ticket["in"]!) throw new StangentException("usage", $"{key} isn't in {state["branch"]}.", ExitCodes.Usage);
        var stopped = state["stopped"] as JsonObject;
        if (stopped is not null)
        {
            ReleaseGit.Exec(top, ["cherry-pick", "--abort"]);
            state["stopped"] = null;
        }

        var mine = picks.Select((p, i) => (p, i)).Where(x => (string)x.p["status"]! != Dropped && Tickets(x.p).Contains(key)).ToList();
        var dependants = Dependants(top, picks, mine.Select(m => m.i).ToList(), key);
        var first = -1;
        foreach (var (p, i) in mine)
        {
            var others = Tickets(p).Where(t => t != key).ToList();
            p["tickets"] = new JsonArray([.. others.Select(t => (JsonNode)t)]);
            if (others.Count > 0) continue;   // shared with a ticket still in: it stays
            if ((string)p["status"]! == Applied && first < 0) first = i;
            p["status"] = Dropped;
        }
        if (first >= 0)
        {
            // Back to before the first commit dropped; every later one applied is applied again from its branch copy, which
            // holds its conflict fix and already its -x line.
            var back = Git(top, "rev-parse", (string)picks[first]["commit"]! + "^").Trim();
            Git(top, "reset", "-q", "--hard", back);
            foreach (var p in picks.Skip(first + 1).Where(p => (string)p["status"]! == Applied))
            {
                p["source"] ??= (string)p["from"]!;
                p["from"] = (string)p["commit"]!;
                p["x"] = false;
                p["status"] = Pending;
                p["commit"] = null;
            }
        }
        // The conflict counts as settled by the drop only when its commit went with the ticket; a commit shared with a ticket
        // still in stays, and its conflict comes back for a choice.
        var at = stopped is null ? null : picks[(int)stopped["pick"]!];
        var settled = at is not null && (string)at["status"]! == Dropped;
        var rewriteStop = (string?)stopped?["kind"] == "rewrite";
        if (settled && !rewriteStop) Settle(state, stopped!, "drop");
        // D628 (3): a rewrite not taken (rejected, or never run) leaves the ticket held back; its decision says so. RL.3: one the
        // AI said can't be done without the other ticket says that instead, and the adapter's words are the drop's reason.
        var notPossible = stopped?["rewrite"] is JsonObject made && (string?)made["result"] == "notPossible" && (string?)made["ticket"] == key ? made : null;
        foreach (var d in state["decisions"]!.AsArray().OfType<JsonObject>().Where(d => (string)d["ticket"]! == key && (string)d["choice"]! == "rewrite" && d["rewrite"] is null))
            d["rewrite"] = notPossible is null ? "rejected" : "notPossible";
        // A rewrite accepted earlier goes with its ticket (fresh check: the record still said "rewritten by AI").
        if (state["rewritten"] is JsonArray rewrittenList)
            foreach (var r in rewrittenList.OfType<JsonObject>().Where(r => (string)r["ticket"]! == key).ToList()) rewrittenList.Remove(r);
        ReleaseRewrite.RemoveScratch(root, state);
        var reason = why is { Length: > 0 } ? why
            : notPossible is not null ? $"the AI said it can't be rewritten without {ReleaseRewrite.Needs(state, stopped!) ?? "the ticket it was built on"}: {notPossible["summary"]}"
            : settled ? $"dropped at the conflict on {Short(Origin(at!))}" : "dropped by the person running the release";
        ticket["in"] = false;
        ticket["why"] = reason;
        state["dropped"] ??= new JsonArray();
        state["dropped"]!.AsArray().Add(new JsonObject { ["key"] = key, ["why"] = reason, ["dependants"] = new JsonArray([.. dependants.Select(d => (JsonNode)d)]) });
        StateChanges.Apply(root, state, StateKinds.ReleaseBuild, (string)state["slug"]!, "building", StateActor.Code("release drop"), $"{key} dropped: {reason}");
        Save(root, state);
        h.Log?.Invoke($"release: {key} dropped; {(dependants.Count > 0 ? $"after it, {string.Join(", ", dependants)} {Verb(dependants.Count)} the same files" : "no ticket after it changes its files")}");
        var result = Advance(repo, state, h);
        result["droppedNow"] = new JsonObject { ["key"] = key, ["why"] = reason, ["dependants"] = new JsonArray([.. dependants.Select(d => (JsonNode)d)]) };
        return result;
    }

    /// <summary>The stopped conflict, settled: kept in the build's list with the person's choice (D612).</summary>
    static void Settle(JsonObject state, JsonObject stopped, string choice)
    {
        var settled = stopped.DeepClone().AsObject();
        settled["choice"] = choice;
        state["conflicts"]!.AsArray().Add(settled);
        state["stopped"] = null;
    }

    /// <summary>Tickets still in the release, after the dropped one's first commit, whose commits change a file it changed.</summary>
    static List<string> Dependants(string top, List<JsonObject> picks, List<int> mine, string key)
    {
        if (mine.Count == 0) return [];
        var files = mine.SelectMany(i => Files(top, Origin(picks[i]))).ToHashSet(O);
        return [.. picks.Skip(mine[0] + 1).Where(p => (string)p["status"]! != Dropped && !Tickets(p).Contains(key) && Files(top, Origin(p)).Any(files.Contains))
            .SelectMany(Tickets).Distinct(O)];
    }

    internal static List<string> Files(string top, string commit) =>
        [.. Git(top, "diff-tree", "--no-commit-id", "--name-only", "-r", "--root", commit).Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>The commit a pick came from first: the source's, even when it was applied again from its branch copy.</summary>
    internal static string Origin(JsonObject pick) => (string?)pick["source"] ?? (string)pick["from"]!;

    internal static List<string> Tickets(JsonObject pick) => [.. pick["tickets"]!.AsArray().Select(t => (string)t!)];

    /// <summary>After the last pick: the full suite (D619), the promotion's comparison (D617 (3)), Phase 6's review, the release
    /// check and the record (D612).</summary>
    static JsonObject Finish(StangentRepo repo, JsonObject state, Hooks h)
    {
        var root = repo.Root;
        var top = Top(root, state);
        var head = Head(top);
        h.Log?.Invoke($"release: every commit picked; the full suite runs on {state["branch"]}");
        var tests = Suite(repo, state, head, h);
        BranchReview? review;
        try { review = h.Review?.Invoke((string)state["target"]!["ref"]!, (string)state["branch"]!); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Shown open: a review that didn't run is something to know, not a fold to miss (fresh check).
            review = new BranchReview($"## Stangent review\n\n_Phase 6's review couldn't run: {e.Message}_\n", $"Stangent review couldn't run: {e.Message}", Found: true);
        }
        state["head"] = head;
        // Kept so layer 5's words can write the record again later (D647 (4)) without running the suite again.
        state["tests"] = tests.DeepClone();
        state["reviewText"] = review?.Markdown;
        state["reviewSummary"] = review?.Summary;
        state["reviewStale"] = review?.Stale;
        state["reviewFound"] = review?.Found;
        var record = ReleaseRecord.Build(repo, state, head, tests, review, (h.Time ?? TimeProvider.System).GetUtcNow());
        var path = ReleaseRecord.Write(repo, record, (string)state["date"]!);
        state["record"] = path;
        StateChanges.Apply(root, state, StateKinds.ReleaseBuild, (string)state["slug"]!, "built", StateActor.Code("release build"),
            $"{state["branch"]} at {Short(head)}; tests {((bool)tests["passed"]! ? "passed" : "failed")}");
        Save(root, state);
        var result = Result(root, state);
        result["record"] = path;
        result["check"] = (string)record["mr"]!["description"]!;
        return result;
    }

    /// <summary>D619: the project's whole suite on the branch, as <c>ci tests --full</c> runs it, in the worktree.</summary>
    static JsonObject Suite(StangentRepo repo, JsonObject state, string head, Hooks h) =>
        SuiteIn(repo, Path.Combine(repo.Root, (string)state["worktree"]!, (string)state["prefix"]!), head, h);

    /// <summary>The full suite in <paramref name="wt"/> (the release branch's worktree, or a rewrite's scratch copy, D628).</summary>
    internal static JsonObject SuiteIn(StangentRepo repo, string wt, string head, Hooks h)
    {
        if (File.Exists(Path.Combine(wt, StangentRepo.ConfigFile)))
        {
            var branchRepo = StangentRepo.Discover(wt);
            var r = CiTests.Run(branchRepo, head, new CiTests.Options(CiTests.Full, branchRepo.Config.Ci.TestCommand, h.Runner, branchRepo.Config.Tickets.TestFilter, Log: h.Log));
            return new JsonObject
            {
                ["command"] = (string?)r["command"], ["passed"] = (bool)r["passed"]!, ["summary"] = (string)r["summary"]!,
                ["counts"] = r["counts"]?.DeepClone(), ["failed"] = r["failed"]!.DeepClone(), ["ms"] = (long?)r["ms"] is { } ms ? (int)ms : null,
                ["output"] = (string?)r["output"],
            };
        }
        // The target holds no stangent.yaml: the person's own test command, as it is.
        var command = repo.Config.Ci.TestCommand;
        var run = h.Runner.RunAsync(command, wt, CiTests.Timeout).GetAwaiter().GetResult();
        var passed = run.ExitCode == 0 && !run.TimedOut;
        return new JsonObject
        {
            ["command"] = command, ["passed"] = passed,
            ["summary"] = $"Tests on `{Short(head)}`: the full suite (`{command}`, the branch holds no stangent.yaml), {(run.TimedOut ? "timed out" : passed ? "passed" : $"failed, exit {run.ExitCode}")}.",
            ["counts"] = null, ["failed"] = new JsonArray(), ["ms"] = (int)run.Ms,
            ["output"] = passed ? null : run.Output.Length > 4000 ? run.Output[^4000..] : run.Output,
        };
    }

    /// <summary>What a command returns: where the build stands, its commits, and the stop's summary when stopped.</summary>
    static JsonObject Result(string root, JsonObject state)
    {
        var picks = state["picks"]!.AsArray().OfType<JsonObject>().ToList();
        var result = new JsonObject
        {
            ["state"] = (string)state["state"]!, ["branch"] = (string)state["branch"]!, ["kind"] = (string)state["kind"]!,
            ["target"] = state["target"]!.DeepClone(), ["worktree"] = (string)state["worktree"]!,
            ["picked"] = picks.Count(p => (string)p["status"]! == Applied), ["toPick"] = picks.Count(p => (string)p["status"]! == Pending),
            ["dropped"] = state["dropped"]?.DeepClone() ?? new JsonArray(),
            ["conflicts"] = state["conflicts"]!.AsArray().Count,
            ["pushed"] = false,
        };
        if (state["stopped"] is JsonObject stopped)
        {
            var rewriteStop = (string?)stopped["kind"] == "rewrite";
            result["stoppedFor"] = rewriteStop ? "rewrite" : "conflict";
            result[rewriteStop ? "rewrite" : "conflict"] = stopped.DeepClone();
            result["summary"] = rewriteStop ? ReleaseConflict.RewriteMarkdown(stopped, state) : ReleaseConflict.Markdown(stopped, state);
        }
        return result;
    }

    /// <summary>Where a build stands, read only: its state, and a stop's summary with the AI's advice and rewrite when there are.</summary>
    public static JsonObject Show(StangentRepo repo, string? branch) => Result(repo.Root, Load(repo.Root, branch));

    /// <summary>
    /// D628 (3): <c>release continue --rewrite</c>, the person accepting a checked rewrite. The stopped pick (a conflict is let
    /// go) gives way to one commit holding the scratch copy's change, its message saying it was rewritten by AI and from which
    /// commits; the ticket's later picks it stands for are dropped into it. Then the build carries on.
    /// </summary>
    public static JsonObject AcceptRewrite(StangentRepo repo, string? branch, Hooks h)
    {
        var root = repo.Root;
        var state = Load(root, branch);
        if (state["stopped"] is not JsonObject stopped)
            throw new StangentException("not_stopped", $"{state["branch"]} isn't stopped: there is no rewrite to accept.", ExitCodes.Usage);
        if (stopped["rewrite"] is not JsonObject rewrite)
            throw new StangentException("not_rewritten", "No rewrite was made at this stop: run plugin/scripts/release-run.sh rewrite first (under a cost cap).", ExitCodes.Usage);
        if ((string)rewrite["result"]! == "notPossible")
            throw new StangentException("rewrite_not_possible", $"The AI said {rewrite["ticket"]} can't be rewritten without {ReleaseRewrite.Needs(state, stopped) ?? "the ticket it was built on"}, " +
                $"so there is no rewrite to accept (RL.3): {rewrite["summary"]} Hold it back with `stangent release drop {rewrite["ticket"]} --branch {state["branch"]}`, or add the other ticket to the release.", ExitCodes.Usage);
        if ((string)rewrite["result"]! != "passed")
            throw new StangentException("rewrite_failed", $"The rewrite failed code's checks, so it isn't offered (D628): {string.Join("; ", rewrite["checks"]!.AsArray().OfType<JsonObject>().Where(c => (string)c["result"]! == "failed").Select(c => $"{c["check"]}: {c["detail"]}"))}.",
                ExitCodes.Usage);
        var top = Top(root, state);
        if (Head(top) != (string)rewrite["head"]!)
            throw new StangentException("rewrite_stale", "The release branch moved since the rewrite was made: make it again.", ExitCodes.Failed);
        // Exactly the tree code checked (written right after its files check), never the scratch as it is now: files the test run
        // wrote there were never checked (fresh check). Checked again here, in case the tree is not what the check saw.
        var tree = (string)rewrite["tree"]!;
        var outside = ReleaseRewrite.Outside(top, (string)rewrite["head"]!, tree, rewrite["allowed"]!.AsArray().Select(f => (string)f!));
        if (outside.Count > 0)
            throw new StangentException("rewrite_failed", $"The rewrite's tree changes files that aren't its ticket's: {string.Join(", ", outside)}.", ExitCodes.Failed);
        if (InProgress(top)) Git(top, "cherry-pick", "--abort");
        Git(top, "read-tree", "--reset", "-u", tree);
        var (key, mine) = ReleaseRewrite.Scope(state);
        var picks = state["picks"]!.AsArray().OfType<JsonObject>().ToList();
        var from = mine.Select(i => Origin(picks[i])).ToList();
        var target = (string)state["target"]!["ref"]!;
        var msg = $"{key}: {picks[mine[0]]["subject"]} (rewritten by AI (stangent-release-adapter) for {target})\n\n{rewrite["summary"]}\n\n" +
            $"Rewritten from {string.Join(", ", from.Select(c => $"commit {c}"))}, onto {target}'s code without the left-out commits it was built on (D628).\n" +
            "Code checked it touches only its files, builds, and passes the full suite and its own tests; accepted by the person running the release.\n";
        var msgPath = Path.Combine(Dir(root, (string)state["slug"]!), "rewrite-message.txt");
        File.WriteAllText(msgPath, msg);
        var r = ReleaseGit.Exec(top, ["commit", "-q", "--no-verify", "--allow-empty", "--cleanup=verbatim", "-F", msgPath]);
        if (r.Code != 0) throw new StangentException("git_failed", $"git commit of the rewrite failed: {r.Err.Trim()}", ExitCodes.Failed);
        var commit = Head(top);
        var conflict = (string?)stopped["kind"] != "rewrite";
        var first = picks[mine[0]];
        first["status"] = Applied;
        first["commit"] = commit;
        first["conflict"] = conflict ? "rewrite" : null;
        first["rewritten"] = new JsonObject { ["from"] = new JsonArray([.. from.Select(c => (JsonNode)c)]) };
        foreach (var i in mine.Skip(1))
        {
            picks[i]["status"] = Dropped;
            picks[i]["rewrittenInto"] = commit;
        }
        state["rewritten"] ??= new JsonArray();
        state["rewritten"]!.AsArray().Add(new JsonObject
        {
            ["ticket"] = key, ["from"] = new JsonArray([.. from.Select(c => (JsonNode)c)]), ["commit"] = commit, ["summary"] = (string)rewrite["summary"]!,
            ["checks"] = rewrite["checks"]!.DeepClone(),
        });
        foreach (var d in state["decisions"]!.AsArray().OfType<JsonObject>().Where(d => (string)d["ticket"]! == key && (string)d["choice"]! == "rewrite" && d["rewrite"] is null))
            d["rewrite"] = "accepted";
        if (conflict) Settle(state, stopped, "rewrite");
        else state["stopped"] = null;
        ReleaseRewrite.RemoveScratch(root, state);
        StateChanges.Apply(root, state, StateKinds.ReleaseBuild, (string)state["slug"]!, "building", StateActor.Code("release continue --rewrite"),
            $"{key} rewritten by AI and accepted as {Short(commit)}");
        Save(root, state);
        h.Log?.Invoke($"release: {key}'s rewrite taken as {Short(commit)}");
        return Advance(repo, state, h);
    }

    // ---- git in the worktree ----

    internal static string Top(string root, JsonObject state) => Path.Combine(root, (string)state["worktree"]!);

    internal static string Git(string top, params string[] args)
    {
        var r = ReleaseGit.Exec(top, args);
        return r.Code == 0 ? r.Out : throw new StangentException("git_failed", $"git {string.Join(' ', args)} failed: {r.Err.Trim()}", ExitCodes.Failed);
    }

    internal static string Head(string top) => Git(top, "rev-parse", "HEAD").Trim();

    internal static List<string> Unmerged(string top) =>
        [.. Git(top, "diff", "--name-only", "--diff-filter=U").Split('\n', StringSplitOptions.RemoveEmptyEntries).Distinct(O)];

    internal static bool InProgress(string top) => ReleaseGit.Run(top, ["rev-parse", "--verify", "--quiet", "CHERRY_PICK_HEAD"]) is not null;

    /// <summary>Ends a cherry-pick whose files are settled. Hooks don't run (<c>--no-verify</c>): a clean cherry-pick runs none,
    /// so a settled one doesn't either (fresh check: a failing pre-commit hook blocked every continue). Its message is git's
    /// own (the -x line written there, D616); a pick left empty by the choice (the target's version kept everywhere) stays as an empty commit, so the branch still names it.</summary>
    static void Commit(string top, JsonObject pick)
    {
        var msgPath = Git(top, "rev-parse", "--git-path", "MERGE_MSG").Trim();
        msgPath = Path.IsPathRooted(msgPath) ? msgPath : Path.Combine(top, msgPath);
        var from = (string)pick["from"]!;
        var msg = File.Exists(msgPath) ? File.ReadAllText(msgPath) : Git(top, "log", "-1", "--format=%B", from);
        // git's note of the conflicted files is cut; a line of the commit's own that starts with # is kept (cleanup=whitespace).
        var cut = msg.IndexOf("\n# Conflicts:", StringComparison.Ordinal);
        msg = (cut >= 0 ? msg[..cut] : msg).TrimEnd() + "\n";
        var line = $"(cherry picked from commit {from})";
        if ((bool)pick["x"]! && !msg.Contains(line, StringComparison.Ordinal)) msg = msg.TrimEnd() + "\n\n" + line + "\n";
        File.WriteAllText(msgPath, msg);
        var r = ReleaseGit.Exec(top, ["commit", "-q", "--no-verify", "--allow-empty", "--cleanup=whitespace", "-F", msgPath]);
        if (r.Code != 0) throw new StangentException("git_failed", $"git commit of {Short(from)} failed: {r.Err.Trim()}", ExitCodes.Failed);
    }

    /// <summary>One file's clashes settled to one side, the rest of it merged as git did (<c>git merge-file</c>). The three
    /// versions go through files git writes itself (<c>checkout-index --temp</c>) and the result is copied byte for byte, so a
    /// byte-order mark, line endings or another encoding stay as they were (fresh check).</summary>
    static void TakeSide(string top, string file, string side)
    {
        var r = ReleaseGit.Exec(top, ["checkout-index", "--stage=all", "--temp", "--", file]);
        var names = r.Code == 0 ? r.Out.Split('\t')[0].Split(' ') : [];
        var temps = names.Where(n => n != ".").Select(n => Path.Combine(top, n)).ToList();
        try
        {
            if (names.Length != 3 || names.Contains("."))
                throw new StangentException("not_by_side", $"{file} isn't in all three versions (deleted on one side): fix it by hand, or drop the ticket.", ExitCodes.Usage);
            // checkout-index lists stage 1, 2, 3: the base, the branch's, the commit's. merge-file writes into the branch's.
            var merged = ReleaseGit.Exec(top, ["merge-file", side, temps[1], temps[0], temps[2]]);
            if (merged.Code != 0) throw new StangentException("git_failed", $"git merge-file {file} failed: {merged.Err.Trim()}", ExitCodes.Failed);
            File.Copy(temps[1], Path.Combine(top, file), overwrite: true);
        }
        finally
        {
            foreach (var t in temps) File.Delete(t);
        }
        Git(top, "add", "--", file);
    }

    /// <summary>The line numbers in <paramref name="file"/> that still hold a conflict marker. A bare <c>=======</c> is one only
    /// inside a <c>&lt;&lt;&lt;&lt;&lt;&lt;&lt;</c> block: alone it is a Markdown heading's underline (fresh check).</summary>
    static List<int> Markers(string top, string file)
    {
        var path = Path.Combine(top, file);
        if (!File.Exists(path)) return [];
        var found = new List<int>();
        var open = false;
        var lines = File.ReadAllText(path).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var l = lines[i].TrimEnd('\r');
            if (l.StartsWith("<<<<<<< ", StringComparison.Ordinal)) { open = true; found.Add(i + 1); }
            else if (l.StartsWith(">>>>>>> ", StringComparison.Ordinal)) { open = false; found.Add(i + 1); }
            else if (open && (l == "=======" || l.StartsWith("||||||| ", StringComparison.Ordinal))) found.Add(i + 1);
        }
        return found;
    }

    // ---- state under .stangent/releases/ ----

    internal static string Dir(string root, string slug) => Path.Combine(root, ".stangent", "releases", slug);

    internal static void Save(string root, JsonObject state) =>
        File.WriteAllText(Path.Combine(Dir(root, (string)state["slug"]!), "state.json"), CanonicalJson.Serialize(state));

    /// <summary>The build named by <paramref name="branch"/>, else the one not built yet (stopped, or building when a run died).</summary>
    public static JsonObject Load(string root, string? branch)
    {
        var dir = Path.Combine(root, ".stangent", "releases");
        if (branch is not null)
        {
            var path = Path.Combine(Dir(root, branch.Replace('/', '-')), "state.json");
            return File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))!.AsObject()
                : throw new StangentException("not_found", $"No release build for {branch} under .stangent/releases/.", ExitCodes.NotFound);
        }
        var open = (Directory.Exists(dir) ? Directory.GetDirectories(dir) : []).Select(d => Path.Combine(d, "state.json")).Where(File.Exists)
            .Select(f => JsonNode.Parse(File.ReadAllText(f))!.AsObject()).Where(s => (string?)s["state"] != "built").ToList();
        return open.Count switch
        {
            1 => open[0],
            0 => throw new StangentException("not_found", "No release build is stopped: start one with `stangent release build`, or name a built one with --branch.", ExitCodes.NotFound),
            _ => throw new StangentException("usage", $"{open.Count} release builds are open ({string.Join(", ", open.Select(s => s["branch"]))}): name one with --branch.", ExitCodes.Usage),
        };
    }

    internal static string Verb(int count) => count == 1 ? "changes" : "change";

    internal static string Short(string sha) => sha[..Math.Min(10, sha.Length)];
}
