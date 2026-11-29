using System.CommandLine;
using Stangent.Tickets.Review;

/// <summary><c>stangent pr …</c>: Phase 6, the review of a change for a senior (D539–D545, phases/6-pr.md).</summary>
static class PrCommands
{
    public static void Add(RootCommand root)
    {
        var pr = new Command("pr", "Phase 6: the review of a change for a senior (D539–D545).");
        root.Subcommands.Add(pr);

        var baseOption = new Option<string>("--base") { Description = "The commit the change starts from (the PR's target); the graph, coverage and flows should describe it.", Required = true };
        var headOption = new Option<string?>("--head") { Description = "The commit the change ends at (default: the working tree, untracked files included)." };
        var formatOption = new Option<string>("--format") { Description = "json (default) or md (the summary comment and the line comments as Markdown).", DefaultValueFactory = _ => "json" };
        var review = new Command("review", "What a change touches and what's risky, built by code (D539–D545): the areas and flows its lines sit on; its impact (untouched callers, where a changed value goes, the PM's rulings it touches); the tests it needs (`tests pick`, shown, not run) and ⚠ on each changed path of a critical flow no test checks; a flag on every changed test expectation (D447); the repo's linters; the fix agent's run when one made it. Contract pr-review v1. Free, no AI; never posts, never blocks.") { baseOption, headOption, formatOption };
        review.SetAction(p => Cli.Run(p, "pr review", ctx =>
            PrReview.Run(ctx.Repo, Cli.LoadGraph(ctx), p.GetValue(baseOption)!, p.GetValue(headOption)),
            p.GetValue(formatOption) == "md" ? r => PrReview.Markdown(r!.AsObject()) : null));
        pr.Subcommands.Add(review);
    }
}
