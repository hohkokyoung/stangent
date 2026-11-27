using System.Text.RegularExpressions;
using Stangent.Graph;

namespace Stangent.Spec.Tests;

/// <summary>
/// D512 (6), D514: what the gates read from the code graph beside the flow file, free: a server handler's full signature (query
/// parameters the flow file's <c>inputs</c> miss), a dedupe inside what a save or queue step calls (Sonarr's
/// <c>CommandQueueManager.Push</c> returning an equal queued command), and whether the app has any role rule at all.
/// </summary>
public static partial class TestCases
{
    static readonly Dictionary<string, (DateTime Stamp, GraphView? View)> graphs = new(StringComparer.Ordinal);
    static readonly Lock graphLock = new();

    /// <summary>The repo's graph for the gates, loaded once per build of it; null when none is built.</summary>
    public static GraphView? GraphFor(string root)
    {
        var path = Path.Combine(root, ".stangent", "graph.sqlite");
        if (!File.Exists(path)) return null;
        var stamp = File.GetLastWriteTimeUtc(path);
        lock (graphLock)
        {
            if (graphs.TryGetValue(root, out var c) && c.Stamp == stamp) return c.View;
            var g = GraphStore.Load(path);
            var view = g is null ? null : new GraphView(g, root);
            graphs[root] = (stamp, view);
            return view;
        }
    }

    /// <summary>What a command says when the gates ran without the graph (D512 (6): say so), or null.</summary>
    public static string? GraphNote(string root) => GraphFor(root) is null
        ? "No code graph is built (`stangent graph build`), so the edge-case gates read only the flow files: query parameters, a dedupe inside what a save calls, and whether the app has roles at all are left to the writer."
        : null;

    /// <summary>The graph indexed for the gates' three questions.</summary>
    public sealed partial class GraphView
    {
        readonly string root;
        readonly Dictionary<string, Node> nodes;
        readonly ILookup<string, string> calls, dispatches;
        readonly ILookup<string, Node> methodsByFile;
        readonly Dictionary<string, string[]?> files = new(StringComparer.Ordinal);
        readonly ILookup<string, Stangent.Graph.Fact> roleRules;

        /// <summary>Whether the app has any role rule: an access rule naming roles, or a policy whose name speaks of roles, admins
        /// or permissions (Kavita's <c>RequireAdminRole</c>; Sonarr's only policy, <c>UI</c>, is a sign-in scheme, not a role).</summary>
        public bool HasRoles { get; }
        public string RolesWhy { get; }

        public GraphView(CodeGraph graph, string root)
        {
            this.root = root;
            nodes = graph.AllNodes.GroupBy(n => n.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var edges = graph.AllEdges.ToList();
            calls = edges.Where(e => e.Kind == EdgeKind.Calls).ToLookup(e => e.Source, e => e.Target, StringComparer.Ordinal);
            dispatches = edges.Where(e => e.Kind == EdgeKind.DispatchesTo).ToLookup(e => e.Source, e => e.Target, StringComparer.Ordinal);
            methodsByFile = nodes.Values.Where(n => n.File is not null && n.Line > 0 && !n.IsTest).ToLookup(n => n.File!.Replace('\\', '/'), StringComparer.Ordinal);
            var rules = graph.AllFacts.Where(f => f.Kind == "auth" && (f["roles"] != "" || RoleWordRx().IsMatch(f["policy"]))).ToList();
            HasRoles = rules.Count > 0;
            roleRules = rules.Where(f => f["rule"] == "authorize").ToLookup(f => f.Owner, StringComparer.Ordinal);
            RolesWhy = HasRoles
                ? $"the app has role rules ({string.Join(", ", rules.Select(f => f["roles"] != "" ? f["roles"] : f["policy"]).Distinct(StringComparer.Ordinal).Take(3))})"
                : "the app has no role or role policy anywhere in its access rules";
        }

        /// <summary>D518: the role rules ASP.NET applies to an endpoint before its code runs (an <c>[Authorize]</c> naming roles, or a
        /// policy whose name speaks of roles, admins or permissions, on the method or its controller), each as who may pass, the
        /// endpoint's short name, its place and the attribute in words. None for a point with no such rule or no source place.</summary>
        public IReadOnlyList<(string Who, string Endpoint, string At, string Code)> RoleRules(string point)
        {
            if (!nodes.TryGetValue(point, out var n) || n.File is null || n.Line < 1) return [];
            var name = n.Name.Split('(')[0];
            var dots = name.Split('.');
            var endpoint = dots.Length >= 2 ? $"{dots[^2]}.{dots[^1]}" : name;
            return [.. roleRules[point].Select(f =>
            {
                var who = f["roles"] != "" ? $"in role {f["roles"]}" : $"meeting policy {f["policy"]}";
                var args = f["roles"] != "" ? $"Roles = \"{f["roles"]}\"" : $"Policy = \"{f["policy"]}\"";
                return (who, endpoint, $"{n.File.Replace('\\', '/')}:{n.Line}", $"[Authorize({args})] on the {(f["from"] == "method" ? "method" : f["from"])}");
            }).Distinct()];
        }

        string[]? Lines(string rel)
        {
            if (files.TryGetValue(rel, out var c)) return c;
            var p = Path.Combine(root, rel);
            return files[rel] = File.Exists(p) ? File.ReadAllLines(p) : null;
        }

        /// <summary>A C# handler's parameter names from its declaration (<c>GetWantToReadV2(UserParams userParams,
        /// SeriesFilterV2Dto filterDto, int? userId)</c> → userParams, filterDto, userId), cancellation tokens left out.</summary>
        public IReadOnlyList<string> Parameters(string point)
        {
            if (!nodes.TryGetValue(point, out var n) || n.File is null || !n.File.EndsWith(".cs", StringComparison.Ordinal) || Lines(n.File) is not { } text) return [];
            var name = n.Name[(n.Name.LastIndexOf('.') + 1)..];
            var from = Math.Max(n.Line - 1, 0);
            var head = string.Join(" ", text.Skip(from).Take(10));
            var open = Regex.Match(head, $@"\b{Regex.Escape(name)}\s*(?:<[^>]*>)?\s*\(");
            if (!open.Success) return [];
            var depth = 1;
            var i = open.Index + open.Length;
            var start = i;
            for (; i < head.Length && depth > 0; i++) depth += head[i] == '(' ? 1 : head[i] == ')' ? -1 : 0;
            if (depth != 0) return [];
            var list = head[start..(i - 1)];
            var parts = new List<string>();
            var d = 0;
            var s = 0;
            for (var k = 0; k < list.Length; k++)
            {
                if (list[k] is '<' or '(' or '[' or '{') d++;
                else if (list[k] is '>' or ')' or ']' or '}') d--;
                else if (list[k] == ',' && d == 0) { parts.Add(list[s..k]); s = k + 1; }
            }
            parts.Add(list[s..]);
            return [.. parts.Select(p => AttributeRx().Replace(p.Split('=')[0], "").Trim())
                .Where(p => p.Length > 0 && !p.Contains("CancellationToken", StringComparison.Ordinal))
                .Select(p => IdentRx().Match(p).Value).Where(p => p.Length > 0).Distinct(StringComparer.Ordinal)];
        }

        /// <summary>A dedupe inside what the call at <paramref name="at"/> reaches (the method it names on that line, or the
        /// implementation behind it): its line and where, or null.</summary>
        public (string Code, string At)? DedupeInside(string? at)
        {
            if (SplitAt(at) is not { } p || Lines(p.File) is not { } text || p.Line < 1 || p.Line > text.Length) return null;
            var enclosing = methodsByFile[p.File].Where(m => m.Line <= p.Line && m.EndLine >= p.Line).OrderBy(m => m.EndLine - m.Line).FirstOrDefault();
            if (enclosing is null) return null;
            var named = CalledRx().Matches(text[p.Line - 1]).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            var targets = calls[enclosing.Id].Where(t => nodes.TryGetValue(t, out var tn) && named.Contains(tn.Name[(tn.Name.LastIndexOf('.') + 1)..])).ToList();
            foreach (var t in targets.Concat(targets.SelectMany(t => dispatches[t])).Distinct(StringComparer.Ordinal))
            {
                if (!nodes.TryGetValue(t, out var tn) || tn.File is null || tn.IsTest || Lines(tn.File) is not { } body) continue;
                (string, string)? best = null;
                var rank = int.MaxValue;
                for (var k = Math.Max(tn.Line, 1); k <= Math.Min(tn.EndLine, body.Length); k++)
                {
                    var line = body[k - 1];
                    if (LogRx().IsMatch(line)) continue;
                    var r = EqualLookupRx().IsMatch(line) ? 0 : UpsertRx().IsMatch(line) ? 1 : SourceLines.IsFilter(line) ? 2 : DuplicateRx().IsMatch(line) ? 3 : int.MaxValue;
                    if (r < rank) { rank = r; best = (line.Trim(), $"{tn.File.Replace('\\', '/')}:{k}"); }
                }
                if (best is { } b) return b;
            }
            return null;
        }
    }

    [GeneratedRegex(@"(?i)role|admin|permission")]
    private static partial Regex RoleWordRx();

    [GeneratedRegex(@"\[[^\]]*\]")]
    private static partial Regex AttributeRx();

    [GeneratedRegex(@"[A-Za-z_]\w*$")]
    private static partial Regex IdentRx();

    [GeneratedRegex(@"\.(\w+)\s*(?:<[^>()]*>)?\s*\(")]
    private static partial Regex CalledRx();

    [GeneratedRegex(@"_logger\.|\bLog\w*\.|logger\.|console\.|\bTrace\(|\bDebug\(")]
    private static partial Regex LogRx();

    [GeneratedRegex(@"\.(?:FirstOrDefault|SingleOrDefault|Any|Find)\w*\(.*Equal")]
    private static partial Regex EqualLookupRx();
}
