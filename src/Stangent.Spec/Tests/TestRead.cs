using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Stangent.Core;
using Stangent.Core.State;
using Stangent.Flows;
using Stangent.Graph;
using Stangent.Spec.Pages;

namespace Stangent.Spec.Tests;

/// <summary>
/// Phase 5 layer 6b (D522, D523 (3)–(5)): an AI reads the tests of the 🟡 paths code can't switch off. D60's three parts:
/// <c>tests read</c> picks per area the paths (an exit or a change step whose switch-off verdict is <c>cant-switch-off</c> or
/// <c>doesnt-compile</c>, a read-only flow's main path) and up to <see cref="MaxPairs"/> test classes each that coverage saw run
/// it; <c>stangent-check-reader</c> answers per pair <c>checks</c> (the test method and its assert line quoted) or <c>doesnt</c>
/// (one reason), one call per area; <c>tests read-check</c> keeps <c>checks</c> only when the quoted line is in a test method of
/// that class, is an assert, and the class runs the path. One retry per area; a failing answer stays 🟡 and is counted (D111).
/// Verdicts <c>read-checks</c> / <c>read-doesnt</c> go into <c>checked.json</c> (<c>test-map</c> v2), reused until D499's
/// fingerprint changes. Code's verdicts (<c>checks</c>, <c>runs-only</c>) are never sent (D18).
/// </summary>
public static partial class TestRead
{
    public const string Reader = "stangent-check-reader";
    public const string OutputSchema = "tests-read-output.v1.json";
    public const double DefaultUsd = 2.0;
    /// <summary>D523 (3): one call per area, its turns for reading the tests.</summary>
    public const int MaxTurns = 30;
    /// <summary>D523 (3): test classes sent per path at most.</summary>
    public const int MaxPairs = 5;
    public const string ChecksAnswer = "checks", DoesntAnswer = "doesnt";
    public const string ExitPath = "exit", ChangePath = "change", MainPath = "main";
    const string InputFile = "input.md";
    const string OutputFile = "output.json";
    static readonly StringComparer O = StringComparer.Ordinal;

    public static string RunDir(string root) => Path.Combine(root, ".stangent", "tests", "read");
    static string AreaDir(string root, int n) => Path.Combine(RunDir(root), $"area-{n}");
    static string Rel(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    /// <summary>One (path, test class) pair to read, with D499's fingerprint it is judged on.</summary>
    public sealed record Pair(string Id, string Class, IReadOnlyList<string> TestFiles, string Fingerprint);

    /// <summary>One path to read: an exit, a change step or a read-only flow's main path (its server handler), at its place.</summary>
    public sealed record ReadPath(string Id, string Kind, string File, int Line, string Flow, string FlowName, string What, string Code,
        string? Why, string Method, IReadOnlyList<int> Lines, IReadOnlyList<Pair> Pairs)
    {
        public string Place => $"{File}:{Line}";
    }

    /// <summary>One test method of a class (its own, or one it inherits: NUnit runs a base fixture's tests under the derived class).</summary>
    public sealed record TestMethod(string Class, string Name, string File, int Line, int EndLine);

    // ---- what code knows: the graph's test cases, methods and assert helpers --------------------------------------------

    /// <summary>The graph's facts the reader's input and its check need: each class's test methods (inherited ones too), the
    /// method holding a line, and which test-code helpers assert.</summary>
    public sealed class Facts
    {
        readonly string root;
        readonly Dictionary<string, Node> nodes;
        readonly Dictionary<string, IReadOnlyList<TestMethod>> methods = new(O);
        readonly ILookup<string, Node> helpers;
        readonly Dictionary<string, bool> asserting = new(O);
        readonly ILookup<string, Node> byFile;
        readonly Dictionary<string, string[]?> files = new(O);

        public Facts(CodeGraph graph, string root)
        {
            this.root = root;
            nodes = graph.AllNodes.DistinctBy(n => n.Id).ToDictionary(n => n.Id, O);
            Classes = new TestClasses(graph, root, nodes);
            var cases = Graph.TestCases.Find(graph, root);
            // D528: a helper is a method in test code that isn't itself a test case.
            helpers = nodes.Values.Where(n => n.IsTest && n.Kind == NodeKind.Method && n.File is not null && !cases.Contains(n.Id)).ToLookup(n => Simple(n.Name), O);
            byFile = nodes.Values.Where(n => n.Kind == NodeKind.Method && n.File is not null && n.Line > 0).ToLookup(n => n.File!, O);
        }

        public IReadOnlyDictionary<string, Node> Nodes => nodes;
        public TestClasses Classes { get; }

        /// <summary>A class's test methods: its own and those of the classes it derives from.</summary>
        public IReadOnlyList<TestMethod> MethodsOf(string cls) => methods.TryGetValue(cls, out var m) ? m
            : methods[cls] = [.. Classes.CasesOf(cls).Select(n => new TestMethod(Graph.TestCases.ClassOf(n.Id) ?? cls, Simple(n.Name), n.File!, n.Line, Math.Max(n.EndLine, n.Line)))];

        public IReadOnlyList<string> TestFilesOf(string cls) => Classes.FilesOf(cls);

        /// <summary>The narrowest method holding the line; null when none.</summary>
        public Node? MethodAt(string file, int line) => byFile[file].Where(n => n.Line <= line && line <= Math.Max(n.EndLine, n.Line))
            .OrderBy(n => Math.Max(n.EndLine, n.Line) - n.Line).FirstOrDefault();

        /// <summary>
        /// D523 (3), D528: whether a call on a test line is to the repo's own assert helper: a method in test code (not a test case)
        /// with an assert line in its body. An unqualified call (or one on <c>this</c>/<c>base</c>) must reach a helper of the test's
        /// class or a class it derives from; <c>X.Name(</c> one declared in a class named X.
        /// </summary>
        public bool AssertsThrough(string cls, string? qualifier, string name)
        {
            var mine = Classes.Hierarchy(cls).ToHashSet(O);
            return helpers[name].Any(h =>
            {
                var owner = Graph.TestCases.ClassOf(h.Id) ?? "";
                var fits = qualifier is null or "this" or "base" ? mine.Contains(owner) : owner == qualifier || owner.EndsWith("." + qualifier, StringComparison.Ordinal);
                return fits && Asserts(h);
            });
        }

        bool Asserts(Node h)
        {
            if (asserting.TryGetValue(h.Id, out var known)) return known;
            asserting[h.Id] = false;   // a helper calling itself
            var text = Lines(h.File!);
            var yes = text is not null && Enumerable.Range(h.Line + 1, Math.Max(Math.Max(h.EndLine, h.Line) - h.Line, 0))
                .Any(n => n >= 1 && n <= text.Length && IsAssert(text[n - 1]));
            return asserting[h.Id] = yes;
        }

        public string[]? Lines(string rel) => files.TryGetValue(rel, out var c) ? c
            : files[rel] = File.Exists(Path.Combine(root, rel)) ? File.ReadAllText(Path.Combine(root, rel)).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n') : null;
    }

    /// <summary>"Ns.Class.Method(…)" or "Method" → "Method".</summary>
    internal static string Simple(string name)
    {
        var paren = name.IndexOf('(');
        if (paren >= 0) name = name[..paren];
        var tick = name.IndexOf('`');
        if (tick >= 0) name = name[..tick];
        return name[(name.LastIndexOf('.') + 1)..];
    }

    /// <summary>D523 (3), D528 (6): an assert line, its comment left out: <c>Assert…</c> used (<c>Assert.That(</c>,
    /// <c>Assert.Throws&lt;</c>), <c>assert(</c>/<c>assert.</c>, a <c>Should…(</c>, a <c>Verify…(</c> (not Moq's
    /// <c>Verifiable()</c>, a setup), an <c>Expect…(</c> or <c>expect(</c>. A word merely starting so (<c>expectedFiles.Count</c>)
    /// or a <c>// Assert</c> comment is not one.</summary>
    public static bool IsAssert(string line) => AssertRx().IsMatch(CodeOnly(line));

    [GeneratedRegex(@"(?<![\w$])(?:Assert\w*\s*[.(<]|assert\s*[.(]|Should\w*\s*[(<]|Verify(?!able)\w*\s*[(<]|Expect\w*\s*[(<]|expect\s*\()")]
    private static partial Regex AssertRx();

    /// <summary>The calls on a line: (qualifier or null, name), its comment left out.</summary>
    static IEnumerable<(string? Qualifier, string Name)> Calls(string line) =>
        CallRx().Matches(CodeOnly(line)).Select(m => (m.Groups["q"].Success ? m.Groups["q"].Value : null, m.Groups["n"].Value));

    [GeneratedRegex(@"(?:(?<q>[A-Za-z_]\w*)\s*\.\s*|(?<![\w$.]))(?<n>[A-Za-z_]\w*)\s*(?:<[^<>()]*>)?\s*\(")]
    private static partial Regex CallRx();

    /// <summary>The line with string literals emptied and a trailing <c>//</c> comment dropped.</summary>
    static string CodeOnly(string line)
    {
        var sb = new StringBuilder(line.Length);
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '/' && i + 1 < line.Length && line[i + 1] is '/' or '*') break;
            if (ch is '"' or '\'')
            {
                sb.Append(ch);
                for (i++; i < line.Length && line[i] != ch; i++) if (line[i] == '\\') i++;
                sb.Append(ch);
                continue;
            }
            sb.Append(ch);
        }
        return sb.ToString();
    }

    // ---- the paths and their pairs ----------------------------------------------------------------------------------------

    /// <summary>Verdicts that leave a pair for the reader: code couldn't decide it, or a reader did (re-read when its
    /// fingerprint changed).</summary>
    static readonly HashSet<string> ForReader = [CheckVerdict.CantSwitchOff, CheckVerdict.DoesntCompile, CheckVerdict.ReadChecks, CheckVerdict.ReadDoesnt];

    /// <summary>What a pick found besides the pairs: places taken already, pairs reused, cut, and 🟡 exits with no verdict.</summary>
    public sealed class Counts
    {
        public int Reused, Cut, Unchecked;
    }

    /// <summary>D523 (3): one area's paths to read and their pairs, skipping places in <paramref name="taken"/> (a shared check
    /// goes to the first area that has it).</summary>
    public static List<ReadPath> PathsOf(string root, TestPages.TestMap map, TestPages.AreaRow area, Facts facts, TestCoverage coverage, TestChecks? checks,
        HashSet<string> taken, Counts counts)
    {
        var result = new List<ReadPath>();
        var k = 0;
        var hashes = new Dictionary<string, string?>(O);
        var measured = new Dictionary<string, bool>(O);
        var byKey = (checks?.Items ?? []).GroupBy(v => (v.File, v.Line)).ToDictionary(g => g.Key, g => g.ToList());
        string Hash(string f) => TestChecks.HashNow(root, f, hashes) ?? "";
        foreach (var f in area.Flows)
        {
            JsonObject? json = null;
            JsonObject Json() => json ??= FlowFiles.Load(root, f.File)!;
            foreach (var p in f.Paths.Where(p => !p.Rule && (p.Mark == "runs" || p.Read is { Count: > 0 })))
            {
                if (!p.Main)
                {
                    if (TestCases.SplitAt(p.Place) is not { } at || !taken.Add(p.Place!)) continue;
                    var list = byKey.GetValueOrDefault((at.File, at.Line)) ?? [];
                    if (list.Count == 0) { counts.Unchecked++; continue; }
                    var why = list.FirstOrDefault(v => v.Verdict is CheckVerdict.CantSwitchOff or CheckVerdict.DoesntCompile)?.Why;
                    Add(ExitPath, at.File, at.Line, f, p.What ?? p.Name, p.Code ?? "", why, list, [at.Line]);
                    continue;
                }
                // D530: shared code's main path is no behaviour and has no server handler of its own (D506 (5)); its exits still go.
                if (f.IsShared) continue;
                var steps = (Json()["steps"]?.AsArray() ?? []).OfType<JsonObject>().ToList();
                var changes = steps.Select(s => (Kind: (string?)s["kind"] ?? "", What: (string?)s["what"] ?? "", At: TestCases.SplitAt((string?)s["at"]), Code: (string?)s["code"] ?? ""))
                    .Where(s => s.At is { } a && a.File.EndsWith(".cs", StringComparison.Ordinal) && a.Line > 0 && TestedBy.IsChange(s.Kind, s.What))
                    .DistinctBy(s => s.At).ToList();
                if (changes.Count > 0)
                {
                    foreach (var c in changes)
                    {
                        var (file, line) = c.At!.Value;
                        var list = byKey.GetValueOrDefault((file, line)) ?? [];
                        if (list.Count == 0 || !taken.Add($"{file}:{line}")) continue;
                        var why = list.FirstOrDefault(v => v.Verdict is CheckVerdict.CantSwitchOff or CheckVerdict.DoesntCompile)?.Why;
                        Add(ChangePath, file, line, f, c.What, facts.Lines(file) is { } t && line <= t.Length ? t[line - 1].Trim() : c.Code, why, list, [line]);
                    }
                    continue;
                }
                // A read-only flow's main path (D523 (3)): the classes that ran its server handler's own return or last line.
                var start = (string?)Json()["start"]?["point"];
                foreach (var h in TestedBy.Handlers(start, steps.Select(s => ((string?)s["what"] ?? "", (string?)s["point"])), facts.Nodes))
                {
                    // D528: a handler whose first line is also an exit (an expression body ending `?? throw`) leaves the place to the exit.
                    var exitPlaces = (Json()["exits"]?.AsArray() ?? []).Select(e => (string?)e?["at"]).OfType<string>().ToHashSet(O);
                    if (exitPlaces.Contains($"{h.File}:{h.Line}") || facts.Lines(h.File!) is not { } text || h.Line > text.Length || !taken.Add($"{h.File}:{h.Line}")) continue;
                    var ends = TestedBy.EndLines(h, text);
                    var list = byKey.GetValueOrDefault((h.File!, h.Line)) ?? [];
                    Add(MainPath, h.File!, h.Line, f, $"the main path, through {Simple(h.Name)} to its end", text[h.Line - 1].Trim(), null, list, ends);
                }
            }
        }
        return result;

        void Add(string kind, string file, int line, TestPages.FlowRow f, string what, string code, string? why, List<CheckVerdict> verdicts, IReadOnlyList<int> lines)
        {
            if (!coverage.Measured(root, file, measured)) return;
            var ran = lines.SelectMany(l => coverage.ClassesAt(file, l)).Distinct(O).ToHashSet(O);
            var byCode = verdicts.Where(v => !ForReader.Contains(v.Verdict)).Select(v => v.Class).ToHashSet(O);
            // An exit or change: only the classes code left to the reader; a main path: every class that ran its end.
            var candidates = kind == MainPath ? ran.Where(c => !byCode.Contains(c)) : verdicts.Where(v => ForReader.Contains(v.Verdict)).Select(v => v.Class).Where(ran.Contains);
            var method = kind == MainPath ? Simple(facts.MethodAt(file, line)?.Name ?? "") : facts.MethodAt(file, line) is { } m ? Simple(m.Name) : "";
            var fresh = new List<(string Class, IReadOnlyList<string> Files, string Fingerprint, bool Names)>();
            foreach (var cls in candidates.Distinct(O).Order(O))
            {
                var testFiles = facts.TestFilesOf(cls);
                var fp = facts.Classes.ReadFingerprint(file, cls, coverage, Hash);
                if (verdicts.FirstOrDefault(v => v.Class == cls && v.IsRead) is { } old && old.Fingerprint == fp && old.ExitFileHash == Hash(file)) { counts.Reused++; continue; }
                var names = method.Length > 0 && testFiles.Any(t => facts.Lines(t) is { } tl && tl.Any(l => l.Contains(method, StringComparison.Ordinal)));
                fresh.Add((cls, testFiles, fp, names));
            }
            if (fresh.Count == 0) return;
            var id = $"R{++k}";
            var picked = fresh.OrderByDescending(x => x.Names).ThenBy(x => x.Class, O).Take(MaxPairs).ToList();
            counts.Cut += fresh.Count - picked.Count;
            result.Add(new ReadPath(id, kind, file, line, f.Id, f.Name, what, code, why, method, lines,
                [.. picked.Select((x, i) => new Pair($"{id}.{i + 1}", x.Class, x.Files, x.Fingerprint))]));
        }
    }

    // ---- tests read: prepare ----------------------------------------------------------------------------------------------

    /// <summary><c>tests read --map &lt;id&gt; [--area n]… [--section id]… [--max-cost N|none]</c>: the chosen areas' paths code can't switch off and
    /// their pairs, one input per area. Without a cost choice they are counted per area and the command named (rule 9): the
    /// count is how bar 6b picks its areas (D523 (5)).</summary>
    public static (JsonObject Result, RunStep? Step) Run(StangentRepo repo, CodeGraph graph, string? mapId, IReadOnlyCollection<int> areas, string? maxCost, IReadOnlyCollection<string>? sections = null)
    {
        var root = repo.Root;
        double? cap = maxCost switch
        {
            null => null,
            "none" => DefaultUsd,
            var v when double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 => d,
            _ => throw new StangentException("usage", "--max-cost takes a dollar figure (1.5) or `none`.", ExitCodes.Usage),
        };
        var map = TestPages.Load(root);
        TestPages.CheckMapId(map, mapId);
        var named = TestWords.NamedSections(map, areas, sections);
        var chosen = TestWords.Chosen(map, areas, sections: named);
        if (chosen.Count == 0)
            throw new StangentException("no_areas", "Nothing is ranked critical or important and no area was named: rank FSD sections or areas first (`/stangent:tests`), or name some with --section <id> or --area <n>.", ExitCodes.Usage);
        var coverage = TestCoverage.Load(root)
            ?? throw new StangentException("no_coverage", "No .stangent/coverage.json: run `stangent tests coverage` first (D495); the reader reads only what a test runs.", ExitCodes.Usage);
        var checks = TestChecks.Load(root);
        var facts = new Facts(graph, root);
        var taken = new HashSet<string>(O);
        var counts = new Counts();
        var byArea = new List<(TestPages.AreaRow Area, List<ReadPath> Paths)>();
        foreach (var a in chosen)
            byArea.Add((a, PathsOf(root, map, a, facts, coverage, checks, taken, counts)));
        var waiting = byArea.Where(x => x.Paths.Count > 0).ToList();
        var pairs = waiting.Sum(x => x.Paths.Sum(p => p.Pairs.Count));
        var result = new JsonObject
        {
            ["map"] = map.MapId, ["areas"] = new JsonArray([.. chosen.Select(a => (JsonNode)$"{a.N} {a.Name}")]),
            ["paths"] = waiting.Sum(x => x.Paths.Count), ["pairs"] = pairs, ["reused"] = counts.Reused, ["cut"] = counts.Cut,
            ["unchecked"] = counts.Unchecked,
            ["byArea"] = new JsonArray([.. byArea.Select(x => (JsonNode)new JsonObject
            {
                ["area"] = x.Area.N, ["name"] = x.Area.Name, ["paths"] = x.Paths.Count, ["pairs"] = x.Paths.Sum(p => p.Pairs.Count),
                ["byKind"] = new JsonObject([.. x.Paths.GroupBy(p => p.Kind).OrderBy(g => g.Key, O).Select(g => KeyValuePair.Create(g.Key, (JsonNode?)g.Count()))]),
            })]),
        };
        if (counts.Unchecked > 0)
            result["uncheckedNote"] = $"{counts.Unchecked} partly tested exit{(counts.Unchecked == 1 ? " has" : "s have")} no switch-off verdict yet: run `stangent tests check` first, so code decides what it can before an AI reads (D522).";
        if (pairs == 0)
        {
            result["summary"] = counts.Reused > 0 ? $"Nothing to read: {counts.Reused} pairs read already, unchanged since." : "Nothing to read: no partly tested path here is left that code can't switch off.";
            return (result, null);
        }
        if (cap is null)
        {
            result["summary"] = $"{pairs} (path, test class) pairs on {result["paths"]} partly tested paths in {waiting.Count} area{(waiting.Count == 1 ? "" : "s")} wait for an AI to read whether the test checks the path (paid, rule 9).";
            result["next"] = $"Choose a cost cap: `plugin/scripts/tests-read-run.sh --max-cost 1 --map {map.MapId}{TestPages.ChoiceArgs(map, areas, named)}` (or `--max-cost none` for the reader's own ${DefaultUsd.ToString(CultureInfo.InvariantCulture)}).";
            return (result, null);
        }
        var step = Prepare(repo, map.MapId, waiting, cap.Value, maxCost == "none");
        result["summary"] = $"{pairs} pairs on {result["paths"]} paths in {waiting.Count} area{(waiting.Count == 1 ? "" : "s")} prepared for the reader, one call per area.";
        return (result, step);
    }

    /// <summary>The reader's input for one path: where, what happens, why code can't switch it off, and the pairs to answer.</summary>
    public static string Input(ReadPath p)
    {
        static string C(string s) => "`" + s.Replace("`", "'", StringComparison.Ordinal) + "`";
        var sb = new StringBuilder();
        var kind = p.Kind switch
        {
            ExitPath => "an early exit",
            ChangePath => "a change the main path makes",
            _ => "the main path of a flow that changes nothing",
        };
        sb.Append($"## {p.Id} · {kind} · {C(p.Place)} · flow \"{p.FlowName}\"\n\n");
        // G.2 (D688): what the app's code says here, fenced as data.
        sb.Append(Untrusted.Wrap($"the app's code, {p.Place}", $"- What happens: {p.What}\n- The line: {C(p.Code)}\n" + (p.Method.Length > 0 ? $"- In method: {C(p.Method)}\n" : "")));
        if (p.Kind == MainPath) sb.Append($"- It ends at lines {string.Join(", ", p.Lines)} of {C(p.File)}: a test checks it when it asserts on what this method returns or leaves behind.\n");
        if (p.Why is { Length: > 0 } why) sb.Append($"- Why code can't switch it off: {why}\n");
        sb.Append("- Pairs (does this test class check it?):\n");
        foreach (var pair in p.Pairs)
            sb.Append($"  - **{pair.Id}** {C(pair.Class)}, test files: {string.Join(", ", pair.TestFiles.Select(C))}\n");
        return sb.Append('\n').ToString();
    }

    static RunStep Prepare(StangentRepo repo, string mapId, List<(TestPages.AreaRow Area, List<ReadPath> Paths)> areas, double cap, bool none)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        Stangent.Core.RunShelf.Clear(dir);   // AU.2: an earlier run is kept under .stangent/runs/
        Directory.CreateDirectory(dir);
        var list = new JsonArray();
        foreach (var (a, paths) in areas)
        {
            var adir = AreaDir(root, a.N);
            Directory.CreateDirectory(adir);
            var sb = new StringBuilder("# Instructions\n\n").Append(Bundles.Instructions("tests-read-reader.md"))
                .Append($"\n# Area {a.N} · {a.Name}\n\n");
            foreach (var p in paths) sb.Append(Input(p));
            sb.Append("# Output schema\n\n```json\n").Append(SchemaRegistry.EmbeddedText(OutputSchema).TrimEnd('\n')).Append("\n```\n");
            File.WriteAllText(Path.Combine(adir, InputFile), sb.ToString());
            var area = new JsonObject
            {
                ["n"] = a.N, ["name"] = a.Name, ["retryUsed"] = false,
                ["paths"] = new JsonArray([.. paths.Select(p => (JsonNode)new JsonObject
                {
                    ["id"] = p.Id, ["kind"] = p.Kind, ["file"] = p.File, ["line"] = p.Line, ["flow"] = p.Flow,
                    ["lines"] = new JsonArray([.. p.Lines.Select(l => (JsonNode)l)]),
                    ["pairs"] = new JsonArray([.. p.Pairs.Select(x => (JsonNode)new JsonObject { ["id"] = x.Id, ["class"] = x.Class, ["fingerprint"] = x.Fingerprint })]),
                })]),
            };
            MoveStage(root, area, "prepared", $"{paths.Sum(p => p.Pairs.Count)} pairs to read");
            list.Add(area);
        }
        var state = new JsonObject
        {
            ["map"] = mapId, ["commit"] = Git.Head(root), ["capUsd"] = cap, ["capChosen"] = none ? "none" : "usd",
            ["areas"] = list, ["usage"] = Usage.None.ToJson(), ["kept"] = new JsonObject { ["checks"] = 0, ["doesnt"] = 0 }, ["failed"] = 0,
        };
        Save(dir, state);
        return Next(root, (int)list[0]!["n"]!, "prepared");
    }

    static RunStep Next(string root, int area, string status) => new(status, "read", Reader,
        $"Input: {Rel(root, Path.Combine(AreaDir(root, area), InputFile))}\nWrite your JSON to: {Rel(root, Path.Combine(AreaDir(root, area), OutputFile))}",
        Rel(root, Path.Combine(AreaDir(root, area), OutputFile)), Schema: OutputSchema);

    static void MoveStage(string root, JsonObject area, string to, string reason) =>
        StateChanges.Apply(root, area, StateKinds.TestsReadRun, $"tests/read/area-{(int)area["n"]!}", to, StateActor.Code("stangent tests read"), reason);

    static void Save(string dir, JsonObject state) => Quotes.WriteAtomic(Path.Combine(dir, "state.json"), CanonicalJson.Serialize(state));

    /// <summary>D523 (3): the reader's limits: read-only search of the repo, never stangent's folder or git's, its turns, what is
    /// left of the cap. Paths absolute (D89).</summary>
    public static JsonObject DriverLimits(StangentRepo repo)
    {
        var state = PageRun.LoadJson(Path.Combine(RunDir(repo.Root), "state.json")) as JsonObject;
        var limits = TestWords.DriverLimits(repo);
        var cap = (double?)state?["capUsd"] ?? DefaultUsd;
        var spent = state is null ? 0 : Usage.FromJson(state["usage"]).CostUsd;
        limits["maxTurns"] = MaxTurns;
        limits["maxBudgetUsd"] = Usage.Budget(cap - spent);
        return limits;
    }

    // ---- tests read-check -------------------------------------------------------------------------------------------------

    /// <summary>One pair's answer after the code check: its verdict and quote or reason, or the problem.</summary>
    public sealed record Judged(string Pair, string? Verdict, ReadQuote? Quote, string? Why, string? Problem);

    /// <summary>
    /// D523 (3): one answer checked by code. <c>checks</c> is kept only when the quoted line is inside a test method of the pair's
    /// class (the graph's test cases, inherited ones too) named by <c>test</c>, holds the quote, is an assert (an <c>Assert</c>,
    /// <c>Should</c>, <c>Verify</c> or <c>Expect</c>, or a call to the repo's own helper that asserts), and coverage still says the
    /// class runs the path; it also needs <c>ifBroken</c>, one sentence on what the assert would see with the path doing nothing
    /// (D532). <c>doesnt</c> needs one plain reason.
    /// </summary>
    public static Judged Judge(string pairId, string cls, IReadOnlyList<int> lines, string file, JsonObject a, Facts facts, TestCoverage coverage)
    {
        var answer = (string?)a["answer"];
        string? S(string k) => ((string?)a[k])?.Trim() is { Length: > 0 } v ? v : null;
        if (answer == DoesntAnswer)
        {
            var why = S("why");
            if (why is null) return new(pairId, null, null, null, "a `doesnt` needs `why`: one plain sentence saying what the test leaves unchecked");
            if (why.Contains('\n') || why.Length > 400) return new(pairId, null, null, null, "`why` is one plain sentence (under 400 characters, one line)");
            return new(pairId, CheckVerdict.ReadDoesnt, null, why, null);
        }
        if (answer != ChecksAnswer) return new(pairId, null, null, null, "`answer` is `checks` or `doesnt`");
        var (test, at, quote) = (S("test"), S("at"), S("quote"));
        if (test is null || at is null || quote is null) return new(pairId, null, null, null, "a `checks` needs `test` (the test method), `at` (path:line of its assert line) and `quote` (that line's text)");
        // D532: the reader says what the assert would see with the path doing nothing; the sentence stays in its output only.
        if (S("ifBroken") is not { } ifBroken) return new(pairId, null, null, null, "a `checks` needs `ifBroken`: one plain sentence, what that assert would see if the path did nothing, and so why it fails");
        if (ifBroken.Contains('\n') || ifBroken.Length > 400) return new(pairId, null, null, null, "`ifBroken` is one plain sentence (under 400 characters, one line)");
        if (TestCases.SplitAt(at) is not { } where || where.Line < 1 || where.File.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(where.File))
            return new(pairId, null, null, null, $"`at` `{at}` isn't a repo path and line (path:line)");
        var methods = facts.MethodsOf(cls);
        var method = methods.Where(m => m.File == where.File && m.Line <= where.Line && where.Line <= m.EndLine).OrderBy(m => m.EndLine - m.Line).FirstOrDefault();
        if (method is null)
            return new(pairId, null, null, null, $"`{at}` isn't inside a test method of {cls} (its test methods are in {string.Join(", ", methods.Select(m => m.File).Distinct(O).Order(O).Take(4))}{(methods.Count == 0 ? "nothing the graph knows" : "")})");
        if (Simple(test) != method.Name) return new(pairId, null, null, null, $"`test` names {test}, but line {where.Line} is in the test method {method.Name}");
        var text = facts.Lines(where.File);
        var line = text is not null && where.Line <= text.Length ? text[where.Line - 1] : "";
        var q = Squash(quote);
        if (q.Length < Math.Min(TestCases.MinQuote, Squash(line).Length) || !Squash(line).Contains(q, StringComparison.Ordinal))
        {
            var other = text is null ? 0 : Enumerable.Range(method.Line, method.EndLine - method.Line + 1).FirstOrDefault(n => n >= 1 && n <= text.Length && q.Length > 0 && Squash(text[n - 1]).Contains(q, StringComparison.Ordinal));
            return new(pairId, null, null, null, $"line {where.Line} of {where.File} doesn't hold the quote{(other > 0 ? $"; line {other} does" : "")} (quote the assert line itself, 10 characters or more)");
        }
        if (!IsAssert(line) && !Calls(line).Any(c => facts.AssertsThrough(cls, c.Qualifier, c.Name)))
            return new(pairId, null, null, null, $"`{line.Trim()}` isn't an assert: quote a line that asserts (an Assert, Should, Verify or Expect, or a call to the repo's own assert helper)");
        if (!lines.Any(l => coverage.ClassesAt(file, l).Contains(cls)))
            return new(pairId, null, null, null, $"coverage doesn't show {cls} running {file}:{lines[0]}");
        return new(pairId, CheckVerdict.ReadChecks, new ReadQuote(method.Name, $"{where.File}:{where.Line}", line.Trim()), null, null);
    }

    static string Squash(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary><c>tests read-check</c>: the current area's answer checked by code; kept verdicts go into <c>checked.json</c>. One
    /// retry per area for the pairs with problems; then the next area, until every area is done.</summary>
    public static (JsonObject Result, RunStep Step) Check(StangentRepo repo, CodeGraph graph, Usage? usage)
    {
        var root = repo.Root;
        var dir = RunDir(root);
        var state = PageRun.LoadJson(Path.Combine(dir, "state.json")) as JsonObject
            ?? throw new StangentException("not_prepared", "No read run: run `stangent tests read --map <id> --max-cost <usd>` first.", ExitCodes.Usage);
        var areas = (state["areas"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var area = areas.FirstOrDefault(a => (string?)a["stage"] is "prepared" or "retry");
        if (area is null) return (Report(root, state, [], "checked"), new RunStep("current", "none"));
        var n = (int)area["n"]!;
        var outPath = Path.Combine(AreaDir(root, n), OutputFile);
        if ((string?)area["stage"] == "retry" && usage is null && !File.Exists(outPath))
            throw new StangentException("no_output", $"The retry has no answer yet ({Rel(root, outPath)}). Run the reader with the retry's prompt, or pass --usage for a call that returned nothing.", ExitCodes.Usage);
        state["usage"] = Usage.FromJson(state["usage"]).Add(usage ?? Usage.None).ToJson();

        var errors = new List<string>();
        var output = PageChecks.Parse(File.Exists(outPath) ? File.ReadAllText(outPath) : "", errors) as JsonObject;
        if (errors.Count == 0 && output is null) errors.Add("The output isn't a JSON object.");
        if (errors.Count == 0) errors.AddRange(SchemaRegistry.Embedded.ValidateDeep(OutputSchema, output!.ToJsonString()).Select(e => $"Schema: {e}"));
        if (output is null && (!File.Exists(outPath) || new FileInfo(outPath).Length == 0))
            errors.Insert(0, "You returned no answer (most likely you ran out of turns or budget). This time, answer every pair.");

        var coverage = TestCoverage.Load(root) ?? new TestCoverage();
        var facts = new Facts(graph, root);
        var pairs = (area["paths"] as JsonArray ?? []).OfType<JsonObject>()
            .SelectMany(p => (p["pairs"] as JsonArray ?? []).OfType<JsonObject>().Select(x => (Path: p, Pair: x)))
            .ToDictionary(x => (string)x.Pair["id"]!, O);
        var problems = new List<string>(errors);
        var judged = new Dictionary<string, Judged>(O);
        var seen = new HashSet<string>(O);
        foreach (var a in errors.Count == 0 ? output!["pairs"]!.AsArray().OfType<JsonObject>() : [])
        {
            var id = (string?)a["pair"] ?? "";
            if (!pairs.TryGetValue(id, out var x)) { problems.Add($"{id}: no pair {id} was asked for in this area"); continue; }
            if (!seen.Add(id)) { problems.Add($"{id}: two answers; give one"); judged.Remove(id); continue; }
            var lines = (x.Path["lines"] as JsonArray ?? []).Select(l => (int)l!).ToList();
            var j = Judge(id, (string)x.Pair["class"]!, lines, (string)x.Path["file"]!, a, facts, coverage);
            judged[id] = j;
            if (j.Problem is { } why) problems.Add($"{id}: {why}");
        }
        foreach (var id in pairs.Keys.Where(k => !seen.Contains(k)).Order(O)) problems.Add($"{id}: no answer was given for it");

        var good = judged.Values.Where(j => j.Problem is null).ToList();
        // D528: a retry only for pairs still open; stray answers alone are reported, not paid for again.
        var retrying = pairs.Keys.Any(k => !good.Any(g => g.Pair == k)) && (bool?)area["retryUsed"] != true;
        var stored = Store(root, good.Select(j => (pairs[j.Pair].Path, pairs[j.Pair].Pair, j)).ToList());
        var kept = state["kept"]!.AsObject();
        kept["checks"] = (int)kept["checks"]! + stored.Count(j => j.Verdict == CheckVerdict.ReadChecks);
        kept["doesnt"] = (int)kept["doesnt"]! + stored.Count(j => j.Verdict == CheckVerdict.ReadDoesnt);
        if (retrying)
        {
            area["retryUsed"] = true;
            // Only the pairs still open go back.
            foreach (var p in (area["paths"] as JsonArray ?? []).OfType<JsonObject>())
            {
                var left = (p["pairs"] as JsonArray ?? []).OfType<JsonObject>().Where(x => !good.Any(g => g.Pair == (string)x["id"]!)).Select(x => x.DeepClone()).ToList();
                p["pairs"] = new JsonArray([.. left]);
            }
            area["paths"] = new JsonArray([.. (area["paths"] as JsonArray ?? []).OfType<JsonObject>().Where(p => (p["pairs"] as JsonArray)?.Count > 0).Select(p => p.DeepClone())]);
            MoveStage(root, area, "retry", "the code check failed");
            Save(dir, state);
            var sb = new StringBuilder("# The code check failed\n\nAnswer again for these pairs only (the others are kept), fixing every problem below; after one more check, a pair that still fails stays partly tested and is counted:\n\n");
            foreach (var e in problems.Take(80)) sb.Append($"- {e}\n");
            File.WriteAllText(Path.Combine(AreaDir(root, n), "feedback.md"), sb.ToString());
            var previous = Path.Combine(AreaDir(root, n), "previous-" + OutputFile);
            if (File.Exists(outPath)) File.Move(outPath, previous, overwrite: true); else File.WriteAllText(previous, "(no output)");
            var next = Next(root, n, "retry");
            return (Report(root, state, problems, "retry"), next with { Errors = problems, Prompt = next.Prompt + $"\nYour previous attempt: {Rel(root, previous)}\nWhat to fix: {Rel(root, Path.Combine(AreaDir(root, n), "feedback.md"))}" });
        }
        var failed = pairs.Keys.Count(k => !good.Any(g => g.Pair == k));
        state["failed"] = (int)state["failed"]! + failed;
        MoveStage(root, area, "checked", failed > 0 ? $"checked, {failed} pairs failed twice" : "checked");
        Save(dir, state);
        if (areas.FirstOrDefault(a => (string?)a["stage"] == "prepared") is { } following)
            return (Report(root, state, problems, "next"), Next(root, (int)following["n"]!, "prepared") with { Errors = problems.Count > 0 ? problems : null });
        return (Report(root, state, problems, "checked"), new RunStep("checked", "none", Errors: problems.Count > 0 ? problems : null));
    }

    /// <summary>Kept verdicts into <c>checked.json</c> (<c>test-map</c> v2), replacing the pair's earlier verdict: a
    /// <c>cant-switch-off</c> or <c>doesnt-compile</c> becomes the reader's, which <c>tests check</c> keeps while code still can't
    /// switch the place off.</summary>
    static List<Judged> Store(string root, List<(JsonObject Path, JsonObject Pair, Judged J)> kept)
    {
        var stored = new List<Judged>();
        if (kept.Count == 0) return stored;
        var checks = TestChecks.Load(root) ?? new TestChecks();
        foreach (var (p, x, j) in kept)
        {
            var (file, line, cls) = ((string)p["file"]!, (int)p["line"]!, (string)x["class"]!);
            // Code's verdict made since the input was prepared wins (D18).
            if (checks.Items.Any(v => v.File == file && v.Line == line && v.Class == cls && v.Verdict is CheckVerdict.Checks or CheckVerdict.RunsOnly)) continue;
            checks.Items.RemoveAll(v => v.File == file && v.Line == line && v.Class == cls);
            // D528: the place's file as the reader was shown it (the fingerprint's own hash), never as it is at check time.
            var fp = (string)x["fingerprint"]!;
            checks.Items.Add(new CheckVerdict(file, line, cls, j.Verdict!, j.Why, false, TestChecks.PlaceHash(fp), fp, j.Quote));
            stored.Add(j);
        }
        checks.Save(root);
        return stored;
    }

    static JsonObject Report(string root, JsonObject state, List<string> problems, string stage)
    {
        var kept = state["kept"]!.AsObject();
        var (c, d, f) = ((int)kept["checks"]!, (int)kept["doesnt"]!, (int?)state["failed"] ?? 0);
        var done = (state["areas"] as JsonArray ?? []).OfType<JsonObject>().Count(a => (string?)a["stage"] == "checked");
        var all = (state["areas"] as JsonArray ?? []).Count;
        return new JsonObject
        {
            ["run"] = stage, ["areasDone"] = done, ["areas"] = all, ["readChecks"] = c, ["readDoesnt"] = d, ["failed"] = f,
            ["file"] = TestChecks.RelativePath,
            ["problems"] = new JsonArray([.. problems.Select(p => (JsonNode)p)]),
            ["summary"] = $"{done} of {all} area{(all == 1 ? "" : "s")} read: {c} pairs a test was read to check, {d} it doesn't" + (f > 0 ? $", {f} failed the code check twice (they stay partly tested)" : "")
                + (stage == "retry" ? "; the rest back to the reader once" : stage == "next" ? "; the next area next" : ""),
            ["next"] = $"Run `stangent flows build` and `stangent tests map` to show them on the pages, then commit {TestChecks.RelativePath} with the flow files and pages: the verdicts are AI output, kept (D18).",
        };
    }
}
