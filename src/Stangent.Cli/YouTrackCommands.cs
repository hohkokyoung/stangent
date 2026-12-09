using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Tickets.Secrets;
using Stangent.Tickets.YouTrack;

/// <summary><c>stangent youtrack …</c>: signing in to a YouTrack site with a permanent token (D642).</summary>
static class YouTrackCommands
{
    public static void Add(RootCommand root)
    {
        var youtrack = new Command("youtrack", "YouTrack through its REST API (D642): sign-in with a permanent token.");
        root.Subcommands.Add(youtrack);

        var siteOption = new Option<string?>("--site")
        {
            Description = "The YouTrack address (acme.youtrack.cloud, or https://yt.example.com/youtrack). Default: tickets.site in stangent.yaml.",
            Recursive = true,
        };
        youtrack.Options.Add(siteOption);

        YouTrackSite Site(ParseResult pr, CliContext ctx) => YouTrackSite.Parse(pr.GetValue(siteOption) ?? SiteFromRepo(ctx));

        var login = new Command("login", "Save a permanent token (YouTrack: Profile → Account Security → New token) in the OS keychain, after checking it. " +
            "Reads it from stdin when piped, else asks without echoing.");
        login.SetAction(pr => Cli.Run(pr, "youtrack login", ctx =>
        {
            var site = Site(pr, ctx);
            var token = (Console.IsInputRedirected ? Console.In.ReadToEnd() : JiraCommands.ReadHidden($"Permanent token for {site.Account}: ")).Trim();
            if (token.Length == 0) throw new StangentException("youtrack_no_token", "Give the permanent token on stdin or at the prompt.", ExitCodes.Usage);
            using var client = new YouTrackClient(site, token);
            // Checked before it's kept: a wrong token is never saved.
            var me = Task.Run(() => client.GetAsync("users/me?fields=login,fullName")).GetAwaiter().GetResult();
            SecretStores.Os().Set(YouTrackSite.KeychainService, site.Account, token);
            return new JsonObject
            {
                ["site"] = site.Account,
                ["keychain"] = new JsonObject { ["service"] = YouTrackSite.KeychainService, ["account"] = site.Account },
                ["user"] = new JsonObject { ["login"] = (string?)me["login"], ["fullName"] = (string?)me["fullName"] },
            };
        }));
        youtrack.Subcommands.Add(login);

        var logout = new Command("logout", "Remove the saved token from the OS keychain.");
        logout.SetAction(pr => Cli.Run(pr, "youtrack logout", ctx =>
        {
            var site = Site(pr, ctx);
            return new JsonObject { ["site"] = site.Account, ["removed"] = SecretStores.Os().Remove(YouTrackSite.KeychainService, site.Account) };
        }));
        youtrack.Subcommands.Add(logout);
    }

    /// <summary>tickets.site from the repo's stangent.yaml (<c>--repo</c>, or the nearest), when there is one.</summary>
    static string? SiteFromRepo(CliContext ctx)
    {
        try { return ctx.Repo.Config.Tickets.Site; }
        catch (StangentException e) when (e.Code == "not_initialised") { return null; }
    }
}
