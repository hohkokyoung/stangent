using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Tickets.Fix;
using Stangent.Tickets.Proof;

/// <summary><c>stangent fix …</c>: Phase 4's minimal fix loop (D343–D350). <c>plugin/scripts/fix-run.sh</c> drives it; nothing here pushes.</summary>
static class FixCommands
{
    public static void Add(RootCommand root)
    {
        var fix = new Command("fix", "Phase 4's fix loop: one fix agent per bug on its own branch, every check by code (D343–D350). Never pushes.");
        root.Subcommands.Add(fix);
        var key = TicketCommands.KeyArg;

        var baseOption = new Option<string?>("--base") { Description = "The commit or ref the branch starts from (default: HEAD)." };
        var replaceOption = new Option<bool>("--replace") { Description = "Remove this ticket's earlier fix worktree and its stangent/fix-<KEY> branch first." };
        var featureOption = new Option<bool>("--feature") { Description = "A feature (D426): branch stangent/feature-<KEY> with the approved acceptance tests committed first, built slice by slice." };
        var start = new Command("start", "Branch stangent/fix-<KEY> in a worktree at .stangent/fix/<KEY>/worktree, with the bug proof's failing test committed first (D346, D350); --feature for a feature's acceptance tests (D426).") { key, baseOption, replaceOption, featureOption };
        start.SetAction(pr => Cli.Run(pr, "fix start", ctx => pr.GetValue(featureOption)
            ? FixLoop.StartFeature(ctx.Repo, pr.GetValue(key)!, pr.GetValue(baseOption), pr.GetValue(replaceOption))
            : FixLoop.Start(ctx.Repo, pr.GetValue(key)!, pr.GetValue(baseOption), pr.GetValue(replaceOption))));
        fix.Subcommands.Add(start);

        var contextOption = new Option<string>("--context") { Description = "What the fixer gets (D345, D357): files (the ticket, the code, the failing test and the finder's files, the default), ticket (without the files) or bundle (the whole ticket bundle).", DefaultValueFactory = _ => "files" };
        var prepare = new Command("prepare", "Write the fixer's input and the limits the driver runs it under.") { key, contextOption };
        prepare.SetAction(pr => Cli.Run(pr, "fix prepare", ctx => FixLoop.Prepare(ctx.Repo, pr.GetValue(key)!, pr.GetValue(contextOption)!)));
        fix.Subcommands.Add(prepare);

        var usageOption = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the fixer call just run, with the driver's rounds." };
        var check = new Command("check", "Run the checks in order (plan, files, style, build, tests, test reach), then start the second look (D461) and the standards check's reviewer when the repo has rule files; give one retry, and say what runs next.") { key, usageOption };
        check.SetAction(pr => Cli.Run(pr, "fix check", ctx =>
        {
            var file = pr.GetValue(usageOption);
            SpecCommands.ReadUsage(ctx, file);
            var result = TicketCommands.Async(() => FixLoop.CheckAsync(ctx.Repo, pr.GetValue(key)!, file is null ? null : Cli.ReadJson(file), new ShellRunner(), Rebuild));
            if ((string?)result["status"] == "retry")
                throw new CheckFailed("check_failed", $"{pr.GetValue(key)}: a check failed; the fixer gets one retry with the failures.", result);
            return result;
        }));
        fix.Subcommands.Add(check);

        var lookUsage = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the second look's call just run, with the driver's rounds." };
        var look = new Command("look", "The second look after green (D461): record the fixer's look, check its answer for each place on the value path by code (a fixed place's lines changed, a not-same line quoted from the place; one retry), check its edits again, put them back if a check fails.") { key, lookUsage };
        look.SetAction(pr => Cli.Run(pr, "fix look", ctx =>
        {
            var file = pr.GetValue(lookUsage);
            SpecCommands.ReadUsage(ctx, file);
            var result = TicketCommands.Async(() => FixLoop.LookAsync(ctx.Repo, pr.GetValue(key)!, file is null ? null : Cli.ReadJson(file), new ShellRunner(), Rebuild));
            if ((string?)result["status"] == "retry")
                throw new CheckFailed("check_failed", $"{pr.GetValue(key)}: a check failed; the fixer gets one retry with the failures.", result);
            return result;
        }));
        fix.Subcommands.Add(look);

        var reviewUsage = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the reviewer call just run, with the driver's rounds." };
        var standards = new Command("standards", "The standards check (D442, D446): record the reviewer's call, check its findings by code (each rule quoted word for word from a committed rule file, each line one the change adds; one retry), and fail the check on a kept finding, which goes back to the fixer.") { key, reviewUsage };
        standards.SetAction(pr => Cli.Run(pr, "fix standards", ctx =>
        {
            var file = pr.GetValue(reviewUsage);
            SpecCommands.ReadUsage(ctx, file);
            var result = TicketCommands.Async(() => FixLoop.StandardsAsync(ctx.Repo, pr.GetValue(key)!, file is null ? null : Cli.ReadJson(file), new ShellRunner()));
            if ((string?)result["status"] == "retry")
                throw new CheckFailed("check_failed", $"{pr.GetValue(key)}: the standards check failed; the fixer gets one retry with the rule breaks.", result);
            return result;
        }));
        fix.Subcommands.Add(standards);

        var report = new Command("report", "Write report.md and agent-run.json: why it stopped, the plan, each check, the branch (D349).") { key };
        report.SetAction(pr => Cli.Run(pr, "fix report", ctx =>
        {
            var run = FixLoop.Report(ctx.Repo, pr.GetValue(key)!);
            // D21, from the record: the run's settings and the fixer's tokens. Its cost stays on each `fix check` event,
            // where cost estimates read it, so it isn't counted twice.
            if ((string?)run["model"] is { } model) ctx.Span.Attributes["gen_ai.request.model"] = model;
            var fixer = run["steps"]!.AsArray().OfType<JsonObject>().Where(s => (string)s["name"]! == "fixer").ToList();
            if (fixer.Count > 0)
            {
                ctx.Span.Attributes["gen_ai.provider.name"] = "anthropic";
                ctx.Span.Attributes["gen_ai.usage.input_tokens"] = fixer.Sum(s => (long?)s["inputTokens"] ?? 0);
                ctx.Span.Attributes["gen_ai.usage.output_tokens"] = fixer.Sum(s => (long?)s["outputTokens"] ?? 0);
            }
            ctx.Span.Attributes["stangent.phase"] = "4";
            ctx.Span.Attributes["stangent.artifact.count"] = run["checks"]!.AsArray().Count;
            var paths = FixPaths.For(ctx.Repo.Root, pr.GetValue(key)!);
            return new JsonObject
            {
                ["key"] = run["key"]!.DeepClone(), ["stop"] = run["stop"]!.DeepClone(), ["branch"] = run["branch"]!.DeepClone(),
                ["costUsd"] = run["costUsd"]!.DeepClone(), ["report"] = paths.Relative(paths.Report), ["agentRun"] = paths.Relative(paths.AgentRun),
            };
        }));
        fix.Subcommands.Add(report);
    }

    /// <summary>The graph rebuilt in the worktree from its copy of the base graph: only what changed is extracted again.</summary>
    static async Task<CodeGraph?> Rebuild(StangentRepo worktree, CancellationToken ct) =>
        (await GraphBuilder.BuildAsync(worktree, new BuildOptions(Restore: false, Full: false, Log: TextWriter.Null), ct)).Graph;
}
