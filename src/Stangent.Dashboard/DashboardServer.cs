using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Stangent.Spec.Fsd;

namespace Stangent.Dashboard;

/// <summary>
/// <c>stangent dashboard</c>'s server (D665, D673): ASP.NET Core on 127.0.0.1 only, a JSON API over files the repo already
/// has, and the built pages. Read only: no request writes anything. Requests naming any other host are refused, so a web
/// page elsewhere can't reach it through a name that points at this machine.
/// </summary>
public sealed class DashboardServer : IAsyncDisposable
{
    /// <summary>Points at another folder of built pages (development), as <c>STANGENT_TS_EXTRACTOR</c> does for the extractor.</summary>
    public const string PagesVariable = "STANGENT_DASHBOARD_DIR";

    readonly WebApplication app;

    DashboardServer(WebApplication app, Uri url) { this.app = app; Url = url; }

    /// <summary>Where the server answers, e.g. <c>http://127.0.0.1:53124/</c>.</summary>
    public Uri Url { get; }

    /// <summary>The built pages beside the stangent assemblies, or the folder <see cref="PagesVariable"/> names.</summary>
    public static string PagesDir() =>
        Environment.GetEnvironmentVariable(PagesVariable) is { Length: > 0 } dir ? Path.GetFullPath(dir) : Path.Combine(AppContext.BaseDirectory, "dashboard");

    /// <summary><c>design/tokens.css</c>, copied beside the assemblies by the build (D672).</summary>
    public static string TokensFile() => Path.Combine(AppContext.BaseDirectory, "dashboard", "tokens.css");

    public static bool PagesBuilt(string pagesDir) => File.Exists(Path.Combine(pagesDir, "index.html"));

    /// <summary>Starts serving <paramref name="repoRoot"/>; <paramref name="port"/> 0 takes a free one.</summary>
    public static async Task<DashboardServer> StartAsync(string repoRoot, int port, string pagesDir, string tokensFile, CancellationToken ct = default)
    {
        // The content root is Stangent's own folder, so nothing in the user's repo (an appsettings.json) configures this server.
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, Args = [] });
        builder.Logging.ClearProviders();   // stdout holds only the command's envelope (docs/cli-conventions.md)
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port));
        var app = builder.Build();

        app.Use(async (ctx, next) =>
        {
            if (ctx.Request.Host.Host is not ("127.0.0.1" or "localhost"))
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            await next(ctx);
        });

        app.MapGet("/api/docs", () => Json(Docs(repoRoot)));
        app.MapGet("/api/truth-map/{doc}", (string doc) => TruthMapResult(repoRoot, doc));
        app.MapGet("/api/{**rest}", () => Error(StatusCodes.Status404NotFound, "not_found", "No such API."));
        app.MapGet("/tokens.css", () => File.Exists(tokensFile)
            ? Results.File(tokensFile, "text/css; charset=utf-8")
            : Results.Text("/* design/tokens.css wasn't copied beside stangent: rebuild it. */", "text/css; charset=utf-8", statusCode: StatusCodes.Status404NotFound));

        if (PagesBuilt(pagesDir))
        {
            var files = new PhysicalFileProvider(pagesDir);
            app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
            // Every page address is the one app's (/truth-map, later /questions): unknown paths get index.html.
            app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = files });
        }
        else
        {
            app.MapFallback(() => Results.Text(
                "The dashboard's pages weren't built. Run: npm --prefix tools/dashboard ci && npm --prefix tools/dashboard run build, then build stangent again.",
                "text/plain; charset=utf-8", statusCode: StatusCodes.Status503ServiceUnavailable));
        }

        await app.StartAsync(ct);
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        return new DashboardServer(app, new Uri(address.TrimEnd('/') + "/"));
    }

    public Task WaitForShutdownAsync(CancellationToken ct = default) => app.WaitForShutdownAsync(ct);

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }

    /// <summary>The project's name (its folder's) and the FSDs that have a truth map.</summary>
    public static JsonObject Docs(string repoRoot)
    {
        var dir = Path.Combine(repoRoot, "specs", "fsd");
        var docs = new JsonArray();
        if (Directory.Exists(dir))
            foreach (var id in Directory.GetDirectories(dir).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal))
                if (File.Exists(TruthMap.JsonPath(repoRoot, id)))
                    docs.Add((JsonNode)new JsonObject { ["id"] = id, ["title"] = Title(repoRoot, id) });
        return new JsonObject { ["project"] = ProjectName(repoRoot), ["docs"] = docs };
    }

    /// <summary>The repo folder's name with a capital, "kavita" → "Kavita": stangent.yaml has no project name.</summary>
    public static string ProjectName(string repoRoot)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(repoRoot));
        return name.Length == 0 ? "This project" : char.ToUpperInvariant(name[0]) + name[1..];
    }

    static string Title(string repoRoot, string doc)
    {
        // document.json is small; the truth map is large and only needed when its page is asked for.
        var document = Path.Combine(FsdImport.DocDir(repoRoot, doc), "document.json");
        try { return File.Exists(document) && JsonNode.Parse(File.ReadAllText(document))?["title"] is JsonValue t ? (string?)t ?? doc : doc; }
        catch (System.Text.Json.JsonException) { return doc; }
    }

    static IResult TruthMapResult(string repoRoot, string doc)
    {
        // Only a doc the listing names: the id never becomes a path any other way.
        var known = Docs(repoRoot)["docs"]!.AsArray().Any(d => (string?)d!["id"] == doc);
        if (!known) return Error(StatusCodes.Status404NotFound, "not_found", $"No truth map for '{doc}'. Run `stangent fsd rulings-check {doc}`.");
        JsonObject? map;
        try { map = JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(repoRoot, doc))) as JsonObject; }
        catch (System.Text.Json.JsonException e) { return Error(StatusCodes.Status422UnprocessableEntity, "invalid_truth_map", e.Message); }
        if (map is null || (string?)map["contract"] != TruthMap.Contract)
            return Error(StatusCodes.Status422UnprocessableEntity, "invalid_truth_map", $"specs/fsd/{doc}/truth-map.json isn't a truth map.");
        var page = TruthMapPage.Build(map, ProjectName(repoRoot));
        page["codeChanged"] = CodeChangedSince(repoRoot, (string?)map["review"]?["commit"]);
        return Json(page);
    }

    /// <summary>Has the app's own code changed since the commit the FSD was compared at? Stangent's own files (specs/,
    /// .stangent/, stangent.yaml) don't count: rulings and maps change there all the time. True, false, or null when git
    /// can't tell (no commit, not a git repo). Read only: `git diff --quiet`.</summary>
    public static bool? CodeChangedSince(string repoRoot, string? commit)
    {
        if (string.IsNullOrWhiteSpace(commit)) return null;
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = repoRoot, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "diff", "--quiet", commit, "HEAD", "--", ".", ":(exclude)specs", ":(exclude).stangent", ":(exclude)stangent.yaml" }) psi.ArgumentList.Add(a);
        try
        {
            using var p = System.Diagnostics.Process.Start(psi)!;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit();
            return p.ExitCode switch { 0 => false, 1 => true, _ => null };
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    static IResult Json(JsonNode node) => Results.Text(node.ToJsonString(), "application/json; charset=utf-8");

    static IResult Error(int status, string code, string message) =>
        Results.Text(new JsonObject { ["error"] = new JsonObject { ["code"] = code, ["message"] = message } }.ToJsonString(), "application/json; charset=utf-8", statusCode: status);
}
