using System.CommandLine;
using Stangent.Tickets;
using Stangent.Tickets.Feature;

/// <summary><c>stangent feature fsd</c> and <c>fsd-check</c> (D426 (4)): the FSD change drafted from the approved tests, written on the feature's branch.</summary>
static class FeatureFsdCommands
{
    public static void Add(Command feature, Argument<string> key)
    {
        var fsd = new Command("fsd", "Prepare the FSD writer's input: the approved acceptance tests and the FSD sections the ticket touches (D426 (4)).") { key };
        fsd.SetAction(pr => Cli.Run(pr, "feature fsd", ctx =>
        {
            var k = pr.GetValue(key)!;
            var step = FeatureFsd.Prepare(ctx.Repo, k);
            var json = SpecCommands.Finish(step, k).AsObject();
            if (step.Agent is not null) json["next"]!["limits"] = FeatureFsd.DriverLimits(ctx.Repo, k);
            return json;
        }));
        feature.Subcommands.Add(fsd);

        var usageOption = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the FSD writer's call." };
        var check = new Command("fsd-check", "Check the FSD draft by code (the section, each sentence one plain line citing approved tests, a replaced sentence once) and write it on the feature's branch.") { key, usageOption };
        check.SetAction(pr => Cli.Run(pr, "feature fsd-check", ctx =>
        {
            var k = pr.GetValue(key)!;
            var step = FeatureFsd.Check(ctx.Repo, k, SpecCommands.ReadUsage(ctx, pr.GetValue(usageOption)));
            var json = step.ToJson(k);
            if (step.Agent is not null) json["next"]!["limits"] = FeatureFsd.DriverLimits(ctx.Repo, k);
            return SpecCommands.Finish(step, k, json);
        }));
        feature.Subcommands.Add(check);
    }
}
