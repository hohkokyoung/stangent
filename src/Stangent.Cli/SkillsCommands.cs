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
        packs.SetAction(pr => Cli.Run(pr, "skills packs", _ => new JsonObject
        {
            ["packs"] = new JsonArray([.. SkillPacks.AllowList.Select(p => (JsonNode)new JsonObject
            {
                ["id"] = p.Id, ["name"] = p.Name, ["repo"] = p.Repo, ["commit"] = p.Commit, ["path"] = p.Path, ["licence"] = p.License,
                ["into"] = $"{ProjectInstructions.SkillsDir}/{SkillPacks.DesignSkill}/{p.Stage}/", ["why"] = p.Why,
            })]),
            ["notYet"] = "Packs for ASP.NET Core, React, Angular and Flask aren't chosen yet (D432): none is on the list until a person picks one by its bar.",
        }));
        skills.Subcommands.Add(packs);

        var name = new Argument<string>("skill") { Description = $"The skill to add: {SkillPacks.DesignSkill}." };
        var update = new Option<bool>("--update") { Description = "Replace the pinned copies with the allow-list's commits; the conductor is kept." };
        var add = new Command("add", $"Copy allow-listed packs into the repo, pinned and unchanged, and list what code flags; nothing is committed. Today: {SkillPacks.DesignSkill} (D429 (6)).") { name, update };
        add.SetAction(pr => Cli.Run(pr, "skills add", ctx =>
        {
            var skill = pr.GetValue(name)!;
            if (skill != SkillPacks.DesignSkill)
                throw new StangentException("usage", $"`{skill}` isn't a skill stangent adds; it adds `{SkillPacks.DesignSkill}`.", ExitCodes.Usage);
            return SkillPacks.AddDesign(ctx.Repo.Root, pr.GetValue(update));
        }));
        skills.Subcommands.Add(add);
    }
}
