using Stangent.Core;
using Stangent.Graph;
using Stangent.Graph.Impact;

namespace Stangent.Tickets.Proof;

/// <summary>
/// D425: the browser tests near a change. The screens the graph says reach a changed point (an impact walk back from the
/// points, as <c>graph impact</c> lists its pages), and the Playwright specs whose <c>goto</c> opens one of them (the
/// graph's 🟡 <c>opens-screen</c> lines, D115). Code only: nothing is guessed beyond what the graph already holds.
/// </summary>
public static class NearbySpecs
{
    /// <summary>
    /// Repo-relative spec files opening a screen reached from <paramref name="starts"/>, sorted: the graph's own
    /// <c>opens-screen</c> lines, and, with <paramref name="repo"/>, the specs in its Playwright folder whose literal
    /// <c>goto</c> matches a reached screen's route (as the reproducer's related specs are found, D86), so specs git ignores
    /// count too. Stangent's own spec folder is left out of that scan: it holds other tickets' proofs, failing by design.
    /// </summary>
    public static List<string> From(CodeGraph graph, IEnumerable<Node> starts, StangentRepo? repo = null)
    {
        var pages = ReachedPages(graph, starts);
        if (pages.Count == 0) return [];
        var ids = pages.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var found = graph.ScreenTests.Where(t => ids.Contains(t.Page)).Select(t => t.Spec).ToList();
        if (repo?.Config.Tickets.App is { } app)
        {
            var routes = pages.Select(p => p.Name).Where(r => r.StartsWith('/')).Distinct(StringComparer.Ordinal).ToList();
            var dir = Path.GetFullPath(Path.Combine(repo.Root, app.PlaywrightDir ?? "."));
            var own = Path.GetFullPath(Path.Combine(repo.Root, app.SpecDir)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (routes.Count > 0 && Directory.Exists(dir))
                foreach (var file in PlaywrightSpecs.Files(dir))
                {
                    if (file.StartsWith(own, StringComparison.Ordinal)) continue;
                    string text;
                    try { text = File.ReadAllText(file); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                    if (PlaywrightSpecs.LiteralGotos(text).Any(g => routes.Any(r => PlaywrightSpecs.RouteMatches(r, g))))
                        found.Add(Path.GetRelativePath(repo.Root, file).Replace('\\', '/'));
                }
        }
        return [.. found.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>The screens an impact walk back from <paramref name="starts"/> reaches (a start that is a page counts).</summary>
    static List<Node> ReachedPages(CodeGraph graph, IEnumerable<Node> starts)
    {
        var points = starts.DistinctBy(n => n.Id).ToList();
        if (points.Count == 0) return [];
        var analyzer = new ImpactAnalyzer(graph);
        return points.Where(n => n.Kind == NodeKind.Page)
            .Concat(analyzer.Affected(points).Where(a => a.Node.Kind == NodeKind.Page).Select(a => a.Node))
            .DistinctBy(n => n.Id).ToList();
    }

    /// <summary>
    /// Check 5 for a browser proof (D428): the routes of the screens reached from <paramref name="starts"/> that the spec
    /// <paramref name="specFile"/> opens, by the graph's <c>opens-screen</c> lines or, with its text, by a literal <c>goto</c>
    /// (a spec git ignores, or the proof's own under stangent's folder, isn't in the graph). A browser spec is linked to
    /// screens, never to code points, so this is the screen-level form of "the test reaches the planned point".
    /// </summary>
    public static List<string> OpenedScreens(CodeGraph graph, IEnumerable<Node> starts, string specFile, string? specText)
    {
        var pages = ReachedPages(graph, starts);
        var opened = graph.ScreenTests.Where(t => t.Spec == specFile).Select(t => t.Page).ToHashSet(StringComparer.Ordinal);
        var routes = pages.Where(p => opened.Contains(p.Id)).Select(p => p.Name).ToList();
        if (specText is not null)
        {
            var gotos = PlaywrightSpecs.LiteralGotos(specText).ToList();
            routes.AddRange(pages.Select(p => p.Name).Where(r => r.StartsWith('/') && gotos.Any(g => PlaywrightSpecs.RouteMatches(r, g))));
        }
        return [.. routes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// The changed points: each named point, and every point declared in a changed file that has none named (a file the
    /// fix edited in a planned file's reach, or one changed outside the loop). Files the graph doesn't hold give nothing.
    /// </summary>
    public static List<Node> Starts(CodeGraph graph, IEnumerable<string> pointIds, IEnumerable<string> files)
    {
        var analyzer = new ImpactAnalyzer(graph);
        var named = pointIds.Select(analyzer.Find).OfType<Node>().ToList();
        var covered = named.Where(n => n.File is not null).Select(n => n.File!).ToHashSet(StringComparer.Ordinal);
        var rest = files.Where(f => !covered.Contains(f)).SelectMany(analyzer.InFile).Where(n => !n.IsTest);
        return [.. named.Concat(rest).DistinctBy(n => n.Id).OrderBy(n => n.Id, StringComparer.Ordinal)];
    }
}
