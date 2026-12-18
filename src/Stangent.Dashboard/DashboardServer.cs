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
using Stangent.Core;
using Stangent.Spec.Fsd;

namespace Stangent.Dashboard;

/// <summary>
/// <c>stangent dashboard</c>'s server (D665, D673): ASP.NET Core on 127.0.0.1 only, a JSON API over files the repo already
/// has, and the built pages. Requests naming any other host are refused, so a web page elsewhere can't reach it through a
/// name that points at this machine. D705: the PM's answers, the FSD's words and Save write through
/// <see cref="DashboardWrites"/>; every write is a POST that must carry <see cref="WriteHeader"/> as JSON, which a page on
/// another site can't send without the browser asking first (and this server never says yes), and an Origin, when there
/// is one, of this machine.
/// </summary>
public sealed class DashboardServer : IAsyncDisposable
{
    /// <summary>Points at another folder of built pages (development), as <c>STANGENT_TS_EXTRACTOR</c> does for the extractor.</summary>
    public const string PagesVariable = "STANGENT_DASHBOARD_DIR";

    /// <summary>The header every write carries (D705): a custom header makes a browser ask before sending it from another site.</summary>
    public const string WriteHeader = "X-Stangent";

    readonly WebApplication app;
    readonly DashboardWrites writes;

    DashboardServer(WebApplication app, DashboardWrites writes, Uri url) { this.app = app; this.writes = writes; Url = url; }

    /// <summary>Where the server answers, e.g. <c>http://127.0.0.1:53124/</c>.</summary>
    public Uri Url { get; }

    /// <summary>The built pages beside the stangent assemblies, or the folder <see cref="PagesVariable"/> names.</summary>
    public static string PagesDir() =>
        Environment.GetEnvironmentVariable(PagesVariable) is { Length: > 0 } dir ? Path.GetFullPath(dir) : Path.Combine(AppContext.BaseDirectory, "dashboard");

    /// <summary><c>design/tokens.css</c>, copied beside the assemblies by the build (D672).</summary>
    public static string TokensFile() => Path.Combine(AppContext.BaseDirectory, "dashboard", "tokens.css");

    public static bool PagesBuilt(string pagesDir) => File.Exists(Path.Combine(pagesDir, "index.html"));

    /// <summary>Starts serving <paramref name="repoRoot"/>; <paramref name="port"/> 0 takes a free one.</summary>
    /// <param name="openTracker">D721, D722: opens the ticket tracker <c>stangent.yaml</c> names, for "Check for new comments"
    /// and "Post to KEY"; none, and those say the dashboard has no tracker.</param>
    public static async Task<DashboardServer> StartAsync(string repoRoot, int port, string pagesDir, string tokensFile, CancellationToken ct = default,
        Func<StangentRepo, Stangent.Tickets.IIssueTracker>? openTracker = null, DashboardProjects? projects = null)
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
            if (HttpMethods.IsPost(ctx.Request.Method) && !WriteAllowed(ctx.Request))
            {
                ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next(ctx);
        });

        var writes = new DashboardWrites(repoRoot, openTracker);
        app.MapGet("/api/docs", () => Json(Docs(repoRoot)));
        // D795: the projects opened before on this machine, and the address one of them answers at.
        app.MapGet("/api/projects", () => Do(() => projects?.List(repoRoot) ?? new JsonObject { ["projects"] = new JsonArray() }));
        app.MapPost("/api/projects/open", async (HttpRequest req) =>
        {
            var body = await Body(req);
            return Do(() => (projects ?? throw new StangentException("not_found", "This dashboard shows one project only.", ExitCodes.NotFound)).OpenAsync((string?)body?["path"]).GetAwaiter().GetResult());
        });
        // D796: one of them as a ticket in the project's tracker, by a person's click.
        app.MapPost("/api/edge-cases/ticket", async (HttpRequest req) =>
        {
            var body = await Body(req);
            return Do(() => writes.CreateEdgeCaseTicket((string?)body?["key"]));
        });
        // D706: the FSD as last committed, laid out for reading (and printing to PDF).
        app.MapGet("/api/fsd/{doc}", (string doc) => Known(repoRoot, doc) ? Do(() => FsdReading.Build(repoRoot, doc)) : NoDoc(doc));
        app.MapGet("/api/changes/{doc}", (string doc) => Known(repoRoot, doc) ? Do(() => writes.Changes(doc)) : NoDoc(doc));
        app.MapPost("/api/rule/{doc}", async (string doc, HttpRequest req) =>
        {
            if (!Known(repoRoot, doc)) return NoDoc(doc);
            var body = await Body(req);
            var questions = (body?["questions"] as JsonArray ?? []).Select(q => q is JsonValue v && v.TryGetValue<int>(out var n) ? n : -1).Where(n => n >= 0).ToList();
            return Do(() => writes.Rule(doc, questions, (string?)body?["answer"], (string?)body?["words"], (string?)body?["mapId"], (bool?)body?["takeOut"] == true, (string?)body?["section"]));
        });
        app.MapPost("/api/words/{doc}", async (string doc, HttpRequest req) =>
        {
            if (!Known(repoRoot, doc)) return NoDoc(doc);
            var body = await Body(req);
            return Do(() => writes.Words(doc, (string?)body?["section"], (int?)body?["item"], (string?)body?["mapId"]));
        });
        // D755: a sentence for a behaviour no section mentions, put in the section the PM picked.
        app.MapPost("/api/place/{doc}", async (string doc, HttpRequest req) =>
        {
            if (!Known(repoRoot, doc)) return NoDoc(doc);
            var body = await Body(req);
            return Do(() => writes.Place(doc, (string?)body?["flow"], (string?)body?["section"], (string?)body?["words"], (string?)body?["mapId"]));
        });
        // D762: the PM's answer on a whole feature the FSD leaves out, or on one behaviour the review never listed.
        app.MapPost("/api/rule-on/{doc}", async (string doc, HttpRequest req) =>
        {
            if (!Known(repoRoot, doc)) return NoDoc(doc);
            var body = await Body(req);
            return Do(() => writes.RuleOn(doc, (string?)body?["on"], (string?)body?["answer"], (string?)body?["mapId"]));
        });
        app.MapPost("/api/draft/{doc}", async (string doc, HttpRequest req) =>
        {
            if (!Known(repoRoot, doc)) return NoDoc(doc);
            var body = await Body(req);
            return Do(() => writes.StartDraft(doc, body?["maxCost"]?.ToString()));
        });
        app.MapPost("/api/review/{doc}", (string doc) => Known(repoRoot, doc) ? Do(() => writes.Review(doc)) : NoDoc(doc));
        app.MapPost("/api/save/{doc}", async (string doc, HttpRequest req) =>
        {
            if (!Known(repoRoot, doc)) return NoDoc(doc);
            var body = await Body(req);
            return Do(() => writes.Save(doc, (string?)body?["mapId"]));
        });
        // D708: the Tests page: the test map read, an answer as `tests answer` gives it, and Save (one commit of specs/tests/).
        app.MapGet("/api/tests", () => Do(writes.Tests));
        app.MapPost("/api/tests/answer", async (HttpRequest req) =>
        {
            var body = await Body(req);
            return Do(() => writes.TestAnswer((string?)body?["number"], (string?)body?["call"], (string?)body?["note"], (string?)body?["mapId"]));
        });
        app.MapPost("/api/tests/save", () => Do(writes.SaveTests));
        // D721, D722: the tickets linked to the truth map; a pull of one ("Check for new comments"); a saved ruling posted to it.
        app.MapGet("/api/tickets/{doc}", (string doc) => Known(repoRoot, doc) ? Do(() => writes.Tickets(doc)) : NoDoc(doc));
        app.MapPost("/api/ticket-pull", async (HttpRequest req) =>
        {
            var body = await Body(req);
            return Do(() => writes.PullTicket((string?)body?["key"]));
        });
        // D799: a saved ruling that the app must change, as a ticket in the project's tracker, by a person's click.
        app.MapPost("/api/ruling-ticket/{doc}", async (string doc, HttpRequest req) =>
        {
            if (!Known(repoRoot, doc)) return NoDoc(doc);
            var body = await Body(req);
            return Do(() => writes.CreateRulingTicket(doc, (string?)body?["entry"]));
        });
        app.MapPost("/api/ticket-post/{doc}", async (string doc, HttpRequest req) =>
        {
            if (!Known(repoRoot, doc)) return NoDoc(doc);
            var body = await Body(req);
            return Do(() => writes.PostRuling(doc, (string?)body?["key"], (string?)body?["entry"]));
        });
        app.MapPost("/api/{**rest}", () => Error(StatusCodes.Status404NotFound, "not_found", "No such API."));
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
        return new DashboardServer(app, writes, new Uri(address.TrimEnd('/') + "/"));
    }

    public Task WaitForShutdownAsync(CancellationToken ct = default) => app.WaitForShutdownAsync(ct);

    public async ValueTask DisposeAsync()
    {
        writes.Dispose();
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

    /// <summary>Only a doc the listing names: the id never becomes a path any other way.</summary>
    static bool Known(string repoRoot, string doc) => Docs(repoRoot)["docs"]!.AsArray().Any(d => (string?)d!["id"] == doc);

    static IResult NoDoc(string doc) => Error(StatusCodes.Status404NotFound, "not_found", $"No truth map for '{doc}'. Run `stangent fsd rulings-check {doc}`.");

    /// <summary>D705: a write must come from this server's own pages: JSON, the custom header, and an Origin (when sent) on this machine.</summary>
    public static bool WriteAllowed(HttpRequest req)
    {
        if (!req.Headers.ContainsKey(WriteHeader)) return false;
        if (req.ContentType is not { } type || !type.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)) return false;
        var origin = req.Headers.Origin.ToString();
        if (origin.Length == 0) return true;
        // This server's own port only: a page from another server on this machine (a dev server on :3000) is refused too.
        return Uri.TryCreate(origin, UriKind.Absolute, out var o) && o.Scheme == "http" && o.Host is "127.0.0.1" or "localhost"
            && o.Port == req.HttpContext.Connection.LocalPort;
    }

    static async Task<JsonObject?> Body(HttpRequest req)
    {
        try { return await JsonNode.ParseAsync(req.Body) as JsonObject; }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>A write's answer: its JSON, or what refused it in words (422, or 409 while the AI drafts).</summary>
    static IResult Do(Func<JsonObject> write)
    {
        try { return Json(write()); }
        // A value of the wrong type in the body ("item": "x"): said in the JSON shape, not a bare 500.
        catch (Exception e) when (e is InvalidOperationException or FormatException or OverflowException)
        {
            return Error(StatusCodes.Status400BadRequest, "bad_request", $"The request's body has a value of the wrong type: {e.Message}");
        }
        catch (StangentException e)
        {
            var error = new JsonObject { ["code"] = e.Code, ["message"] = e.Message, ["details"] = new JsonArray([.. e.Details.Select(d => (JsonNode)d)]) };
            var status = e.Code == "busy" ? StatusCodes.Status409Conflict : e.ExitCode == ExitCodes.NotFound ? StatusCodes.Status404NotFound : StatusCodes.Status422UnprocessableEntity;
            return Results.Text(new JsonObject { ["error"] = error }.ToJsonString(), "application/json; charset=utf-8", statusCode: status);
        }
    }

    static IResult TruthMapResult(string repoRoot, string doc)
    {
        if (!Known(repoRoot, doc)) return NoDoc(doc);
        JsonObject? map;
        try { map = JsonNode.Parse(File.ReadAllText(TruthMap.JsonPath(repoRoot, doc))) as JsonObject; }
        catch (System.Text.Json.JsonException e) { return Error(StatusCodes.Status422UnprocessableEntity, "invalid_truth_map", e.Message); }
        if (map is null || (string?)map["contract"] != TruthMap.Contract)
            return Error(StatusCodes.Status422UnprocessableEntity, "invalid_truth_map", $"specs/fsd/{doc}/truth-map.json isn't a truth map.");
        JsonObject page;
        // D762: the rulings sit with their features; a person's wrong line in specs/groups.yaml is said, not hidden.
        try { page = TruthMapPage.Build(map, ProjectName(repoRoot), TruthMapPage.Features.Read(StangentRepo.Discover(repoRoot)), Lines(repoRoot, doc)); }
        catch (StangentException e) { return Error(StatusCodes.Status422UnprocessableEntity, e.Code, e.Message); }
        // D813: the app is prod's code; the page says where it read prod from, or that there is no prod branch yet.
        ProdCode? prod = null;
        try { prod = ProdCode.Find(StangentRepo.Discover(repoRoot)); }
        catch (StangentException) { }
        page["codeChanged"] = CodeChangedSince(repoRoot, (string?)map["review"]?["commit"], prod?.Ref is null ? "HEAD" : prod.Commit);
        page["prodRef"] = prod?.Ref;
        page["prodBranch"] = prod?.Branch;
        // D705: the map the page shows, sent back with an answer so one given against an older map is refused.
        page["mapId"] = PmAnswers.MapId(map);
        return Json(page);
    }

    /// <summary>D803: each sentence's own page; none when the FSD's chapters aren't there to read, and the rest of the page still shows.</summary>
    static ILookup<string, FsdSentences.PageLine>? Lines(string repoRoot, string doc)
    {
        try { return FsdSentences.ForPage(repoRoot, doc); }
        catch (StangentException) { return null; }
    }

    /// <summary>Has the app's own code changed between the commit the FSD was compared at and <paramref name="to"/> (prod's
    /// commit, D813)? Stangent's own files (specs/, .stangent/, stangent.yaml) don't count: rulings and maps change there all
    /// the time. True, false, or null when git can't tell (no commit, not a git repo). Read only: `git diff --quiet`.</summary>
    public static bool? CodeChangedSince(string repoRoot, string? commit, string to = "HEAD")
    {
        if (string.IsNullOrWhiteSpace(commit)) return null;
        var psi = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = repoRoot, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "diff", "--quiet", commit, to, "--", ".", ":(exclude)specs", ":(exclude).stangent", ":(exclude)stangent.yaml" }) psi.ArgumentList.Add(a);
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
