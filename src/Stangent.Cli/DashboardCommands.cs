using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Dashboard;

/// <summary><c>stangent dashboard</c> (Phase 8, D665, D673, D674, D705): the PM's and developers' pages on this machine; the PM rules,
/// the FSD's words are written and Save commits them from the page.</summary>
static class DashboardCommands
{
    public static void Add(RootCommand root)
    {
        var port = new Option<int>("--port") { Description = "The port to answer on, on 127.0.0.1 only (default: a free one).", DefaultValueFactory = _ => 0 };
        var dashboard = new Command("dashboard",
            "Serve the dashboard on 127.0.0.1 until stopped (Ctrl+C): the pages and a JSON API over the repo's own files. The PM's answers, " +
            "the FSD's words and Save (one commit of specs/fsd/<doc>/ under your git name, never pushed) write through the CLI's own code (D705). " +
            "Prints one envelope with the address as soon as it answers.") { port };
        dashboard.SetAction(pr => Cli.Run(pr, "dashboard", ctx => TicketCommands.Async<JsonNode?>(async () =>
        {
            var root = ctx.Repo.Root;
            var pages = DashboardServer.PagesDir();
            var wanted = pr.GetValue(port);
            if (wanted is < 0 or > 65535) throw new StangentException("usage", "--port must be between 0 and 65535.", ExitCodes.Usage);
            DashboardServer server;
            // D721, D722: the tracker stangent.yaml names, opened per pull or post under this person's own sign-in.
            static Stangent.Tickets.IIssueTracker Open(StangentRepo repo) =>
                Stangent.Tickets.Trackers.Open(repo, Stangent.Tickets.Secrets.SecretStores.Os(), Console.Error, new Stangent.Tickets.FolderRawSink(Stangent.Tickets.TicketPaths.TicketsDir(repo.Root)));
            // D795: another project picked on the page gets its own server, on a free port, until this command stops.
            await using var projects = new DashboardProjects((other, all) => DashboardServer.StartAsync(other, 0, pages, DashboardServer.TokensFile(), openTracker: Open, projects: all));
            try { server = await DashboardServer.StartAsync(root, wanted, pages, DashboardServer.TokensFile(), openTracker: Open, projects: projects); }
            catch (IOException e) { throw new StangentException("port_in_use", $"Port {wanted} on 127.0.0.1 is taken: {e.Message} Leave --port out to take a free one.", ExitCodes.Usage); }
            projects.Started(root, server);
            {
                var docs = DashboardServer.Docs(root)["docs"]!.AsArray();
                // Printed now, not at the end: the server runs until stopped, and whoever started it needs the address.
                Cli.Announce(new JsonObject
                {
                    ["url"] = server.Url.ToString(),
                    ["docs"] = new JsonArray([.. docs.Select(d => (JsonNode)(string)d!["id"]!)]),
                    ["pagesBuilt"] = DashboardServer.PagesBuilt(pages),
                    ["stop"] = "Ctrl+C",
                });
                if (!DashboardServer.PagesBuilt(pages))
                    Console.Error.WriteLine($"warning: the dashboard's pages aren't built in {pages}; only the API answers. Run: npm --prefix tools/dashboard ci && npm --prefix tools/dashboard run build");
                if (docs.Count == 0)
                    Console.Error.WriteLine("warning: no FSD here has a truth map (specs/fsd/<doc>/truth-map.json); the truth map page will say so.");
                await server.WaitForShutdownAsync();
            }
            return null;
        }), _ => string.Empty));
        root.Subcommands.Add(dashboard);
    }
}
