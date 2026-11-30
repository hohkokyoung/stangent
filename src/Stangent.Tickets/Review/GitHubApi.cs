using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Stangent.Core;

namespace Stangent.Tickets.Review;

/// <summary>
/// GitHub's REST API as Phase 6's posting step uses it (D539, D555), behind an interface so tests answer from saved GitHub
/// answers and never reach the network. Paths are the API's own (<c>repos/o/r/pulls/1</c>), queries included.
/// </summary>
public interface IGitHubApi
{
    /// <summary>A GET; the parsed answer.</summary>
    JsonNode Get(string path);

    /// <summary>A write (<c>POST</c>, <c>PUT</c>, <c>PATCH</c>) with a JSON body; the parsed answer.</summary>
    JsonNode Send(string method, string path, JsonObject body);
}

/// <summary>
/// The API through the developer's own <c>gh</c> sign-in (D539 (5)): <c>gh api</c>, which in CI reads <c>GH_TOKEN</c> or
/// <c>GITHUB_TOKEN</c> from the environment by itself. Stangent never reads, asks for or stores a token.
/// </summary>
public sealed class GhApi(TimeSpan? timeout = null) : IGitHubApi
{
    readonly TimeSpan wait = timeout ?? TimeSpan.FromSeconds(60);

    public JsonNode Get(string path) => Call(["api", .. Headers, path], null);

    public JsonNode Send(string method, string path, JsonObject body) =>
        Call(["api", .. Headers, "-X", method, path, "--input", "-"], body.ToJsonString());

    static readonly string[] Headers = ["-H", "Accept: application/vnd.github+json", "-H", "X-GitHub-Api-Version: 2022-11-28"];

    JsonNode Call(string[] args, string? input)
    {
        var psi = new ProcessStartInfo("gh")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";
        psi.Environment["GH_PROMPT_DISABLED"] = "1";
        Process process;
        try { process = Process.Start(psi) ?? throw new Win32Exception(); }
        catch (Win32Exception)
        {
            throw new StangentException("gh_missing",
                "Posting needs the GitHub CLI (`gh`): install it and run `gh auth login`, or in CI set GITHUB_TOKEN for it. Nothing was posted.",
                ExitCodes.Usage);
        }
        using (process)
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (input is not null) process.StandardInput.Write(input);
            process.StandardInput.Close();
            if (!process.WaitForExit(wait))
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw new StangentException("github_failed", $"`gh {args[^1]}` took longer than {wait.TotalSeconds:0} s.", ExitCodes.Failed);
            }
            var output = stdout.Result;
            if (process.ExitCode != 0) throw Failure(args, output, stderr.Result);
            try { return JsonNode.Parse(output.Length == 0 ? "{}" : output) ?? new JsonObject(); }
            catch (JsonException) { throw new StangentException("github_failed", $"`gh api` answered with something that isn't JSON: {Clip(output)}", ExitCodes.Failed); }
        }
    }

    /// <summary>gh prints GitHub's answer on stdout and <c>gh: Not Found (HTTP 404)</c> on stderr; both go in the message.</summary>
    static StangentException Failure(string[] args, string stdout, string stderr)
    {
        string? message = null;
        try { message = (string?)JsonNode.Parse(stdout)?["message"]; } catch (JsonException) { }
        var errors = "";
        try { if (JsonNode.Parse(stdout)?["errors"] is JsonArray e) errors = " " + string.Join("; ", e.Select(x => x is JsonObject o ? (string?)o["message"] ?? o.ToJsonString() : x?.ToString())); }
        catch (JsonException) { }
        var what = $"GitHub refused `{string.Join(' ', args.Where(a => !a.StartsWith("Accept:", StringComparison.Ordinal) && !a.StartsWith("X-GitHub", StringComparison.Ordinal) && a != "-H"))}`: {message ?? Clip(stderr.Trim())}{errors}.";
        if (stderr.Contains("HTTP 401", StringComparison.Ordinal) || stderr.Contains("gh auth login", StringComparison.Ordinal))
            return new StangentException("gh_auth", what + " Sign in with `gh auth login`, or in CI set GITHUB_TOKEN.", ExitCodes.Usage);
        if (stderr.Contains("HTTP 404", StringComparison.Ordinal))
            return new StangentException("not_found", what + " Check the repo and the PR number, and that your sign-in can see the repo.", ExitCodes.NotFound);
        if (stderr.Contains("HTTP 403", StringComparison.Ordinal))
            return new StangentException("github_forbidden", what + " Your sign-in can read the PR but not comment on it (in CI: `permissions: pull-requests: write`).", ExitCodes.Failed);
        return new StangentException("github_failed", what, ExitCodes.Failed);
    }

    static string Clip(string s) => s.Length > 300 ? s[..300] + "…" : s;
}
