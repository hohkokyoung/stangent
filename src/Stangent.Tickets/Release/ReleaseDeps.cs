using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;

namespace Stangent.Tickets.Release;

/// <summary>
/// The dependency check (D620 (1), D627), by code on the code map of the source's tip. Each line of a changed file is owned
/// by the commit that last changed it there (<c>git blame -w</c> at the source). A released ticket's points are those holding
/// one of its lines; a left-out one's likewise. A finding is a line on the map from a released ticket's point to a point a
/// left-out commit changed, when the released ticket's own added lines name it (so a call the ticket didn't write isn't
/// blamed on it): ✅ when the compiler proved the line, 🟡 when a detector guessed it or it runs through an interface.
/// "Added" when the point's declaration isn't on the target as it is at the source (the release won't build without it),
/// else "changed" (the release runs on the target's older version).
/// </summary>
public static partial class ReleaseDeps
{
    /// <summary>What the map can't see, named in every plan (D620).</summary>
    public static readonly string[] BlindSpots =
    [
        "code reached by reflection or by a name in a string",
        "configuration values and feature flags",
        "data in the database (rows a left-out ticket's code or migration writes)",
        "calls between services",
    ];

    /// <summary>Lines a released point can depend on another through. Structure (<c>contains</c>, <c>imports</c>) isn't one.</summary>
    static readonly HashSet<string> Walked = [.. EdgeKind.Propagating, .. EdgeKind.FirstStepOnly];

    /// <summary>A group of left-out commits: one ticket's, or one commit naming none.</summary>
    public sealed record LeftOut(string Label, string? Key, IReadOnlyList<string> Commits);

    public sealed record Input(
        string Root, string Source, string Target, CodeGraph Graph,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Released,
        IReadOnlyList<LeftOut> LeftOutGroups,
        IReadOnlyDictionary<string, List<ReleaseGit.FileChange>> Files,
        IReadOnlyDictionary<string, ReleaseCommit> Commits);

    public static JsonObject Check(Input input)
    {
        var owner = new Dictionary<string, LeftOut>(StringComparer.Ordinal);
        foreach (var g in input.LeftOutGroups)
            foreach (var c in g.Commits) owner.TryAdd(c, g);
        var releasedBy = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (key, commits) in input.Released)
            foreach (var c in commits)
            {
                if (!releasedBy.TryGetValue(c, out var keys)) releasedBy[c] = keys = [];
                keys.Add(key);
            }

        // Every file a released or left-out commit touched, blamed once at the source.
        var files = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var c in releasedBy.Keys.Concat(owner.Keys))
            if (input.Files.TryGetValue(c, out var changes))
                foreach (var f in changes.Where(f => f.Status != "D")) files.Add(f.Path);
        var blame = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var f in files)
            if (ReleaseGit.Blame(input.Root, input.Source, f) is { } b) blame[f] = b;

        var nodes = new Dictionary<string, Node>(StringComparer.Ordinal);
        foreach (var n in input.Graph.AllNodes) nodes.TryAdd(n.Id, n);
        var byFile = nodes.Values.Where(n => n.File is not null && n.Line > 0 && n.Kind is not NodeKind.File and not NodeKind.Project)
            .ToLookup(n => n.File!, StringComparer.Ordinal);
        var outgoing = input.Graph.AllEdges.Where(e => Walked.Contains(e.Kind)).ToLookup(e => e.Source, StringComparer.Ordinal);

        IEnumerable<string> Owners(Node n)
        {
            if (n.File is null || n.Line < 1 || !blame.TryGetValue(n.File, out var lines)) yield break;
            var (from, to) = Span(n);
            for (var i = from; i <= to && i <= lines.Length; i++) yield return lines[i - 1];
        }

        var findings = new Dictionary<(string Ticket, string Group, string Point), Finding>();
        var notMapped = new SortedSet<string>(StringComparer.Ordinal);
        var declarations = new Dictionary<string, bool>(StringComparer.Ordinal);

        foreach (var (ticket, commits) in input.Released.OrderBy(r => r.Key, StringComparer.Ordinal))
        {
            var mine = commits.ToHashSet(StringComparer.Ordinal);
            var words = new HashSet<string>(StringComparer.Ordinal);
            var ticketFiles = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var c in commits)
                foreach (var (file, added) in ReleaseGit.AddedLines(input.Root, c))
                {
                    ticketFiles.Add(file);
                    foreach (var line in added)
                        foreach (Match w in Word().Matches(line)) words.Add(w.Value);
                }

            var changed = new List<Node>();
            foreach (var file in ticketFiles)
            {
                var points = byFile[file].Where(n => Owners(n).Any(mine.Contains)).ToList();
                if (points.Count == 0 && Code(file)) notMapped.Add(file);
                changed.AddRange(points);
            }

            foreach (var from in changed.OrderBy(n => n.Id, StringComparer.Ordinal))
                foreach (var edge in outgoing[from.Id])
                {
                    if (!nodes.TryGetValue(edge.Target, out var to)) continue;
                    Consider(ticket, mine, words, from, to, edge, via: null);
                    // D620 (1): reached only through an interface, a guess.
                    foreach (var dispatch in outgoing[to.Id].Where(e => e.Kind == EdgeKind.DispatchesTo))
                        if (nodes.TryGetValue(dispatch.Target, out var impl))
                            Consider(ticket, mine, words, from, impl, edge with { Label = Label.Guessed }, via: to);
                }
        }

        void Consider(string ticket, HashSet<string> mine, HashSet<string> words, Node from, Node to, Edge edge, Node? via)
        {
            if (to.Id == from.Id || !words.Contains(SimpleName(to))) return;
            foreach (var sha in Owners(to).Distinct(StringComparer.Ordinal))
            {
                if (mine.Contains(sha) || !owner.TryGetValue(sha, out var group)) continue;
                var key = (ticket, group.Label, to.Id);
                var finding = new Finding(ticket, group, from, to, edge, via, Added(to));
                if (!findings.TryGetValue(key, out var have)) findings[key] = finding;
                else if (finding.Mark < have.Mark) findings[key] = finding with { Callers = have.Callers + 1 };
                else findings[key] = have with { Callers = have.Callers + 1 };
            }
        }

        bool Added(Node to)
        {
            if (declarations.TryGetValue(to.Id, out var known)) return known;
            var source = ReleaseGit.Show(input.Root, input.Source, to.File!);
            var target = ReleaseGit.Show(input.Root, input.Target, to.File!);
            var line = source?.Split('\n') is { } lines && to.Line <= lines.Length ? Squash(lines[to.Line - 1]) : "";
            var added = target is null || line.Length == 0 || !target.Split('\n').Any(l => Squash(l) == line);
            return declarations[to.Id] = added;
        }

        var list = findings.Values
            .OrderBy(f => f.Ticket, StringComparer.Ordinal).ThenBy(f => f.Added ? 0 : 1).ThenBy(f => f.Mark).ThenBy(f => f.Group.Label, StringComparer.Ordinal)
            .ThenBy(f => f.To.Id, StringComparer.Ordinal)
            .Select(f => f.ToJson(input.Commits)).ToList();

        var mapCommit = input.Graph.Commit;
        return new JsonObject
        {
            ["map"] = new JsonObject
            {
                ["commit"] = mapCommit,
                ["ofSource"] = mapCommit.Length == 0 || mapCommit == input.Source,
                ["note"] = mapCommit.Length > 0 && mapCommit != input.Source ? $"the map is of {mapCommit[..Math.Min(10, mapCommit.Length)]}, not the source's tip: lines may not match" : null,
            },
            ["findings"] = new JsonArray([.. list]),
            ["added"] = list.Count(f => (string)f["kind"]! == "added"),
            ["changed"] = list.Count(f => (string)f["kind"]! == "changed"),
            ["notMapped"] = new JsonArray([.. notMapped.Select(f => (JsonNode)f)]),
            ["blindSpots"] = new JsonArray([.. BlindSpots.Select(b => (JsonNode)b)]),
        };
    }

    /// <summary>The lines that say a point changed: a type's (or component's) declaration only, so a change to one member
    /// isn't a change to everything in its class; a member's whole body.</summary>
    static (int From, int To) Span(Node n) =>
        n.Kind is NodeKind.Type or NodeKind.Component || n.EndLine < n.Line ? (n.Line, n.Line) : (n.Line, n.EndLine);

    /// <summary>The name code writes to use a point: <c>App.Orders.Total</c> → <c>Total</c>; a constructor → its type's name.</summary>
    public static string SimpleName(Node n)
    {
        var name = n.Name;
        var paren = name.IndexOf('(');
        if (paren >= 0) name = name[..paren];
        var angle = name.IndexOf('<');
        if (angle >= 0) name = name[..angle];
        var parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var last = parts.Length == 0 ? name : parts[^1];
        if (last is "ctor" or "cctor" && parts.Length >= 2) last = parts[^2];
        var tick = last.IndexOf('`');
        return tick >= 0 ? last[..tick] : last;
    }

    static string Squash(string line) => Spaces().Replace(line.Trim(), " ");

    static bool Code(string file) => Path.GetExtension(file) is ".cs" or ".ts" or ".tsx" or ".js" or ".jsx" or ".py" or ".vb" or ".fs";

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Word();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    sealed record Finding(string Ticket, LeftOut Group, Node From, Node To, Edge Edge, Node? Via, bool Added, int Callers = 0)
    {
        public Label Mark => Edge.Label == Label.Certain && Via is null ? Label.Certain : Label.Guessed;

        public JsonObject ToJson(IReadOnlyDictionary<string, ReleaseCommit> commits)
        {
            var who = Group.Key ?? $"commit {Group.Commits[0][..10]}";
            return new JsonObject
            {
                ["ticket"] = Ticket,
                ["needs"] = who,
                ["needsKey"] = Group.Key,
                ["needsCommits"] = new JsonArray([.. Group.Commits.Select(c => (JsonNode)new JsonObject
                {
                    ["commit"] = c, ["subject"] = commits.TryGetValue(c, out var rc) ? rc.Subject : null,
                })]),
                ["kind"] = Added ? "added" : "changed",
                ["mark"] = Mark == Label.Certain ? "✅" : "🟡",
                ["how"] = Via is null ? Edge.Kind : $"{Edge.Kind} {Short(Via)}, through the interface",
                ["from"] = Point(From),
                ["to"] = Point(To),
                ["via"] = Via is null ? null : Point(Via),
                ["otherCallers"] = Callers,
                ["what"] = Added
                    ? $"{Ticket}'s {Short(From)} uses {Short(To)}, which {who} added or reshaped: {Ticket} won't build on the target without it."
                    : $"{Ticket}'s {Short(From)} uses {Short(To)}, which {who} changed: without it, {Ticket} runs on the target's older {Short(To)}.",
                ["choices"] = new JsonArray(
                    new JsonObject { ["choice"] = "add", ["text"] = Group.Key is null ? $"Add commit {Group.Commits[0][..10]} to the release" : $"Add {Group.Key} to the release" },
                    new JsonObject { ["choice"] = "hold", ["text"] = $"Hold {Ticket} back" },
                    new JsonObject { ["choice"] = "without", ["text"] = $"Release {Ticket} without {who}'s change, and say why (kept in the record)" }),
            };
        }

        static JsonObject Point(Node n) => new() { ["id"] = n.Id, ["name"] = n.Name, ["at"] = $"{n.File}:{n.Line}" };

        static string Short(Node n)
        {
            var parts = n.Name.Split('(')[0].Split('.');
            return parts.Length >= 2 ? $"{parts[^2]}.{parts[^1]}" : n.Name;
        }
    }
}
