using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Spec.Pages;
using Stangent.Tickets;
using Stangent.Tickets.Feature;
using Stangent.Tickets.Proof;

/// <summary><c>stangent feature …</c>: features through the loop, test-first (D426). The acceptance tests are written by
/// <c>stangent-test-writer</c> and checked by code, approved by a developer, grouped into slices; then <c>stangent fix
/// start --feature</c> builds them slice by slice; the FSD change is drafted from the approved tests.</summary>
static class FeatureCommands
{
    public static void Add(RootCommand root)
    {
        var feature = new Command("feature", "Features through the loop, test-first (D426): acceptance tests written and checked, approved by a developer, built in slices.");
        root.Subcommands.Add(feature);
        var key = TicketCommands.KeyArg;

        var hintOption = new Option<string?>("--hint") { Description = "What the developer wants changed in the tests: they're written again with it, and need approving again." };
        var tests = new Command("tests", "Prepare the test writer's input: the ticket, its FSD sections and rulings, the repo's test levels (D426 (1, 2)).") { key, hintOption };
        tests.SetAction(pr => Cli.Run(pr, "feature tests", ctx =>
        {
            var k = pr.GetValue(key)!;
            var step = AcceptanceTests.Prepare(ctx.Repo, TicketContext.Load(ctx.Repo), k, pr.GetValue(hintOption));
            var json = SpecCommands.Finish(step, k).AsObject();
            if (step.Agent is not null) json["next"]!["limits"] = AcceptanceTests.DriverLimits(ctx.Repo, k);
            return json;
        }));
        feature.Subcommands.Add(tests);

        var usageOption = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the test writer's call." };
        var check = new Command("tests-check", "Check the test writer's tests by code: quotes, levels, no mocks in integration tests, each failing today on its assertion; one retry.") { key, usageOption };
        check.SetAction(pr => Cli.Run(pr, "feature tests-check", ctx =>
        {
            var file = pr.GetValue(usageOption);
            var usage = SpecCommands.ReadUsage(ctx, file);
            var k = pr.GetValue(key)!;
            var step = TicketCommands.Async(() => AcceptanceTests.CheckAsync(ctx.Repo, k, file is null ? null : Cli.ReadJson(file), new ShellRunner(),
                CancellationToken.None, ct => GraphWithTests(ctx.Repo, ct)));
            // A retry runs under what's left of the cap: the limits go with the step before Finish turns a retry into an error.
            var json = step.ToJson(k);
            if (step.Agent is not null) json["next"]!["limits"] = AcceptanceTests.DriverLimits(ctx.Repo, k);
            json["tests"] = AcceptanceTests.Load(new TicketPaths(ctx.Repo.Root, k))?.DeepClone();
            return SpecCommands.Finish(step, k, json);
        }));
        feature.Subcommands.Add(check);

        var formatOption = new Option<string>("--format") { Description = "json (default) or md (for the developer reading them).", DefaultValueFactory = _ => "json" };
        var show = new Command("show", "The acceptance tests as checked, for the developer to read before approving.") { key, formatOption };
        show.SetAction(pr => Cli.Run(pr, "feature show", ctx =>
            (JsonNode?)AcceptanceTests.Load(new TicketPaths(ctx.Repo.Root, pr.GetValue(key)!))
                ?? throw new StangentException("no_tests", $"{pr.GetValue(key)} has no acceptance tests yet.", ExitCodes.NotFound),
            pr.GetValue(formatOption) == "md" ? r => AcceptanceTests.Markdown(r!.AsObject()) : null));
        feature.Subcommands.Add(show);

        var approve = new Command("approve", "A developer approves the acceptance tests: from now on they're frozen (D426 (1), D18).") { key };
        approve.SetAction(pr => Cli.Run(pr, "feature approve", ctx => AcceptanceTests.Approve(ctx.Repo, pr.GetValue(key)!, TicketCommands.Who(ctx))));
        feature.Subcommands.Add(approve);

        var slices = new Command("slices", "Put the approved tests into the feature's one slice by code: unit and integration before browser, every target's commands for its fixer (D426 (3), D452).") { key };
        slices.SetAction(pr => Cli.Run(pr, "feature slices", ctx => TicketCommands.Async(async () =>
        {
            // The graph with the new tests in it, so the waves can tell which slices touch disjoint code.
            return (JsonNode)FeatureSlices.Build(ctx.Repo, pr.GetValue(key)!, await GraphWithTests(ctx.Repo, CancellationToken.None));
        })));
        feature.Subcommands.Add(slices);

        FeatureFsdCommands.Add(feature, key);
    }

    /// <summary>The graph rebuilt with the new tests in it (incrementally), or the stored one when the build fails.</summary>
    static async Task<CodeGraph?> GraphWithTests(StangentRepo repo, CancellationToken ct)
    {
        try { return (await GraphBuilder.BuildAsync(repo, new BuildOptions(Restore: false, Full: false, Log: TextWriter.Null), ct)).Graph; }
        catch (Exception e) when (e is not OperationCanceledException) { return GraphStore.Load(GraphStore.PathFor(repo)); }
    }
}
