using System.CommandLine;
using System.Text.Json;
using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Core.DataCheck;
using Stangent.Core.Phases;
using Stangent.Core.Store;
using Stangent.Core.Telemetry;
using Stangent.Graph;
using Stangent.Graph.Impact;

// The `stangent` CLI: the store's only door (D23). Output follows docs/cli-conventions.md:
// one JSON envelope on stdout, exit codes from ExitCodes, warnings on stderr.

var repoOption = new Option<string?>("--repo") { Description = "Repo to work on (default: the nearest stangent.yaml at or above the current folder).", Recursive = true };
var prettyOption = new Option<bool>("--pretty") { Description = "Indent the JSON output for people.", Recursive = true };
var fileOption = new Option<string?>("--file") { Description = "Read JSON from this file instead of stdin." };

var root = new RootCommand("stangent: specs, code, tests, PRs and tickets, linked through one store.");
root.Options.Add(repoOption);
root.Options.Add(prettyOption);

var init = new Command("init", "Set up stangent in a repo: stangent.yaml, the store folder, .gitignore lines.");
init.SetAction(pr => Cli.Run(pr, "init", ctx =>
{
    var (repo, created) = StangentRepo.Init(pr.GetValue(repoOption) ?? Directory.GetCurrentDirectory());
    ctx.UseRepo(repo);
    return new JsonObject { ["root"] = repo.Root, ["created"] = created, ["store"] = Path.GetRelativePath(repo.Root, repo.StoreRoot), ["ignore"] = GitIgnore.Status(repo) };
}));
root.Subcommands.Add(init);


var status = new Command("status", "What's in the store, whether AI is on, and where telemetry goes.");
status.SetAction(pr => Cli.Run(pr, "status", ctx =>
{
    var entries = ctx.Store.Query(new ArtifactQuery());
    ctx.Span.Attributes["stangent.artifact.count"] = entries.Count;
    var byType = new JsonObject();
    foreach (var group in entries.GroupBy(e => e.Ref[..e.Ref.IndexOf('/')]).OrderBy(g => g.Key, StringComparer.Ordinal))
        byType[group.Key] = group.Count();
    return new JsonObject
    {
        ["root"] = ctx.Repo.Root,
        ["version"] = TelemetryWriter.ServiceVersion,
        ["ai"] = new JsonObject { ["enabled"] = ctx.Repo.Config.Ai.Enabled, ["model"] = ctx.Repo.Config.Ai.Model, ["effort"] = ctx.Repo.Config.Ai.Effort },
        ["artifacts"] = new JsonObject { ["total"] = entries.Count, ["byType"] = byType },
        ["telemetryDir"] = ctx.Telemetry.Dir,
        ["ignore"] = GitIgnore.Status(ctx.Repo),
        // D685: whether the agents that build and run code get Claude Code's sandbox on this machine, and if not, why.
        ["sandbox"] = AgentSandbox.Availability() is var (ok, why) ? new JsonObject { ["available"] = ok, ["why"] = why } : null,
    };
}));
root.Subcommands.Add(status);


var store = new Command("store", "Read and write artifacts.");
root.Subcommands.Add(store);

var refArg = new Argument<string>("ref") { Description = "The artifact, as type/id." };
var get = new Command("get", "Print one artifact.") { refArg };
get.SetAction(pr => Cli.Run(pr, "store get", ctx => ctx.Store.Get(ArtifactRef.Parse(pr.GetValue(refArg)!))));
store.Subcommands.Add(get);

var put = new Command("put", "Validate and write one artifact (JSON on stdin or --file).") { fileOption };
put.SetAction(pr => Cli.Run(pr, "store put", ctx =>
{
    var artifact = Cli.ReadJson(pr.GetValue(fileOption)) as JsonObject
        ?? throw new StangentException("invalid_json", "Expected one JSON object.", ExitCodes.Usage);
    ctx.Span.Attributes["stangent.artifact.count"] = 1;
    return StoreBatch.ToJson(ctx.Store.Put(artifact));
}));
store.Subcommands.Add(put);

var sourceArg = new Argument<string>("source") { Description = "Artifact to link from, as type/id." };
var relArg = new Argument<string>("rel") { Description = "Relationship, e.g. implements." };
var targetArg = new Argument<string>("target") { Description = "Artifact to link to, as type/id. Must exist." };
var link = new Command("link", "Add a link between two existing artifacts.") { sourceArg, relArg, targetArg };
link.SetAction(pr => Cli.Run(pr, "store link", ctx => StoreBatch.ToJson(ctx.Store.Link(
    ArtifactRef.Parse(pr.GetValue(sourceArg)!), pr.GetValue(relArg)!, ArtifactRef.Parse(pr.GetValue(targetArg)!)))));
store.Subcommands.Add(link);

var typeOption = new Option<string?>("--type") { Description = "Only this artifact type." };
var linksToOption = new Option<string?>("--links-to") { Description = "Only artifacts linking to this type/id." };
var relOption = new Option<string?>("--rel") { Description = "Only links with this relationship." };
var query = new Command("query", "List artifacts from the index.") { typeOption, linksToOption, relOption };
query.SetAction(pr => Cli.Run(pr, "store query", ctx =>
{
    var entries = ctx.Store.Query(new ArtifactQuery(pr.GetValue(typeOption), pr.GetValue(linksToOption), pr.GetValue(relOption)));
    ctx.Span.Attributes["stangent.artifact.count"] = entries.Count;
    return StoreBatch.QueryJson(entries);
}));
store.Subcommands.Add(query);

var batch = new Command("batch", "Run many get/put/link/query ops in one call; all checked before anything is written.") { fileOption };
batch.SetAction(pr => Cli.Run(pr, "store batch", ctx =>
{
    var ops = Cli.ReadJson(pr.GetValue(fileOption)) as JsonArray
        ?? throw new StangentException("invalid_json", "Expected a JSON array of ops.", ExitCodes.Usage);
    ctx.Span.Attributes["stangent.artifact.count"] = ops.Count;
    return StoreBatch.Run(ctx.Store, ops);
}));
store.Subcommands.Add(batch);

var cost = new Command("cost", "What AI steps have cost in this repo: read from telemetry, no AI.");
root.Subcommands.Add(cost);
var costStepOption = new Option<string>("--step") { Description = "The command that records the calls, e.g. \"spec check\".", Required = true };
var costCallsOption = new Option<int>("--calls") { Description = "How many calls the run is expected to make, at least.", Required = true };
var costEstimate = new Command("estimate", "calls × this step's average cost so far. No earlier call means no estimate, and it says so.") { costStepOption, costCallsOption };
costEstimate.SetAction(pr => Cli.Run(pr, "cost estimate", ctx => CostHistory.Estimate(ctx.Repo.Root, pr.GetValue(costStepOption)!, pr.GetValue(costCallsOption))));
cost.Subcommands.Add(costEstimate);

var runCheck = new Command("run-check", "Did a run change the app's files? By git, before and after; stangent's own folders are left out (T.5).");
root.Subcommands.Add(runCheck);
var snapshotOption = new Option<string>("--snapshot") { Description = "The file holding the 'before' state.", Required = true };
var runBefore = new Command("before", "Write what git says now.") { snapshotOption };
runBefore.SetAction(pr => Cli.Run(pr, "run-check before", ctx =>
{
    var snapshot = Stangent.Spec.Checks.AppFiles.Snapshot(ctx.Repo.Root);
    File.WriteAllText(pr.GetValue(snapshotOption)!, snapshot.ToJsonString());
    return new JsonObject { ["checked"] = (bool)snapshot["checked"]! };
}));
runCheck.Subcommands.Add(runBefore);
var runAfter = new Command("after", "Compare with what `before` wrote. Exit 1 when anything changed.") { snapshotOption };
runAfter.SetAction(pr => Cli.Run(pr, "run-check after", ctx =>
{
    var report = Stangent.Spec.Checks.AppFiles.Compare(ctx.Repo.Root, Cli.ReadJson(pr.GetValue(snapshotOption)!) as JsonObject
        ?? throw new StangentException("invalid_json", "Expected the JSON object `run-check before` wrote.", ExitCodes.Usage));
    if ((bool)report["ok"]! == false) throw new CheckFailed("app_files_changed", "The run changed the app's files.", report);
    return report;
}));
runCheck.Subcommands.Add(runAfter);

var index = new Command("index", "The SQLite index derived from the store files.");
root.Subcommands.Add(index);
var rebuild = new Command("rebuild", "Rebuild the index from the store files (validates every file).");
rebuild.SetAction(pr => Cli.Run(pr, "index rebuild", ctx =>
{
    var count = ctx.Store.RebuildIndex();
    ctx.Span.Attributes["stangent.artifact.count"] = count;
    return new JsonObject { ["artifacts"] = count };
}));
index.Subcommands.Add(rebuild);
var dump = new Command("dump", "Print the index contents in a stable order.");
dump.SetAction(pr => Cli.Run(pr, "index dump", ctx => ctx.Store.DumpIndex()));
index.Subcommands.Add(dump);

var phases = new Command("phases", "The roadmap's phase files.");
root.Subcommands.Add(phases);
var dirOption = new Option<string>("--dir") { Description = "Folder of phase files.", DefaultValueFactory = _ => "phases" };
var roadmapOption = new Option<string?>("--roadmap") { Description = "Roadmap to compare statuses with (default: roadmap.md next to the phases folder)." };
var check = new Command("check", "Flag phases consuming an old contract version, and statuses that disagree with the roadmap (D20).") { dirOption, roadmapOption };
check.SetAction(pr => Cli.Run(pr, "phases check", ctx =>
{
    var dir = Path.GetFullPath(pr.GetValue(dirOption)!);
    var roadmap = pr.GetValue(roadmapOption) ?? Path.Combine(Path.GetDirectoryName(dir)!, "roadmap.md");
    var report = PhaseCheck.Run(dir, roadmap);
    if (report["ok"]!.GetValue<bool>()) return report;
    throw new CheckFailed("phases_need_attention", "Some phases need attention; see result.problems.", report);
}));
phases.Subcommands.Add(check);

var data = new Command("data", "Client data in the repo (D56, D113).");
root.Subcommands.Add(data);
var termsOption = new Option<string?>("--terms") { Description = $"Terms file outside the repo (default: ${ClientDataCheck.TermsVariable}, then ~/.config/stangent/client-terms.txt)." };
var dataCheck = new Command("check", "Flag tracked documents and lines holding a client term. Never prints a term.") { termsOption };
dataCheck.SetAction(pr => Cli.Run(pr, "data check", _ =>
{
    var report = ClientDataCheck.Run(pr.GetValue(repoOption) ?? Directory.GetCurrentDirectory(), pr.GetValue(termsOption),
        Environment.GetEnvironmentVariable(ClientDataCheck.TermsVariable), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
    if (report["ok"]!.GetValue<bool>()) return report;
    throw new CheckFailed("client_data_found", "Client data found; see result.findings.", report);
}));
data.Subcommands.Add(dataCheck);

var state = new Command("state", "Lifecycles: what moved, when and who moved it (D114).");
root.Subcommands.Add(state);
var stateKindArg = new Argument<string>("kind") { Description = "The lifecycle: " + string.Join(", ", StateKinds.All.Select(k => k.Name)) + "." };
var stateIdArg = new Argument<string>("id") { Description = "The item's id." };
var stateHistory = new Command("history", "One item's moves, oldest first.") { stateKindArg, stateIdArg };
stateHistory.SetAction(pr => Cli.Run(pr, "state history", ctx => new JsonObject
{
    ["kind"] = pr.GetValue(stateKindArg)!, ["id"] = pr.GetValue(stateIdArg)!,
    ["moves"] = new JsonArray([.. StateChanges.History(ctx.Repo.Root, pr.GetValue(stateKindArg)!, Stangent.Spec.Trace.TraceFindings.EntryOf(ctx.Repo.Root, pr.GetValue(stateIdArg)!) ?? pr.GetValue(stateIdArg)!).Select(m => (JsonNode)m.ToJson())]),
}));
state.Subcommands.Add(stateHistory);

var graph = new Command("graph", "The code graph (D25–D27): build it, then ask what a change affects.");
root.Subcommands.Add(graph);
var noRestoreOption = new Option<bool>("--no-restore") { Description = "Skip `dotnet restore` (packages must already be restored)." };
var fullOption = new Option<bool>("--full") { Description = "Re-extract every project instead of only those that changed." };
var build = new Command("build", "Build or update .stangent/graph.sqlite from the code.") { noRestoreOption, fullOption };
build.SetAction(pr => Cli.Run(pr, "graph build", ctx =>
{
    var (_, stats) = GraphBuilder.BuildAsync(ctx.Repo, new BuildOptions(!pr.GetValue(noRestoreOption), pr.GetValue(fullOption), Console.Error))
        .GetAwaiter().GetResult();
    ctx.Span.Attributes["stangent.artifact.count"] = stats.Nodes;
    return JsonSerializer.SerializeToNode(stats, Cli.Json);
}));
graph.Subcommands.Add(build);

var symbolOption = new Option<string?>("--symbol") { Description = "A graph id, or a name like OrderProcessingService.PlaceOrderAsync." };
var fileImpactOption = new Option<string?>("--file") { Description = "Every point declared in this file." };
var diffOption = new Option<string?>("--diff") { Description = "A git range (base..head), or one ref compared with the working tree." };
var expandOption = new Option<string?>("--expand") { Description = "Show every item of one group: " + string.Join(", ", ImpactAnalyzer.Groups) + "." };
var maxDepthOption = new Option<int?>("--max-depth") { Description = "Leave out everything more than this many lines from the change (1 = direct dependents only)." };
var formatOption = new Option<string>("--format") { Description = "json (default) or md (prints Markdown instead of the JSON envelope).", DefaultValueFactory = _ => "json" };
var impact = new Command("impact", "What a change affects, grouped, labelled and nearest first (D27).") { symbolOption, fileImpactOption, diffOption, expandOption, maxDepthOption, formatOption };
impact.SetAction(pr =>
{
    var given = new[] { ("symbol", pr.GetValue(symbolOption)), ("file", pr.GetValue(fileImpactOption)), ("diff", pr.GetValue(diffOption)) }
        .Where(g => g.Item2 is not null).ToList();
    var markdown = pr.GetValue(formatOption) == "md";
    return Cli.Run(pr, "graph impact", ctx =>
    {
        if (given.Count != 1) throw new StangentException("usage", "Give exactly one of --symbol, --file or --diff.", ExitCodes.Usage);
        var report = Cli.Analyzer(ctx).Analyze(new ChangeSpec(given[0].Item1, given[0].Item2!), ctx.Repo.Root, pr.GetValue(expandOption), pr.GetValue(maxDepthOption),
            (reached, expand) => Stangent.Spec.Trace.FsdImpact.Sections(ctx.Repo.Root, reached, expand));
        var errors = SchemaRegistry.Embedded.Validate("impact-report.v5.json", report.ToJsonString());
        if (errors.Count > 0) throw new StangentException("invalid_report", "The impact report broke its contract (a stangent bug).", ExitCodes.Failed, errors);
        ctx.Span.Attributes["stangent.artifact.count"] = report["groups"]!.AsArray().Sum(g => (int)g!["total"]!);
        return report;
    }, markdown ? r => ImpactAnalyzer.Markdown(r!.AsObject()) : null);
});
graph.Subcommands.Add(impact);

var idArg = new Argument<string>("symbol") { Description = "A graph id, or a name like OrderProcessingService.PlaceOrderAsync." };
var show = new Command("show", "A point and the lines in and out of it.") { idArg };
show.SetAction(pr => Cli.Run(pr, "graph show", ctx => Cli.Show(ctx, pr.GetValue(idArg)!)));
graph.Subcommands.Add(show);

var valueArg = new Argument<string>("symbol") { Description = "A property, field or setting (or a method or type: the data it reads or holds), as a graph id or a name like MediaBrowserSettings.Host." };
var valueMaxOption = new Option<int>("--max-places") { Description = "List at most this many places (the bundle lists 15).", DefaultValueFactory = _ => 200 };
var value = new Command("value", "Where a value goes (D458): what reads it, what those readers call with it, up to 5 steps, stopping where it leaves the app; every place 🟡.") { valueArg, valueMaxOption, formatOption };
value.SetAction(pr => Cli.Run(pr, "graph value", ctx =>
{
    var g = Cli.LoadGraph(ctx);
    var symbol = pr.GetValue(valueArg)!;
    var matches = new ImpactAnalyzer(g).Resolve(symbol);
    if (matches.Count == 0) throw new StangentException("not_found", $"Nothing in the graph matches '{symbol}'.", ExitCodes.NotFound);
    var path = new ValuePath(g);
    var data = matches.SelectMany(path.DataOf).DistinctBy(n => n.Id).ToList();
    var answer = path.Walk(data, maxPlaces: Math.Max(1, pr.GetValue(valueMaxOption)));
    ctx.Span.Attributes["stangent.artifact.count"] = answer.Places.Count;
    var json = ValuePath.ToJson(answer, matches.Select(m => new JsonObject { ["node"] = m.Id, ["name"] = m.Name, ["data"] = new JsonArray([.. path.DataOf(m).Select(d => (JsonNode)d.Id)]) }),
        data.Count == 0 ? [$"`{symbol}` holds no property, field or setting the graph can follow"] : []);
    json["symbol"] = symbol;
    return json;
}, pr.GetValue(formatOption) == "md" ? r => { var sb = new System.Text.StringBuilder($"# Where `{r!["symbol"]}` goes\n\n"); ValuePath.Markdown(sb, r!.AsObject()); return sb.ToString(); } : null));
graph.Subcommands.Add(value);

var whereArg = new Argument<string>("symbol") { Description = "A graph id, or a name like OrderProcessingService.PlaceOrderAsync." };
var where = new Command("where", "A symbol's file and lines at the commit the graph was built from, ready to cite.") { whereArg };
where.SetAction(pr => Cli.Run(pr, "graph where", ctx =>
{
    var g = Cli.LoadGraph(ctx);
    var symbol = pr.GetValue(whereArg)!;
    var matches = SymbolLines.Where(g, symbol);
    if (matches.Count == 0) throw new StangentException("not_found", $"Nothing in the graph matches '{symbol}'.", ExitCodes.NotFound);
    ctx.Span.Attributes["stangent.artifact.count"] = matches.Count;
    var repoName = SymbolLines.RepoName(ctx.Repo.Root);
    return new JsonObject
    {
        ["symbol"] = symbol, ["commit"] = SymbolLines.CommitOf(g), ["head"] = Cli.Head(ctx), ["repo"] = repoName,
        ["dirty"] = g.DirtyFiles is null ? null : g.DirtyFiles.Count > 0,
        ["dirtyFiles"] = new JsonArray([.. (g.DirtyFiles ?? []).Select(f => (JsonNode)f)]),
        ["ambiguous"] = matches.Count > 1,
        ["matches"] = new JsonArray([.. matches.Select(m => (JsonNode)m.ToJson(repoName))]),
    };
}));
graph.Subcommands.Add(where);

var screenOption = new Option<string?>("--screen") { Description = "Only this screen: a route like /orders/:id, or a page id." };
var screenTests = new Command("screen-tests", "Existing Playwright specs that open a screen, and the goto calls the code couldn't resolve (D115).") { screenOption };
screenTests.SetAction(pr => Cli.Run(pr, "graph screen-tests", ctx =>
{
    var answer = PlaywrightLinks.Answer(Cli.LoadGraph(ctx), SymbolLines.RepoName(ctx.Repo.Root), pr.GetValue(screenOption));
    ctx.Span.Attributes["stangent.artifact.count"] = answer["links"]!.AsArray().Count;
    return answer;
}));
graph.Subcommands.Add(screenTests);

var exportArg = new Argument<string>("path") { Description = "File to write (gzip'd JSON lines)." };
var export = new Command("export", "Write the graph to one file, the unit CI shares (D25).") { exportArg };
export.SetAction(pr => Cli.Run(pr, "graph export", ctx =>
{
    var g = Cli.LoadGraph(ctx);
    GraphStore.Export(g, pr.GetValue(exportArg)!);
    return new JsonObject { ["path"] = Path.GetFullPath(pr.GetValue(exportArg)!), ["commit"] = g.Commit, ["hash"] = CanonicalJson.Hash(Convert.ToBase64String(File.ReadAllBytes(pr.GetValue(exportArg)!))) };
}));
graph.Subcommands.Add(export);
var importArg = new Argument<string>("path") { Description = "A file written by graph export." };
var import = new Command("import", "Replace .stangent/graph.sqlite with an exported graph.") { importArg };
import.SetAction(pr => Cli.Run(pr, "graph import", ctx =>
{
    var g = GraphStore.Import(pr.GetValue(importArg)!);
    GraphStore.Save(g, GraphStore.PathFor(ctx.Repo));
    return new JsonObject { ["commit"] = g.Commit, ["nodes"] = g.AllNodes.Count(), ["head"] = Cli.Head(ctx) };
}));
graph.Subcommands.Add(import);

SpecCommands.Add(root);
FsdCommands.Add(root);
AiCommands.Add(root);
JiraCommands.Add(root);
YouTrackCommands.Add(root);
TicketCommands.Add(root);
FixCommands.Add(root);
FeatureCommands.Add(root);
FlowCommands.Add(root);
TestsCommands.Add(root);
GroupsCommands.Add(root);
PrCommands.Add(root);
CiCommands.Add(root);
InventoryCommands.Add(root);
DesignCommands.Add(root);
SkillsCommands.Add(root);
AreaCommands.Add(root);
PageCommands.Add(root);
ReleaseCommands.Add(root);
DashboardCommands.Add(root);
GitHubCommands.Add(root);

return Cli.Execute(root, args, prettyOption);

/// <summary>A check that ran and found problems: exit 1, with the report as the result.</summary>
sealed class CheckFailed(string code, string message, JsonNode result, int exitCode = ExitCodes.Failed, IReadOnlyList<string>? details = null) : StangentException(code, message, exitCode, details)
{
    public JsonNode Result { get; } = result;
}

sealed class CliContext(string? repoPath, TelemetryWriter telemetry, Span span)
{
    StangentRepo? repo;
    FileArtifactStore? store;

    public TelemetryWriter Telemetry { get; private set; } = telemetry;
    public Span Span { get; } = span;
    public StangentRepo Repo => repo ??= UseRepo(StangentRepo.Discover(repoPath ?? Directory.GetCurrentDirectory()));
    public bool HasRepo => repo is not null;
    public FileArtifactStore Store => store ??= new FileArtifactStore(Repo, SchemaRegistry.Embedded);

    public StangentRepo UseRepo(StangentRepo r)
    {
        repo = r;
        if (Environment.GetEnvironmentVariable(TelemetryWriter.DirVariable) is null)
            Telemetry = new TelemetryWriter(r.TelemetryDir, SchemaRegistry.Embedded, TimeProvider.System, Console.Error);
        Span.Attributes["stangent.repo.id"] = r.Id;
        Span.Attributes["stangent.ai.enabled"] = r.Config.Ai.Enabled;
        if (r.Config.RemovedSettings.Count > 0)
            Console.Error.WriteLine($"warning: stangent.yaml still has {string.Join(", ", r.Config.RemovedSettings)}, which no longer do anything: every feature is on (D381). Take them out.");
        return r;
    }
}

static class Cli
{
    static bool pretty;
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static int Execute(RootCommand root, string[] args, Option<bool> prettyOption)
    {
        var parsed = root.Parse(args);
        pretty = parsed.GetValue(prettyOption);
        if (parsed.Errors.Count > 0)
            return Write(Envelope(false, null, "usage", string.Join(" ", parsed.Errors.Select(e => e.Message)), []), ExitCodes.Usage);
        return parsed.Invoke();
    }

    public static CodeGraph LoadGraph(CliContext ctx) => GraphStore.Load(GraphStore.PathFor(ctx.Repo))
        ?? throw new StangentException("no_graph", "No code graph yet. Run `stangent graph build` (or `graph import`).", ExitCodes.NotFound);

    public static ImpactAnalyzer Analyzer(CliContext ctx) => new(LoadGraph(ctx));

    public static string Head(CliContext ctx)
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git", "rev-parse HEAD") { WorkingDirectory = ctx.Repo.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = System.Diagnostics.Process.Start(psi)!;
        var head = p.StandardOutput.ReadToEnd().Trim();
        p.WaitForExit();
        return head;
    }

    public static JsonNode Show(CliContext ctx, string symbol)
    {
        var g = LoadGraph(ctx);
        var analyzer = new ImpactAnalyzer(g);
        var matches = analyzer.Resolve(symbol);
        if (matches.Count == 0) throw new StangentException("not_found", $"Nothing in the graph matches '{symbol}'.", ExitCodes.NotFound);
        var edges = g.AllEdges.ToList();
        var spots = g.AllBlindSpots.ToList();
        JsonArray Lines(IEnumerable<Edge> list, Func<Edge, string> other) => new([.. GraphStore.SortEdges(list).Take(50).Select(e => (JsonNode)new JsonObject
        {
            ["kind"] = e.Kind, ["label"] = e.Label == Label.Certain ? "certain" : "guessed", ["detector"] = e.Detector,
            ["id"] = other(e), ["name"] = analyzer.Find(other(e))?.Name,
        })]);
        return new JsonArray([.. matches.Take(10).Select(n => (JsonNode)new JsonObject
        {
            ["id"] = n.Id, ["name"] = n.Name, ["kind"] = n.Kind, ["file"] = n.File, ["line"] = n.Line, ["isTest"] = n.IsTest,
            ["dependsOn"] = Lines(edges.Where(e => e.Source == n.Id), e => e.Target),
            ["dependedOnBy"] = Lines(edges.Where(e => e.Target == n.Id), e => e.Source),
            ["unresolved"] = new JsonArray([.. spots.Where(b => b.Owner == n.Id).Select(b => (JsonNode)$"{b.File}:{b.Line} {b.Reason}")]),
        })]);
    }

    public static int Run(ParseResult pr, string command, Func<CliContext, JsonNode?> body) => Run(pr, command, body, null);

    /// <summary><paramref name="render"/>, when given, prints its text instead of the JSON envelope on success.</summary>
    public static int Run(ParseResult pr, string command, Func<CliContext, JsonNode?> body, Func<JsonNode?, string>? render)
    {
        var repoPath = pr.GetValue<string?>("--repo");
        var span = DefaultTelemetry().Start(TelemetryWriter.SpanName(command));
        span.Attributes["stangent.command"] = command;
        var ctx = new CliContext(repoPath, DefaultTelemetry(), span);
        int exit;
        JsonObject output;
        try
        {
            // Find the repo up front so telemetry lands in its folder even if the command fails.
            // Commands that need a repo fail inside body() when there is none.
            if (command != "init" && StangentRepo.TryDiscover(repoPath ?? Directory.GetCurrentDirectory()) is { } found)
                ctx.UseRepo(found);
            output = Envelope(true, body(ctx), null, null, []);
            exit = ExitCodes.Ok;
        }
        catch (CheckFailed e)
        {
            output = Envelope(false, e.Result, e.Code, e.Message, e.Details);
            exit = e.ExitCode;
            span.Attributes["stangent.error.code"] = e.Code;
        }
        catch (StangentException e)
        {
            output = Envelope(false, null, e.Code, e.Message, e.Details);
            exit = e.ExitCode;
            span.Attributes["stangent.error.code"] = e.Code;
        }
        span.Attributes["stangent.exit_code"] = exit;
        ctx.Telemetry.End(span, exit == ExitCodes.Ok);
        if (render is not null && exit == ExitCodes.Ok)
        {
            Console.Out.Write(render(output["result"]));
            return exit;
        }
        return Write(output, exit);
    }

    /// <summary>For a command that keeps running (<c>dashboard</c>): its success envelope now, before it ends. The command
    /// then renders nothing at the end, so stdout still holds one envelope.</summary>
    public static void Announce(JsonNode result)
    {
        Write(Envelope(true, result, null, null, []), ExitCodes.Ok);
        Console.Out.Flush();
    }

    public static JsonNode? ReadJson(string? file)
    {
        var text = file is null ? Console.In.ReadToEnd() : File.ReadAllText(file);
        try { return JsonNode.Parse(text); }
        catch (JsonException e) { throw new StangentException("invalid_json", e.Message, ExitCodes.Usage); }
    }

    static TelemetryWriter DefaultTelemetry()
    {
        var dir = Environment.GetEnvironmentVariable(TelemetryWriter.DirVariable)
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".stangent", "telemetry");
        return new TelemetryWriter(dir, SchemaRegistry.Embedded, TimeProvider.System, Console.Error);
    }

    static JsonObject Envelope(bool ok, JsonNode? result, string? code, string? message, IReadOnlyList<string> details)
    {
        var envelope = new JsonObject { ["ok"] = ok };
        if (result is not null) envelope["result"] = result.DeepClone();
        if (!ok)
            envelope["error"] = new JsonObject
            {
                ["code"] = code, ["message"] = message,
                ["details"] = new JsonArray([.. details.Select(d => (JsonNode)d)]),
            };
        return envelope;
    }

    static int Write(JsonObject output, int exit)
    {
        Console.Out.WriteLine(pretty ? CanonicalJson.Serialize(output).TrimEnd('\n') : CanonicalJson.SerializeCompact(output));
        return exit;
    }
}
