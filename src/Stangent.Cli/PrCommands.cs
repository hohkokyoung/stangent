using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Flows;
using Stangent.Graph;
using Stangent.Tickets.Review;

/// <summary><c>stangent pr …</c>: Phase 6, the review of a change for a senior (D539–D545, phases/6-pr.md).</summary>
static class PrCommands
{
    public static void Add(RootCommand root)
    {
        var pr = new Command("pr", "Phase 6: the review of a change for a senior (D539–D545).");
        root.Subcommands.Add(pr);

        var baseOption = new Option<string>("--base") { Description = "The branch the change merges into (main, origin/main). The review reads the change from where the head left it (the merge base, as GitHub's PR diff does) and lays it on the one map of this branch's tip, built or moved there first in a checkout outside the repo (D565; STANGENT_MAP_DIR, else ~/.stangent/maps/).", Required = true };
        var headOption = new Option<string?>("--head") { Description = "The commit the change ends at (default: the working tree, untracked files included). With --post, the PR's pushed head." };
        var formatOption = new Option<string>("--format") { Description = "json (default) or md (the summary comment and the line comments as Markdown).", DefaultValueFactory = _ => "json" };
        var prOption = new Option<int?>("--pr") { Description = "The GitHub PR to post to, with --post (D539)." };
        var postOption = new Option<bool>("--post") { Description = "Post the review to the PR given by --pr: one review in the COMMENT state, the summary as its body, a comment on each finding's line; a re-run edits the summary and never posts a finding twice. Through your own `gh` sign-in (in CI, GITHUB_TOKEN); never approves, never blocks. Without it nothing leaves the machine." };
        var costOption = new Option<string?>("--max-cost") { Description = "The cap in dollars for the AI steps: the change explained, before → after (D561), then the standards check (D542 (2)); or `none` for each call's own cap; else review.maxCost in stangent.yaml. Without either the change isn't explained and the rules aren't checked by AI. With one, this prepares both (the result's `next`, the explainer's first), plugin/scripts/pr-review-run.sh runs each agent and its check (`pr explain-check`, `pr review-check`), and a later `pr review` of the same change shows the words under \"What changed\" and the findings as line comments." };
        var freeOption = new Option<bool>("--free") { Description = "The free review only: no AI step prepared, whatever --max-cost or review.maxCost say; AI sections the PR's posted summary keeps for the same change are still shown (D597: CI with no Claude login)." };
        var review = new Command("review", "What a change touches and what's risky, built by code (D539–D545): the areas and flows its lines sit on; its impact (untouched callers, where a changed value goes, the PM's rulings it touches); the tests it needs (`tests pick`, shown, not run) and ⚠ on each changed path of a critical flow no test checks; a flag on every changed test expectation (D447); the repo's linters; the fix agent's run when one made it; with a cost cap, what the change does, before → after, explained by AI with every sentence tied to a changed line (D561), then the repo's committed rules checked by AI (D542 (2), D557), one cap for both. Contract pr-review v1. Free without a cap; never blocks; posts to a GitHub PR only with --pr <n> --post (D555).") { baseOption, headOption, formatOption, prOption, postOption, costOption, freeOption };
        review.SetAction(p => Cli.Run(p, "pr review", ctx =>
            {
                var number = p.GetValue(prOption);
                var post = p.GetValue(postOption);
                var head = p.GetValue(headOption);
                if (post && number is null) throw new StangentException("usage", "--post needs --pr <n>: the PR to post to.", ExitCodes.Usage);
                if (number is not null && !post) throw new StangentException("usage", "--pr is for posting: add --post to post to the PR. Without it nothing leaves the machine; `--format md` shows the review here.", ExitCodes.Usage);
                var baseRef = p.GetValue(baseOption)!;
                var free = p.GetValue(freeOption);
                if (free && p.GetValue(costOption) is not null) throw new StangentException("usage", "--free and --max-cost don't go together: --free prepares no AI step.", ExitCodes.Usage);
                if (!post) return Review(ctx.Repo, baseRef, head, p.GetValue(costOption), freeOnly: free);
                if (head is null) throw new StangentException("usage", "--post needs --head: GitHub reviews a pushed commit, not the working tree.", ExitCodes.Usage);
                if (number <= 0) throw new StangentException("usage", "--pr takes the PR's number.", ExitCodes.Usage);
                var api = new GhApi();
                // The PR first: a fork's is refused before any work (D555 (4)).
                var slug = PrPost.Repo(ctx.Repo.Root, Environment.GetEnvironmentVariable("GITHUB_REPOSITORY"));
                var pull = PrPost.Open(api, slug, number!.Value);
                var prefix = Git.Run(ctx.Repo.Root, "rev-parse --show-prefix")?.Trim() ?? "";
                // D585: the account posting; D581 (2): the AI sections its summary already holds, for a review of the same change.
                var me = PrPost.Me(api);
                PrKept.Save(ctx.Repo.Root, PrPost.Kept(api, pull, me));
                // D564 (2), D566: the other open PRs into the same base, read only; this review names overlaps, never posts on theirs.
                var result = Review(ctx.Repo, baseRef, head, p.GetValue(costOption),
                    () => PrOthers.FromGitHub(api, slug, number.Value, pull.BaseRef.Length > 0 ? pull.BaseRef : PrOthers.BranchOf(baseRef), prefix), free);
                result["github"] = PrPost.Post(api, pull, result, prefix, me, ctx.Repo.Root);
                return result;
            },
            p.GetValue(formatOption) == "md" ? r => PrReview.Markdown(r!.AsObject()) + Posted(r!["github"]) : null));
        pr.Subcommands.Add(review);

        var usage = new Option<string?>("--usage") { Description = "Claude Code's JSON result of the reviewer's call just made: its tokens and cost count against the cap." };
        var recordOnly = new Option<bool>("--record-only") { Description = "Only add the call's cost to the run, with no check: for a call the driver stopped after (a cap, a limit, an error)." };
        var check = new Command("review-check", "Check the AI standards reviewer's findings on the current part of the PR's change (D542 (2), D443's check): each quotes a rule word for word from a rule file committed at the base and names a line the change adds holding the quoted code; a finding that fails is dropped and listed. One retry per part; then the next part while the cap lasts. `stangent pr review` again shows the kept findings.") { usage, recordOnly };
        check.SetAction(p => Cli.Run(p, "pr review-check", ctx =>
        {
            var spent = SpecCommands.ReadUsage(ctx, p.GetValue(usage));
            if (p.GetValue(recordOnly))
                return PrStandards.Record(ctx.Repo, spent ?? throw new StangentException("usage", "--record-only needs --usage <the call's JSON result>.", ExitCodes.Usage));
            var result = PrStandards.Check(ctx.Repo, spent);
            if ((string?)result["run"] == "retry")
                throw new CheckFailed("check_failed", "pr review: some findings failed the code check; the reviewer gets one retry with the errors.", result);
            return result;
        }));
        pr.Subcommands.Add(check);

        var explainUsage = new Option<string?>("--usage") { Description = "Claude Code's JSON result of the explainer's call just made: its tokens and cost count against the cap." };
        var explainRecordOnly = new Option<bool>("--record-only") { Description = "Only add the call's cost to the run, with no check: for a call the driver stopped after (a cap, a limit, an error)." };
        var explain = new Command("explain-check", "Check the AI explainer's answer on the current part of the PR's change (D561): every before → after and every thing worth checking cites a line the change adds or removes, else it is dropped and said. One retry per part; then the next part while the cap lasts. `stangent pr review` again shows the kept words under \"What changed\".") { explainUsage, explainRecordOnly };
        explain.SetAction(p => Cli.Run(p, "pr explain-check", ctx =>
        {
            var spent = SpecCommands.ReadUsage(ctx, p.GetValue(explainUsage));
            if (p.GetValue(explainRecordOnly))
                return PrExplain.Record(ctx.Repo, spent ?? throw new StangentException("usage", "--record-only needs --usage <the call's JSON result>.", ExitCodes.Usage));
            var result = PrExplain.Check(ctx.Repo, spent);
            if ((string?)result["run"] == "retry")
                throw new CheckFailed("check_failed", "pr explain: some items failed the code check; the explainer gets one retry with the errors.", result);
            return result;
        }));
        pr.Subcommands.Add(explain);

        // D574: the blind second reader's risks and the "prove it" check's verdicts, each checked the same way.
        foreach (var (role, about) in new[]
        {
            (PrExplain.Reader, "Check the blind second reader's answer on the current part of the PR's change (D574 (1)): every risk cites a line the change adds or removes, else it is dropped and said. One retry per part; then the next part while the cap lasts. `stangent pr review` again compares its risks with the explainer's."),
            (PrExplain.Prover, "Check the \"prove it\" answer on the current part's disputed risks (D574 (3)): every risk gets one verdict; a confirmed one has its own rating; a confirmed or wrong one quotes at least one line word for word at its path:line (the head's file, or a line the change removes), else it is dropped and the risk stays unproven. One retry per part."),
        })
        {
            var roleUsage = new Option<string?>("--usage") { Description = $"Claude Code's JSON result of the {role.Agent} call just made: its tokens and cost count against the cap." };
            var roleRecordOnly = new Option<bool>("--record-only") { Description = "Only add the call's cost to the run, with no check: for a call the driver stopped after (a cap, a limit, an error)." };
            var command = new Command(role.CheckCommand, about) { roleUsage, roleRecordOnly };
            command.SetAction(p => Cli.Run(p, $"pr {role.CheckCommand}", ctx =>
            {
                var spent = SpecCommands.ReadUsage(ctx, p.GetValue(roleUsage));
                if (p.GetValue(roleRecordOnly))
                    return PrExplain.Record(role, ctx.Repo, spent ?? throw new StangentException("usage", "--record-only needs --usage <the call's JSON result>.", ExitCodes.Usage));
                var result = PrExplain.Check(role, ctx.Repo, spent);
                if ((string?)result["run"] == "retry")
                    throw new CheckFailed("check_failed", $"pr {role.Name}: some items failed the code check; {role.Who} gets one retry with the errors.", result);
                return result;
            }));
            pr.Subcommands.Add(command);
        }
    }

    /// <summary>D565: the review against the one map, of the base's tip (`main` as it is now), made or moved there first.</summary>
    internal static JsonObject Review(StangentRepo repo, string baseRef, string? head, string? maxCost, Func<IReadOnlyList<PrOthers.Other>>? others = null, bool freeOnly = false)
    {
        // Held through the review: another review can't move the checkout while this one reads its flows (fresh check).
        using var map = PrMap.Ensure(repo, baseRef, BuildMap, Console.Error);
        return PrReview.Run(repo, map.Graph, baseRef, head, new PrReview.Options(MaxCost: maxCost, MapRoot: map.Root, OtherPrs: others,
            Kept: PrKept.Load(repo.Root), FreeOnly: freeOnly));
    }

    /// <summary>`graph build`, then `flows build`, in the map's checkout (D565): the graph starts from the one already there.</summary>
    internal static CodeGraph BuildMap(StangentRepo checkout, TextWriter log)
    {
        var (graph, _) = GraphBuilder.BuildAsync(checkout, new BuildOptions(Restore: true, Full: false, Log: log)).GetAwaiter().GetResult();
        var set = FlowBuilder.Build(graph, checkout.Root, new FlowSettings { OutsideLibraries = [.. checkout.Config.Flows.OutsideLibraries] });
        FlowFiles.Write(checkout.Root, set, AreaLayout.For(graph, checkout.Root, set));
        return graph;
    }

    static string Posted(JsonNode? posted) => posted is null ? "" :
        $"\n---\n\nPosted to {posted["url"]}: summary {posted["summary"]}; line comments {posted["lineComments"]?["added"]?.AsArray().Count} new, " +
        $"{posted["lineComments"]?["already"]?.AsArray().Count} already there, {posted["lineComments"]?["moved"]?.AsArray().Count} in the summary (off the diff).\n";
}
