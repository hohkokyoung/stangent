using System.CommandLine;
using Stangent.Core;
using Stangent.Tickets;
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
            "changes on the target the source lacks; what couldn't be placed. Ticket titles through the Jira adapter (or its replay). " +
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
            using var map = PrMap.Ensure(ctx.Repo, src, PrCommands.BuildMap, Console.Error);
            var result = ReleasePlan.Run(ctx.Repo, map.Graph, new ReleasePlan.Options(list, src, p.GetValue(to)!, k => titles[k]));
            ctx.Span.Attributes["stangent.artifact.count"] = result["picked"]!.AsArray().Count;
            return result;
        }, p.GetValue(format) == "md" ? r => ReleasePlan.Markdown(r!.AsObject()) : null));
        release.Subcommands.Add(plan);
    }

    /// <summary>Each ticket's title through Phase 3's adapter (Jira, or its replay); a ticket that can't be read says why, and
    /// the plan goes on. With no Jira site and no replay set, none is read.</summary>
    static Dictionary<string, ReleasePlan.Title> Titles(CliContext ctx, IEnumerable<string> keys)
    {
        var t = ctx.Repo.Config.Tickets;
        var result = new Dictionary<string, ReleasePlan.Title>(StringComparer.Ordinal);
        if (t.Site is null && t.Replay is null && ctx.Repo.Config.Adapters.Tickets is null)
        {
            foreach (var k in keys) result[k] = new ReleasePlan.Title(null, "not read: Jira isn't set up (tickets.site in stangent.yaml)");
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
