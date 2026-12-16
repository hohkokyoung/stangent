using System.Text.Json.Nodes;
using Stangent.Core;
using Stangent.Graph;
using Stangent.Graph.Impact;
using Stangent.Spec.Tests;

namespace Stangent.Tickets.Review;

public static partial class PrReview
{
    /// <summary>The committed flow files (<c>specs/flows/index.json</c>), read once: each flow's start, steps and exits with their
    /// lines, its links, and its area folder. Empty when the repo has no flows.</summary>
    public sealed class FlowIndex
    {
        public sealed record Exit(int N, string? At, IReadOnlyList<string> ConditionAts);
        public sealed record Flow(string Id, string Name, string Kind, string Slug, string? Point, string? StartAt,
            IReadOnlyList<(string? At, string? Point)> Steps, IReadOnlyList<Exit> Exits, IReadOnlyList<string> Links);

        public bool Exists { get; private init; }
        public string? Commit { get; private init; }
        public IReadOnlyList<Flow> Flows { get; private init; } = [];
        public IReadOnlyDictionary<string, Flow> ById { get; private init; } = new Dictionary<string, Flow>(StringComparer.Ordinal);
        /// <summary>Flows whose start or a step runs a point: where a caller sits.</summary>
        public ILookup<string, Flow> ByPoint { get; private init; } = Array.Empty<Flow>().ToLookup(f => f.Id);

        public static FlowIndex Load(string root)
        {
            var indexPath = Path.Combine(root, "specs", "flows", "index.json");
            if (!File.Exists(indexPath)) return new FlowIndex();
            var index = JsonNode.Parse(File.ReadAllText(indexPath))!.AsObject();
            var flows = new List<Flow>();
            foreach (var entry in (index["flows"] as JsonArray ?? []).OfType<JsonObject>())
            {
                if ((string?)entry["file"] is not { } file || !File.Exists(Path.Combine(root, file))) continue;
                JsonObject f;
                try { f = Stangent.Flows.FlowFiles.Load(root, file)!; }
                catch (System.Text.Json.JsonException) { continue; }
                var parts = file.Split('/');
                var slug = parts.Length >= 4 && parts[0] == "specs" && parts[1] == "areas" ? parts[2] : "unplaced";
                var exits = (f["exits"] as JsonArray ?? []).OfType<JsonObject>().Select((e, i) => new Exit(i + 1, (string?)e["at"],
                    [.. (e["conditions"] as JsonArray ?? []).OfType<JsonObject>().Select(c => (string?)c["at"]).OfType<string>()])).ToList();
                var steps = (f["steps"] as JsonArray ?? []).OfType<JsonObject>().Select(s => ((string?)s["at"], (string?)s["point"])).ToList();
                flows.Add(new Flow((string)f["id"]!, (string?)f["name"] ?? (string)f["id"]!, (string?)f["kind"] ?? "", slug,
                    (string?)f["start"]?["point"], (string?)f["start"]?["at"], steps, exits,
                    [.. (entry["links"] as JsonArray ?? []).Select(l => (string?)l).OfType<string>()]));
            }
            var byPoint = flows.SelectMany(f => f.Steps.Select(s => s.Point).Append(f.Point).OfType<string>().Distinct(StringComparer.Ordinal).Select(p => (p, f)))
                .ToLookup(x => x.p, x => x.f, StringComparer.Ordinal);
            return new FlowIndex
            {
                Exists = true, Commit = (string?)index["commit"], Flows = flows,
                ById = flows.GroupBy(f => f.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal),
                ByPoint = byPoint,
            };
        }
    }

    /// <summary>A flow the change touches: its main path (a step or its start inside a changed point, or running one), the exits
    /// whose line or condition line the change removes or replaces, and, for a start flow reached only through a touched shared
    /// flow, that flow's id.</summary>
    public sealed record Touched(FlowIndex.Flow Flow, bool Main, IReadOnlyList<FlowIndex.Exit> Exits, string? Through, string? MainAt = null);

    static List<Touched> Touch(FlowIndex index, TestPick.Change change, IReadOnlyList<Point> points)
    {
        var old = OldLines(change);
        var ids = points.Select(p => p.Node.Id).ToHashSet(O);
        bool InSpan(string? at) => Split(at) is { } x && points.Any(p => p.Node.File == x.File && p.Node.Line <= x.Line && x.Line <= Math.Max(p.Node.Line, p.Node.EndLine));
        bool Changed(string? at) => Split(at) is { } x && old.TryGetValue(x.File, out var set) && set.Contains(x.Line);
        var direct = new List<Touched>();
        foreach (var f in index.Flows)
        {
            var main = InSpan(f.StartAt) || f.Point is { } sp && ids.Contains(sp) || f.Steps.Any(s => InSpan(s.At) || s.Point is { } p && ids.Contains(p));
            var exits = f.Exits.Where(e => Changed(e.At) || e.ConditionAts.Any(Changed)).ToList();
            // Where the main path's line comment goes: a step on a line the change replaces, else the first inside a changed point.
            var ats = f.Steps.Select(s => s.At).Prepend(f.StartAt).ToList();
            var mainAt = main ? ats.FirstOrDefault(Changed) ?? ats.FirstOrDefault(InSpan) : null;
            if (main || exits.Count > 0) direct.Add(new Touched(f, main, exits, null, mainAt));
        }
        // A start flow that continues into a touched shared flow runs the changed code on its main path (one hop, as D410).
        var sharedTouched = direct.Where(t => t.Flow.Kind == "shared").Select(t => t.Flow.Id).ToHashSet(O);
        var directIds = direct.Select(t => t.Flow.Id).ToHashSet(O);
        var parents = index.Flows.Where(f => f.Kind != "shared" && !directIds.Contains(f.Id) && f.Links.Any(sharedTouched.Contains))
            .Select(f => new Touched(f, true, [], f.Links.First(sharedTouched.Contains)));
        return [.. direct.Concat(parents)];
    }

    internal static (string File, int Line)? Split(string? at)
    {
        if (at is null) return null;
        var colon = at.LastIndexOf(':');
        return colon > 0 && int.TryParse(at[(colon + 1)..], out var line) ? (at[..colon], line) : null;
    }

    // ---- ranks ------------------------------------------------------------------------------------------------------------

    /// <summary>The PM's rank of each flow (<c>tests answer</c>): its own, else its feature's (D768), else its area's; a shared flow takes the highest rank
    /// of the start flows that continue into it, since it runs on their behalf.</summary>
    sealed class Ranks
    {
        readonly Dictionary<string, (TestPages.AreaRow Area, TestPages.FlowRow Row)> rows = new(StringComparer.Ordinal);
        readonly Dictionary<string, string> rank = new(StringComparer.Ordinal);
        readonly TestPages.TestMap? tests;
        public bool Any { get; }

        public Ranks(TestPages.TestMap? map, FlowIndex index)
        {
            if (map is null) return;
            tests = map;
            Any = map.AreaCalls.Count > 0 || map.SectionCalls.Count > 0 || map.FeatureCalls.Count > 0 || map.FlowCalls.Count > 0;
            foreach (var a in map.Areas)
                foreach (var f in a.Flows) { rows[f.Id] = (a, f); rank[f.Id] = map.CallOf(a, f); }
            foreach (var f in index.Flows.Where(f => f.Kind != "shared" && rank.ContainsKey(f.Id)))
                foreach (var l in f.Links.Where(l => index.ById.TryGetValue(l, out var lf) && lf.Kind == "shared"))
                    rank[l] = Best(rank.GetValueOrDefault(l, ""), rank[f.Id]);
        }

        public string Of(string flow) => rank.GetValueOrDefault(flow, "");
        public (TestPages.AreaRow Area, TestPages.FlowRow Row)? Row(string flow) => rows.TryGetValue(flow, out var r) ? r : null;
        /// <summary>D768: where the change is, in the PM's words: the feature, else the part of the app of what has none.</summary>
        public string? Where(string flow) => Row(flow) is { } r ? tests!.FeatureOf(r.Row)?.Label ?? r.Area.Name : null;
        public static int Order(string r) => r switch { TestPages.Critical => 0, TestPages.Important => 1, TestPages.NotNeeded => 2, _ => 3 };
        static string Best(string a, string b) => Order(a) <= Order(b) ? a : b;
    }

    static string AreaName(Ranks ranks, FlowIndex.Flow f) => ranks.Where(f.Id) ?? f.Slug;

    // ---- what it touches --------------------------------------------------------------------------------------------------

    static JsonObject Touches(TestPages.TestMap? map, FlowIndex index, List<Touched> touched)
    {
        if (!index.Exists) return new JsonObject { ["found"] = "no-flows", ["why"] = "no specs/flows/index.json: run `stangent flows build` to place changes on the app's flows", ["areas"] = new JsonArray() };
        var ranks = new Ranks(map, index);
        var areas = touched.GroupBy(t => AreaName(ranks, t.Flow), O)
            .Select(g => (Name: g.Key, Flows: g.OrderBy(t => Ranks.Order(ranks.Of(t.Flow.Id))).ThenBy(t => t.Flow.Kind == "shared").ThenBy(t => t.Flow.Name, O).ToList()))
            .OrderBy(a => a.Flows.Min(t => Ranks.Order(ranks.Of(t.Flow.Id)))).ThenBy(a => a.Name, O).ToList();
        return new JsonObject
        {
            ["found"] = touched.Count == 0 ? "none" : "touched",
            ["flows"] = touched.Count,
            ["areas"] = new JsonArray([.. areas.Select(a => (JsonNode)new JsonObject
            {
                ["area"] = a.Name,
                ["flows"] = new JsonArray([.. a.Flows.Select(t => (JsonNode)new JsonObject
                {
                    ["id"] = t.Flow.Id, ["name"] = t.Flow.Name, ["kind"] = t.Flow.Kind, ["rank"] = ranks.Of(t.Flow.Id) is { Length: > 0 } r ? r : null,
                    ["how"] = t.Through is { } via ? $"runs the changed shared code ({via})" : t.Main ? "a step changed" : "an exit changed",
                    ["through"] = t.Through is { } through ? (index.ById.TryGetValue(through, out var tf) ? tf.Name : through) : null,
                    ["exits"] = new JsonArray([.. t.Exits.Select(e => (JsonNode)(e.At ?? $"exit {e.N}"))]),
                })]),
            })]),
        };
    }

    // ---- impact (D545) ----------------------------------------------------------------------------------------------------

    static JsonObject Impact(CodeGraph graph, ImpactAnalyzer impact, FlowIndex index, TestPages.TestMap? map, List<Point> points, List<Touched> touched, string root, IReadOnlyCollection<string> changedFiles)
    {
        var files = changedFiles.ToHashSet(O);
        var ranks = new Ranks(map, index);
        var nodes = graph.AllNodes.GroupBy(n => n.Id, O).ToDictionary(g => g.Key, g => g.First(), O);
        var changedIds = points.Select(p => p.Node.Id).ToHashSet(O);
        var calls = graph.AllEdges.Where(e => e.Kind == EdgeKind.Calls).ToLookup(e => e.Target, O);
        var dispatchedFrom = graph.AllEdges.Where(e => e.Kind == EdgeKind.DispatchesTo).ToLookup(e => e.Target, e => e.Source, O);
        var blindOwners = graph.AllBlindSpots.Select(b => b.Owner).ToHashSet(O);
        var guessedInto = graph.AllEdges.Where(e => e.Label != Label.Certain).Select(e => e.Target).ToHashSet(O);

        // Direct callers, through an interface or base method that dispatches to the point (DI code calls the interface).
        // ✅ only for a proven call to the changed code itself (D548's fix attempt, after bar 1 (c)'s fresh check): a call to an
        // interface or base method that dispatches to it may reach another implementation, and a call to a frontend hook
        // (`useX`) is often a call to what the hook returns; both are 🟡 and say so.
        var callers = new Dictionary<string, (Node Node, bool Certain, string Calls)>(O);
        void Add(Edge e, Node changed, string? via)
        {
            if (changedIds.Contains(e.Source) || !nodes.TryGetValue(e.Source, out var c) || c.IsTest) return;
            var hook = changed.Id.StartsWith("ts|", StringComparison.Ordinal) && HookRx().IsMatch(ValuePath.ShortName(changed));
            var certain = e.Label == Label.Certain && via is null && !hook;
            var what = ValuePath.ShortName(changed) + (via is not null ? $" (through {via}, which may reach another implementation)" : hook ? " (a hook: the call may be to what it returns)" : "");
            // A caller with any unsure way to the change stays 🟡, with that way's reason.
            if (!callers.TryGetValue(c.Id, out var known)) callers[c.Id] = (c, certain, what);
            else if (known.Certain && !certain) callers[c.Id] = (c, false, what);
        }
        foreach (var p in points.Where(p => !p.Node.IsTest))
        {
            foreach (var e in calls[p.Node.Id]) Add(e, p.Node, null);
            foreach (var m in dispatchedFrom[p.Node.Id])
                foreach (var e in calls[m]) Add(e, p.Node, nodes.TryGetValue(m, out var mn) ? ShortName(mn.Name) : m);
        }
        (string Area, string Rank) Where(Node n)
        {
            var on = index.ByPoint[n.Id].OrderBy(f => Ranks.Order(ranks.Of(f.Id))).FirstOrDefault();
            return on is null ? ("on no flow", "") : (AreaName(ranks, on), ranks.Of(on.Id));
        }
        var lines = callers.Values.Select(c => (c.Node, c.Certain, c.Calls, Where: Where(c.Node)))
            .OrderBy(c => Ranks.Order(c.Where.Rank)).ThenBy(c => c.Where.Area == "on no flow").ThenBy(c => c.Where.Area, O).ThenBy(c => c.Node.Name, O).ToList();
        var unsure = points.Where(p => blindOwners.Contains(p.Node.Id) || guessedInto.Contains(p.Node.Id))
            .Select(p => (JsonNode)new JsonObject { ["point"] = p.Node.Id, ["name"] = p.Node.Name, ["at"] = $"{p.Node.File}:{p.Node.Line}", ["mark"] = "❓",
                ["why"] = $"the graph may miss callers of {ValuePath.ShortName(p.Node)}: a call into it is guessed or hidden (reflection, a name in a string)" }).ToList();
        var reached = impact.AffectedWithDepth([.. points.Select(p => p.Node).Where(n => !n.IsTest)]).Where(a => !a.Node.IsTest && !changedIds.Contains(a.Node.Id)).ToList();
        var reachedAreas = reached.SelectMany(a => index.ByPoint[a.Node.Id]).Select(f => AreaName(ranks, f)).Distinct(O).Count();

        var result = new JsonObject
        {
            ["changedPoints"] = new JsonArray([.. points.Select(p => (JsonNode)new JsonObject { ["point"] = p.Node.Id, ["name"] = p.Node.Name, ["at"] = $"{p.Node.File}:{p.Node.Line}", ["test"] = p.Node.IsTest })]),
            ["dependents"] = new JsonArray([.. lines.Take(ImpactLines).Select(c => (JsonNode)new JsonObject
            {
                ["point"] = c.Node.Id, ["name"] = c.Node.Name, ["at"] = c.Node.File is null ? null : $"{c.Node.File}:{c.Node.Line}",
                ["mark"] = c.Certain ? "✅" : "🟡", ["calls"] = c.Calls, ["area"] = c.Where.Area, ["rank"] = c.Where.Rank.Length > 0 ? c.Where.Rank : null,
            })]),
            // D551: kept with its output unconfirmed: bar 1 (c) found 29 of 30 lines true by a fresh check.
            ["dependentsNote"] = "unconfirmed: a fresh check found 29 of 30 of these lines true (bar 1, D551); check the code where it matters",
            ["more"] = Math.Max(0, lines.Count - ImpactLines),
            ["moreAreas"] = lines.Skip(ImpactLines).Select(c => c.Where.Area).Distinct(O).Count(),
            ["unsure"] = new JsonArray([.. unsure]),
            ["reach"] = new JsonObject { ["points"] = reached.Count, ["areas"] = reachedAreas },
            ["values"] = Values(graph, points),
            ["rulings"] = Rulings(root, touched, changedIds, files),
        };
        return result;
    }

    /// <summary>D545 (2): where each changed property, field or setting's value goes (D458), only when the change holds one.</summary>
    static JsonArray Values(CodeGraph graph, List<Point> points)
    {
        var data = points.Select(p => p.Node).Where(n => !n.IsTest && ValuePath.DataKinds.Contains(n.Kind)).ToList();
        if (data.Count == 0) return [];
        var path = new ValuePath(graph);
        var result = new JsonArray();
        foreach (var d in data)
        {
            var answer = path.Walk([d], maxPlaces: ValuePlaces);
            result.Add(new JsonObject
            {
                ["value"] = d.Name, ["at"] = $"{d.File}:{d.Line}", ["more"] = answer.More,
                ["places"] = new JsonArray([.. answer.Places.Where(p => p.Node.Id != d.Id).Select(p => (JsonNode)new JsonObject
                {
                    ["name"] = p.Node.Name, ["at"] = p.Node.File is null ? null : $"{p.Node.File}:{p.Node.Line}", ["how"] = p.How, ["mark"] = "🟡",
                    ["leaves"] = new JsonArray([.. p.Leaves.Select(l => (JsonNode)l)]),
                })]),
            });
        }
        return result;
    }

    /// <summary>D545 (3): the PM's rulings (each truth map's entries) whose link is a touched flow, a changed point, a changed file,
    /// or the screen a touched screen-opens flow opens (D410's reach).</summary>
    static JsonObject Rulings(string root, List<Touched> touched, HashSet<string> changedIds, HashSet<string> files)
    {
        var dir = Path.Combine(root, "specs", "fsd");
        var maps = Directory.Exists(dir) ? Directory.GetDirectories(dir).Select(d => Path.Combine(d, "truth-map.json")).Where(File.Exists).Order(O).ToList() : [];
        if (maps.Count == 0) return new JsonObject { ["found"] = "none", ["why"] = "no truth map: the repo has no PM rulings to compare against", ["items"] = new JsonArray() };
        // D410's rule: rulings come through the flows the change itself touches (not those reaching it through shared code);
        // past TruthList.MaxFlows such flows the code is shared too widely to tell which screen, so only points and files count.
        var direct = touched.Where(t => t.Through is null).ToList();
        var own = direct.Count(t => t.Flow.Kind != "shared");
        var tooMany = own > TruthList.MaxFlows;
        var flows = tooMany ? new HashSet<string>(O) : direct.Select(t => t.Flow.Id).ToHashSet(O);
        var screens = tooMany ? new HashSet<string>(O) : direct.Where(t => t.Flow.Kind == "screen-opens" && t.Flow.Point is not null).Select(t => t.Flow.Point!).ToHashSet(O);
        var items = new JsonArray();
        foreach (var path in maps)
        {
            var map = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            var doc = (string?)map["doc"] ?? Path.GetFileName(Path.GetDirectoryName(path)!);
            var entries = (map["sections"] as JsonArray ?? []).OfType<JsonObject>().SelectMany(s => s["entries"] as JsonArray ?? [])
                .Concat(map["undocumented"] as JsonArray ?? []).OfType<JsonObject>();
            foreach (var e in entries)
            {
                var kind = (string?)e["link"]?["kind"];
                var id = (string?)e["link"]?["id"];
                if (id is null) continue;
                var hit = kind switch
                {
                    "flow" => flows.Contains(id),
                    "node" => changedIds.Contains(id),
                    "file" => files.Contains(id),
                    "screen" => screens.Contains(id),
                    _ => false,
                };
                if (!hit) continue;
                items.Add(new JsonObject
                {
                    ["doc"] = doc, ["section"] = (string?)e["key"]?["section"],
                    ["quote"] = (string?)e["key"]?["quote"] ?? (e["notes"] as JsonArray)?.Select(n => (string?)n).FirstOrDefault(),
                    ["ruling"] = (string?)e["ruling"], ["standing"] = (string?)e["standing"],
                    // The PM's own sentence for it, when they gave one (D417): the rule the explainer checks against (D564 (3)).
                    ["pmWords"] = (string?)e["statement"] ?? (string?)e["pmNote"],
                    ["link"] = new JsonObject { ["kind"] = kind, ["id"] = id, ["title"] = (string?)e["link"]?["title"] },
                });
            }
        }
        var result = new JsonObject { ["found"] = items.Count == 0 ? "none-touched" : "touched", ["items"] = items };
        if (tooMany) result["flowsLeftOut"] = $"the change sits in {own} flows, over {TruthList.MaxFlows}: shared too widely to tell which screen, so only rulings on the changed code and files are listed";
        return result;
    }


    [System.Text.RegularExpressions.GeneratedRegex(@"^use[A-Z]")]
    private static partial System.Text.RegularExpressions.Regex HookRx();
}
