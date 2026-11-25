using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Stangent.Graph.Impact;

/// <summary>
/// D458 (1): where a value goes, by code. From data (a property, field or setting, such as Sonarr's
/// <c>MediaBrowserSettings.Host</c>), forward along the graph's existing lines: what reads it (<c>uses</c>,
/// <c>reads-config</c>, <c>binds</c>, a screen's <c>maps-field</c>), what those readers call with it (<c>calls</c> to a
/// callee taking arguments, through <c>dispatches-to</c> to at most <see cref="MaxImplementations"/> implementations;
/// <c>queues</c>; the handlers of an event it publishes), and, one hop up from a method that read the data itself, the
/// methods that call it (they get what it returns), a few steps on, up to a cap. A place where the value leaves the app (a
/// ❓ blind spot such as an outside HTTP call built at runtime, a <c>calls-http</c>, a table <c>writes</c> or
/// <c>reads</c>, a SignalR <c>sends</c>, a column a property is stored in) is listed with why; the walk stops at such a
/// method, while a stored property's readers are still followed.
/// Every place past the start is 🟡 "may carry the value": the graph records calls, not which argument carries what
/// (D458 (4) leaves real value tracking for a measured need). Code only: the same graph and starts give the same answer.
/// </summary>
public sealed class ValuePath
{
    public const int MaxSteps = 5;
    public const int MaxPlaces = 15;
    public const int MaxImplementations = 3;
    /// <summary>Where the value leaves the app is always listed, past <see cref="MaxPlaces"/>, up to this many more.</summary>
    public const int MaxEnds = 10;
    /// <summary>A callee called from more places than this is a shared helper: listed, not walked on.</summary>
    public const int SharedCallers = 50;
    public static readonly HashSet<string> DataKinds = [NodeKind.Property, NodeKind.Field, NodeKind.Config];
    static readonly HashSet<string> ReaderKinds = [NodeKind.Method, NodeKind.Property, NodeKind.Field, NodeKind.Component, NodeKind.Template];

    /// <param name="From">The listed place this one was reached from (its <see cref="Id"/>); null for a start, or when that place is past the cap.</param>
    /// <param name="Via">The point it was reached from, listed or not; null for a start.</param>
    /// <param name="Leaves">Why the value leaves the app here; the walk stops at a place with any.</param>
    public sealed record Place(string Id, Node Node, int Step, string How, string? From, string? Via, IReadOnlyList<string> Leaves);

    /// <param name="More">Places within the steps past the listed cap.</param>
    /// <param name="PastSteps">Places one step past the last one walked.</param>
    /// <param name="Outside">Calls into code the graph doesn't hold (a library), not followed.</param>
    /// <param name="NoArguments">Calls to a C# method or constructor taking no argument, left out: the value can't go in as one.</param>
    /// <param name="ManyImplementations">Interface or virtual members with more implementations than the cap, listed but not followed.</param>
    public sealed record Answer(IReadOnlyList<Place> Places, int More, int PastSteps, int Outside, int NoArguments, int ManyImplementations, int MaxSteps, int MaxPlaces);

    readonly Dictionary<string, Node> nodes = new(StringComparer.Ordinal);
    readonly ILookup<string, Edge> incoming;
    readonly ILookup<string, Edge> outgoing;
    readonly ILookup<string, BlindSpot> blind;

    public ValuePath(CodeGraph graph)
    {
        foreach (var n in graph.AllNodes) nodes.TryAdd(n.Id, n);
        var edges = GraphStore.SortEdges(graph.AllEdges.DistinctBy(e => (e.Source, e.Target, e.Kind))).ToList();
        incoming = edges.ToLookup(e => e.Target, StringComparer.Ordinal);
        outgoing = edges.ToLookup(e => e.Source, StringComparer.Ordinal);
        blind = graph.AllBlindSpots.OrderBy(b => b.File, StringComparer.Ordinal).ThenBy(b => b.Line).ThenBy(b => b.Reason, StringComparer.Ordinal)
            .ToLookup(b => b.Owner, StringComparer.Ordinal);
    }

    public Node? Find(string id) => nodes.GetValueOrDefault(id);

    /// <summary>The data a point holds: itself when it's data; the data a method (or a screen's code) reads; a type's own
    /// properties and fields. Never test code.</summary>
    public IReadOnlyList<Node> DataOf(Node n)
    {
        if (n.IsTest) return [];
        if (DataKinds.Contains(n.Kind)) return [n];
        var kinds = n.Kind == NodeKind.Type ? new[] { EdgeKind.Contains } : [EdgeKind.Uses, EdgeKind.ReadsConfig];
        return [.. outgoing[n.Id].Where(e => kinds.Contains(e.Kind)).Select(e => Find(e.Target))
            .OfType<Node>().Where(d => DataKinds.Contains(d.Kind) && !d.IsTest).DistinctBy(d => d.Id)];
    }

    /// <summary>A point's short name, the last part of its display name (<c>Host</c> for <c>MediaBrowserSettings.Host</c>, <c>Port</c> for <c>Server:Port</c>).</summary>
    public static string ShortName(Node n) => n.Name.Split('.', ':', '#')[^1];

    /// <summary>Whether a code line names the data by its short name, as a whole word (<c>c.Host</c> names <c>Host</c>, not <c>HostName</c>).</summary>
    public static bool Names(string line, Node data) => ShortName(data) is { Length: > 0 } s && Regex.IsMatch(line, $@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(s)}(?![\p{{L}}\p{{N}}_])");

    /// <summary>A C# method or constructor whose id lists no parameters (<c>M:NS.T.Build</c>, <c>M:NS.T.#ctor</c>): no argument can carry the
    /// value in. TypeScript and Python ids don't list parameters, so they're always followed.</summary>
    public static bool TakesNoArgument(Node n) => n.Kind == NodeKind.Method && n.Id.IndexOf("|M:", StringComparison.Ordinal) is var at and >= 0 && !n.Id[at..].Contains('(');

    sealed record Item(Node Node, int Step, string How, string? From, bool IsData, bool ReadData, bool MayGoUp, bool Shared = false);

    int Callers(string id) => incoming[id].Where(e => e.Kind == EdgeKind.Calls).Select(e => e.Source).Distinct(StringComparer.Ordinal).Count();

    public Answer Walk(IReadOnlyList<Node> starts, int maxSteps = MaxSteps, int maxPlaces = MaxPlaces)
    {
        var places = new List<Place>();
        int more = 0, pastSteps = 0, outside = 0, noArguments = 0, many = 0, ends = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var idOf = new Dictionary<string, string>(StringComparer.Ordinal);
        var queue = new Queue<Item>();
        foreach (var s in starts.Where(s => !s.IsTest))
            if (seen.Add(s.Id)) queue.Enqueue(new Item(s, 0, "the data the starting point holds", null, IsData: true, ReadData: false, MayGoUp: true));
        var countedOutside = new HashSet<string>(StringComparer.Ordinal);
        var countedNoArgs = new HashSet<string>(StringComparer.Ordinal);

        while (queue.TryDequeue(out var item))
        {
            var leaves = Leaves(item.Node, item.IsData);
            // Past the cap, a place where the value leaves the app is still listed (D459): it's where a second change most often hides.
            if (places.Count < maxPlaces || (leaves.Count > 0 && ends < MaxEnds))
            {
                if (places.Count >= maxPlaces) ends++;
                var id = $"V{places.Count + 1}";
                idOf[item.Node.Id] = id;
                places.Add(new Place(id, item.Node, item.Step, item.How, item.From is null ? null : idOf.GetValueOrDefault(item.From),
                    item.From is null ? null : Find(item.From)?.Name ?? item.From, leaves));
            }
            else more++;
            // A method where the value leaves the app ends the walk; data stored in a column is still read by the app, so its readers go on (D459).
            if ((leaves.Count > 0 && !item.IsData) || item.Shared) continue;

            var next = new List<Item>();
            var name = $"`{item.Node.Name}`";
            if (item.IsData)
            {
                foreach (var e in incoming[item.Node.Id])
                {
                    if (Find(e.Source) is not { IsTest: false } r || !ReaderKinds.Contains(r.Kind)) continue;
                    var data = DataKinds.Contains(r.Kind);
                    var how = e.Kind switch
                    {
                        EdgeKind.Uses => data ? $"is worked out from {name}" : $"reads {name}",
                        EdgeKind.ReadsConfig => $"reads the setting {name}",
                        EdgeKind.Binds => $"is bound to the setting {name}",
                        EdgeKind.MapsField => $"the screen's field for {name}",
                        _ => null,
                    };
                    if (how is null) continue;
                    next.Add(new Item(r, item.Step + 1, how, item.Node.Id, data, ReadData: !data, item.MayGoUp));
                }
            }
            else
            {
                foreach (var e in outgoing[item.Node.Id])
                {
                    if (e.Kind == EdgeKind.Calls)
                    {
                        if (Find(e.Target) is not { } t) { if (countedOutside.Add(e.Target)) outside++; continue; }
                        if (t.IsTest) continue;
                        if (TakesNoArgument(t)) { if (countedNoArgs.Add(t.Id)) noArguments++; continue; }
                        var impls = outgoing[t.Id].Where(d => d.Kind == EdgeKind.DispatchesTo).Select(d => Find(d.Target)).OfType<Node>().Where(x => !x.IsTest).ToList();
                        if (impls.Count is > 0 and <= MaxImplementations)
                            foreach (var impl in impls)
                                next.Add(new Item(impl, item.Step + 1, $"{name} calls it with the value (through `{t.Name}`)", item.Node.Id, false, false, false));
                        else if (Callers(t.Id) is var callers and > SharedCallers)
                            next.Add(new Item(t, item.Step + 1, $"{name} calls it with the value (a helper called from {callers} places: not walked on)", item.Node.Id, false, false, false, Shared: true));
                        else
                        {
                            if (impls.Count > MaxImplementations) many++;
                            next.Add(new Item(t, item.Step + 1, impls.Count > MaxImplementations
                                ? $"{name} calls it with the value ({impls.Count} implementations, not followed)" : $"{name} calls it with the value", item.Node.Id, false, false, false));
                        }
                    }
                    else if (e.Kind == EdgeKind.Queues && Find(e.Target) is { IsTest: false } job)
                        next.Add(new Item(job, item.Step + 1, $"{name} queues it, with the value", item.Node.Id, false, false, false));
                }
                // An event it publishes: the handlers depend on it through triggered-by.
                foreach (var e in incoming[item.Node.Id].Where(e => e.Kind == EdgeKind.TriggeredBy))
                    if (Find(e.Source) is { IsTest: false } handler)
                        next.Add(new Item(handler, item.Step + 1, $"handles the event {name} publishes", item.Node.Id, false, false, false));
                // One hop up from a method that read the data itself: its callers get what it returns.
                if (item.ReadData && item.MayGoUp)
                    foreach (var e in incoming[item.Node.Id].Where(e => e.Kind == EdgeKind.Calls))
                        if (Find(e.Source) is { IsTest: false, Kind: NodeKind.Method } caller)
                            next.Add(new Item(caller, item.Step + 1, $"calls {name}, and gets what it returns", item.Node.Id, false, false, false));
            }
            foreach (var n in next)
            {
                if (!seen.Add(n.Node.Id)) continue;
                if (n.Step > maxSteps) { pastSteps++; continue; }
                queue.Enqueue(n);
            }
        }
        return new Answer(places, more, pastSteps, outside, noArguments, many, maxSteps, maxPlaces);
    }

    /// <summary>Where the value leaves the app at a point: its ❓ blind spots, an HTTP call to an endpoint, a table it saves to or
    /// reads, a message it sends; for data, a column it's stored in.</summary>
    List<string> Leaves(Node n, bool isData)
    {
        var why = new List<string>();
        if (isData)
        {
            foreach (var e in incoming[n.Id].Where(e => e.Kind == EdgeKind.Maps))
                if (Find(e.Source) is { Kind: NodeKind.Column } c) why.Add($"is stored in the column `{c.Name}`");
            return why;
        }
        foreach (var b in blind[n.Id]) why.Add($"❓ {b.Reason} (`{b.File}:{b.Line}`)");
        foreach (var e in outgoing[n.Id])
        {
            var target = Find(e.Target)?.Name ?? e.Target;
            var line = e.Kind switch
            {
                EdgeKind.CallsHttp => $"calls `{target}` over HTTP",
                EdgeKind.Writes => $"saves to the table `{target}`",
                EdgeKind.Reads => $"reads the table `{target}` (the value may be in the query)",
                EdgeKind.Sends => $"sends the message `{target}`",
                _ => null,
            };
            if (line is not null) why.Add(line);
        }
        return why;
    }

    // ---- JSON and Markdown: the bundle's valuePath (ticket-bundle v3, widened in place) and `graph value` ----

    public static JsonObject ToJson(Answer a, IEnumerable<JsonObject> from, IEnumerable<string> notWalked) => new()
    {
        ["state"] = a.Places.Count == 0 ? "none" : "built",
        ["from"] = new JsonArray([.. from.Select(f => (JsonNode)f)]),
        ["places"] = new JsonArray([.. a.Places.Select(p =>
        {
            var o = new JsonObject
            {
                ["id"] = p.Id, ["node"] = p.Node.Id, ["name"] = p.Node.Name, ["kind"] = p.Node.Kind, ["file"] = p.Node.File,
                ["line"] = p.Node.Line, ["endLine"] = p.Node.EndLine, ["step"] = p.Step, ["how"] = p.How, ["from"] = p.From, ["via"] = p.Via,
                ["label"] = p.Step == 0 ? "certain" : "guessed",
                ["leaves"] = new JsonArray([.. p.Leaves.Select(l => (JsonNode)l)]),
            };
            return (JsonNode)o;
        })]),
        ["more"] = a.More, ["pastSteps"] = a.PastSteps, ["outside"] = a.Outside, ["noArguments"] = a.NoArguments,
        ["manyImplementations"] = a.ManyImplementations, ["maxSteps"] = a.MaxSteps, ["maxPlaces"] = a.MaxPlaces,
        ["notWalked"] = new JsonArray([.. notWalked.Select(n => (JsonNode)n)]),
    };

    /// <param name="answers">D458 (3): each place's answer by its id (the test that shows it, or why it doesn't matter), when known.</param>
    public static void Markdown(StringBuilder md, JsonObject? path, IReadOnlyDictionary<string, string>? answers = null)
    {
        md.Append("## Where the value goes (D458)\n\n");
        var places = path?["places"] as JsonArray ?? [];
        if (path is null || places.Count == 0)
        {
            md.Append(path is null ? "Not worked out for this bundle (it was built before D458).\n\n"
                : "No starting point holds data (a property, field or setting) the graph can follow forward.\n\n");
            foreach (var n in (path?["notWalked"] as JsonArray ?? []).Select(n => (string)n!)) md.Append($"- Not walked: {n}\n");
            if (path?["notWalked"] is JsonArray { Count: > 0 }) md.Append('\n');
            return;
        }
        md.Append($"From the data the starting points hold, forward: what reads it, what those readers call with it, up to {path["maxSteps"]} steps, stopping where it leaves the app. ")
            .Append("Every place after the start is 🟡 \"may carry the value\": the graph records calls, not which argument carries what. ")
            .Append("A change to how the value is handled may be needed at any of them, not only at the first.\n\n");
        md.Append(answers is null ? "| place | where | how it gets there | leaves the app here |\n|---|---|---|---|\n"
            : "| place | where | how it gets there | leaves the app here | answered |\n|---|---|---|---|---|\n");
        foreach (var p in places.OfType<JsonObject>())
        {
            var mark = (string?)p["label"] == "certain" ? "✅" : "🟡";
            var where = p["file"] is null ? "" : $"`{p["file"]}:{p["line"]}`";
            var how = (string)p["how"]! + (p["from"] is not null ? $" (from {p["from"]})" : p["via"] is not null ? $" (from `{p["via"]}`, past the cap)" : "");
            var leaves = string.Join("; ", p["leaves"]!.AsArray().Select(l => (string)l!));
            md.Append($"| {mark} {p["id"]} `{Cell((string)p["name"]!)}` | {where} | {Cell(how)} | {Cell(leaves)} |");
            if (answers is not null) md.Append($" {Cell(answers.GetValueOrDefault((string)p["id"]!) ?? "_not answered_")} |");
            md.Append('\n');
        }
        md.Append('\n');
        var notes = new List<string>();
        if ((int?)path["more"] is > 0 and var more) notes.Add($"{more} more place(s) within {path["maxSteps"]} steps past the cap of {path["maxPlaces"]} (where the value leaves the app is always listed): `stangent graph value <id>` lists them all.");
        if ((int?)path["pastSteps"] is > 0 and var past) notes.Add($"{past} place(s) one step past the last one walked, not listed.");
        if ((int?)path["manyImplementations"] is > 0 and var many) notes.Add($"{many} call(s) to a member with more than {MaxImplementations} implementations: listed, not followed.");
        if ((int?)path["outside"] is > 0 and var outside) notes.Add($"{outside} call(s) into code the graph doesn't hold (a library), not followed.");
        if ((int?)path["noArguments"] is > 0 and var none) notes.Add($"{none} call(s) to a method taking no argument, left out: the value can't go in as one.");
        foreach (var n in (path["notWalked"] as JsonArray ?? []).Select(n => (string)n!)) notes.Add($"Not walked: {n}");
        foreach (var n in notes) md.Append($"- {n}\n");
        if (notes.Count > 0) md.Append('\n');
    }

    static string Cell(string s) => s.Replace("\n", " ").Replace("|", "\\|");
}
