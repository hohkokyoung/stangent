using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets;
using Stangent.Tickets.EdgeCases;
using Stangent.Tickets.Secrets;

/// <summary><c>stangent ticket …</c>: a Jira ticket becomes a checked context bundle (Phase 3, D69–D82).</summary>
static class TicketCommands
{
    public static readonly Argument<string> KeyArg = new("key") { Description = "The ticket key, e.g. PROJ-123." };

    public static void Add(RootCommand root)
    {
        var ticket = new Command("ticket", "Jira tickets: pull, starting points, the bundle, bug proof, drafts and posting (Phase 3).");
        root.Subcommands.Add(ticket);

        var pull = new Command("pull", "Read a ticket, its comments and attachments into .stangent/tickets/<KEY>/ (code only, D72).") { KeyArg };
        pull.SetAction(pr => Cli.Run(pr, "ticket pull", ctx => Async(async () =>
        {
            // D794: a known edge case is a ticket Stangent makes itself: no tracker is asked, and no reply to a question can be on it.
            if (EdgeCaseTickets.Is(pr.GetValue(KeyArg)))
            {
                var own = Summary(ctx, await EdgeCaseTickets.PullAsync(ctx.Repo, pr.GetValue(KeyArg)!, Who(ctx)));
                own["read"] = "dashboard";
                return own;
            }
            await using var tracker = Tracker(ctx);
            var t = await TicketPull.RunAsync(ctx.Repo, tracker, pr.GetValue(KeyArg)!);
            // D796: a ticket made from an edge case starts where the case's code is, so no AI searches for it.
            if (EdgeCaseTickets.CaseOf(ctx.Repo.Root, (string)t["key"]!) is { } edgeCase) EdgeCaseTickets.AddStarts(ctx.Repo, (string)t["key"]!, edgeCase, Who(ctx));
            var summary = Summary(ctx, t);
            summary["read"] = tracker.Replaying ? "replay" : "live";
            // Truth map layer 5 (D364, D374): a `Ruling:` reply to the PM's question, drafted into rulings.yaml uncommitted.
            // The pull itself is done and on disk: a reply that can't be read is reported, never a failed pull.
            JsonObject rulings;
            try { rulings = RulingReplies.Read(ctx.Repo, (string)t["key"]!, t); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                rulings = new JsonObject { ["state"] = "failed", ["summary"] = $"`Ruling:` replies weren't read: {e.Message}" };
            }
            if ((string?)rulings["state"] != "off") summary["rulings"] = rulings;
            // D471: answers to the test writer's posted questions, read from the comments after them; never a failed pull.
            JsonObject answers;
            try { answers = Stangent.Tickets.Feature.FeatureAnswers.Read(ctx.Repo, (string)t["key"]!, t); }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                answers = new JsonObject { ["state"] = "failed", ["summary"] = $"Answers to the test writer's questions weren't read: {e.Message}" };
            }
            if ((string?)answers["state"] != "none")
            {
                answers.Remove("hint");
                summary["answers"] = answers;
            }
            return (JsonNode)summary;
        })));
        ticket.Subcommands.Add(pull);

        // D796: a known edge case as a ticket in the project's tracker; and what a fix of one runs on, for fix-run.sh.
        var create = new Command("create", "Create a ticket in the project's tracker (the first of tickets.projects) for a known edge case, EDGECASE-…, under your own login; once only (D796). Writes specs/tests/tickets.json, uncommitted.") { KeyArg };
        create.SetAction(pr => Cli.Run(pr, "ticket create", ctx => Async(async () =>
        {
            await using var tracker = Tracker(ctx);
            return (JsonNode)await EdgeCaseTickets.CreateAsync(ctx.Repo, tracker, pr.GetValue(KeyArg)!, Who(ctx));
        })));
        ticket.Subcommands.Add(create);
        var edge = new Command("edge-case", "Whether a key is a known edge case or the ticket made from one, and the key its fix runs on (D796). Reads only.") { KeyArg };
        edge.SetAction(pr => Cli.Run(pr, "ticket edge-case", ctx => (JsonNode)new JsonObject { ["fixKey"] = EdgeCaseTickets.FixKey(ctx.Repo, pr.GetValue(KeyArg)!) }));
        ticket.Subcommands.Add(edge);

        // AU.1 (D699): every pull of the ticket and what changed between them, from the versions kept under pulls/.
        var historyFormat = new Option<string>("--format") { Description = "json (default) or md." };
        var history = new Command("history", "Every pull of a ticket and what changed between them: description, comments added, edited and deleted, attachments (AU.1, D699).") { KeyArg, historyFormat };
        history.SetAction(pr => Cli.Run(pr, "ticket history", ctx => (JsonNode)TicketHistory.Build(ctx.Repo.Root, pr.GetValue(KeyArg)!),
            pr.GetValue(historyFormat) == "md" ? r => TicketHistory.Markdown(r!.AsObject()) : null));
        ticket.Subcommands.Add(history);

        // AU.3 (D697, D698): the ticket's story in order: pulls, runs from the run log, state changes, earlier runs kept,
        // and which ticket version each record used.
        var auditFormat = new Option<string>("--format") { Description = "json (default) or md." };
        var audit = new Command("audit", "A ticket's story in order: every pull and version, every run that named it with its cost and stops, every state change, every earlier run kept, and which ticket version each proof, fix and draft used (AU.3, D698). Reads only.") { KeyArg, auditFormat };
        audit.SetAction(pr => Cli.Run(pr, "audit", ctx => (JsonNode)TicketAudit.Build(ctx.Repo.Root, pr.GetValue(KeyArg)!),
            pr.GetValue(auditFormat) == "md" ? r => TicketAudit.Markdown(r!.AsObject()) : null));
        root.Subcommands.Add(audit);

        var addOption = new Option<string[]>("--add") { Description = "Add a starting point: a page (id, path or entry point), a symbol (graph id or unique name) or a file (its path in the repo).", AllowMultipleArgumentsPerToken = false };
        var removeOption = new Option<string[]>("--remove") { Description = "Remove a starting point (recorded with who removed it)." };
        var addOutsideOption = new Option<string[]>("--add-outside") { Description = "Mark a part outside the code: '<area>: <what>', area server, network, deployment, data, third-party or other (D83)." };
        var removeOutsideOption = new Option<string[]>("--remove-outside") { Description = "Remove the parts outside the code in an area, or all; with nothing left and no starting point, bug proof runs again (D83)." };
        var refindOption = new Option<bool>("--refind") { Description = "Search for the ticket's files again (D101): the finder's answer is kept while the ticket is unchanged, and marked stale when the code moved on." };
        var points = new Command("points", "The ticket's starting points: the files the file finder found and code checked (D101; code's signals when it's off, D70), your changes; parts outside the code (D83).") { KeyArg, addOption, removeOption, addOutsideOption, removeOutsideOption, refindOption };
        points.SetAction(pr => Cli.Run(pr, "ticket points", ctx =>
        {
            var key = pr.GetValue(KeyArg)!;
            var result = TicketPoints.Update(ctx.Repo, TicketContext.Load(ctx.Repo), key, pr.GetValue(addOption) ?? [], pr.GetValue(removeOption) ?? [], Who(ctx),
                pr.GetValue(addOutsideOption) ?? [], pr.GetValue(removeOutsideOption) ?? [], pr.GetValue(refindOption));
            ctx.Span.Attributes["stangent.artifact.count"] = result["points"]!.AsArray().Count;
            if ((string?)result["ai"]?["status"] == "needed")
                result["next"] = new JsonObject { ["action"] = "prepare", ["command"] = $"stangent ticket prepare {key} --step points" };
            return result;
        }));
        ticket.Subcommands.Add(points);

        var stepOption = new Option<string>("--step") { Description = "The AI step: points, prove, questions or resolution.", Required = true };
        var prepare = new Command("prepare", "Write an AI step's input and name the subagent to run (D60).") { KeyArg, stepOption };
        prepare.SetAction(pr => Cli.Run(pr, "ticket prepare", ctx =>
        {
            var key = pr.GetValue(KeyArg)!;
            var step = StepSpec.Named(pr.GetValue(stepOption)!);
            var run = step.Name switch
            {
                "points" => TicketPoints.Prepare(ctx.Repo, TicketContext.Load(ctx.Repo), key),
                _ => TicketSteps.Prepare(ctx, step, key, pr),
            };
            var json = SpecCommands.Finish(run, key);
            // The file finder searches the repo itself (D101): the driver runs it under these limits.
            if (step.Name == "points" && run.Agent is not null) json["next"]!["limits"] = TicketPoints.DriverLimits(ctx.Repo, key);
            return json;
        }));
        ticket.Subcommands.Add(prepare);

        var usageOption = new Option<string?>("--usage") { Description = "Claude Code's JSON result for the step just run." };
        var check = new Command("check", "Check an AI step's output by code (D18), record it, and say what runs next.") { KeyArg, stepOption, usageOption };
        check.SetAction(pr => Cli.Run(pr, "ticket check", ctx =>
        {
            var key = pr.GetValue(KeyArg)!;
            var step = StepSpec.Named(pr.GetValue(stepOption)!);
            var usage = SpecCommands.ReadUsage(ctx, pr.GetValue(usageOption));
            var claudeResult = pr.GetValue(usageOption) is { } file ? Cli.ReadJson(file) : null;
            var run = step.Name switch
            {
                "points" => TicketPoints.Check(ctx.Repo, TicketContext.Load(ctx.Repo), key, usage, Who(ctx)),
                _ => TicketSteps.Check(ctx, step, key, usage, claudeResult),
            };
            if (step.Name == "points" && run.Status == "retry")
            {
                var retry = run.ToJson(key);
                retry["next"]!["limits"] = TicketPoints.DriverLimits(ctx.Repo, key);
                throw new CheckFailed("check_failed", $"{key}: the code check failed; the file finder gets one retry with the errors.", retry);
            }
            // A reproducer's retry runs under what's left of the attempt's cap (D81).
            if (step.Name == "prove" && run.Status == "retry")
            {
                var retry = run.ToJson(key);
                retry["next"]!["limits"] = Stangent.Tickets.Proof.BugProof.DriverLimits(ctx.Repo, key);
                throw new CheckFailed("check_failed", $"{key}: the code check failed; the reproducer gets one retry with the errors.", retry);
            }
            return SpecCommands.Finish(run, key);
        }));
        ticket.Subcommands.Add(check);

        TicketSteps.Add(ticket);

    }

    public static IIssueTracker Tracker(CliContext ctx, string? key = null) => EdgeCaseTickets.Is(key) ? new EdgeCaseTracker(ctx.Repo) :
        Trackers.Open(ctx.Repo, SecretStores.Os(), Console.Error, new FolderRawSink(TicketPaths.TicketsDir(ctx.Repo.Root)));

    /// <summary>Who made a change, for the record (D70): git's user.name in the repo, else "developer".</summary>
    public static string Who(CliContext ctx)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git", "config user.name") { WorkingDirectory = ctx.Repo.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        try
        {
            using var p = System.Diagnostics.Process.Start(psi)!;
            var name = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit();
            return name.Length > 0 ? name : "developer";
        }
        catch (System.ComponentModel.Win32Exception) { return "developer"; }
    }

    public static T Async<T>(Func<Task<T>> body) => Task.Run(body).GetAwaiter().GetResult();

    static JsonObject Summary(CliContext ctx, JsonObject t)
    {
        var key = (string)t["key"]!;
        var paths = new TicketPaths(ctx.Repo.Root, key);
        return new JsonObject
        {
            ["key"] = key, ["source"] = t["source"]!.DeepClone(), ["type"] = t["ticket"]!["type"]!.DeepClone(),
            ["summary"] = t["ticket"]!["summary"]!.DeepClone(), ["isBug"] = t["isBug"]!.DeepClone(),
            ["comments"] = t["comments"]!.AsArray().Count,
            ["attachments"] = new JsonArray([.. t["attachments"]!.AsArray().Select(a => (JsonNode)new JsonObject
            {
                ["fileName"] = a!["fileName"]!.DeepClone(), ["kind"] = a["kind"]!.DeepClone(), ["hash"] = a["hash"]?.DeepClone(),
                ["chars"] = a["chars"]?.DeepClone(), ["truncated"] = a["truncated"]?.DeepClone(), ["notDownloaded"] = a["notDownloaded"]?.DeepClone(), ["notConverted"] = a["notConverted"]?.DeepClone(),
            })]),
            ["missingBugFields"] = t["bug"]?["missing"]?.DeepClone(),
            ["file"] = paths.Relative(paths.TicketJson),
        };
    }
}
