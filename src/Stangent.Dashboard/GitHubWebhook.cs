using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Stangent.Core;
using Stangent.Spec.Fsd;

namespace Stangent.Dashboard;

/// <summary>
/// D815, D816: GitHub's push webhook. A listener of its own, on 127.0.0.1, that answers <c>POST /github</c> and nothing else, so
/// the tunnel a developer opens to it reaches no page and no write of the dashboard's. Each message must carry GitHub's
/// signature, made with the secret <c>stangent github webhook-secret</c> saved in the keychain; a push to an environment's
/// branch fetches that branch, and the pages read it fresh. A message only says something changed: nothing in it is trusted
/// beyond the branch name, which must be one the settings name.
/// </summary>
public sealed class GitHubWebhook : IAsyncDisposable
{
    /// <summary>The keychain service the secret is kept under; the account is <see cref="Account"/>.</summary>
    public const string KeychainService = "stangent-github-webhook";

    readonly WebApplication app;
    public Uri Url { get; }

    GitHubWebhook(WebApplication app, Uri url) => (this.app, Url) = (app, url);

    /// <summary>The project the secret belongs to: <c>origin</c>'s address, else the folder, so two projects keep two secrets.</summary>
    public static string Account(string root)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "remote", "get-url", "origin" }) psi.ArgumentList.Add(a);
        try
        {
            using var p = System.Diagnostics.Process.Start(psi)!;
            var url = p.StandardOutput.ReadToEnd().Trim();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            if (p.ExitCode == 0 && url.Length > 0) return url.EndsWith(".git", StringComparison.Ordinal) ? url[..^4] : url;
        }
        catch (System.ComponentModel.Win32Exception) { }
        return Path.GetFullPath(root);
    }

    /// <summary>Starts the listener; <paramref name="port"/> 0 takes a free one. <paramref name="secret"/> is asked per message, so one
    /// saved while the dashboard runs is used at once.</summary>
    public static async Task<GitHubWebhook> StartAsync(string root, int port, Func<string?> secret, TextWriter log, CancellationToken ct = default)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, Args = [] });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, port);
            k.Limits.MaxRequestBodySize = 25 * 1024 * 1024;   // GitHub caps a payload at 25 MB
        });
        var app = builder.Build();
        app.MapPost("/github", async (HttpRequest req) =>
        {
            using var buffer = new MemoryStream();
            await req.Body.CopyToAsync(buffer);
            var answer = Handle(root, secret(), req.Headers["X-GitHub-Event"].ToString(), req.Headers["X-Hub-Signature-256"].ToString(), buffer.ToArray());
            if (answer.Fetch.Count > 0)
                _ = Task.Run(() =>
                {
                    var fetched = Environments.Fetch(root, answer.Fetch);
                    log.WriteLine(fetched.Count > 0 ? $"stangent: GitHub said {string.Join(", ", fetched)} moved; fetched." : $"stangent: GitHub said {string.Join(", ", answer.Fetch)} moved, but the fetch failed.");
                });
            return Results.Text(new JsonObject { ["message"] = answer.Message }.ToJsonString(), "application/json; charset=utf-8", statusCode: answer.Status);
        });
        app.MapFallback(() => Results.NotFound());
        await app.StartAsync(ct);
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new GitHubWebhook(app, new Uri(address.TrimEnd('/') + "/github"));
    }

    /// <summary>What a message gets: its status code, why, and the branches to fetch.</summary>
    public sealed record Answer(int Status, string Message, IReadOnlyList<string> Fetch);

    /// <summary>
    /// One message from GitHub: no secret saved, 503; a missing or wrong signature, 401 (checked before anything else is read);
    /// <c>ping</c>, 200; a <c>push</c> to an environment's branch, 202 and that branch to fetch; any other push or event, 200 and
    /// nothing done.
    /// </summary>
    public static Answer Handle(string root, string? secret, string? eventName, string? signature, byte[] body)
    {
        if (string.IsNullOrEmpty(secret))
            return new(StatusCodes.Status503ServiceUnavailable, "No webhook secret is saved for this project: run `stangent github webhook-secret`.", []);
        if (!Signed(secret, signature, body))
            return new(StatusCodes.Status401Unauthorized, "The signature doesn't match the saved secret.", []);
        if (eventName == "ping") return new(StatusCodes.Status200OK, "pong", []);
        if (eventName != "push") return new(StatusCodes.Status200OK, $"'{eventName}' isn't read; only push is.", []);
        string? reference;
        try { reference = (string?)(JsonNode.Parse(body) as JsonObject)?["ref"]; }
        catch (System.Text.Json.JsonException) { return new(StatusCodes.Status400BadRequest, "The push isn't JSON: set the webhook's content type to application/json.", []); }
        catch (InvalidOperationException) { reference = null; }
        if (reference is null || !reference.StartsWith("refs/heads/", StringComparison.Ordinal))
            return new(StatusCodes.Status200OK, "Not a branch: nothing to read.", []);
        var branch = reference["refs/heads/".Length..];
        var repo = StangentRepo.TryDiscover(root);
        var branches = repo is null ? [] : repo.Config.Release.Environments.Values.Append(repo.Config.Release.Prod).ToHashSet(StringComparer.Ordinal);
        return branches.Contains(branch)
            ? new(StatusCodes.Status202Accepted, $"{branch} moved: fetching it.", [branch])
            : new(StatusCodes.Status200OK, $"{branch} isn't an environment's branch (release.prod, release.environments).", []);
    }

    /// <summary>GitHub's <c>X-Hub-Signature-256</c>: <c>sha256=</c> and the hex HMAC-SHA256 of the body, compared in constant time.</summary>
    public static bool Signed(string secret, string? signature, byte[] body)
    {
        if (signature is null || !signature.StartsWith("sha256=", StringComparison.Ordinal)) return false;
        byte[] given;
        try { given = Convert.FromHexString(signature["sha256=".Length..]); }
        catch (FormatException) { return false; }
        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        return given.Length == expected.Length && CryptographicOperations.FixedTimeEquals(given, expected);
    }

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }
}
