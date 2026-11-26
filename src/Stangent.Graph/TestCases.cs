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
