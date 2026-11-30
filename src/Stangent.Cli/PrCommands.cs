using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Tickets.Review;

/// <summary><c>stangent pr …</c>: Phase 6, the review of a change for a senior (D539–D545, phases/6-pr.md).</summary>
static class PrCommands
{
    public static void Add(RootCommand root)
    {
        var pr = new Command("pr", "Phase 6: the review of a change for a senior (D539–D545).");
        root.Subcommands.Add(pr);

        var baseOption = new Option<string>("--base") { Description = "The commit the change starts from (the PR's target); the review reads the change from where the head left it (the merge base, as GitHub's PR diff does). The graph, coverage and flows should describe it.", Required = true };
        var headOption = new Option<string?>("--head") { Description = "The commit the change ends at (default: the working tree, untracked files included). With --post, the PR's pushed head." };
        var formatOption = new Option<string>("--format") { Description = "json (default) or md (the summary comment and the line comments as Markdown).", DefaultValueFactory = _ => "json" };
        var prOption = new Option<int?>("--pr") { Description = "The GitHub PR to post to, with --post (D539)." };
        var postOption = new Option<bool>("--post") { Description = "Post the review to the PR given by --pr: one review in the COMMENT state, the summary as its body, a comment on each finding's line; a re-run edits the summary and never posts a finding twice. Through your own `gh` sign-in (in CI, GITHUB_TOKEN); never approves, never blocks. Without it nothing leaves the machine." };
        var review = new Command("review", "What a change touches and what's risky, built by code (D539–D545): the areas and flows its lines sit on; its impact (untouched callers, where a changed value goes, the PM's rulings it touches); the tests it needs (`tests pick`, shown, not run) and ⚠ on each changed path of a critical flow no test checks; a flag on every changed test expectation (D447); the repo's linters; the fix agent's run when one made it. Contract pr-review v1. Free, no AI; never blocks; posts to a GitHub PR only with --pr <n> --post (D555).") { baseOption, headOption, formatOption, prOption, postOption };
        review.SetAction(p => Cli.Run(p, "pr review", ctx =>
            {
                var number = p.GetValue(prOption);
                var post = p.GetValue(postOption);
                var head = p.GetValue(headOption);
                if (post && number is null) throw new StangentException("usage", "--post needs --pr <n>: the PR to post to.", ExitCodes.Usage);
                if (number is not null && !post) throw new StangentException("usage", "--pr is for posting: add --post to post to the PR. Without it nothing leaves the machine; `--format md` shows the review here.", ExitCodes.Usage);
                if (!post) return PrReview.Run(ctx.Repo, Cli.LoadGraph(ctx), p.GetValue(baseOption)!, head);
                if (head is null) throw new StangentException("usage", "--post needs --head: GitHub reviews a pushed commit, not the working tree.", ExitCodes.Usage);
                if (number <= 0) throw new StangentException("usage", "--pr takes the PR's number.", ExitCodes.Usage);
                var api = new GhApi();
                // The PR first: a fork's is refused before any work (D555 (4)).
                var pull = PrPost.Open(api, PrPost.Repo(ctx.Repo.Root, Environment.GetEnvironmentVariable("GITHUB_REPOSITORY")), number!.Value);
                var result = PrReview.Run(ctx.Repo, Cli.LoadGraph(ctx), p.GetValue(baseOption)!, head);
                result["github"] = PrPost.Post(api, pull, result, Git.Run(ctx.Repo.Root, "rev-parse --show-prefix")?.Trim() ?? "");
                return result;
            },
            p.GetValue(formatOption) == "md" ? r => PrReview.Markdown(r!.AsObject()) + Posted(r!["github"]) : null));
        pr.Subcommands.Add(review);
    }

    static string Posted(JsonNode? posted) => posted is null ? "" :
        $"\n---\n\nPosted to {posted["url"]}: summary {posted["summary"]}; line comments {posted["lineComments"]?["added"]?.AsArray().Count} new, " +
        $"{posted["lineComments"]?["already"]?.AsArray().Count} already there, {posted["lineComments"]?["moved"]?.AsArray().Count} in the summary (off the diff).\n";
}
