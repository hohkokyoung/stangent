using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Spec.Groups;

/// <summary>D761: which feature each behaviour of the app belongs to.</summary>
static class GroupsCommands
{
    public static void Add(RootCommand root)
    {
        var groups = new Command("groups", $"Which feature each behaviour of the app belongs to, with its tests (D761): an FSD section, or a feature no section is about, decided by code with the reason, else by an AI once ({GroupDecider.KeptFile}); what nobody decided is listed. A person's answer in {BehaviourGroups.AnswersFile} wins. Free; reads only.");
        groups.SetAction(pr => Cli.Run(pr, "groups", ctx => BehaviourGroups.Report(ctx.Repo.Root)));

        var cost = new Option<string?>("--max-cost") { Description = "The cost cap in dollars for the AI that decides (rule 9), or `none`. Without it the undecided are counted and the command named." };
        var decide = new Command("decide", "Prepare the behaviours code couldn't place for `stangent-grouper` (D761, D60), checked by `groups decide-check`. Those already decided are never asked again while they read the same.") { cost };
        decide.SetAction(pr => Cli.Run(pr, "groups decide", ctx =>
        {
            var (result, step) = GroupDecider.Run(ctx.Repo, pr.GetValue(cost));
            if (step is null) return result;
            var json = SpecCommands.Finish(step, "groups").AsObject();
            json["next"]!["limits"] = GroupDecider.DriverLimits(ctx.Repo);
            foreach (var (k, v) in result.ToList()) json[k] = v?.DeepClone();
            return json;
        }));
        groups.Subcommands.Add(decide);

        var usage = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the step just run: tokens, cost, model, time." };
        var check = new Command("decide-check", $"Check the AI's answers by code (D761): each behaviour once, a feature that exists or a new name that isn't one's already. Those that pass go into {GroupDecider.KeptFile}; one retry, then the rest stay undecided.") { usage };
        check.SetAction(pr => Cli.Run(pr, "groups decide-check", ctx =>
        {
            var (result, step) = GroupDecider.Check(ctx.Repo, SpecCommands.ReadUsage(ctx, pr.GetValue(usage)));
            var json = step.ToJson("groups");
            foreach (var (k, v) in result.ToList()) json[k] = v?.DeepClone();
            if (step.Status != "retry") return json;
            json["next"]!["limits"] = GroupDecider.DriverLimits(ctx.Repo);
            throw new CheckFailed("check_failed", "groups: some answers failed the code check; the AI gets one retry with the errors.", json);
        }));
        groups.Subcommands.Add(check);
        root.Subcommands.Add(groups);
    }
}
