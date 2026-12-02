using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Graph;
using Stangent.Graph.Impact;
using Stangent.Spec.Tests;

namespace Stangent.Tickets.Review;

/// <summary>
/// D541 (D447 (b)): in a test file that existed at the base, a flag for the senior on each change that can turn a red test green
/// without fixing the code, whoever wrote it: (1) a changed assert; (2) a changed or deleted test-data row; (3) a changed value
/// an unchanged assert in the same test reads; (4) an assert or a test deleted, or a test newly skipped. A changed literal
/// outside any test method (a field, a helper) or a changed data file beside the tests is flagged "may read: check". Code
/// only: asserts as Phase 5 reads them (<see cref="TestRead.IsAssert"/>). New tests are never flagged.
/// </summary>
public static partial class TestFlags
{
    public sealed record Flag(string Kind, string At, string? BaseAt, string File, string? Old, string? New, string Why)
    {
        public JsonObject ToJson() => new()
        {
            ["kind"] = Kind, ["at"] = At, ["baseAt"] = BaseAt, ["file"] = File, ["old"] = Old, ["new"] = New, ["why"] = Why,
        };

        public JsonObject ToComment()
        {
            var change = (Old, New) switch
            {
                ({ } o, { } n) => $" `{Clip(o)}` → `{Clip(n)}`.",
                ({ } o, null) => $" Removed: `{Clip(o)}`.",
                (null, { } n) => $" Added: `{Clip(n)}`.",
                _ => "",
            };
            var ask = Kind == "may-read" ? "Check whether a test's expectation moved with it." : "Confirm the test was wrong, not the code.";
            return PrReview.Comment("test-expectation", At, $"{Why}.{change} {ask}", $"{Kind} {File} {Old} {New}");
        }
    }

    static readonly StringComparer O = StringComparer.Ordinal;

    /// <summary>Test code: a code file the code map marks as tests, or one whose path reads as tests (D563 (1): "Tests added").</summary>
    public static bool IsTestFile(string path, IReadOnlySet<string> graphTestFiles) =>
        CodeRx().IsMatch(path) && (graphTestFiles.Contains(path) || TestPathRx().IsMatch(path));

    public static List<Flag> Find(string root, CodeGraph graph, TestPick.Change change)
    {
        var impact = new ImpactAnalyzer(graph);
        var testFiles = graph.AllNodes.Where(n => n.IsTest && n.File is not null).Select(n => n.File!).ToHashSet(O);
        var flags = new List<Flag>();
        foreach (var file in change.Hunks.GroupBy(h => h.OldFile ?? h.NewFile!, O))
        {
            var oldFile = file.Key;
            // Only a test that existed at the base: a file with no old side is new, never flagged.
            if (file.All(h => h.OldFile is null)) continue;
            if (!CodeRx().IsMatch(oldFile)) { if (DataBesideTestsRx().IsMatch(oldFile)) flags.Add(DataFile(file.First())); continue; }
            if (!IsTestFile(oldFile, testFiles)) continue;
            var baseText = Git(root, change.BaseSha, oldFile);
            var baseLines = baseText?.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n') ?? [];
            var removedAll = new HashSet<int>();
            foreach (var h in file.Where(h => h.OldCount > 0)) for (var l = h.OldFrom; l < h.OldFrom + h.OldCount; l++) removedAll.Add(l);
            var deleted = Deleted(file.ToList(), graph, oldFile, removedAll, baseLines).ToList();
            // A deleted test's own asserts and data rows go with it: one flag, not one per line.
            var gone = deleted.Select(d => PrReview.Split(d.BaseAt)).OfType<(string File, int Line)>()
                .Select(d => graph.AllNodes.FirstOrDefault(n => n.IsTest && n.Kind == NodeKind.Method && n.File == d.File && n.Line == d.Line)).OfType<Node>().ToList();
            foreach (var h in file)
                flags.AddRange(InHunk(h, impact, baseLines, removedAll).Where(f =>
                    f.Kind is not ("assert-deleted" or "data-row-deleted") || PrReview.Split(f.BaseAt) is not { } b
                    || !gone.Any(t => b.Line >= Above(baseLines, t.Line) && b.Line <= t.EndLine)));
            flags.AddRange(deleted);
        }
        return [.. flags.DistinctBy(f => (f.Kind, f.At, f.Old, f.New))];
    }

    /// <summary>A changed data file beside the tests (a fixture's JSON, a CSV of cases): the tests may read their expectations
    /// from it, which code can't follow (D541).</summary>
    static Flag DataFile(TestPick.Hunk h)
    {
        var file = h.NewFile ?? h.OldFile!;
        var at = $"{file}:{Math.Max(1, h.NewFile is null ? h.OldFrom : h.NewFrom)}";
        return new Flag("may-read", at, $"{h.OldFile}:{Math.Max(1, h.OldFrom)}", file, null, null, "A data file beside the tests changed: a test may read its expectations from it");
    }

    static IEnumerable<Flag> InHunk(TestPick.Hunk h, ImpactAnalyzer impact, string[] baseLines, HashSet<int> removedAll)
    {
        var kinds = h.Kinds ?? [];
        var removed = new List<(int Line, string Text)>();
        var added = new List<(int Line, string Text)>();
        int o = h.OldFrom, n = h.NewFrom;
        for (var i = 0; i < h.Text.Count && i < kinds.Count; i++)
            if (kinds[i] == '-') removed.Add((o++, h.Text[i]));
            else added.Add((n++, h.Text[i]));
        var file = h.NewFile ?? h.OldFile!;
        string NewAt(int line) => $"{file}:{Math.Max(1, line)}";
        string BaseAt(int line) => $"{h.OldFile}:{line}";
        // Where a deleted line's comment goes: the line now in its place on the new side.
        var gap = Math.Max(1, h.NewCount == 0 ? h.NewFrom + 1 : h.NewFrom);
        var usedAdded = new HashSet<int>();

        (int Line, string Text)? Partner(Func<string, bool> like)
        {
            foreach (var a in added)
                if (!usedAdded.Contains(a.Line) && like(a.Text)) { usedAdded.Add(a.Line); return a; }
            return null;
        }

        // (4) newly skipped: an added skip the hunk didn't already have.
        foreach (var a in added.Where(a => SkipRx().IsMatch(a.Text)))
            if (!removed.Any(r => SkipRx().IsMatch(r.Text)))
                yield return new Flag("skipped", NewAt(a.Line), null, file, null, a.Text.Trim(), "A test is newly skipped: it stops running, so it can't fail");

        foreach (var r in removed)
        {
            var text = r.Text.Trim();
            if (text.Length == 0 || CommentRx().IsMatch(text)) continue;
            if (IsAssert(r.Text))
            {
                // A partner that reads the same, spaces aside, isn't a change in meaning.
                if (Partner(IsAssert) is { } a)
                {
                    if (Squash(a.Text) != Squash(r.Text))
                        yield return new Flag("assert-changed", NewAt(a.Line), BaseAt(r.Line), file, text, a.Text.Trim(), "This test's expectation changed");
                }
                else yield return new Flag("assert-deleted", NewAt(gap), BaseAt(r.Line), file, text, null, "An assert was deleted: the test checks less than it did");
                continue;
            }
            if (DataRowRx().IsMatch(r.Text))
            {
                if (Partner(t => DataRowRx().IsMatch(t)) is { } a)
                {
                    if (Squash(a.Text) != Squash(r.Text))
                        yield return new Flag("data-row-changed", NewAt(a.Line), BaseAt(r.Line), file, text, a.Text.Trim(), "A test case's data changed (its inputs or expected value)");
                }
                else yield return new Flag("data-row-deleted", NewAt(gap), BaseAt(r.Line), file, text, null, "A test case's data row was deleted: that case no longer runs");
                continue;
            }
            if (!LiteralRx().IsMatch(r.Text)) continue;
            var method = impact.AtLines(h.OldFile!, r.Line, r.Line).Where(x => x.Kind == NodeKind.Method).MinBy(x => x.EndLine - x.Line);
            var partner = added.FirstOrDefault(a => !usedAdded.Contains(a.Line) && Squash(a.Text) != Squash(r.Text));
            if (method is { IsTest: true } && AssignRx().Match(r.Text) is { Success: true } m)
            {
                // (3) a value an unchanged assert of the same test reads.
                var name = m.Groups["name"].Value;
                var reads = Enumerable.Range(method.Line, Math.Max(0, method.EndLine - method.Line + 1))
                    .Where(l => l >= 1 && l <= baseLines.Length && !removedAll.Contains(l) && IsAssert(baseLines[l - 1]) && Word(baseLines[l - 1], name)).Any();
                if (reads)
                {
                    if (partner.Text is not null) usedAdded.Add(partner.Line);
                    yield return new Flag("expected-changed", NewAt(partner.Text is null ? gap : partner.Line), BaseAt(r.Line), file, text, partner.Text?.Trim(),
                        $"A value this test's assert reads (`{name}`) changed");
                }
                continue;
            }
            if (method is null || !method.IsTest)
            {
                // Outside any test method: a field, a constant or a helper the tests may read their expectations from.
                if (partner.Text is not null) usedAdded.Add(partner.Line);
                yield return new Flag("may-read", NewAt(partner.Text is null ? gap : partner.Line), BaseAt(r.Line), file, text, partner.Text?.Trim(),
                    "A value the tests may read changed, outside any test");
            }
        }
    }

    /// <summary>(4) a test deleted: a test method at the base whose every line the change removes.</summary>
    static IEnumerable<Flag> Deleted(List<TestPick.Hunk> hunks, CodeGraph graph, string oldFile, HashSet<int> removed, string[] baseLines)
    {
        var gone = hunks.All(h => h.NewFile is null);
        foreach (var t in graph.AllNodes.Where(x => x.IsTest && x.Kind == NodeKind.Method && x.File == oldFile && x.Line > 0).DistinctBy(x => x.Id))
        {
            if (!IsTestCase(baseLines, t)) continue;
            if (!gone && !Enumerable.Range(t.Line, Math.Max(1, t.EndLine - t.Line + 1)).All(removed.Contains)) continue;
            var at = hunks.Where(h => h.OldFile == oldFile && h.OldFrom <= t.Line).MaxBy(h => h.OldFrom) ?? hunks[0];
            var name = ValuePath.ShortName(t);
            yield return new Flag("test-deleted", gone ? $"{oldFile}:{t.Line}" : $"{at.NewFile ?? oldFile}:{Math.Max(1, at.NewFrom)}", $"{oldFile}:{t.Line}", oldFile, name, null,
                gone ? "A test file was deleted with its tests" : "A test was deleted");
        }
    }

    /// <summary>The first line of the attributes just above a method's first line (<c>[TestCase(…)]</c> rows belong to it).</summary>
    static int Above(string[] lines, int line)
    {
        var first = line;
        while (first > 1 && first - 1 <= lines.Length && lines[first - 2].TrimStart().StartsWith('[')) first--;
        return first;
    }

    /// <summary>An assert call as Phase 5 reads it, never a method's declaration (<c>private void VerifySeasonMonitored(int n)</c>,
    /// found by bar 1 (b)).</summary>
    static bool IsAssert(string line) => TestRead.IsAssert(line) && !DeclarationRx().IsMatch(line);

    /// <summary>A test method at the base: a test attribute (<c>[Test]</c>, <c>[TestCase(</c>, <c>[Fact]</c>, <c>[Theory]</c>,
    /// <c>[TestMethod]</c>…) among the attribute lines just above it. A helper (<c>Setup</c>, <c>GivenEpisode</c>) isn't one:
    /// the graph marks every method of a test class as test code (found by bar 1 (b)).</summary>
    static bool IsTestCase(string[] lines, Node t)
    {
        for (var l = t.Line; l >= Math.Max(1, t.Line - 30) && l <= lines.Length; l--)
        {
            var text = lines[l - 1].Trim();
            if (TestAttributeRx().IsMatch(text)) return true;
            if (l < t.Line && text.Length > 0 && !text.StartsWith('[') && !text.StartsWith("//", StringComparison.Ordinal)) return false;
        }
        return false;
    }

    static string? Git(string root, string sha, string file) =>
        Stangent.Graph.Git.Run(root, $"show {sha}:\"{file.Replace("\"", "\\\"", StringComparison.Ordinal)}\"");

    static string Squash(string s) => WhitespaceRx().Replace(s, "");
    static bool Word(string line, string name) => Regex.IsMatch(line, $@"(?<![\w$]){Regex.Escape(name)}(?![\w$])");
    static string Clip(string s) => s.Length <= 140 ? s : s[..137] + "…";

    [GeneratedRegex(@"(?i)(^|/)(tests?|__tests__|specs?|e2e)/|(Tests?|Fixture|Specs?)\.cs$|\.(spec|test)\.[jt]sx?$|(^|/)test_\w+\.py$|_test\.py$")]
    private static partial Regex TestPathRx();

    [GeneratedRegex(@"(?i)(^|/)(tests?|__tests__|specs?|fixtures?|testdata)/.*\.(json|xml|csv|ya?ml|txt)$")]
    private static partial Regex DataBesideTestsRx();

    [GeneratedRegex(@"\.(cs|ts|tsx|js|jsx|mjs|py)$", RegexOptions.IgnoreCase)]
    private static partial Regex CodeRx();

    /// <summary>A skip: NUnit <c>[Ignore</c>/<c>[Explicit</c>, xUnit <c>Skip =</c>, MSTest <c>[Ignore]</c>, Jest/Mocha/Playwright
    /// <c>.skip(</c>/<c>xit(</c>/<c>xdescribe(</c>/<c>.fixme(</c>, pytest and unittest skip marks.</summary>
    [GeneratedRegex(@"\[\s*(Ignore|Explicit)\b|\bSkip\s*=\s*""|\b(it|test|describe|context)\.(skip|fixme)\s*\(|\bx(it|describe|test)\s*\(|@pytest\.mark\.skip|@unittest\.skip|\bAssume\.That\(\s*false")]
    private static partial Regex SkipRx();

    /// <summary>A test-data row: NUnit <c>[TestCase(</c>/<c>new TestCaseData(</c>, xUnit <c>[InlineData(</c>, MSTest <c>[DataRow(</c>,
    /// a <c>yield return new object[]</c> or <c>new object[] {</c> row, pytest <c>parametrize</c>, Jest <c>.each</c>.</summary>
    [GeneratedRegex(@"\[\s*(TestCase|InlineData|DataRow)\s*\(|\bnew\s+TestCaseData\s*\(|\byield\s+return\s+new\s*(object)?\s*\[\s*\]|\bnew\s+object\s*\[\s*\]\s*\{|@pytest\.mark\.parametrize|\.each\s*[(`]")]
    private static partial Regex DataRowRx();

    /// <summary>A literal on the line: a number, a string, <c>true</c>/<c>false</c>/<c>null</c>.</summary>
    [GeneratedRegex(@"(?<![\w.])\d+(\.\d+)?[mMdDfFlLuU]?\b|""[^""]*""|'[^']*'|\b(true|false|null)\b")]
    private static partial Regex LiteralRx();

    /// <summary>An assignment a test reads later: <c>var expected = 0.20m;</c>, <c>const decimal rate = …;</c>, <c>let x = …</c>.</summary>
    [GeneratedRegex(@"^\s*(?:(?:var|let|const|final|readonly|[\w<>\[\]?,.]+)\s+)?(?<name>[A-Za-z_]\w*)\s*=(?!=)")]
    private static partial Regex AssignRx();

    [GeneratedRegex(@"^\s*(?:(?:public|private|protected|internal|static|async|virtual|override|sealed)\s+)+[\w<>\[\],.?]+\s+\w+\s*\(|^\s*(?:void|Task)\s+\w+\s*\(")]
    private static partial Regex DeclarationRx();

    [GeneratedRegex(@"^\[\s*(?:\w+\s*,\s*)*(Test|TestCase|TestCaseSource|Fact|Theory|TestMethod|DataTestMethod|Property)\b")]
    private static partial Regex TestAttributeRx();

    [GeneratedRegex(@"^\s*(//|#|\*|/\*)")]
    private static partial Regex CommentRx();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRx();
}
