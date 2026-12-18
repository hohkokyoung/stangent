using System.CommandLine;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Dashboard;
using Stangent.Tickets.Secrets;

/// <summary><c>stangent github …</c>: the push webhook's secret (D815, D816).</summary>
static class GitHubCommands
{
    public static void Add(RootCommand root)
    {
        var github = new Command("github", "GitHub's push webhook (D816): the secret the dashboard checks each message with.");
        root.Subcommands.Add(github);

        var remove = new Option<bool>("--remove") { Description = "Remove the saved secret instead; every message is then refused." };
        var secret = new Command("webhook-secret",
            "Save the push webhook's secret in the OS keychain, for this project. Make one (`openssl rand -hex 32`), give it here and in GitHub " +
            "(Settings → Webhooks → Add webhook: the tunnel's address and /github, content type application/json, just the push event). " +
            "Reads it from stdin when piped, else asks without echoing; it is never printed.") { remove };
        secret.SetAction(pr => Cli.Run(pr, "github webhook-secret", ctx =>
        {
            var account = GitHubWebhook.Account(ctx.Repo.Root);
            var keychain = new JsonObject { ["service"] = GitHubWebhook.KeychainService, ["account"] = account };
            if (pr.GetValue(remove))
                return new JsonObject { ["keychain"] = keychain, ["removed"] = SecretStores.Os().Remove(GitHubWebhook.KeychainService, account) };
            var value = (Console.IsInputRedirected ? Console.In.ReadToEnd() : JiraCommands.ReadHidden("Webhook secret: ")).Trim();
            if (value.Length < 16) throw new StangentException("github_weak_secret", "Give a secret of at least 16 characters (`openssl rand -hex 32` makes one).", ExitCodes.Usage);
            SecretStores.Os().Set(GitHubWebhook.KeychainService, account, value);
            return new JsonObject { ["keychain"] = keychain, ["saved"] = true };
        }));
        github.Subcommands.Add(secret);
    }
}
