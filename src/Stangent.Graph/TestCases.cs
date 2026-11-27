using System.Text.RegularExpressions;

namespace Stangent.Graph;

/// <summary>D485 (1), D495: which graph nodes are runnable test cases, and the test classes they sit in.</summary>
public static partial class TestCases
{
    /// <summary>
    /// The graph's test cases: <c>isTest</c> marks every method of a test project (D238), helpers too, so a case is told by its
    /// own mark: a C# method carrying a test attribute on its own lines or just above them (xUnit, NUnit, MSTest), a TypeScript
    /// <c>it</c>/<c>test</c> case (named <c>Suite › case</c>), a Python <c>test_…</c> function.
    /// </summary>
    public static HashSet<string> Find(CodeGraph graph, string root)
    {
        var cases = new HashSet<string>(StringComparer.Ordinal);
        var files = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var n in graph.AllNodes.DistinctBy(n => n.Id).Where(n => n.IsTest && n.Kind == NodeKind.Method && n.File is not null))
        {
            if (n.Name.Contains(" › ", StringComparison.Ordinal)) { cases.Add(n.Id); continue; }
            if (n.File!.EndsWith(".py", StringComparison.Ordinal)) { if (n.Name.Split('.')[^1].StartsWith("test_", StringComparison.Ordinal)) cases.Add(n.Id); continue; }
            if (!n.File.EndsWith(".cs", StringComparison.Ordinal)) continue;
            if (!files.TryGetValue(n.File, out var lines))
            {
                var path = Path.Combine(root, n.File);
                try { lines = File.Exists(path) ? File.ReadAllLines(path) : []; }
                catch (IOException) { lines = []; }
                catch (UnauthorizedAccessException) { lines = []; }
                files[n.File] = lines;
            }
            if (n.Line < 1 || n.Line > lines.Length) continue;
            // The graph may start a method at its first attribute: look from there to the line naming the method, and up
            // through the attribute lines just above.
            var name = n.Name.Split('.')[^1];
            var first = n.Line - 1;
            // Blank, comment and #if lines between the attributes and the method don't end them (fresh check).
            while (first > 0 && (AttributeLine().IsMatch(lines[first - 1]) || Between().IsMatch(lines[first - 1]))) first--;
            var last = n.Line - 1;
            while (last < lines.Length - 1 && last < n.Line + 20 && !lines[last].Contains(name + "(", StringComparison.Ordinal) && !lines[last].Contains(name + "<", StringComparison.Ordinal)) last++;
            for (var i = first; i <= last; i++)
                if (TestAttribute().IsMatch(lines[i])) { cases.Add(n.Id); break; }
        }
        return cases;
    }

    [GeneratedRegex(@"^\s*\[")]
    private static partial Regex AttributeLine();

    [GeneratedRegex(@"^\s*(?:$|//|#)")]
    private static partial Regex Between();

    // A test attribute first or later in its list: `[Test]`, `[TestCase("a")]`, `[Category("x"), Test]` (fresh check).
    [GeneratedRegex(@"[\[,]\s*(?:[\w.]+\.)?(?:Fact|Theory|Test|TestCase|TestCaseSource|TestMethod|DataTestMethod)(?:Attribute)?\s*[\](,]")]
    private static partial Regex TestAttribute();

    /// <summary>A C# case's class, "Namespace.Class", from its id ("Project|M:Namespace.Class.Method(…)"); null for other languages.</summary>
    public static string? ClassOf(string caseId)
    {
        var at = caseId.IndexOf("|M:", StringComparison.Ordinal);
        if (at < 0) return null;
        var name = caseId[(at + 3)..];
        var paren = name.IndexOf('(');
        if (paren >= 0) name = name[..paren];
        var dot = name.LastIndexOf('.');
        return dot > 0 ? name[..dot] : null;
    }
}

/// <summary>
/// D523 (3), D528: each C# test class's test cases, its own and those of the classes it derives from (NUnit runs a base fixture's
/// tests under the derived class's name), from the graph's test cases (<see cref="TestCases.Find"/>) and its inherits lines. Coverage
/// names a class by its type name, "Ns.Class", as <see cref="TestCases.ClassOf"/> does.
/// </summary>
public sealed class TestClasses
{
    readonly Dictionary<string, List<Node>> own = new(StringComparer.Ordinal);
    readonly ILookup<string, string> bases;
    readonly Dictionary<string, IReadOnlyList<Node>> cases = new(StringComparer.Ordinal);

    public TestClasses(CodeGraph graph, string root, IReadOnlyDictionary<string, Node>? nodes = null)
    {
        nodes ??= graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, StringComparer.Ordinal);
        foreach (var id in TestCases.Find(graph, root))
            if (TestCases.ClassOf(id) is { } cls && nodes.TryGetValue(id, out var n) && n.File is not null)
                (own.TryGetValue(cls, out var list) ? list : own[cls] = []).Add(n);
        bases = graph.AllEdges.Where(e => e.Kind == EdgeKind.Inherits).ToLookup(e => TypeName(e.Source), e => TypeName(e.Target), StringComparer.Ordinal);
    }

    /// <summary>The class and every class it derives from, nearest first.</summary>
    public IReadOnlyList<string> Hierarchy(string cls)
    {
        var all = new List<string>();
        var queue = new Queue<string>([cls]);
        while (queue.TryDequeue(out var c))
        {
            if (all.Contains(c)) continue;
            all.Add(c);
            foreach (var b in bases[c]) queue.Enqueue(b);
        }
        return all;
    }

    /// <summary>The class's test cases, inherited ones included.</summary>
    public IReadOnlyList<Node> CasesOf(string cls) =>
        cases.TryGetValue(cls, out var c) ? c : cases[cls] = [.. Hierarchy(cls).SelectMany(h => own.GetValueOrDefault(h) ?? [])];

    /// <summary>The files holding the class's test cases, sorted.</summary>
    public IReadOnlyList<string> FilesOf(string cls) => [.. CasesOf(cls).Select(n => n.File!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    /// <summary>"Project|T:Ns.Class" → "Ns.Class".</summary>
    public static string TypeName(string id) => id.IndexOf("|T:", StringComparison.Ordinal) is var at and >= 0 ? id[(at + 3)..] : id;

    /// <summary>D499, D528: a reader verdict's fingerprint for <paramref name="cls"/> on a place in <paramref name="file"/>: the place's
    /// file, the class's test files (inherited ones too) and every file its coverage run went through.</summary>
    public string ReadFingerprint(string file, string cls, TestCoverage coverage, Func<string, string> hash) =>
        TestChecks.Fingerprint(hash(file), FilesOf(cls).Concat(coverage.Classes.FirstOrDefault(c => c.Id == cls)?.Lines.Keys ?? (IEnumerable<string>)[]), hash);
}
