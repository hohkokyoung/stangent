using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets.Skills;

/// <summary><c>stangent skills …</c> (D424, D430, D432): the repo's own skills and the allow-listed online packs, confirmed by a developer.</summary>
static class SkillsCommands
{
    public static void Add(RootCommand root)
    {
        var skills = new Command("skills", "The repo's skills for agents (D424): what Stangent's agents get, the allow-listed packs, and the design skill.");
        root.Subcommands.Add(skills);

        var check = new Command("check", "What the agents get (committed CLAUDE.md, AGENTS.md, DESIGN.md, .claude/skills/*), each skill's format, each pinned copy unchanged, and every line that tells an agent to run a command, fetch a URL or touch a secret.");
        check.SetAction(pr => Cli.Run(pr, "skills check", ctx =>
        {
            var report = SkillPacks.Check(ctx.Repo.Root);
            if (!(bool)report["ok"]!) throw new CheckFailed("skills_check_failed", "A skill failed a check: see problems.", report);
            return report;
        }));
        skills.Subcommands.Add(check);

        var packs = new Command("packs", "The allow-listed online packs, each pinned to a commit with its licence and why it's there.");
        packs.SetAction(pr => Cli.Run(pr, "skills packs", ctx =>
        {
            var stacks = SkillPacks.Detect(ctx.Repo.Root);
            return new JsonObject
            {
                ["stacksDetected"] = new JsonArray([.. stacks.Select(x => (JsonNode)x)]),
                ["packs"] = new JsonArray([.. SkillPacks.AllowList.Select(p => (JsonNode)new JsonObject
                {
                    ["id"] = p.Id, ["name"] = p.Name, ["repo"] = p.Repo, ["commit"] = p.Commit, ["path"] = p.Path, ["licence"] = p.License,
                    ["into"] = p.Stage == "" ? $"{ProjectInstructions.SkillsDir}/{p.Id}/" : $"{ProjectInstructions.SkillsDir}/{SkillPacks.DesignSkill}/{p.Stage}/",
                    ["add"] = p.Stage == "" ? $"stangent skills add {p.Id}" : $"stangent skills add {SkillPacks.DesignSkill}",
                    ["fits"] = p.Stack is null ? null : stacks.Contains(p.Stack), ["why"] = p.Why,
                })]),
                ["notYet"] = "No Flask pack: none met the bar (no official one; the best community one has about 300 stars), D433.",
            };
        }));
        skills.Subcommands.Add(packs);

        var name = new Argument<string>("skill") { Description = $"The skill to add: {SkillPacks.DesignSkill}, or a stack pack's id from `stangent skills packs`." };
        var update = new Option<bool>("--update") { Description = "Replace the pinned copies with the allow-list's commits; the conductor is kept." };
        var add = new Command("add", $"Copy allow-listed packs into the repo, pinned and unchanged, and list what code flags; nothing is committed: {SkillPacks.DesignSkill} (D429 (6)) or a stack pack (D433).") { name, update };
        add.SetAction(pr => Cli.Run(pr, "skills add", ctx =>
        {
            var skill = pr.GetValue(name)!;
            return skill == SkillPacks.DesignSkill ? SkillPacks.AddDesign(ctx.Repo.Root, pr.GetValue(update)) : SkillPacks.AddPack(ctx.Repo.Root, skill, pr.GetValue(update));
        }));
        skills.Subcommands.Add(add);

        var learnCost = new Option<string?>("--max-cost") { Description = "The cost cap in dollars for the AI that learns the skills (rule 9), or `none` for the learner's own cap. Without it the folders and families are counted and the command named." };
        var learn = new Command("learn", "Learn skills from the repo's own code (D424 (4), D439): code lists the main folders and their class families from the graph at HEAD; with --max-cost, `stangent-skill-learner` writes at most 8 skills of at most 5 rules, each citing 2+ real lines (D60), checked by `skills learn-check`.") { learnCost };
        learn.SetAction(pr => Cli.Run(pr, "skills learn", ctx =>
        {
            var (result, step) = SkillLearn.Run(ctx.Repo, pr.GetValue(learnCost));
            if (step is null) return result;
            var json = SpecCommands.Finish(step, "skills learn").AsObject();
            json["next"]!["limits"] = SkillLearn.DriverLimits(ctx.Repo);
            foreach (var (k, v) in result.ToList()) if (k != "next") json[k] = v?.DeepClone();
            return json;
        }));
        skills.Subcommands.Add(learn);

        var usage = new Option<string?>("--usage") { Description = "Claude Code's JSON result of the call just made: its tokens and cost are recorded." };
        var learnCheck = new Command("learn-check", "Check the learner's skills (D439): every cited path:line is in the prepared commit and holds the quoted text; a rule with any failing citation is dropped. One retry; then the passing rules are written to .claude/skills/<folder>/SKILL.md, unpinned and uncommitted.") { usage };
        learnCheck.SetAction(pr => Cli.Run(pr, "skills learn-check", ctx =>
        {
            var (result, step) = SkillLearn.Check(ctx.Repo, SpecCommands.ReadUsage(ctx, pr.GetValue(usage)));
            if (step.Status == "retry")
            {
                var retry = step.ToJson("skills learn");
                retry["next"]!["limits"] = SkillLearn.DriverLimits(ctx.Repo);
                foreach (var (k, v) in result.ToList()) retry[k] = v?.DeepClone();
                throw new CheckFailed("check_failed", "skills learn: some rules failed the code check; the learner gets one retry with the errors.", retry);
            }
            var json = step.ToJson("skills learn");
            foreach (var (k, v) in result.ToList()) if (k != "next") json[k] = v?.DeepClone();
            json["after"] = result["next"]?.DeepClone();
            return json;
        }));
        skills.Subcommands.Add(learnCheck);
    }
}
