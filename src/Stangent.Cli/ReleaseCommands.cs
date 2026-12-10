using System.CommandLine;
using System.Globalization;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets;
using Stangent.Tickets.Proof;
using Stangent.Tickets.Release;
using Stangent.Tickets.Review;

/// <summary><c>stangent release …</c>: Phase 7b, releases from a list of Jira tickets (D611–D630, phases/7b-releases.md).</summary>
static class ReleaseCommands
{
    public static void Add(RootCommand root)
    {
        var release = new Command("release", "Phase 7b: release a chosen set of tickets from one branch to another (D611–D630).");
        root.Subcommands.Add(release);

        var keys = new Argument<string[]>("keys") { Description = "The ticket keys to release, e.g. PROJ-12 PROJ-13.", Arity = ArgumentArity.OneOrMore };
        var source = new Option<string>("--source") { Description = "The branch the tickets' commits are on (dev).", Required = true };
        var to = new Option<string>("--to") { Description = "The branch the release goes into (uat, main).", Required = true };
        var format = new Option<string>("--format") { Description = "json (default) or md (the plan in plain words).", DefaultValueFactory = _ => "json" };
        var plan = new Command("plan", "Layer 1, reads only (D615, D620, D621, D627): each ticket's commits on the source, found by key in a commit's " +
            "message or trailer or a merge's branch name, in the source's order, merges never picked; what the target already holds by change " +
            "(patch ids), skipped and named; the dependency check on the code map of the source's tip (a left-out ticket's code a released " +
            "one uses, ✅ or 🟡, added or changed, three choices each); migrations the target lacks, in order; commits naming two tickets; " +
            "changes on the target the source lacks; what couldn't be placed. Ticket titles through the ticket tracker's adapter (Jira, YouTrack, or a replay). " +
            "The map is built or moved in a checkout outside the repo, as `pr review`'s (D565).") { keys, source, to, format };
        plan.SetAction(p => Cli.Run(p, "release plan", ctx =>
        {
            var list = p.GetValue(keys) ?? [];
            var md = p.GetValue(format);
            if (md is not "json" and not "md") throw new StangentException("usage", "--format is json or md.", ExitCodes.Usage);
            foreach (var k in list) TicketKeys.Check(k);
            var src = p.GetValue(source)!;
            ReleaseGit.Resolve(ctx.Repo.Root, src, "--source");
            ReleaseGit.Resolve(ctx.Repo.Root, p.GetValue(to)!, "--to");
            var titles = Titles(ctx, list);
            var (mrs, note) = MergeRequests(ctx, src, p.GetValue(to)!);
            using var map = PrMap.Ensure(ctx.Repo, src, PrCommands.BuildMap, Console.Error);
            var result = ReleasePlan.Run(ctx.Repo, map.Graph, new ReleasePlan.Options(list, src, p.GetValue(to)!, k => titles[k], mrs, MergeRequestsNote: note));
            ctx.Span.Attributes["stangent.artifact.count"] = result["picked"]!.AsArray().Count;
            return result;
        }, p.GetValue(format) == "md" ? r => ReleasePlan.Markdown(r!.AsObject()) : null));
        release.Subcommands.Add(plan);
        AddBuild(release);
        AddHost(release);
        AddAi(release);
    }

    /// <summary>Layer 5 (D628, D629, D614 (4), D561, D647): the AI steps, each prepared here, run by plugin/scripts/release-run.sh
    /// and checked by `release ai-check`; one cap per release.</summary>
    static void AddAi(Command release)
    {
        var cost = "The release's cost cap in dollars, or none (no total): over release.maxCost in stangent.yaml. With neither, no AI step runs.";
        var planFile = new Option<string?>("--plan") { Description = "A saved plan (`release plan … > plan.json`): advice on its dependency findings." };
        var branch = new Option<string?>("--branch") { Description = "A release build stopped on a conflict: advice on it." };
        var maxCost = new Option<string?>("--max-cost") { Description = cost };
        var advise = new Command("advise", "D629, D614 (4): prepare the adviser's step at a choice: a plan's dependency findings (--plan), or the conflict a build stopped " +
            "on (default, or --branch). It recommends one offered choice with a one-line reason, and at a conflict says what each side does; `release ai-check` " +
            "keeps a recommendation only when its choice was offered and its cites are lines the commits involved change. The person decides.") { planFile, branch, maxCost };
        advise.SetAction(p => Cli.Run(p, "release advise", ctx =>
        {
            if (p.GetValue(planFile) is { } file)
            {
                var plan = JsonNode.Parse(File.ReadAllText(file)) is JsonObject o ? (o["result"] as JsonObject ?? o)
                    : throw new StangentException("usage", $"{file} isn't a JSON object.", ExitCodes.Usage);
                return ReleaseAi.AdvisePlan(ctx.Repo, plan, p.GetValue(maxCost));
            }
            return ReleaseAi.AdviseConflict(ctx.Repo, p.GetValue(branch), p.GetValue(maxCost));
        }));
        release.Subcommands.Add(advise);

        var branch2 = new Option<string?>("--branch") { Description = "The built release branch." };
        var maxCost2 = new Option<string?>("--max-cost") { Description = cost };
        var explain = new Command("explain", "D561's step per ticket of a built release: before → after in plain words, every sentence tied to a line the ticket " +
            "changes (checked by `release ai-check` as a PR's are); once each ticket is done, the release check and the record take the words.") { branch2, maxCost2 };
        explain.SetAction(p => Cli.Run(p, "release explain", ctx => ReleaseAi.Explain(ctx.Repo, p.GetValue(branch2), p.GetValue(maxCost2))));
        release.Subcommands.Add(explain);

        var branch3 = new Option<string?>("--branch") { Description = "The release build stopped at the ticket to rewrite." };
        var maxCost3 = new Option<string?>("--max-cost") { Description = cost };
        var rewrite = new Command("rewrite", "D628: prepare stangent-release-adapter's rewrite of the stopped ticket's change onto the target's code, in a scratch " +
            "worktree (no git, no shell for the agent). `release ai-check` then checks it touches only the ticket's files (or where a left-out commit moved them " +
            "from), builds, passes the full suite and the ticket's own tests. Only under a cap.") { branch3, maxCost3 };
        rewrite.SetAction(p => Cli.Run(p, "release rewrite", ctx => ReleaseAi.Rewrite(ctx.Repo, p.GetValue(branch3), p.GetValue(maxCost3))));
        release.Subcommands.Add(rewrite);

        var usage = new Option<string?>("--usage") { Description = "Claude Code's JSON result of the call just made: its cost goes on the release's ledger." };
        var recordOnly = new Option<bool>("--record-only") { Description = "Count the call's cost and check nothing (the driver stopped after it)." };
        var check = new Command("ai-check", "Layer 5: check the current release AI step's answer by code (one retry while money is left), then hand out the next " +
            "step, if any.") { usage, recordOnly };
        check.SetAction(p => Cli.Run(p, "release ai-check", ctx =>
            ReleaseAi.Check(ctx.Repo, SpecCommands.ReadUsage(ctx, p.GetValue(usage)), Hooks(ctx), p.GetValue(recordOnly))));
        release.Subcommands.Add(check);

        var branch4 = new Option<string?>("--branch") { Description = "The release build (default: the one not built yet)." };
        var format = new Option<string>("--format") { Description = "json (default) or md: the stop's summary, with the AI's advice and rewrite once checked.", DefaultValueFactory = _ => "json" };
        var show = new Command("show", "Where a release build stands, read only: stopped (on a conflict, or before a rewrite) with its summary, or built.") { branch4, format };
        show.SetAction(p => Cli.Run(p, "release show", ctx => ReleaseBuild.Show(ctx.Repo, p.GetValue(branch4)), p.GetValue(format) == "md" ? Render : null));
        release.Subcommands.Add(show);
    }

    /// <summary>Layer 3 (D613, D621, D623–D625, D637): the code host, the records MR, the deploy's result, the ticket tracker, the back-merge.</summary>
    static void AddHost(Command release)
    {
        var branch = new Option<string?>("--branch") { Description = "The built release branch (default: the one built and not yet opened)." };
        var to = new Option<string?>("--to") { Description = "The MR's target (default: the build's). With shared branches, prod on a branch built for uat is the promotion (D617)." };
        var format = new Option<string>("--format") { Description = "json (default) or md.", DefaultValueFactory = _ => "json" };
        var open = new Command("open", "D613, D618, D625: push a built release branch (only release/…, with a lease on where Stangent last left it) and open or " +
            "edit its one MR, found again by a hidden key, its description the release check; the record takes the MR's number and goes to the standing " +
            "records MR `stangent/releases` into the default branch (the uncommitted local copy is then removed). Lists the target's own changes the " +
            "source lacks and the back-merge command (D621). Never merges.") { branch, to, format };
        open.SetAction(p => Cli.Run(p, "release open", ctx =>
            ReleaseHost.Open(ctx.Repo, Host(ctx), new ReleaseHost.OpenOptions(p.GetValue(branch), p.GetValue(to)), TimeProvider.System), Md(p.GetValue(format))));
        release.Subcommands.Add(open);

        var branch2 = new Option<string?>("--branch") { Description = "Only this release, read again even when final (a pipeline re-run)." };
        var push = new Option<bool>("--push") { Description = "Write the updated records to stangent/releases and its MR; without it nothing leaves the machine." };
        var wait = new Option<int>("--wait") { Description = "Minutes to keep reading (every 30 s) while a deploy is running.", DefaultValueFactory = _ => 0 };
        var format2 = new Option<string>("--format") { Description = "json (default) or md.", DefaultValueFactory = _ => "json" };
        var status = new Command("status", "D623: each opened release whose MR is open, or merged with its deploy not yet passed or failed: merged or not, by whom " +
            "and when, then the checks on the merge commit (release.deployChecks, else every check but Stangent's own release-status job): passed, failed, " +
            "running or unknown, into its record. Reads only; never retries or deploys. Phase 7's main.yml runs it after a merge.") { branch2, push, wait, format2 };
        status.SetAction(p => Cli.Run(p, "release status", ctx =>
        {
            if (p.GetValue(wait) < 0) throw new StangentException("usage", "--wait is minutes, 0 or more.", ExitCodes.Usage);
            return ReleaseHost.Status(ctx.Repo, Host(ctx), new ReleaseHost.StatusOptions(p.GetValue(branch2), p.GetValue(push), TimeSpan.FromMinutes(p.GetValue(wait))), TimeProvider.System);
        }, Md(p.GetValue(format2))));
        release.Subcommands.Add(status);

        var branch3 = new Option<string>("--branch") { Description = "The release branch.", Required = true };
        var to3 = new Option<string?>("--to") { Description = "Which of its MRs, when a shared branch went to uat and prod." };
        var post = new Option<bool>("--post") { Description = "Post exactly the list shown last, under your own login to the ticket tracker. Refused if it changed since." };
        var format3 = new Option<string>("--format") { Description = "json (default) or md.", DefaultValueFactory = _ => "json" };
        var jira = new Command("tickets", "D624, D654: after a passed deploy, the list for the ticket tracker (adapters.tickets: Jira or YouTrack): each " +
            "released ticket's comment and status move (release.tickets.status.<target>; a status it can't reach is listed, never forced), each held-back " +
            "ticket's comment. Shown and saved; --post posts exactly that list under your own login and records it, so nothing is posted twice; shown again " +
            "after that, what was posted. Nothing on a failed, running or unknown deploy. `release jira` is its old name.") { branch3, to3, post, format3 };
        jira.Aliases.Add("jira");
        jira.SetAction(p => Cli.Run(p, "release tickets", ctx => TicketCommands.Async(async () =>
        {
            await using var tracker = TicketCommands.Tracker(ctx);
            return p.GetValue(post)
                ? ReleaseJira.Post(ctx.Repo, Host(ctx), tracker, p.GetValue(branch3)!, TicketCommands.Who(ctx), TimeProvider.System, p.GetValue(to3))
                : ReleaseJira.Show(ctx.Repo, Host(ctx), tracker, p.GetValue(branch3)!, p.GetValue(to3));
        }), p.GetValue(format3) == "md" ? JiraMarkdown : null));
        release.Subcommands.Add(jira);

        var from = new Option<string>("--from") { Description = "The target holding the changes (uat, main).", Required = true };
        var into = new Option<string>("--into") { Description = "The source they go back into (dev).", Required = true };
        var date = new Option<string?>("--date") { Description = "The date in the branch's name, yyyy-mm-dd (default today, UTC)." };
        var format4 = new Option<string>("--format") { Description = "json (default) or md.", DefaultValueFactory = _ => "json" };
        var back = new Command("back-merge", "D621: bring the target's own changes the source lacks (by change: a hotfix, a conflict fix) back, as a release " +
            "of its own: release/back-merge-<from>-<date> cut from --into, the commits cherry-picked with -x, then as `release build` (a conflict stops; " +
            "the suite; the check; a record of kind backMerge). Then `release open` opens its MR into --into. Never pushes by itself.") { from, into, date, format4 };
        back.SetAction(p => Cli.Run(p, "release back-merge", ctx =>
        {
            DateOnly? day = p.GetValue(date) is { } d
                ? DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed
                    : throw new StangentException("usage", "--date is yyyy-mm-dd.", ExitCodes.Usage)
                : null;
            return ReleaseBuild.BackMerge(ctx.Repo, p.GetValue(from)!, p.GetValue(into)!, day, Hooks(ctx));
        }, p.GetValue(format4) == "md" ? Render : null));
        release.Subcommands.Add(back);
    }

    static ICodeHost Host(CliContext ctx) => CodeHosts.Open(ctx.Repo.Root, ctx.Repo.Config.Adapters.CodeHost, line => Console.Error.WriteLine("stangent: " + line));

    static Func<JsonNode?, string>? Md(string? format) => format switch
    {
        "md" => r => (string?)r?["summary"] ?? r?.ToJsonString() ?? "",
        "json" or null => null,
        _ => throw new StangentException("usage", "--format is json or md.", ExitCodes.Usage),
    };

    static string JiraMarkdown(JsonNode? r)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var i in r?["items"]?.AsArray().OfType<JsonObject>() ?? [])
        {
            var s = i["status"] as JsonObject;
            var move = s is null ? "comment only" : (bool)s["already"]! ? $"already {s["to"]}" : (bool)s["reachable"]! ? $"{s["from"]} → {s["to"]}" : $"⚠ {s["to"]} unreachable from {s["from"]}, not moved";
            sb.Append($"- **{i["key"]}** ({move}){((string?)i["error"] is { } e ? $": ⚠ {e}" : "")}{((string?)s?["note"] is { } n ? $" ({n})" : "")}\n");
            if ((string?)i["comment"] is { } c) sb.Append($"  > {c}\n");
        }
        return sb.Append('\n').Append((string?)r?["summary"] ?? "").ToString();
    }

    /// <summary>D615 (1), D637 (8): the MRs merged into the source since the oldest commit the target lacks, through the code
    /// host (GitHub or GitLab, D643); else none, and why.</summary>
    static (IReadOnlyList<ReleasePlan.MergeRequest>? Mrs, string? Note) MergeRequests(CliContext ctx, string source, string target)
    {
        var root = ctx.Repo.Root;
        var first = ReleaseGit.Run(root, ["rev-list", "--no-merges", "--reverse", source, "^" + target])?.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (first is null) return ([], null);
        var when = ReleaseGit.Run(root, ["log", "-1", "--format=%cI", first])?.Trim();
        if (!DateTimeOffset.TryParse(when, CultureInfo.InvariantCulture, DateTimeStyles.None, out var since)) return (null, "the oldest commit's date couldn't be read");
        try { return (Host(ctx).Merged(source, since.AddDays(-1)), null); }
        catch (StangentException e) { return (null, e.Message); }
    }

    /// <summary>Layer 2 (D614, D616, D617, D619, D633): the branch built locally, stopping on a conflict; nothing pushed.</summary>
    static void AddBuild(Command release)
    {
        var keys = new Argument<string[]>("keys") { Description = "The ticket keys to release (the plan is made now, as `release plan`), unless --plan or --promote.", Arity = ArgumentArity.ZeroOrMore };
        var source = new Option<string?>("--source") { Description = "The branch the tickets' commits are on (dev)." };
        var to = new Option<string>("--to") { Description = "The branch the release goes into (uat, main).", Required = true };
        var planFile = new Option<string?>("--plan") { Description = "A saved plan: `release plan … > plan.json`'s output. Refused if the source or target has moved since." };
        var promote = new Option<string?>("--promote") { Description = "D617 (3), separate branches: a new prod branch copying this tested release branch's commits (its conflict fixes included), compared with them by change." };
        var hold = new Option<string[]>("--hold") { Description = "D627: hold a ticket back, KEY=why. Repeatable.", AllowMultipleArgumentsPerToken = false };
        var without = new Option<string[]>("--without") { Description = "D627: release a ticket without the left-out ticket a finding names, KEY=why. Repeatable." };
        var rewriteKeys = new Option<string[]>("--rewrite") { Description = "D628: release a ticket without the left-out ticket a finding names, its change rewritten onto the target by AI: the build stops before it for plugin/scripts/release-run.sh rewrite. KEY=why. Needs a cost cap." };
        var maxCost = new Option<string?>("--max-cost") { Description = "D126, D647: the release's cost cap for its AI steps, dollars or none, over release.maxCost. With neither, no AI step runs and no rewrite is offered." };
        var commit = new Option<string[]>("--commit") { Description = "D615: add a commit that names no ticket, by id. Repeatable." };
        var branch = new Option<string?>("--branch") { Description = "The branch's name, release/<name>. Default: release/<date> (shared) or release/<target>-<date> (separate)." };
        var branches = new Option<string?>("--branches") { Description = "shared or separate, over release.branches in stangent.yaml (D617)." };
        var date = new Option<string?>("--date") { Description = "The release's date, yyyy-mm-dd (default today, UTC)." };
        var format = new Option<string>("--format") { Description = "json (default) or md: the conflict's summary when stopped, the release check when built.", DefaultValueFactory = _ => "json" };
        var build = new Command("build", "Layer 2 (D614, D616, D617, D619): the release branch, built locally in a worktree under .stangent/releases/ (your checkout " +
            "isn't touched): cut from the target (separate) or from release.prod (shared); the plan's commits cherry-picked with -x in the source's order. " +
            "Every dependency finding needs a choice first (add the ticket, --hold, --without). A conflict stops with a summary by code (the ticket, " +
            "commit, files and lines, the commit that last changed them and its ticket, and whether the clash is with this release, a left-out " +
            "ticket or the target) and four choices: `release continue --take ticket`, `--take target`, `release drop <KEY>`, or fix by hand and " +
            "`release continue`. Then the full suite on the branch (ci.testCommand), Phase 6's review against the target, the release check and " +
            "the record specs/releases/<target>/<date>-local.json and .md (contract release-record v1). Never pushes.")
            { keys, source, to, planFile, promote, hold, without, rewriteKeys, maxCost, commit, branch, branches, date, format };
        build.SetAction(p => Cli.Run(p, "release build", ctx =>
        {
            var md = p.GetValue(format);
            if (md is not "json" and not "md") throw new StangentException("usage", "--format is json or md.", ExitCodes.Usage);
            var list = p.GetValue(keys) ?? [];
            var target = p.GetValue(to)!;
            var promoting = p.GetValue(promote);
            var file = p.GetValue(planFile);
            if (new[] { list.Length > 0, file is not null, promoting is not null }.Count(x => x) != 1)
                throw new StangentException("usage", "Give the ticket keys (with --source), or --plan <file>, or --promote <branch>: one of them.", ExitCodes.Usage);
            JsonObject? plan = null;
            if (file is not null)
                plan = JsonNode.Parse(File.ReadAllText(file)) is JsonObject o ? (o["result"] as JsonObject ?? o)
                    : throw new StangentException("usage", $"{file} isn't a JSON object.", ExitCodes.Usage);
            else if (list.Length > 0)
            {
                var src = p.GetValue(source) ?? throw new StangentException("usage", "--source is needed with ticket keys: the branch their commits are on.", ExitCodes.Usage);
                foreach (var k in list) TicketKeys.Check(k);
                ReleaseGit.Resolve(ctx.Repo.Root, src, "--source");
                ReleaseGit.Resolve(ctx.Repo.Root, target, "--to");
                var titles = Titles(ctx, list);
                var (mrs, note) = MergeRequests(ctx, src, target);
                using var map = PrMap.Ensure(ctx.Repo, src, PrCommands.BuildMap, Console.Error);
                plan = ReleasePlan.Run(ctx.Repo, map.Graph, new ReleasePlan.Options(list, src, target, k => titles[k], mrs, MergeRequestsNote: note));
            }
            DateOnly? day = p.GetValue(date) is { } d
                ? DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed
                    : throw new StangentException("usage", "--date is yyyy-mm-dd.", ExitCodes.Usage)
                : null;
            var result = ReleaseBuild.Start(ctx.Repo, new ReleaseBuild.Options(target, plan, promoting, Pairs(p.GetValue(hold), "--hold"), Pairs(p.GetValue(without), "--without"),
                p.GetValue(commit), p.GetValue(branch), p.GetValue(branches), day, Pairs(p.GetValue(rewriteKeys), "--rewrite"), p.GetValue(maxCost)), Hooks(ctx));
            ctx.Span.Attributes["stangent.artifact.count"] = (int)result["picked"]!;
            return result;
        }, p.GetValue(format) == "md" ? Render : null));
        release.Subcommands.Add(build);

        var take = new Option<string?>("--take") { Description = "ticket: the ticket's version of each clash; target: the branch's. Leave it out after fixing the files by hand." };
        var which = new Option<string?>("--branch") { Description = "The release branch, when more than one build is open." };
        var format2 = new Option<string>("--format") { Description = "json (default) or md.", DefaultValueFactory = _ => "json" };
        var acceptRewrite = new Option<bool>("--rewrite") { Description = "D628 (3): accept the AI's rewrite made at this stop, once it passed code's four checks." };
        var cont = new Command("continue", "D614 (3): carry on a release build stopped on a conflict: --take ticket, --take target, or (no --take) after fixing the " +
            "files by hand in its worktree (refused while a conflict marker is left); or --rewrite, the AI's checked rewrite accepted (D628). Then the rest is " +
            "picked, and the build ends as `release build` does.") { take, which, format2, acceptRewrite };
        cont.SetAction(p => Cli.Run(p, "release continue", ctx =>
        {
            if (p.GetValue(acceptRewrite))
            {
                if (p.GetValue(take) is not null) throw new StangentException("usage", "--rewrite and --take are two different choices: pick one.", ExitCodes.Usage);
                return ReleaseBuild.AcceptRewrite(ctx.Repo, p.GetValue(which), Hooks(ctx));
            }
            return ReleaseBuild.Continue(ctx.Repo, p.GetValue(which), p.GetValue(take), Hooks(ctx));
        }, p.GetValue(format2) == "md" ? Render : null));
        release.Subcommands.Add(cont);

        var key = new Argument<string>("key") { Description = "The ticket to take out of the release." };
        var why = new Option<string?>("--why") { Description = "Why, for the record (default: the conflict it was dropped at)." };
        var which2 = new Option<string?>("--branch") { Description = "The release branch, when more than one build is open." };
        var format3 = new Option<string>("--format") { Description = "json (default) or md.", DefaultValueFactory = _ => "json" };
        var drop = new Command("drop", "D614 (3): drop a ticket from a release build, stopped or built: its commits come off the branch (the later ones applied " +
            "again as they were, their conflict fixes kept), the tickets after it that change the same files are named, and the build carries on.") { key, why, which2, format3 };
        drop.SetAction(p => Cli.Run(p, "release drop", ctx =>
            ReleaseBuild.Drop(ctx.Repo, TicketKeys.Check(p.GetValue(key)!), p.GetValue(which2), p.GetValue(why), Hooks(ctx)), p.GetValue(format3) == "md" ? Render : null));
        release.Subcommands.Add(drop);
    }

    static string Render(JsonNode? r) => (string?)r?["summary"] ?? (string?)r?["check"] ?? r?.ToJsonString() ?? "";

    static Dictionary<string, string> Pairs(string[]? values, string option)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var v in values ?? [])
        {
            var eq = v.IndexOf('=');
            if (eq <= 0 || eq == v.Length - 1) throw new StangentException("usage", $"{option} takes KEY=why, e.g. {option} PROJ-14=\"waits for PROJ-15\".", ExitCodes.Usage);
            result[TicketKeys.Check(v[..eq].Trim())] = v[(eq + 1)..].Trim();
        }
        return result;
    }

    /// <summary>The suite runs in the shell; Phase 6's review of the branch against the target's map (D565).</summary>
    static ReleaseBuild.Hooks Hooks(CliContext ctx) => new(new ShellRunner(), (target, branch) =>
    {
        var review = PrCommands.Review(ctx.Repo, target, branch, null, freeOnly: true);
        var summary = (string?)review["summary"];
        // Bar 6: the release check folds a review that found nothing and lifts its ⚠ line up top.
        return new ReleaseBuild.BranchReview(PrReview.Markdown(review), summary, PrReview.StaleWarning(review["staleInputs"] as System.Text.Json.Nodes.JsonArray, releaseBranch: true),
            summary is not null && !summary.StartsWith("Nothing found", StringComparison.Ordinal));
    }, Log: line => Console.Error.WriteLine("stangent: " + line));

    /// <summary>Each ticket's title through Phase 3's adapter (Jira, YouTrack, or a replay); a ticket that can't be read says why, and
    /// the plan goes on. With no tracker site and no replay set, none is read.</summary>
    static Dictionary<string, ReleasePlan.Title> Titles(CliContext ctx, IEnumerable<string> keys)
    {
        var t = ctx.Repo.Config.Tickets;
        var result = new Dictionary<string, ReleasePlan.Title>(StringComparer.Ordinal);
        if (t.Site is null && t.Replay is null && ctx.Repo.Config.Adapters.Tickets is null)
        {
            foreach (var k in keys) result[k] = new ReleasePlan.Title(null, "not read: no ticket tracker is set up (tickets.site in stangent.yaml)");
            return result;
        }
        TicketCommands.Async(async () =>
        {
            await using var tracker = TicketCommands.Tracker(ctx);
            foreach (var k in keys.Distinct(StringComparer.Ordinal))
            {
                try { result[k] = new ReleasePlan.Title((await tracker.GetAsync(k)).Summary, null); }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    result[k] = new ReleasePlan.Title(null, $"not read: {e.Message}");
                }
            }
            return 0;
        });
        return result;
    }
}
